using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>Touch rows (story ENGINE-CONTACT-OBSERVATIONS, D6; Sensors §3): a row publishes TouchBegan when a body its selector admits
/// starts touching its owner and TouchEnded at the first tick boundary 0.1 s after that pair's last touching substep. Each test runs
/// the production engine; the expectations come from the observed motion and the declared rule, never from a production constant.</summary>
public sealed class ContactTouchTests
{
    private const float BallRadius = .1f;
    private static readonly Vector3 PlateHalf = new(.5f, .1f, .5f);
    private const int TicksPerSecond = 120;
    private const int StepsPerTick = 4;
    /// <summary>D6: a touch ends 0.1 s (48 steps at 480 Hz) after its last touching step, at the next tick boundary.</summary>
    private const int TouchEndSteps = 48;
    /// <summary>A free-falling tick changes the ball's velocity by one tick of gravity to within 1 mm/s; a supporting contact changes
    /// it by about 80 mm/s a tick, so a tick within this tolerance carried no supporting impulse.</summary>
    private const float FreeFallTolerance = .001f;
    /// <summary>Restitution 0, so a landing ball stays on its support, and friction 0.3, so a sliding ball rolls.</summary>
    private static readonly LawMaterial Dead = new(0f, .1f, .3f, 0f);

    public enum OwnerKind { StaticPlate, DynamicCart }

    /// <summary>One begin or end read from the committed touch state: its row, body, touch number and substep (a begin's own substep,
    /// an end's tick boundary).</summary>
    private readonly record struct TouchEdge(bool Began, ContactTouchId Row, GpuBodyId Other, uint Number, uint Ordinal);

    /// <summary>A 1 kg ball landing 1 mm above a 1 m plate at 1 m/s down and <paramref name="slide"/> m/s along +x from 0.2 m short of
    /// its edge. The plate is static, or a 20 kg cart resting 0.5 mm above a static floor. The plate owns one touch row, admitting
    /// every dynamic body or only a second, distant ball. The ball has no drag, so its free fall is exact.</summary>
    private static (LawWorld World, GpuBodyId Ball, GpuBodyId? Floor) Plate(OwnerKind kind, float slide, bool admitsBall = true)
    {
        var scene = new LawScene(false);
        GpuBodyId? floor = null;
        GpuBodyId owner;
        if (kind == OwnerKind.StaticPlate) owner = scene.StaticBox(Vector3.Zero, PlateHalf, material: Dead);
        else
        {
            floor = scene.StaticBox(new(0f, -.2f - .0005f, 0f), new(3f, .1f, 3f), material: Dead);
            owner = scene.Box(Vector3.Zero, PlateHalf, 20f, Dead);
        }
        var ball = scene.Sphere(new(.3f, .1f + BallRadius + .001f, 0f), BallRadius, 1f, Dead, new(slide, -1f, 0f), default, 0f,
            LawScene.Gravity);
        var stranger = scene.Sphere(new(8f, 0f, 0f), BallRadius, 1f, Dead, default, default, 0f, 0f);
        scene.ContactTouch(owner, admitsBall ? new(BodyTargetKind.AllDynamic, default) : new(BodyTargetKind.NamedBody, stranger));
        return (scene.Admit(), ball, floor);
    }

    /// <summary>Steps <paramref name="world"/>, reading each begin and end of the committed touch state, and whether the ball fell
    /// freely in each tick (index 0 is tick 1).</summary>
    private static (List<TouchEdge> Edges, List<bool> Free, LawState Final) Observe(LawWorld world, GpuBodyId ball, int ticks)
    {
        var edges = new List<TouchEdge>(); var free = new List<bool>();
        var previous = world.InitialInteractions.Touches;
        var velocity = world.Initial(ball).Velocity;
        var gravity = new Vector3(0f, LawScene.Gravity / TicksPerSecond, 0f); // LawScene.Gravity is the signed (downward) value
        var final = world.Step(ticks, (tick, state) =>
        {
            var current = state.Interactions.Touches;
            foreach (var (key, pair) in current)
                if (!previous.TryGetValue(key, out var open) || open.Number != pair.Number)
                    edges.Add(new(true, key.Row, key.Other, pair.Number, pair.BeganOrdinal));
            foreach (var (key, pair) in previous)
                if (!current.TryGetValue(key, out var open) || open.Number != pair.Number)
                    edges.Add(new(false, key.Row, key.Other, pair.Number, (uint)(tick * StepsPerTick)));
            var now = state[ball].Velocity;
            free.Add(Vector3.Distance(now - velocity, gravity) <= FreeFallTolerance);
            (previous, velocity) = (current, now);
        });
        return (edges, free, final);
    }

