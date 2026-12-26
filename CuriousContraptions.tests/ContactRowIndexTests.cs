using System.Buffers.Binary;
using System.Numerics;
using System.Text.RegularExpressions;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>Contact rows on any owner, found by the one contact-row index (story ENGINE-CONTACT-OBSERVATIONS, rows C1–C5, the owner
/// part of C12 and AC5's guard; Sensors §3; Multi-Domain §1, contact work). Each test runs the production engine through scene
/// admission and states the defect its assertions exclude. Expectations come from the declared rule and free-fall kinematics, never
/// from a production constant.</summary>
public sealed class ContactRowIndexTests
{
    private const float BallRadius = .1f;
    /// <summary>Restitution 0, so a struck body stays struck and a trigger fires once per strike.</summary>
    private static readonly LawMaterial Dead = new(0f, .1f, .3f, 0f);

    /// <summary>Every trigger that fired in the committed tick (a trigger's count is cleared at each tick's start).</summary>
    private static IEnumerable<ContactTriggerRead> Fired(LawState state)
    {
        var count = (int)BinaryPrimitives.ReadUInt32LittleEndian(state.World.AsSpan(PhysicsGpuAbi.HeaderTriggerCountOffset));
        for (var slot = 0; slot < count; slot++)
        {
            var read = PhysicsGpuAbi.ReadTrigger(state.World, slot);
            if (read.OccurrenceCount == 1) yield return read;
        }
    }

    // ---- C1: a trigger on a dynamic owner ----------------------------------------------------------------------------------------

    public enum TriggerCase { Above, Below, OtherTarget }

    /// <summary>The drop of C1's ball (m) and its free-fall arrival speed, √(2gh) = 3.13 m/s.</summary>
    private const float Drop = .5f;
    private static float Arrival => MathF.Sqrt(2f * -LawScene.Gravity * Drop);

    /// <summary>A 0.25 kg ball dropped 0.5 m onto a 0.4 × 0.2 × 0.4 m box that owns one trigger. The box is static, or a 1 kg box resting
    /// 0.5 mm above a static floor. The trigger admits every dynamic body, or only a distant sphere, at the arrival speed − 0.1 m/s
    /// (Above, OtherTarget) or + 0.1 m/s (Below). Returns the trigger reads that fired over 0.5 s, the owner and its collider.</summary>
    private static (List<ContactTriggerRead> Fired, GpuBodyId Owner, GpuColliderId Face, GpuBodyId Ball, float Threshold) Strike(
        bool dynamicOwner, TriggerCase trigger)
    {
        var scene = new LawScene(false);
        var half = new Vector3(.2f, .1f, .2f);
        GpuBodyId owner;
        if (!dynamicOwner) owner = scene.StaticBox(Vector3.Zero, half, material: Dead);
        else
        {
            scene.StaticBox(new(0f, -.2f - .0005f, 0f), new(2f, .1f, 2f), material: Dead);
            owner = scene.Box(Vector3.Zero, half, 1f, Dead);
        }
        var ball = scene.Sphere(new(0f, half.Y + BallRadius + Drop, 0f), BallRadius, .25f, Dead, default, default, 0f, LawScene.Gravity);
        var stranger = scene.Sphere(new(6f, 1f, 0f), BallRadius, 1f, Dead, default, default, 0f, 0f);
        var threshold = Arrival + (trigger == TriggerCase.Below ? .1f : -.1f);
        scene.Trigger(owner, trigger == TriggerCase.OtherTarget ? new(BodyTargetKind.NamedBody, stranger) : new(BodyTargetKind.AllDynamic, default),
            threshold);
        var fired = new List<ContactTriggerRead>();
        scene.Admit().Step(60, (_, state) => fired.AddRange(Fired(state)));
        return (fired, owner, scene.ColliderOf(owner), ball, threshold);
    }

    // C1. A trigger owned by a dynamic 1 kg box resting on the floor fires as its static twin does. Struck at 0.1 m/s above its
    // threshold, each fires once, naming its owner, the ball and the owner's collider, with an approach at or above the threshold and no
    // more than the free-fall arrival (the box rests, so the relative approach is the ball's); the two fire within one substep of each
    // other (the resting box may sit up to 0.5 mm lower). Struck at 0.1 m/s below, or with a selector naming another body, neither fires;
    // the dynamic box's own contact with the static floor never fires it (the target must be dynamic). The 0.1 m/s margin exceeds twice
    // the gravity change in one substep (0.02 m/s) and the integration's arrival shortfall (about 0.01 m/s). Failures excluded: a
    // static-side filter (the dynamic owner silent), a trigger fired by its owner's floor, and a selector ignored.
    [Theory]
    [InlineData(TriggerCase.Above)]
    [InlineData(TriggerCase.Below)]
    [InlineData(TriggerCase.OtherTarget)]
    public void ATriggerOwnedByADynamicBodyFiresAboveItsThresholdAsItsStaticTwinDoes(TriggerCase trigger)
    {
        var dynamic = Strike(true, trigger);
        var fixedTwin = Strike(false, trigger);
        if (trigger != TriggerCase.Above)
        {
            Assert.Empty(dynamic.Fired);
            Assert.Empty(fixedTwin.Fired);
            return;
        }
        foreach (var run in new[] { dynamic, fixedTwin })
        {
            var read = Assert.Single(run.Fired);
            Assert.Equal((run.Owner, run.Ball, run.Face), (read.Owner, read.Target, read.Collider));
            Assert.InRange(read.ApproachSpeed.Value, run.Threshold, Arrival + .02f);
        }
        Assert.InRange((long)dynamic.Fired[0].EventOrdinal - fixedTwin.Fired[0].EventOrdinal, -1, 1);
    }

    // ---- C2: two dynamic triggers ------------------------------------------------------------------------------------------------

    public enum PairCase { Forward, Reversed, ThirdBody }

    // C2. Two weightless 1 kg boxes (0.4 m cubes) slide into each other at 1 m/s each, a 2 m/s closing speed. Each owns a trigger at
    // 1.5 m/s whose selector names the other box (Forward, Reversed: the second box's trigger declared first) or a third, distant body.
    // Naming each other, both fire in the same substep, each naming the other box as its target and its own collider, with the 2 m/s
    // relative approach: a contact reports to the rows on both its sides. Naming the third body, neither fires. Failures excluded: a
    // contact reported to one side only, an absolute approach (each box moves at 1 m/s, under the 1.5 m/s threshold), declaration order
    // reaching the outcome, and a selector ignored.
    [Theory]
    [InlineData(PairCase.Forward)]
    [InlineData(PairCase.Reversed)]
    [InlineData(PairCase.ThirdBody)]
    public void TwoDynamicTriggersStrikingEachOtherBothFire(PairCase pair)
    {
        var scene = new LawScene(false);
        var a = scene.Box(new(-.5f, 1f, 0f), new(.2f), 1f, Dead, velocity: new(1f, 0f, 0f), gravity: 0f);
        var b = scene.Box(new(.5f, 1f, 0f), new(.2f), 1f, Dead, velocity: new(-1f, 0f, 0f), gravity: 0f);
        var third = scene.Sphere(new(0f, 1f, 6f), BallRadius, 1f, Dead, default, default, 0f, 0f);
        BodyTargetSet Naming(GpuBodyId other) => new(BodyTargetKind.NamedBody, pair == PairCase.ThirdBody ? third : other);
        if (pair == PairCase.Reversed) scene.Trigger(b, Naming(a), 1.5f);
        scene.Trigger(a, Naming(b), 1.5f);
        if (pair != PairCase.Reversed) scene.Trigger(b, Naming(a), 1.5f);
        var fired = new List<ContactTriggerRead>();
        scene.Admit().Step(60, (_, state) => fired.AddRange(Fired(state)));
        if (pair == PairCase.ThirdBody)
        {
            Assert.Empty(fired);
            return;
        }
        Assert.Equal(2, fired.Count);
        var onA = Assert.Single(fired, read => read.Owner == a);
        var onB = Assert.Single(fired, read => read.Owner == b);
        Assert.Equal((b, scene.ColliderOf(a)), (onA.Target, onA.Collider));
        Assert.Equal((a, scene.ColliderOf(b)), (onB.Target, onB.Collider));
        Assert.Equal(onA.EventOrdinal, onB.EventOrdinal);
        Assert.All(fired, read => Assert.InRange(read.ApproachSpeed.Value, 1.9f, 2.05f));
    }

    // ---- C3: a work on a free body -----------------------------------------------------------------------------------------------

    // C3. A store-paid ContactWork (TargetSpeed 3 m/s, 50 J, admission 0.5 m/s) owned by a free, weightless 2 kg box (a 0.4 m cube) is
    // struck by a 0.5 kg ball at 2 m/s (restitution 0, so without the release they would move off together). Predicted: one Paid
    // occurrence; once apart, the separating speed along the normal is the TargetSpeed within 5 %, the pair's momentum (1 kg·m/s along
    // +x) is conserved within 2 %, so the owner recoils along +x; and the store pays (its balance falls below 50 J). Failures
    // excluded: a kick applied to the target alone, as from a fixed launcher (momentum off by m_ball·v_t = 1.5 kg·m/s, 150 %), a
    // world-speed target (the ball leaving at 3 m/s while the box also moves, a separation of 3 m/s plus the box's speed), and a free
    // owner refused or silent.
    [Fact]
    public void AWorkOwnedByAFreeBodyKicksTheStrikerAndRecoils()
    {
        const float target = 3f, ballMass = .5f, ownerMass = 2f, strike = 2f;
        var scene = new LawScene(false);
        var owner = scene.Box(new(0f, 1f, 0f), new(.2f), ownerMass, Dead, gravity: 0f);
        var ball = scene.Sphere(new(-.6f, 1f, 0f), BallRadius, ballMass, Dead, new(strike, 0f, 0f), default, 0f, 0f);
        var work = scene.ContactWork(owner, new(BodyTargetKind.NamedBody, ball), target, 50f, .5f,
            ContactWorkDeclaration.MinimumCooldownPhysicalSteps);
        var hits = new List<ContactWorkOccurrence>();
        var seen = new HashSet<uint>();
        var end = scene.Admit().Step(90, (_, state) =>
        {
            foreach (var (_, occurrence) in state.Interactions.Works)
                if (occurrence.Sequence != 0 && seen.Add(occurrence.Sequence)) hits.Add(occurrence);
        });
        Assert.Equal(ContactWorkEffect.Paid, Assert.Single(hits).Effect);
        var (vBall, vOwner) = (end[ball].Velocity.X, end[owner].Velocity.X);
        Assert.InRange(vOwner - vBall, .95f * target, 1.05f * target);
        Assert.InRange(ballMass * vBall + ownerMass * vOwner, .98f * ballMass * strike, 1.02f * ballMass * strike);
        Assert.True(vOwner > 0f, $"the owner moved at {vOwner} m/s");
        Assert.True(Assert.Single(PhysicsGpuAbi.ReadEnergyStores(end.World), store => store.Id == scene.StoreOf(work)).Energy.Value < 50f);
    }

    // C3's report. A moving owner is a moving body like its striker, so only the work says which of the contact's two solids is the
    // owner's. The ball strikes the free box at 2 m/s; once the box is declared first, once the ball. The committed ledger reads back and
    // names the box's solid and the speed of the strike. Failure excluded: the hit names the striker's own solid when the owner was
    // declared first, and the read refuses it, which stops the Run.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AHitOnAMovingOwnerNamesTheOwnersSolidInEitherDeclarationOrder(bool ownerFirst)
    {
        const float strike = 2f;
        var scene = new LawScene(false);
        GpuBodyId owner = default, ball = default;
        foreach (var declareOwner in new[] { ownerFirst, !ownerFirst })
            if (declareOwner) owner = scene.Box(new(0f, 1f, 0f), new(.2f), 2f, Dead, gravity: 0f);
            else ball = scene.Sphere(new(-.6f, 1f, 0f), BallRadius, .5f, Dead, new(strike, 0f, 0f), default, 0f, 0f);
        scene.ContactWork(owner, new(BodyTargetKind.NamedBody, ball), 3f, 50f, .5f, ContactWorkDeclaration.MinimumCooldownPhysicalSteps);
        var world = scene.Admit();
        var end = world.Step(60);
        var ledger = PhysicsGpuAbi.ReadContactWorks(end.World, end.Interactions);
        Assert.Equal(1, ledger.OccurrenceCount);
        var hit = ledger.Occurrence(0);
        Assert.Equal(((uint)world.Scene.Layout.GetColliderSlot(scene.ColliderOf(owner)), ball, ContactWorkEffect.Paid),
            (hit.Collider.Value, hit.Target, hit.Effect));
        Assert.Equal(strike, hit.ApproachSpeed.Value, .05f);
    }

    public enum NamedTargetCase { AnotherDynamicBody, ItsOwnOwner }

    // C3's world-byte boundary (informed review F7). A work owned by a free 2 kg box names one body. Its admitted record reads back
    // when the named slot is another dynamic body (control), and the world reader refuses it with a typed argument fault when the
    // named slot is rewritten to the owner's own slot: both are dynamic, so only the owner-is-not-target rule can refuse it. Failure
    // excluded: a world whose work targets its own owner (a body kicking itself off its own contact) read as admitted.
    [Theory]
    [InlineData(NamedTargetCase.AnotherDynamicBody, false)]
    [InlineData(NamedTargetCase.ItsOwnOwner, true)]
    public void TheWorldReaderRefusesAWorkNamingItsOwnOwner(NamedTargetCase named, bool refused)
    {
        var scene = new LawScene(false);
        var owner = scene.Box(new(0f, 1f, 0f), new(.2f), 2f, Dead, gravity: 0f);
        var ball = scene.Sphere(new(-.6f, 1f, 0f), BallRadius, .5f, Dead, Vector3.Zero, default, 0f, 0f);
        var work = scene.ContactWork(owner, new(BodyTargetKind.NamedBody, ball), 3f, 50f, .5f, ContactWorkDeclaration.MinimumCooldownPhysicalSteps);
        var world = scene.Admit();
        var layout = world.Scene.Layout;
        var slot = named == NamedTargetCase.ItsOwnOwner ? layout.GetBodySlot(owner) : layout.GetBodySlot(ball);
        BinaryPrimitives.WriteUInt32LittleEndian(
            world.Admitted.AsSpan(layout.GetContactWorkOffset(work) + PhysicsGpuAbi.ContactWorkNamedTargetOffset), (uint)slot);
        if (refused) Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadContactWorks(world.Admitted, PhysicsInteractionSnapshot.Empty));
        else Assert.Equal(work, PhysicsGpuAbi.ReadContactWorks(world.Admitted, PhysicsInteractionSnapshot.Empty)[0].Id);
    }

    // ---- C4: a load row on a dynamic tray ----------------------------------------------------------------------------------------

    // C4. A contact-load row (loaded from 1 kg) on a dynamic 2 kg tray (1 × 0.1 × 1 m) resting on a static floor; a 2 kg box (0.2 m cube)
    // set inside the tray's footprint and a 3 kg box beside it on the floor. Predicted: once both settle (after 0.5 s), every tick reads
    // Loaded with exactly 2 kg, the inside box's mass, through 1 s. Failures excluded: the floor counted (the tray's contact with a
    // static body), the box beside the footprint counted (5 kg), and a static-frame filter (Empty).
    [Fact]
    public void ALoadRowOnADynamicTrayWeighsWhatRestsOnIt()
    {
        var scene = new LawScene(false);
        scene.StaticBox(new(0f, -.1f, 0f), new(3f, .1f, 3f), material: Dead);
        var trayHalf = new Vector3(.5f, .05f, .5f);
        var tray = scene.Box(new(0f, trayHalf.Y + .0005f, 0f), trayHalf, 2f, Dead);
        scene.ContactLoad(tray, trayHalf, 1f);
        scene.Box(new(.2f, 2f * trayHalf.Y + .1f + .001f, 0f), new(.1f), 2f, Dead);
        scene.Box(new(1f, .1f + .0005f, 0f), new(.1f), 3f, Dead);
        var reads = new List<ContactLoadSensorRead>();
        scene.Admit().Step(120, (tick, state) => { if (tick > 60) reads.Add(PhysicsGpuAbi.ReadContactLoadSensor(state.World, 0)); });
        Assert.All(reads, read => Assert.Equal((2f, ContactLoadPhase.Loaded), (read.MeasuredMass, read.Phase)));
    }

    // ---- C5: unrelated rows cost a contact nothing -------------------------------------------------------------------------------

    public enum UnrelatedCase { SixtyFourUnrelatedRows, OneRowOnAContactingCollider }

    /// <summary>Steps R4's contact-row fixture for 1 s, returning per tick whether the plate's trigger fired, the plate's touch begins
    /// and integrity occurrences, the bouncing ball's position, and each row kind's index reads (entries read, contacts delivered).</summary>
    private static List<(bool Fired, uint Touches, uint Breaks, Vector3 Ball, long[] Entries, long[] Delivered)> RunContactRows(
        ContactRowsFixture fixture)
    {
        var engine = new WorkshopPhysicsEngine(fixture.World.Scene.DrivenSurfaces);
        var world = fixture.World;
        var source = (byte[])world.Admitted.Clone();
        var candidate = new byte[source.Length];
        var interactions = world.InitialInteractions;
        var held = world.Held(true);
        var kinds = Enum.GetValues<ContactRowKind>();
        var ticks = new List<(bool, uint, uint, Vector3, long[], long[])>();
        for (var tick = 1; tick <= 120; tick++)
        {
            interactions = engine.Advance(source, candidate, world.Inputs(source, held), interactions);
            engine.KeepCarriedState();
            (source, candidate) = (candidate, source);
            var state = new LawState(world.Scene, source, interactions);
            ticks.Add((Fired(state).Any(read => read.Owner == fixture.Plate), PhysicsGpuAbi.ReadContactTouches(source)[0].BeginCount,
                PhysicsGpuAbi.ReadIntegrity(source)[0].OccurrenceCount, state[fixture.Ball].Position,
                [.. kinds.Select(engine.RowDiagnostics.RowEntries)], [.. kinds.Select(engine.RowDiagnostics.RowContacts)]));
        }
        return ticks;
    }

    // C5 (R4's contact-row extension). A 1 kg ball (restitution 0.5) bounces on a static plate owning one row of each kind, while a
    // 0.1 m ball rests on the floor. Adding 64 rows of each kind on static bodies that never touch anything changes no event, owner or
    // causal order and no position (within 1 mm), and leaves each tick's index reads equal, per kind: the rows visited per contact and
    // the contacts visited per row (failure excluded: an index that files the unrelated rows under contacting colliders, so its reads
    // grow with the 320 unrelated rows). The counters are kept by the index reads themselves, so C5 proves only that those reads stay
    // invariant; that no row path scans around the index is AC5's guard, ContactRowsAreFoundByIndex, not this test's. Positive
    // control: one more touch row on the floor raises the touch entries read, and the
    // touch contacts delivered, by exactly the resting ball's contacts with the floor, one per substep (4 a tick), and no other kind's
    // reads (failure excluded: a counter that cannot see a row on a contacting collider).
    [Theory]
    [InlineData(UnrelatedCase.SixtyFourUnrelatedRows)]
    [InlineData(UnrelatedCase.OneRowOnAContactingCollider)]
    public void UnrelatedRowsChangeNoEventAndNoVisitCount(UnrelatedCase unrelated)
    {
        var baseline = RunContactRows(RowKernelPerformanceFixtures.ContactRows(0, false));
        var other = RunContactRows(unrelated == UnrelatedCase.SixtyFourUnrelatedRows
            ? RowKernelPerformanceFixtures.ContactRows(64, false)
            : RowKernelPerformanceFixtures.ContactRows(0, true));
        Assert.Contains(baseline, tick => tick.Fired);
        Assert.True(baseline[^1].Touches > 0 && baseline[^1].Breaks > 0, "Setup precondition: the plate's touch and integrity rows see the ball.");
        var touch = (int)ContactRowKind.Touch;
        for (var t = 0; t < baseline.Count; t++)
        {
            var (expected, actual) = (baseline[t], other[t]);
            Assert.Equal((expected.Fired, expected.Touches, expected.Breaks), (actual.Fired, actual.Touches, actual.Breaks));
            Assert.True(Vector3.Distance(expected.Ball, actual.Ball) <= .001f, $"tick {t + 1}: the ball at {actual.Ball}, not {expected.Ball}");
            if (unrelated == UnrelatedCase.SixtyFourUnrelatedRows)
            {
                Assert.Equal(expected.Entries, actual.Entries);
                Assert.Equal(expected.Delivered, actual.Delivered);
                continue;
            }
            for (var kind = 0; kind < expected.Entries.Length; kind++)
            {
                var added = kind == touch ? 4 : 0;
                Assert.Equal(expected.Entries[kind] + added, actual.Entries[kind]);
                Assert.Equal(expected.Delivered[kind] + added, actual.Delivered[kind]);
            }
        }
    }

    // ---- C12: any owner is admitted ------------------------------------------------------------------------------------------------

    public enum BundleOwnerCase { ContactNodeOnADynamicBody, LoadFrameOnADynamicBody, WorkOwnerOnADynamicBody }

    /// <summary>The element "owning_domino": a Domino (one dynamic box body) carrying, in place of its orientation node, the Impact
    /// switch's contact node or the Pressure plate's load node on its own box (with that node's event and output port), or the Bumper's
    /// contact work and store.</summary>
    private static BundleEntry OwningDomino(BundleOwnerCase owner)
    {
        var domino = TestBundle.Entry(new("domino"));
        var donor = TestBundle.Entry(new(owner switch
        {
            BundleOwnerCase.ContactNodeOnADynamicBody => "switch",
            BundleOwnerCase.LoadFrameOnADynamicBody => "pressure_plate",
            _ => "bumper",
        }));
        Assert.Equal(KinematicMode.Dynamic, domino.Mechanical!.KinematicMode);
        var signal = owner switch
        {
            BundleOwnerCase.ContactNodeOnADynamicBody => donor.Signal,
            BundleOwnerCase.LoadFrameOnADynamicBody => donor.Signal! with
            {
                Nodes = [.. donor.Signal.Nodes.Select(node => node is SignalThresholdDescriptor { Observation: ContactLoadObservation load } level
                    ? level with { Observation = load with { Frame = new(0), RegionCollider = 0, SupportingColliders = [0] } } : node)]
            },
            _ => domino.Signal,
        };
        var signalled = owner != BundleOwnerCase.WorkOwnerOnADynamicBody;
        return domino with
        {
            Metadata = domino.Metadata with { Id = "owning_domino", Parameters = [.. domino.Metadata.Parameters, .. donor.Metadata.Parameters] },
            Ports = signalled
                ? [.. domino.Ports.Where(port => port.Id != new PortId("ActivationOut")), .. donor.Ports.Where(port => port.Id == new PortId("ActivationOut"))]
                : domino.Ports,
            Events = signalled ? donor.Events : domino.Events,
            Signal = signal,
            Mechanical = owner == BundleOwnerCase.WorkOwnerOnADynamicBody
                ? domino.Mechanical with { ContactWorks = donor.Mechanical!.ContactWorks, EnergyStores = donor.Mechanical.EnergyStores }
                : domino.Mechanical,
        };
    }

    // C12 (owner part, bundle boundary). The owning Domino of each case is admitted with no error. The same declarations on their
    // static elements are the shipped catalogue, admitted by the catalogue tests. Failure excluded: a static-owner refusal left at the
    // bundle boundary, which would keep a moving part from owning a contact row.
    [Theory]
    [InlineData(BundleOwnerCase.ContactNodeOnADynamicBody)]
    [InlineData(BundleOwnerCase.LoadFrameOnADynamicBody)]
    [InlineData(BundleOwnerCase.WorkOwnerOnADynamicBody)]
    public void AContactRowOnADynamicBodyIsAdmittedAtTheBundle(BundleOwnerCase owner) =>
        Assert.Empty(BundleValidator.Validate([new("owning_domino", OwningDomino(owner))]));

    public enum StrikerCase { BallDropsOnTheTile, NoBall }

    // C12 (owner part, through the device). The owning Domino with the Impact switch's contact node (trigger threshold 0.8 m/s, its
    // default) stands upright on the workbench, its ActivationOut wired to a Lamp 3 m away. A Bowling ball (radius 0.14 m) is released
    // 0.3 m above the tile's top, landing at √(2g × 0.3 m) = 2.4 m/s, three times the threshold. Predicted: a TriggerActivated record
    // from the tile's node, and the Lamp latched no earlier than that record's tick by that occurrence (its latch carries the record's
    // ordinal). Control, no ball: the tile stands on the static bench, which the node
    // does not target, so no record and the Lamp stays clear for 2 s. Failure excluded: a dynamic owner's contact node admitted but
    // never fired through the device, its record not reaching a wired consumer, or a node firing on its owner's own resting support.
    [Theory]
    [InlineData(StrikerCase.BallDropsOnTheTile)]
    [InlineData(StrikerCase.NoBall)]
    public async Task ADynamicTilesContactNodeFiresAndLatchesItsWiredLamp(StrikerCase striker)
    {
        var entry = OwningDomino(BundleOwnerCase.ContactNodeOnADynamicBody);
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        using var physics = DeclaredPhysics.Scoped([entry]);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(new PartId("owning_domino"), entry.Ports)]));
        var surface = WorkshopConstruction.WorkbenchSurface.Value;
        var tile = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("owning_domino"), new(1), 0f, surface + .55f, 0f, 0, 0, 0, 1);
        var lamp = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("lamp"), new(3), 3f, surface, 0f, 0, 0, 0, 1);
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("bowling"), new(2), 0f, surface + 1.1f + .14f + .3f, 0f, 0, 0, 0, 1);
        var scene = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(),
            striker == StrikerCase.BallDropsOnTheTile ? new(tile, ball, lamp) : new(tile, lamp),
            Connections: new(new WorkshopConnection(new(1), new PortId("ActivationOut"), new(3), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation)));
        await harness.Require(WorkshopCommandKind.Construct, scene);
        await harness.Run();
        var node = harness.Construction.Instances.Identities[new(1)].Signals[new("signal")].Node.Value;
        var lampTick = 0; ActivationLatch latched = default;
        for (var tick = 1; tick <= 240; tick++)
        {
            await harness.Advance(1);
            var row = Enumerable.Range(0, harness.Committed.Activations.Count).Select(i => harness.Committed.Activations[i])
                .Single(latch => latch.Owner.Value == 3);
            if (lampTick == 0 && row.Phase == ActivationPhase.Latched) (lampTick, latched) = (tick, row);
        }
        var fired = harness.Of(SimulationEventKind.TriggerActivated).Where(record => record.Source.Value == node).ToArray();
        if (striker == StrikerCase.NoBall)
        {
            Assert.Empty(fired);
            Assert.Equal(0, lampTick);
            return;
        }
        Assert.NotEmpty(fired);
        Assert.InRange(lampTick, (int)fired[0].Tick, 240);
        Assert.Equal(fired[0].Ordinal, latched.EventOrdinal);
    }

    // ---- AC5: the architecture guard -----------------------------------------------------------------------------------------------

    private static readonly string[] RowPathMethods =
        ["CommitTriggers", "MeasureContactLoads", "CommitIntegrity", "CommitTouches", "ExpireContactRowPairs"];
    private static readonly string[] ReleaseMethods = ["TryRelease", "Qualify", "Commit"];
    private static readonly string[] OwnerValidations =
    [
        "engine/gpu/PhysicsGpuAbi.cs:ValidateTriggerDeclaration", "engine/gpu/PhysicsGpuAbi.ContactLoad.cs:ReadContactLoadDeclaration",
        "engine/gpu/PhysicsGpuAbi.ContactWork.cs:ReadContactWorkStores", "engine/gpu/PhysicsDeclarations.cs:ValidateContactPolicies",
        "CuriousContraptions.Bundle/SignalBundleValidation.cs:ValidateContactNode", "CuriousContraptions.Bundle/ThresholdBundleValidation.cs:Weighs",
    ];
    /// <summary>A loop over the substep's contacts, a row table, the release rules or the dynamic bodies.</summary>
    private static readonly Regex Scan = new(
        @"foreach\s*\([^)]*\bin\s+(?:_contacts|_rules|_dynamicBodies)\b|\bfor\s*\([^;]*;[^;]*<\s*(?:_contacts\.Count|_rules\.Count|" +
        @"_dynamicBodies\.Count|layout\.(?:Triggers|ContactWorks|ContactLoads|IntegrityObservers|ContactTouches)|rows\.Length)\b",
        RegexOptions.CultureInvariant);
    /// <summary>A per-work list of target bodies built at load: any read of the dynamic bodies or the per-body target match.</summary>
    private static readonly Regex TargetList = new(@"\b(?:_dynamicBodies|MatchesTarget)\b", RegexOptions.CultureInvariant);
    private static readonly Regex StaticOwner = new(@"RigidMotionKind\.Static|KinematicMode\.Static", RegexOptions.CultureInvariant);
    /// <summary>The replaced per-row seam, the all-trigger loop and the all-contact load list.</summary>
    private static readonly Regex Replaced = new(
        @"\b(?:CollectRowContacts|EmitContactEvents|GroupContactsByCollider|RowColliderSlots|_loadContacts)\b", RegexOptions.CultureInvariant);

    /// <summary>Architecture guard (AC5): the contact rows are found by the one index. No production C# source names the replaced
    /// per-row seam or the all-trigger loop. The row paths (the trigger, load, integrity and touch commits; the tick boundary's pair
    /// expiry, which finds an ended touch's row by its identity; the release reader's
    /// release, qualification and commit) hold no loop over the substep's contacts, a row table, the release rules or the dynamic bodies;
    /// the work load builds no per-work target list (it reads the work table once a tick, each work keeping its selector); and the
    /// substep's one dispatch holds exactly one loop over the contacts and none over a row table. No row path,
    /// the index, the qualification or an owner validation at the world, declaration or bundle boundary tests for a static owner.
    /// Positive controls: each pattern matches the replaced form, and the method reader captures a declaration, not a call.</summary>
    [Fact]
    public void ContactRowsAreFoundByIndex()
    {
        var root = twodog.Engine.ResolveProjectDir();
        string Source(string path) => File.ReadAllText(Path.Combine(root, path));
        var production = CSharpStaticGateTests.RepositoryFiles().Where(path => path.EndsWith(".cs", StringComparison.Ordinal) &&
            (path.StartsWith("CuriousContraptions.Simulation/", StringComparison.Ordinal) || path.StartsWith("engine/", StringComparison.Ordinal)))
            .ToList();
        Assert.Contains("CuriousContraptions.Simulation/Rows/ContactRowIndex.cs", production);
        Assert.All(production, path => Assert.False(Replaced.IsMatch(Source(path)), $"{path} names the replaced contact-row scan"));

        var rows = Source("CuriousContraptions.Simulation/WorkshopPhysicsEngine.ContactRows.cs");
        var releases = Source("CuriousContraptions.Simulation/Rows/ContactWorkReleases.cs");
        var paths = RowPathMethods.Select(name => (name, Method(rows, name)))
            .Concat(ReleaseMethods.Select(name => ($"ContactWorkReleases.{name}", Method(releases, name))));
        Assert.All(paths, path => Assert.False(Scan.IsMatch(path.Item2), $"{path.Item1} loops over contacts, rows, rules or bodies"));
        Assert.DoesNotMatch(TargetList, Method(Source("CuriousContraptions.Simulation/WorkshopPhysicsEngine.RowCapture.cs"), "LoadContactWorks"));
        var dispatch = Method(rows, "DispatchContactRows");
        Assert.Single(Regex.Matches(dispatch, @"\bfor\s*\([^;]*;[^;]*<\s*_contacts\.Count"));
        Assert.DoesNotMatch(@"layout\.(?:Triggers|ContactWorks|ContactLoads|IntegrityObservers|ContactTouches)", dispatch);

        foreach (var file in new[] { "CuriousContraptions.Simulation/WorkshopPhysicsEngine.ContactRows.cs", "CuriousContraptions.Simulation/Rows/ContactWorkReleases.cs",
            "CuriousContraptions.Simulation/Rows/ContactRowIndex.cs", "CuriousContraptions.Simulation/Rows/ContactQualification.cs" })
            Assert.False(StaticOwner.IsMatch(Source(file)), $"{file} tests for a static owner");
        Assert.DoesNotMatch(StaticOwner, Method(Source("CuriousContraptions.Simulation/WorkshopPhysicsEngine.RowLedger.cs"), "CommitContactWorkOccurrences"));
        foreach (var site in OwnerValidations)
        {
            var (file, name) = (site[..site.IndexOf(':')], site[(site.IndexOf(':') + 1)..]);
            Assert.False(StaticOwner.IsMatch(Method(Source(file), name)), $"{site} tests for a static owner");
        }

        Assert.Matches(Scan, "for (var t = 0; t < layout.Triggers; t++)");
        Assert.Matches(Scan, "foreach (var c in _contacts)");
        Assert.Matches(Scan, "for (var r = 0; r < _rules.Count; r++)");
        Assert.Matches(Scan, "foreach (var body in _dynamicBodies)");
        Assert.Matches(Scan, "for (var i = 0; i < _dynamicBodies.Count; i++)");
        Assert.Matches(TargetList, "targets.AddRange(_dynamicBodies.Where(body => MatchesTarget(body, kind, named)));");
        Assert.Matches(Scan, "for (var row = 0; row < rows.Length; row++)");
        Assert.Matches(StaticOwner, "private static bool Owns(SimBody body, ContactWorkRule rule) => body.Motion == RigidMotionKind.Static;");
        Assert.Matches(StaticOwner, "if (!Body(entry, contact.Body, KinematicMode.Static) ||");
        Assert.Matches(Replaced, "CollectRowContacts(RowColliderSlots(world, layout, start, count), _rowContacts);");
        Assert.Matches(Replaced, "_loadContacts.Clear();");
        Assert.DoesNotMatch(Replaced, "_loadRowContacts.Clear();");
        const string sample = "    public bool First()\n    {\n        Second();\n    }\n\n    private void Second()\n    {\n        foreach (var c in _contacts) { }\n    }\n";
        Assert.Matches(Scan, Method(sample, "Second"));
        Assert.DoesNotMatch(Scan, Method(sample, "First"));
    }

    /// <summary>The text of the method declared as <paramref name="name"/> in <paramref name="source"/> (a member with an access
    /// modifier, never a call), from its declaration to its closing brace at member indentation; a missing method fails.</summary>
    private static string Method(string source, string name)
    {
        var declaration = Regex.Match(source, $@"\b(?:private|public|internal)\s+(?:static\s+)?[\w<>\[\]?,]+\s+{name}\(",
            RegexOptions.CultureInvariant);
        Assert.True(declaration.Success, $"no method {name}");
        var end = source.IndexOf("\n    }\n", declaration.Index, StringComparison.Ordinal);
        Assert.True(end > declaration.Index, $"no end of method {name}");
        return source[declaration.Index..end];
    }
}
