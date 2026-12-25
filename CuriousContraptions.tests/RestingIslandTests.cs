using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-RESTING-ISLANDS (Physics Core §5.1 life of a pair, §5.3 rest rule and life of an island), read through Runs of the
/// production engine: a sleeping island leaves the contact work and comes back when something wakes it, as if it had never left. Sleep is
/// read from each body's committed sleep phase and timed only against the tests' 10 s stall guard.</summary>
public sealed class RestingIslandTests
{
    private const float Half = .1f;
    private static readonly ConstraintFrame Identity = new(Vector3.Zero, Quaternion.Identity);
    /// <summary>A dead ball that stops where it lands: no restitution, friction 0.5, rolling resistance 0.05.</summary>
    private static readonly LawMaterial DeadBall = new(0f, .1f, .5f, .05f);

    /// <summary><paramref name="count"/> wooden 1 kg boxes of side 0.2 m on each other, the lowest on a surface at
    /// <paramref name="surface"/>.</summary>
    private static GpuBodyId[] Stack(LawScene scene, int count, float x, float surface, float z = 0f) =>
        [.. Enumerable.Range(0, count).Select(k => scene.Box(new(x, surface + Half + .001f + 2.01f * Half * k, z), new(Half), 1f, LawMaterial.Domino))];

    // E1: a 0.5 kg dead ball drifts down (0.5 m/s², so it arrives long after the tower has gone to sleep) onto a sleeping tower of 8 boxes.
    // On the committed tick of its touch (the first on which it is no longer speeding up) every box is awake; the tower stands: no box
    // moves by a quarter of its side; and the tower with the ball on it sleeps again within the 10 s guard. Control: without the ball it
    // sleeps to the end and holds still. Failures excluded: a sleeping tower that acts as a fixed body (its boxes stay asleep under the
    // ball), and one that comes back without the impulses that carried it, so that it sags or jumps apart.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABallLandingOnASleepingTowerWakesEveryBoxAndTheTowerStands(bool lands)
    {
        const float lightly = -.5f;
        var scene = new LawScene();
        var tower = Stack(scene, 8, 0f, LawScene.BenchY);
        var top = LawScene.BenchY + 16.1f * Half;
        var ball = lands ? scene.Sphere(new(0f, top + 6f, 0f), Half, .5f, DeadBall, default, default, 0f, lightly) : default;
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        LawState? before = null;
        int? touch = null;
        var (asleepBefore, awakeAtTouch) = (false, 0);
        LawBody[] rest = [];
        var end = world.Step(16 * tps, (tick, state) =>
        {
            if (lands && touch is null && before is not null && state[ball].Velocity.Y >= before[ball].Velocity.Y)
            {
                touch = tick;
                asleepBefore = tower.All(before.Asleep);
                awakeAtTouch = tower.Count(box => !state.Asleep(box));
            }
            if (tick == 4 * tps) rest = [.. tower.Select(box => state[box])];
            before = new(world.Scene, (byte[])state.World.Clone(), state.Interactions);
        });
        Assert.All(tower, box => Assert.True(end.Asleep(box), $"box {box.Value} was awake at the end"));
        for (var k = 0; k < tower.Length; k++)
        {
            var moved = Vector3.Distance(rest[k].Position, end[tower[k]].Position);
            Assert.True(lands ? moved < Half / 2f : moved == 0f, $"box {k} moved {moved} m after 4 s");
        }
        if (!lands) return;
        Assert.NotNull(touch);
        Assert.True(asleepBefore, $"precondition: the tower was not asleep before the ball touched it at tick {touch}");
        Assert.Equal(tower.Length, awakeAtTouch);
        Assert.True(end.Asleep(ball) && end[ball].Position.Y > top, "the ball did not come to rest on the tower");
    }

