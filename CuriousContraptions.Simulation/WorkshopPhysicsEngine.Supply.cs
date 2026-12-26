using System;
using System.Collections.Generic;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Simulation;

internal sealed partial class WorkshopPhysicsEngine
{
    private float[] _sourceRatings = [], _laneRequests = [], _laneGrants = [], _driveLanes = [], _sourceLeftover = [];
    private float[] _driveShares = [], _driveGrants = [], _unmetShares = [], _slotUnmet = [], _eligibleShares = [];
    private int[] _driveLaneStart = [], _laneSlot = [], _eligibleSources = [];
    private int[] _sourceLaneStart = [], _sourceLaneFill = [], _sourceLaneList = [];
    private readonly List<(ulong Consumer, float Request, int Lane)> _sourceLanes = [];
    private readonly List<int> _drawRows = [];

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
        inputs.Validate(supplyCount, driven, layout.EnergyStores, revoluteDrives, timed);
        ValidatePrismaticCommands(span, layout, inputs);
        if (inputs.AirflowEnabled is null || inputs.AirflowEnabled.Length != layout.AirflowSources)
            throw new ArgumentException("Airflow enable table differs from the admitted source population.");
        if (inputs.StorageRoutes is null || inputs.StorageRoutes.Length != layout.ElectricalBindings)
            throw new ArgumentException("Physics storage eligibility differs from admitted routes.");
        if (inputs.StandingDrawRoutes is null || inputs.StandingDrawRoutes.Length != layout.StandingDraws)
            throw new ArgumentException("Physics standing-draw eligibility differs from admitted draws.");
        // engine-revolute-drive-target: each driven revolute commits this tick's target before its substeps. The world's revolutes and
        // the compiled drive table are both in joint identity order, so a driven revolute's rank among the driven ones is its drive index.
        // The committed target obeys the declaration's one rule, within its rated speed (ENGINE-ROW-KERNEL), refused before any step.
        for (int r = 0, drive = 0; r < layout.Revolutes; r++)
        {
            if (!driven[layout.Prismatics + r]) continue;
            var target = inputs.DriveTarget[drive++];
            (PhysicsGpuAbi.ReadRevoluteDrive(span, layout, r)!.Value with { TargetSpeed = target }).Validate(PhysicsGpuAbi.ReadRevolute(span, layout, r));
            WriteF32(span, layout.RevoluteOffset(r) + PhysicsGpuAbi.RevoluteDriveTargetSpeedOffset, target);
        }
        PrepareEnergyCommit(span, layout);
    }

    /// <summary>The tick's supply step (L2T; Multi-Domain §1, dt-scaled grants and drive request): for each electrical source in slot
    /// order, one proportional reservation (<see cref="ElectricalSupply.Reserve"/>) of min(P × <paramref name="seconds"/>, its balance)
    /// over its request lanes: each storage route it charges (its headroom, at most the store's charge power × the tick), each standing
    /// draw whose route is powered (its power × the tick; D5), each enabled airflow source it feeds (its power rating × the tick) and each
    /// drive whose route to it is closed (its share of the drive's request, <see cref="DriveRequest.Split"/> over its paying sources by
    /// rated power). An empty source offers nothing. Then the part
    /// of each drive's request its sources could not grant goes to its sources that still offer something, by water-filling under the
    /// same reservation rule (<see cref="ReSplitUnmetShares"/>; Multi-Domain §1, unmet share). Storage is credited at once, and a standing
    /// draw commits its grant at once, which the source pays up to what it holds; each other lane's grant is spent across the tick's substeps through
    /// <see cref="LedgerProvision"/> and paid at L8 from what the ledger debits. A drive whose closed route reaches a powered store node
    /// also names that store (<see cref="PhysicsTickInputs.DriveStores"/>) as its row's store payer (D1).</summary>
    private void GrantTickSupply(Span<byte> world, PhysicsWorldLayout layout, PhysicsTickInputs inputs, float seconds)
    {
        _ledgerProvision.BeginTick();
        var ratings = Scratch(ref _sourceRatings, layout.ElectricalSources);
        for (var s = 0; s < ratings.Length; s++)
            ratings[s] = ReadF32(world, layout.ElectricalSourceOffset(s) + PhysicsGpuAbi.ElectricalSourceMaximumPowerOffset);
        var slots = layout.Prismatics + layout.Revolutes;
        var leftover = Scratch(ref _sourceLeftover, layout.ElectricalSources);
        Scratch(ref _shaftLaneDraws, layout.ElectricalSources);
        IndexDriveLanes(inputs, slots, layout.ElectricalSources);
        for (var draw = 0; draw < layout.StandingDraws; draw++)
            WriteF32(world, layout.StandingDrawOffset(draw) + PhysicsGpuAbi.StandingDrawDebitOffset, 0f);
        for (var supply = 0; supply < layout.ElectricalSources; supply++)
        {
            var offset = layout.ElectricalSourceOffset(supply);
            var enabled = inputs.SourceEnable[supply];
            WriteU32(world, offset + PhysicsGpuAbi.ElectricalSourceEnableOffset, (uint)enabled);
            CollectStorageRequests(world, layout, inputs, supply);
            CollectStandingDraws(layout, inputs, supply, world);
            _sourceLanes.Clear();
            for (var source = 0; source < layout.AirflowSources; source++)
            {
                var row = world.Slice(layout.AirflowSourceOffset(source), PhysicsGpuAbi.AirflowSourceBytes);
                if (inputs.AirflowEnabled[source] &&
                    ContinuousWorkInputs.PaysFromSupply((ContinuousWorkInputKind)ReadU32(row, PhysicsGpuAbi.AirflowInputKindOffset)) &&
                    ReadU32(row, PhysicsGpuAbi.AirflowElectricalOffset) == supply)
                    _sourceLanes.Add((AirflowStep.Lane(source), ReadF32(row, PhysicsGpuAbi.AirflowPowerOffset) * seconds, -1));
            }
            for (var j = _sourceLaneStart[supply]; j < _sourceLaneStart[supply + 1]; j++)
            {
                var lane = _sourceLaneList[j];
                var slot = _laneSlot[lane];
                var paying = inputs.DriveSources[slot];
                var lanes = Scratch(ref _driveLanes, paying.Length);
                DriveRequest.Split(DriveSlotRequest(layout, slot, seconds), paying, ratings, lanes);
                _sourceLanes.Add((DriveSlotConsumer(layout, slot), lanes[lane - _driveLaneStart[slot]], lane));
            }
            var storage = _storeIndices.Count;
            var paidAtGrant = storage + _drawRows.Count;
            var requests = Scratch(ref _laneRequests, paidAtGrant + _sourceLanes.Count);
            var grants = Scratch(ref _laneGrants, requests.Length);
            for (var i = 0; i < storage; i++)
            {
                var store = _storeIndices[i];
                requests[i] = MathF.Min(StoreBalance(world, store).Headroom(ReadF32(world, store + PhysicsGpuAbi.EnergyStoreCapacityOffset)),
                    ReadF32(world, store + PhysicsGpuAbi.EnergyStorePowerOffset) * seconds);
            }
            for (var d = 0; d < _drawRows.Count; d++)
                requests[storage + d] = ReadF32(world, _drawRows[d] + PhysicsGpuAbi.StandingDrawPowerOffset) * seconds;
            for (var k = 0; k < _sourceLanes.Count; k++) requests[paidAtGrant + k] = _sourceLanes[k].Request;
            var offer = Offer(world, offset, ratings[supply] * seconds);
            ElectricalSupply.Reserve(enabled, offer, requests, grants);
            for (var i = 0; i < storage; i++)
                StoreCredit(world, _storeIndices[i], SourcePayment(world, offset, grants[i]));
            // A standing draw commits its grant, so draws that add up to a source's rating each read their whole rating. The source still
            // pays no more than it holds. The two differ by the allocator's own rounding at most, because it grants no more than the offer
            // apart from that, and nothing else spends the source between its offer and these payments.
            for (var d = 0; d < _drawRows.Count; d++)
            {
                SourcePayment(world, offset, grants[storage + d]);
                WriteF32(world, _drawRows[d] + PhysicsGpuAbi.StandingDrawDebitOffset, grants[storage + d]);
            }
            // Only a drive's paying sources' leftovers are read, and the tick inputs refuse a disabled source on a paying list.
            leftover[supply] = Leftover(offer, requests, grants);
            for (var k = 0; k < _sourceLanes.Count; k++)
            {
                var (consumer, request, lane) = _sourceLanes[k];
                if (lane < 0) _ledgerProvision.Grant(consumer, supply, grants[paidAtGrant + k]);
                else (_driveShares[lane], _driveGrants[lane]) = (request, grants[paidAtGrant + k]);
            }
        }
        ReSplitUnmetShares(inputs, slots, ratings, leftover);
        for (var slot = 0; slot < slots; slot++)
        {
            var paying = inputs.DriveSources[slot];
            for (var k = 0; k < paying.Length; k++)
                _ledgerProvision.Grant(DriveSlotConsumer(layout, slot), paying[k], _driveGrants[_driveLaneStart[slot] + k]);
            if (inputs.DriveStores[slot] >= 0) _ledgerProvision.Store(DriveSlotConsumer(layout, slot), inputs.DriveStores[slot]);
        }
    }

    /// <summary>Numbers every (drive slot, paying source) lane: slot <c>s</c>'s lanes start at <c>_driveLaneStart[s]</c>, one per
    /// paying source in <see cref="PhysicsTickInputs.DriveSources"/> order, and lane <c>l</c> belongs to slot <c>_laneSlot[l]</c>;
    /// source <c>s</c>'s lanes, in slot order, are <c>_sourceLaneList[_sourceLaneStart[s].._sourceLaneStart[s + 1]]</c>. Each lane's
    /// share, grant and re-split share start at 0.</summary>
    private void IndexDriveLanes(PhysicsTickInputs inputs, int slots, int sources)
    {
        var start = Scratch(ref _driveLaneStart, slots);
        var lanes = 0;
        for (var slot = 0; slot < slots; slot++) (start[slot], lanes) = (lanes, lanes + inputs.DriveSources[slot].Length);
        var owner = Scratch(ref _laneSlot, lanes);
        for (var slot = 0; slot < slots; slot++) owner.Slice(start[slot], inputs.DriveSources[slot].Length).Fill(slot);
        var first = Scratch(ref _sourceLaneStart, sources + 1);
        for (var slot = 0; slot < slots; slot++) foreach (var source in inputs.DriveSources[slot]) first[source + 1]++;
        for (var source = 0; source < sources; source++) first[source + 1] += first[source];
        var fill = Scratch(ref _sourceLaneFill, sources);
        var list = Scratch(ref _sourceLaneList, lanes);
        for (var slot = 0; slot < slots; slot++)
            for (var k = 0; k < inputs.DriveSources[slot].Length; k++)
                list[first[inputs.DriveSources[slot][k]] + fill[inputs.DriveSources[slot][k]]++] = start[slot] + k;
        Scratch(ref _driveShares, lanes);
        Scratch(ref _driveGrants, lanes);
        Scratch(ref _unmetShares, lanes);
    }

    /// <summary>The unmet-share re-split (Multi-Domain §1, unmet share) at grant time, by water-filling: each drive's unmet amount, the
    /// sum over its lanes of share minus first grant, is split by rated power (<see cref="DriveRequest.Split"/>) over its paying sources
    /// that still offer something (<paramref name="leftover"/>, see <see cref="Leftover"/>), and each source reserves its leftover over
    /// the shares split to it (<see cref="ElectricalSupply.Reserve"/>). Rounds repeat while a drive's request is unmet and the last
    /// round granted something, at most one round per source: a round either meets every share split to a source or is supply-limited
    /// there, which drains that source to exactly 0. A grant only grows, and no lane is added or re-split later.</summary>
    private void ReSplitUnmetShares(PhysicsTickInputs inputs, int slots, ReadOnlySpan<float> ratings, Span<float> leftover)
    {
        var unmet = Scratch(ref _slotUnmet, slots);
        for (var slot = 0; slot < slots; slot++)
            for (int k = 0, start = _driveLaneStart[slot]; k < inputs.DriveSources[slot].Length; k++)
                unmet[slot] += MathF.Max(0f, _driveShares[start + k] - _driveGrants[start + k]);
        for (var round = 0; round < leftover.Length; round++)
        {
            if (!SplitUnmet(inputs, slots, ratings, leftover, unmet)) return;
            var granted = 0f;
            for (var source = 0; source < leftover.Length; source++) granted += ReserveUnmetShares(inputs, source, leftover, unmet);
            if (granted <= 0f) return;
        }
    }

    /// <summary>One water-filling round's split: each drive with an unmet amount splits it by rated power over its paying sources whose
    /// leftover is above 0, written to those lanes' re-split shares (every other lane's is 0). Returns whether any lane received one.</summary>
    private bool SplitUnmet(PhysicsTickInputs inputs, int slots, ReadOnlySpan<float> ratings, ReadOnlySpan<float> leftover,
        ReadOnlySpan<float> unmet)
    {
        _unmetShares.AsSpan().Clear();
        var split = false;
        for (var slot = 0; slot < slots; slot++)
        {
            var paying = inputs.DriveSources[slot];
            if (unmet[slot] <= 0f) continue;
            var eligible = Scratch(ref _eligibleSources, paying.Length);
            var count = 0;
            foreach (var source in paying)
                if (leftover[source] > 0f) eligible[count++] = source;
            if (count == 0) continue;
            var shares = Scratch(ref _eligibleShares, count);
            DriveRequest.Split(unmet[slot], eligible[..count], ratings, shares);
            for (int k = 0, e = 0; k < paying.Length && e < count; k++)
                if (paying[k] == eligible[e]) _unmetShares[_driveLaneStart[slot] + k] = shares[e++];
            split = true;
        }
        return split;
    }

    /// <summary>Source slot <paramref name="source"/>'s reservation in one water-filling round: its leftover over the re-split shares
    /// on its lanes, each lane's added grant summed into its grant and taken from its drive's unmet amount; the source's leftover
    /// becomes <see cref="Leftover"/> of this reservation. Returns what it granted.</summary>
    private float ReserveUnmetShares(PhysicsTickInputs inputs, int source, Span<float> leftover, Span<float> unmet)
    {
        _sourceLanes.Clear();
        if (leftover[source] <= 0f) return 0f;
        for (var j = _sourceLaneStart[source]; j < _sourceLaneStart[source + 1]; j++)
        {
            var lane = _sourceLaneList[j];
            if (_unmetShares[lane] > 0f) _sourceLanes.Add((0UL, _unmetShares[lane], lane));
        }
        if (_sourceLanes.Count == 0) return 0f;
        var requests = Scratch(ref _laneRequests, _sourceLanes.Count);
        var grants = Scratch(ref _laneGrants, requests.Length);
        for (var k = 0; k < requests.Length; k++) requests[k] = _sourceLanes[k].Request;
        ElectricalSupply.Reserve(inputs.SourceEnable[source], leftover[source], requests, grants);
        var granted = 0f;
        for (var k = 0; k < requests.Length; k++)
        {
            var lane = _sourceLanes[k].Lane;
            _driveGrants[lane] += grants[k];
            unmet[_laneSlot[lane]] = MathF.Max(0f, unmet[_laneSlot[lane]] - grants[k]);
            granted += grants[k];
        }
        leftover[source] = Leftover(leftover[source], requests, grants);
        return granted;
    }

    /// <summary>What <paramref name="offer"/> has left after one reservation of it over <paramref name="requests"/> (Multi-Domain §1,
    /// unmet share): exactly 0 when the reservation was supply-limited, its requests summing to at least the offer, since it then
    /// granted the whole offer and a rounding residue of the proportional grant must not keep the source in later rounds; otherwise
    /// the offer less its <paramref name="grants"/>.</summary>
    private static float Leftover(float offer, ReadOnlySpan<float> requests, ReadOnlySpan<float> grants)
    {
        var (requested, granted) = (0f, 0f);
        for (var i = 0; i < requests.Length; i++) (requested, granted) = (requested + requests[i], granted + grants[i]);
        return requested >= offer ? 0f : MathF.Max(0f, offer - granted);
    }

    /// <summary>The tick budget the source at <paramref name="offset"/> offers its lanes, by its payment row
    /// (<see cref="ElectricalSourcePaymentRoute.Offer"/>): a store-paid source min(P × the tick, its balance), or nothing below its
    /// minimum payable work (Multi-Domain §1, empty source); a shaft-paid source its committed collected work, at most P × the tick
    /// (ENGINE-SUPPLY-SHAFT-SOURCE S2); an unlimited source P × the tick.</summary>
    private static float Offer(ReadOnlySpan<byte> world, int offset, float allowance)
        => SourceRoute(world, offset).Offer(SourceBalance(world, offset),
            ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceCapacityOffset), allowance,
            ReadF32(world, offset + PhysicsGpuAbi.ElectricalSourceShaftCollectedOffset));

    private static void ValidatePrismaticCommands(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, PhysicsTickInputs inputs)
    {
        if (inputs.PrismaticCommands is null) throw new ArgumentException("Missing prismatic command table.");
        var supplied = new HashSet<PrismaticConstraintId>();
        foreach (var command in inputs.PrismaticCommands)
            if (!ClosedSet.IsDefined(command.Command) || !supplied.Add(command.Joint))
                throw new ArgumentException("Duplicate or undefined prismatic command.");
        for (var index = 0; index < layout.Prismatics; index++)
        {
            var drive = PhysicsGpuAbi.ReadPrismaticDrive(world, layout, index);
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

    /// <summary>The rows of source slot <paramref name="sourceSlot"/>'s standing draws whose routes are powered this tick (D5), in
    /// binding order.</summary>
    private void CollectStandingDraws(PhysicsWorldLayout layout, PhysicsTickInputs inputs, int sourceSlot, ReadOnlySpan<byte> world)
    {
        _drawRows.Clear();
        for (var draw = 0; draw < layout.StandingDraws; draw++)
        {
            var row = layout.StandingDrawOffset(draw);
            if (inputs.StandingDrawRoutes[draw] && ReadU32(world, row + PhysicsGpuAbi.StandingDrawSourceOffset) == sourceSlot) _drawRows.Add(row);
        }
    }
}
