using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Simulation;

internal sealed partial class WorkshopPhysicsEngine
{
    private readonly ShaftAllowances _shaftAllowances = new();
    private readonly List<ShaftInput> _rowShaftInputs = [];
    private readonly List<CaptureBranchAllocation> _captureAllocations = [];
    private readonly List<CaptureBranch[]> _captureBranches = [];
    /// <summary>Each capture consumer's source slot (L1), parallel to the substep's consumer column: the column is cleared before the
    /// airflow step and only the captures' consumer sets append to it, each consumer with its source.</summary>
    private readonly List<int> _captureSources = [];
    private float[] _captureTargets = [];
    private (int Start, int Count)[] _captureRanges = [];
    private RotaryAirflowBranch[] _rowFrozen = [];
    private BodyImpulse[] _bladeImpulses = [];
    private float[] _pairBudgets = [];
    private readonly List<(uint Body, Vector3 Translational, Vector3 Moment)> _pairBodies = [];
    private readonly List<(SimBody Body, Vector3 Linear, Vector3 Angular)> _transferBodies = [];
    private bool[] _airflowCaptureMarks = [];
    private float[] _rowAirflowLimits = [];
    private int[] _rowAirflowPayers = [];
    private float[] _airflowReceiverWork = [], _airflowLoss = [];
    private float[] _airflowStoreShares = [], _airflowStoreRequests = [];
    private readonly List<(int Store, int Source)> _airflowStorePaid = [];
    private Vector3[] _deliveredImpulse = [], _deliveredMoment = [];

    /// <summary>The row substeps' shaft allowances (Multi-Domain §4, shaft-paid airflow row), read by the solver kernel test
    /// interface.</summary>
    internal ShaftAllowances RowShaftAllowances => _shaftAllowances;

    /// <summary>The last row substep's ledger payers: the stores in store-handle order, the drive lanes, then one grant payer per
    /// shaft-paid airflow source holding its allowance.</summary>
    internal LedgerPayers RowPayers => _ledgerPayers;

    /// <summary>Each airflow source's grantedLimit (N·s) in the last row airflow step, by L1 slot; 0 for a source that did not flow.</summary>
    internal ReadOnlySpan<float> RowAirflowLimits => _rowAirflowLimits.AsSpan(0, Math.Min(_rowAirflowLimits.Length, _rowLayout.AirflowSources));

    /// <summary>Each airflow source's payer in the last row airflow step, by L1 slot; −1 for a source with none.</summary>
    internal ReadOnlySpan<int> RowAirflowPayers => _rowAirflowPayers.AsSpan(0, Math.Min(_rowAirflowPayers.Length, _rowLayout.AirflowSources));

