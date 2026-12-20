using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ISLANDS-SLEEP (Physics Core §5.3, the sleep rule; seam 2's typed wake requests), read through Runs of the production
/// engine: an island whose bodies stay below 0.01 m/s and 0.02 rad/s for 0.5 s with no keep-awake row sleeps; while asleep its bodies'
/// committed poses and velocities do not change; a typed wake request, a contact from an awake body or a keep-awake row wakes it. Sleep is
/// read from each body's committed sleep phase. Sleep timing is asserted against the test's 10 s stall guard, not an exact tick.</summary>
public sealed class IslandSleepTests
{
    private static readonly ConstraintFrame Identity = new(Vector3.Zero, Quaternion.Identity);
    private static readonly LawMaterial Frictionless = new(0f, .1f, 0f, 0f);

    /// <summary>The first tick each body reads asleep, and whether its committed pose or velocity changed between two consecutive
    /// asleep ticks (the "do not change" contract of a sleeping body).</summary>
    private sealed class SleepWatch(params GpuBodyId[] bodies)
    {
        private readonly Dictionary<GpuBodyId, LawBody> _previous = [];
        public Dictionary<GpuBodyId, int> FirstAsleep { get; } = [];
        public List<string> MovedAsleep { get; } = [];

        public void Observe(int tick, LawState state)
        {
            foreach (var body in bodies)
            {
                var now = state[body];
                if (!state.Asleep(body)) { _previous.Remove(body); continue; }
                FirstAsleep.TryAdd(body, tick);
                if (_previous.TryGetValue(body, out var before) && (before.Position != now.Position ||
                    before.Rotation != now.Rotation || before.Velocity != now.Velocity || before.Angular != now.Angular))
                    MovedAsleep.Add($"body {body.Value} changed while asleep at tick {tick}");
                _previous[body] = now;
            }
        }
    }

    // S1 control: a box dropped alone onto the bench sleeps within the 10 s guard, and while asleep its committed pose and velocity are
    // identical tick to tick. Failure excluded: a lone resting body never sleeping (a count reset every substep by contact jitter), or a
    // sleeping body still integrated.
    [Fact]
    public void ABoxDroppedAloneFallsAsleepAndHoldsStill()
    {
        var scene = new LawScene();
        var box = scene.Box(new(0f, LawScene.BenchY + .1f + .001f, 0f), new(.1f), 1f, LawMaterial.Bench);
        var world = scene.Admit();
        var watch = new SleepWatch(box);
        var end = world.Step(10 * world.TicksPerSecond, watch.Observe);
        Assert.True(watch.FirstAsleep.ContainsKey(box), "the box never fell asleep in 10 s");
        Assert.True(end.Asleep(box), "the box ended awake");
        Assert.Empty(watch.MovedAsleep);
    }

    /// <summary>A 0.25 kg wheel (a 0.2 m box, no gravity) on a continuous hinge to a static frame, with a velocity drive declared at
    /// <paramref name="declared"/> rad/s (torque 20 N·m, rated 2 rad/s).</summary>
    private static (LawWorld World, GpuBodyId Wheel) DrivenWheel(float declared)
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var wheel = scene.Box(new(2f, 5f, 0f), new(.1f), .25f, LawMaterial.Domino, gravity: 0f);
        var shaft = scene.Revolute(frame, wheel, new(new(2f, 0f, 0f), Quaternion.Identity), Identity, -MathF.PI, MathF.PI, 0f,
            travel: RevoluteTravel.Continuous);
        scene.RevoluteDrive(shaft, declared, 20f, 2f);
        return (scene.Admit(), wheel);
    }

    // S3a: a revolute velocity drive's run-control target 0 → 1 rad/s wakes its asleep island on the next committed tick, and the wheel
    // turns. Control (epics): the same drive re-sent 0 rad/s every tick on a steady supply stays asleep for 2 s. Failures excluded: a new
    // command not waking a sleeping island (the wheel stays at 0 rad/s, predicted spin 0 against 1 rad/s), and a wake on every command
    // (the control reads awake). The wheel turns at at least half the commanded 1 rad/s 2 s after the command.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ANewDriveTargetWakesItsSleepingIslandAndAResentTargetDoesNot(bool commanded)
    {
        var (world, wheel) = DrivenWheel(0f);
        var tps = world.TicksPerSecond;
        int? asleepAtCommand = null, awakeAfter = null;
        var watch = new SleepWatch(wheel);
        var end = world.Step(3 * tps, (tick, state) =>
        {
            watch.Observe(tick, state);
            if (tick == tps) asleepAtCommand = state.Asleep(wheel) ? 1 : 0;
            if (tick == tps + 1) awakeAfter = state.Asleep(wheel) ? 0 : 1;
        }, supplied: true, edit: (tick, _, inputs) => commanded && tick > tps ? inputs with { DriveTarget = [1f] } : inputs);
        Assert.Equal(1, asleepAtCommand);
        if (!commanded)
        {
            Assert.True(end.Asleep(wheel), "a re-sent 0 rad/s target woke the wheel");
            Assert.Empty(watch.MovedAsleep);
            return;
        }
        Assert.Equal(1, awakeAfter);
        Assert.True(MathF.Abs(end[wheel].Angular.Z) >= .5f, $"the wheel turns at {end[wheel].Angular.Z} rad/s after a 1 rad/s command");
    }

    // S3b: a drive whose supply opens (its source switched off until 1 s, then on, as the source-enable run control does) wakes its
    // asleep island on the next committed tick and turns the wheel toward its declared 1 rad/s. Control: the supply never opens, and the
    // wheel stays asleep. Failure excluded: a supply change not waking a sleeping island (spin 0 against 1 rad/s).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADrivesSupplyOpeningWakesItsSleepingIsland(bool opens)
    {
        var (world, wheel) = DrivenWheel(1f);
        var tps = world.TicksPerSecond;
        int? asleepAtOpen = null, awakeAfter = null;
        var end = world.Step(2 * tps, (tick, state) =>
        {
            if (tick == tps) asleepAtOpen = state.Asleep(wheel) ? 1 : 0;
            if (tick == tps + 1) awakeAfter = state.Asleep(wheel) ? 0 : 1;
        }, edit: (tick, _, inputs) => opens && tick > tps ? world.Inputs(world.Admitted, world.Held(true)) : inputs);
        Assert.Equal(1, asleepAtOpen);
        if (!opens)
        {
            Assert.True(end.Asleep(wheel), "an unsupplied drive woke the wheel");
            return;
        }
        Assert.Equal(1, awakeAfter);
        Assert.True(MathF.Abs(end[wheel].Angular.Z) >= .5f, $"the wheel turns at {end[wheel].Angular.Z} rad/s once supplied");
    }

    // S4: a velocity drive at 0.01 rad/s, below the 0.02 rad/s sleep spin, keeps its island awake for 10 s and keeps turning the wheel:
    // 0.1 rad over 10 s, asserted above half of it. Failure excluded: a keep-awake drive whose island sleeps (the wheel stops at 0.005 rad
    // after 0.5 s). Control: the same drive at 0 rad/s sleeps within the guard (the commanded = false row of S3a).
    [Fact]
    public void ASlowVelocityDriveKeepsItsIslandAwakeAndTurning()
    {
        var (world, wheel) = DrivenWheel(.01f);
        var asleep = 0;
        var end = world.Step(10 * world.TicksPerSecond, (_, state) => { if (state.Asleep(wheel)) asleep++; }, supplied: true);
        var turned = 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(end[wheel].Rotation.W)));
        Assert.Equal(0, asleep);
        Assert.True(turned > .05f, $"the wheel turned {turned} rad in 10 s at 0.01 rad/s");
    }

    // S8: a 1 kg box (0.2 m, on a frictionless floor), asleep at 1 s while a 1 kg ball (r = 0.1 m) slides toward it at 2 m/s, e = 0.5,
    // still 0.8 m away. The box reads awake on the first tick after the ball comes within one tick's travel of it (a speculative contact
    // may wake it earlier), and the pair's summed momentum, 2 kg·m/s along x, holds within 1 % from that tick to 0.1 s after (a
    // frictionless floor takes no horizontal impulse). Failure excluded: a sleeping box treated as fixed, so the ball rebounds
    // (−1 kg·m/s, predicted from e = 0.5) and the box stays put.
    [Fact]
    public void AStruckSleepingBoxWakesAndTakesTheBallsMomentum()
    {
        var scene = new LawScene(false);
        const float top = 1f;
        scene.StaticBox(new(0f, top - .5f, 0f), new(5f, .5f, 5f), material: Frictionless);
        var box = scene.Box(new(0f, top + .1f, 0f), new(.1f), 1f, Frictionless);
        var ball = scene.Sphere(new(-3f, top + .1f, 0f), .1f, 1f, new(.5f, .1f, 0f, 0f), new(2f, 0f, 0f), default, 0f, LawScene.Gravity);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        var asleepAtOneSecond = false;
        int? contact = null;
        var momenta = new List<(int Tick, float Momentum, bool BoxAsleep)>();
        world.Step(3 * tps, (tick, state) =>
        {
            var gap = state[box].Position.X - state[ball].Position.X - .2f;
            momenta.Add((tick, state[box].Velocity.X + state[ball].Velocity.X, state.Asleep(box)));
            if (tick == tps) asleepAtOneSecond = state.Asleep(box);
            if (contact is null && gap <= 2f / tps) contact = tick;
        });
        Assert.NotNull(contact);
        Assert.True(asleepAtOneSecond, "precondition: the box was not asleep at 1 s, before the ball reached it");
        var window = momenta.Where(m => m.Tick >= contact && m.Tick <= contact + tps / 10).ToList();
        Assert.False(window[1].BoxAsleep, "the box still read asleep after the ball reached it");
        Assert.All(window, m => Assert.InRange(m.Momentum, 1.98f, 2.02f));
    }

    // S9: a 0.2 m box sliding at 0.012 m/s (above the 0.01 m/s sleep speed) on a resting 1 m box, frictionless, keeps both awake for 10 s
    // and travels v·t = 0.12 m ± 10 %. At 0.008 m/s (below it) both fall asleep within the guard and the top box's position does not
    // change while asleep. Failures excluded: a slow slide frozen by sleep (travel 0.006 m at 0.5 s), and a slide below the threshold
    // never sleeping.
    [Theory]
    [InlineData(.012f)]
    [InlineData(.008f)]
    public void ASlideAboveTheSleepSpeedStaysAwakeAndOneBelowItSleeps(float speed)
    {
        var scene = new LawScene();
        var bottom = scene.Box(new(0f, LawScene.BenchY + .5f, 0f), new(.5f), 10f, Frictionless);
        var top = scene.Box(new(-.3f, LawScene.BenchY + 1.1f, 0f), new(.1f), 1f, Frictionless, velocity: new(speed, 0f, 0f));
        var world = scene.Admit();
        var watch = new SleepWatch(bottom, top);
        var start = world.Initial(top).Position.X;
        var end = world.Step(10 * world.TicksPerSecond, watch.Observe);
        if (speed > .01f)
        {
            Assert.Empty(watch.FirstAsleep);
            Assert.InRange(end[top].Position.X - start, .108f, .132f);
            return;
        }
        Assert.True(watch.FirstAsleep.ContainsKey(bottom) && watch.FirstAsleep.ContainsKey(top), "the slow slide never fell asleep");
        Assert.Empty(watch.MovedAsleep);
    }

    // S10: a stack whose mass ratio, 2,048, is above R_adm = 1024 (a 1,024 kg box, the admitted mass limit, on a 0.5 kg box) on the
    // bench sleeps within the guard although its contacts are deeper than δ_rest (contact depth is not read). Control: a 2 kg box on a
    // 1 kg box sleeps too. Failure excluded: a heavy stack kept awake by its contact depth.
    [Theory]
    [InlineData(1024f, .5f)]
    [InlineData(2f, 1f)]
    public void AHeavyStackSleepsWhateverItsContactDepth(float upper, float under)
    {
        var scene = new LawScene();
        var lower = scene.Box(new(0f, LawScene.BenchY + .1f, 0f), new(.1f), under, LawMaterial.Bench);
        var heavy = scene.Box(new(0f, LawScene.BenchY + .3f, 0f), new(.1f), upper, LawMaterial.Bench);
        var world = scene.Admit();
        var watch = new SleepWatch(lower, heavy);
        var end = world.Step(10 * world.TicksPerSecond, watch.Observe);
        Assert.True(end.Asleep(lower) && end.Asleep(heavy), $"the {upper} kg stack is awake at 10 s");
        Assert.Empty(watch.MovedAsleep);
    }

    // S13: a 1 kg weight asleep hanging 1 m below a static anchor on a taut tensile span wakes on the tick the span is cut and falls:
    // 0.5 s later it has fallen at least half of g·t²/2 = 1.23 m. Control: the uncut weight stays asleep. Failure excluded: a cut that
    // does not wake its sleeping weight (it hangs in the air, fall 0).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CuttingTheSpanOfASleepingWeightWakesItAndItFalls(bool cut)
    {
        var scene = new LawScene(false);
        var anchor = scene.StaticBox(new(0f, 5f, 0f), new(.05f));
        var weight = scene.Box(new(0f, 4f, 0f), new(.05f), 1f, LawMaterial.Domino);
        scene.Tensile(anchor, weight, 1f);
        var world = scene.Admit();
        var span = Assert.Single(world.Scene.TensileSpans.ToArray()).Id;
        var tps = world.TicksPerSecond;
        int? asleepAtCut = null, awakeAfter = null;
        var end = world.Step(tps + tps / 2, (tick, state) =>
        {
            if (tick == tps) asleepAtCut = state.Asleep(weight) ? 1 : 0;
            if (tick == tps + 1) awakeAfter = state.Asleep(weight) ? 0 : 1;
        }, edit: (tick, _, inputs) => cut && tick == tps + 1 ? inputs with { Cuts = [span] } : inputs);
        Assert.Equal(1, asleepAtCut);
        if (!cut)
        {
            Assert.True(end.Asleep(weight), "the uncut weight woke");
            return;
        }
        Assert.Equal(1, awakeAfter);
        Assert.True(4f - end[weight].Position.Y > .61f, $"the cut weight fell {4f - end[weight].Position.Y} m in 0.5 s");
    }

    // The balanced-load test (§5.3; owner ruling, 20 December 2026): a lone box in free space under a steady acceleration of 0.9e-5 m/s²,
    // just under the ruling's a_q = 1e-5 m/s² of speed growth, sleeps within the guard and holds still; at 1.1e-5 m/s², just over it, it
    // stays awake for 5 s and keeps accelerating: a·t = 55 µm/s, asserted above half (speed is the quantity the rule reads; the 0.1 µm
    // a substep moves it is below the f32 resolution of a pose 5 m from the origin). Both stay far below 0.01 m/s for the whole Run.
    // Failures excluded: growth measured over the whole 0.5 s window (twice the 0.25 s half, so the 0.9e-5 body reads 1.8e-5 and never
    // sleeps), no growth test at all (the 1.1e-5 body freezes after 0.5 s at 5.5 µm/s), or a rate error above 10 % either way.
    [Theory]
    [InlineData(.9e-5f, true)]
    [InlineData(1.1e-5f, false)]
    public void ASteadyAccelerationJustUnderTheGrowthBoundSleepsAndJustOverItDoesNot(float acceleration, bool sleeps)
    {
        var scene = new LawScene(false);
        var box = scene.Box(new(0f, 5f, 0f), new(.1f), 1f, LawMaterial.Domino, gravity: -acceleration);
        var world = scene.Admit();
        var watch = new SleepWatch(box);
        var end = world.Step(5 * world.TicksPerSecond, watch.Observe);
        if (sleeps)
        {
            Assert.True(end.Asleep(box), $"a box accelerating at {acceleration} m/s² never fell asleep");
            Assert.Empty(watch.MovedAsleep);
            return;
        }
        var speed = -end[box].Velocity.Y;
        Assert.Empty(watch.FirstAsleep);
        Assert.True(speed > .5f * acceleration * 5f, $"the box falls at {speed} m/s after 5 s at {acceleration} m/s²");
    }

    // (i) of the ruling: a cargo-like body, a 1 kg ball in zero gravity, pushed by a 0.03 mN airflow jet (3e-5 m/s², three times a_q) never
    // sleeps over 10 s and travels ½·a·t² = 1.5 mm, asserted above half. Failure excluded: an unbalanced load too small to lift a body's
    // speed above 0.01 m/s frozen by sleep, which stops a push the puzzle relies on (travel 4 µm, at 0.5 s).
    [Fact]
    public void ACargoUnderAnUnbalancedLoadAboveTheGrowthBoundNeverSleeps()
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var cargo = scene.Sphere(new(1f, 5f, 0f), .1f, 1f, LawMaterial.Domino, default, default, 0f, 0f);
        var store = scene.EnergyStore(frame, 14400f, 14400f);
        scene.Airflow(frame, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), 3e-5f, 12f);
        scene.AirflowTarget(cargo);
        var world = scene.Admit();
        var watch = new SleepWatch(cargo);
        var end = world.Step(10 * world.TicksPerSecond, watch.Observe);
        Assert.Empty(watch.FirstAsleep);
        Assert.True(end[cargo].Position.X - 1f > .00075f, $"the cargo travelled {end[cargo].Position.X - 1f} m in 10 s");
    }

    // (ii) of the ruling, S7's control: a 0.1 kg ball (r = 0.1 m) pressed against a static ceiling by a 2 N upward jet. The jet and the
    // ceiling balance, so only the solver's residual is left (measured at no more than 1.4e-6 m/s² of speed growth); the ball sleeps within
    // the guard and holds still. Failure excluded: a balanced load read as unbalanced, so a ball held by its jet never sleeps.
    [Fact]
    public void ABallHeldAgainstACeilingByItsJetSleeps()
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0f, 4f, 0f), new(.1f));
        scene.StaticBox(new(0f, 5.2f, 0f), new(.5f, .1f, .5f));
        var ball = scene.Sphere(new(0f, 5f, 0f), .1f, .1f, new(0f, .1f, .5f, 0f), default, default, 0f, LawScene.Gravity);
        var store = scene.EnergyStore(frame, 14400f, 14400f);
        scene.Airflow(frame, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), 2f, 12f, axis: Vector3.UnitY);
        scene.AirflowTarget(ball);
        var world = scene.Admit();
        var watch = new SleepWatch(ball);
        var end = world.Step(10 * world.TicksPerSecond, watch.Observe);
        Assert.True(end.Asleep(ball), "the jet-held ball never fell asleep");
        Assert.Empty(watch.MovedAsleep);
    }
}
