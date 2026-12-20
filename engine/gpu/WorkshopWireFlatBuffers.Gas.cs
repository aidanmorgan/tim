using System;
using Google.FlatBuffers;
using W = CuriousContraptions.Wire;

namespace CuriousContraptions.Gpu;

public static partial class WorkshopWireFlatBuffers
{

    private static VectorOffset EncodeGasStores(FlatBufferBuilder builder, ReadOnlySpan<GasStoreDeclaration> values)
    {
        W.CompiledSceneRecord.StartGasStoresVector(builder, values.Length);
        for (var i = values.Length - 1; i >= 0; i--)
        {
            var v = values[i];
            W.GasStoreDeclarationRecord.CreateGasStoreDeclarationRecord(builder, v.Id.Value, v.Body.Value, v.Material.R, v.Material.Cv, v.Material.MinimumTemperature,
                v.Material.MaximumTemperature, v.Material.MaximumDensity, v.Material.MaximumPressure,
                v.Reference.Mass, v.Reference.Volume, v.Reference.Energy, v.BoundaryPressure, v.GaugePressure, v.Conductance);
        }
        return builder.EndVector();
    }

    private static GasStoreDeclaration[] DecodeGasStores(W.CompiledSceneRecord scene)
    {
        var values = new GasStoreDeclaration[scene.GasStoresLength];
        for (var i = 0; i < values.Length; i++)
        {
            var r = scene.GasStores(i)!.Value;
            values[i] = new(new(r.Id), new(r.Body), new(r.GasR, r.GasCv, r.MinimumTemperature, r.MaximumTemperature, r.MaximumDensity, r.MaximumPressure),
                new(r.ReferenceMass, r.ReferenceVolume, r.ReferenceEnergy), r.BoundaryPressure, r.GaugePressure, r.Conductance);
        }
        return values;
    }

    private static VectorOffset EncodeGasShapes(FlatBufferBuilder builder, ReadOnlySpan<GasShapeDeclaration> values)
    {
        W.CompiledSceneRecord.StartGasShapesVector(builder, values.Length);
        for (var i = values.Length - 1; i >= 0; i--)
        {
            var v = values[i];
            W.GasShapeDeclarationRecord.CreateGasShapeDeclarationRecord(builder, v.Store.Value, v.Collider.Value, v.DryRadius);
        }
        return builder.EndVector();
    }

    private static GasShapeDeclaration[] DecodeGasShapes(W.CompiledSceneRecord scene)
    {
        var values = new GasShapeDeclaration[scene.GasShapesLength];
        for (var i = 0; i < values.Length; i++)
        {
            var r = scene.GasShapes(i)!.Value;
            values[i] = new(new(r.Store), new(r.Collider), r.DryRadius);
        }
        return values;
    }

    private static VectorOffset EncodeInventoryMasses(FlatBufferBuilder builder, ReadOnlySpan<InventoryMassDeclaration> values)
    {
        W.CompiledSceneRecord.StartInventoryMassesVector(builder, values.Length);
        for (var i = values.Length - 1; i >= 0; i--)
        {
            var v = values[i];
            W.InventoryMassDeclarationRecord.CreateInventoryMassDeclarationRecord(builder, v.Body.Value, v.DryMass);
        }
        return builder.EndVector();
    }

    private static InventoryMassDeclaration[] DecodeInventoryMasses(W.CompiledSceneRecord scene)
    {
        var values = new InventoryMassDeclaration[scene.InventoryMassesLength];
        for (var i = 0; i < values.Length; i++)
        {
            var r = scene.InventoryMasses(i)!.Value;
            values[i] = new(new(r.Body), r.DryMass);
        }
        return values;
    }

    private static VectorOffset EncodeAmbientLoads(FlatBufferBuilder builder, ReadOnlySpan<AmbientLoadDeclaration> values)
    {
        W.CompiledSceneRecord.StartAmbientLoadsVector(builder, values.Length);
        for (var i = values.Length - 1; i >= 0; i--)
        {
            var v = values[i];
            W.AmbientLoadDeclarationRecord.CreateAmbientLoadDeclarationRecord(builder, v.Body.Value, v.InventoryFraction?.Value ?? 0, v.Acceleration.X, v.Acceleration.Y, v.Acceleration.Z, v.LinearDrag);
        }
        return builder.EndVector();
    }

