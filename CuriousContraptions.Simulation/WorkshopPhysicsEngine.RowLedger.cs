using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Simulation;

internal sealed partial class WorkshopPhysicsEngine
{
    private readonly List<ContactWorkMark> _contactWorkMarks = [];
    private ImmutableDictionary<WorkPairKey, ContactWorkOccurrence>.Builder _rowWorks = null!;

    /// <summary>Keeps the carried row state the committed candidate ended with (the device committed it): the table's rows and
    /// their warm values, the capture reactions, the chamber departures, the shaft allowances, D8's watched values, the wake requests and
    /// contacts its last substep left and the stored islands.</summary>
    internal void KeepCarriedState()
    {
        _rowTable.Keep();
        _captureReactions.Keep();
        _chamberDepartures.Keep();
        _shaftAllowances.Keep();
        _sleepRows.Keep();
        _wakes.Keep();
        _committedContacts.Clear();
        _committedContacts.AddRange(_contacts);
        _resting.Keep();
    }

    /// <summary>Rolls the carried row state back to the last committed tick (the device discarded the candidate). The candidate's
    /// <c>ContactWork</c> releases need no roll-back: the next tick's prologue rebuilds the release reader from the world and the
    /// device's committed occurrences (<see cref="BeginRowTick"/>, <see cref="LoadContactWorks"/>).</summary>
    internal void DiscardCarriedState()
    {
        _rowTable.Discard();
        _captureReactions.Discard();
        _chamberDepartures.Discard();
        _shaftAllowances.Discard();
        _sleepRows.Discard();
        _contacts.Clear();
        _contacts.AddRange(_committedContacts);
        _resting.Discard();
        Spatial.SyncStored();
    }

    /// <summary>The tick's row prologue (L2T, Physics Core §4): the world, its layout and inputs for the tick's substeps; L1's
    /// <c>ContactWork</c> table with every committed occurrence of <paramref name="works"/>, the cooldowns' start; then the supply step's
    /// grants (<see cref="GrantTickSupply"/>).</summary>
    private void BeginRowTick(Span<byte> world, PhysicsWorldLayout layout, PhysicsTickInputs inputs, int steps, uint sourceOrdinal,
        ImmutableDictionary<WorkPairKey, ContactWorkOccurrence>.Builder works)
    {
        _rowInputs = inputs;
        _rowLayout = layout;
        _rowSubstepsPerTick = steps;
        _rowSourceOrdinal = sourceOrdinal;
        _rowWorks = works;
        _resting.BeginTick(_dynamicBodies);
        DecodeSpatial(world, layout);
        DecodeContactRows(world, layout);
        LoadContactWorks(world, layout);
        foreach (var (key, occurrence) in works) _contactWorkReleases.Committed(key.Policy.Value, key.Target.Value, occurrence.EventOrdinal);
        _contactWorkReleases.BeginTick(sourceOrdinal, _contactRowIndex, RowDiagnostics);
        GrantTickSupply(world, layout, inputs, steps * WorkshopConstraintSolver.SubstepSeconds);
        RowDiagnostics.BeginTick();
    }

    /// <summary>L8's commits to the world for substep <paramref name="substep"/> (Physics Core §4 step 8; Multi-Domain §1): each
    /// airflow source's work on its other receivers debited from its payer; each store's debits through <see cref="StorePayment"/>,
    /// clamped at its balance; each lane's debits through <see cref="SourcePayment"/> on its source, by its payment row; each airflow
    /// source's observations; and each <c>ContactWork</c> occurrence L8 marked, with its debit.</summary>
    private void CommitRowLedger(Span<byte> world, PhysicsWorldLayout layout, int substep, float dt)
    {
        for (var store = 0; store < layout.EnergyStores; store++)
        {
            var debit = _ledgerPayers.Debited[store];
            if (!(debit > 0f)) continue;
            StorePayment(world, layout.EnergyStoreOffset(store), debit);
        }
        for (var lane = 0; lane < _ledgerProvision.LaneCount; lane++)
        {
            var debit = _ledgerPayers.Debited[_ledgerProvision.LanePayer(lane)];
            if (!(debit > 0f)) continue;
            var source = _ledgerProvision.LaneSource(lane);
            _shaftLaneDraws[source] += SourcePayment(world, layout.ElectricalSourceOffset(source), debit);
        }
        CommitAirflowObservations(world, layout, dt);
        CommitContactWorkOccurrences(world, layout, substep);
        CommitFiniteWorkReleases(world, layout);
    }

    /// <summary>L8: each airflow source's work on its receivers other than rotary captures (the energy its step reserved on its payer)
    /// joins its payer's debits, before the lanes settle. The shares of a source's branches are allotted within its rating, so their sum
    /// passes what its captures' draws leave of the rating only by rounding; that much is neither debited nor observed.</summary>
    private void DebitAirflowReceivers(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, float dt)
    {
        for (var source = 0; source < layout.AirflowSources; source++)
        {
            var payer = _rowAirflowPayers[source];
            if (payer < 0) continue;
            var rated = ReadF32(world, layout.AirflowSourceOffset(source) + PhysicsGpuAbi.AirflowPowerOffset) * dt;
            _airflowReceiverWork[source] = MathF.Min(_airflowReceiverWork[source], MathF.Max(0f, rated - _captureReactions.Draw(source)));
            _ledgerPayers.Debited[payer] += _airflowReceiverWork[source];
        }
    }