    /// <summary>The tick the ball leaves the plate: the last tick before its first run of at least 0.1 s of free fall (a dead ball's
    /// hop on the plate is far shorter; the fall to the cart's floor lasts 0.2 s), or 0 when it never leaves.</summary>
    private static int Leaves(List<bool> free)
    {
        for (var i = 1; i + TouchEndSteps / StepsPerTick <= free.Count; i++)
            if (Enumerable.Range(i, TouchEndSteps / StepsPerTick).All(j => free[j])) return i;
        return 0;
    }

    // C10 (touch begin and end). The ball lands on the plate in its first step (1 mm at 1 m/s), rolls off the edge and falls clear
    // (on the cart, to the floor 0.2 m below). The touch begins in the first tick. L, the last tick before the ball's free fall, holds
    // its last supporting contact, so its last touching step lies in tick L, or in tick L + 1 for a grazing contact below the free-fall
    // tolerance; D6 then puts the end on the boundary 4L + 48 or 4L + 52. On the cart, the row never names the static floor the cart
    // rests on (D5: a target is dynamic). Failure excluded: an end at the first separated step (no 0.1 s hold, at most 4L + 8), a touch
    // that never ends or ends only on landing, a solver hop that ends and begins a touch (more than one edge each way), and an
    // occurrence for a static body.
    [Theory]
    [InlineData(OwnerKind.StaticPlate)]
    [InlineData(OwnerKind.DynamicCart)]
    public void TouchBeginsAndEndsOnceAcrossSolverHops(OwnerKind kind)
    {
        var (world, ball, floor) = Plate(kind, slide: 1.5f);
        var (edges, free, final) = Observe(world, ball, TicksPerSecond);
        var leaves = Leaves(free);
        if (free[0] || leaves == 0 || leaves > TicksPerSecond / 2)
            throw new InvalidOperationException("Setup precondition: the ball must land in tick 1 and leave the plate within 0.5 s; " +
                "free ticks " + string.Join(", ", Enumerable.Range(1, free.Count).Where(tick => free[tick - 1])));

        Assert.All(edges, edge => Assert.Equal(ball, edge.Other));
        if (floor is { } ground) Assert.DoesNotContain(edges, edge => edge.Other == ground);
        var began = Assert.Single(edges, edge => edge.Began);
        var ended = Assert.Single(edges, edge => !edge.Began);
        Assert.Equal((1u, 1u), (began.Number, ended.Number));
        Assert.InRange(began.Ordinal, 1u, (uint)StepsPerTick);
        Assert.InRange(ended.Ordinal, (uint)(leaves * StepsPerTick + TouchEndSteps), (uint)(leaves * StepsPerTick + TouchEndSteps + StepsPerTick));
        var read = Assert.Single(PhysicsGpuAbi.ReadContactTouches(final.World));
        Assert.Equal((1u, 1u), (read.BeginCount, read.EndCount));
        Assert.Empty(final.Interactions.Touches);
    }

    // C10 control (resting). A ball landing with no slide rests on the plate for 2 s: one begin, no end, and the pair still touching.
    // Failure excluded: a resting pair ended or re-begun by solver hops (the Launch window).
    [Theory]
    [InlineData(OwnerKind.StaticPlate)]
    [InlineData(OwnerKind.DynamicCart)]
    public void ARestingBallBeginsOnceAndNeverEnds(OwnerKind kind)
    {
        var (world, ball, _) = Plate(kind, slide: 0f);
        var (edges, _, final) = Observe(world, ball, 2 * TicksPerSecond);
        var began = Assert.Single(edges);
        Assert.Equal((true, ball), (began.Began, began.Other));
        var read = Assert.Single(PhysicsGpuAbi.ReadContactTouches(final.World));
        Assert.Equal((1u, 0u), (read.BeginCount, read.EndCount));
        Assert.Single(final.Interactions.Touches);
    }

