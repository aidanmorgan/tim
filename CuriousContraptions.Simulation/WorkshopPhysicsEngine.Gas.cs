using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Simulation;

internal sealed partial class WorkshopPhysicsEngine
{
    private readonly ContactIntegrity _integrityMeasure = new();
    private readonly List<ContactImpulseSample> _integritySamples = [];

    // Advanced once per tick, before the substeps, which read this candidate inventory and never debit it again.
    private void AdvanceGas(Span<byte> world, PhysicsWorldLayout layout, float dt)
    {
        for (var i = 0; i < layout.GasStores; i++)
        {
            var row = world.Slice(layout.GasStoreOffset(i), PhysicsGpuAbi.GasStoreBytes);
            if ((GasOutletPhase)ReadU32(row, PhysicsGpuAbi.GasOutletOffset) != GasOutletPhase.Open) continue;
            var body = _allBodies[(int)ReadU32(row, PhysicsGpuAbi.GasBodyOffset)];
            var discharge = IsobaricGas.Discharge(PhysicsGpuAbi.ReadPreparedGas(row),
                PhysicsGpuAbi.ReadGasState(row, PhysicsGpuAbi.GasMassOffset),
                ReadF32(row, PhysicsGpuAbi.GasBoundaryOffset), ReadF32(row, PhysicsGpuAbi.GasGaugeOffset),
                ReadF32(row, PhysicsGpuAbi.GasBoundaryOffset), ReadF32(row, PhysicsGpuAbi.GasConductanceOffset),
                dt, body.LinearVelocity);
            WriteF32(row, PhysicsGpuAbi.GasMassOffset, discharge.After.Mass);
            WriteF32(row, PhysicsGpuAbi.GasVolumeOffset, discharge.After.Volume);
            WriteF32(row, PhysicsGpuAbi.GasEnergyOffset, discharge.After.Energy);
            var thermal = IsobaricGas.Released(PhysicsGpuAbi.ReadPreparedGas(row), discharge.After,
                ReadF32(row, PhysicsGpuAbi.GasBoundaryOffset), ReadF32(row, PhysicsGpuAbi.GasGaugeOffset));
            WriteF32(row, PhysicsGpuAbi.GasEnthalpyOffset, thermal.EnthalpyOut);
            WriteF32(row, PhysicsGpuAbi.GasBoundaryWorkOffset, thermal.BoundaryWork);
            WriteF32(row, PhysicsGpuAbi.GasElasticReleasedOffset, thermal.ElasticReleased);
            AddGasLedger(row, PhysicsGpuAbi.GasKineticOutOffset, discharge.KineticEnergyOut);
            var momentum = ReadVector(row, PhysicsGpuAbi.GasMomentumOffset) + discharge.MomentumOut;
            WriteVector(row, PhysicsGpuAbi.GasMomentumOffset, momentum.X, momentum.Y, momentum.Z);
        }
        RefreshInventoryMasses(world, layout);
        RefreshGasShapes(world, layout);
        ApplyAmbientLoads(world, layout);
    }

    private static void AddGasLedger(Span<byte> row, int offset, float value) =>
        WriteF32(row, offset, ReadF32(row, offset) + value);

    /// <summary>The compiled body→gas-store index (ENGINE-SPATIAL-QUERIES D10): each body slot's stores, ascending, decoded per tick.</summary>
    private int[] _gasStoreStart = [], _gasStoreNext = [], _gasStoreOf = [];

    private void DecodeGasStores(ReadOnlySpan<byte> world, PhysicsWorldLayout layout)
    {
        if (_gasStoreStart.Length < layout.Bodies + 1)
        {
            _gasStoreStart = new int[layout.Bodies + 1];
            _gasStoreNext = new int[layout.Bodies];
        }
        if (_gasStoreOf.Length < layout.GasStores) _gasStoreOf = new int[layout.GasStores];
        Array.Clear(_gasStoreStart, 0, layout.Bodies + 1);
        for (var store = 0; store < layout.GasStores; store++)
            _gasStoreStart[(int)ReadU32(world, layout.GasStoreOffset(store) + PhysicsGpuAbi.GasBodyOffset) + 1]++;
        for (var body = 0; body < layout.Bodies; body++) _gasStoreStart[body + 1] += _gasStoreStart[body];
        Array.Copy(_gasStoreStart, _gasStoreNext, layout.Bodies);
        for (var store = 0; store < layout.GasStores; store++)
            _gasStoreOf[_gasStoreNext[(int)ReadU32(world, layout.GasStoreOffset(store) + PhysicsGpuAbi.GasBodyOffset)]++] = store;
    }

    private void RefreshInventoryMasses(Span<byte> world, PhysicsWorldLayout layout)
    {
        for (var i = 0; i < layout.InventoryMasses; i++)
        {
            var row = world.Slice(layout.InventoryMassOffset(i), PhysicsGpuAbi.InventoryMassBytes);
            var slot = (int)ReadU32(row, PhysicsGpuAbi.InventoryMassBodyOffset);
            var body = _allBodies[slot];
            var mass = ReadF32(row, PhysicsGpuAbi.InventoryMassDryOffset);
            var full = true;
            for (var k = _gasStoreStart[slot]; k < _gasStoreStart[slot + 1]; k++)
            {
                var gas = layout.GasStoreOffset(_gasStoreOf[k]);
                mass += ReadF32(world, gas + PhysicsGpuAbi.GasMassOffset);
                full &= ReadF32(world, gas + PhysicsGpuAbi.GasMassOffset) == ReadF32(world, gas + PhysicsGpuAbi.GasReferenceOffset);
            }
            if (full) continue;
            if (body.Mass != mass) _wakes.Add(body, WakeCause.ShapeChange);
            body.Mass = mass; body.InvMass = 1f / mass;
            WriteF32(world, layout.BodyOffset(slot) + PhysicsGpuAbi.BodyMassOffset, mass);
        }
    }

