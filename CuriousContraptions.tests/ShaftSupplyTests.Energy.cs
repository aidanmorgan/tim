using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-SUPPLY-SHAFT-SOURCE SS14–SS21: a shaft source never creates energy and never strobes, on the shafts where a brake can
/// take no more than the shaft has: weak motors, light rotors, shared shafts, and shafts at the cut-in speed.</summary>
public sealed partial class ShaftSupplyTests
{
    /// <summary>Solver rounding on a sum of a thousand payments. The energy defects these tests exclude create 13 % or more.</summary>
    private const double Rounding = 1.001;

    public static TheoryData<SimulationCadence> Rates => [SimulationCadence.Hz60, SimulationCadence.Hz120, SimulationCadence.Hz240];

    /// <summary>A motor of <paramref name="torque"/> N·m on <paramref name="rig"/>'s own shaft, told to turn it at 6 rad/s and paid by a
    /// mains of its own.</summary>
    private static ElectricalSourceDeclaration MainsMotor(Rig rig, float torque)
    {
        rig.Scene.RevoluteDrive(rig.Shaft, 6f, torque, 8f);
        var wall = rig.Scene.StaticBox(new(6f, 0f, 0f), new(.1f));
        var mains = rig.Scene.UnlimitedSource(wall, 1000f);
        rig.Scene.Consumer(wall, mains, SupplyConsumer.Revolute(rig.Shaft));
        return mains;
    }

    private static ElectricalSourceRead Read(LawState state, ElectricalSourceDeclaration source)
    {
        var sources = PhysicsGpuAbi.ReadElectrical(state.World);
        return Enumerable.Range(0, sources.Count).Select(slot => sources[slot]).Single(read => read.Id == source.Id);
    }

    // SS14. Motors too weak to turn the shaft against the brake: a store gains no more than 0.8 of what the motor was paid, and once the
    // supply is on it stays on at one steady power (failures: a source paid for work its brake never did, which gained 1.1 to 12 times the
    // motor's work; a supply that switches on and off tick by tick, lighting a lamp every other tick). A stronger motor supplies more, and
    // the control, a 20 N·m motor, holds its 6 rad/s against the brake and supplies the most. 5 % is not a visible change of brightness.
    [Theory]
    [MemberData(nameof(Rates))]
    public void AWeakMotorGivesASteadySupplyWithinTheWorkItIsPaid(SimulationCadence cadence)
    {
        var weaker = 0f;
        foreach (var (torque, inertia) in new[] { (.1f, .01f), (1f, .05f), (2f, .01f), (5f, .05f), (20f, .05f) })
        {
            var rig = new Rig(inertia, 0f).Charging(1000f);
            var mains = MainsMotor(rig, torque);
            var world = rig.Scene.Admit(cadence);
            var (paid, on, late, least, most) = (0d, false, 0f, float.MaxValue, 0f);
            var end = world.Step(3 * world.TicksPerSecond, (tick, state) =>
            {
                paid += Read(state, mains).Debit.Value;
                var source = Read(state, rig.Source);
                Assert.True(source.Available || !on, $"{torque} N·m: the supply went off at tick {tick}");
                on = source.Available;
                if (tick <= 2 * world.TicksPerSecond) return;
                late += source.Debit.Value;
                (least, most) = (MathF.Min(least, source.Debit.Value), MathF.Max(most, source.Debit.Value));
            }, supplied: true);
            output.WriteLine($"{cadence} {torque} N·m on {inertia} kg·m²: gained {Stored(end):F3} J of {paid:F3} J paid, {late:F3} W in the third second");
            Assert.True(Stored(end) <= Efficiency * paid * Rounding, $"{torque} N·m: the store gained {Stored(end)} J from {paid} J of motor work");
            Assert.True(late > weaker, $"{torque} N·m supplies {late} W, no more than the weaker motor's {weaker} W");
            Assert.True(most - least <= .05f * most, $"{torque} N·m: the supply varies between {least} and {most} J a tick");
            weaker = late;
            if (torque == 20f) Assert.InRange(end[rig.Rotor].Angular.Z, 5.9f, 6.1f);
        }
    }

