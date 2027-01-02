using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-RESTING-ISLANDS (Physics Core §5.1 life of a pair, §5.3 rest rule and life of an island), read through Runs of the
/// production engine: a sleeping island leaves the contact work and comes back when something wakes it, as if it had never left. Sleep is
/// read from each body's committed sleep phase and timed only against the tests' 10 s stall guard.</summary>
public sealed class RestingIslandTests
{
    /// <summary>From the centre of a box to its face, and the radius of a ball as large (m).</summary>
    private const float Extent = .1f;
    private static readonly ConstraintFrame Identity = new(Vector3.Zero, Quaternion.Identity);
    /// <summary>A dead ball that stops where it lands: no restitution, friction 0.5, rolling resistance 0.05.</summary>
    private static readonly LawMaterial DeadBall = new(0f, .1f, .5f, .05f);

    /// <summary><paramref name="count"/> wooden 1 kg boxes of side 0.2 m on each other, the lowest on a surface at
    /// <paramref name="surface"/>.</summary>
    private static GpuBodyId[] Stack(LawScene scene, int count, float x, float surface, float z = 0f) =>
        [.. Enumerable.Range(0, count).Select(k => scene.Box(new(x, surface + Extent + .001f + 2.01f * Extent * k, z), new(Extent), 1f, LawMaterial.Domino))];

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
        var top = LawScene.BenchY + 16.1f * Extent;
        var ball = lands ? scene.Sphere(new(0f, top + 6f, 0f), Extent, .5f, DeadBall, default, default, 0f, lightly) : default;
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
            Assert.True(lands ? moved < Extent / 2f : moved == 0f, $"box {k} moved {moved} m after 4 s");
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
        var box = scene.Box(new(0f, distance, 0f), new(Extent), 1f, LawMaterial.Domino, gravity: pushed ? acceleration : 0f);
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
        var near = scene.Box(new(0f, 5f, 0f), new(Extent), 1f, LawMaterial.Domino, gravity: 0f);
        var far = scene.Box(new(2f * Extent, 5f, 0f), new(Extent), 1f, LawMaterial.Domino, gravity: 0f);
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

