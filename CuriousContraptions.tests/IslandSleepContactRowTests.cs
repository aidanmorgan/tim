using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ISLANDS-SLEEP against ENGINE-CONTACT-OBSERVATIONS' contact rows, read through Runs of the production engine: a touch
/// held through sleep neither ends nor begins again, an integrity observer on a sleeping body publishes on the strike that wakes it, and a
/// contact work's occurrence does not hold its island awake. Scene: a 1 kg box of side 0.2 m settled on a static plate (top at y = 0.05
/// m), asleep before a 0.1 kg dead ball (radius 0.05 m, restitution 0) dropped from 10 m above it arrives at about 1.4 s at about 14
/// m/s.</summary>
public sealed class IslandSleepContactRowTests
{
    private const float PlateTop = .05f, BoxHalf = .1f, BallRadius = .05f, BallMass = .1f, DropHeight = 10f;
    private static readonly LawMaterial Dead = new(0f, .1f, .5f, 0f);

    /// <summary>The plate, the box resting 1 cm above it and, with <paramref name="ball"/>, the ball 10 m above the box.</summary>
    private static (LawScene Scene, GpuBodyId Plate, GpuBodyId Box) BoxOnPlate(bool ball)
    {
        var scene = new LawScene(false);
        var plate = scene.StaticBox(new(0f, 0f, 0f), new(.5f, PlateTop, .5f));
        var box = scene.Box(new(0f, PlateTop + BoxHalf + .01f, 0f), new(BoxHalf), 1f, LawMaterial.Domino);
        if (ball)
            scene.Sphere(new(0f, PlateTop + 2f * BoxHalf + BallRadius + DropHeight, 0f), BallRadius, BallMass, Dead, Vector3.Zero,
                Vector3.Zero, 0f, LawScene.Gravity);
        return (scene, plate, box);
    }

    /// <summary>The box's sleep history over a Run: ticks asleep before it first wakes again, the tick it first wakes after sleeping, and
    /// whether it is asleep at the end.</summary>
    private sealed class SleepHistory(GpuBodyId box)
    {
        public int AsleepBeforeWake { get; private set; }
        public int? Woke { get; private set; }
        public void Observe(int tick, LawState state)
        {
            if (Woke is not null) return;
            if (state.Asleep(box)) AsleepBeforeWake++;
            else if (AsleepBeforeWake > 0) Woke = tick;
        }
    }

    // A touch held through sleep. The plate's touch row names the box. The box lands, falls asleep, is woken by the dropped ball, which
    // rests on it, and falls asleep again, never leaving the plate. Throughout, the row has begun one touch and ended none. Failure
    // excluded: a sleeping contact read as no touch (it carries no solved impulse while its island is asleep), which ends the touch at
    // the next tick boundary and begins it again when the ball wakes the box (end count 1 and begin count 2 against 0 and 1).
    [Fact]
    public void ATouchHeldThroughSleepNeitherEndsNorBeginsAgain()
    {
        var (scene, plate, box) = BoxOnPlate(ball: true);
        scene.ContactTouch(plate, new(BodyTargetKind.NamedBody, box));
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        var history = new SleepHistory(box);
        var counts = new List<(int Tick, uint Begun, uint Ended)>();
        var end = world.Step(6 * tps, (tick, state) =>
        {
            history.Observe(tick, state);
            var touch = Assert.Single(PhysicsGpuAbi.ReadContactTouches(state.World));
            counts.Add((tick, touch.BeginCount, touch.EndCount));
        });
        Assert.True(history.AsleepBeforeWake >= tps / 4, $"precondition: the box slept {history.AsleepBeforeWake} ticks before the ball");
        Assert.NotNull(history.Woke);
        Assert.True(end.Asleep(box), "precondition: the box is awake at the end of the Run");
        var landed = counts.First(count => count.Begun > 0).Tick;
        Assert.All(counts.Where(count => count.Tick >= landed), count =>
            Assert.True(count.Begun == 1 && count.Ended == 0, $"tick {count.Tick}: begun {count.Begun}, ended {count.Ended}"));
    }

    // An integrity observer on the sleeping box (every strike, minimum approach 0.1 m/s). The ball's strike, at most its momentum times
    // two (2.8 N·s), wakes the box through the contact row joining it to the awake ball, and the observer publishes one occurrence, in
    // a substep after the box's last asleep tick, at a 0.5 N·s threshold; the ball then rests on the box and both fall asleep without a
    // second occurrence. Control: at 5 N·s, above any strike the ball can deliver, the box still wakes and nothing is published.
    // Failures excluded: a sleeping observer that misses the strike that wakes it (count 0 against 1), one that publishes again for a
    // contact persisting through sleep (2 against 1), and a published occurrence that keeps its island awake (awake at the end).
    [Theory]
    [InlineData(.5f, 1u)]
    [InlineData(5f, 0u)]
    public void AStrikeOnASleepingObserverWakesItAndPublishesOnce(float threshold, uint published)
    {
        var (scene, _, box) = BoxOnPlate(ball: true);
        scene.IntegrityObserver(box, threshold, .1f, IntegrityRepeat.EveryStrike);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        var stepsPerTick = (uint)(480 / tps);
        var history = new SleepHistory(box);
        var end = world.Step(6 * tps, history.Observe);
        Assert.True(history.AsleepBeforeWake >= tps / 4, $"precondition: the box slept {history.AsleepBeforeWake} ticks before the ball");
        Assert.NotNull(history.Woke);
        var observer = Assert.Single(PhysicsGpuAbi.ReadIntegrity(end.World));
        Assert.Equal(published, observer.OccurrenceCount);
        Assert.True(end.Asleep(box), "the box is awake at the end of the Run");
        if (published == 0) return;
        var lastAsleepOrdinal = (uint)(history.Woke!.Value - 1) * stepsPerTick;
        Assert.True(observer.Ordinal > lastAsleepOrdinal,
            $"the observer published at substep {observer.Ordinal}; the box was asleep through substep {lastAsleepOrdinal}");
    }

    // A contact work's occurrence and sleep. The plate owns a store-less work (threshold 1 m/s, cooldown 100 substeps) naming the box,
    // dropped from 0.3 m, so it lands at about 2.4 m/s. The landing publishes its occurrence, the box settles and falls asleep within the
    // 10 s guard, and no occurrence follows while it sleeps. Failure excluded: a resting pair whose work keeps publishing, or whose
    // activation keeps the island awake (asleep never, or an occurrence after the first asleep tick).
    [Fact]
    public void AContactWorksOccurrenceDoesNotHoldItsIslandAwake()
    {
        var scene = new LawScene(false);
        var plate = scene.StaticBox(new(0f, 0f, 0f), new(.5f, PlateTop, .5f));
        var box = scene.Box(new(0f, PlateTop + BoxHalf + .3f, 0f), new(BoxHalf), 1f, LawMaterial.Domino);
        scene.StorelessContactWork(plate, new(BodyTargetKind.NamedBody, box), 1f, 100);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        int? asleep = null;
        var occurrences = new List<int>();
        var sequence = 0u;
        world.Step(10 * tps, (tick, state) =>
        {
            foreach (var occurrence in state.Interactions.Works.Values)
                if (occurrence.Target == box && occurrence.Sequence != sequence)
                {
                    sequence = occurrence.Sequence;
                    occurrences.Add(tick);
                }
            if (asleep is null && state.Asleep(box)) asleep = tick;
        });
        Assert.NotEmpty(occurrences);
        Assert.NotNull(asleep);
        Assert.DoesNotContain(occurrences, tick => tick >= asleep);
    }
}