    // SS15. No perpetual motion: a store that runs a motor turning the generator that charges it only ever runs down, and the machine has
    // stopped within 30 s (failure: the 5 J store grew to 100 J in a minute). Control: the same motor on the mains is still turning its
    // shaft at the cut-in speed then, so it is the store running out that stops the machine.
    [Theory]
    [MemberData(nameof(Rates))]
    public void AStoreFeedingItsOwnGeneratorRunsDown(SimulationCadence cadence)
    {
        const float start = 5f;
        (float[] Stored, float Spin, float Delivered) Run(bool mains)
        {
            var rig = new Rig(.0225f, 0f, friction: .05f);
            var store = rig.Scene.EnergyStore(rig.Load, 1000f, start, 1000f);
            rig.Scene.StoreConsumer(rig.Load, rig.Source, store);
            if (mains) MainsMotor(rig, 1f);
            else
            {
                rig.Scene.RevoluteDrive(rig.Shaft, 6f, 1f, 8f);
                rig.Scene.ConsumerFedBy(rig.Scene.StaticBox(new(6f, 0f, 0f), new(.1f)), rig.Scene.StoreNode(rig.Load, store),
                    SupplyConsumer.Revolute(rig.Shaft));
            }
            var world = rig.Scene.Admit(cadence);
            var (seconds, delivered) = (new List<float> { start }, 0f);
            var end = world.Step(30 * world.TicksPerSecond, (tick, state) =>
            {
                delivered += Read(state, rig.Source).Debit.Value;
                if (tick % (5 * world.TicksPerSecond) == 0) seconds.Add(Stored(state));
            }, supplied: true);
            return ([.. seconds], end[rig.Rotor].Angular.Z, delivered);
        }

        var (loop, stopped, delivered) = Run(mains: false);
        output.WriteLine($"{cadence}: store {string.Join(", ", loop)} J, generator gave {delivered:F2} J");
        Assert.True(delivered > 1f, $"precondition: the generator charged the store ({delivered} J)");
        for (var i = 1; i < loop.Length; i++)
            Assert.True(loop[i] < loop[i - 1] || loop[i - 1] < .01f, $"the store rose from {loop[i - 1]} to {loop[i]} J");
        Assert.True(loop[^1] < .01f && MathF.Abs(stopped) < .01f, $"after 30 s the store holds {loop[^1]} J and the shaft turns at {stopped} rad/s");
        Assert.InRange(Run(mains: true).Spin, CutIn * .99f, CutIn * 1.01f);
    }

    // SS16. A flywheel left to itself gives a store at most 0.8 of the energy it loses, in either direction of spin, and is left turning at
    // the cut-in speed with the supply off for good (failures: a 0.125 J flywheel delivering 0.33 J; a brake that drags the shaft below
    // cut-in or reverses it; a lamp flickering on rounding while a heavy shaft coasts). Control: a flywheel of 1 kg·m² or more, whose brake
    // is never held to so little work, delivers the 0.8 it should, within 2 %.
    [Theory]
    [MemberData(nameof(Rates))]
    public void ALoneFlywheelGivesNoMoreThanItLosesAndCoastsAtCutIn(SimulationCadence cadence)
    {
        foreach (var (inertia, spin) in new[] { (.001f, 5f), (.01f, 5f), (.01f, -5f), (.01f, 20f), (.05f, -20f), (1f, 5f), (10f, 2f) })
        {
            var rig = new Rig(inertia, spin).Charging(100f);
            var world = rig.Scene.Admit(cadence);
            var (switches, was) = (0, false);
            var end = world.Step(2 * world.TicksPerSecond, (_, state) =>
            {
                if (Read(state).Available != was) switches++;
                was = Read(state).Available;
            }, supplied: true);
            var (gain, loss) = (Stored(end), rig.Loss(end));
            output.WriteLine($"{cadence} {inertia} kg·m² at {spin} rad/s: gain {gain:F4} J, loss {loss:F4} J");
            Assert.True(gain > 0f && gain <= Efficiency * loss * Rounding, $"{inertia} kg·m² at {spin} rad/s: {gain} J from a {loss} J loss");
            Assert.InRange(end[rig.Rotor].Angular.Z * MathF.Sign(spin), CutIn * .99f, CutIn * 1.01f);
            Assert.True(switches == 2 && !was, $"{inertia} kg·m² at {spin} rad/s: the supply switched {switches} times and ended {(was ? "on" : "off")}");
            if (inertia >= 1f) Assert.True(gain >= Efficiency * loss * .98, $"the heavy flywheel gave {gain} J of a {loss} J loss");
        }
    }