    // C10 control (selector). A row admitting only a distant ball publishes nothing for the ball that lands and rolls on its plate.
    // Failure excluded: a row that ignores its target selector.
    [Fact]
    public void ARowPublishesNothingForABodyItsSelectorExcludes()
    {
        var (world, ball, _) = Plate(OwnerKind.StaticPlate, slide: 1.5f, admitsBall: false);
        var (edges, free, final) = Observe(world, ball, TicksPerSecond);
        if (free[0]) throw new InvalidOperationException("Setup precondition: the ball lands on the plate in tick 1.");
        Assert.Empty(edges);
        var read = Assert.Single(PhysicsGpuAbi.ReadContactTouches(final.World));
        Assert.Equal((0u, 0u), (read.BeginCount, read.EndCount));
    }

    public enum ToleranceCase { Zero, Largest, BelowZero, AboveLargest, NotANumber }

    private static float Tolerance(ToleranceCase tolerance) => tolerance switch
    {
        ToleranceCase.Zero => 0f,
        ToleranceCase.Largest => 1f / 256,
        ToleranceCase.BelowZero => -float.Epsilon,
        ToleranceCase.AboveLargest => MathF.BitIncrement(1f / 256),
        ToleranceCase.NotANumber => float.NaN,
        _ => throw new ArgumentOutOfRangeException(nameof(tolerance), tolerance, "Undefined tolerance case."),
    };

    /// <summary>A wall element (one static body, one collider) with one touch row of <paramref name="tolerance"/> admitting every
    /// dynamic body, declaring both touch kinds.</summary>
    private static BundleEntry TouchWall(float tolerance, ContactOwnerForm form = ContactOwnerForm.Body, params int[] colliders)
    {
        var template = TestBundle.Entry(new("wall"));
        return template with
        {
            Metadata = template.Metadata with { Id = "touch_wall" },
            Events = [new(SimulationEventKind.TouchBegan, Touch: new(1)), new(SimulationEventKind.TouchEnded, Touch: new(1))],
            Mechanical = template.Mechanical! with
            {
                ContactTouches = [new(new(1), new(0), form, [.. colliders.Select(c => new BodyColliderIndex(c))], TargetSelector.AllDynamic,
                    tolerance)]
            }
        };
    }

    // C12 (touch tolerance). Tolerances 0 and 1/256 m are admitted; the next value below 0, the next above 1/256 m and NaN are refused
    // with TouchToleranceOutsideRange, both by the bundle validator and by scene admission. Failure excluded: a tolerance larger than
    // the thinnest wall admitted (a body near but clear of the owner would read as touching) or a boundary value refused.
    [Theory]
    [InlineData(ToleranceCase.Zero, null)]
    [InlineData(ToleranceCase.Largest, null)]
    [InlineData(ToleranceCase.BelowZero, AdmissionRefusal.TouchToleranceOutsideRange)]
    [InlineData(ToleranceCase.AboveLargest, AdmissionRefusal.TouchToleranceOutsideRange)]
    [InlineData(ToleranceCase.NotANumber, AdmissionRefusal.TouchToleranceOutsideRange)]
    public void TouchToleranceIsAdmittedOnlyWithinItsRange(ToleranceCase tolerance, AdmissionRefusal? refusal)
    {
        var value = Tolerance(tolerance);
        var errors = BundleValidator.Validate([new("touch_wall", TouchWall(value))]);
        if (refusal is { } reason)
            Assert.Contains(errors, error => error.Code == BundleErrorCode.AdmissionRefused && error.Refusal == reason);
        else Assert.Empty(errors);

        var scene = new LawScene(false);
        var plate = scene.StaticBox(Vector3.Zero, PlateHalf, material: Dead);
        scene.ContactTouch(plate, new(BodyTargetKind.AllDynamic, default), value);
        if (refusal is { } engine) Assert.Equal(engine, Assert.Throws<AdmissionRefusedException>(() => scene.Admit()).Reason);
        else Assert.Equal(value, Assert.Single(scene.Admit().Scene.ContactTouches.ToArray()).Tolerance);
    }