    private void RefreshGasShapes(Span<byte> world, PhysicsWorldLayout layout)
    {
        for (var i = 0; i < layout.GasShapes; i++)
        {
            var row = world.Slice(layout.GasShapeOffset(i), PhysicsGpuAbi.GasShapeBytes);
            var colliderSlot = (int)ReadU32(row, PhysicsGpuAbi.GasShapeColliderOffset);
            var storeSlot = (int)ReadU32(row, PhysicsGpuAbi.GasShapeStoreOffset);
            var radius = IsobaricGas.OuterRadius(ReadF32(row, PhysicsGpuAbi.GasShapeDryRadiusOffset),
                ReadF32(world, layout.GasStoreOffset(storeSlot) + PhysicsGpuAbi.GasVolumeOffset));
            var collider = _colliderPool[colliderSlot];
            if (collider.Radius == radius) continue;
            WakeAround(collider, WakeCause.ShapeChange);
            collider.Radius = radius;
            WorkshopCollisionKernels.RefreshCollider(collider);
            WriteF32(world, layout.ColliderOffset(colliderSlot) + PhysicsGpuAbi.ColliderRadiusOffset, radius);
        }
        // The next spatial sync refreshes the collider's bounds before any query reads them.
    }

    /// <summary>Requests that <paramref name="collider"/>'s body and every body in contact with it at the last substep wake (seam
    /// contract 2): a change to the collider's shape or presence moves what rests on it, which no row or load of a sleeping body sees.
    /// The contacts are L3's points of the last substep, speculative ones included, so a body resting on the collider is among them.</summary>
    private void WakeAround(SimCollider collider, WakeCause cause)
    {
        _wakes.Add(collider.Body, cause);
        foreach (var contact in _contacts)
        {
            if (contact.ColA == collider) _wakes.Add(contact.ColB.Body, cause);
            else if (contact.ColB == collider) _wakes.Add(contact.ColA.Body, cause);
        }
    }

    private void ApplyAmbientLoads(ReadOnlySpan<byte> world, PhysicsWorldLayout layout)
    {
        for (var i = 0; i < layout.AmbientLoads; i++)
        {
            var row = world.Slice(layout.AmbientLoadOffset(i), PhysicsGpuAbi.AmbientLoadBytes);
            var slot = (int)ReadU32(row, PhysicsGpuAbi.AmbientBodyOffset);
            var store = ReadU32(row, PhysicsGpuAbi.AmbientStoreOffset);
            var fraction = 1f;
            if (store != PhysicsGpuAbi.NoBody)
            {
                var gas = layout.GasStoreOffset((int)store);
                fraction = ReadF32(world, gas + PhysicsGpuAbi.GasMassOffset) / ReadF32(world, gas + PhysicsGpuAbi.GasReferenceOffset);
            }
            var baseOffset = layout.BodyOffset(slot);
            var acceleration = ReadVector(world, baseOffset + PhysicsGpuAbi.BodyGravityOffset) +
                ReadVector(row, PhysicsGpuAbi.AmbientAccelerationOffset) * fraction;
            var body = _allBodies[slot];
            body.Gx = acceleration.X; body.Gy = acceleration.Y; body.Gz = acceleration.Z;
            body.Drag = ReadF32(world, baseOffset + PhysicsGpuAbi.BodyDragOffset) + ReadF32(row, PhysicsGpuAbi.AmbientDragOffset);
        }
    }

    private void CommitIntegrity(Span<byte> world, PhysicsWorldLayout layout, uint ordinal)
    {
        if (layout.IntegrityObservers == 0) return;
        _integritySamples.Clear();
        foreach (var contact in _contacts)
            _integritySamples.Add(new(new(contact.ColA.Id), new(contact.ColB.Id), -contact.RelVel, contact.LambdaN));
        for (var i = 0; i < layout.IntegrityObservers; i++)
        {
            var row = world.Slice(layout.IntegrityObserverOffset(i), PhysicsGpuAbi.IntegrityObserverBytes);
            if ((IntegrityPhase)ReadU32(row, PhysicsGpuAbi.IntegrityPhaseOffset) == IntegrityPhase.Broken) continue;
            var collider = _colliderPool[(int)ReadU32(row, PhysicsGpuAbi.IntegrityColliderOffset)];
            var impulse = _integrityMeasure.Measure(CollectionsMarshal.AsSpan(_integritySamples), new(collider.Id),
                ReadF32(row, PhysicsGpuAbi.IntegritySpeedOffset));
            if (!ContactIntegrity.Ruptures(impulse, ReadF32(row, PhysicsGpuAbi.IntegrityThresholdOffset))) continue;
            WriteU32(row, PhysicsGpuAbi.IntegrityPhaseOffset, (uint)IntegrityPhase.Broken);
            WakeAround(collider, WakeCause.Removal);
            WriteU32(row, PhysicsGpuAbi.IntegrityOrdinalOffset, ordinal);
            WriteF32(row, PhysicsGpuAbi.IntegrityEventPhaseOffset, 0);
            var gas = layout.GasStoreOffset((int)ReadU32(row, PhysicsGpuAbi.IntegrityStoreOffset));
            WriteU32(world, gas + PhysicsGpuAbi.GasOutletOffset, (uint)GasOutletPhase.Open);
        }
    }
}