    // SS17. A drive that needs 54 W of a 60 W source holds its 6 rad/s at every simulation rate, as it does on a 60 W mains, the control
    // (failure: a source that ends each tick one substep's draw short of full, on which the drive ran at 4.0, 2.5 and 1.3 rad/s at 60, 120
    // and 240 Hz). The shaft that pays may be heavy or light (failure: a brake held at its full torque that reads as just below it, so the
    // substep's work is not paid: 4.97 rad/s on a 300 kg·m² shaft at 240 Hz; the drive has a tenth of its torque to spare, so each lost
    // payment shows tenfold). 2 % is not visibly off speed.
    [Theory]
    [MemberData(nameof(Rates))]
    public void ADriveNearTheRatingRunsAsItDoesOnTheMains(SimulationCadence cadence)
    {
        foreach (var (inertia, mains) in new[] { (1000f, true), (1000f, false), (300f, false), (100f, false), (30f, false), (10f, false) })
        {
            var rig = new Rig(inertia, 20f);
            var (frame, driven, joint) = Hinged(rig.Scene, new(0f, 5f, 0f), .5f, 9f);
            rig.Scene.RevoluteDrive(joint, 6f, 40f, 8f);
            rig.Scene.Consumer(frame, mains ? rig.Scene.UnlimitedSource(frame, Rating) : rig.Source, SupplyConsumer.Revolute(joint));
            var world = rig.Scene.Admit(cadence);
            var end = world.Step(3 * world.TicksPerSecond, supplied: true);
            output.WriteLine($"{cadence} {(mains ? "mains" : $"shaft of {inertia} kg·m²")}: {end[driven].Angular.Z:F3} rad/s");
            Assert.InRange(end[driven].Angular.Z, 6f * .98f, 6f * 1.02f);
        }
    }

    private static (GpuBodyId Frame, GpuBodyId Rotor, RevoluteConstraintId Joint) Hinged(LawScene scene, Vector3 at, float inertia, float friction)
    {
        var frame = scene.StaticBox(at, new(.1f));
        var rotor = scene.Sphere(at, .04f, 1f, new(0f, .1f, 0f, 0f), Vector3.Zero, Vector3.Zero, 0f, 0f);
        scene.DeclareMassFrame(rotor, new(inertia));
        return (frame, rotor, scene.Revolute(frame, rotor, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, friction,
            travel: RevoluteTravel.Continuous));
    }