    /// <summary>Each airflow source's committed observations from its payer's debits: its work (its receivers' energy plus its part of
    /// each rotary capture row's debit by its part of E_c, its offer less the reaction pair's work taken from it,
    /// <see cref="CaptureReactions.Draw"/>), its availability and observed speed
    /// (enabled, flowing and paid this substep), its observed power, and its jet loss: the energy its receivers other than rotary captures
    /// were paid, Σ A·u over its branches, less the work those impulses did over the substep, Σ A·J·v̄ with v̄ its bodies' velocities
    /// averaged between substep start and the committed state, at least 0 (a capture row's draw and a reaction pair's work are work done,
    /// so they add no loss).</summary>
    private void CommitAirflowObservations(Span<byte> world, PhysicsWorldLayout layout, float dt)
    {
        var losses = Scratch(ref _airflowLoss, layout.AirflowSources);
        losses.Clear();
        foreach (var branch in _airflowBranches)
            if (branch.Capture < 0 && branch.Impulse > 0f && _rowAirflowPayers[branch.Source] >= 0)
                losses[branch.Source] += branch.Impulse * (branch.FlowSpeed - branch.WindowRate());
        for (var source = 0; source < layout.AirflowSources; source++)
        {
            var row = world.Slice(layout.AirflowSourceOffset(source), PhysicsGpuAbi.AirflowSourceBytes);
            var payer = _rowAirflowPayers[source];
            var work = payer >= 0 ? _airflowReceiverWork[source] + _captureReactions.Draw(source) : 0f;
            var available = payer >= 0 && _rowInputs.AirflowEnabled[source] && ReadF32(row, PhysicsGpuAbi.AirflowPressureOffset) > 0f &&
                ReadF32(row, PhysicsGpuAbi.AirflowSpeedOffset) > 0f && _rowAirflowLimits[source] > 0f;
            WriteU32(row, PhysicsGpuAbi.AirflowAvailabilityOffset,
                (uint)(available ? AirflowAvailability.Available : AirflowAvailability.Unavailable));
            WriteF32(row, PhysicsGpuAbi.AirflowObservedSpeedOffset, available ? ReadF32(row, PhysicsGpuAbi.AirflowSpeedOffset) : 0f);
            // The division may round a work at the rating to just above it.
            WriteF32(row, PhysicsGpuAbi.AirflowObservedPowerOffset, MathF.Min(work / dt, ReadF32(row, PhysicsGpuAbi.AirflowPowerOffset)));
            AddEnergy(row, PhysicsGpuAbi.AirflowCommitWorkOffset, work);
            WriteF32(row, PhysicsGpuAbi.AirflowWorkOffset, ReadF32(row, PhysicsGpuAbi.AirflowWorkOffset) + work);
            var loss = MathF.Max(0f, losses[source]);
            AddEnergy(row, PhysicsGpuAbi.AirflowCommitLossOffset, loss);
            WriteF32(row, PhysicsGpuAbi.AirflowLossOffset, ReadF32(row, PhysicsGpuAbi.AirflowLossOffset) + loss);
        }
    }

    /// <summary>Each <c>ContactWork</c> occurrence L8 marked this substep: its work's occurrence count, and its pair's committed
    /// <see cref="ContactWorkOccurrence"/> (event ordinal, the owner's collider and approach of the point it reports, its release row's
    /// debit, and <c>Paid</c> when that debit is positive, else <c>Passive</c>).</summary>
    private void CommitContactWorkOccurrences(Span<byte> world, PhysicsWorldLayout layout, int substep)
    {
        var normals = _rowAssembler.ContactNormalRows;
        var ordinal = _rowSourceOrdinal + (uint)substep + 1;
        foreach (var mark in _contactWorkMarks)
        {
            var offset = layout.ContactWorkOffset((int)mark.Work);
            var count = ReadU32(world, offset + PhysicsGpuAbi.ContactWorkOccurrenceCountOffset) + 1;
            WriteU32(world, offset + PhysicsGpuAbi.ContactWorkOccurrenceCountOffset, count);
            var debit = mark.Release >= 0 ? _rowBudgets.RowDebits[mark.Release] : 0f;
            var key = new WorkPairKey(new(BinaryPrimitives.ReadUInt64LittleEndian(world[(offset + PhysicsGpuAbi.RecordIdentityOffset)..])),
                new(mark.Target));
            _rowWorks[key] = new(new((uint)mark.Work), new((uint)mark.Collider), key.Target, count, ordinal, 0,
                new(_rowTable.Approach[normals[mark.Point]]), new(debit), debit > 0f ? ContactWorkEffect.Paid : ContactWorkEffect.Passive);
        }
        _contactWorkMarks.Clear();
    }
}