    // C12 (touch owner form). A touch row shares the contact rows' owner-form refusals: an empty set and a collider outside the owner
    // are refused with their typed reasons; a listed set of the owner's one collider is admitted. Failure excluded: a touch row that
    // bypasses the shared collider-set rule.
    [Theory]
    [InlineData(new[] { 0 }, null)]
    [InlineData(new int[0], AdmissionRefusal.EmptyContactColliderSet)]
    [InlineData(new[] { 1 }, AdmissionRefusal.ContactColliderOutsideOwner)]
    public void TouchColliderSetsShareTheContactRowRefusals(int[] colliders, AdmissionRefusal? refusal)
    {
        var errors = BundleValidator.Validate([new("touch_wall", TouchWall(0f, ContactOwnerForm.Colliders, colliders))]);
        if (refusal is { } reason)
            Assert.Contains(errors, error => error.Code == BundleErrorCode.AdmissionRefused && error.Refusal == reason);
        else Assert.Empty(errors);
    }

    /// <summary>A Bowling ball (r 0.14 m, 4 kg) declaring one whole-body touch row admitting every dynamic body, and a store-less
    /// integrity observer of 0.5 N·s and minimum approach 0.5 m/s (above its 1 mm settle onto the ground, 0.14 m/s), with their
    /// event kinds.</summary>
    private static BundleEntry ObservedBall()
    {
        var template = TestBundle.Entry(new("bowling"));
        return template with
        {
            Metadata = template.Metadata with { Id = "observed_ball" },
            Events = [new(SimulationEventKind.IntegrityBroken, Integrity: new(1)),
                new(SimulationEventKind.TouchBegan, Touch: new(1)), new(SimulationEventKind.TouchEnded, Touch: new(1))],
            Mechanical = template.Mechanical! with
            {
                ContactTouches = [new(new(1), new(0), ContactOwnerForm.Body, [], TargetSelector.AllDynamic, 0f)],
                IntegrityObservers = [new(new(1), new(0), ContactOwnerForm.Body, [], null, MechanicalValue.Fixed(.5f), MechanicalValue.Fixed(.5f),
                    IntegrityRepeat.EveryStrike)]
            }
        };
    }