    // SS18. Two generators on one light shaft share what it has: together they give their stores no more than 0.8 of its loss, and each
    // gives some (failure: each source paid as if the shaft were its own, up to twice its energy). Control: one of them alone gives more
    // than either does beside the other, and also no more than 0.8 of the loss.
    [Theory]
    [MemberData(nameof(Rates))]
    public void TwoSourcesOnOneShaftShareItsEnergy(SimulationCadence cadence)
    {
        (float First, float Second, double Loss) Run(bool both)
        {
            var rig = new Rig(.05f, 20f).Charging(100f);
            if (both)
            {
                var second = rig.Scene.ShaftSource(rig.Anchor, new(rig.Shaft, Torque, CutIn, Efficiency), Rating);
                var load = rig.Scene.StaticBox(new(5f, 0f, 0f), new(.1f));
                rig.Scene.StoreConsumer(load, second, rig.Scene.EnergyStore(load, 100f, 0f, 100f));
            }
            var world = rig.Scene.Admit(cadence);
            var end = world.Step(world.TicksPerSecond, supplied: true);
            var stores = PhysicsGpuAbi.ReadEnergyStores(end.World);
            return (stores[0].Energy.Value, both ? stores[1].Energy.Value : 0f, rig.Loss(end));
        }
        var (shared, alone) = (Run(true), Run(false));
        output.WriteLine($"{cadence}: {shared.First:F3} + {shared.Second:F3} J of {shared.Loss:F3} J; alone {alone.First:F3} J of {alone.Loss:F3} J");
        Assert.True(shared.First > 0f && shared.Second > 0f, $"a source gave nothing ({shared})");
        Assert.True(shared.First + shared.Second <= Efficiency * shared.Loss * Rounding, $"two sources gave more than the shaft lost: {shared}");
        Assert.True(alone.First > MathF.Max(shared.First, shared.Second) && alone.First <= Efficiency * alone.Loss * Rounding, $"alone: {alone}");
    }

