using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ISLANDS-SLEEP review repair (coordinator rulings of 20 December 2026), read through Runs of the production engine:
/// D8's row rule wakes a sleeping island whose rows change, whatever changed them, and survives a discarded candidate; and a load
/// starting on the substep a body falls asleep, or on the next, is not absorbed into the load the sleeping body compares against.</summary>
public sealed class IslandSleepWakeRuleTests
{
    private static readonly ConstraintFrame Identity = new(Vector3.Zero, Quaternion.Identity);

    // D8 row rule, transmission case (blind F1): a 1 kg drum (0.2 m box) hinged 0.1 m from its centre, so gravity turns it with
    // 0.98 N·m, is clutched (ratio 1, closing in 0.05 s) to a rotor held by a supplied velocity drive at 0 rad/s (20 N·m), and the
    // island falls asleep. At 2 s the clutch's own source is switched off, so its supply opens: its ratio row leaves the table, the
    // drum wakes on that tick and swings down, more than 1 cm in 0.5 s (a free 0.1 m pendulum swings several centimetres; frozen, it moves 0). Control: the clutch stays
    // closed and the drum stays asleep, unmoved. Failure excluded: a clutch opening under a sleeping island that leaves its weight
    // frozen in the air.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AClutchOpeningUnderASleepingDrumWakesItAndItSwingsDown(bool opens)
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var drum = scene.Box(new(2f, 5f, 0f), new(.1f), 1f, LawMaterial.Domino);
        var drumHinge = scene.Revolute(frame, drum, new(new(1.9f, 0f, 0f), Quaternion.Identity), new(new(-.1f, 0f, 0f), Quaternion.Identity),
            -MathF.PI, MathF.PI, 0f, travel: RevoluteTravel.Continuous);
        var rotor = scene.Box(new(-2f, 5f, 0f), new(.1f), 1f, LawMaterial.Domino, gravity: 0f);
        var rotorHinge = scene.Revolute(frame, rotor, new(new(-2f, 0f, 0f), Quaternion.Identity), Identity, -MathF.PI, MathF.PI, 0f,
            travel: RevoluteTravel.Continuous);
        scene.RevoluteDrive(rotorHinge, 0f, 20f, 2f);
        // The clutch's housing carries its own source and consumer, apart from the frame whose source pays the rotor drive.
        var housing = scene.StaticBox(new(0f, 7f, 0f), new(.1f));
        var clutch = scene.Clutch(housing, new(rotorHinge), new(drumHinge), 1f, .05f);
        var coil = scene.Source(housing);
        scene.Consumer(housing, coil, SupplyConsumer.Transmission(clutch));
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        var openTick = 2 * tps + 1;
        var asleepAtOpen = false;
        int? firstAwake = null;
        var start = Vector3.Zero;
        var swing = 0f;
        var coilOff = new HeldControls([(coil.Id, ElectricalEnable.Disabled)], new Dictionary<SupplyNodeId, bool>());
        var end = world.Step(openTick + tps / 2, (tick, state) =>
        {
            if (tick == openTick - 1) (asleepAtOpen, start) = (state.Asleep(drum), state[drum].Position);
            if (tick >= openTick && firstAwake is null && !state.Asleep(drum)) firstAwake = tick;
            if (tick >= openTick) swing = MathF.Max(swing, Vector3.Distance(state[drum].Position, start));
        }, supplied: true, edit: (tick, source, inputs) => opens && tick >= openTick ? world.Inputs(source, coilOff) : inputs);
        Assert.True(asleepAtOpen, "precondition: the clutched drum was not asleep when the clutch opened");
        if (!opens)
        {
            Assert.Null(firstAwake);
            Assert.Equal(start, end[drum].Position);
            return;
        }
        Assert.Equal(openTick, firstAwake);
        Assert.True(swing > .01f, $"the drum swung {swing} m in 0.5 s after its clutch opened");
    }

    // D8 row rule across a discarded candidate (blind F2): a 1 kg slider (no gravity) on a prismatic joint with a Fixed drive 0.1 m away,
    // unsupplied, falls asleep; at 1 s its supply closes. One Run commits every tick; the other first advances the supply tick into a
    // candidate the device discards, then advances it again. Both wake and travel to the target: more than half the 0.1 m within 1 s
    // (a frozen lift travels 0), and their sliders end within the drive's 0.5 mm arrival bound of each other (a retry the discarded
    // attempt changed would end elsewhere, or not move). Failure excluded: a drive-state change whose wake is lost on retry.
    [Fact]
    public void ADriveSupplyClosingOnASleepingSliderWakesItTheSameWithOrWithoutADiscardedAttempt()
    {
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.2f));
        var slider = scene.Box(new(0f, 5f, 0f), new(.25f), 1f, LawMaterial.Domino, gravity: 0f);
        var joint = scene.Prismatic(frame, slider, ConstraintFrame.Identity, ConstraintFrame.Identity, -.2f, .2f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.Drive(joint, .1f, .5f, 4f, 20f, 20f);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        var startPosition = world.Initial(slider).Position;
        var plain = Run(discards: false);
        var retried = Run(discards: true);
        foreach (var (name, run) in new[] { ("plain", plain), ("retried", retried) })
        {
            Assert.True(run.AsleepAtSupply, $"precondition: the {name} Run's slider was not asleep when its supply closed");
            Assert.True(Vector3.Distance(run.End, startPosition) > .05f,
                $"the {name} Run's slider travelled {Vector3.Distance(run.End, startPosition)} m of 0.1 m");
        }
        Assert.True(Vector3.Distance(plain.End, retried.End) <= .0005f, $"retried slider at {retried.End}, plain at {plain.End}");

        (bool AsleepAtSupply, Vector3 End) Run(bool discards)
        {
            var engine = new WorkshopPhysicsEngine(world.Scene.DrivenSurfaces);
            var source = (byte[])world.Admitted.Clone();
            var candidate = new byte[source.Length];
            var scratch = new byte[source.Length];
            var interactions = world.InitialInteractions;
            var asleepAtSupply = false;
            for (var tick = 1; tick <= 2 * tps; tick++)
            {
                if (tick == tps + 1) asleepAtSupply = new LawState(world.Scene, source, interactions).Asleep(slider);
                var inputs = world.Inputs(source, tick > tps ? HeldControls.EverySourceOn(world.Scene) : world.Held(false));
                if (discards && tick == tps + 1)
                {
                    _ = engine.Advance(source, scratch, inputs, interactions);
                    engine.DiscardCarriedState();
                }
                interactions = engine.Advance(source, candidate, inputs, interactions);
                engine.KeepCarriedState();
                (source, candidate) = (candidate, source);
            }
            return (asleepAtSupply, LawState.Read(world.Scene, source, slider).Position);
        }
    }

    // Informed 3: a load starting on the substep a body falls asleep (the transition substep) or on the next one (its first substep
    // asleep) moves it. A 1 kg ball floats free (no gravity, no drag) 1 m down the axis of a store-paid jet, which the airflow-enable
    // input switches. Quiet from its first substep, the ball falls asleep at the end of its 240-substep window, on the last substep of
    // tick 60, so the jet switched on at tick 61 starts on its first substep asleep; with the jet on for tick 1 only (a start and a stop
    // that each restart its window), it falls asleep on the first substep of tick 62, so the jet switched on at tick 62 starts on the
    // transition substep. Both alignments are asserted on a control Run with no onset, read at L4 (the first substep assembled asleep),
    // and that control stays asleep to the end. Two jets: 0.01 N, past the load-change threshold (2⁻¹³ × 9.81 N = 1.2 mN), and
    // 0.03 mN, under it, which only the delivered-load comparison sees (3e-5 m/s², above a_q, so an awake ball keeps accelerating).
    // Either onset leaves the ball moving at more than half of F/m × the time since onset. Failure excluded: an onset recorded as the
    // sleeping body's reference load, so the ball stays asleep under a load that should push it.
    [Theory]
    [InlineData(.01f, true)]
    [InlineData(.01f, false)]
    [InlineData(3e-5f, true)]
    [InlineData(3e-5f, false)]
    public void ALoadStartingAsABodyFallsAsleepOrOnItsFirstSubstepAsleepMovesIt(float force, bool atTransition)
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var ball = scene.Sphere(new(1f, 5f, 0f), .1f, 1f, LawMaterial.Domino, default, default, 0f, 0f);
        var store = scene.EnergyStore(frame, 14400f, 14400f);
        scene.Airflow(frame, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), force, 12f);
        scene.AirflowTarget(ball);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        Assert.Equal(4, 480 / tps); // precondition: four substeps a tick, so tick k's first substep is substep 4(k − 1)
        var onsetTick = atTransition ? 62 : 61;
        var ticks = 4 * tps;

        var control = Run(onset: false);
        Assert.Equal(atTransition ? (62, 1) : (61, 0), control.FirstAssembledAsleep);
        Assert.True(control.End.Asleep(ball), "the control ball, with no onset, woke");
        Assert.Equal(Vector3.Zero, control.End[ball].Velocity);

        var run = Run(onset: true);
        var seconds = (ticks - onsetTick + 1) / (float)tps;
        Assert.False(run.End.Asleep(ball), "the ball slept under the jet that started on it");
        Assert.True(run.End[ball].Velocity.X > .5f * force * seconds,
            $"the ball moves at {run.End[ball].Velocity.X} m/s {seconds} s after a {force} N jet started on it");

        ((int Tick, int Substep)? FirstAssembledAsleep, LawState End) Run(bool onset)
        {
            var committed = 0;
            (int, int)? first = null;
            var end = world.Step(ticks, (tick, _) => committed = tick, prepare: engine => engine.RowAssembled = (substep, _, bodies) =>
            {
                if (first is null && bodies.Asleep[0]) first = (committed + 1, substep);
            }, edit: (tick, _, inputs) => inputs with
            {
                AirflowEnabled = [(atTransition && tick == 1) || (onset && tick >= onsetTick)],
            });
            return (first, end);
        }
    }
}