    private static AmbientLoadDeclaration[] DecodeAmbientLoads(W.CompiledSceneRecord scene)
    {
        var values = new AmbientLoadDeclaration[scene.AmbientLoadsLength];
        for (var i = 0; i < values.Length; i++)
        {
            var r = scene.AmbientLoads(i)!.Value;
            values[i] = new(new(r.Body), new(r.AccelerationX, r.AccelerationY, r.AccelerationZ), r.LinearDrag, r.InventoryStore == 0 ? null : new GasStoreId(r.InventoryStore));
        }
        return values;
    }

    private static VectorOffset EncodeIntegrityObservers(FlatBufferBuilder builder, ReadOnlySpan<ContactIntegrityDeclaration> values)
    {
        var rows = new Offset<W.IntegrityDeclarationRecord>[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            var v = values[i];
            var colliders = W.IntegrityDeclarationRecord.CreateCollidersVector(builder, v.Colliders.Select(c => c.Value).ToArray());
            W.IntegrityDeclarationRecord.StartIntegrityDeclarationRecord(builder);
            W.IntegrityDeclarationRecord.AddId(builder, v.Id.Value);
            W.IntegrityDeclarationRecord.AddOwner(builder, v.Owner.Value);
            W.IntegrityDeclarationRecord.AddColliders(builder, colliders);
            W.IntegrityDeclarationRecord.AddStore(builder, v.Store?.Value);
            W.IntegrityDeclarationRecord.AddThreshold(builder, v.Threshold);
            W.IntegrityDeclarationRecord.AddMinimumApproachSpeed(builder, v.MinimumApproachSpeed);
            W.IntegrityDeclarationRecord.AddRepeat(builder, (uint)v.Repeat);
            rows[i] = W.IntegrityDeclarationRecord.EndIntegrityDeclarationRecord(builder);
        }
        return W.CompiledSceneRecord.CreateIntegrityObserversVector(builder, rows);
    }

    private static ContactIntegrityDeclaration[] DecodeIntegrityObservers(W.CompiledSceneRecord scene)
    {
        var values = new ContactIntegrityDeclaration[scene.IntegrityObserversLength];
        for (var i = 0; i < values.Length; i++)
        {
            var r = scene.IntegrityObservers(i)!.Value;
            var colliders = System.Collections.Immutable.ImmutableArray.CreateBuilder<GpuColliderId>(r.CollidersLength);
            for (var c = 0; c < r.CollidersLength; c++) colliders.Add(new(r.Colliders(c)));
            values[i] = new(new(r.Id), new(r.Owner), colliders.MoveToImmutable(),
                r.Store is { } store ? new GasStoreId(store) : null, r.Threshold, r.MinimumApproachSpeed, ObservationEnum<IntegrityRepeat>(r.Repeat));
        }
        return values;
    }

    private static VectorOffset EncodeContactTouches(FlatBufferBuilder builder, ReadOnlySpan<ContactTouchDeclaration> values)
    {
        var rows = new Offset<W.ContactTouchDeclarationRecord>[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            var v = values[i];
            var colliders = W.ContactTouchDeclarationRecord.CreateCollidersVector(builder, v.Colliders.Select(c => c.Value).ToArray());
            var targets = EncodeCapabilityBodyTargetSetRecord(builder, v.Targets);
            W.ContactTouchDeclarationRecord.StartContactTouchDeclarationRecord(builder);
            W.ContactTouchDeclarationRecord.AddId(builder, v.Id.Value);
            W.ContactTouchDeclarationRecord.AddOwner(builder, v.Owner.Value);
            W.ContactTouchDeclarationRecord.AddColliders(builder, colliders);
            W.ContactTouchDeclarationRecord.AddTargets(builder, targets);
            W.ContactTouchDeclarationRecord.AddTolerance(builder, v.Tolerance);
            rows[i] = W.ContactTouchDeclarationRecord.EndContactTouchDeclarationRecord(builder);
        }
        return W.CompiledSceneRecord.CreateContactTouchesVector(builder, rows);
    }

    private static ContactTouchDeclaration[] DecodeContactTouches(W.CompiledSceneRecord scene)
    {
        var values = new ContactTouchDeclaration[scene.ContactTouchesLength];
        for (var i = 0; i < values.Length; i++)
        {
            var r = scene.ContactTouches(i)!.Value;
            var colliders = System.Collections.Immutable.ImmutableArray.CreateBuilder<GpuColliderId>(r.CollidersLength);
            for (var c = 0; c < r.CollidersLength; c++) colliders.Add(new(r.Colliders(c)));
            values[i] = new(new(r.Id), new(r.Owner), colliders.MoveToImmutable(),
                DecodeCapabilityBodyTargetSetRecord(Required(r.Targets, "Targets")), r.Tolerance);
        }
        return values;
    }
}