    /// <summary>The airflow L2S step on the row path (Multi-Domain §4, Airflow source and rotary capture, one mechanism), each source in
    /// slot order over the delivered gather: its payer and what it holds for the substep (its share of its <c>SelfContained</c> store, the
    /// store's balance split over the sources it pays in proportion to their requests (<see cref="ShareAirflowStores"/>), or a shaft-paid
    /// source's allowance E_shaft, held by a grant payer of its own; an electrical source's
    /// request lane joins with the supply step); its <see cref="AirflowStep.GrantedLimit"/>; its branches' requests allocated by the
    /// receiver rule (<see cref="AirflowStep.Allocate"/>); its allocations to receivers other than rotary captures reserved on its payer
    /// and, once every source is allocated and the transfer clamps have scaled them (<see cref="LimitAirflowTransfer"/>), applied by the
    /// receiver law, along the flow axis at each sample with the paired opposite impulse on the nozzle; a shaft-paid source's
    /// <see cref="ShaftInput"/> for L4. Then each rotary capture's record from its branches as allocated, with its consumer set;
    /// then each capture's reaction pair (<see cref="ApplyCaptureReaction"/>), the blade impulse its row recorded in the previous substep
    /// scaled so that its work stays within its driving sources' unspent shares, each at most its offer to the capture, paid from those
    /// offers before L4 (reserved on their payers, taken off the offers) and debited by L8 with their receivers' energy.</summary>
    private void RowAirflowStep(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, PhysicsTickInputs inputs, float dt)
    {
        if (inputs.AirflowEnabled is null || inputs.AirflowEnabled.Length != layout.AirflowSources)
            throw new ArgumentException("Airflow enable table differs from the admitted source population.");
        CollectAirflowBranches(world, layout, inputs, dt);
        var limits = Scratch(ref _rowAirflowLimits, layout.AirflowSources);
        limits.Clear();
        var payersOf = Scratch(ref _rowAirflowPayers, layout.AirflowSources);
        payersOf.Fill(-1);
        var receiverWork = Scratch(ref _airflowReceiverWork, layout.AirflowSources);
        receiverWork.Clear();
        _rowShaftInputs.Clear();
        ShareAirflowStores(world, layout, dt);
        foreach (var (source, start, count) in _airflowSourceRanges)
        {
            var row = world.Slice(layout.AirflowSourceOffset(source), PhysicsGpuAbi.AirflowSourceBytes);
            var flow = ReadF32(row, PhysicsGpuAbi.AirflowSpeedOffset);
            var payer = RowAirflowPayer(row, source, out var payable);
            payersOf[source] = payer;
            limits[source] = AirflowStep.GrantedLimit(ReadF32(row, PhysicsGpuAbi.AirflowForceOffset), flow,
                ReadF32(row, PhysicsGpuAbi.AirflowPowerOffset), payable, dt);
            var allocations = Scratch(ref _airflowImpulses, count);
            var captures = Scratch(ref _airflowCaptureMarks, count);
            for (var i = 0; i < count; i++)
            {
                allocations[i] = _airflowBranches[start + i].Impulse;
                captures[i] = _airflowBranches[start + i].Capture >= 0;
            }
            AirflowStep.Allocate(allocations, limits[source]);
            if (payer >= 0) receiverWork[source] = AirflowStep.ReserveOtherReceivers(_ledgerPayers, payer, allocations, captures, flow);
            for (var i = 0; i < count; i++)
            {
                var branch = _airflowBranches[start + i];
                if (branch.Impulse > 0) branch.Conductance *= allocations[i] / branch.Impulse;
                branch.Impulse = allocations[i];
            }
        }
        LimitAirflowTransfer(dt);
        foreach (var branch in _airflowBranches)
        {
            if (branch.Capture >= 0 || !(branch.Impulse > 0)) continue;
            var push = branch.Axis * branch.Impulse;
            new ImpulseJacobian(branch.Receiver, push, Vector3.Cross(branch.Point - branch.Receiver.CentreOfMass, push)).Apply(1f);
            new ImpulseJacobian(branch.Frame, -push, Vector3.Cross(branch.Point - branch.Frame.CentreOfMass, -push)).Apply(1f);
        }
        MeasureDeliveredLoads();
        var targets = Scratch(ref _captureTargets, _rotaryCaptures.Count);
        var ranges = Scratch(ref _captureRanges, _rotaryCaptures.Count);
        while (_captureBranches.Count < _rotaryCaptures.Count) _captureBranches.Add([]);
        _captureSources.Clear();
        for (var c = 0; c < _rotaryCaptures.Count; c++) targets[c] = RowCaptureStep(c, dt, out ranges[c]);
        if (_captureSources.Count != _rowSourceConsumers.Count)
            throw new InvalidOperationException("Each capture consumer names its source in the parallel source column.");
        // Each capture's reaction pair is paid from its own offer before L4 resolves the capture's row from what the offer leaves.
        for (var c = 0; c < _rotaryCaptures.Count; c++) ApplyCaptureReaction(c, targets[c], ranges[c]);
    }

    /// <summary>The delivered load L5's sleep rule reads (seam contract 2; final F1 ruling on D7, 20 December 2026): for every dynamic
    /// body, the number of deliveries that loaded it this substep, as a receiver or as a nozzle's frame, and the magnitudes of their
    /// summed impulse and moment about its centre of mass (<see cref="SimBody.Deliveries"/>, <see cref="IslandSleep"/>). Rotary
    /// captures are rows and are not loads here.</summary>
    private void MeasureDeliveredLoads()
    {
        var impulse = Scratch(ref _deliveredImpulse, _dynamicBodies.Count);
        var moment = Scratch(ref _deliveredMoment, _dynamicBodies.Count);
        impulse.Clear(); moment.Clear();
        foreach (var body in _dynamicBodies) body.Deliveries = 0;
        foreach (var branch in _airflowBranches)
        {
            if (branch.Capture >= 0 || !(branch.Impulse > 0)) continue;
            var push = branch.Axis * branch.Impulse;
            Deliver(branch.Receiver, push, branch.Point, impulse, moment);
            Deliver(branch.Frame, -push, branch.Point, impulse, moment);
        }
        foreach (var body in _dynamicBodies)
            (body.DeliveredImpulse, body.DeliveredMoment) = (impulse[body.DynamicIndex].Length(), moment[body.DynamicIndex].Length());
    }

