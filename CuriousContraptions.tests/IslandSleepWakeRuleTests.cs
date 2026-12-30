using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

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
        var (world, drum, coilOff) = ClutchedDrum();
        var tps = world.TicksPerSecond;
        var openTick = 2 * tps + 1;
        var asleepAtOpen = false;
        int? firstAwake = null;
        var start = Vector3.Zero;
        var swing = 0f;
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

    // D8 row rule across a discarded candidate (informed re-review, Medium): the clutched drum above, asleep, has its clutch's supply
    // opened at 2 s. One Run commits every tick; the other first advances the opening tick into a candidate the device discards, then
    // advances it again. No row in the table holds its island awake on that tick (the rotor drive's target is 0 rad/s and the ratio
    // row has left), so the retried drum can wake only through the row watch's rollback to the committed record. Both drums wake on the
    // opening tick and swing more than 1 cm in 0.5 s (frozen, a drum moves 0), and the retried drum ends within 1 cm of the plain one
    // (a tenth of its 0.1 m half-size; a retry the discarded attempt changed swings on a different path). Failure excluded: a broken
    // Discard leaves the discarded attempt's rows recorded, so the retry sees no change and the drum stays frozen.
    [Fact]
    public void AClutchOpeningUnderASleepingDrumWakesItTheSameWithOrWithoutADiscardedAttempt()
    {
        var (world, drum, coilOff) = ClutchedDrum();
        var tps = world.TicksPerSecond;
        var openTick = 2 * tps + 1;
        var plain = Run(discards: false);
        var retried = Run(discards: true);
        foreach (var (name, run) in new[] { ("plain", plain), ("retried", retried) })
        {
            Assert.True(run.AsleepAtOpen, $"precondition: the {name} Run's drum was not asleep when its clutch opened");
            Assert.True(run.ReadRows > 0, $"precondition: the {name} Run read no rows on the opening tick");
            Assert.True(run.HeldRows == 0, $"precondition: the {name} Run had {run.HeldRows} rows holding an island awake on the opening tick");
            Assert.Equal(openTick, run.FirstAwake);
            Assert.True(run.Swing > .01f, $"the {name} Run's drum swung {run.Swing} m in 0.5 s after its clutch opened");
        }
        Assert.True(Vector3.Distance(plain.End, retried.End) <= .01f, $"retried drum at {retried.End}, plain at {plain.End}");

        (bool AsleepAtOpen, int ReadRows, int HeldRows, int? FirstAwake, float Swing, Vector3 End) Run(bool discards)
        {
            var engine = new WorkshopPhysicsEngine(world.Scene.DrivenSurfaces);
            var opening = false;
            var readRows = 0;
            var heldRows = 0;
            engine.RowAssembled = (_, table, _) =>
            {
                if (!opening) return;
                readRows += table.RowCount;
                foreach (var r in table.Rows)
                    if (table.HoldsAwake(r)) heldRows++;
            };
            var source = (byte[])world.Admitted.Clone();
            var candidate = new byte[source.Length];
            var scratch = new byte[source.Length];
            var interactions = world.InitialInteractions;
            var asleepAtOpen = false;
            int? firstAwake = null;
            var start = Vector3.Zero;
            var swing = 0f;
            for (var tick = 1; tick <= openTick + tps / 2; tick++)
            {
                if (tick == openTick)
                    (asleepAtOpen, start) = (new LawState(world.Scene, source, interactions).Asleep(drum), LawState.Read(world.Scene, source, drum).Position);
                opening = tick == openTick;
                var inputs = world.Inputs(source, tick >= openTick ? coilOff : HeldControls.None);
                if (discards && opening)
                {
                    _ = engine.Advance(source, scratch, inputs, interactions);
                    engine.DiscardCarriedState();
                }
                interactions = engine.Advance(source, candidate, inputs, interactions);
                engine.KeepCarriedState();
                (source, candidate) = (candidate, source);
                if (tick < openTick) continue;
                if (firstAwake is null && !new LawState(world.Scene, source, interactions).Asleep(drum)) firstAwake = tick;
                swing = MathF.Max(swing, Vector3.Distance(LawState.Read(world.Scene, source, drum).Position, start));
            }
            return (asleepAtOpen, readRows, heldRows, firstAwake, swing, LawState.Read(world.Scene, source, drum).Position);
        }
    }

    /// <summary>The clutched drum both clutch tests Run: the admitted world, the drum and the controls that switch the clutch's coil
    /// off. The clutch's housing carries its own source and consumer, apart from the frame whose source pays the rotor drive.</summary>
    private static (LawWorld World, GpuBodyId Drum, HeldControls CoilOff) ClutchedDrum()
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
        var housing = scene.StaticBox(new(0f, 7f, 0f), new(.1f));
        var clutch = scene.Clutch(housing, new(rotorHinge), new(drumHinge), 1f, .05f);
        var coil = scene.Source(housing);
        scene.Consumer(housing, coil, SupplyConsumer.Transmission(clutch));
        return (scene.Admit(), drum, new HeldControls([(coil.Id, ElectricalEnable.Disabled)], new Dictionary<SupplyNodeId, bool>()));
    }

    /// <summary>The jets of the onset test (N), the ball's fall before it stops (in 480ths of a second of travel) and the ticks between its
    /// falling asleep and the jet's start.</summary>
    public static TheoryData<float, float, int> Onsets
    {
        get
        {
            var rows = new TheoryData<float, float, int>();
            foreach (var force in new[] { .01f, 3e-5f })
                foreach (var fall in new[] { .5f, 1.5f, 2.5f, 3.5f })
                    foreach (var after in new[] { 0, 1 }) rows.Add(force, fall, after);
            return rows;
        }
    }

    // Informed 3: a load starting as a body falls asleep, or just after, moves it. A 1 kg ball (no gravity, no drag) 1 m down the axis of
    // a store-paid jet falls at 0.5 m/s onto a frictionless ledge and stops dead. A load can start only with a tick, so the ball's fall is
    // varied over the length of one tick: it falls asleep in every part of a tick, and the jet starts with the tick in which it does, or
    // with the next. That tick is read from a control Run in which the jet never starts and the ball sleeps to the end. Two jets: 0.01 N,
    // past the load-change threshold (2⁻¹³ × 9.81 N = 1.2 mN), and 0.03 mN, under it, which only the delivered-load comparison sees
    // (3e-5 m/s², above a_q, so an awake ball keeps accelerating). Every onset leaves the ball moving at more than half of F/m × the time
    // since. Failure excluded: an onset recorded as the sleeping body's reference load, so the ball stays asleep under a load that should
    // push it.
    [Theory]
    [MemberData(nameof(Onsets))]
    public void ALoadStartingAsABodyFallsAsleepOrJustAfterMovesIt(float force, float fall, int after)
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var dead = new LawMaterial(0f, .1f, 0f, 0f);
        const float speed = .5f;
        var ball = scene.Sphere(new(1f, 5f, 0f), .1f, 1f, dead, new(0f, -speed, 0f), default, 0f, 0f);
        scene.StaticBox(new(1f, 5f - .1f - fall * speed / 480f - .05f, 0f), new(.2f, .05f, .2f), material: dead);
        var store = scene.EnergyStore(frame, 14400f, 14400f);
        scene.Airflow(frame, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), force, 12f);
        scene.AirflowTarget(ball);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        var ticks = 4 * tps;

        var (asleep, control) = Run(onset: null);
        Assert.True(control.Asleep(ball), "the control ball, with no onset, did not sleep to the end");
        Assert.Equal(Vector3.Zero, control[ball].Velocity);

        var onset = asleep!.Value + after;
        var end = Run(onset).End;
        var seconds = (ticks - onset + 1) / (float)tps;
        Assert.False(end.Asleep(ball), "the ball slept under the jet that started on it");
        Assert.True(end[ball].Velocity.X > .5f * force * seconds,
            $"the ball moves at {end[ball].Velocity.X} m/s {seconds} s after a {force} N jet started on it");

        (int? FirstAsleep, LawState End) Run(int? onset)
        {
            int? first = null;
            var end = world.Step(ticks, (tick, state) => first ??= state.Asleep(ball) ? tick : null,
                edit: (tick, _, inputs) => inputs with { AirflowEnabled = [tick >= onset] });
            return (first, end);
        }
    }

    // D8 row rule, payable state, through the watch's defined interface (Spec Change Log entry 10): a store-paid row source (one
    // consumer on a 1 J store) is compared on three substeps. Its store holding 1 J, then 1 J again, names no body; then holding 0 J, below
    // its minimum payable work (2⁻¹⁸ J), it names its body, though the row's own values are unchanged. Control: the store falls to 0.5 J,
    // still payable, and names nothing, so the rule reads the payable test, not the balance, which follows other consumers' draws every
    // substep. Failure excluded: a row whose store another consumer emptied leaving its sleeping body frozen under the load it no longer
    // pays.
    [Theory]
    [InlineData(.5f, false)]
    [InlineData(0f, true)]
    public void ARowWhoseStoreStopsPassingThePayableTestNamesItsBodies(float balanceAfter, bool named)
    {
        const float step = 1f / 480f, capacity = 1f;
        var watch = new SleepRowWatch();
        var payers = new LedgerPayers();
        var table = new RowTable(); var bodies = new RowBodyTable();
        bool Substep(float balance)
        {
            table.Clear(); bodies.Clear();
            bodies.Add(1, 1f, Quaternion.Identity, new(10f), Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
            payers.Clear();
            payers.AddStore(balance, capacity);
            RowSourceAssembly.Add(table, bodies, new RowSourceRecord(RowSourceStep.Airflow, 3, 0, 1, 1, Vector3.Zero, Vector3.UnitZ, 0,
                Vector3.Zero, Vector3.Zero, 0f, 10f, .2f, 0f, RowBoundKind.BudgetResolved, 0f, 0f, 1f, BoxSide.Upper, 0, 1),
                [new(0, capacity)], step);
            table.Sort();
            Assert.Equal(1, table.RowCount); // precondition: the record declares its row
            watch.Compare(table, bodies, payers);
            return bodies.WakeRequested[0];
        }
        Substep(capacity); // a new watch reads every row as added
        Assert.False(Substep(capacity), "precondition: an unchanged, payable row named its body");
        Assert.Equal(named, Substep(balanceAfter));
    }

    // D8 row rule, payable state (coordinator ruling, 20 December 2026, Spec Change Log entry 10): a 1 kg arm (0.2 m box) hinged 0.1 m
    // from its centre, so gravity turns it with 0.98 N·m, is held level by a velocity drive at 0 rad/s (20 N·m) and falls asleep. One
    // source pays that drive and a second, which spins up a gravity-free 1 kg wheel at 0.2 N·m toward 20 rad/s and so keeps drawing
    // work. With a 0.05 J source the awake wheel drains it within the Run: the arm's drive is no longer paid (its lane fails the payable
    // test, and the empty source closes no route, so its row also leaves the table), so the arm wakes and falls,
    // its centre moving more than 5 cm of its 0.1 m swing radius (held, it moves 0). Control: a 1000 J source stays payable, and the arm
    // stays asleep and unmoved. Failure excluded: a load frozen in the air on a sleeping drive whose shared source another consumer
    // emptied.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASleepingHoldingDriveWhoseSharedSourceAnAwakeConsumerDrainsWakesAndItsLoadFalls(bool drains)
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var arm = scene.Box(new(2f, 5f, 0f), new(.1f), 1f, LawMaterial.Domino);
        var armHinge = scene.Revolute(frame, arm, new(new(1.9f, 0f, 0f), Quaternion.Identity), new(new(-.1f, 0f, 0f), Quaternion.Identity),
            -MathF.PI, MathF.PI, 0f, travel: RevoluteTravel.Continuous);
        scene.RevoluteDrive(armHinge, 0f, 20f, 2f);
        var wheel = scene.Box(new(-2f, 5f, 0f), new(.1f), 1f, LawMaterial.Domino, gravity: 0f);
        var wheelHinge = scene.Revolute(frame, wheel, new(new(-2f, 0f, 0f), Quaternion.Identity), Identity, -MathF.PI, MathF.PI, 0f,
            travel: RevoluteTravel.Continuous);
        scene.RevoluteDrive(wheelHinge, 20f, .2f, 20f);
        var battery = scene.Source(frame, capacity: drains ? .05f : 1000f);
        scene.Consumer(frame, battery, SupplyConsumer.Revolute(armHinge), SupplyConsumer.Revolute(wheelHinge));
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        int? asleepFrom = null, emptyAt = null, awakeAfterEmpty = null;
        var rest = Vector3.Zero;
        var end = world.Step(8 * tps, (tick, state) =>
        {
            var asleep = state.Asleep(arm);
            if (asleep && asleepFrom is null) (asleepFrom, rest) = (tick, state[arm].Position);
            if (emptyAt is null && !PhysicsGpuAbi.ReadElectrical(state.World)[0].Charged) emptyAt = tick;
            if (emptyAt is not null && awakeAfterEmpty is null && !asleep) awakeAfterEmpty = tick;
        }, supplied: true);
        var fell = Vector3.Distance(rest, end[arm].Position);
        Assert.True(asleepFrom is not null && (emptyAt is null || asleepFrom < emptyAt),
            $"precondition: the held arm fell asleep (tick {asleepFrom}) before its source emptied (tick {emptyAt})");
        if (!drains)
        {
            Assert.Null(emptyAt);
            Assert.True(end.Asleep(arm), "the arm on a payable source woke");
            Assert.Equal(rest, end[arm].Position);
            return;
        }
        Assert.True(emptyAt is not null, $"the source never emptied: {PhysicsGpuAbi.ReadElectrical(end.World)[0]}; wheel spin {end[wheel].Angular}; arm asleep from {asleepFrom}");
        Assert.NotNull(awakeAfterEmpty);
        Assert.True(fell > .05f, $"the arm moved {fell} m after its source emptied at tick {emptyAt} (awake at {awakeAfterEmpty})");
    }
}
