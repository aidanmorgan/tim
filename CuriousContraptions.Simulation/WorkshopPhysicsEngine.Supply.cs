using System;
using System.Collections.Generic;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Simulation;

internal sealed partial class WorkshopPhysicsEngine
{
    private float[] _sourceRatings = [], _laneRequests = [], _laneGrants = [], _driveLanes = [];
    private readonly List<(ulong Consumer, float Request)> _sourceLanes = [];

    /// <summary>Validate declared supply lanes, then install this tick's drive targets and fresh debit counters.</summary>
    private void PrepareTickSupply(Span<byte> span, PhysicsWorldLayout layout, PhysicsTickInputs inputs)
    {
        var supplyCount = layout.ElectricalSources;
        Span<bool> driven = Scratch(ref _drivenSlots, layout.Prismatics + layout.Revolutes);
        for (var p = 0; p < layout.Prismatics; p++)
            driven[p] = (PrismaticDriveKind)ReadU32(span, layout.PrismaticOffset(p) + PhysicsGpuAbi.PrismaticDriveKindOffset) == PrismaticDriveKind.Supplied;
        var revoluteDrives = 0;
        for (var r = 0; r < layout.Revolutes; r++)
        {
            driven[layout.Prismatics + r] = (RevoluteDriveKind)ReadU32(span, layout.RevoluteOffset(r) + PhysicsGpuAbi.RevoluteDriveKindOffset) == RevoluteDriveKind.Supplied;
            if (driven[layout.Prismatics + r]) revoluteDrives++;
        }
        Span<bool> timed = Scratch(ref _timedTransmissions, layout.MechanicalTransmissions);
        for (var t = 0; t < layout.MechanicalTransmissions; t++)
            timed[t] = ReadF32(span, layout.MechanicalTransmissionOffset(t) + PhysicsGpuAbi.MechanicalTransmissionCloseSecondsOffset) > 0f;
        inputs.Validate(supplyCount, driven, revoluteDrives, timed);
        ValidatePrismaticCommands(span, layout, inputs);
        if (inputs.AirflowEnabled is null || inputs.AirflowEnabled.Length != layout.AirflowSources)
            throw new ArgumentException("Airflow enable table differs from the admitted source population.");
        if (inputs.StorageRoutes is null || inputs.StorageRoutes.Length != layout.ElectricalBindings)
            throw new ArgumentException("Physics storage eligibility differs from admitted routes.");
        // engine-revolute-drive-target: each driven revolute commits this tick's target before its substeps. The world's revolutes and
        // the compiled drive table are both in joint identity order, so a driven revolute's rank among the driven ones is its drive index.
        // The committed target obeys the declaration's one rule, within its rated speed (ENGINE-ROW-KERNEL), refused before any step.
        for (int r = 0, drive = 0; r < layout.Revolutes; r++)
        {
            if (!driven[layout.Prismatics + r]) continue;
            var target = inputs.DriveTarget[drive++];
            (PhysicsGpuAbi.ReadRevoluteDrive(span, r)!.Value with { TargetSpeed = target }).Validate(PhysicsGpuAbi.ReadRevolute(span, r));
            WriteF32(span, layout.RevoluteOffset(r) + PhysicsGpuAbi.RevoluteDriveTargetSpeedOffset, target);
        }
        PrepareEnergyCommit(span, layout);
    }