    // E2: a shelf on a frictionless vertical guide, 1 m above the bench, held up by one span and carrying a sleeping stack of three boxes.
    // The span is cut at 4 s: the stack is awake on that tick and every box falls by at least half of the free height. Control: the span
    // stays whole and the stack sleeps, unmoved. Failure excluded: a sleeping stack left hanging where its shelf was.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CuttingTheSpanOfAShelfWakesTheSleepingStackOnItAndItFalls(bool cut)
    {
        const float free = 1f;
        var scene = new LawScene();
        var at = new Vector3(0f, LawScene.BenchY + free + .05f, 0f);
        var shelf = scene.Box(at, new(.3f, .05f, .3f), 1f, LawMaterial.Domino);
        var frame = scene.StaticBox(at + new Vector3(2f, 0f, 0f), new(.05f));
        scene.Prismatic(frame, shelf, new(new(-2f, 0f, 0f), Quaternion.Identity), Identity, -2f, 1f, 0f, 0f, ConnectedCollision.Disabled);
        scene.Tensile(scene.StaticBox(at + new Vector3(0f, 2f, 0f), new(.05f)), shelf, 2f);
        var stack = Stack(scene, 3, 0f, at.Y + .05f);
        var world = scene.Admit();
        var span = Assert.Single(world.Scene.TensileSpans.ToArray()).Id;
        var tps = world.TicksPerSecond;
        var (asleep, awake) = (false, false);
        LawBody[] rest = [];
        var end = world.Step(6 * tps, (tick, state) =>
        {
            if (tick == 4 * tps) (asleep, rest) = (stack.All(state.Asleep), [.. stack.Select(box => state[box])]);
            if (tick == 4 * tps + 1) awake = stack.All(box => !state.Asleep(box));
        }, edit: (tick, _, inputs) => cut && tick == 4 * tps + 1 ? inputs with { Cuts = [span] } : inputs);
        Assert.True(asleep, "precondition: the stack was not asleep at 4 s");
        Assert.Equal(cut, awake);
        for (var k = 0; k < stack.Length; k++)
        {
            var fell = rest[k].Position.Y - end[stack[k]].Position.Y;
            Assert.True(cut ? fell > free / 2f : fell == 0f, $"box {k} fell {fell} m");
        }
    }

    // E3a: a free 1 kg box under a steady 1e-3 m/s² for 4 s, near the origin and 60 m from it. It never sleeps, ends at a·t = 4 mm/s
    // ± 10 % and has moved more than half of the ideal ½·a·t² = 8 mm; the half leaves room for the slow first second at 60 m, where a pose
    // cannot take a step below 0.9 mm/s. Control: without the load it sleeps and does not move. Failure excluded: a push frozen by sleep.
    [Theory]
    [InlineData(0f, true)]
    [InlineData(60f, true)]
    [InlineData(0f, false)]
    [InlineData(60f, false)]
    public void ASteadyPushMovesAFreeBodyNearAndFarFromTheOrigin(float distance, bool pushed)
    {
        const float acceleration = 1e-3f, seconds = 4f;
        var scene = new LawScene(false);
        var box = scene.Box(new(0f, distance, 0f), new(Half), 1f, LawMaterial.Domino, gravity: pushed ? acceleration : 0f);
        var world = scene.Admit();
        var slept = 0;
        var end = world.Step((int)seconds * world.TicksPerSecond, (_, state) => slept += state.Asleep(box) ? 1 : 0);
        var moved = end[box].Position.Y - world.Initial(box).Position.Y;
        if (!pushed)
        {
            Assert.True(end.Asleep(box), "the unloaded box never slept");
            Assert.Equal(0f, moved);
            return;
        }
        Assert.Equal(0, slept);
        Assert.InRange(end[box].Velocity.Y, .9f * acceleration * seconds, 1.1f * acceleration * seconds);
        Assert.True(moved > .25f * acceleration * seconds * seconds, $"the box moved {moved} m");
    }