    // SS19. A jet and a generator on one light shaft: what the store gained over 0.8, and the kinetic energy the jet gave a plate, come to
    // no more than the shaft lost (failure: either paid for work the shared shaft did not do). Controls: each alone does its own work.
    [Theory]
    [MemberData(nameof(Rates))]
    public void AJetAndASourceOnOneShaftShareItsEnergy(SimulationCadence cadence)
    {
        (double Stored, double Blown, double Loss) Run(bool charges, bool blows)
        {
            var rig = new Rig(.05f, 20f);
            if (charges) rig.Charging(100f);
            var alongX = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f);
            var half = new Vector3(.01f, .25f, .25f);
            var (guideAt, plateAt) = (new Vector3(0f, -3f, 0f), new Vector3(.51f, 0f, 0f));
            var guide = rig.Scene.StaticBox(guideAt, new(.1f));
            var plate = rig.Scene.Box(plateAt, half, 1f, new(0f, .1f, 0f, 0f), gravity: 0f);
            rig.Scene.Prismatic(guide, plate, new(plateAt - guideAt, alongX), new(Vector3.Zero, alongX), -2f, 2f, 0f, 0f, ConnectedCollision.Disabled);
            if (blows)
            {
                rig.Scene.ShapedShaftAirflow(rig.Anchor, rig.Shaft, 2f, 10f, Vector3.UnitX, reach: 1f, outletRadius: .05f, terminalRadius: .25f, flowSpeed: 5f,
                    maximumForce: 5f, maximumPower: 20f, rig.Scene.ColliderOf(rig.Rotor));
                rig.Scene.AirflowTarget(plate, new(new(-half.X, .05f, .05f), .25f), new(new(-half.X, .05f, -.05f), .25f),
                    new(new(-half.X, -.05f, .05f), .25f), new(new(-half.X, -.05f, -.05f), .25f));
            }
            var world = rig.Scene.Admit(cadence);
            var end = world.Step(world.TicksPerSecond / 5, supplied: true);
            return (charges ? Stored(end) : 0, .5 * end[plate].Velocity.LengthSquared(), rig.Loss(end));
        }
        var (both, source, jet) = (Run(true, true), Run(true, false), Run(false, true));
        output.WriteLine($"{cadence}: both {both}, source {source}, jet {jet}");
        Assert.True(source.Stored > .1 && source.Blown == 0 && jet.Blown > .01, $"precondition: each works alone ({source}, {jet})");
        Assert.True(both.Stored > .1 && both.Blown > .01, $"one of them stopped the other: {both}");
        foreach (var run in new[] { both, source, jet })
            Assert.True(run.Stored / Efficiency + run.Blown <= run.Loss * Rounding, $"more was delivered than the shaft lost: {run}");
    }

    // SS20. A generator whose shaft comes to rest falls asleep like any other part, supplying nothing; driven again it wakes and supplies
    // as it did (failures: a brake row holding a resting shaft awake; a source that stays dead after its shaft has slept). Control: while
    // its motor runs the shaft never sleeps.
    [Fact]
    public void AStoppedGeneratorSleepsAndSuppliesWhenDrivenAgain()
    {
        var rig = new Rig(.05f, 0f, friction: .05f).Charging(1000f);
        var mains = MainsMotor(rig, 5f);
        var world = rig.Scene.Admit();
        var (first, last, sleptAt) = (0f, 0f, (int?)null);
        world.Step(7 * 120, (tick, state) =>
        {
            var source = Read(state, rig.Source);
            if (tick <= 120)
            {
                first += source.Debit.Value;
                Assert.False(state.Asleep(rig.Rotor), $"tick {tick}: the driven shaft fell asleep");
            }
            else if (tick <= 6 * 120)
            {
                if (state.Asleep(rig.Rotor)) sleptAt ??= tick;
                else Assert.True(sleptAt is null, $"tick {tick}: the resting shaft woke by itself");
                if (sleptAt is not null) Assert.False(source.Available, $"tick {tick}: a sleeping shaft supplies");
            }
            else last += source.Debit.Value;
        }, edit: (tick, committed, _) => world.Inputs(committed,
            HeldControls.None with { Sources = [(mains.Id, tick is <= 120 or > 6 * 120 ? ElectricalEnable.Enabled : ElectricalEnable.Disabled)] }));
        output.WriteLine($"supplied {first:F3} J, slept at tick {sleptAt}, then supplied {last:F3} J");
        Assert.NotNull(sleptAt);
        Assert.True(first > 1f, $"precondition: the driven generator supplied {first} J");
        Assert.InRange(last, first * .95f, first * 1.05f);
    }

    // SS21. The committed reads refuse a shaft source whose books do not balance, each beside the same read admitted: a debit above the
    // work it had collected, more collected than its power limit over a tick, and collected work on a source no shaft pays (failure: a
    // corrupted commit that creates energy passing as a tick).
    [Fact]
    public void AReadThatOverdrawsOrOverfillsTheCollectedWorkIsRefused()
    {
        PhysicsReadValidation.ValidateElectricalBudget(.25f, 1, default, .5f, ElectricalSourcePayment.Shaft, .25f);
        Assert.Throws<ArgumentException>(() =>
            PhysicsReadValidation.ValidateElectricalBudget(.3f, 1, default, .5f, ElectricalSourcePayment.Shaft, .25f));

        static ElectricalSourceRead Row(ElectricalSourcePayment payment) => new(new(1), new(2), default, new(0f), ElectricalEnable.Enabled, 0,
            new(0f), payment) { ShaftCollected = new(.25f) };
        Row(ElectricalSourcePayment.Shaft).Validate();
        Assert.Throws<ArgumentException>(() => Row(ElectricalSourcePayment.Unlimited).Validate());
        Assert.Throws<ArgumentException>(() => Row(ElectricalSourcePayment.Store).Validate());

        var rig = new Rig(100f, 20f);
        var world = rig.Scene.Admit();
        var end = world.Step(1, supplied: true);
        var candidate = (byte[])end.World.Clone();
        void Check() => PhysicsGpuAbi.ValidateCandidate(candidate, world.Admitted, new(1), end.Interactions, PhysicsInteractionSnapshot.Empty);
        Check();
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(candidate.AsSpan(
            world.Scene.Layout.GetElectricalSourceOffset(rig.Source.Id) + PhysicsGpuAbi.ElectricalSourceShaftCollectedOffset), Rating / 120f * 1.1f);
        Assert.Throws<ArgumentException>(Check);
    }
}