    /// <summary>Ball 1 rests on the workbench; ball 2 falls 0.3 m onto it, 0.15 m off its axis (a 32° contact normal), so it strikes
    /// ball 1, glances off and both roll apart.</summary>
    private static WorkshopConstruction Glance() => new(new(2), WorkshopCadenceSettings.Default(), new(
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new("observed_ball"), new(1), 0f, LawScene.BenchY + .141f, 0f, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new("observed_ball"), new(2), .15f, LawScene.BenchY + .141f + .28f + .3f, 0f,
            0, 0, 0, 1)));

    private static readonly SimulationEventKind[] Observed =
        [SimulationEventKind.IntegrityBroken, SimulationEventKind.TouchBegan, SimulationEventKind.TouchEnded];

    private static (ulong Tick, SimulationEventKind Kind, ulong Source, ulong Other, uint Ordinal, uint Count)[] Edges(
        IEnumerable<SimulationEventRecord> records) =>
        [.. records.Where(record => Observed.Contains(record.Kind))
            .Select(record => (record.Tick, record.Kind, record.Source.Value, record.Other, record.Ordinal, record.Count))];

    private static async Task Build(WorkshopIntegrationHarness harness)
    {
        await harness.Require(WorkshopCommandKind.Construct, Glance());
        await harness.Run();
    }

    // C10 on the event ring and C13 (discard, Reset). Through the device, both balls' rows begin a touch when ball 2 strikes ball 1,
    // each naming the other ball, and end it once they roll apart: each end follows its begin by at least 48 steps, at a tick
    // boundary, with the begin's number, and each row numbers its touches 1, 2, ... in order. Advancing with a staged-then-discarded
    // candidate on the first begin's tick, the first end's tick and later ticks publishes the same occurrences (touch and integrity)
    // in order as advancing alone, and after Reset the replay publishes them again from number 1. Failure excluded: a touch state or
    // row count carried from a discarded candidate (a missing or renumbered occurrence), a Reset that keeps touch state (numbers
    // continuing past the first Run's), an end without its hold or off a tick boundary, and an occurrence for the static workbench.
    [Fact]
    public async Task TouchOccurrencesPublishOnceThroughDiscardAndReset()
    {
        // Each harness installs the shipped bundle, so both exist before the scoped entry joins it.
        await using var alone = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        await using var discarding = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        using var physics = DeclaredPhysics.Scoped([ObservedBall()]);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(new PartId("observed_ball"), ObservedBall().Ports)]));
        Assert.Empty(BundleValidator.Validate([new("observed_ball", ObservedBall())]));
        const int ticks = 2 * TicksPerSecond;
        var identities = Glance().Instances.Identities;
        var otherOf = new Dictionary<ulong, ulong>
        {
            [identities[new(1)].ContactTouches[new(1)].Value] = 2,
            [identities[new(2)].ContactTouches[new(1)].Value] = 1,
        };

        await Build(alone);
        await alone.Advance(ticks);
        var expected = Edges(alone.Records);
        var begins = expected.Where(edge => edge.Kind == SimulationEventKind.TouchBegan).ToArray();
        var ends = expected.Where(edge => edge.Kind == SimulationEventKind.TouchEnded).ToArray();
        if (begins.Length < 2 || ends.Length < 2)
            throw new InvalidOperationException("Setup precondition: both balls touch and part; occurrences " + string.Join(", ", expected));
        Assert.All(begins.Concat(ends), edge => Assert.Equal(otherOf[edge.Source], edge.Other));
        foreach (var end in ends)
        {
            var begin = Assert.Single(begins, edge => (edge.Source, edge.Other, edge.Count) == (end.Source, end.Other, end.Count));
            Assert.Equal(0u, end.Ordinal % StepsPerTick);
            Assert.True(end.Ordinal >= begin.Ordinal + TouchEndSteps, $"end {end} follows begin {begin} by under 0.1 s");
        }
        foreach (var row in otherOf.Keys)
            Assert.Equal(Enumerable.Range(1, begins.Count(edge => edge.Source == row)).Select(n => (uint)n),
                begins.Where(edge => edge.Source == row).Select(edge => edge.Count));

        await Build(discarding);
        var discardTicks = new HashSet<ulong> { begins[0].Tick, ends[0].Tick, ends[0].Tick + 1, ends[0].Tick + 7, 200 };
        for (var tick = 1UL; tick <= ticks; tick++)
        {
            if (discardTicks.Contains(tick))
            {
                var committed = discarding.Committed;
                _ = await discarding.Device.Advance(committed, new(999_999),
                    TickControlComposition.For(committed.Electrical, committed.DriveTargets, []));
                discarding.Device.Discard(new(999_999));
            }
            await discarding.Advance(1);
        }
        Assert.Equal(expected, Edges(discarding.Records));

        await discarding.Reset();
        discarding.Records.Clear();
        await discarding.Run();
        await discarding.Advance(ticks);
        Assert.Equal(expected, Edges(discarding.Records));
    }

    // R14 (complete event sources). Staging a tick from event sources that lack their interaction snapshot and touch rows is refused
    // with a typed reason before any record is derived, so touch and integrity records are never dropped silently. The device stages
    // every Advance from complete sources (the control: every touch test above records its edges through that path). Failure
    // excluded: a tick staged from incomplete sources that publishes no touch or integrity records instead of refusing.
    [Fact]
    public void StagingFromIncompleteEventSourcesIsRefused()
    {
        var settings = WorkshopCadenceSettings.Default();
        var compiled = CompiledSceneFixture.Compile(new(new(1), settings, WorkshopInstances.Empty));
        var producer = EventRecordProducer.Compile(compiled.Physics, compiled.Activation, PassageSensorTracker.Empty,
            new WorkshopGpuProfile(settings.Simulation, settings.Physical, new(1)));
        Assert.Equal("Event sources lack their interaction snapshot or touch rows.",
            Assert.Throws<ArgumentException>(() => producer.Stage(new(1), default, default, default, [])).Message);
    }
}
