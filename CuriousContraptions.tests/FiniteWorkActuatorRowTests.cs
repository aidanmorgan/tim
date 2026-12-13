using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The <c>FiniteWorkActuator</c> release (Physics Core §5.5, finite-work actuator; story ENGINE-ROW-KERNEL's actuator case)
/// through the solver kernel and L8 charge test interfaces on built tables: L4's admission of requests in canonical order with their
/// typed results in the precedence, the release row along the region's axis through the payload's centre of mass, its full-shot
/// reservation and its charge, and the region's departure with its three ends. The rig is the story's: a 0.5 kg box seated in a region
/// whose axis is +x, a release of target 6 m/s on a full 20 J store. Region sampling (containment, width window, relative speed, exit
/// sweep) and the Run cases (0.6 s later, Reset 0.025 s after a release, the cue on a Run) are this class's tests on an admitted
/// world; in the built-table cases those facts are the sample's. Tolerances are the story's: each speed within 1 %, each charge within 2 %.</summary>
public sealed class FiniteWorkActuatorRowTests
{
    private const float Step = 1f / 480f;
    private const float Target = 6f, Full = 20f;
    private const uint Box = 1, Carrier = 2, Second = 3;

    private static ChamberSample Seated(uint occupant = Box, float axial = 0f, bool frameDynamic = false,
        ChamberPhase phase = ChamberPhase.Seated) =>
        new(phase, occupant, Vector3.Zero, Carrier, frameDynamic, new(-.5f, 0f, 0f), Vector3.UnitX, axial);

    private static FiniteWorkRequest Request(uint actuator = 7, int sequence = 0, int region = 0, int store = 0, float target = Target,
        FiniteWorkClearance clearance = FiniteWorkClearance.Clear) => new(actuator, sequence, region, store, target, clearance);

    private static FiniteWorkRequestResult[] Admit(RowTable table, LedgerPayers payers, ChamberDepartures departures,
        ChamberSample[] regions, params FiniteWorkRequest[] requests)
    {
        var results = new FiniteWorkRequestResult[requests.Length];
        var shots = new float[requests.Length];
        FiniteWorkAdmission.Admit(payers, departures, regions, requests, results, shots);
        FiniteWorkAdmission.AddRows(table, regions, requests, results, shots);
        return results;
    }

    /// <summary>Resolves, solves and charges one substep of <paramref name="table"/> on <paramref name="bodies"/>.</summary>
    private static SolverDiagnostics Solve(RowTable table, RowBodyTable bodies, LedgerPayers payers)
    {
        table.Sort();
        var budgets = new BudgetResolver();
        budgets.Resolve(table, payers, Step);
        var passes = new SubstepPasses();
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick(); diagnostics.BeginSubstep();
        passes.Push(table, bodies, Step, diagnostics);
        passes.Finish(table, bodies, Step, diagnostics, payers);
        budgets.Charge(table, bodies, passes.Impulse, payers, diagnostics);
        return diagnostics;
    }

    // The base shot: the box leaves at the target along the region's axis and the store is charged the work done, λ·J·v_after, keeping
    // the rest; its row is a drive-family row, so the substep holds no Kick pass (failure excluded: a launch faster or slower than its
    // store buys, a store paying more or less than the work done, or a launcher with no recoil). On a static carrier: 6 m/s, charged
    // 3 N·s × 6 m/s = 18 J, keeping 2 J. On a free 2 kg carrier: the box at 4.8 m/s, the carrier back at 1.2 m/s, summed momentum zero,
    // charged 2.4 N·s × 6 m/s = 14.4 J.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheShotLeavesAtItsTargetAndItsStoreIsChargedTheWorkDone(bool freeCarrier)
    {
        var payers = new LedgerPayers();
        payers.AddStore(Full, Full);
        var table = new RowTable(); var bodies = new RowBodyTable();
        bodies.Add(Box, 2f, Quaternion.Identity, new(10f), Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        if (freeCarrier) bodies.Add(Carrier, .5f, Quaternion.Identity, new(1f), Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        var results = Admit(table, payers, new ChamberDepartures(), [Seated(frameDynamic: freeCarrier)], Request());
        Assert.Equal([FiniteWorkRequestResult.Fired], results);
        var diagnostics = Solve(table, bodies, payers);
        var (box, carrier, charge) = freeCarrier ? (4.8f, -1.2f, 14.4f) : (6f, 0f, 18f);
        Assert.Equal(box, bodies.Velocity[bodies.IndexOf(Box)].X, .01f * box);
        if (freeCarrier)
        {
            Assert.Equal(carrier, bodies.Velocity[bodies.IndexOf(Carrier)].X, .01f * MathF.Abs(carrier));
            Assert.Equal(0f, .5f * bodies.Velocity[bodies.IndexOf(Box)].X + 2f * bodies.Velocity[bodies.IndexOf(Carrier)].X, .01f * 2.4f);
        }
        Assert.Equal(charge, payers.Debited[0], .02f * charge);
        Assert.Equal(Full - charge, payers.Amount[0], .02f * charge);
        Assert.Equal(0, diagnostics.Calls(0, SolverPass.Kick));
    }

    // A load held along the axis is still fired, and the store keeps its whole charge (Multi-Domain §1, drive ledger: a release row is
    // debited only above its allowance |λ|·ε_v; failure excluded: a guided load refused as if fixed to the launcher, or a launcher
    // drained or jammed by a shot a joint blocked). The box held along the axis by a rigid lock row: the request reads Fired, the box
    // stays at rest along the axis and the store keeps exactly 20 J.
    [Fact]
    public void AShotALockBlocksIsFiredAndChargesNothing()
    {
        var payers = new LedgerPayers();
        payers.AddStore(Full, Full);
        var table = new RowTable(); var bodies = new RowBodyTable();
        bodies.Add(Box, 2f, Quaternion.Identity, new(10f), Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        table.Add(new(RowFamily.JointLock, RowSourceTable.Joints, 1, 0, 0, 0), new(RowSourceTable.Joints, 1, 0, 0, 0),
            RowSoftness.Rigid, RowBoundKind.Fixed, RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick);
        table.AddEntry(Box, Vector3.UnitX, Vector3.Zero);
        table.Sort();
        Assert.Equal([FiniteWorkRequestResult.Fired], Admit(table, payers, new ChamberDepartures(), [Seated()], Request()));
        Solve(table, bodies, payers);
        Assert.True(MathF.Abs(bodies.Velocity[0].X) <= DriveLedger.DriveResidual, $"held box at {bodies.Velocity[0].X} m/s");
        Assert.Equal(Full, payers.Amount[0]);
    }

    // The precedence: each request's result is the first that applies (failure excluded: a launcher reporting a cause other than the
    // first one the player must fix). The story's pairs: two occupants with an unseated or uncharged condition read Ambiguous; an
    // unseated load with a blocked sweep Unseated; a blocked sweep with a 19 J store Obstructed; a zero target with a 19 J store
    // Uncharged; an empty region with a 19 J store Empty; an unresolved seat with a 44 J store Obstructed; a zero target sliding at
    // 6.5 m/s NoResponse, not SpeedLimited; a departing region Busy before all. Each single condition alone, and none (Fired).
    [Theory]
    [InlineData(true, ChamberPhase.Seated, FiniteWorkClearance.Clear, true, false, false, FiniteWorkRequestResult.Busy)]
    [InlineData(true, ChamberPhase.GeometryUnresolved, FiniteWorkClearance.Clear, false, false, false, FiniteWorkRequestResult.Busy)]
    [InlineData(false, ChamberPhase.GeometryUnresolved, FiniteWorkClearance.Clear, false, false, false, FiniteWorkRequestResult.Obstructed)]
    [InlineData(false, ChamberPhase.Empty, FiniteWorkClearance.Clear, false, false, false, FiniteWorkRequestResult.Empty)]
    [InlineData(false, ChamberPhase.Ambiguous, FiniteWorkClearance.Clear, false, false, false, FiniteWorkRequestResult.Ambiguous)]
    [InlineData(false, ChamberPhase.Loading, FiniteWorkClearance.Obstructed, true, false, false, FiniteWorkRequestResult.Unseated)]
    [InlineData(false, ChamberPhase.Seated, FiniteWorkClearance.Obstructed, false, false, false, FiniteWorkRequestResult.Obstructed)]
    [InlineData(false, ChamberPhase.Seated, FiniteWorkClearance.GeometryUnresolved, true, false, false, FiniteWorkRequestResult.Obstructed)]
    [InlineData(false, ChamberPhase.Seated, FiniteWorkClearance.Clear, false, true, false, FiniteWorkRequestResult.Uncharged)]
    [InlineData(false, ChamberPhase.Seated, FiniteWorkClearance.Clear, true, true, true, FiniteWorkRequestResult.NoResponse)]
    [InlineData(false, ChamberPhase.Seated, FiniteWorkClearance.Clear, true, false, true, FiniteWorkRequestResult.SpeedLimited)]
    [InlineData(false, ChamberPhase.Seated, FiniteWorkClearance.Clear, true, false, false, FiniteWorkRequestResult.Fired)]
    public void ARequestReadsTheFirstResultThatApplies(bool busy, ChamberPhase phase, FiniteWorkClearance clearance, bool charged,
        bool noResponse, bool speedLimited, FiniteWorkRequestResult expected) =>
        Assert.Equal(expected, FiniteWorkAdmission.Decide(busy, phase, clearance, charged, noResponse, speedLimited));

    // A departure is the region's state, never a sampled phase (failure excluded: a sampled phase standing in for the region's own
    // departure, which every actuator sharing the region must observe).
    [Fact]
    public void ADepartingPhaseIsNeverDecidedFromASample() =>
        Assert.Throws<ArgumentException>(() => FiniteWorkAdmission.Decide(false, ChamberPhase.Departing, FiniteWorkClearance.Clear, true,
            false, false));

    // Two requests on one actuator in one substep are taken in canonical order (failure excluded: one load launched, or paid for,
    // twice in one substep; a refusal making the actuator Busy). From a full store the first reads Fired and the second Busy, one shot
    // reserved; at 19 J both read Uncharged, no row is added, nothing is reserved and no departure starts.
    [Theory]
    [InlineData(20f, FiniteWorkRequestResult.Fired, FiniteWorkRequestResult.Busy)]
    [InlineData(19f, FiniteWorkRequestResult.Uncharged, FiniteWorkRequestResult.Uncharged)]
    public void TwoRequestsInOneSubstepAreTakenInCanonicalOrder(float balance, FiniteWorkRequestResult first,
        FiniteWorkRequestResult second)
    {
        var payers = new LedgerPayers();
        payers.AddStore(balance, Full);
        var table = new RowTable();
        var departures = new ChamberDepartures();
        Assert.Equal([first, second], Admit(table, payers, departures, [Seated()], Request(sequence: 0), Request(sequence: 1)));
        var fired = first == FiniteWorkRequestResult.Fired;
        Assert.Equal((fired ? 1 : 0, fired ? balance : 0f, fired), (table.Count, payers.Reserved[0], departures.IsDeparting(0)));
    }

    // Requests out of canonical order are refused (failure excluded: a request's result decided by the order requests arrived).
    [Fact]
    public void RequestsOutOfCanonicalOrderAreRefused()
    {
        var payers = new LedgerPayers();
        payers.AddStore(Full, Full);
        Assert.Throws<ArgumentException>(() => Admit(new RowTable(), payers, new ChamberDepartures(), [Seated()],
            Request(actuator: 8), Request(actuator: 7)));
    }

    // Two actuators sharing one region, each with its own full store: the first in canonical order fires, the second reads Busy (the
    // departure the first's admission starts belongs to the region), and the second's store reserves nothing (failure excluded: one
    // load launched, or paid for, twice in one substep).
    [Fact]
    public void ActuatorsSharingARegionObserveItsDeparture()
    {
        var payers = new LedgerPayers();
        payers.AddStore(Full, Full); payers.AddStore(Full, Full);
        var results = Admit(new RowTable(), payers, new ChamberDepartures(), [Seated()], Request(actuator: 7, store: 0),
            Request(actuator: 8, store: 1));
        Assert.Equal([FiniteWorkRequestResult.Fired, FiniteWorkRequestResult.Busy], results);
        Assert.Equal((Full, 0f), (payers.Reserved[0], payers.Reserved[1]));
    }

    // Two actuators sharing one 20 J store, each with its own region and seated box: the first fires and is charged 18 J; the second
    // reads Uncharged, its balance read after the first's reservation, and the store keeps 2 J (failure excluded: one full store paying
    // two shots, or two launches each part-paid).
    [Fact]
    public void ActuatorsSharingAStoreFireOneFullShot()
    {
        var payers = new LedgerPayers();
        payers.AddStore(Full, Full);
        var table = new RowTable(); var bodies = new RowBodyTable();
        bodies.Add(Box, 2f, Quaternion.Identity, new(10f), Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        bodies.Add(Second, 2f, Quaternion.Identity, new(10f), Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        var results = Admit(table, payers, new ChamberDepartures(), [Seated(), Seated(occupant: Second)], Request(actuator: 7, region: 0),
            Request(actuator: 8, region: 1));
        Assert.Equal([FiniteWorkRequestResult.Fired, FiniteWorkRequestResult.Uncharged], results);
        Solve(table, bodies, payers);
        Assert.Equal(18f, payers.Debited[0], .36f);
        Assert.Equal(2f, payers.Amount[0], .36f);
        Assert.Equal(0f, bodies.Velocity[bodies.IndexOf(Second)].X);
    }

    // A payload seated in two overlapping regions is one payload (failure excluded: a load launched by one chamber fired back by an
    // overlapping one, or paid for twice). The box seated in region 0 (direction +x) and region 1 (its own actuator and full store):
    // requested in one substep, the first fires and the second reads Busy, its occupant the payload of a request admitted earlier; in the
    // next substep, the box still seated in region 1 at an axial speed of −6 m/s there, the second's request reads Busy again, its
    // occupant the payload of region 0's departure; the second store reserves nothing in either.
    [Fact]
    public void APayloadSeatedInTwoRegionsIsOnePayload()
    {
        var payers = new LedgerPayers();
        payers.AddStore(Full, Full); payers.AddStore(Full, Full);
        var departures = new ChamberDepartures();
        ChamberSample[] regions = [Seated(), Seated()];
        var results = Admit(new RowTable(), payers, departures, regions, Request(actuator: 7, region: 0, store: 0),
            Request(actuator: 8, region: 1, store: 1));
        Assert.Equal([FiniteWorkRequestResult.Fired, FiniteWorkRequestResult.Busy], results);
        payers.Reserved[0] = payers.Reserved[1] = 0f;
        departures.Sample(0, present: true, centreInside: true, relativeSpeed: 6f, relativeSpin: 0f, Step);
        var next = Admit(new RowTable(), payers, departures, [Seated(), Seated(axial: -6f)], Request(actuator: 8, region: 1, store: 1));
        Assert.Equal([FiniteWorkRequestResult.Busy], next);
        Assert.Equal(0f, payers.Reserved[1]);
    }

    // A target below the 2⁻⁶ m/s floor, 0 included, reads NoResponse and adds no row, at rest and sliding at 6.5 m/s along the axis
    // (NoResponse before SpeedLimited); a target at the floor fires (failure excluded: a sub-floor target refused instead of acting as
    // off, or a zero-target launcher reported as too slow). A load welded to its frame is no case until ENGINE-JOINT-KINDS: every body
    // is its own weld group (Physics Core §5.5, finite-work actuator).
    [Theory]
    [InlineData(0f, 0f, FiniteWorkRequestResult.NoResponse)]
    [InlineData(0f, 6.5f, FiniteWorkRequestResult.NoResponse)]
    [InlineData(1f / 128f, 0f, FiniteWorkRequestResult.NoResponse)]
    [InlineData(1f / 128f, 6.5f, FiniteWorkRequestResult.NoResponse)]
    [InlineData(1f / 64f, 0f, FiniteWorkRequestResult.Fired)]
    [InlineData(Target, 6.5f, FiniteWorkRequestResult.SpeedLimited)]
    public void ATargetBelowTheFloorDoesNoWork(float target, float axial, FiniteWorkRequestResult expected)
    {
        var payers = new LedgerPayers();
        payers.AddStore(Full, Full);
        var table = new RowTable();
        Assert.Equal([expected], Admit(table, payers, new ChamberDepartures(), [Seated(axial: axial)],
            Request(target: target)));
        Assert.Equal(expected == FiniteWorkRequestResult.Fired ? 1 : 0, table.Count);
    }

    // The departure ends when the payload's centre leaves the region, when it is removed, or when it has rested 0.5 s relative to the
    // frame counted from the release, and Reset ends it (failure excluded: a launcher held busy by a load already on its way out or
    // gone, reporting its own departing shot as a missing charge, a load that rested before its shot read as at rest, or a departure
    // from before Reset holding a launcher Busy). After the shot, a request on a 2 J store reads Busy, not Uncharged; then each end
    // releases the region, so a request with the load still overlapping and Loading reads Unseated, or re-seated reads Fired.
    [Theory]
    [InlineData(DepartureEnd.CentreLeaves)]
    [InlineData(DepartureEnd.Removed)]
    [InlineData(DepartureEnd.Rest)]
    [InlineData(DepartureEnd.Reset)]
    public void ADepartureEndsByItsPayloadsExitRemovalOrRestAndByReset(DepartureEnd end)
    {
        var payers = new LedgerPayers();
        payers.AddStore(Full, Full);
        var departures = new ChamberDepartures();
        Assert.Equal([FiniteWorkRequestResult.Fired], Admit(new RowTable(), payers, departures, [Seated()], Request()));
        payers.Amount[0] = 2f; payers.Reserved[0] = 0f;
        Assert.Equal([FiniteWorkRequestResult.Busy], Admit(new RowTable(), payers, departures, [Seated(axial: 6f)], Request()));
        var restSubsteps = (int)MathF.Round(ChamberDepartures.RestSeconds / Step);
        switch (end)
        {
            case DepartureEnd.CentreLeaves: departures.Sample(0, true, false, 6f, 0f, Step); break;
            case DepartureEnd.Removed: departures.Sample(0, false, true, 0f, 0f, Step); break;
            case DepartureEnd.Rest:
                for (var s = 0; s < restSubsteps - 1; s++) departures.Sample(0, true, true, 0f, 0f, Step);
                Assert.True(departures.IsDeparting(0), "rest one substep short of 0.5 s still departs");
                departures.Sample(0, true, true, 0f, 0f, Step);
                break;
            case DepartureEnd.Reset: departures.Clear(); break;
            default: throw new ArgumentOutOfRangeException(nameof(end));
        }
        Assert.False(departures.IsDeparting(0));
        payers.Amount[0] = Full;
        var expected = end == DepartureEnd.CentreLeaves ? FiniteWorkRequestResult.Unseated : FiniteWorkRequestResult.Fired;
        var phase = end == DepartureEnd.CentreLeaves ? ChamberPhase.Loading : ChamberPhase.Seated;
        Assert.Equal([expected], Admit(new RowTable(), payers, departures, [Seated(phase: phase)], Request()));
    }

    public enum DepartureEnd { CentreLeaves, Removed, Rest, Reset }

    // Rest is counted from the release and a moving sample restarts it (failure excluded: a load that rested before its shot, or
    // paused once while leaving, read as at rest). Begun, sampled at rest for all but one substep of 0.5 s, then moving once, then at
    // rest for all but one substep again: the region still departs.
    [Fact]
    public void RestIsCountedFromTheReleaseAndRestartsWhenThePayloadMoves()
    {
        var departures = new ChamberDepartures();
        departures.Begin(0, Box);
        var restSubsteps = (int)MathF.Round(ChamberDepartures.RestSeconds / Step);
        for (var s = 0; s < restSubsteps - 1; s++) departures.Sample(0, true, true, 0f, 0f, Step);
        departures.Sample(0, true, true, ChamberDepartures.RestSpeed, 0f, Step);
        for (var s = 0; s < restSubsteps - 1; s++) departures.Sample(0, true, true, 0f, 0f, Step);
        Assert.True(departures.IsDeparting(0));
        Assert.True(departures.IsPayload(Box));
    }

    // The full-charge test the request and the chamber cue share (failure excluded: a cue showing uncharged a launcher that fires, or
    // charged one that refuses): 20 J − 40 µJ is inside the margin 2⁻¹⁸ × 20 J ≈ 76.3 µJ and charged; 20 J − 0.2 mJ is below it; a store
    // of capacity 0, and a full one of capacity 2⁻¹³² J, are inert and never charged.
    [Theory]
    [InlineData(20f - 40e-6f, 20f, true)]
    [InlineData(20f - 2e-4f, 20f, false)]
    [InlineData(0f, 0f, false)]
    [InlineData(1.8367099e-40f, 1.8367099e-40f, false)]
    public void TheFullChargeTestAllowsOnlyTheMinimumPayableMargin(float left, float capacity, bool charged)
    {
        Assert.Equal(1.8367099e-40f, MathF.ScaleB(1f, -132));
        Assert.Equal(charged, StorePayable.FullyCharged(left, capacity));
    }

    // ---------- Run cases: the story's rig on a Run (no gravity, μ = 0) ----------

    /// <summary>The story's rig: a 0.5 kg 0.25 m cube seated centred in a region of radius 0.3 m and half-length 0.3 m, its axis +y,
    /// declaring a width window of 0.2–0.3 m, a containment allowance of 2 mm and a maximum relative speed of 8 m/s, on a static carrier;
    /// a release of target 6 m/s on a 20 J store (or the store <paramref name="capacity"/> holding <paramref name="stored"/>).</summary>
    private static (LawScene Scene, GpuBodyId Frame, GpuBodyId Box, FiniteWorkActuatorId Actuator) Rig(float capacity = Full, float stored = Full)
    {
        var scene = new LawScene(false);
        var centre = new Vector3(0f, 3f, 0f);
        var material = new LawMaterial(0f, 0f, 0f, 0f);
        var frame = scene.StaticBox(centre, new(.1f), material: material, colliderOffset: new(0f, -2f, 0f));
        var box = scene.Box(centre, new(.125f), .5f, material, gravity: 0f);
        var actuator = scene.FiniteWork(frame, box, capacity, stored, regionRadius: .3f, halfLength: .3f, minimumWidth: .2f, maximumWidth: .3f,
            containmentAllowance: .002f, maximumRelativeSpeed: 8f, targetSpeed: Target);
        return (scene, frame, box, actuator);
    }

    /// <summary>Advances <paramref name="ticks"/> ticks of <paramref name="world"/> on <paramref name="engine"/> from
    /// <paramref name="start"/>, requesting a release of <paramref name="actuator"/> in each tick <paramref name="request"/> names
    /// (1-based); returns each committed world.</summary>
    private static List<byte[]> Ticks(LawWorld world, WorkshopPhysicsEngine engine, byte[] start, int ticks, Func<int, bool> request,
        FiniteWorkActuatorId actuator, GpuBodyId frame)
    {
        var worlds = new List<byte[]>();
        var source = start;
        var previous = PhysicsInteractionSnapshot.Empty;
        var occurrence = new ActivationOccurrence(ActivationOccurrenceKind.Contact, new(1), new(0, 0f),
            new(new(1), frame, new(1), new(0, 0f), new(0f), ActivationCauseKind.Physical));
        for (var tick = 1; tick <= ticks; tick++)
        {
            var inputs = new PhysicsTickInputs(SupplyRoutes.Enables(world.Scene), SupplyRoutes.Open(world.Scene))
            {
                PhysicalRequests = request(tick)
                    ? [new(PhysicalRequestTarget.ForActuator(actuator), PhysicalRequestOperation.Release, occurrence)] : []
            };
            var candidate = new byte[source.Length];
            var interactions = engine.Advance(source, candidate, inputs, previous);
            worlds.Add(candidate);
            (source, previous) = (candidate, interactions);
        }
        return worlds;
    }

    private static FiniteWorkActuatorRead Actuator(byte[] world) => Assert.Single(PhysicsGpuAbi.ReadFiniteWorkActuators(world));
    private static EnergyStoreRead Store(byte[] world) => Assert.Single(PhysicsGpuAbi.ReadEnergyStores(world));

    // The box on a hinged arm (a revolute about z, its anchor 0.5 m from the box's centre along the region's transverse x) is no weld,
    // so the request reads Fired and the box swings off with its centre at 6 m/s (within 1 %); its effective mass along the axis at its
    // centre is 0.5 kg + I_cm ÷ (0.5 m)² = 0.521 kg (I_cm = 0.5 kg × 2 × (0.25 m)² ÷ 12), so it is charged 0.521 × 6² = 18.75 J
    // (within 0.375 J) and the store keeps 1.25 J (failure excluded: a hinged load refused as if fixed, or charged as if free).
    [Fact]
    public void AHingedArmFiresAndIsChargedItsEffectiveMassLaunch()
    {
        var (scene, frame, box, actuator) = Rig();
        scene.Revolute(frame, box, new(new(-.5f, 0f, 0f), Quaternion.Identity), new(new(-.5f, 0f, 0f), Quaternion.Identity),
            -MathF.PI, MathF.PI, 0f, travel: RevoluteTravel.Continuous);
        var world = scene.Admit();
        var after = Ticks(world, new WorkshopPhysicsEngine(), world.Admitted, 1, _ => true, actuator, frame)[0];
        Assert.Equal((FiniteWorkRequestResult.Fired, 1u), (Actuator(after).LastResult, Actuator(after).OccurrenceCount));
        Assert.Equal(Target, LawState.Read(world.Scene, after, box).Velocity.Length(), .01f * Target);
        var effective = .5f + .5f * 2f * .25f * .25f / 12f / (.5f * .5f);
        var charge = effective * Target * Target;
        Assert.Equal(charge, Store(after).Released.Value, .02f * charge);
        Assert.Equal(Full - charge, Store(after).Energy.Value, .02f * charge);
    }

    public enum Holder { RailSled, EndStop, RopeTie, CrossSlide }

    // A joint on the payload never refuses a shot (epics.md, the actuator's joint cases; every body is its own weld group until
    // ENGINE-JOINT-KINDS, Physics Core §5.5): a rail sled (a prismatic free along the axis) reads Fired and leaves at
    // 6 m/s, charged 18 J (within 0.36 J). An end stop at the seat against the firing direction, a taut rope tie to a static anchor
    // behind the region (it only resists pulling) and a prismatic free across the axis each hold the box: the request reads Fired with
    // an occurrence count of 1, the box stays put and the store keeps exactly 20 J (a release row is debited only above its allowance
    // λ·ε_v); 0.6 s after the release, the departure having ended with the box's rest 0.5 s after it, a second request reads Fired again,
    // not Uncharged, and the store still holds exactly 20 J (failure excluded: a guided or tied load refused as if fixed, or a launcher
    // drained or jammed for the Run by a shot a joint blocked).
    [Theory]
    [InlineData(Holder.RailSled)]
    [InlineData(Holder.EndStop)]
    [InlineData(Holder.RopeTie)]
    [InlineData(Holder.CrossSlide)]
    public void AGuidedPayloadLeavesAndAJointHeldPayloadKeepsTheStoreAndFiresAgainAfterItsRest(Holder holder)
    {
        var (scene, frame, box, actuator) = Rig();
        var along = new ConstraintFrame(Vector3.Zero, Quaternion.Identity); // the prismatic's slide axis, local y, along the region's +y
        var across = new ConstraintFrame(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f)); // local y onto +x
        switch (holder)
        {
            case Holder.RailSled: scene.Prismatic(frame, box, along, along, -1f, 1f, 0f, 0f, ConnectedCollision.Disabled); break;
            case Holder.EndStop: scene.Prismatic(frame, box, along, along, -1f, 0f, 0f, 0f, ConnectedCollision.Disabled); break;
            case Holder.RopeTie: scene.Tensile(scene.StaticBox(new(0f, 1f, 0f), new(.1f)), box, 2f); break;
            case Holder.CrossSlide: scene.Prismatic(frame, box, across, across, -1f, 1f, 0f, 0f, ConnectedCollision.Disabled); break;
            default: throw new ArgumentOutOfRangeException(nameof(holder));
        }
        var world = scene.Admit();
        var worlds = Ticks(world, new WorkshopPhysicsEngine(), world.Admitted, 73, tick => tick is 1 or 73, actuator, frame);
        Assert.Equal((FiniteWorkRequestResult.Fired, 1u), (Actuator(worlds[0]).LastResult, Actuator(worlds[0]).OccurrenceCount));
        if (holder == Holder.RailSled)
        {
            Assert.Equal(Target, LawState.Read(world.Scene, worlds[0], box).Velocity.Y, .01f * Target);
            Assert.Equal(18f, Store(worlds[0]).Released.Value, .36f);
            return;
        }
        Assert.InRange(LawState.Read(world.Scene, worlds[0], box).Velocity.Length(), 0f, DriveLedger.DriveResidual);
        Assert.Equal((Full, 0f), (Store(worlds[0]).Energy.Value, Store(worlds[0]).Released.Value));
        Assert.Equal((FiniteWorkRequestResult.Fired, 2u), (Actuator(worlds[^1]).LastResult, Actuator(worlds[^1]).OccurrenceCount));
        Assert.Equal((Full, 0f), (Store(worlds[^1]).Energy.Value, Store(worlds[^1]).Released.Value));
    }

    // A departure ends when the payload's centre leaves the region: 0.06 s after the release the box's centre is 0.35–0.36 m along the
    // axis, past the 0.3 m half-length, while the box still overlaps the region (it clears it at about 0.071 s), so a request reads
    // Unseated, not Busy (failure excluded: a launcher held busy by a load already on its way out).
    [Fact]
    public void ARequestAfterTheCentreLeavesReadsUnseated()
    {
        var (scene, frame, _, actuator) = Rig();
        var world = scene.Admit();
        var worlds = Ticks(world, new WorkshopPhysicsEngine(), world.Admitted, 8, tick => tick is 1 or 8, actuator, frame);
        Assert.Equal((FiniteWorkRequestResult.Unseated, 1u), (Actuator(worlds[^1]).LastResult, Actuator(worlds[^1]).OccurrenceCount));
    }

    // Reset ends a departure (the layer model's Reset): the shot Reset 0.025 s after the release, its box 0.15 m along the axis and still
    // departing, restores the seat and the full store, and a request in the first substep of the next Run reads Fired and is charged
    // 18 J (within 0.36 J; failure excluded: a departure from before Reset holding a launcher Busy).
    [Fact]
    public void ResetEndsADepartureAndTheNextRunFires()
    {
        var (scene, frame, box, actuator) = Rig();
        var world = scene.Admit();
        var engine = new WorkshopPhysicsEngine();
        var before = Ticks(world, engine, world.Admitted, 3, tick => tick == 1, actuator, frame);
        Assert.Equal(1u, Actuator(before[^1]).OccurrenceCount);
        engine.Reset();
        var after = Ticks(world, engine, world.Admitted, 1, _ => true, actuator, frame)[0];
        Assert.Equal((FiniteWorkRequestResult.Fired, 1u), (Actuator(after).LastResult, Actuator(after).OccurrenceCount));
        Assert.Equal(18f, Store(after).Released.Value, .36f);
        Assert.Equal(Target, LawState.Read(world.Scene, after, box).Velocity.Y, .01f * Target);
    }

    // The chamber cue reads the request's own full-charge test (epics.md, the cue; Physics Core §5.5): with the box seated and the store
    // at 20 J − 40 µJ, inside the full-charge margin 2⁻¹⁸ × 20 J ≈ 76.3 µJ, the cue reads SeatedCharged and a request Fired; at
    // 20 J − 0.2 mJ the cue reads SeatedUncharged and a request Uncharged; a store binding (the stored fraction, mapped 0 to 1) on a
    // capacity-0 store and on a full store of capacity 2⁻¹³², both inert, reads 0, the cue SeatedUncharged and a request Uncharged
    // (failure excluded: a cue showing uncharged a launcher that fires, or charged one that refuses).
    //
    // The same two bindings read the device's committed state after the request and after Reset (RAD-09 N4, the stored-fraction
    // presentation). The request comes from the device's own activation network, the only way a device takes one: a powered
    // oscillator (interval 3 ticks, fed by a battery's source node) routed to the actuator's physical request node, so the first
    // request is composed from the committed activations a few ticks into the Run, the box seated and the store at its preload. On the
    // first committed tick whose read carries the request's result: when Fired, the fraction falls by the shot's charge, 18 J of 20 J
    // (0.5 kg × 6 m/s × 6 m/s, within the story's 2 %, 0.36 J, so 0.018 of the fraction), to (stored − 18 J) ÷ 20 J, and the state reads
    // Departing (failure: a fraction still showing the preload, 1.0, or the whole store reserved for the shot, 0); when Uncharged, the
    // fraction is exactly the preload's and the state SeatedUncharged (failure: a refused request moving the gauge). Reset restores the
    // authored state: the device's re-admission reads the authored fraction with the chamber Empty (state value 0), and its first
    // committed tick, before the oscillator's first request, reads the preload's fraction and cue again (failure: a gauge or cue keeping
    // the fired shot across Reset).
    [Theory]
    [InlineData(20f, 19.99996f, FiniteWorkObservationState.SeatedCharged, FiniteWorkRequestResult.Fired)]
    [InlineData(20f, 19.9998f, FiniteWorkObservationState.SeatedUncharged, FiniteWorkRequestResult.Uncharged)]
    [InlineData(0f, 0f, FiniteWorkObservationState.SeatedUncharged, FiniteWorkRequestResult.Uncharged)]
    [InlineData(1.8367099e-40f, 1.8367099e-40f, FiniteWorkObservationState.SeatedUncharged, FiniteWorkRequestResult.Uncharged)]
    public async Task TheChamberCueReadsTheRequestsFullChargeTest(float capacity, float stored, FiniteWorkObservationState cue,
        FiniteWorkRequestResult result)
    {
        var (scene, frame, _, actuator) = Rig(capacity, stored);
        var battery = scene.StaticBox(new(3f, 0f, 0f), new(.1f));
        scene.Source(battery);
        var world = scene.Admit();
        var provider = world.Scene.SupplyGraph.Nodes.ToArray().Single(node => node.Kind == SupplyNodeKind.Source).Id;
        ActivationNodeDeclaration[] nodes =
        [
            new(new(1), battery, ActivationNodeKind.Oscillator, default, IntervalTicks: 3, PowerProvider: provider),
            new(new(2), frame, ActivationNodeKind.PhysicalRequest, default, RequestTarget: PhysicalRequestTarget.ForActuator(actuator),
                RequestOperation: PhysicalRequestOperation.Release),
        ];
        var activation = RuntimeTestServices.Core.CreateActivation(nodes, [new(new(1), new(2), PortRole.ActivationIn)]);
        var store = world.Scene.FiniteWorkActuators[0].Store;
        var fraction = new CompiledPresentationBinding(PresentationProperty.LocalY, PresentationDriver.CommittedStoredFraction,
            PresentationValueMapping.ClampToEndpoints, 0f, 1f, PresentationCurve.Linear, 0f, PresentationOverlap.Replace,
            0f, 0f, null, SimulationEventKind.None, PresentationEventMagnitude.Any);
        var availability = fraction with { Property = PresentationProperty.LocalX, Driver = PresentationDriver.CommittedFiniteWorkState,
            Mapping = PresentationValueMapping.StateValues, From = 0f, To = 1f, FiniteWorkValues = new(0f, 1f, 2f, 3f, 4f, 5f) };
        CompiledPresentationTrack[] tracks =
        [
            new(new(WorkshopDeclaredPresentation.TargetBase), frame, 0, fraction, default, 0f, Store: store),
            new(new(WorkshopDeclaredPresentation.TargetBase + 1), frame, 1, availability, default, 0f, FiniteWork: actuator, Store: store)
        ];
        var settings = WorkshopCadenceSettings.Default();
        var compiled = RuntimeTestServices.Core.CreateScene(new(1), new(1), settings, world.Scene,
            activation, tracks, world.Scene.Bodies.ToArray().Select(body => body.Id), []);
        await using var device = new WorkshopGpuDevice(new BrowserGpuTransport(new EventRingPublication()), world.Scene.Document);
        var profile = new WorkshopGpuProfile(settings.Simulation, settings.Physical, new(1));
        var admitted = await device.Admit(compiled, new(1), profile, new(1));
        device.Commit(new(1));
        var controls = new WorkshopTickControls([ElectricalEnable.Enabled]);
        var advanced = await device.Advance(admitted.Read, new(2), controls);
        device.Commit(new(2));
        Assert.Equal(ChamberPhase.Seated, advanced.Read.ChamberRegions[0].Phase);
        float[] Values(WorkshopRead read, ulong publication) => new WorkshopDeclaredPresentation(RuntimeTestServices.Animation, compiled,
                new WorkshopResponse(default, WorkshopResponseKind.Read, new(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
                    WorkshopSimulationPhase.Running,
                    read with { Revision = new(publication), Capture = new(WorkshopClockDomain.SimulationMonotonic, new(1), new(0), new(0)) },
                    new(101, 206), new(publication), new(1), new(1), new(1)))
            .Advance(AnimationTestTime.Seconds(read.Tick.Value / 120d))
            .OrderBy(sample => sample.Binding).Select(sample => BitConverter.UInt32BitsToSingle(sample.Value.CanonicalBits)).ToArray();
        var expectedFraction = StorePayable.Inert(capacity) ? 0f : stored / capacity;
        Assert.Null(advanced.Read.FiniteWorkActuators[0].LastResult);
        Assert.Equal(new[] { expectedFraction, (float)cue }, Values(advanced.Read, 2));

        var read = advanced.Read;
        ulong sequence = 2;
        for (var tick = 0; tick < 12 && read.FiniteWorkActuators[0].LastResult is null; tick++) // generous guard: interval 3
        {
            sequence++;
            read = (await device.Advance(read, new(sequence), controls)).Read;
            device.Commit(new(sequence));
        }
        Assert.Equal(result, read.FiniteWorkActuators[0].LastResult);
        var requested = Values(read, sequence);
        if (result == FiniteWorkRequestResult.Fired)
        {
            Assert.Equal((stored - 18f) / capacity, requested[0], .36f / capacity);
            Assert.Equal((float)FiniteWorkObservationState.Departing, requested[1]);
        }
        else Assert.Equal(new[] { expectedFraction, (float)cue }, requested);

        var readmitted = await device.Admit(compiled, new(2), profile, new(++sequence));
        device.Commit(new(sequence));
        Assert.Equal((stored, ChamberPhase.Empty), (readmitted.Read.EnergyStores[0].Energy.Value, readmitted.Read.ChamberRegions[0].Phase));
        Assert.Equal(new[] { expectedFraction, (float)FiniteWorkObservationState.Empty }, Values(readmitted.Read, sequence));
        var first = (await device.Advance(readmitted.Read, new(++sequence), controls)).Read;
        device.Commit(new(sequence));
        Assert.Null(first.FiniteWorkActuators[0].LastResult);
        Assert.Equal(new[] { expectedFraction, (float)cue }, Values(first, sequence));
    }
}