    private static void Deliver(SimBody body, Vector3 push, Vector3 point, Span<Vector3> impulse, Span<Vector3> moment)
    {
        if (body.Motion != RigidMotionKind.Dynamic) return;
        body.Deliveries++;
        impulse[body.DynamicIndex] += push;
        moment[body.DynamicIndex] += Vector3.Cross(point - body.CentreOfMass, push);
    }

    /// <summary>The transfer clamps (Multi-Domain §4, Clamps, proportional scaling) on the substep's allocations to receivers other
    /// than rotary captures: each dynamic receiver's velocity and spin change from every source's impulses on it gives its
    /// <see cref="AirflowStep.TransferScale"/>, which scales each of its branches, and the energy the scaling removes, A·(1 − s)·u, is
    /// released from the branch's source's payer and its receiver energy. A nozzle's paired reaction follows its branches' scaled
    /// impulses; it is not clamped itself, since its own supports (contacts, joints) take it in the solve.</summary>
    private void LimitAirflowTransfer(float dt)
    {
        _transferBodies.Clear();
        foreach (var branch in _airflowBranches)
        {
            if (branch.Capture >= 0 || !(branch.Impulse > 0)) continue;
            var push = branch.Axis * branch.Impulse;
            AddTransfer(branch.Receiver, push, Vector3.Cross(branch.Point - branch.Receiver.CentreOfMass, push));
        }
        foreach (var branch in _airflowBranches)
        {
            if (branch.Capture >= 0 || !(branch.Impulse > 0)) continue;
            var scale = TransferScale(branch.Receiver, dt);
            if (!(scale < 1f)) continue;
            var released = branch.Impulse * (1f - scale) * branch.FlowSpeed;
            _ledgerPayers.Reserved[_rowAirflowPayers[branch.Source]] -= released;
            _airflowReceiverWork[branch.Source] -= released;
            branch.Impulse *= scale;
            branch.Conductance *= scale;
        }
    }

    private void AddTransfer(SimBody body, Vector3 linear, Vector3 angular)
    {
        if (body.Motion != RigidMotionKind.Dynamic) return;
        var i = _transferBodies.FindIndex(entry => entry.Body == body);
        if (i < 0) _transferBodies.Add((body, linear, angular));
        else _transferBodies[i] = (body, _transferBodies[i].Linear + linear, _transferBodies[i].Angular + angular);
    }

    private float TransferScale(SimBody body, float dt)
    {
        var i = _transferBodies.FindIndex(entry => entry.Body == body);
        return i < 0 ? 1f : AirflowStep.TransferScale(_transferBodies[i].Linear * body.InvMass,
            WorkshopCollisionKernels.ApplyInvInertia(body, _transferBodies[i].Angular), dt);
    }