    // E3d: a free 1 kg body under a force that starts at 1.1 a_q (a_q = 1e-5 m/s², the owner's bound) and triples every 0.5 s for 3 s. It
    // never sleeps and moves at a₀·(9³ − 1)/ln 9 = 3.6 mm/s ± 10 % at the end. Control: the same body under a steady 0.5 a_q sleeps. No
    // scene authors a force that grows, so the rule is driven as L5 and Push drive it. Failure excluded: a growing push taken for rest.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AGrowingPushIsNotTakenForRest(bool grows)
    {
        const float step = 1f / 480f, seconds = 3f, bound = 1e-5f;
        var table = new RowTable(); var bodies = new RowBodyTable();
        bodies.Add(1, 1f, Quaternion.Identity, new(150f), Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        bodies.SetSleep(0, false, 0, Vector3.Zero, Vector3.Zero, default, .981f, .0981f);
        int[] root = [0];
        bool[] awake = [false], quiet = [false], holding = [false];
        var velocity = Vector3.Zero;
        for (var k = 0; k < (int)(seconds / step) && !bodies.Asleep[0]; k++)
        {
            var acceleration = grows ? 1.1f * bound * MathF.Pow(9f, k * step) : .5f * bound;
            bodies.StartVelocity[0] = velocity;
            bodies.Velocity[0] = velocity + new Vector3(acceleration * step, 0f, 0f);
            IslandSleep.Settle(table, bodies, root, step, awake, quiet, holding);
            velocity = bodies.Velocity[0];
            IslandSleep.Observe(bodies, [velocity], [Vector3.Zero], step);
        }
        Assert.Equal(!grows, bodies.Asleep[0]);
        if (grows) Assert.InRange(velocity.X, .9f * .0036f, 1.1f * .0036f);
    }

    // E3f: free 1 kg boxes under one steady acceleration, each with its own starting speed, from none up to three quarters of what the push
    // takes away in 1 s, straight against the push or across it. Those against it come to a stop and turn back, at every place in a rest
    // window. For 4 s none sleeps, and each has gained a·t ± 10 %. Failure excluded: a box that stops to turn back, or that is pushed
    // across its way, taken for one at rest and frozen (before the repair the box at a quarter of a·1 s froze at its turning point).
    [Theory]
    [InlineData(.001f)]
    [InlineData(.003f)]
    [InlineData(.01f)]
    [InlineData(.039f)]
    public void ASteadyPushIsNeverTakenForRestWhateverTheBodyWasDoing(float acceleration)
    {
        const int seconds = 4;
        var scene = new LawScene(false);
        var boxes = new List<(GpuBodyId Id, Vector3 Start)>();
        for (var k = 0; k <= 24; k++)
            foreach (var way in new[] { Vector3.UnitY, Vector3.UnitX })
            {
                var start = k / 32f * acceleration * way;
                boxes.Add((scene.Box(new(k % 5, way.Y, k / 5), new(Extent), 1f, LawMaterial.Domino, velocity: start, gravity: -acceleration), start));
            }
        var world = scene.Admit();
        var slept = new HashSet<Vector3>();
        var end = world.Step(seconds * world.TicksPerSecond, (_, state) =>
        {
            foreach (var (id, start) in boxes) if (state.Asleep(id)) slept.Add(start);
        });
        Assert.Empty(slept);
        Assert.All(boxes, box => Assert.InRange(box.Start.Y - end[box.Id].Velocity.Y, .9f * acceleration * seconds, 1.1f * acceleration * seconds));
    }

    // E3g: the same for turning. A free ball of radius 0.1 m turns with each of those starting spins, against a steady turning push or
    // across it, whose acceleration at the rim is 1e-3 m/s² or more. It never sleeps in 4 s. Control: a brake, which stops the ball and
    // then holds it still, lets every one sleep. No scene authors a steady torque, so the rule is driven as L5 and Push drive it.
    // Failure excluded: a wheel frozen at the point where it turns back, or a rule so strict that a braked ball never sleeps.
    [Theory]
    [InlineData(.001f, false)]
    [InlineData(.01f, false)]
    [InlineData(.039f, false)]
    [InlineData(.001f, true)]
    public void ASteadyTurningPushIsNeverTakenForRestWhateverTheBodyWasDoing(float rim, bool brakes)
    {
        const float step = 1f / 480f, radius = .1f;
        var turn = rim / radius;
        for (var k = 0; k <= 24; k++)
            foreach (var axis in brakes ? new[] { Vector3.UnitY } : [Vector3.UnitY, Vector3.UnitX])
            {
                var (table, bodies) = (new RowTable(), new RowBodyTable());
                bodies.Add(1, 1f, Quaternion.Identity, new(150f), Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
                bodies.SetSleep(0, false, 0, Vector3.Zero, Vector3.Zero, default, 9.81f, 9.81f * radius);
                int[] root = [0];
                bool[] awake = [false], quiet = [false], holding = [false];
                var spin = k / 32f * turn * axis;
                for (var substep = 0; substep < 4 * 480 && !bodies.Asleep[0]; substep++)
                {
                    bodies.StartSpin[0] = spin;
                    bodies.Spin[0] = brakes && spin.Y <= turn * step ? Vector3.Zero : spin - turn * step * Vector3.UnitY;
                    IslandSleep.Settle(table, bodies, root, step, awake, quiet, holding);
                    spin = bodies.Spin[0];
                    IslandSleep.Observe(bodies, [Vector3.Zero], [spin], step);
                }
                Assert.True(bodies.Asleep[0] == brakes, $"started at {k}/32 of the push's second about {axis}: asleep {bodies.Asleep[0]}");
            }
    }

    // E3e: 40 pool balls dropped in five layers into a tray stay in it, and from the 10th to the 20th second the heap stands still to the
    // eye. The starts are the first four of one series, whatever they do: 0 is the plain grid, n sets every ball off by up to a fiftieth
    // of its radius with Random(n). Limit: one pixel in the nearest view, which shows 8 m on a page 900 pixels high, 8.9 mm. Failure
    // excluded: a heap that creeps or boils on. Contacts that push resting parts apart did so at 2 to 6 mm a second (the pyramid of
    // Weights, StandingWallTests), 20 to 60 mm in these 10 s. Control: in the first 2 s, while the balls fall, the same measure reads
    // more than a ball's radius. Not asserted: that the heap sleeps, and that no ball turns on its place; both are open faults
    // (ENGINE-SOLVER-STALL, ENGINE-HEAP-CREEP and ENGINE-SPIN-REST in the deferred work). Of 48 starts of the series one is known to
    // break the limit, start 17: a ball that spins on its place moves 9.5 mm (ENGINE-SPIN-REST).
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void AHeapOfBallsStaysInItsTrayAndComesToRest(int start)
    {
        const float pixel = 8f / 900f;
        var random = new Random(start);
        var declared = DeclaredPhysics.Of(new PartId("pool_ball"));
        var sphere = Assert.Single(declared.Colliders);
        var material = new LawMaterial(sphere.Material.Restitution, sphere.Material.BounceThreshold, sphere.Material.Friction,
            sphere.Material.RollingResistance);
        var (radius, mass) = (sphere.HalfExtents.X, MassFixtures.Evaluate(declared.Mechanical!.MassFrame, declared.Metadata.Parameters).Mass);
        var (inner, wall, height) = (5f * radius, radius, 4f * radius); // floor for 25 balls side by side, walls 8 radii high
        var scene = new LawScene();
        foreach (var side in new[] { -1f, 1f })
        {
            scene.StaticBox(new(side * (inner + wall), LawScene.BenchY + height, 0f), new(wall, height, inner + 2f * wall));
            scene.StaticBox(new(0f, LawScene.BenchY + height, side * (inner + wall)), new(inner, height, wall));
        }
        float Off() => start == 0 ? 0f : .02f * radius * (2f * random.NextSingle() - 1f);
        GpuBodyId[] balls = [.. Enumerable.Range(0, 40).Select(k => scene.Sphere(
            new((k % 4 - 1.5f) * 2.2f * radius + .05f * radius * (k / 8) + Off(), LawScene.BenchY + 1.1f * radius + k / 8 * 2.2f * radius,
                (k / 4 % 2 - .5f) * 2.2f * radius + Off()),
            radius, mass, material, default, default, 0f, LawScene.Gravity))];
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        Vector3[] from = [.. balls.Select(ball => world.Initial(ball).Position)];
        var (falling, resting) = (0f, 0f);
        var end = world.Step(20 * tps, (tick, state) =>
        {
            if (tick == 10 * tps) from = [.. balls.Select(ball => state[ball].Position)];
            var moved = balls.Zip(from, (ball, place) => Vector3.Distance(state[ball].Position, place)).Max();
            if (tick <= 2 * tps) falling = MathF.Max(falling, moved);
            if (tick > 10 * tps) resting = MathF.Max(resting, moved);
        });
        Assert.All(balls, ball =>
        {
            var at = end[ball].Position;
            Assert.True(MathF.Abs(at.X) < inner && MathF.Abs(at.Z) < inner && at.Y > LawScene.BenchY && at.Y < LawScene.BenchY + 2f * height,
                $"start {start}: ball {ball.Value} left the tray: {at}");
        });
        Assert.True(falling > radius, $"start {start}: no ball fell, the farthest went {falling * 1000f:F1} mm");
        Assert.True(resting < pixel, $"start {start}: a ball still went {resting * 1000f:F1} mm after the 10th second");
    }

    // E4: a ball rolls into a sleeping stack of three boxes and knocks it down. The Run is repeated with every tick around the stack's
    // waking computed once, thrown away and computed again, as the device discards a candidate; the thrown-away tick has woken the stack.
    // Both Runs end in the same poses, within 0.1 mm. Sleep is not asserted: the ball spins on in place (ENGINE-SPIN-REST). Failure excluded: a stack whose stored contacts the discarded tick altered or
    // took away, so that it falls differently, or through the bench.
    [Fact]
    public void APileWokenInADiscardedTickEndsWhereItWouldHaveWithoutIt()
    {
        var scene = new LawScene();
        var stack = Stack(scene, 3, 0f, LawScene.BenchY);
        var ball = scene.Sphere(new(-6f, LawScene.BenchY + Extent + .001f, 0f), Extent, 2f, new(0f, .1f, .5f, .02f), new(4f, 0f, 0f),
            new(0f, 0f, -4f / Extent), 0f, LawScene.Gravity);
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
        Assert.True(plain[stack[2]].Position.Y < LawScene.BenchY + 3f * Extent, "precondition: the ball did not knock the stack down");
        foreach (var body in stack.Append(ball))
        {
            var apart = Vector3.Distance(plain[body].Position, retried[body].Position);
            Assert.True(apart <= 1e-4f, $"body {body.Value} ended {apart} m from where it ends without a discarded tick");
        }
    }

    // R5: a carriage on a guide, whose drive has no supply until 3 s, is tied by a rope with 0.05 m of slack to a sleeping 1 kg box. Once
    // supplied it goes 1 m along +x; the slack rope reaches its length only then. The box wakes and follows by more than half of the way
    // left after the slack, never further from the carriage than the rope is long. Control: the supply stays off, and the box sleeps,
    // unmoved. Failure excluded: a pull that begins on a stored body and never reaches it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARopeThatBeginsToPullWakesASleepingBoxAndDragsItAlong(bool pulls)
    {
        const float slack = .05f, way = 1f;
        var scene = new LawScene();
        var box = scene.Box(new(0f, LawScene.BenchY + Extent + .001f, 0f), new(Extent), 1f, LawMaterial.Domino);
        var at = new Vector3(1.5f, LawScene.BenchY + .6f, 0f);
        var carriage = scene.Box(at, new(Extent), 1f, LawMaterial.Domino, gravity: 0f);
        var frame = scene.StaticBox(at + new Vector3(0f, 2f, 0f), new(.05f));
        var alongX = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f);
        var guide = scene.Prismatic(frame, carriage, new(new(0f, -2f, 0f), alongX), new(Vector3.Zero, alongX), -.1f, way + .1f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.Drive(guide, way, .5f, 5f, 50f, 50f);
        var rope = Vector3.Distance(at, new(0f, LawScene.BenchY + Extent + .001f, 0f)) + slack;
        scene.Tensile(carriage, box, rope);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        var (asleep, longest) = (false, 0f);
        int? woken = null;
        var end = world.Step(7 * tps, (tick, state) =>
        {
            if (tick == 3 * tps) asleep = state.Asleep(box);
            if (tick <= 3 * tps) return;
            if (!state.Asleep(box)) woken ??= tick;
            longest = MathF.Max(longest, Vector3.Distance(state[box].Position, state[carriage].Position));
        }, edit: (tick, source, inputs) => pulls && tick > 3 * tps ? world.Inputs(source, HeldControls.EverySourceOn(world.Scene)) : inputs);
        Assert.True(asleep, "precondition: the box was not asleep before the pull");
        var moved = end[box].Position.X - world.Initial(box).Position.X;
        if (!pulls)
        {
            Assert.Null(woken);
            Assert.Equal(0f, moved);
            return;
        }
        Assert.True(end[carriage].Position.X - at.X > .9f * way, $"precondition: the carriage went {end[carriage].Position.X - at.X} m");
        Assert.NotNull(woken);
        Assert.True(moved > (way - slack) / 2f, $"the box moved {moved} m");
        Assert.True(longest <= rope + .01f, $"the rope of {rope} m was stretched to {longest} m");
    }

    // R6: a box has come to rest on a gas body whose outlet opens only at 5 s. From then on its top sinks by more than 10 mm in 10 s and
    // the box follows it with a gap of at most 1 mm. Control: the outlet stays shut and the box sleeps, unmoved. Failure excluded: an
    // island stored on a shape that changes under it, so that the box hangs in the air.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABoxAsleepOnAGasBodyFollowsItsTopWhenItBeginsToDeflate(bool deflates)
    {
        var (world, gas, box, collider) = IslandSleepTests.BoxOnDeflatingGasBody(2e-7f);
        var tps = world.TicksPerSecond;
        var opens = WiredOutlet.OpensOnBreak(world.Scene.GasStores[0].Id);
        var (asleep, worstGap, rest) = (false, float.NegativeInfinity, 0f);
        var end = world.Step(15 * tps, (tick, state) =>
        {
            if (tick == 5 * tps) (asleep, rest) = (state.Asleep(box) && state.Asleep(gas), state[box].Position.Y);
            if (tick <= 5 * tps) return;
            var radius = System.Buffers.Binary.BinaryPrimitives.ReadSingleLittleEndian(
                state.World.AsSpan(world.Scene.Layout.GetColliderOffset(collider) + PhysicsGpuAbi.ColliderRadiusOffset));
            worstGap = MathF.Max(worstGap, state[box].Position.Y - Extent - (state[gas].Position.Y + radius));
        }, edit: (tick, source, inputs) => deflates && tick > 5 * tps ? opens(tick, source, inputs) : inputs);
        Assert.True(asleep, "precondition: the box and the gas body were not asleep at 5 s");
        var sank = rest - end[box].Position.Y;
        Assert.True(deflates ? sank > .01f : sank == 0f && end.Asleep(box), $"the box sank {sank} m");
        Assert.True(worstGap <= .001f, $"the box hung {worstGap} m above the gas body");
    }

    // R6c: a gas ball that deflates from its first touch of the bench rolls at 0.5 m/s up to a sleeping box, its start moved by quarters
    // of a tick's way so that it arrives in every part of a tick. The tick in which the box wakes, and those beside it, are computed
    // once, thrown away and computed again. In both Runs the box wakes at the same moment and ends in the same place, within 0.1 mm.
    // Failure excluded: a shape change that wakes what only the discarded attempt had touched.
    [Theory]
    [InlineData(0f)]
    [InlineData(.25f)]
    [InlineData(.5f)]
    [InlineData(.75f)]
    public void AGasBallsApproachInADiscardedTickDoesNotWakeASleeperEarly(float part)
    {
        const float radius = .2f, speed = .5f;
        var scene = new LawScene();
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        var gas = scene.Sphere(new(-1.5f - part * speed / 120f, LawScene.BenchY + radius, 0f), radius, .5f, material, new(speed, 0f, 0f),
            new(0f, 0f, -speed / radius), 0f, LawScene.Gravity);
        var box = scene.Box(new(0f, LawScene.BenchY + Extent + .001f, 0f), new(Extent), 1f, material);
        var (world, _) = IslandSleepTests.DeflatingGasBody(scene, gas, radius, .5f, 2e-7f);
        var ticks = 4 * world.TicksPerSecond;

        var plain = Run(null);
        Assert.NotNull(plain.Woken);
        var retried = Run(plain.Woken.Value.Tick);
        Assert.Equal(plain.Woken, retried.Woken);
        var apart = Vector3.Distance(plain.End[box].Position, retried.End[box].Position);
        Assert.True(apart <= 1e-4f, $"the box ended {apart} m from where it ends without a discarded tick");

        ((int Tick, int Substep)? Woken, LawState End) Run(int? thrownAway)
        {
            var (committed, slept) = (0, false);
            (int Tick, int Substep)? woken = null, attempt = null;
            var end = world.Step(ticks, (tick, _) => { committed = tick; woken ??= attempt; }, prepare: engine =>
                engine.RowAssembled = (substep, _, bodies) =>
                {
                    slept |= bodies.Asleep[1];
                    if (slept && !bodies.Asleep[1]) attempt ??= (committed + 1, substep);
                }, edit: WiredOutlet.OpensOnBreak(world.Scene.GasStores[0].Id),
                discard: tick => tick - thrownAway is >= -1 and <= 1, discarded: (_, _) => attempt = woken);
            return (woken, end);
        }
    }

    // R6b: a box sleeps on a bar, a clipped extrusion owned by a static post, 0.4 m above the bench; the bar's other end is fixed to a
    // carriage 0.5 m to the side, which never touches the box. Supplied from 3 s, the carriage draws the bar back until it ends 5 cm past
    // the box's centre, still under its edge, or at 4 m/s right past a box of side 4 cm: the box falls by more than half of the free
    // height. Failure excluded: a sleeping box left hanging where a static body's shape was.
    [Theory]
    [InlineData(1f, 1.05f, Extent)]
    [InlineData(4f, 2f, .02f)]
    public void ABoxAsleepOnAStaticBodysExtrusionFallsWhenTheExtrusionDrawsBack(float speed, float way, float half)
    {
        var (_, asleep, fell) = BoxOnABar(speed, way, half, supplied: true);
        Assert.True(fell > BarClearance / 2f, $"the box fell {fell} m, asleep: {asleep}");
    }

    // R6b, controls: the bar shortens by 0.5 m, still under the whole box, and stops: the box is awake on the way, and at the end asleep where
    // it was, within 1 mm. The bar stands: the box sleeps throughout. Failure excluded: a load kept awake by a bar that no longer moves.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABoxOnAStaticBodysExtrusionSleepsOnceTheExtrusionStands(bool drawsBack)
    {
        var (woke, asleep, fell) = BoxOnABar(1f, .5f, Extent, drawsBack);
        Assert.Equal(drawsBack, woke);
        Assert.True(asleep, "the box was awake on a standing bar");
        Assert.True(MathF.Abs(fell) < .001f, $"the box moved {fell} m down on a bar that still carried it");
    }

    private const float BarClearance = .4f;

    /// <summary>Whether the box of R6b woke after 3 s, and after 8 s whether it sleeps and how far it has fallen since 3 s.</summary>
    private static (bool Woke, bool Asleep, float Fell) BoxOnABar(float speed, float way, float half, bool supplied)
    {
        const float bar = .05f, aside = .5f;
        var scene = new LawScene();
        var height = LawScene.BenchY + BarClearance + bar;
        var alongX = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f);
        var post = scene.StaticBox(new(2f, height, 0f), new(bar));
        var carriage = scene.Box(new(-1f, height, -aside), new(bar), 1f, LawMaterial.Domino, gravity: 0f);
        var frame = scene.StaticBox(new(-1f, height, 2f), new(bar));
        var guide = scene.Prismatic(frame, carriage, new(new(0f, 0f, -2f - aside), alongX), new(Vector3.Zero, alongX), -.1f, way + .1f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.Drive(guide, way, speed, 5f, 50f, 50f);
        var extent = scene.Prismatic(carriage, post, new(new(3f, 0f, aside), alongX), new(Vector3.Zero, alongX), -way - .1f, .1f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.ClippedExtrusion(extent, cut: -3f, distal: -.1f, new(bar));
        var box = scene.Box(new(0f, height + bar + half + .001f, 0f), new(half), 1f, LawMaterial.Domino);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        WorkshopPhysicsEngine engine = null!;
        var (asleep, woke, rest, searched) = (false, false, 0f, 0L);
        var end = world.Step(8 * tps, (tick, state) =>
        {
            if (tick == 3 * tps) (asleep, rest, searched) = (state.Asleep(box), state[box].Position.Y, engine.RowDiagnostics.CandidatePairs);
            woke |= tick > 3 * tps && !state.Asleep(box);
        }, edit: (tick, source, inputs) =>
            supplied && tick > 3 * tps ? world.Inputs(source, HeldControls.EverySourceOn(world.Scene)) : inputs,
            prepare: created => engine = created);
        Assert.True(asleep, "precondition: the box was not asleep on the bar at 3 s");
        Assert.True(searched == 0, $"precondition: the box was not stored on the bar at 3 s, {searched} pairs were searched");
        var went = end[carriage].Position.X - world.Initial(carriage).Position.X;
        Assert.True(supplied ? went > way - .02f : went == 0f, $"precondition: the carriage went {went} m");
        return (woke, end.Asleep(box), rest - end[box].Position.Y);
    }

    // R6d: a ball without weight sleeps against the cut face of a rod, which belongs to the post that clips it, while the rod's carriage
    // slides on. The ball is therefore not in the carriage's island, although it touches the carriage's collider. A second ball of the
    // same mass, dead and frictionless, runs into it at 0.5 m/s from the side: both go on at 0.25 m/s ± 5 %, at their height within 2 mm,
    // and the two are never solved with more than two rows, one for each contact there is. Failure excluded: a sleeper set aside with a
    // contact that the search still finds for the moving rod, so that it counts twice when the ball wakes (three rows).
    [Fact]
    public void ABallAsleepAgainstTheCutFaceOfAMovingRodTakesItsShareOfABlow()
    {
        const float radius = .1f, cut = 4.75f, speed = .5f;
        var smooth = new LawMaterial(0f, .1f, 0f, 0f);
        var scene = new LawScene(false);
        var post = scene.StaticBox(new(2f, 5f, 0f), new(.1f));
        var carriage = scene.Box(new(0f, 7f, 0f), new(.1f), 1f, smooth, velocity: new(0f, .1f, 0f), gravity: 0f);
        var guide = scene.Prismatic(post, carriage, new(new(-2f, 0f, 0f), Quaternion.Identity), new(new(0f, -2f, 0f), Quaternion.Identity),
            0f, 2f, 0f, 0f, ConnectedCollision.Disabled);
        scene.ClippedExtrusion(guide, cut: cut - 5f, distal: 0f, new(.06f));
        var height = cut - radius - .0005f;
        var ball = scene.Sphere(new(0f, height, 0f), radius, 1f, smooth, default, default, 0f, 0f);
        var striker = scene.Sphere(new(-1f, height, 0f), radius, 1f, smooth, new(speed, 0f, 0f), default, 0f, 0f);
        var world = scene.Admit();
        WorkshopPhysicsEngine engine = null!;
        var (asleep, rows) = (false, 0);
        var end = world.Step(3 * world.TicksPerSecond, (tick, state) =>
        {
            asleep |= tick == world.TicksPerSecond && state.Asleep(ball);
            foreach (var solve in engine.RowDiagnostics.Solves) if (solve.Bodies == 2) rows = Math.Max(rows, solve.Rows);
        }, prepare: created => engine = created);
        Assert.True(asleep, "precondition: the ball was not asleep at 1 s");
        Assert.Equal(2, rows);
        Assert.True(end[carriage].Position.Y > 7.2f, "precondition: the carriage did not slide on");
        foreach (var body in new[] { ball, striker })
        {
            Assert.InRange(end[body].Velocity.X, .95f * speed / 2f, 1.05f * speed / 2f);
            Assert.InRange(end[body].Position.Y, height - .002f, height + .002f);
        }
    }

    // R7: a load plate under a 1 kg box that has gone to sleep; a 0.5 kg box hanging just above the plate is let down on it at 4 s. The reading is
    // the same on every tick of the sleep, and at the end it has risen by 0.5 kg ± 5 %. Failure excluded: a stored island whose contacts
    // the plate no longer reads (0 kg), or whose old reading stays when a second box joins it (1 kg).
    [Fact]
    public void ALoadPlateReadsASleepingBoxAndASecondOneLaidOnIt()
    {
        const float added = .5f;
        var scene = new LawScene();
        var plate = scene.StaticBox(new(0f, LawScene.BenchY - .05f + .0005f, 0f), new(.3f, .05f, .3f), material: LawMaterial.Bench);
        scene.ContactLoad(plate, new(.3f, .05f, .3f), .5f);
        var box = scene.Box(new(-.15f, LawScene.BenchY + Extent + .001f, 0f), new(Extent), 1f, LawMaterial.Domino);
        var at = new Vector3(.15f, LawScene.BenchY + Extent + .02f, 0f);
        var second = scene.Box(at, new(Extent), added, LawMaterial.Domino);
        scene.Tensile(scene.StaticBox(at + new Vector3(0f, 1f, 0f), new(.05f)), second, 1f);
        var world = scene.Admit();
        var span = Assert.Single(world.Scene.TensileSpans.ToArray()).Id;
        var tps = world.TicksPerSecond;
        var asleep = new List<float>();
        var end = world.Step(9 * tps, (tick, state) =>
        {
            if (tick <= 4 * tps && state.Asleep(box)) asleep.Add(PhysicsGpuAbi.ReadContactLoadSensor(state.World, 0).MeasuredMass);
        }, edit: (tick, _, inputs) => tick == 4 * tps + 1 ? inputs with { Cuts = [span] } : inputs);
        Assert.True(asleep.Count > 2 * tps, $"precondition: the box slept for only {asleep.Count} ticks before the second one came");
        Assert.All(asleep, mass => Assert.Equal(asleep[0], mass));
        Assert.True(end.Asleep(box) && end.Asleep(second), "the boxes did not come to rest");
        Assert.InRange(PhysicsGpuAbi.ReadContactLoadSensor(end.World, 0).MeasuredMass - asleep[0], .95f * added, 1.05f * added);
    }

    // R8: a ball rolls past one sleeping stack, grazing it, and on into a second one. Each stack is awake no earlier than the tick on which
    // the ball is within one tick's travel (33 mm) of it, the second later than the first; both stacks end asleep and the ball has stopped
    // (it may still spin on its one contact point, which nothing brakes). Failure excluded: stored islands that wake together, or without a
    // touch, or not at all.
    [Fact]
    public void ABallThatTouchesTwoSleepingStacksWakesEachAtItsOwnTouch()
    {
        const float speed = 4f;
        var scene = new LawScene();
        GpuBodyId[][] stacks = [Stack(scene, 2, 0f, LawScene.BenchY, 1.9f * Extent), Stack(scene, 2, 1f, LawScene.BenchY, -2f * Extent)];
        var ball = scene.Sphere(new(-6f, LawScene.BenchY + Extent + .001f, 0f), Extent, 2f, DeadBall, new(speed, 0f, 0f),
            new(0f, 0f, -speed / Extent), 0f, LawScene.Gravity);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        var asleep = new bool[2];
        var woken = new int?[2];
        var gaps = new float[2];
        var end = world.Step(14 * tps, (tick, state) =>
        {
            for (var k = 0; k < 2; k++)
            {
                if (tick == tps) asleep[k] = stacks[k].All(state.Asleep);
                if (tick <= tps || woken[k] is not null || stacks[k].All(state.Asleep)) continue;
                woken[k] = tick;
                var away = Vector3.Abs(state[ball].Position - state[stacks[k][0]].Position) - new Vector3(Extent);
                gaps[k] = Vector3.Max(away, Vector3.Zero).Length() - Extent;
            }
        });
        Assert.All(asleep, slept => Assert.True(slept, "precondition: a stack was not asleep at 1 s"));
        Assert.All(gaps, gap => Assert.True(gap <= speed / tps, $"a stack woke with the ball {gap} m away"));
        Assert.True(woken[0] < woken[1], $"the stacks woke at ticks {woken[0]} and {woken[1]}");
        Assert.All(stacks.SelectMany(stack => stack), box => Assert.True(end.Asleep(box), $"box {box.Value} was awake at the end"));
        Assert.True(end[ball].Speed < .01f, $"the ball still moves at {end[ball].Speed} m/s");
    }

    // R9: two stacks 6 m apart, of which one is set down 0.05 m higher and so falls asleep later; then a heavy fast ball runs into the
    // first and a light slow one into the second. In both orders of falling asleep the first is knocked down and the second stands where
    // it was, within a quarter of a box. Failure excluded: contacts or impulses of one stored island returned to another.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheOrderInWhichTwoStacksFallAsleepDoesNotChangeWhatAStrikeDoesToThem(bool struckFirst)
    {
        const float lift = .05f;
        var scene = new LawScene();
        var falls = Stack(scene, 3, 0f, LawScene.BenchY + (struckFirst ? 0f : lift));
        var stands = Stack(scene, 3, 0f, LawScene.BenchY + (struckFirst ? lift : 0f), 6f);
        var rolling = new LawMaterial(0f, .1f, .5f, .02f);
        scene.Sphere(new(-6f, LawScene.BenchY + Extent + .001f, 0f), Extent, 2f, rolling, new(4f, 0f, 0f), new(0f, 0f, -4f / Extent), 0f, LawScene.Gravity);
        var light = scene.Sphere(new(-2.5f, LawScene.BenchY + Extent + .001f, 6f), Extent, .1f, rolling, new(1.5f, 0f, 0f), new(0f, 0f, -1.5f / Extent),
            0f, LawScene.Gravity);
        var world = scene.Admit();
        var (firstAsleep, secondAsleep, woken) = (0, 0, false);
        var end = world.Step(10 * world.TicksPerSecond, (tick, state) =>
        {
            if (firstAsleep == 0 && falls.All(state.Asleep)) firstAsleep = tick;
            if (secondAsleep == 0 && stands.All(state.Asleep)) secondAsleep = tick;
            woken |= secondAsleep > 0 && !state.Asleep(stands[0]);
        });
        Assert.True(firstAsleep > 0 && secondAsleep > 0 && firstAsleep < secondAsleep == struckFirst,
            $"precondition: the stacks fell asleep at ticks {firstAsleep} and {secondAsleep}");
        Assert.True(woken, $"precondition: the light ball did not touch its stack, it ended at {end[light].Position}");
        Assert.True(end[falls[2]].Position.Y < LawScene.BenchY + 3f * Extent, "the struck stack still stands");
        for (var k = 0; k < stands.Length; k++)
        {
            var place = new Vector3(0f, LawScene.BenchY + (2 * k + 1) * Extent, 6f);
            var moved = Vector3.Distance(end[stands[k]].Position, place);
            Assert.True(moved < Extent / 2f, $"box {k} of the other stack moved {moved} m");
        }
    }

    // R11 (architecture guard, solver diagnostics read): four stacks, one of them on a plate with a load and a touch sensor. Once all are
    // asleep no tick searches a pair, assembles a contact row or solves anything, while the plate still reads the 1 kg box on it and its open touch.
    // Control: on the first tick, awake, each of the three counts is above zero. Failure excluded: sleeping parts that still cost work.
    [Fact]
    public void AMachineAtRestCostsNoContactWorkAndItsSensorsStillReport()
    {
        var scene = new LawScene();
        var plate = scene.StaticBox(new(0f, LawScene.BenchY - .05f + .0005f, 0f), new(.3f, .05f, .3f), material: LawMaterial.Bench);
        scene.ContactLoad(plate, new(.3f, .05f, .3f), .5f);
        scene.ContactTouch(plate, new(BodyTargetKind.AllDynamic, default));
        GpuBodyId[] boxes = [.. Enumerable.Range(0, 4).SelectMany(k => Stack(scene, 2, 2f * k, LawScene.BenchY))];
        var world = scene.Admit();
        var ticks = 4 * world.TicksPerSecond;
        WorkshopPhysicsEngine engine = null!;
        var contactRows = 0;
        var awake = (Pairs: 0L, Rows: 0, Solves: 0);
        var atRest = new List<(long Pairs, int Rows, int Solves)>();
        var end = world.Step(ticks, (tick, state) =>
        {
            var work = (engine.RowDiagnostics.CandidatePairs, contactRows, engine.RowDiagnostics.Solves.Length);
            if (tick == 1) awake = work;
            if (tick > ticks / 2) atRest.Add(work);
            contactRows = 0;
        }, prepare: created =>
        {
            engine = created;
            engine.RowAssembled = (_, table, _) =>
            {
                foreach (var r in table.Rows) if (SleepRowWatch.IsContact(table.Key[r].Family)) contactRows++;
            };
        });
        Assert.True(awake.Pairs > 0 && awake.Rows > 0 && awake.Solves > 0, $"an awake tick cost {awake}");
        Assert.All(boxes, box => Assert.True(end.Asleep(box), $"box {box.Value} was awake at the end"));
        Assert.All(atRest, work => Assert.Equal((0L, 0, 0), work));
        Assert.Equal(1f, PhysicsGpuAbi.ReadContactLoadSensor(end.World, 0).MeasuredMass);
        var touch = Assert.Single(PhysicsGpuAbi.ReadContactTouches(end.World));
        Assert.True(touch.BeginCount > touch.EndCount, "the plate lost its touch");
    }
}
