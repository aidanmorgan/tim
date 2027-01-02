using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ISLANDS-SLEEP (Physics Core §5.3, the sleep rule; seam 2's typed wake requests), read through Runs of the production
/// engine: an island whose bodies hardly move for 0.5 s, by distance (the rest rule), with no keep-awake row sleeps; while asleep its bodies'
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

    /// <summary>A level belt: a static carrier box of 0.2 × 4 × 1 m turned 90° about z, so its +x face, the belt, is level and faces up,
    /// with a <c>DrivenSurface</c> along the carrier's local +y (world −x) moving <paramref name="travel"/> m per radian of a 1 kg drum
    /// (r = 0.1 m, 1 kg·m², no gravity) on a continuous hinge to the carrier, driven at <paramref name="declared"/> rad/s (20 N·m, rated
    /// 2 rad/s); a 1 kg box of side 0.2 m resting on the belt, pair μ = 0.8 and e = 0.</summary>
    private static (LawWorld World, GpuBodyId Drum, GpuBodyId Box) LevelBelt(float declared, float travel)
    {
        var scene = new LawScene(bench: false);
        var tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);
        var grip = new LawMaterial(0f, .1f, .8f, 0f);
        var centre = new Vector3(0f, 2f, 0f);
        var carrier = scene.StaticBox(centre, new(.1f, 2f, .5f), tilt, grip);
        var box = scene.Box(centre + new Vector3(0f, .2f + .001f, 0f), new(.1f), 1f, grip);
        var drumAt = new Vector3(0f, -3f, 0f);
        var drum = scene.Sphere(drumAt, .1f, 1f, grip, Vector3.Zero, Vector3.Zero, 0f, 0f);
        scene.DeclareMassFrame(drum, new(1f));
        var shaft = scene.Revolute(carrier, drum, new(Vector3.Transform(drumAt - centre, Quaternion.Conjugate(tilt)), Quaternion.Conjugate(tilt)),
            Identity, -MathF.PI, MathF.PI, 0f, travel: RevoluteTravel.Continuous);
        scene.RevoluteDrive(shaft, declared, 20f, 2f);
        scene.DrivenSurface(carrier, shaft, Vector3.UnitY, travel);
        return (scene.Admit(), drum, box);
    }

    // S3e: a belt starting under a resting box. The level belt's drum, held at 0 rad/s, and the box on it are asleep at 1 s; the drum's
    // run-control target then goes to 1 rad/s (belt 0.05 m/s). The box reads awake on the next committed tick and the belt carries it
    // more than 1 mm along −x within 0.5 s (the spec's moved-body oracle; the belt alone carries it 25 mm). Control: the target re-sent at
    // 0 leaves the box asleep and unmoved. Failure excluded: a surface set moving under a sleeping body that leaves it asleep, the belt
    // sliding beneath a box that stays where it was (predicted displacement 0).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABeltStartingUnderASleepingBoxWakesAndCarriesIt(bool starts)
    {
        var (world, _, box) = LevelBelt(0f, .05f);
        var tps = world.TicksPerSecond;
        var asleepAtStart = false;
        int? firstAwake = null;
        var at = Vector3.Zero;
        var moved = 0f;
        world.Step(2 * tps, (tick, state) =>
        {
            if (tick == tps) (asleepAtStart, at) = (state.Asleep(box), state[box].Position);
            if (tick <= tps) return;
            if (firstAwake is null && !state.Asleep(box)) firstAwake = tick;
            if (tick <= tps + tps / 2) moved = MathF.Max(moved, at.X - state[box].Position.X);
        }, supplied: true, edit: (tick, _, inputs) => starts && tick > tps ? inputs with { DriveTarget = [1f] } : inputs);
        Assert.True(asleepAtStart, "precondition: the box on the held belt was not asleep at 1 s");
        if (!starts)
        {
            Assert.Null(firstAwake);
            Assert.Equal(0f, moved);
            return;
        }
        Assert.True(firstAwake <= tps + 1, $"the box first read awake at tick {firstAwake}; the belt started at tick {tps + 1}");
        Assert.True(moved > .001f, $"the belt carried the box {moved} m in 0.5 s");
    }

    // S3d (ruling R3's substitute for a field region activating): an electrical jet (1 N) whose supply opens at 1 s through the
    // source-enable run control, 1 m from a 1 kg frictionless box resting asleep on the bench (μ = 0, so any push exceeds friction). The
    // box reads awake on the first tick the jet delivers to it (the airflow delivery wake) and slides more than 1 mm within 0.5 s (the
    // jet alone gives it about 0.1 m). Control: the supply never opens and the box stays asleep, unmoved. Failure excluded: a load
    // starting on a sleeping body that leaves it asleep (predicted displacement 0).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AJetStartingOnARestingBoxWakesAndPushesIt(bool opens)
    {
        var scene = new LawScene();
        var y = LawScene.BenchY + .1f + .001f;
        var nozzle = scene.StaticBox(new(-1f, y + .2f, 0f), new(.05f));
        var box = scene.Box(new(0f, y, 0f), new(.1f), 1f, Frictionless);
        scene.ElectricalAirflow(nozzle, scene.LimitedSource(nozzle, 1000f, 10f), 1f, 12f, axis: Vector3.Normalize(new(1f, -.2f, 0f)));
        scene.AirflowTarget(box);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        var start = Vector3.Zero;
        var moved = 0f;
        var (asleepAtOpen, firstAwake, end) = OpenSupplyOnSleeper(world, box, 1, opens, 2, (tick, state) =>
        {
            if (tick == tps) start = state[box].Position;
            if (tick > tps && tick <= tps + tps / 2) moved = MathF.Max(moved, state[box].Position.X - start.X);
        });
        Assert.True(asleepAtOpen, "precondition: the box was not asleep when the jet started");
        if (!opens)
        {
            Assert.Null(firstAwake);
            Assert.Equal(start, end[box].Position);
            return;
        }
        Assert.True(firstAwake <= tps + 1, $"the box first read awake at tick {firstAwake}; the jet started at tick {tps + 1}");
        Assert.True(moved > .001f, $"the jet pushed the box {moved} m in 0.5 s");
    }

    // S4: a belt at 0.005 m/s (its drum driven at 0.01 rad/s, 0.5 m of belt per radian), with a box on it, keeps the box's island
    // awake for 10 s, though the box's speed and the drum's spin are each half their sleep threshold, and the belt keeps carrying the
    // box: 0.05 m over 10 s, asserted above half. Failure excluded: a moving surface whose island sleeps (the box stops after 0.5 s,
    // having moved 2.5 mm).
    [Fact]
    public void ASlowBeltKeepsItsBoxAwakeAndCarriesIt()
    {
        var (world, _, box) = LevelBelt(.01f, .5f);
        var asleep = 0;
        var start = world.Initial(box).Position;
        var end = world.Step(10 * world.TicksPerSecond, (_, state) => { if (state.Asleep(box)) asleep++; }, supplied: true);
        Assert.Equal(0, asleep);
        Assert.True(start.X - end[box].Position.X > .025f, $"the belt carried the box {start.X - end[box].Position.X} m in 10 s");
    }

    // S4: a rotary capture whose target rate Ω is below the 0.02 rad/s sleep spin, a 1 N jet on a rotor (0.245 kg·m²) of response
    // 0.01 rad/s per N, so Ω = 0.01 rad/s: its row Declared(0, b, Ω) keeps the island awake for 10 s and the rotor keeps turning,
    // 0.1 rad over 10 s, asserted above half (precondition: the rotor's spin stays below 0.02 rad/s, so only the row holds it awake).
    // Failure excluded: a capture's island sleeping under its target (the rotor stops after 0.5 s).
    [Fact]
    public void ACaptureTurningBelowTheSleepSpinKeepsItsRotorAwake()
    {
        var scene = new LawScene(false);
        var nozzle = scene.StaticBox(new(0f, 5f, 0f), new(.05f));
        var support = scene.StaticBox(new(0f, 5f, 2f), new(.05f));
        var rotor = scene.Sphere(new(0f, 5f, 2f), .05f, 1f, LawMaterial.Domino, default, default, 0f, 0f);
        scene.DeclareMassFrame(rotor, new(.245f));
        scene.Own(rotor, support);
        var joint = scene.Revolute(support, rotor, Identity, Identity, -MathF.PI, MathF.PI, 0f, travel: RevoluteTravel.Continuous);
        scene.RotaryCapture(support, support, joint, .01f, exclusions: [scene.ColliderOf(support), scene.ColliderOf(rotor)]);
        var store = scene.EnergyStore(nozzle, 1000f, 1000f);
        scene.Airflow(nozzle, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), 1f, axis: Vector3.UnitZ);
        var world = scene.Admit();
        var (asleep, fastest) = (0, 0f);
        var end = world.Step(10 * world.TicksPerSecond, (_, state) =>
        {
            if (state.Asleep(rotor)) asleep++;
            fastest = MathF.Max(fastest, state[rotor].Angular.Length());
        });
        var turned = 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(end[rotor].Rotation.W)));
        Assert.True(fastest < IslandSleepSpin, $"precondition: the rotor reached {fastest} rad/s");
        Assert.Equal(0, asleep);
        Assert.True(turned > .05f, $"the rotor turned {turned} rad in 10 s");
    }

    /// <summary>S12's scene on the bench: with <paramref name="flywheel"/>, island A, a 1 kg·m² flywheel (no gravity) on a continuous
    /// hinge to a static axle 5 m up, its velocity drive (target 10 rad/s, 20 N·m, rated 10 rad/s) supplied by a 1 W source, so its
    /// supply, not its torque or target, sets its speed (about 0.8 rad/s at 8 s, far below the target); with <paramref name="stack"/>,
    /// island B, three 0.2 m boxes of 1 kg stacked on the bench 2 m away.</summary>
    private static (LawWorld World, GpuBodyId Flywheel, GpuBodyId[] Stack) PoweredFlywheelAndStack(bool flywheel, bool stack)
    {
        var scene = new LawScene();
        GpuBodyId wheel = default;
        if (flywheel)
        {
            var axle = scene.StaticBox(new(0f, 5f, 0f), new(.05f));
            wheel = scene.Sphere(new(0f, 5f, 0f), .1f, 1f, LawMaterial.Domino, default, default, 0f, 0f);
            scene.DeclareMassFrame(wheel, new(1f));
            scene.Own(wheel, axle);
            var shaft = scene.Revolute(axle, wheel, Identity, Identity, -MathF.PI, MathF.PI, 0f, travel: RevoluteTravel.Continuous);
            scene.RevoluteDrive(shaft, 10f, 20f, 10f);
            scene.Consumer(axle, scene.Source(axle, power: 1f), SupplyConsumer.Revolute(shaft));
        }
        var boxes = stack
            ? Enumerable.Range(0, 3).Select(k => scene.Box(new(2f, LawScene.BenchY + .1f + .201f * k + .001f, 0f), new(.1f), 1f,
                LawMaterial.Bench)).ToArray()
            : [];
        return (scene.Admit(), wheel, boxes);
    }

    // S12: island A's power-limited flywheel beside island B's settled three-box stack. B falls asleep within 3 s and then stays asleep
    // with unchanged committed poses to the end at 8 s, at least 5 s; A's speed at 8 s is within 1% of the same flywheel run without B
    // (failure excluded: a sleeping island sharing a solve or budget with an awake one, so B's presence changes A's power-limited speed;
    // 1% of 0.8 rad/s is 0.008 rad/s, above f32 rounding of a lone flywheel and below any coupling through B's contacts). Control: B
    // alone sleeps the same way.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APowerLimitedDriveLeavesADistantSleepingIslandUnchanged(bool flywheel)
    {
        const int seconds = 8;
        var (world, wheel, stack) = PoweredFlywheelAndStack(flywheel, stack: true);
        var watch = new SleepWatch(stack);
        var end = world.Step(seconds * world.TicksPerSecond, watch.Observe, supplied: true);
        Assert.All(stack, box => Assert.True(end.Asleep(box), $"box {box.Value} ended awake"));
        Assert.Empty(watch.MovedAsleep);
        Assert.All(stack, box => Assert.True(watch.FirstAsleep[box] <= 3 * world.TicksPerSecond, "the stack slept after 3 s"));
        if (!flywheel) return;
        var (alone, lone, _) = PoweredFlywheelAndStack(flywheel: true, stack: false);
        var reference = alone.Step(seconds * alone.TicksPerSecond, supplied: true)[lone].Angular.Length();
        var speed = end[wheel].Angular.Length();
        Assert.True(reference > .5f, $"precondition: the lone flywheel turns at {reference} rad/s");
        Assert.True(MathF.Abs(speed - reference) <= .01f * reference, $"the flywheel turns at {speed} rad/s beside B, {reference} alone");
    }

    /// <summary>S2's scene on the bench: three 1 kg boxes of side 0.2 m (wood) stacked at x = 0, and a 2 kg dead ball of radius 0.1 m
    /// (friction 0.5, rolling resistance 0.05) rolling along +x at 4 m/s from 2.5 m short of the stack, offset <paramref name="wide"/> m
    /// along z. The stack falls asleep about 0.5 s into the Run, before the ball reaches it at about 0.6 s.</summary>
    private static (LawWorld World, GpuBodyId Ball, GpuBodyId[] Stack) RolledBallAndStack(float wide)
    {
        const float speed = 4f;
        var scene = new LawScene();
        var stack = Enumerable.Range(0, 3).Select(k => scene.Box(new(0f, LawScene.BenchY + .1f + .201f * k + .001f, 0f), new(.1f), 1f,
            LawMaterial.Domino)).ToArray();
        var ball = scene.Sphere(new(-2.5f, LawScene.BenchY + .1f + .001f, wide), .1f, 2f, new(0f, .1f, .5f, .05f), new(speed, 0f, 0f),
            new(0f, 0f, -speed / .1f), 0f, LawScene.Gravity);
        return (scene.Admit(), ball, stack);
    }

    /// <summary>The lowest point (world y, m) of a box of side 0.2 m in pose <paramref name="box"/>.</summary>
    private static float LowestPoint(LawBody box) =>
        box.Position.Y + new[] { -1f, 1f }.SelectMany(x => new[] { -1f, 1f }.SelectMany(y => new[] { -1f, 1f }.Select(z =>
            Vector3.Transform(new Vector3(x, y, z) * .1f, box.Rotation).Y))).Min();

    // S2: a ball rolled into the bottom box of a settled, asleep three-box stack. The stack reads awake no later than the tick the ball
    // reaches the bottom box (its centre one radius short of the box's face). The ball knocks the bottom box out and the stack collapses:
    // the ball's momentum carries the bottom box away from it, by more than the 0.1 m half-width that has to go for the box above to lose
    // its footing, the top box's centre ends more than one box height (0.2 m) below its start, and the ball reaches the bottom box before
    // the top box touches the bench (its lowest point within 5 mm of the bench: above a resting box's contact gap, far below the 0.4 m
    // fall). To which side the top box falls is not asked: it comes nearly straight down. The collapse stays local: the ball and all
    // three boxes come to rest asleep by the end of the Run with their centres in the footprint band, |x| and |z| ≤ 0.7 m, the stack's
    // 0.1 m half-width plus its 0.6 m height (a column toppling over its base edge lands within its height of it, so parts set farther
    // than that are left alone; a ball passing through rolls on several metres, one rebounding rolls back as far). Control: the same
    // ball rolled 0.5 m wide passes the stack, which stays asleep for the whole Run with unchanged committed poses. Failure excluded: a
    // sleeping box treated as fixed, so the ball stops dead against a stack that stands (top drop 0 against 0.2 m, struck box moved 0
    // against 0.1 m).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARolledBallWakesASleepingStackAndTopplesIt(bool aimed)
    {
        var (world, ball, stack) = RolledBallAndStack(aimed ? 0f : .5f);
        var tps = world.TicksPerSecond;
        var watch = new SleepWatch(stack);
        int? asleep = null, awake = null, reached = null, touched = null;
        var top = world.Initial(stack[2]).Position;
        var end = world.Step(8 * tps, (tick, state) =>
        {
            watch.Observe(tick, state);
            if (asleep is null && stack.All(state.Asleep)) asleep = tick;
            if (asleep is not null && awake is null && !state.Asleep(stack[0])) awake = tick;
            if (reached is null && state[ball].Position.X >= -.2f) reached = tick;
            if (touched is null && LowestPoint(state[stack[2]]) <= LawScene.BenchY + .005f) touched = tick;
        });
        Assert.True(asleep < reached, $"precondition: the stack slept at tick {asleep}, the ball reached it at tick {reached}");
        if (!aimed)
        {
            Assert.Null(awake);
            Assert.Empty(watch.MovedAsleep);
            Assert.True(end[ball].Position.X > .4f, $"precondition: the wide ball stopped at x = {end[ball].Position.X} m");
            return;
        }
        Assert.True(awake <= reached, $"the stack woke at tick {awake}; the ball reached it at tick {reached}");
        Assert.True(top.Y - end[stack[2]].Position.Y > .2f, $"the top box fell {top.Y - end[stack[2]].Position.Y} m");
        Assert.True(end[stack[0]].Position.X > .1f, $"the struck box went only to x = {end[stack[0]].Position.X} m");
        Assert.True(reached < touched, $"the top box touched the bench at tick {touched}; the ball reached the stack at tick {reached}");
        const float band = .1f + .6f;
        Assert.All(stack.Prepend(ball), body =>
        {
            var p = end[body].Position;
            Assert.True(end.Asleep(body), $"body {body} at ({p.X}, {p.Z}) is awake at the end of the Run");
            Assert.True(MathF.Abs(p.X) <= band && MathF.Abs(p.Z) <= band, $"body {body} came to rest at ({p.X}, {p.Z}) m");
        });
    }

    /// <summary>S17's scene on the bench: a 0.5 kg gas body (radius 0.2 m inflated, dry radius 1/16 m) and a 1 kg box of side 0.2 m
    /// resting on its top, each on a vertical prismatic guide to a static frame 2 m aside (so neither rolls nor tips), the gas body's
    /// outlet of conductance <paramref name="conductance"/> to be opened by its first contact (integrity threshold 0, wired by the
    /// caller's Run). Returns the world, the two bodies and the gas body's collider, whose committed radius is the body's current size.</summary>
    internal static (LawWorld World, GpuBodyId Gas, GpuBodyId Box, GpuColliderId Collider) BoxOnDeflatingGasBody(float conductance)
    {
        const float radius = .2f;
        var declared = new LawScene();
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        var gasAt = new Vector3(0f, LawScene.BenchY + radius + .001f, 0f);
        var boxAt = gasAt + new Vector3(0f, radius + .1f + .001f, 0f);
        var owner = declared.Sphere(gasAt, radius, .5f, material, default, default, 0f, LawScene.Gravity);
        var box = declared.Box(boxAt, new(.1f), 1f, material);
        foreach (var (body, at) in new[] { (owner, gasAt), (box, boxAt) })
        {
            var frame = declared.StaticBox(at + new Vector3(2f, 0f, 0f), new(.05f));
            declared.Prismatic(frame, body, new(new(-2f, 0f, 0f), Quaternion.Identity), Identity, -1f, 1f, 0f, 0f,
                ConnectedCollision.Disabled);
        }
        var (world, collider) = DeflatingGasBody(declared, owner, radius, .5f, conductance);
        return (world, owner, box, collider);
    }

    /// <summary>The world of <paramref name="declared"/> with its sphere <paramref name="owner"/> (radius <paramref name="radius"/> m,
    /// <paramref name="mass"/> kg with its charge) as a gas body of dry radius 1/16 m, whose outlet of conductance
    /// <paramref name="conductance"/> its first contact opens (wired by the caller's Run). Also returns its collider.</summary>
    internal static (LawWorld World, GpuColliderId Collider) DeflatingGasBody(LawScene declared, GpuBodyId owner, float radius, float mass,
        float conductance)
    {
        const float dryRadius = .0625f;
        var source = declared.Admit().Scene;
        var gas = new GasMaterial(2000, 3000, 1, 1000, 1, 200000);
        var charge = IsobaricGas.Charge(gas, 4 * MathF.PI / 3 * (radius * radius * radius - dryRadius * dryRadius * dryRadius), 102325, 300);
        var store = new GasStoreDeclaration(new(source.NextIdentity), owner, gas, charge, 101325, 1000, conductance);
        var colliders = source.Colliders.ToArray();
        var index = Array.FindIndex(colliders, row => row.Body == owner);
        colliders[index] = colliders[index] with { Radius = new(IsobaricGas.OuterRadius(dryRadius, store.Prepared.State.Volume)) };
        var collider = colliders[index].Id;
        var scene = new PhysicsSceneDeclaration(source.Document, source.NextIdentity + 2, source.Bodies.ToArray(), colliders,
            source.Materials.ToArray(), [], [], prismatics: source.Prismatics.ToArray(), gasStores: [store],
            gasShapes: [new(store.Id, collider, dryRadius)], inventoryMasses: [new(owner, mass - charge.Mass)],
            integrityObservers: [new(new(source.NextIdentity + 1), owner, [collider], 0f, 0f, IntegrityRepeat.Once)]);
        var admitted = PhysicsGpuAbi.Admission(scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        return (new LawWorld(scene, admitted, SimulationCadence.Hz120), collider);
    }

    // S17: a box resting on a slowly deflating gas body (its outlet opened by its first contact, conductance 2e-8, emptying over about
    // 290 s). While the gas body shrinks its radius changes every substep, and each change wakes it and the bodies touching it (seam 2,
    // ShapeChange), so the box follows the shrinking top: from the tick it lands until the body is empty its gap to the gas body stays
    // at most 1 mm (failure excluded: a sleeping island missing the change, the box hanging where the top was while the gap grows by
    // the radius change, which reaches 0.14 m). Precondition: over the first 10 s the box sinks below the 0.01 m/s sleep speed and its
    // speed grows by less than the 1e-5 m/s² growth bound, so without that wake its island would fall asleep within the 0.5 s window. At
    // the end, the body empty, the island sleeps.
    [Fact]
    public void ABoxFollowsADeflatingGasBodyThroughSleep()
    {
        var (world, gas, box, collider) = BoxOnDeflatingGasBody(2e-8f);
        var tps = world.TicksPerSecond;
        int? landed = null;
        var (worstGap, fastest, early, late) = (float.NegativeInfinity, 0f, 0f, 0f);
        var end = world.Step(330 * tps, (tick, state) =>
        {
            var radius = System.Buffers.Binary.BinaryPrimitives.ReadSingleLittleEndian(
                state.World.AsSpan(world.Scene.Layout.GetColliderOffset(collider) + PhysicsGpuAbi.ColliderRadiusOffset));
            var gap = state[box].Position.Y - .1f - (state[gas].Position.Y + radius);
            landed ??= gap <= 0f ? tick : null;
            if (landed is null || Assert.Single(PhysicsGpuAbi.ReadGas(state.World)).State.Phase == GasInventoryPhase.Empty) return;
            worstGap = MathF.Max(worstGap, gap);
            if (tick < landed + 10 * tps) fastest = MathF.Max(fastest, -state[box].Velocity.Y);
            if (tick == landed + tps) early = -state[box].Velocity.Y;
            if (tick == landed + 10 * tps) late = -state[box].Velocity.Y;
        }, edit: WiredOutlet.OpensOnBreak(world.Scene.GasStores[0].Id));
        Assert.True(fastest < .01f, $"precondition: the box sank at up to {fastest} m/s in the first 10 s");
        Assert.True((late - early) / 9f < 1e-5f, $"precondition: the box's sinking grew from {early} to {late} m/s over 9 s");
        Assert.Equal(GasInventoryPhase.Empty, Assert.Single(PhysicsGpuAbi.ReadGas(end.World)).State.Phase);
        Assert.True(worstGap <= .001f, $"the box hung {worstGap} m above the deflating gas body");
        Assert.True(end.Asleep(box), "the box on the emptied gas body ended awake");
    }

    /// <summary>A 1 kg box of side 0.2 m (wood) resting at <paramref name="x"/> m on the bench, with an electrical jet 1 m short of it
    /// along +x whose source is declared off; <paramref name="pulse"/> returns the inputs that switch it on (true) or off (false)
    /// through the source-enable run control. Also returns the static frame 1 m above the bench at x = 0.</summary>
    private static (LawScene Scene, GpuBodyId Box, GpuBodyId Frame, Func<bool, HeldControls> Pulse) BoxBesideJet(float x, float force)
    {
        var scene = new LawScene();
        var y = LawScene.BenchY + .1f + .001f;
        var box = scene.Box(new(x, y, 0f), new(.1f), 1f, LawMaterial.Domino);
        var nozzle = scene.StaticBox(new(x - 1f, y + .2f, 0f), new(.05f));
        var jet = scene.Source(nozzle, ElectricalEnable.Disabled, power: 10000f);
        scene.ElectricalAirflow(nozzle, jet, force, 12f, axis: Vector3.Normalize(new(1f, -.2f, 0f)));
        scene.AirflowTarget(box);
        var frame = scene.StaticBox(new(0f, LawScene.BenchY + 1.2f, 0f), new(.05f));
        return (scene, box, frame, on => new([(jet.Id, on ? ElectricalEnable.Enabled : ElectricalEnable.Disabled)],
            new Dictionary<SupplyNodeId, bool>()));
    }

    // S11: a contact-load sensor on a static plate (0.6 m square, Loaded from 0.5 kg) under a 1 kg box that falls asleep on it. While
    // the box sleeps the sensor's committed reading is the same every tick and equal to its last awake reading, 1 kg (the "last
    // committed load" contract: a sleeping island's contacts are not re-solved, so the reading must not drop to Empty for want of a
    // pressed contact). Boundary: woken by an electrical jet (12 N, switched on at 3 s through the source-enable run control) that
    // shoves it off the plate, the reading changes again. Failures excluded: a sleeping load read as Empty or flickering, and a reading
    // frozen past the wake.
    [Fact]
    public void ASleepingSensorReadsItsLastCommittedLoad()
    {
        var (scene, box, _, pulse) = BoxBesideJet(0f, 12f);
        var plate = scene.StaticBox(new(0f, LawScene.BenchY - .05f + .0005f, 0f), new(.3f, .05f, .3f), material: LawMaterial.Bench);
        scene.ContactLoad(plate, new(.3f, .05f, .3f), .5f);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        float? lastAwake = null;
        var asleepReadings = new List<float>();
        var afterWake = new List<float>();
        var wasAsleep = false;
        world.Step(5 * tps, (tick, state) =>
        {
            var mass = PhysicsGpuAbi.ReadContactLoadSensor(state.World, 0).MeasuredMass;
            if (state.Asleep(box)) { wasAsleep = true; asleepReadings.Add(mass); }
            else if (wasAsleep) afterWake.Add(mass);
            else lastAwake = mass;
        }, supplied: true, edit: (tick, source, inputs) => tick > 3 * tps ? world.Inputs(source, pulse(true)) : inputs);
        Assert.True(asleepReadings.Count > tps, $"precondition: the box slept for only {asleepReadings.Count} ticks before the jet");
        Assert.Equal(1f, lastAwake);
        Assert.All(asleepReadings, mass => Assert.Equal(lastAwake!.Value, mass));
        Assert.Contains(afterWake, mass => mass != lastAwake);
    }

    // S14: a residence sensor (a 2 m cube about a point 0.2 m above the bench, dwell 2 s) and a box that comes to rest and sleeps inside
    // it. From its entry the sensor keeps it occupied: never Outside again, with one entry (its start ordinal never changes), through
    // at least 5 s asleep and through a wake that leaves it inside (a 2-tick, 30 N jet pulse at 6 s shoves it a few centimetres along
    // the bench). Control: the same box resting 3 m away, outside the cube, never occupies it. Failures excluded: a sleeping body
    // dropped from a persistent link (an exit, or a second entry restarting its dwell), and a wake that re-enters it.
    [Theory]
    [InlineData(0f)]
    [InlineData(3f)]
    public void SensorOccupancySurvivesSleep(float x)
    {
        var (scene, box, frame, pulse) = BoxBesideJet(x, 30f);
        var sensor = scene.Residence(frame, box, new(0f, -1f, 0f));
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        var key = new CapturePairKey(sensor, box);
        uint? start = null;
        var (exits, entries, asleepInside, moved) = (0, 0, 0, 0f);
        var at = Vector3.Zero;
        world.Step(9 * tps, (tick, state) =>
        {
            var residence = state.Interactions.Capture(key).Residence;
            if (tick == 6 * tps) at = state[box].Position;
            if (tick > 6 * tps) moved = MathF.Max(moved, (state[box].Position - at).Length());
            if (residence.Phase == ResidencePhase.Outside) { exits += start is null ? 0 : 1; return; }
            if (start != residence.StartOrdinal) { entries++; start = residence.StartOrdinal; }
            if (state.Asleep(box) && tick < 6 * tps) asleepInside++;
        }, supplied: true, edit: (tick, source, inputs) => tick > 6 * tps && tick <= 6 * tps + 2 ? world.Inputs(source, pulse(true)) :
            tick > 6 * tps + 2 ? world.Inputs(source, pulse(false)) : inputs);
        if (x != 0f)
        {
            Assert.Equal(0, entries);
            return;
        }
        Assert.True(asleepInside >= 5 * tps, $"precondition: the box slept inside for only {asleepInside} ticks");
        Assert.True(moved > .01f, $"precondition: the jet moved the woken box only {moved} m");
        Assert.Equal(1, entries);
        Assert.Equal(0, exits);
    }

    // S7's load-change threshold (seam 2) through its test interface, L5's sleep rule on a built body table: no load L2S applies can
    // change on a sleeping body without another wake firing first (airflow wakes through the delivery comparison, an inventory fraction changes
    // mass and wakes through ShapeChange, gravity is constant and drag is zero at rest), so no Run reaches the threshold; run log E6
    // records the deviation from "every row through LawScene". S7's ball: 0.1 kg, r = 0.1 m (moments 0.4 g·m²), load scale
    // m·g_ref = 0.981 N and torque scale 0.0981 N·m, asleep with the net L2S load of its last awake substep recorded. Held against a
    // ceiling by a 2 N jet (net 1.019 N up; threshold 2⁻¹³ × 2.0 N = 0.244 mN): 0.1 mN more stays asleep, 4.9 mN wakes. A torque
    // couple (threshold 0.012 mN·m): 0.005 mN·m stays asleep, 0.49 mN·m wakes. Zero gravity (net 0; threshold 0.120 mN): 0.05 mN stays
    // asleep, 4.9 mN wakes. Each case is at least 2.4× from its threshold on both sides. Failures excluded: a sleeping body woken by
    // a load change at the f32 rounding of its own load (a jet-held sleeper never staying asleep), and a body left asleep under a
    // changed load past the threshold.
    [Theory]
    [InlineData(1.019f, .0001f, 0f, false)]
    [InlineData(1.019f, .0049f, 0f, true)]
    [InlineData(1.019f, 0f, .000005f, false)]
    [InlineData(1.019f, 0f, .00049f, true)]
    [InlineData(0f, .00005f, 0f, false)]
    [InlineData(0f, .0049f, 0f, true)]
    public void LoadChangesBeyondTheThresholdWakeAndSmallerOnesDoNot(float held, float extraForce, float extraTorque, bool wakes)
    {
        const float step = 1f / 480f, inverseMass = 10f, inverseMoment = 2500f;
        var table = new RowTable(); var bodies = new RowBodyTable();
        bodies.Add(1, inverseMass, Quaternion.Identity, new(inverseMoment), Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        bodies.SetSleep(0, true, 0, new(0f, held, 0f), Vector3.Zero, default, .981f, .0981f);
        int[] root = [0];
        bool[] awake = [false], quiet = [false], holding = [false];
        void Substep(Vector3 force, Vector3 torque)
        {
            bodies.Velocity[0] = force * inverseMass * step;
            bodies.Spin[0] = torque * inverseMoment * step;
            IslandSleep.Settle(table, bodies, root, step, awake, quiet, holding);
        }
        var load = new Vector3(0f, held, 0f);
        Substep(load, Vector3.Zero);
        Assert.True(bodies.Asleep[0], "precondition: the body woke under its recorded load");
        Substep(load + new Vector3(extraForce, 0f, 0f), new(0f, 0f, extraTorque));
        Assert.Equal(!wakes, bodies.Asleep[0]);
    }

    /// <summary>A physical release request on <paramref name="target"/>, as a contact activation delivers it.</summary>
    private static PhysicalRequestInput Release(PhysicalRequestTarget target, GpuBodyId frame) =>
        new(target, PhysicalRequestOperation.Release, new ActivationOccurrence(ActivationOccurrenceKind.Contact, new(1), new(1, 0f),
            new(new(1), frame, new(1), new(1, 0f), new(0f), ActivationCauseKind.Physical)));

    // S13 (seam 2, Removal): a sprung head (0.5 kg, 160 N/m, no gravity) wound 0.4 m in by a retention over 3 s, then held with every
    // source off, falls asleep within 2 s; a physical release request then wakes it on the tick it is admitted or the next, and the
    // spring drives it more than 10 mm back within 0.5 s. Control: with no request it stays asleep. Failure excluded: a released
    // coupling that leaves its sleeping head held where it was (predicted travel 0).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARetentionReleasedOnASleepingHeadWakesItAndItMoves(bool released)
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var head = scene.Box(new(0f, 5f, 0f), new(.1f), .5f, LawMaterial.Domino, gravity: 0f);
        var shaftBody = scene.Box(new(2f, 5f, 0f), new(.1f), .25f, LawMaterial.Domino, gravity: 0f);
        var slider = scene.Prismatic(frame, head, Identity, Identity, -.8f, 0f, 160f, 0f, ConnectedCollision.Disabled);
        var shaft = scene.Revolute(frame, shaftBody, new(new(2f, 0f, 0f), Quaternion.Identity), Identity, -MathF.PI, MathF.PI, 0f,
            travel: RevoluteTravel.Continuous);
        scene.RevoluteDrive(shaft, -2f, 20f, 2f);
        scene.Retain(frame, shaft, slider, .1f);
        var wind = scene.Admit();
        var charged = wind.Step(3 * wind.TicksPerSecond, supplied: true);
        var retention = Assert.Single(PhysicsGpuAbi.ReadRetentions(charged.World)).Id;
        var world = new LawWorld(wind.Scene, charged.World, SimulationCadence.Hz120);
        var tps = world.TicksPerSecond;
        var (asleepAtRelease, at, moved) = (false, 0f, 0f);
        int? firstAwake = null;
        world.Step(3 * tps, (tick, state) =>
        {
            if (tick == 2 * tps) (asleepAtRelease, at) = (state.Asleep(head), state[head].Position.Y);
            if (tick <= 2 * tps) return;
            if (firstAwake is null && !state.Asleep(head)) firstAwake = tick;
            if (tick <= 2 * tps + tps / 2) moved = MathF.Max(moved, state[head].Position.Y - at);
        }, edit: (tick, _, inputs) => released && tick == 2 * tps + 1
            ? inputs with { PhysicalRequests = [Release(PhysicalRequestTarget.ForRetention(retention), frame)] } : inputs);
        Assert.True(asleepAtRelease, "precondition: the held head was not asleep at 2 s");
        if (!released)
        {
            Assert.Null(firstAwake);
            return;
        }
        Assert.True(firstAwake <= 2 * tps + 2, $"the head first read awake at tick {firstAwake}; the release came at {2 * tps + 1}");
        Assert.True(moved > .01f, $"the released head moved {moved} m in 0.5 s");
    }

    // S13 (a finite-work request admitted onto an asleep body): a 1 kg payload (r = 0.35 m, no gravity) at rest in a finite-work
    // actuator's region (45 J store, 12 m/s target) is asleep at 1 s; a physical release request then fires the actuator, which wakes
    // the payload and launches it more than 10 mm within 0.5 s (the release alone gives it 3.75 m/s). Control: with no request it stays
    // asleep. Failure excluded: an admitted release that leaves its sleeping payload in place (predicted travel 0).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFiniteWorkReleaseOnASleepingPayloadWakesItAndLaunchesIt(bool released)
    {
        var scene = new LawScene(false);
        var centre = new Vector3(0f, 3f, 0f);
        var material = new LawMaterial(0f, 0f, 0f, 0f);
        var frame = scene.StaticBox(centre, new(.1f), material: material, colliderOffset: new(0f, -2f, 0f));
        var payload = scene.Sphere(centre, .35f, 1f, material, Vector3.Zero, Vector3.Zero, 0f, 0f);
        var actuator = scene.FiniteWork(frame, payload, 45f, 45f);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        var (asleepAtRelease, moved) = (false, 0f);
        int? firstAwake = null;
        world.Step(2 * tps, (tick, state) =>
        {
            if (tick == tps) asleepAtRelease = state.Asleep(payload);
            if (tick <= tps) return;
            if (firstAwake is null && !state.Asleep(payload)) firstAwake = tick;
            if (tick <= tps + tps / 2) moved = MathF.Max(moved, (state[payload].Position - centre).Length());
        }, edit: (tick, _, inputs) => released && tick == tps + 1
            ? inputs with { PhysicalRequests = [Release(PhysicalRequestTarget.ForActuator(actuator), frame)] } : inputs);
        Assert.True(asleepAtRelease, "precondition: the payload was not asleep at 1 s");
        if (!released)
        {
            Assert.Null(firstAwake);
            return;
        }
        Assert.True(firstAwake <= tps + 1, $"the payload first read awake at tick {firstAwake}; the release came at {tps + 1}");
        Assert.True(moved > .01f, $"the released payload moved {moved} m in 0.5 s");
    }

    /// <summary>The §5.3 sleep spin (rad/s), the spec's literal: a precondition bound, never an expected value.</summary>
    private const float IslandSleepSpin = .02f;

    // S4 control (test interface: the row-source intake, since no delivered source declares it): a Declared row with damping c = 0 and a
    // non-zero target v_T (stiffness 10, so its record still declares a row) holds nothing awake, and a resting body on it falls asleep
    // within the 0.5 s window plus the guard; with c = 0.2 the same row toward v_T keeps it awake for the whole 10 s guard. Failure
    // excluded: a spring-only row read as a target the island must keep chasing, so a body on a Declared row with no damper never sleeps.
    [Theory]
    [InlineData(0f, 10f, false)]
    [InlineData(.2f, 0f, true)]
    public void ADeclaredRowKeepsItsIslandAwakeOnlyWithADamper(float damping, float stiffness, bool held)
    {
        const float step = 1f / 480f;
        var table = new RowTable(); var bodies = new RowBodyTable();
        bodies.Add(1, 1f, Quaternion.Identity, new(10f), Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        RowSourceAssembly.Add(table, bodies, new RowSourceRecord(RowSourceStep.Airflow, 3, 0, 1, 1, Vector3.Zero, Vector3.UnitZ, 0,
            Vector3.Zero, Vector3.Zero, 0f, stiffness, damping, 4f, RowBoundKind.Fixed, float.NegativeInfinity, float.PositiveInfinity, 0f,
            BoxSide.Free), [], step);
        table.Sort();
        Assert.Equal(1, table.RowCount); // precondition: the record declares its row
        int[] root = [0];
        bool[] awake = [false], quiet = [false], holding = [false];
        int? firstAsleep = null;
        for (var substep = 0; substep < 10 * 480 && firstAsleep is null; substep++)
        {
            IslandSleep.Settle(table, bodies, root, step, awake, quiet, holding);
            IslandSleep.Observe(bodies, [Vector3.Zero], [Vector3.Zero], step);
            if (bodies.Asleep[0]) firstAsleep = substep;
        }
        if (held) Assert.Null(firstAsleep);
        else Assert.True(firstAsleep <= 480, $"the body on a spring-only row first slept at substep {firstAsleep}");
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

    // S9 and ENGINE-RESTING-ISLANDS E3b: a 0.2 m box sliding on a resting 1 m box, frictionless, above and below the 0.01 m/s that restarts
    // a rest window, keeps itself awake for 10 s and travels v·t ± 10 %. Failure excluded: a slow slide frozen by sleep (travel 4 to 6 mm
    // at 0.5 s).
    [Theory]
    [InlineData(.012f)]
    [InlineData(.008f)]
    public void ASlowSlideIsNeverFrozenBySleep(float speed)
    {
        var scene = new LawScene();
        var bottom = scene.Box(new(0f, LawScene.BenchY + .5f, 0f), new(.5f), 10f, Frictionless);
        var top = scene.Box(new(-.3f, LawScene.BenchY + 1.1f, 0f), new(.1f), 1f, Frictionless, velocity: new(speed, 0f, 0f));
        var world = scene.Admit();
        var watch = new SleepWatch(bottom, top);
        const float seconds = 10f;
        var start = world.Initial(top).Position.X;
        var end = world.Step((int)seconds * world.TicksPerSecond, watch.Observe);
        Assert.Empty(watch.FirstAsleep);
        Assert.InRange(end[top].Position.X - start, .9f * speed * seconds, 1.1f * speed * seconds);
    }

    // E3b's control: a free box drifting at 0.0002 m/s, 0.1 mm in a rest window, sleeps within the guard and holds still. Failure
    // excluded: a rest rule so strict that what nobody can see moving stays awake.
    [Fact]
    public void ADriftNobodyCanSeeSleeps()
    {
        var scene = new LawScene(false);
        var box = scene.Box(Vector3.Zero, new(.1f), 1f, Frictionless, velocity: new(.0002f, 0f, 0f), gravity: 0f);
        var world = scene.Admit();
        var watch = new SleepWatch(box);
        var end = world.Step(10 * world.TicksPerSecond, watch.Observe);
        Assert.True(end.Asleep(box), "the drifting box never fell asleep");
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
        var (scene, ball, _) = JetHeldBall();
        var world = scene.Admit();
        var watch = new SleepWatch(ball);
        var end = world.Step(10 * world.TicksPerSecond, watch.Observe);
        Assert.True(end.Asleep(ball), "the jet-held ball never fell asleep");
        Assert.Empty(watch.MovedAsleep);
    }

    /// <summary>S7's scene: a 0.1 kg ball (r = 0.1 m, friction 0.5, dead) pressed against a static ceiling by a 2 N upward jet paid from a
    /// full store, on a static frame 1 m below it.</summary>
    private static (LawScene Scene, GpuBodyId Ball, GpuBodyId Frame) JetHeldBall()
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0f, 4f, 0f), new(.1f));
        scene.StaticBox(new(0f, 5.2f, 0f), new(.5f, .1f, .5f));
        var ball = scene.Sphere(new(0f, 5f, 0f), .1f, .1f, new(0f, .1f, .5f, 0f), default, default, 0f, LawScene.Gravity);
        var store = scene.EnergyStore(frame, 14400f, 14400f);
        scene.Airflow(frame, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), 2f, 12f, axis: Vector3.UnitY);
        scene.AirflowTarget(ball);
        return (scene, ball, frame);
    }

    // The rest rule at the edge of the world (Physics Core §7, Position): a 1 kg ball that a steady load presses outwards against the edge,
    // 64 m up or down, moves nowhere, so it sleeps within the 5 s guard, whether the load is as strong as gravity or so light that f32
    // loses the substep's step out there. A fan beside it, as strong as that load and opened at 5 s, turns the whole load by 45°: the ball
    // wakes on the first tick and slides along the edge, which still holds it and fades its speed with τ = 0.5 s: in 1 s it goes
    // a·τ·(t − τ·(1 − e⁻²)) = 0.28·a, of which more than half is asked. Control: with the fan off it stays asleep.
    // Failure excluded: rest read from the velocity the solve gives a body and not from the movement it makes, so whatever has left the
    // machine under a load is worked on for ever.
    [Theory]
    [InlineData(64f, .5f, true)]
    [InlineData(64f, .5f, false)]
    [InlineData(64f, 1f, true)]
    [InlineData(64f, 9.81f, true)]
    [InlineData(64f, 9.81f, false)]
    [InlineData(-64f, .5f, true)]
    [InlineData(-64f, 9.81f, true)]
    public void ABodyPressedAgainstTheEdgeOfTheWorldSleepsUntilItsLoadTurns(float edge, float load, bool turns)
    {
        var outward = MathF.Sign(edge);
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(-1f, edge, 0f), new(.1f));
        var ball = scene.Sphere(new(0f, edge - .01f * outward, 0f), .1f, 1f, LawMaterial.Domino, default, default, 0f, load * outward);
        scene.ElectricalAirflow(frame, scene.LimitedSource(frame, 1000f, 200f), load, 12f);
        scene.AirflowTarget(ball);
        var (asleepAtOpen, firstAwake, end) = OpenSupplyOnSleeper(scene.Admit(), ball, 5, turns, 6);
        Assert.True(asleepAtOpen, "the ball pressed against the edge was awake at 5 s");
        if (!turns)
        {
            Assert.Null(firstAwake);
            return;
        }
        Assert.Equal(5 * PlayRun.Hz + 1, firstAwake);
        Assert.True(end[ball].Position.X > .14f * load, $"the ball slid {end[ball].Position.X} m in the second after its load turned");
    }

    // The other side of the same rule: a ball that stands on the edge and is drawn back into the world by 1e-3 m/s² is not at rest,
    // although f32 loses its first steps out there (0.9 s of them, longer than the window). In 5 s it never sleeps and covers more than
    // half of ½·a·t² = 12.5 mm. Failure excluded: a hold at the edge that counts an inward push as no movement, and so freezes the ball.
    [Theory]
    [InlineData(64f)]
    [InlineData(-64f)]
    public void ABodyDrawnBackFromTheEdgeOfTheWorldNeverSleeps(float edge)
    {
        const float pull = 1e-3f, seconds = 5f;
        var outward = MathF.Sign(edge);
        var scene = new LawScene(false);
        var ball = scene.Sphere(new(0f, edge, 0f), .1f, 1f, LawMaterial.Domino, default, default, 0f, -pull * outward);
        var slept = false;
        var end = scene.Admit().Step((int)(seconds * PlayRun.Hz), (_, state) => slept |= state.Asleep(ball));
        var way = (edge - end[ball].Position.Y) * outward;
        Assert.False(slept, "the ball drawn back from the edge fell asleep");
        Assert.True(way > .25f * pull * seconds * seconds, $"the ball moved {way} m into the world");
    }

    /// <summary>Runs <paramref name="world"/> for <paramref name="seconds"/> with its electrical sources held off, switched on through
    /// the source-enable run control after <paramref name="at"/> s when <paramref name="opens"/>, and returns whether
    /// <paramref name="body"/> read asleep at <paramref name="at"/> s, the first later tick at which it reads awake, and the end; each
    /// committed tick is also handed to <paramref name="observe"/>.</summary>
    private static (bool AsleepAtOpen, int? FirstAwake, LawState End) OpenSupplyOnSleeper(LawWorld world, GpuBodyId body, int at,
        bool opens, int seconds, Action<int, LawState>? observe = null)
    {
        var tick0 = at * world.TicksPerSecond;
        var asleepAtOpen = false;
        int? firstAwake = null;
        var end = world.Step(seconds * world.TicksPerSecond, (tick, state) =>
        {
            observe?.Invoke(tick, state);
            if (tick == tick0) asleepAtOpen = state.Asleep(body);
            if (tick > tick0 && firstAwake is null && !state.Asleep(body)) firstAwake = tick;
        }, edit: (tick, _, inputs) => opens && tick > tick0 ? world.Inputs(world.Admitted, world.Held(true)) : inputs);
        return (asleepAtOpen, firstAwake, end);
    }

    // The airflow delivery wake (final F1 ruling on D7, 20 December 2026; seam 2; Spec Change Log entry 9). A 0.35 kg ball floating free (zero
    // gravity, no drag), asleep, 1 m down the axis of an electrical fan whose supply opens at 1 s through the source-enable run control.
    // A 0.01 mN fan (2.9e-5 m/s², 40× below D7's 1.2e-3 m/s² floater threshold, three times a_q) wakes it on the first tick its load is
    // delivered and keeps it moving: a·t over the 2 s after, asserted above half. Boundary: the fan at 0 N, and at the smallest positive
    // authored force (float.Epsilon N, whose substep impulse rounds to zero in f32, so nothing is delivered and an awake ball would not
    // move either), leaves it asleep and still. Failures excluded: a sleeper left asleep under a load below D7's threshold, so a floater
    // never drifts in a fan at any drag (predicted speed 0 against 5.7e-5 m/s), and a wake on a source that delivers nothing.
    [Theory]
    [InlineData(1e-5f, true)]
    [InlineData(0f, false)]
    [InlineData(float.Epsilon, false)]
    public void ASleepingFloaterWakesWhenAFanStartsDeliveringToIt(float force, bool delivered)
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var ball = scene.Sphere(new(1f, 5f, 0f), .1f, .35f, LawMaterial.Domino, default, default, 0f, 0f);
        scene.ElectricalAirflow(frame, scene.LimitedSource(frame, 1000f, 10f), force, 12f);
        scene.AirflowTarget(ball);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        var (asleepAtOpen, firstAwake, end) = OpenSupplyOnSleeper(world, ball, 1, true, 3);
        Assert.True(asleepAtOpen, "precondition: the floater was not asleep when the fan started");
        if (!delivered)
        {
            Assert.Null(firstAwake);
            Assert.Equal(Vector3.Zero, end[ball].Velocity);
            return;
        }
        Assert.True(firstAwake <= tps + 1, $"the floater first read awake at tick {firstAwake}; the fan started at tick {tps + 1}");
        Assert.False(end.Asleep(ball), "the floater fell asleep again under an unbalanced load");
        Assert.True(end[ball].Velocity.X > .5f * force / .35f * 2f, $"the floater drifts at {end[ball].Velocity.X} m/s");
    }

    // S7 with the delivery wake: a second, 0.1 mN upward jet (electrical, its supply opened at 5 s by the source-enable run control;
    // under D7's threshold of 0.244 mN for this ball, so only the delivery comparison can wake it) starting on the jet-held ball, asleep, changes the
    // load delivered to it, so it wakes on the first tick that load is delivered, and, still balanced by the ceiling, falls asleep again
    // within the guard. Control: with the second jet's supply never opened, the unchanged
    // first jet keeps the ball asleep from 5 s to the end, 5 s. Failures excluded: a change in a sleeper's delivered load missed (asleep
    // through the second jet's start), and a spurious delivery wake from an unchanged source.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASecondJetStartingOnASleepingJetHeldBallWakesItAndAnUnchangedJetDoesNot(bool opens)
    {
        var (scene, ball, frame) = JetHeldBall();
        scene.ElectricalAirflow(frame, scene.LimitedSource(frame, 1000f, 10f), .0001f, 12f, axis: Vector3.UnitY);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        var (asleepAtOpen, firstAwake, end) = OpenSupplyOnSleeper(world, ball, 5, opens, 10);
        Assert.True(asleepAtOpen, "precondition: the jet-held ball was not asleep at 5 s");
        Assert.True(end.Asleep(ball), "the ball was awake at the end");
        if (!opens)
        {
            Assert.Null(firstAwake);
            return;
        }
        Assert.True(firstAwake <= 5 * tps + 1, $"the ball first read awake at tick {firstAwake}; the second jet started at {5 * tps + 1}");
    }
}
