using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-SUPPLY-DEMAND G2: EL-199 B1–B3 (the Battery pays the Motor's committed drive work, a stalled Motor draws only its
/// stall charge, a depleted Battery stops the Motor) and, nested, EL-196 B5–B7 (<see cref="BatteryDriveDemandTests"/>), each through
/// the delivered Motor, Battery and Weight packages on the production device.</summary>
public sealed partial class MotorTests
{
    /// <summary>The Battery's committed source read: its balance and this tick's debit.</summary>
    private static ElectricalSourceRead BatteryRead(WorkshopIntegrationHarness harness) =>
        PhysicsGpuAbi.ReadElectrical(harness.Device.CommittedWorld.ToArray())[0];

    /// <summary>The drive ledger's allowance (J) over <paramref name="seconds"/> for drives of <paramref name="torque"/> N·m: each
    /// substep's charge within |λ|·ε_v ≤ τ_d·h·10⁻⁴ is not debited (Multi-Domain §1, drive ledger), so the debit may fall short of the
    /// committed work by at most τ_d·ε_v·t.</summary>
    private static float LedgerAllowance(float torque, float seconds) => torque * 1e-4f * seconds;

    // EL-199 B1. The Motor at 1 rad/s turns its rope-hung 1 kg rim load from a default Battery for 5 s, lifting it and then letting
    // it back down past the top. The Battery's summed tick debits equal the drive's committed positive work: never above it (beyond
    // the f32 rounding of a sum of 600 tick debits, 10⁻⁵ of it) and below it by no more than the ledger allowance, τ_d·ε_v·5 s =
    // 0.01 J (failures: unpaid output, a debit short of the work; or the request, the grant, billed instead of the work, about 3 J a
    // second). Controls: the Battery unwired is debited exactly 0 on every tick; the Motor unloaded at 6 rad/s is debited, over the
    // 4.5 s after its spin-up, its bearing loss 0.05 N·m × the travelled angle (about 1.35 J) within the energy slack, 0.012 J
    // (failure: the 120 W grant billed, 540 J).
    [Fact]
    public async Task TheBatteryPaysExactlyTheMotorsCommittedDriveWork()
    {
        const float speed = 1f;
        var motor = MotorPart(speed: speed);
        var (construction, weight) = Hung(motor, supplied: true);
        var (harness, probe) = await Start(construction, motor.Id, fixture: HangSpan(construction, motor.Id, weight.Id));
        await using (harness)
        {
            var debited = 0f;
            for (var i = 0; i < 5 * TicksPerSecond; i++)
            {
                await probe.Advance(1);
                debited += BatteryRead(harness).Debit.Value;
            }
            var work = probe.Ticks[^1].State.Work;
            Assert.True(work > 1f, $"precondition: the loaded drive did only {work} J in 5 s");
            Assert.True(debited <= work * (1f + 1e-5f) && work - debited <= LedgerAllowance(DefaultTorque, 5f),
                $"the Battery was debited {debited} J for {work} J of committed drive work");
        }

        var (unwired, unwiredWeight) = Hung(MotorPart(speed: speed), supplied: false);
        var (idle, idleProbe) = await Start(unwired, motor.Id, fixture: HangSpan(unwired, motor.Id, unwiredWeight.Id));
        await using (idle)
            for (var i = 0; i < TicksPerSecond; i++)
            {
                await idleProbe.Advance(1);
                Assert.Equal(0f, BatteryRead(idle).Debit.Value);
            }

        var free = MotorPart();
        var (spinning, spinProbe) = await Start(Supplied(free), free.Id);
        await using (spinning)
        {
            await spinProbe.Advance(TicksPerSecond / 2);
            var from = spinProbe.Ticks[^1].State.Travel;
            var bearing = 0f;
            for (var i = 0; i < 9 * TicksPerSecond / 2; i++)
            {
                await spinProbe.Advance(1);
                bearing += BatteryRead(spinning).Debit.Value;
            }
            var loss = FrictionTorque * (spinProbe.Ticks[^1].State.Travel - from);
            Assert.True(MathF.Abs(bearing - loss) <= EnergySlack(DefaultSpeed),
                $"at speed the unloaded Motor's Battery was debited {bearing} J for {loss} J of bearing loss");
        }
    }

    // EL-199 B2. The Motor's hinge declared Limited to [−0.5, 0] rad, so the authored start is its upper stop and the 6 rad/s target
    // drives into it: on every tick of 5.25 s the travel stays within 0.01 rad, and over the 5 s from 0.25 s the committed drive work
    // grows by under 6 J, max(1 % of 20 N·m × 6 rad/s × 5 s, 20 N·m × 0.01 rad) (the stalled-work tolerance), with the Battery
    // debited no more than that growth (failure: a stalled Motor drawing stall power, 120 W, 600 J over the window). B1 is the moving
    // control.
    [Fact]
    public async Task AStalledMotorDrawsOnlyItsStallCharge()
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        var entry = TestBundle.Entry(Motor);
        var hinge = entry.Mechanical!.Hinges[0];
        entry = entry with { Mechanical = entry.Mechanical with { Hinges =
            [hinge with { Travel = RevoluteTravel.Limited, LowerLimit = -.5f, UpperLimit = 0f }] } };
        using var declared = DeclaredPhysics.Scoped([entry]);
        var motor = MotorPart();
        var construction = Supplied(motor);
        await harness.Require(WorkshopCommandKind.Construct, construction);
        await harness.Run();
        var probe = new Probe(harness, motor.Id, Rotor(construction, motor.Id), Vector3.UnitZ);
        probe.Initial = probe.Observe();
        await probe.Advance(TicksPerSecond / 4);
        var from = probe.Ticks[^1].State.Work;
        var debited = 0f;
        for (var i = 0; i < 5 * TicksPerSecond; i++)
        {
            await probe.Advance(1);
            debited += BatteryRead(harness).Debit.Value;
        }
        Assert.All(probe.Ticks, tick => Assert.True(tick.State.Supplied && MathF.Abs(tick.State.Travel) <= .01f,
            $"tick {tick.Index}: supplied {tick.State.Supplied}, travel {tick.State.Travel:E2} rad"));
        var grown = probe.Ticks[^1].State.Work - from;
        Assert.True(grown < 6f, $"the stalled drive's work grew {grown} J over 5 s");
        Assert.True(debited <= grown * (1f + 1e-5f) + 1e-6f, $"the Battery was debited {debited} J for {grown} J of stalled work");
    }

    // EL-199 B3. A Battery holding 1 J (capacity 60 J, charge 1/60) powers the unloaded Motor: the spin-up's 0.405 J and the 0.3 W
    // bearing loss spend it within the 10 s stall guard. From the tick the drive reads unsupplied it stays unsupplied, the lamp
    // returns to slate, and the rotor spins down under its bearing friction (2.22 rad/s²) to rest within 3.5 s (from 6 rad/s it needs
    // 2.7 s), never gaining speed beyond one tick's rounding; the Battery's summed debits never exceed its 1 J (failures: a drive kept
    // on an empty Battery, which holds 6 rad/s; the emptying tick paying more than remained). Control: the full default Battery keeps
    // the rotor at speed and supplied over the same span.
    [Fact]
    public async Task ADepletedBatteryStopsDrivingAndTheRotorSpinsDown()
    {
        var motor = MotorPart();
        var (harness, probe) = await Start(Supplied(motor, capacity: 60f, initialCharge: 1f / 60f), motor.Id);
        await using (harness)
        {
            var initial = BatteryRead(harness).Balance.Available;
            var debited = 0f;
            int? lost = null;
            for (var i = 0; i < 10 * TicksPerSecond && lost is null; i++)
            {
                var tick = (await probe.Advance(1))[0];
                debited += BatteryRead(harness).Debit.Value;
                if (!tick.State.Supplied) lost = probe.Ticks.Count - 1;
            }
            Assert.True(lost is not null, "the 1 J Battery still supplied the Motor after 10 s");
            var after = await probe.Advance(7 * TicksPerSecond / 2);
            Assert.All(after, tick => Assert.False(tick.State.Supplied, $"tick {tick.Index}: the drive is supplied again"));
            Assert.All(after.Zip(after.Skip(1)), pair => Assert.True(pair.Second.Spin <= pair.First.Spin + RestSpin,
                $"tick {pair.Second.Index}: the unsupplied rotor sped up from {pair.First.Spin} to {pair.Second.Spin} rad/s"));
            Assert.True(MathF.Abs(after[^1].Spin) < RestSpin, $"3.5 s after the loss the rotor spins at {after[^1].Spin} rad/s");
            AssertColour(Slate, after[^1].Lamp, "after the Battery emptied");
            Assert.True(debited <= initial, $"the Battery paid {debited} J from {initial} J");
        }

        var control = MotorPart();
        var (full, fullProbe) = await Start(Supplied(control), control.Id);
        await using (full)
        {
            var ticks = await fullProbe.Advance(5 * TicksPerSecond);
            Assert.True(ticks[^1].State.Supplied && MathF.Abs(ticks[^1].Spin - DefaultSpeed) <= SpeedAllowance(DefaultSpeed),
                $"control: on a full Battery the rotor spins at {ticks[^1].Spin} rad/s, supplied {ticks[^1].State.Supplied}");
        }
    }

    // D4 through the device. The Battery's Source declared Unlimited (its power limit and enable kept, no store parameters) powers the
    // unloaded Motor for 2 s through the production device, whose candidate check and advanced-read check run on every tick: every
    // tick is applied and reads supplied, the source pays the drive (its summed debit is positive) and its balance stays exactly 0,
    // and the rotor reaches its 6 rad/s target (failures: the checks refusing a source that holds no balance because its balance did
    // not fall by its debit, faulting the Run on its first paying tick; an Unlimited source given a balance its payments spend).
    [Fact]
    public async Task AnUnlimitedSourcePaysTheMotorOnEveryCheckedTickAndKeepsItsBalance()
    {
        var battery = TestBundle.Entry(new PartId("battery"));
        var graph = battery.Electrical!.SupplyGraph;
        var unlimited = battery with
        {
            Electrical = battery.Electrical with
            {
                SupplyGraph = graph with
                {
                    Nodes = [.. graph.Nodes.Select(node => node is SupplySourceDescriptor source
                        ? source with { Payment = new SupplySourceUnlimitedDescriptor(source.Payment.PowerLimit, source.Payment.Enable) }
                        : node)]
                }
            }
        };
        // The harness installs the shipped bundle when it initializes, so the scoped declaration follows it.
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        using var declared = DeclaredPhysics.Scoped([unlimited]);
        var motor = MotorPart();
        var construction = Supplied(motor);
        await harness.Require(WorkshopCommandKind.Construct, construction);
        await harness.Run();
        var probe = new Probe(harness, motor.Id, Rotor(construction, motor.Id), Vector3.UnitZ);
        probe.Initial = probe.Observe();
        Assert.Equal(ElectricalSourcePayment.Unlimited, BatteryRead(harness).Payment); // setup precondition
        var debited = 0f;
        for (var i = 0; i < 2 * TicksPerSecond; i++)
        {
            var tick = (await probe.Advance(1))[0];
            var source = BatteryRead(harness);
            Assert.True(tick.State.Supplied, $"tick {tick.Index}: the drive on the Unlimited source reads unsupplied");
            Assert.Equal(new FiniteEnergyBalance(0f, 0f), source.Balance);
            debited += source.Debit.Value;
        }
        Assert.True(debited > 0f, "the Unlimited source paid nothing for 2 s of drive");
        Assert.True(MathF.Abs(probe.Ticks[^1].Spin - DefaultSpeed) <= SpeedAllowance(DefaultSpeed),
            $"on the Unlimited source the rotor spins at {probe.Ticks[^1].Spin} rad/s");
    }

    // D1 after admission. The device's committed inputs after Admit, before the first tick, answer Supplied for every drive slot, and
    // each answer is false: admission closes no route and pays from no store (failure: the admitted inputs left without one store
    // entry per drive slot, so reading a slot's supply after Admit throws instead of answering). Control: the first tick's committed
    // inputs read the wired Motor's slot supplied.
    [Fact]
    public async Task AfterAdmissionEveryDriveSlotAnswersUnsupplied()
    {
        var motor = MotorPart();
        await using var harness = await WorkshopIntegrationHarness.Running(Supplied(motor));
        Assert.Equal(0UL, harness.Committed.Tick.Value); // setup precondition: nothing has advanced past admission
        var admitted = harness.Device.CommittedInputs;
        Assert.NotEmpty(admitted.DriveSources); // setup precondition: the scene has drive slots
        Assert.All(Enumerable.Range(0, admitted.DriveSources.Length), slot =>
            Assert.False(admitted.Supplied(slot), $"slot {slot} reads supplied on the admitted world"));
        Assert.Equal(harness.Simulation.Scene.Physics.Electrical.StandingDraws.Length, admitted.StandingDrawRoutes.Length);
        Assert.DoesNotContain(true, admitted.StandingDrawRoutes);

        Assert.Equal(WorkshopCommandOutcome.Applied, (await harness.AdvanceOne()).Outcome);
        var driven = harness.Device.CommittedInputs;
        Assert.Contains(Enumerable.Range(0, driven.DriveSources.Length), driven.Supplied);
    }

    /// <summary>EL-196's closure rows B5–B7 (CAT-005 §5): a Battery whose store the Motor spends, through the delivered packages.</summary>
    public sealed class BatteryDriveDemandTests
    {
        /// <summary>The red channel of the Battery's lowest gauge mark (Mark_0, its first binding): gold while lit, slate once out.</summary>
        private const int MarkRed = 0;

        // B5. The rope-hung 1 kg load of the lift case on a Battery of 60 J charged to a quarter (15 J), the Motor at its default
        // 6 rad/s: within the 10 s stall guard the drive loses supply, then stays unsupplied for 2 s more; the load rose (above 5 cm
        // while supplied, the rim reaching 0.3 m) and stopped rising: the coasting rotor carries it on for a while, but over the last
        // second it stays below the highest point it reached in the first second after the loss (unsupplied, its 2.94 N·m beats the
        // 0.05 N·m bearing friction, so it swings back down), and the drive's committed work stays exactly at its value on the loss
        // tick; the store fails the payable test; the gauge's lowest mark, gold at Run start, reads slate (failures: a drive
        // restarting, read supplied again, charged more work or lifting the load past its coast; a lit mark on an empty Battery).
        // Control: on 3600 J the same machine is still supplied at the end of the window.
        [Fact]
        public async Task ASmallBatterySpentByItsMotorStopsItAndNeverRestartsIt()
        {
            var motor = MotorPart();
            var (construction, weight) = Hung(motor, supplied: true, capacity: 60f, initialCharge: .25f);
            var (harness, probe) = await Start(construction, motor.Id, fixture: HangSpan(construction, motor.Id, weight.Id));
            await using (harness)
            {
                var start = WeightState(harness.Committed, weight.Id).Position.Y;
                Assert.True(MathF.Abs(probe.ChannelOf(new(2), MarkRed) - Gold.X) <= ColourStep, "precondition: the lowest gauge mark is not lit at Run start");
                var highest = float.NegativeInfinity;
                (int? lost, var atLoss) = (null, 0f);
                for (var i = 0; i < 10 * TicksPerSecond && lost is null; i++)
                {
                    var tick = (await probe.Advance(1))[0];
                    if (tick.State.Supplied) highest = MathF.Max(highest, WeightState(harness.Committed, weight.Id).Position.Y - start);
                    else (lost, atLoss) = (tick.Index, tick.State.Work);
                }
                Assert.True(lost is not null, "the 15 J Battery still supplied the lifting Motor after 10 s");
                Assert.True(highest > .05f, $"the load rose only {highest} m while supplied");
                var coast = float.NegativeInfinity;
                for (var i = 0; i < 2 * TicksPerSecond; i++)
                {
                    var tick = (await probe.Advance(1))[0];
                    Assert.False(tick.State.Supplied, $"tick {tick.Index}: the Motor is supplied again after losing supply on tick {lost}");
                    Assert.Equal(atLoss, tick.State.Work);
                    var rise = WeightState(harness.Committed, weight.Id).Position.Y - start;
                    if (i < TicksPerSecond) coast = MathF.Max(coast, rise);
                    else Assert.True(rise <= coast, $"tick {tick.Index}: the load is {rise} m up, above its coasting peak {coast} m");
                }
                var battery = BatteryRead(harness);
                Assert.False(StorePayable.Payable(battery.Balance.Available, battery.Capacity.Value), $"the Battery still pays with {battery.Balance.Available} J");
                Assert.True(MathF.Abs(probe.ChannelOf(new(2), MarkRed) - Slate.X) <= ColourStep, "the lowest gauge mark is still lit");
            }

            var control = MotorPart();
            var (charged, chargedWeight) = Hung(control, supplied: true);
            var (full, fullProbe) = await Start(charged, control.Id, fixture: HangSpan(charged, control.Id, chargedWeight.Id));
            await using (full)
            {
                var ticks = await fullProbe.Advance(3 * TicksPerSecond);
                Assert.True(ticks[^1].State.Supplied, "control: on 3600 J the Motor lost supply");
            }
        }

        // B6. A Battery with initial charge 0: over 1 s the Motor is never supplied, its rotor stays at rest and the Battery holds 0 J
        // (failure: an empty store operating a motor). Control: the charged Battery turns it to its 6 rad/s.
        [Theory]
        [InlineData(0f)]
        [InlineData(1f)]
        public async Task AnEmptyBatteryNeverOperatesAMotor(float charge)
        {
            var motor = MotorPart();
            var (harness, probe) = await Start(Supplied(motor, initialCharge: charge), motor.Id);
            await using var _ = harness;
            var ticks = await probe.Advance(TicksPerSecond);
            if (charge > 0f)
            {
                Assert.True(MathF.Abs(ticks[^1].Spin - DefaultSpeed) <= SpeedAllowance(DefaultSpeed), $"control: the rotor spins at {ticks[^1].Spin} rad/s");
                return;
            }
            Assert.All(ticks, tick => Assert.True(!tick.State.Supplied && MathF.Abs(tick.Spin) < RestSpin,
                $"tick {tick.Index}: supplied {tick.State.Supplied}, spin {tick.Spin} rad/s"));
            Assert.Equal(0f, BatteryRead(harness).Balance.Available);
        }

        /// <summary>B7's machine: <paramref name="motors"/> default Motors (ids 1 and 4, 2 m apart) on one default Battery (id 2), each
        /// with a default 4 kg Weight (ids 3 and 5) hung 1.5 m below its rim on a rope. Returns the construction, the Motors and the
        /// Weights.</summary>
        private static (WorkshopConstruction Construction, GpuBodyId[] Motors, GpuBodyId[] Weights) Shared(int motors)
        {
            const float mass = 4f;
            var tie = new Vector3(0f, .5771f * (.136734f * mass + .453070f), 0f);
            var battery = PlacedParts.Battery(new(2), 3, 4, 0);
            var instances = new List<IWorkshopInstance> { battery };
            var connections = new List<WorkshopConnection>();
            var (motorIds, weightIds) = (new GpuBodyId[motors], new GpuBodyId[motors]);
            for (var m = 0; m < motors; m++)
            {
                var at = MotorAt + new Vector3(-2f * m, 0f, 0f);
                var motor = WorkshopInput.Generic(RuntimeTestServices.Bundle, Motor, new(m == 0 ? 1UL : 4UL), at.X, at.Y, at.Z, 0, 0, 0, 1,
                    new([new(new("speed"), DefaultSpeed), new(new("torque"), DefaultTorque)]));
                var origin = at + RotorCentre + Rim - new Vector3(0f, HangLength, 0f) - tie;
                var weight = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("weight"), new(m == 0 ? 3UL : 5UL), origin.X, origin.Y,
                    origin.Z, 0, 0, 0, 1, new([new(new("mass"), mass)]));
                instances.Add(motor); instances.Add(weight);
                connections.Add(Power(battery.Id, motor.Id));
                (motorIds[m], weightIds[m]) = (motor.Id, weight.Id);
            }
            return (new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new([.. instances])) { Connections = new([.. connections]) },
                motorIds, weightIds);
        }

        /// <summary>Runs B7's machine for 0.1 s (12 ticks): each Weight's highest rise above its start, the Battery's summed debits,
        /// the drives' summed committed positive work, and the Battery's initial balance.</summary>
        private static async Task<(float[] Rise, float Debited, float Work, float Initial)> RunShared(int motors)
        {
            const float mass = 4f;
            var tie = new Vector3(0f, .5771f * (.136734f * mass + .453070f), 0f);
            var (construction, motorIds, weights) = Shared(motors);
            var harness = await WorkshopIntegrationHarness.Initialized(construction.Settings);
            await using var _ = harness;
            var command = harness.Command(WorkshopCommandKind.Construct, construction);
            var spans = WithSpans(physics => [.. motorIds.Select((motor, k) => new TensileSpanDeclaration(new(physics.NextIdentity + 2UL * (ulong)k),
                new(physics.NextIdentity + 2UL * (ulong)k + 1UL), 0, Rotor(construction, motor), Rim, weights[k], tie, HangLength, true, 0f, 0f))]);
            Assert.Equal(WorkshopCommandOutcome.Applied, (await harness.Dispatch(command with { Scene = spans(command.Scene!) })).Result.Outcome);
            await harness.Run();
            var initial = BatteryRead(harness).Balance.Available;
            var start = weights.Select(w => WeightState(harness.Committed, w).Position.Y).ToArray();
            var rise = new float[motors];
            Array.Fill(rise, float.NegativeInfinity);
            var debited = 0f;
            for (var i = 0; i < TicksPerSecond / 10; i++)
            {
                Assert.Equal(WorkshopCommandOutcome.Applied, (await harness.AdvanceOne()).Outcome);
                debited += BatteryRead(harness).Debit.Value;
                for (var k = 0; k < motors; k++) rise[k] = MathF.Max(rise[k], WeightState(harness.Committed, weights[k]).Position.Y - start[k]);
            }
            var world = harness.Device.CommittedWorld.ToArray();
            var work = Enumerable.Range(0, motors).Sum(k => PhysicsGpuAbi.ReadRevoluteState(world, k).Work);
            return (rise, debited, work, initial);
        }

        // B7. Two default Motors on one default Battery (120 W), each loaded by a 4 kg Weight on its rim (11.8 N·m while the rim is
        // level): their rated requests, 2 × 400.002 W, exceed the limit, so each is granted half the 1 J tick grant, a grant term of
        // 0.125 J ÷ (6 + 10⁻⁴) rad/s = 10.0 N·m a substep, under its load, and over 0.1 s neither Weight rises more than 5 mm (the
        // art-against-collider offset Physics Core §7 treats as invisible; failure: each drive granted the whole limit, 20 N·m, which
        // lifts both about 33 mm). The Battery's summed debits are at most the drives' summed positive work (beyond 10⁻⁵ of it, the f32
        // rounding of the sums), below it by no more than the ledger allowance (2 drives × τ_d·ε_v × 0.1 s), and never more than the
        // initial charge. Control: one Motor alone is granted the whole 1 J, 20.0 N·m, and lifts its Weight at least 0.02 m in the
        // same 0.1 s (failure: a drive granted half or nothing, which falls).
        [Fact]
        public async Task TwoMotorsShareOnePowerLimitAndNeverSpendMoreThanTheStore()
        {
            var shared = await RunShared(2);
            Assert.All(shared.Rise, rise => Assert.True(rise <= .005f, $"a shared Weight rose {rise} m in 0.1 s"));
            Assert.True(shared.Debited <= shared.Work * (1f + 1e-5f) && shared.Work - shared.Debited <= 2f * LedgerAllowance(DefaultTorque, .1f)
                && shared.Debited <= shared.Initial, $"the Battery paid {shared.Debited} J for {shared.Work} J of drive work from {shared.Initial} J");

            var alone = await RunShared(1);
            Assert.True(alone.Rise[0] >= .02f, $"control: the lone Motor lifted its Weight {alone.Rise[0]} m in 0.1 s");
        }
    }
}