    /// <summary>The store-paid sources' shares of their stores (Multi-Domain §1, drive ledger, the store's reservation order): each such
    /// source's <see cref="AirflowStep.Request"/>, then each store's balance left by the reservations before the airflow step, when it
    /// passes the payable test, granted to the sources it pays by the one proportional rule
    /// (<see cref="ProportionalAllocation.Grant"/>): each its whole request when the requests fit, otherwise the balance in proportion to
    /// request, so the split never depends on declaration order. Written by L1 slot; 0 for a source no store pays.</summary>
    private void ShareAirflowStores(ReadOnlySpan<byte> world, PhysicsWorldLayout layout, float dt)
    {
        var shares = Scratch(ref _airflowStoreShares, layout.AirflowSources);
        shares.Clear();
        _airflowStorePaid.Clear();
        foreach (var (source, _, _) in _airflowSourceRanges)
        {
            var row = world.Slice(layout.AirflowSourceOffset(source), PhysicsGpuAbi.AirflowSourceBytes);
            if (!ContinuousWorkInputs.PaysFromStore((ContinuousWorkInputKind)ReadU32(row, PhysicsGpuAbi.AirflowInputKindOffset))) continue;
            var store = ReadU32(row, PhysicsGpuAbi.AirflowStoreOffset);
            if (store == PhysicsGpuAbi.NoBody) continue;
            shares[source] = AirflowStep.Request(ReadF32(row, PhysicsGpuAbi.AirflowForceOffset), ReadF32(row, PhysicsGpuAbi.AirflowSpeedOffset),
                ReadF32(row, PhysicsGpuAbi.AirflowPowerOffset), dt);
            _airflowStorePaid.Add(((int)store, source));
        }
        _airflowStorePaid.Sort();
        var requests = Scratch(ref _airflowStoreRequests, _airflowStorePaid.Count);
        for (var first = 0; first < _airflowStorePaid.Count;)
        {
            var store = _airflowStorePaid[first].Store;
            var end = first;
            for (; end < _airflowStorePaid.Count && _airflowStorePaid[end].Store == store; end++)
                requests[end] = shares[_airflowStorePaid[end].Source];
            var left = BudgetResolver.Unreserved(_ledgerPayers, store);
            var group = requests[first..end];
            ProportionalAllocation.Grant(group, _ledgerPayers.Delivers(store, left) ? left : 0f, group);
            for (var k = first; k < end; k++) shares[_airflowStorePaid[k].Source] = requests[k];
            first = end;
        }
    }

    /// <summary>A source's payer handle in the substep's <see cref="LedgerPayers"/> and what it holds for the substep (J), by its work
    /// input: a store, its store handle and its share of the store (<see cref="ShareAirflowStores"/>); a connected
    /// shaft, a grant payer added for it holding its allowance, and its <see cref="ShaftInput"/>; an electrical input, its request lane's
    /// grant payer holding its substep share (none when no lane was granted this tick); otherwise −1 and nothing.</summary>
    private int RowAirflowPayer(ReadOnlySpan<byte> row, int source, out float payable)
    {
        payable = 0f;
        return AirflowPayers.TryGet((ContinuousWorkInputKind)ReadU32(row, PhysicsGpuAbi.AirflowInputKindOffset), out var pay)
            ? pay(this, row, source, out payable) : -1;
    }

    /// <summary>One input kind's payer handle for a source this substep and what it holds (J); −1 when it has none.</summary>
    internal delegate int AirflowPayer(WorkshopPhysicsEngine engine, ReadOnlySpan<byte> row, int source, out float payable);

    /// <summary>The airflow payer table: one row per <see cref="ContinuousWorkInputKind"/>, read for every source each substep.</summary>
    internal static readonly DenseRoutes<ContinuousWorkInputKind, AirflowPayer> AirflowPayers = new(new Dictionary<ContinuousWorkInputKind, AirflowPayer>
    {
        {
            ContinuousWorkInputKind.Store, static (WorkshopPhysicsEngine engine, ReadOnlySpan<byte> row, int source, out float payable) =>
            {
                payable = 0f;
                var store = ReadU32(row, PhysicsGpuAbi.AirflowStoreOffset);
                if (store == PhysicsGpuAbi.NoBody) return -1;
                payable = engine._airflowStoreShares[source];
                return (int)store;
            }
        },
        {
            ContinuousWorkInputKind.Coordinate, static (WorkshopPhysicsEngine engine, ReadOnlySpan<byte> row, int source, out float payable) =>
            {
                payable = 0f;
                if (ReadU32(row, PhysicsGpuAbi.AirflowConnectedOffset) == 0) return -1;
                engine._rowShaftInputs.Add(new(RowSourceTable.AirflowSources, source,
                    engine._revoluteJoints[(int)ReadU32(row, PhysicsGpuAbi.AirflowCoordinateOffset)],
                    ReadF32(row, PhysicsGpuAbi.AirflowShaftTorqueOffset), 0f,
                    ReadF32(row, PhysicsGpuAbi.AirflowShaftPowerOffset) * WorkshopConstraintSolver.SubstepSeconds));
                payable = engine._shaftAllowances.Allowance(source);
                return engine._ledgerPayers.AddGrant(payable);
            }
        },
        {
            ContinuousWorkInputKind.Electrical, static (WorkshopPhysicsEngine engine, ReadOnlySpan<byte> row, int source, out float payable) =>
            {
                payable = 0f;
                var lane = engine._ledgerProvision.Payer(AirflowStep.Lane(source), (int)ReadU32(row, PhysicsGpuAbi.AirflowElectricalOffset));
                if (lane < 0) return -1;
                var share = BudgetResolver.Unreserved(engine._ledgerPayers, lane);
                payable = engine._ledgerPayers.Delivers(lane, share) ? share : 0f;
                return lane;
            }
        },
    });