    /// <summary>The tick's supply step (L2T; Multi-Domain §1, dt-scaled grants and drive request): for each electrical source in slot
    /// order, one proportional reservation (<see cref="ElectricalSupply.Reserve"/>) of min(P × <paramref name="seconds"/>, its balance)
    /// over its request lanes: each storage route it charges (its headroom, at most the store's charge power × the tick), each enabled
    /// airflow source it feeds (its power rating × the tick) and each drive whose route to it is closed (its share of the drive's
    /// request, <see cref="DriveRequest.Split"/> over its paying sources by rated power). Storage is credited at once; each other lane's
    /// grant is spent across the tick's substeps through <see cref="LedgerProvision"/> and paid at L8 from what the ledger debits.</summary>
    private void GrantTickSupply(Span<byte> world, PhysicsWorldLayout layout, PhysicsTickInputs inputs, float seconds)
    {
        _ledgerProvision.BeginTick();
        var ratings = Scratch(ref _sourceRatings, layout.ElectricalSources);
        for (var s = 0; s < ratings.Length; s++)
            ratings[s] = ReadF32(world, layout.ElectricalSourceOffset(s) + PhysicsGpuAbi.ElectricalSourceMaximumPowerOffset);
        var slots = layout.Prismatics + layout.Revolutes;
        for (var supply = 0; supply < layout.ElectricalSources; supply++)
        {
            var offset = layout.ElectricalSourceOffset(supply);
            var enabled = inputs.SourceEnable[supply];
            WriteU32(world, offset + PhysicsGpuAbi.ElectricalSourceEnableOffset, (uint)enabled);
            CollectStorageRequests(world, layout, inputs, supply);
            _sourceLanes.Clear();
            for (var source = 0; source < layout.AirflowSources; source++)
            {
                var row = world.Slice(layout.AirflowSourceOffset(source), PhysicsGpuAbi.AirflowSourceBytes);
                if (inputs.AirflowEnabled[source] &&
                    (ContinuousWorkInputKind)ReadU32(row, PhysicsGpuAbi.AirflowInputKindOffset) == ContinuousWorkInputKind.Electrical &&
                    ReadU32(row, PhysicsGpuAbi.AirflowElectricalOffset) == supply)
                    _sourceLanes.Add((AirflowStep.Lane(source), ReadF32(row, PhysicsGpuAbi.AirflowPowerOffset) * seconds));
            }
            for (var slot = 0; slot < slots; slot++)
            {
                var paying = inputs.DriveSources[slot];
                var k = Array.IndexOf(paying, supply);
                if (k < 0) continue;
                var lanes = Scratch(ref _driveLanes, paying.Length);
                DriveRequest.Split(DriveSlotRequest(layout, slot, seconds), paying, ratings, lanes);
                _sourceLanes.Add((DriveSlotConsumer(layout, slot), lanes[k]));
            }
            var storage = _storeIndices.Count;
            var requests = Scratch(ref _laneRequests, storage + _sourceLanes.Count);
            var grants = Scratch(ref _laneGrants, requests.Length);
            for (var i = 0; i < storage; i++)
            {
                var store = _storeIndices[i];
                requests[i] = MathF.Min(StoreBalance(world, store).Headroom(ReadF32(world, store + PhysicsGpuAbi.EnergyStoreCapacityOffset)),
                    ReadF32(world, store + PhysicsGpuAbi.EnergyStorePowerOffset) * seconds);
            }
            for (var k = 0; k < _sourceLanes.Count; k++) requests[storage + k] = _sourceLanes[k].Request;
            ElectricalSupply.Reserve(enabled, MathF.Min(SourceBalance(world, offset).Available, ratings[supply] * seconds), requests, grants);
            for (var i = 0; i < storage; i++)
            {
                var accepted = MathF.Min(grants[i], SourceBalance(world, offset).Available);
                StoreCredit(world, _storeIndices[i], accepted);
                SourcePayment(world, offset, accepted);
            }
            for (var k = 0; k < _sourceLanes.Count; k++) _ledgerProvision.Grant(_sourceLanes[k].Consumer, supply, grants[storage + k]);
        }
    }

    private static void ValidatePrismaticCommands(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, PhysicsTickInputs inputs)
    {
        if (inputs.PrismaticCommands is null) throw new ArgumentException("Missing prismatic command table.");
        var supplied = new HashSet<PrismaticConstraintId>();
        foreach (var command in inputs.PrismaticCommands)
            if (!Enum.IsDefined(command.Command) || !supplied.Add(command.Joint))
                throw new ArgumentException("Duplicate or undefined prismatic command.");
        for (var index = 0; index < layout.Prismatics; index++)
        {
            var drive = PhysicsGpuAbi.ReadPrismaticDrive(world, index);
            if (drive is { Selection: PrismaticTargetSelection.Directional } directional && !supplied.Remove(directional.Joint))
                throw new ArgumentException("Missing directional prismatic command.");
        }
        if (supplied.Count != 0) throw new ArgumentException("Prismatic command names no directional drive.");
    }

    /// <summary>Drive slot <paramref name="slot"/>'s request for a tick of <paramref name="seconds"/> s (<see cref="DriveRequest.Request"/>):
    /// a prismatic drive's force, power and speed ratings, or a revolute drive's torque and maximum speed (no power rating).</summary>
    private float DriveSlotRequest(PhysicsWorldLayout layout, int slot, float seconds)
    {
        if (slot < layout.Prismatics)
        {
            var drive = _joints[slot].Drive;
            return DriveRequest.Request(drive.MaxEffort, drive.MaxPower, drive.MaxSpeed, seconds);
        }
        var hinge = _revoluteJoints[slot - layout.Prismatics];
        return DriveRequest.Request(hinge.DriveMaxTorque, float.PositiveInfinity, hinge.DriveMaxSpeed, seconds);
    }

    /// <summary>Drive slot <paramref name="slot"/>'s consumer handle, its drive row's source handle (prismatic slots first).</summary>
    private static ulong DriveSlotConsumer(PhysicsWorldLayout layout, int slot) => slot < layout.Prismatics
        ? JointRowAssembly.Source(JointSourceKind.Prismatic, slot)
        : JointRowAssembly.Source(JointSourceKind.Revolute, slot - layout.Prismatics);

    private void CollectStorageRequests(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, PhysicsTickInputs inputs, int supply)
    {
        _storeIndices.Clear();
        for (var route = 0; route < layout.ElectricalBindings; route++)
        {
            var binding = layout.ElectricalBindingOffset(route);
            if (!inputs.StorageRoutes[route] || ReadU32(world, binding + PhysicsGpuAbi.ElectricalBindingSourceOffset) != supply) continue;
            _storeIndices.Add(layout.EnergyStoreOffset((int)ReadU32(world, binding + PhysicsGpuAbi.ElectricalBindingStorageOffset)));
        }
        // Store rows are in exact identity order, independent of route declaration order.
        _storeIndices.Sort();
    }
}