    // E3c: two free 1 kg boxes touch face to face and are quiet from the start; after `start` ticks a jet begins on one of them and pushes
    // both at 1e-3 m/s². The starts lie before, between and after the instants at which the pair can fall asleep, so the pushed box's rest
    // is of every age. Neither sleeps from the jet's start on, and 4 s later both have moved more than half of ½·a·t² = 8 mm. Control: the
    // jet stays off and both sleep, unmoved. Failure excluded: a push that arrives through a contact stopped because the other body's rest
    // was judged before it began.
    [Theory]
    [InlineData(25)]
    [InlineData(47)]
    [InlineData(83)]
    [InlineData(131)]
    [InlineData(null)]
    public void AJetPushesTwoTouchingBodiesHoweverLongTheyHaveBeenQuiet(int? start)
    {
        const float acceleration = 1e-3f, seconds = 4f;
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(-1f, 5f, 0f), new(.05f));
        var near = scene.Box(new(0f, 5f, 0f), new(Half), 1f, LawMaterial.Domino, gravity: 0f);
        var far = scene.Box(new(2f * Half, 5f, 0f), new(Half), 1f, LawMaterial.Domino, gravity: 0f);
        scene.ElectricalAirflow(frame, scene.LimitedSource(frame, 1000f, 10f), 2f * acceleration, 12f);
        scene.AirflowTarget(near);
        var world = scene.Admit();
        var from = start ?? 0;
        var slept = 0;
        var end = world.Step(from + (int)seconds * world.TicksPerSecond, (tick, state) =>
        {
            if (tick > from) slept += (state.Asleep(near) ? 1 : 0) + (state.Asleep(far) ? 1 : 0);
        }, edit: (tick, _, inputs) => start is not null && tick > from ? world.Inputs(world.Admitted, world.Held(true)) : inputs);
        foreach (var box in new[] { near, far })
        {
            var moved = end[box].Position.X - world.Initial(box).Position.X;
            if (start is null) Assert.True(end.Asleep(box) && moved == 0f, $"box {box.Value} was awake or moved {moved} m without a push");
            else Assert.True(moved > .25f * acceleration * seconds * seconds, $"box {box.Value} moved {moved} m");
        }
        if (start is not null) Assert.Equal(0, slept);
    }

    // E4: a ball rolls into a sleeping stack of three boxes and knocks it down. The Run is repeated with every tick around the stack's
    // waking computed once, thrown away and computed again, as the device discards a candidate; the thrown-away tick has woken the stack.
    // Both Runs end asleep in the same poses, within 0.1 mm. Failure excluded: a stack whose stored contacts the discarded tick altered or
    // took away, so that it falls differently, or through the bench.
    [Fact]
    public void APileWokenInADiscardedTickEndsWhereItWouldHaveWithoutIt()
    {
        var scene = new LawScene();
        var stack = Stack(scene, 3, 0f, LawScene.BenchY);
        var ball = scene.Sphere(new(-6f, LawScene.BenchY + Half + .001f, 0f), Half, 2f, new(0f, .1f, .5f, .02f), new(4f, 0f, 0f),
            new(0f, 0f, -4f / Half), 0f, LawScene.Gravity);
        var world = scene.Admit();
        var ticks = 10 * world.TicksPerSecond;
        int? asleep = null, woken = null;
        var plain = world.Step(ticks, (tick, state) =>
        {
            if (stack.All(state.Asleep)) asleep ??= tick;
            else if (asleep is not null) woken ??= tick;
        });
        Assert.NotNull(woken);
        var wokenInDiscarded = false;
        var retried = world.Step(ticks, discard: tick => Math.Abs(tick - woken.Value) <= 2, discarded: (tick, state) =>
            wokenInDiscarded |= tick == woken && !state.Asleep(stack[0]));
        Assert.True(wokenInDiscarded, "precondition: no discarded tick woke the stack");
        Assert.True(plain[stack[2]].Position.Y < LawScene.BenchY + 3f * Half, "precondition: the ball did not knock the stack down");
        foreach (var body in stack.Append(ball))
        {
            Assert.True(plain.Asleep(body) && retried.Asleep(body), $"body {body.Value} was awake at the end");
            var apart = Vector3.Distance(plain[body].Position, retried[body].Position);
            Assert.True(apart <= 1e-4f, $"body {body.Value} ended {apart} m from where it ends without a discarded tick");
        }
    }
}