    /// <summary>Rotary capture <paramref name="c"/>'s record (its L1 handle is its slot <paramref name="c"/>) on its hinge coordinate,
    /// oriented so that its rate is the coordinate's: <see cref="RotaryAirflowLaw.Prepare"/> over its branches as allocated, its consumer
    /// set by <see cref="AirflowStep.CaptureConsumers"/> and its record by <see cref="AirflowStep.CaptureRecord"/>; keeps its branches
    /// for its reaction pair, writes into <paramref name="range"/> where its consumers start in the substep's consumer column (and
    /// their sources in the parallel source column) and how many there are, and returns its target rate Ω.</summary>
    private float RowCaptureStep(int c, float dt, out (int Start, int Count) range)
    {
        var capture = _rotaryCaptures[c];
        var coordinate = capture.Coordinate;
        var bDynamic = coordinate.B.Motion == RigidMotionKind.Dynamic;
        var rotor = bDynamic ? coordinate.B : coordinate.A;
        var hingeBase = bDynamic ? coordinate.A : coordinate.B;
        var axis = bDynamic ? coordinate.Row.Ab : coordinate.Row.Aa;
        var n = capture.Branches.Count;
        var frozen = Scratch(ref _rowFrozen, n);
        if (_captureBranches[c].Length != n) _captureBranches[c] = new CaptureBranch[n];
        var reactions = _captureBranches[c];
        _captureAllocations.Clear();
        for (var i = 0; i < n; i++)
        {
            var branch = capture.Branches[i];
            frozen[i] = new(branch.FlowSpeed, branch.RelativeVelocity, branch.Conductance, branch.Impulse / dt, branch.Alignment);
            var load = branch.Alignment * frozen[i].Force(0f, 0f);
            _captureAllocations.Add(new(branch.Source, _rowAirflowPayers[branch.Source], branch.FlowSpeed, branch.Impulse, load));
            reactions[i] = new(BodyEntries.Handle(rotor), rotor.CentreOfMass, BodyEntries.Handle(branch.Frame), branch.Frame.CentreOfMass,
                branch.Point, branch.Axis, load, BodyEntries.Handle(hingeBase), coordinate.Row.Ab);
        }
        var response = RotaryAirflowLaw.Prepare(frozen, capture.PitchLimit, capture.Response, capture.CutIn, capture.MaximumRate);
        var declaration = (uint)c;
        var (start, count) = AirflowStep.CaptureConsumers(CollectionsMarshal.AsSpan(_captureAllocations), response.TargetRate,
            _rowSourceConsumers, _captureSources);
        range = (start, count);
        _rowSourceRecords.Add(AirflowStep.CaptureRecord(declaration, BodyEntries.Handle(rotor), BodyEntries.Handle(hingeBase), axis,
            response, dt, start, count));
        if (response.TargetRate != 0f)
            _captureReactions.Emit(declaration, response.Pitch, response.TargetRate,
                CollectionsMarshal.AsSpan(_captureSources).Slice(start, count));
        return response.TargetRate;
    }

