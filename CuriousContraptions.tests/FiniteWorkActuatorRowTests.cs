using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The <c>FiniteWorkActuator</c> release (Physics Core §5.5, finite-work actuator; story ENGINE-ROW-KERNEL's actuator case) on
/// Runs of the story's rig: a 0.5 kg box seated in a region whose axis is +y, a release of target 6 m/s on a full 20 J store, no
/// gravity, μ = 0. Each request's typed result is the first that applies in the precedence; an admitted request adds the release row,
/// reserves the full shot and starts the region's departure; a refusal adds nothing and lives for its substep. The departure's
/// removal end and its rest count's restart are read on the region's departure table, where a Run cannot stage them. Tolerances are the story's: each
/// speed within 1 %, each charge within 2 %.</summary>
public sealed class FiniteWorkActuatorRowTests
{
    private const float Step = 1f / 480f;
    private const float Target = 6f, Full = 20f;
    private const float Charge = 12f; // W: 0.1 J a tick at 120 Hz
    private const uint Box = 1, Carrier = 2;
    private static readonly LawMaterial Frictionless = new(0f, 0f, 0f, 0f);

    private static ChamberSample Seated(uint occupant = Box, float axial = 0f, ChamberPhase phase = ChamberPhase.Seated) =>
        new(phase, occupant, Vector3.Zero, Carrier, false, new(-.5f, 0f, 0f), Vector3.UnitX, axial);

    private static FiniteWorkRequest Request() => new(7, 0, 0, 0, Target, FiniteWorkClearance.Clear);

    private static FiniteWorkRequestResult[] Admit(LedgerPayers payers, ChamberDepartures departures, ChamberSample[] regions,
        params FiniteWorkRequest[] requests)
    {
        var results = new FiniteWorkRequestResult[requests.Length];
        FiniteWorkAdmission.Admit(payers, departures, regions, requests, results, new float[requests.Length]);
        return results;
    }

    /// <summary>The story's rig: a 0.5 kg cube of half-size <paramref name="half"/> (0.125 m) seated centred (or offset by
    /// <paramref name="boxOffset"/>) in a region of radius 0.3 m and half-length 0.3 m, its axis +y, declaring a width window of
    /// <paramref name="minimumWidth"/>–<paramref name="maximumWidth"/> (0.2–0.3 m), a containment allowance of 2 mm and a maximum
    /// relative speed of 8 m/s, on a static carrier (or a free 2 kg one); a release of <paramref name="targetSpeed"/> (6 m/s) on a store
    /// of <paramref name="capacity"/> holding <paramref name="stored"/> (20 J), charged at 12 W from a supply when
    /// <paramref name="charging"/>.</summary>
    private static (LawScene Scene, GpuBodyId Frame, GpuBodyId Box, FiniteWorkActuatorId Actuator) Rig(float capacity = Full,
        float stored = Full, float half = .125f, Quaternion? turn = null, float minimumWidth = .2f, float maximumWidth = .3f,
        float targetSpeed = Target, float sliding = 0f, Vector3 boxOffset = default, BodyTargetSet? targets = null,
        bool freeCarrier = false, bool charging = false, bool staticTarget = false)
    {
        var scene = new LawScene(false);
        var centre = new Vector3(0f, 3f, 0f);
        if (staticTarget) targets = new BodyTargetSet(BodyTargetKind.NamedBody, scene.StaticBox(centre, new(.125f)));
        var frame = freeCarrier
            ? scene.Sphere(centre, .1f, 2f, Frictionless, Vector3.Zero, Vector3.Zero, 0f, 0f, new(0f, -2f, 0f))
            : scene.StaticBox(centre, new(.1f), material: Frictionless, colliderOffset: new(0f, -2f, 0f));
        var box = scene.Box(centre + boxOffset, new(half), .5f, Frictionless, turn, new(0f, sliding, 0f), gravity: 0f);
        EnergyStoreId? store = null;
        if (charging)
        {
            store = scene.EnergyStore(frame, capacity, stored, Charge);
            scene.StoreConsumer(frame, scene.LimitedSource(scene.StaticBox(new(3f, 0f, 0f), new(.1f)), 100f, Charge), store.Value);
        }
        var actuator = scene.FiniteWork(frame, box, capacity, stored, targets: targets, regionHalfExtents: new(.3f),
            minimumWidth: minimumWidth, maximumWidth: maximumWidth, containmentAllowance: .002f, maximumRelativeSpeed: 8f,
            sharedStore: store, targetSpeed: targetSpeed);
        return (scene, frame, box, actuator);
    }

    /// <summary>Runs <paramref name="ticks"/> ticks of <paramref name="world"/> from its admission on a new engine, requesting a release
    /// of each actuator <paramref name="requests"/> lists for a tick (1-based), in that listed order, with the store's supply route
    /// closed when <paramref name="charging"/>; returns each committed world.</summary>
    private static List<byte[]> Ticks(LawWorld world, int ticks, Func<int, FiniteWorkActuatorId[]> requests, GpuBodyId frame,
        bool charging = false)
    {
        var engine = new WorkshopPhysicsEngine();
        var worlds = new List<byte[]>();
        var source = world.Admitted;
        var previous = PhysicsInteractionSnapshot.Empty;
        var occurrence = new ActivationOccurrence(ActivationOccurrenceKind.Contact, new(1), new(0, 0f),
            new(new(1), frame, new(1), new(0, 0f), new(0f), ActivationCauseKind.Physical));
        for (var tick = 1; tick <= ticks; tick++)
        {
            var inputs = new PhysicsTickInputs(SupplyRoutes.Enables(world.Scene), SupplyRoutes.Open(world.Scene))
            {
                DriveStores = SupplyRoutes.NoStores(world.Scene),
                PhysicalRequests = [.. requests(tick).Select(actuator => new PhysicalRequestInput(PhysicalRequestTarget.ForActuator(actuator),
                    PhysicalRequestOperation.Release, occurrence))],
                StorageRoutes = charging ? new[] { true } : []
            };
            var candidate = new byte[source.Length];
            var interactions = engine.Advance(source, candidate, inputs, previous);
            worlds.Add(candidate);
            (source, previous) = (candidate, interactions);
        }
        return worlds;
    }

    /// <summary>Requests <paramref name="actuator"/> in each of <paramref name="ticks"/>.</summary>
    private static Func<int, FiniteWorkActuatorId[]> At(FiniteWorkActuatorId actuator, params int[] ticks) =>
        tick => ticks.Contains(tick) ? new[] { actuator } : [];

    private static FiniteWorkActuatorRead Actuator(byte[] world) => Assert.Single(PhysicsGpuAbi.ReadFiniteWorkActuators(world));
    private static EnergyStoreRead Store(byte[] world) => Assert.Single(PhysicsGpuAbi.ReadEnergyStores(world));

    // The base shot after the box has rested 1 s in its seat: the box leaves at the target along the region's axis and the store is
    // charged the work done, the energy its bodies gained, keeping the rest (failure excluded: a launch faster or slower than its store
    // buys, a store paying more or less than the work done, or a launcher with no recoil). On the static carrier: 6 m/s, charged
    // ½ · 0.5 kg · (6 m/s)² = 9 J, keeping 11 J. On a free 2 kg carrier (the release's line through both centres of mass,
    // m_eff = 0.4 kg): the box at 4.8 m/s, the carrier back at 1.2 m/s, summed momentum zero (within 1 % of the 2.4 N·s shot), charged
    // ½ · 0.4 kg · (6 m/s)² = 7.2 J, keeping 12.8 J; a store charged at the target speed throughout pays twice as much. A request in the
    // next tick, the box 0.05 m along the axis and still departing, reads Busy, not Uncharged, and the store keeps what the shot left:
    // the rest that ends a departure is counted from the release, so the second before it does not end it (failure excluded: a launcher
    // reporting its own departing shot as a missing charge; defect: Uncharged, or Fired on 11 J).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheShotLeavesAtItsTargetAndItsStoreIsChargedTheWorkDone(bool freeCarrier)
    {
        var (scene, frame, box, actuator) = Rig(freeCarrier: freeCarrier);
        var world = scene.Admit();
        var worlds = Ticks(world, 122, At(actuator, 121, 122), frame);
        var (shot, next) = (worlds[120], worlds[121]);
        Assert.Equal((FiniteWorkRequestResult.Fired, 1u), (Actuator(shot).LastResult, Actuator(shot).OccurrenceCount));
        var (boxSpeed, carrierSpeed, charge) = freeCarrier ? (4.8f, -1.2f, 7.2f) : (Target, 0f, 9f);
        var boxVelocity = LawState.Read(world.Scene, shot, box).Velocity.Y;
        Assert.Equal(boxSpeed, boxVelocity, .01f * boxSpeed);
        if (freeCarrier)
        {
            var carrierVelocity = LawState.Read(world.Scene, shot, frame).Velocity.Y;
            Assert.Equal(carrierSpeed, carrierVelocity, .01f * MathF.Abs(carrierSpeed));
            Assert.Equal(0f, .5f * boxVelocity + 2f * carrierVelocity, .01f * 2.4f);
        }
        Assert.Equal(charge, Store(shot).Released.Value, .02f * charge);
        Assert.Equal(Full - charge, Store(shot).Energy.Value, .02f * charge);
        Assert.Equal((FiniteWorkRequestResult.Busy, 1u), (Actuator(next).LastResult, Actuator(next).OccurrenceCount));
        Assert.Equal(Store(shot).Energy.Value, Store(next).Energy.Value);
    }

    public enum Extra { None, Wall, Outside, StaticOnly, StaticNamed, SecondBox }

    // Each request's result is the first that applies (Physics Core §5.5; failure excluded: a launcher reporting a cause other than the
    // first one the player must fix, firing a load outside its declared size, choosing one of two loads, firing into a wall, paid for
    // work it cannot do, or firing part-charged). Every refusal debits nothing (the store keeps exactly what it held), starts nothing
    // and leaves the box's velocity as it was (within 1 % of the target; a fired row would add 6 m/s); a Fired row sends the box off at
    // its target (6 m/s within 1 %, the floor's 2⁻⁶ m/s within half of itself, a refusal leaving 0) and is charged ½ · 0.5 kg ·
    // target² (9 J within 2 %; the floor's 0.06 mJ is the same law at a size no gameplay reads, so it is not asserted).
    //  - The width window and orientation (no single cube size seats everywhere; widths are read across the region's transverse
    //    axes): the 0.35 m cube in a region declaring 0.3–0.4 m fires, the 0.25 m cube there reads Unseated; the 0.25 m cube turned 45°
    //    about the region's axis (0.354 m wide across each transverse axis, cross-section half-diagonal 0.177 m, still contained) reads
    //    Unseated in the 0.2–0.3 m region and fires in the 0.3–0.4 m one. The 0.35 m cube alone in the 0.2–0.3 m region is the walled
    //    row's: Unseated there before Obstructed means the window refused it.
    //  - Only a static 0.25 m box overlapping the region, the dynamic box 1 m beside it and every dynamic body a target: Empty,
    //    occupants being dynamic target bodies only (failure: a launcher reporting a part fixed to the world as a load). The same
    //    static box named as the region's only target is admitted and reads Empty too: a static body never occupies a region
    //    (failure: a launcher refusing the construction, or firing at a part fixed to the world).
    //  - Pairs: two occupants (a second 0.5 kg 0.25 m box 10 mm beside the first, every dynamic body a target), one of them the
    //    0.35 m cube, Ambiguous before Unseated, and with a 19 J store Ambiguous before Uncharged; the 0.35 m cube with a wall across
    //    the exit sweep (a static plate 3.48–3.52 m high, its underside 0.355 m above the 0.25 m box's top face, inside the 0.445 m
    //    sweep that carries the box to 3.32–3.57 m) Unseated before Obstructed; the wall with a 19 J store Obstructed before
    //    Uncharged; a TargetSpeed 0 actuator on a 19 J store Uncharged before NoResponse; the box 1 m outside the region on a 19 J
    //    store Empty before Uncharged.
    //  - Sliding at 6.5 m/s along the axis (under the 8 m/s maximum, so Seated): SpeedLimited with the 6 m/s target; TargetSpeed 0 and
    //    2⁻⁷ m/s, below the 2⁻⁶ m/s floor, at rest and sliding: NoResponse, before SpeedLimited; the floor itself at rest fires.
    [Theory]
    [InlineData(.175f, false, .3f, .4f, Full, Target, 0f, Extra.None, FiniteWorkRequestResult.Fired)]
    [InlineData(.125f, false, .3f, .4f, Full, Target, 0f, Extra.None, FiniteWorkRequestResult.Unseated)]
    [InlineData(.125f, true, .2f, .3f, Full, Target, 0f, Extra.None, FiniteWorkRequestResult.Unseated)]
    [InlineData(.125f, true, .3f, .4f, Full, Target, 0f, Extra.None, FiniteWorkRequestResult.Fired)]
    [InlineData(.125f, false, .2f, .3f, Full, Target, 0f, Extra.StaticOnly, FiniteWorkRequestResult.Empty)]
    [InlineData(.125f, false, .2f, .3f, Full, Target, 0f, Extra.StaticNamed, FiniteWorkRequestResult.Empty)]
    [InlineData(.175f, false, .2f, .3f, Full, Target, 0f, Extra.SecondBox, FiniteWorkRequestResult.Ambiguous)]
    [InlineData(.125f, false, .2f, .3f, 19f, Target, 0f, Extra.SecondBox, FiniteWorkRequestResult.Ambiguous)]
    [InlineData(.175f, false, .2f, .3f, Full, Target, 0f, Extra.Wall, FiniteWorkRequestResult.Unseated)]
    [InlineData(.125f, false, .2f, .3f, 19f, Target, 0f, Extra.Wall, FiniteWorkRequestResult.Obstructed)]
    [InlineData(.125f, false, .2f, .3f, 19f, 0f, 0f, Extra.None, FiniteWorkRequestResult.Uncharged)]
    [InlineData(.125f, false, .2f, .3f, 19f, Target, 0f, Extra.Outside, FiniteWorkRequestResult.Empty)]
    [InlineData(.125f, false, .2f, .3f, Full, Target, 6.5f, Extra.None, FiniteWorkRequestResult.SpeedLimited)]
    [InlineData(.125f, false, .2f, .3f, Full, 0f, 0f, Extra.None, FiniteWorkRequestResult.NoResponse)]
    [InlineData(.125f, false, .2f, .3f, Full, 0f, 6.5f, Extra.None, FiniteWorkRequestResult.NoResponse)]
    [InlineData(.125f, false, .2f, .3f, Full, 1f / 128f, 0f, Extra.None, FiniteWorkRequestResult.NoResponse)]
    [InlineData(.125f, false, .2f, .3f, Full, 1f / 128f, 6.5f, Extra.None, FiniteWorkRequestResult.NoResponse)]
    [InlineData(.125f, false, .2f, .3f, Full, 1f / 64f, 0f, Extra.None, FiniteWorkRequestResult.Fired)]
    public void ARequestReadsTheFirstResultThatApplies(float half, bool turned, float minimumWidth, float maximumWidth, float stored,
        float targetSpeed, float sliding, Extra extra, FiniteWorkRequestResult expected)
    {
        var everyDynamic = extra is Extra.SecondBox or Extra.StaticOnly
            ? new BodyTargetSet(BodyTargetKind.AllDynamic, default) : (BodyTargetSet?)null;
        var (scene, frame, box, actuator) = Rig(stored: stored, half: half,
            turn: turned ? Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 4f) : null, minimumWidth: minimumWidth,
            maximumWidth: maximumWidth, targetSpeed: targetSpeed, sliding: sliding,
            boxOffset: extra is Extra.Outside or Extra.StaticOnly or Extra.StaticNamed ? new Vector3(0f, 0f, 1f) : Vector3.Zero,
            targets: everyDynamic, staticTarget: extra == Extra.StaticNamed);
        switch (extra)
        {
            case Extra.Wall: scene.StaticBox(new(0f, 3.5f, 0f), new(.3f, .02f, .3f)); break;
            case Extra.StaticOnly: scene.StaticBox(new(0f, 3f, 0f), new(.125f)); break;
            case Extra.SecondBox: scene.Box(new(0f, 3f + half + .135f, 0f), new(.125f), .5f, Frictionless, gravity: 0f); break;
        }
        var world = scene.Admit();
        var after = Ticks(world, 1, At(actuator, 1), frame)[0];
        var fired = expected == FiniteWorkRequestResult.Fired;
        Assert.Equal((expected, fired ? 1u : 0u), (Actuator(after).LastResult, Actuator(after).OccurrenceCount));
        var velocity = LawState.Read(world.Scene, after, box).Velocity.Y;
        if (!fired)
        {
            Assert.Equal((stored, 0f), (Store(after).Energy.Value, Store(after).Released.Value));
            Assert.Equal(sliding, velocity, .01f * Target);
            return;
        }
        Assert.Equal(targetSpeed, velocity, MathF.Min(.01f * Target, targetSpeed / 2f));
        if (targetSpeed < Target) return;
        Assert.Equal(9f, Store(after).Released.Value, .18f);
        Assert.Equal(Full - 9f, Store(after).Energy.Value, .18f);
    }

    // A refused request lives only for its substep (Physics Core §5.5; failure excluded: a launcher firing on a stale request). The store
    // holds 19.75 J, charged at 12 W (0.1 J a tick, credited at tick start before the tick's admission): tick 1's request meets
    // 19.85 J, below the full-charge test, and reads Uncharged; the store is full, 20 J (within half the 2⁻¹⁸ × 20 J ≈ 76 µJ margin),
    // from tick 3; at tick 4, no request since tick 1, nothing has fired (count 0, the box at rest, nothing released; defect: count 1,
    // the box at 6 m/s); a new request at tick 5 fires, 6 m/s, charged 9 J.
    [Fact]
    public void ARefusedRequestLivesOnlyForItsSubstep()
    {
        var (scene, frame, box, actuator) = Rig(stored: 19.75f, charging: true);
        var world = scene.Admit();
        var worlds = Ticks(world, 5, At(actuator, 1, 5), frame, charging: true);
        Assert.Equal((FiniteWorkRequestResult.Uncharged, 0u), (Actuator(worlds[0]).LastResult, Actuator(worlds[0]).OccurrenceCount));
        var full = worlds[3];
        Assert.InRange(Store(full).Energy.Value, Full - 38e-6f, Full);
        Assert.Equal((0u, 0f), (Actuator(full).OccurrenceCount, Store(full).Released.Value));
        Assert.Equal(Vector3.Zero, LawState.Read(world.Scene, full, box).Velocity);
        Assert.Equal((FiniteWorkRequestResult.Fired, 1u), (Actuator(worlds[4]).LastResult, Actuator(worlds[4]).OccurrenceCount));
        Assert.Equal(Target, LawState.Read(world.Scene, worlds[4], box).Velocity.Y, .01f * Target);
        Assert.Equal(9f, Store(worlds[4]).Released.Value, .18f);
    }

    // Two actuators sharing one region, each with its own store, requested in one tick and listed out of canonical order (the second
    // first): requests are taken in canonical order, so from full stores the first reads Fired and the second Busy (the departure the
    // first's admission starts belongs to the region), and with 19 J stores both read Uncharged, a refusal starting no departure; the
    // second's store keeps what it held, nothing released (failure excluded: one load launched, or paid for, twice in one substep, a
    // result decided by the order requests arrived, or a refusal making the region Busy; defects: the second Fired and debited 9 J, or
    // Busy at 19 J).
    [Theory]
    [InlineData(Full, FiniteWorkRequestResult.Fired, FiniteWorkRequestResult.Busy)]
    [InlineData(19f, FiniteWorkRequestResult.Uncharged, FiniteWorkRequestResult.Uncharged)]
    public void ActuatorsSharingARegionObserveItsDeparture(float stored, FiniteWorkRequestResult first, FiniteWorkRequestResult second)
    {
        var (scene, frame, box, actuator) = Rig(stored: stored);
        var sharing = scene.SharingRegion(actuator, Full, stored);
        var world = scene.Admit();
        var after = Ticks(world, 1, _ => [sharing, actuator], frame)[0];
        var actuators = PhysicsGpuAbi.ReadFiniteWorkActuators(after);
        var stores = PhysicsGpuAbi.ReadEnergyStores(after);
        var fired = first == FiniteWorkRequestResult.Fired;
        Assert.Equal((first, fired ? 1u : 0u), (actuators[0].LastResult, actuators[0].OccurrenceCount));
        Assert.Equal((second, 0u), (actuators[1].LastResult, actuators[1].OccurrenceCount));
        Assert.Equal((stored, 0f), (stores[1].Energy.Value, stores[1].Released.Value));
        Assert.Equal(fired ? Target : 0f, LawState.Read(world.Scene, after, box).Velocity.Y, .01f * Target);
    }

    // Two actuators sharing one 20 J store, each with its own region, frame and seated box (4 m apart), requested in one tick: the first
    // in canonical order fires and is charged 9 J; the second reads Uncharged, its balance read after the first's reservation, its box
    // stays at rest and the store keeps 11 J (within 0.18 J; failure excluded: one full store paying two shots, or two launches each
    // part-paid).
    [Fact]
    public void ActuatorsSharingAStoreFireOneFullShot()
    {
        var scene = new LawScene(false);
        var firstFrame = scene.StaticBox(new(0f, 3f, 0f), new(.1f), material: Frictionless, colliderOffset: new(0f, -2f, 0f));
        var secondFrame = scene.StaticBox(new(0f, 3f, 4f), new(.1f), material: Frictionless, colliderOffset: new(0f, -2f, 0f));
        var firstBox = scene.Box(new(0f, 3f, 0f), new(.125f), .5f, Frictionless, gravity: 0f);
        var secondBox = scene.Box(new(0f, 3f, 4f), new(.125f), .5f, Frictionless, gravity: 0f);
        var store = scene.EnergyStore(firstFrame, Full, Full);
        FiniteWorkActuatorId Release(GpuBodyId frame, GpuBodyId box) => scene.FiniteWork(frame, box, Full, Full,
            regionHalfExtents: new(.3f), minimumWidth: .2f, maximumWidth: .3f, containmentAllowance: .002f, maximumRelativeSpeed: 8f,
            sharedStore: store, targetSpeed: Target);
        var first = Release(firstFrame, firstBox);
        var second = Release(secondFrame, secondBox);
        var world = scene.Admit();
        var after = Ticks(world, 1, _ => [first, second], firstFrame)[0];
        var actuators = PhysicsGpuAbi.ReadFiniteWorkActuators(after);
        Assert.Equal((FiniteWorkRequestResult.Fired, FiniteWorkRequestResult.Uncharged), (actuators[0].LastResult, actuators[1].LastResult));
        Assert.Equal(Target, LawState.Read(world.Scene, after, firstBox).Velocity.Y, .01f * Target);
        Assert.Equal(Vector3.Zero, LawState.Read(world.Scene, after, secondBox).Velocity);
        Assert.Equal(9f, Store(after).Released.Value, .18f);
        Assert.Equal(Full - 9f, Store(after).Energy.Value, .18f);
    }

    // A payload seated in two overlapping regions is one payload (failure excluded: a load launched by one chamber fired back by an
    // overlapping one, or paid for twice). A second actuator with its own full 20 J store and its own region, identical to the first's
    // but centred 0.05 m behind it on the axis line and pointing the opposite way (box faces 0.075 m and 0.175 m from its centre, within
    // its 0.3 m half-length), holds the seated box too. Requested in one tick, the first fires and the second reads Busy, its occupant
    // the payload of a request admitted earlier in the substep; requested again in the next tick, the box 0.05 m along at 6 m/s and
    // still Seated in the second region (faces 0.025 m and 0.225 m from its centre, relative speed 6 m/s under the 8 m/s maximum, axial
    // speed −6 m/s along its direction), the second reads Busy again, its occupant the payload of the first region's departure; the box
    // keeps 6 m/s (within 1 %; a shot back would stop or reverse it) and the second store keeps 20 J, nothing released.
    [Fact]
    public void APayloadSeatedInTwoRegionsIsOnePayload()
    {
        var (scene, frame, box, actuator) = Rig();
        var behind = scene.FiniteWork(frame, box, Full, Full, regionCentre: new(0f, -.05f, 0f),
            regionRotation: new Quaternion(1f, 0f, 0f, 0f), regionHalfExtents: new(.3f), minimumWidth: .2f, maximumWidth: .3f,
            containmentAllowance: .002f, maximumRelativeSpeed: 8f, targetSpeed: Target);
        var world = scene.Admit();
        var worlds = Ticks(world, 2, tick => tick == 1 ? new[] { actuator, behind } : [behind], frame);
        var first = PhysicsGpuAbi.ReadFiniteWorkActuators(worlds[0]);
        Assert.Equal((FiniteWorkRequestResult.Fired, FiniteWorkRequestResult.Busy), (first[0].LastResult, first[1].LastResult));
        var next = PhysicsGpuAbi.ReadFiniteWorkActuators(worlds[1]);
        Assert.Equal((FiniteWorkRequestResult.Busy, 0u), (next[1].LastResult, next[1].OccurrenceCount));
        Assert.Equal(Target, LawState.Read(world.Scene, worlds[1], box).Velocity.Y, .01f * Target);
        var behindStore = PhysicsGpuAbi.ReadEnergyStores(worlds[1])[1];
        Assert.Equal((Full, 0f), (behindStore.Energy.Value, behindStore.Released.Value));
    }

    /// <summary>One store payer of capacity 20 J holding <paramref name="balance"/>.</summary>
    private static LedgerPayers StoreHolding(float balance)
    {
        var payers = new LedgerPayers();
        payers.AddStore(balance, Full);
        return payers;
    }

    // The departure ends when its payload is removed, on the region's departure table, where no Run can remove a payload (failure
    // excluded: a launcher held busy by a load already gone). After the shot, a request on a 2 J store reads Busy; once the payload is
    // removed the region no longer departs and a re-seated request on a full store reads Fired. The departure's other end, rest for
    // 0.5 s counted from the release, is the joint-held rows' Run in
    // AGuidedPayloadLeavesAndAJointHeldPayloadKeepsTheStoreAndFiresAgainAfterItsRest (fired again 0.6 s after the release, the
    // departure having ended with the box's rest); a rest one substep short of 0.5 s still departing is
    // RestIsCountedFromTheReleaseAndRestartsWhenThePayloadMoves's last reading.
    [Fact]
    public void ADepartureEndsWhenItsPayloadIsRemoved()
    {
        var departures = new ChamberDepartures();
        Assert.Equal([FiniteWorkRequestResult.Fired], Admit(StoreHolding(Full), departures, [Seated()], Request()));
        Assert.Equal([FiniteWorkRequestResult.Busy], Admit(StoreHolding(2f), departures, [Seated(axial: 6f)], Request()));
        departures.Sample(0, false, true, 0f, 0f, Step);
        Assert.False(departures.IsDeparting(0));
        Assert.Equal([FiniteWorkRequestResult.Fired], Admit(StoreHolding(Full), departures, [Seated()], Request()));
    }

    // A Seated payload whose exit sweep is unresolved reads Obstructed, before Uncharged (Physics Core §5.5 precedence; failure
    // excluded: a launcher firing a load whose way out it cannot establish), on the precedence itself, since no Run stages an
    // unresolved sweep; an unresolved occupancy is
    // FiniteWorkResponseTests.AnUnresolvedOccupancyReadsObstructedBeforeUnchargedOrAmbiguous's Run.
    [Fact]
    public void AnUnresolvedExitSweepReadsObstructed() =>
        Assert.Equal(FiniteWorkRequestResult.Obstructed,
            FiniteWorkAdmission.Decide(false, ChamberPhase.Seated, FiniteWorkClearance.GeometryUnresolved, false, false, false));

    // A departing region reads Busy before an unresolved occupancy reads Obstructed (Physics Core §5.5 precedence: Busy, then
    // Obstructed for phase GeometryUnresolved; failure excluded: a launcher reporting its own departing shot as a geometry fault the
    // player cannot fix). Zero gravity, μ = 0, a static frame at y = 3 m (its collider 2 m below), a region of radius 0.625 m and
    // half-length 1 m along +y about it (y 2–4 m), containment allowance 0, a width window of 0.2–1.1 m, every dynamic body a target and
    // a full 20 J store. The 0.5 kg 0.25 m box seated 0.5 m up the axis is held by an end stop against the firing direction (the
    // joint-held rows' end stop), so its request at tick 1 fires, the box stays put and the departure lasts until the box has rested
    // 0.5 s from the release. The unresolved body is a sleeve like that of
    // FiniteWorkResponseTests.AnUnresolvedOccupancyReadsObstructedBeforeUnchargedOrAmbiguous: 6 m long, it starts with its top 50 mm
    // below the region and rises round it at 4 m/s, 1.1 to 1.8 mm clear of the region's wall, of which it covers 1.75 m by 0.45 s
    // (tick 54) and all by 0.52 s (tick 62). Requested at tick 54, inside
    // the departure and with the occupancy unresolved, the request reads Busy; requested again at tick 73 (0.61 s), after the departure
    // has ended (the joint-held rows fire again at that tick), the same geometry reads Obstructed with the region's committed phase
    // GeometryUnresolved, the control that the occupancy is unresolved without the departure. Neither request fires (occurrence count
    // 1) and the store keeps what it held. Prediction before the first Run: Busy at tick 54, Obstructed and GeometryUnresolved at
    // tick 73, the store at 20 J throughout.
    [Fact]
    public void ADepartingRegionReadsBusyBeforeItsUnresolvedOccupancy()
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0f, 3f, 0f), new(.1f), material: Frictionless, colliderOffset: new(0f, -2f, 0f));
        var box = scene.Box(new(0f, 3.5f, 0f), new(.125f), .5f, Frictionless, gravity: 0f);
        scene.Prismatic(frame, box, new(new(0f, .5f, 0f), Quaternion.Identity), ConstraintFrame.Identity, -1f, 0f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.DynamicHollow(ColliderShapeKind.Frustum, new(0f, 2f - 3f - .05f, 0f), Quaternion.Identity, .725f, new(.1f, 3f, .7268f),
            Frictionless, 1f, new(3f, 1f, 3f), new(0f, 4f, 0f));
        var actuator = scene.FiniteWork(frame, box, Full, Full, targets: new(BodyTargetKind.AllDynamic, default),
            regionHalfExtents: new(.625f, 1f, .625f), minimumWidth: .2f, maximumWidth: 1.1f, containmentAllowance: 0f, maximumRelativeSpeed: 8f,
            targetSpeed: Target);
        var world = scene.Admit();
        var worlds = Ticks(world, 73, At(actuator, 1, 54, 73), frame);
        Assert.Equal((FiniteWorkRequestResult.Fired, 1u), (Actuator(worlds[0]).LastResult, Actuator(worlds[0]).OccurrenceCount));
        // Precondition read from the committed region: Departing with the box departing and occupancy 0, the box still inside, so only
        // an unresolved sample commits no occupant (a resolved one would count it).
        var departing = Assert.Single(PhysicsGpuAbi.ReadChamberRegions(worlds[53]));
        Assert.Equal((ChamberPhase.Departing, box, 0u), (departing.Phase, departing.Departing, departing.Occupancy));
        Assert.Equal((FiniteWorkRequestResult.Busy, 1u), (Actuator(worlds[53]).LastResult, Actuator(worlds[53]).OccurrenceCount));
        Assert.Equal((FiniteWorkRequestResult.Obstructed, 1u), (Actuator(worlds[72]).LastResult, Actuator(worlds[72]).OccurrenceCount));
        Assert.Equal(ChamberPhase.GeometryUnresolved, Assert.Single(PhysicsGpuAbi.ReadChamberRegions(worlds[72])).Phase);
        Assert.Equal((Full, 0f), (Store(worlds[72]).Energy.Value, Store(worlds[72]).Released.Value));
    }

    // A departure is the region's state, never a sampled phase (failure excluded: a sampled phase standing in for the region's own
    // departure, which every actuator sharing the region must observe).
    [Fact]
    public void ADepartingPhaseIsNeverDecidedFromASample() =>
        Assert.Throws<ArgumentException>(() => FiniteWorkAdmission.Decide(false, ChamberPhase.Departing, FiniteWorkClearance.Clear, true,
            false, false));

    // Rest is counted from the release and a moving sample restarts it (failure excluded: a load that rested before its shot, or
    // paused once while leaving, read as at rest). Begun, sampled at rest for all but one substep of 0.5 s, then moving once at
    // 0.01 m/s (§5.3's at-rest speed, not below it), then at rest for all but one substep again: the region still departs.
    [Fact]
    public void RestIsCountedFromTheReleaseAndRestartsWhenThePayloadMoves()
    {
        var departures = new ChamberDepartures();
        departures.Begin(0, Box);
        var restSubsteps = (int)MathF.Round(.5f / Step);
        for (var s = 0; s < restSubsteps - 1; s++) departures.Sample(0, true, true, 0f, 0f, Step);
        departures.Sample(0, true, true, .01f, 0f, Step);
        for (var s = 0; s < restSubsteps - 1; s++) departures.Sample(0, true, true, 0f, 0f, Step);
        Assert.True(departures.IsDeparting(0));
        Assert.True(departures.IsPayload(Box));
    }

    // The box on a hinged arm (a revolute about z, its anchor 0.5 m from the box's centre along the region's transverse x) is no weld,
    // so the request reads Fired and the box swings off with its centre at 6 m/s (within 1 %); its effective mass along the axis at its
    // centre is 0.5 kg + I_cm ÷ (0.5 m)² = 0.521 kg (I_cm = 0.5 kg × 2 × (0.25 m)² ÷ 12), so it is charged ½ · 0.521 · 6² = 9.375 J
    // (within 0.19 J) and the store keeps 10.6 J (failure excluded: a hinged load refused as if fixed, or charged as if free).
    [Fact]
    public void AHingedArmFiresAndIsChargedItsEffectiveMassLaunch()
    {
        var (scene, frame, box, actuator) = Rig();
        scene.Revolute(frame, box, new(new(-.5f, 0f, 0f), Quaternion.Identity), new(new(-.5f, 0f, 0f), Quaternion.Identity),
            -MathF.PI, MathF.PI, 0f, travel: RevoluteTravel.Continuous);
        var world = scene.Admit();
        var after = Ticks(world, 1, At(actuator, 1), frame)[0];
        Assert.Equal((FiniteWorkRequestResult.Fired, 1u), (Actuator(after).LastResult, Actuator(after).OccurrenceCount));
        Assert.Equal(Target, LawState.Read(world.Scene, after, box).Velocity.Length(), .01f * Target);
        var effective = .5f + .5f * 2f * .25f * .25f / 12f / (.5f * .5f);
        var charge = .5f * effective * Target * Target;
        Assert.Equal(charge, Store(after).Released.Value, .02f * charge);
        Assert.Equal(Full - charge, Store(after).Energy.Value, .02f * charge);
    }

    public enum Holder { RailSled, EndStop, RopeTie, CrossSlide }

    // A joint on the payload never refuses a shot (epics.md, the actuator's joint cases; every body is its own weld group until
    // ENGINE-JOINT-KINDS, Physics Core §5.5): a rail sled (a prismatic free along the axis) reads Fired and leaves at
    // 6 m/s, charged 9 J (within 0.18 J). An end stop at the seat against the firing direction, a taut rope tie to a static anchor
    // behind the region (it only resists pulling) and a prismatic free across the axis each hold the box: the request reads Fired with
    // an occurrence count of 1, the box stays put (under 3 m/s, half the 6 m/s a launched box would carry) and the store keeps exactly
    // 20 J (a release whose work is within its allowance λ·ε_v costs nothing); 0.6 s after the release, the departure having ended with the
    // box's rest 0.5 s after it, a second request reads Fired again, not Uncharged, and the store still holds exactly 20 J (failure
    // excluded: a guided or tied load refused as if fixed, or a launcher drained or jammed for the Run by a shot a joint blocked).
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
        var worlds = Ticks(world, 73, At(actuator, 1, 73), frame);
        Assert.Equal((FiniteWorkRequestResult.Fired, 1u), (Actuator(worlds[0]).LastResult, Actuator(worlds[0]).OccurrenceCount));
        if (holder == Holder.RailSled)
        {
            Assert.Equal(Target, LawState.Read(world.Scene, worlds[0], box).Velocity.Y, .01f * Target);
            Assert.Equal(9f, Store(worlds[0]).Released.Value, .18f);
            return;
        }
        Assert.InRange(LawState.Read(world.Scene, worlds[0], box).Velocity.Length(), 0f, Target / 2f);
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
        var worlds = Ticks(world, 8, At(actuator, 1, 8), frame);
        Assert.Equal((FiniteWorkRequestResult.Unseated, 1u), (Actuator(worlds[^1]).LastResult, Actuator(worlds[^1]).OccurrenceCount));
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
    // first committed tick whose read carries the request's result: when Fired, the fraction falls by the shot's charge, 9 J of 20 J
    // (½ · 0.5 kg · (6 m/s)², within the story's 2 %, 0.18 J, so 0.009 of the fraction), to (stored − 9 J) ÷ 20 J, and the state reads
    // Departing (failure: a fraction still showing the preload, 1.0, or the whole store reserved for the shot, 0); when Uncharged, the
    // fraction is exactly the preload's and the state SeatedUncharged (failure: a refused request moving the gauge). Reset restores the
    // authored state: the device's re-admission reads the authored fraction with the chamber Empty (state value 0), and its first
    // committed tick, before the oscillator's first request, reads the preload's fraction and cue again (failure: a gauge or cue keeping
    // the fired shot across Reset).
    [Theory]
    [InlineData(20f, 19.99996f, false, FiniteWorkObservationState.SeatedCharged, FiniteWorkRequestResult.Fired)]
    [InlineData(20f, 19.9998f, false, FiniteWorkObservationState.SeatedUncharged, FiniteWorkRequestResult.Uncharged)]
    [InlineData(0f, 0f, true, FiniteWorkObservationState.SeatedUncharged, FiniteWorkRequestResult.Uncharged)]
    [InlineData(1.8367099e-40f, 1.8367099e-40f, true, FiniteWorkObservationState.SeatedUncharged, FiniteWorkRequestResult.Uncharged)]
    public async Task TheChamberCueReadsTheRequestsFullChargeTest(float capacity, float stored, bool inert, FiniteWorkObservationState cue,
        FiniteWorkRequestResult result)
    {
        var (scene, frame, _, actuator) = Rig(capacity, stored);
        var battery = scene.StaticBox(new(3f, 0f, 0f), new(.1f));
        scene.Source(battery);
        var world = scene.Admit();
        var provider = world.Scene.SupplyGraph.Nodes.ToArray().Single(node => node.Kind == SupplyNodeKind.Source).Id;
        ActivationNodeDeclaration[] nodes =
        [
            new(new(1), battery, ActivationNodeKind.Oscillator, default, IntervalTicks: 3, Supply: provider),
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
            new(new(CuriousContraptions.Presentation.AnimationTargets.DeclaredBase), frame, 0, fraction, default, 0f, Store: store),
            new(new(CuriousContraptions.Presentation.AnimationTargets.DeclaredBase + 1), frame, 1, availability, default, 0f, FiniteWork: actuator, Store: store)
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
        var expectedFraction = inert ? 0f : stored / capacity;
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
            Assert.Equal((stored - 9f) / capacity, requested[0], .18f / capacity);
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

internal sealed partial class LawScene
{
    /// <summary>A second actuator on <paramref name="actuator"/>'s region, with its own store of <paramref name="capacity"/> holding
    /// <paramref name="initial"/> and the same target speed and exit padding.</summary>
    public FiniteWorkActuatorId SharingRegion(FiniteWorkActuatorId actuator, float capacity, float initial)
    {
        var first = _actuators.Single(declaration => declaration.Id == actuator);
        var frame = _chambers.Single(region => region.Id == first.Region).Frame;
        var store = new EnergyStoreId(_next++);
        var id = new FiniteWorkActuatorId(_next++);
        _energyStores.Add(new(store, frame, new(capacity), new(initial), new(30f)));
        _actuators.Add(first with { Id = id, Store = store });
        return id;
    }
}