    /// <summary>Rotary capture <paramref name="c"/>'s reaction pair toward Ω = <paramref name="target"/> (Multi-Domain §4, Reaction): the
    /// blade impulse its row recorded in the previous substep over its driving branches (<see cref="CaptureReactions.Impulses"/>), scaled
    /// by <see cref="CaptureReactions.PairScale"/> so that the pair's work stays within the budget, each driving source's
    /// <see cref="CaptureReactions.PairBudget"/>: its unspent share, at most its offer to this capture this substep (its consumer in
    /// <paramref name="range"/>). The pair is applied, and its work, when positive, is paid from the capture's offer: each source's part,
    /// in proportion to its part of the budget, is reserved on its payer, taken off its consumer's energy, so that L4 resolves the row
    /// from what the offer leaves, and added to the source's receiver energy, which L8 debits.</summary>
    private void ApplyCaptureReaction(int c, float target, (int Start, int Count) range)
    {
        var declaration = (uint)c;
        var blade = _captureReactions.BladeImpulse(declaration);
        var branches = _captureBranches[c];
        var impulses = Scratch(ref _bladeImpulses, 3 * branches.Length);
        var applied = CaptureReactions.Impulses(blade, target, branches, impulses);
        if (applied == 0) return;
        var shares = _captureReactions.Shares(declaration);
        var consumers = CollectionsMarshal.AsSpan(_rowSourceConsumers).Slice(range.Start, range.Count);
        var sources = CollectionsMarshal.AsSpan(_captureSources).Slice(range.Start, range.Count);
        var budgets = Scratch(ref _pairBudgets, shares.Length);
        var budget = 0f;
        for (var i = 0; i < shares.Length; i++)
        {
            budgets[i] = CaptureReactions.PairBudget(shares[i], sources, consumers);
            budget += budgets[i];
        }
        var (k1, k2) = PairWork(impulses[..applied]);
        var scale = CaptureReactions.PairScale(k1, k2, budget);
        if (scale < 1f) applied = CaptureReactions.Impulses(blade * scale, target, branches, impulses);
        for (var k = 0; k < applied; k++)
            new ImpulseJacobian(_allBodies[(int)impulses[k].Body], impulses[k].Translational, impulses[k].Moment).Apply(1f);
        var work = MathF.Max(0f, scale * (k1 + scale * k2));
        if (!(work > 0f) || !(budget > 0f)) return;
        for (var i = 0; i < shares.Length; i++)
        {
            if (!(budgets[i] > 0f)) continue;
            var part = work * (budgets[i] / budget);
            var k = sources.IndexOf(shares[i].Source);
            consumers[k] = consumers[k] with { Energy = MathF.Max(0f, consumers[k].Energy - part) };
            _ledgerPayers.Reserved[consumers[k].Payer] += part;
            _airflowReceiverWork[shares[i].Source] += part;
        }
    }

    /// <summary>The reaction pair's work coefficients at the bodies' current velocities: its impulses summed per body, then
    /// K₁ = Σ P·v + L·ω and K₂ = ½Σ P·M⁻¹P + L·I⁻¹L over the dynamic bodies, so the pair at scale s adds K₁s + K₂s² of kinetic energy.</summary>
    private (float K1, float K2) PairWork(ReadOnlySpan<BodyImpulse> impulses)
    {
        _pairBodies.Clear();
        foreach (var impulse in impulses)
        {
            var i = _pairBodies.FindIndex(entry => entry.Body == impulse.Body);
            if (i < 0) _pairBodies.Add((impulse.Body, impulse.Translational, impulse.Moment));
            else _pairBodies[i] = (impulse.Body, _pairBodies[i].Translational + impulse.Translational, _pairBodies[i].Moment + impulse.Moment);
        }
        float k1 = 0f, k2 = 0f;
        foreach (var (handle, translational, moment) in _pairBodies)
        {
            var body = _allBodies[(int)handle];
            if (body.Motion != RigidMotionKind.Dynamic) continue;
            k1 += Vector3.Dot(translational, body.LinearVelocity) + Vector3.Dot(moment, body.AngularVelocity);
            k2 += .5f * (translational.LengthSquared() * body.InvMass + WorkshopCollisionKernels.InverseInertiaCoupling(body, moment, moment));
        }
        return (k1, k2);
    }

    /// <summary>L8's shaft records for the substep: each shaft-paid row's committed work recorded against its source, a jet's as its
    /// next allowance and a shaft-paid supply source's as the shaft work it collects (<see cref="CollectShaftWork"/>); then the
    /// substep ended, so an allowance no row recorded expires.</summary>
    private void RecordShaftAllowances()
    {
        for (var r = 0; r < _rowTable.Count; r++)
        {
            if (_rowTable.Key[r].Family != RowFamily.ShaftPaidRow) continue;
            var work = BudgetResolver.Work(_rowTable, _rowBodies, _rowPasses.Impulse, r);
            if (_rowTable.Key[r].Table == RowSourceTable.AirflowSources) _shaftAllowances.Record((int)_rowTable.Key[r].Source, work);
            else _shaftAbsorbed[(int)_rowTable.Key[r].Source] += ShaftWorkTaken(r, work);
        }
        _shaftAllowances.EndSubstep();
    }
}
