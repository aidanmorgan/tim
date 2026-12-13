using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>
/// ENGINE-ROW-KERNEL acceptance (epics :4613), the Run cases of the drive request's split (Multi-Domain §1, drive request and which
/// sources pay a drive): two drives on one source share its tick budget in proportion to their rated power, and one drive fed by two
/// sources through an Either gate is paid by both in proportion to their rated power. The built cases of the same rules stay with their
/// interfaces: <see cref="DriveLedgerResolutionTests.TwoDrivesOnOneSourceShareItByRatedPower"/> (L4's caps on a built table) and the
/// R1 cases of <see cref="DriveSourceSplitTests"/> (the paying list, the split and L8's settlement on a built drive row).
/// </summary>
public sealed class DriveRequestSplitTests
{
    private const float Epsilon = DriveLedger.DriveResidual;

    // :4613. With zero gravity, two non-catalogue PrismaticDrive servos, each moving a 10 kg box from rest along a frictionless guide (a
    // prismatic joint to a static frame, nothing else touching the box), each commanded to a travel of 1 m: A with force cap 200 N,
    // maximum speed 2 m/s and power rating 300 W (rated min(200 N, 300 W ÷ 2 m/s) × (2 + 10⁻⁴) m/s = 300.015 W), B with 100 N, 1 m/s and
    // 400 W (rated min(100 N, 400 W ÷ 1 m/s) × 1.0001 m/s = 100.01 W), both through one route from one source rated 120 W. Its tick budget,
    // 120 W × 1/120 s = 1 J, against requests of 2.500 J and 0.833 J, is granted 0.750 J and 0.250 J (3 : 1), so G_sub = 0.1875 J and
    // 0.0625 J: at its 2 m/s target A's bound is 0.1875 J ÷ 2.0001 m/s = 0.0937 N·s per substep (45 N) and B's 0.0625 J ÷ 1.0001 m/s =
    // 0.0625 N·s (30 N), neither force cap (0.417 and 0.208 N·s) nor P_max·h ÷ |v_t| (0.3125 and 0.833 N·s) binding, so 0.1 s after the
    // start A moves at 0.45 m/s and B at 0.30 m/s, each within 1 %. Each other reading of the rating gives a different split: F_max·v_max
    // alone 4 : 1 (0.48 and 0.24 m/s), the declared P_max alone 3 : 4 (0.26 and 0.69 m/s), an equal split (0.30 and 0.60 m/s). Each
    // tick's summed committed work of the two stays within the 1 J budget plus any shortfall the solver diagnostics read reports for the
    // tick (moving drives have no ledger allowance). Failure: one of two drives on a shared supply favoured, a rating read other than
    // min(F_max, P_max ÷ v_max)·(v_max + ε_v), or the budget overdrawn.
    //
    // The stopping acceleration is chosen so that the servo's command slew never binds: the case isolates the power split, and its
    // expected speeds take each bound at the drive's maximum speed from the first substep over the whole 0.1 s. The servo command slews at
    // the declared stopping acceleration a (Constraints, servo law), moving by at most a·h per substep, and the bound is set at the
    // command (G_sub ÷ |v_t|), so a command still slewing below v_max would raise the bound and the speeds. The slew never binds when the
    // first substep already reaches the larger maximum speed: a·h ≥ 2 m/s, so a ≥ 2 m/s × 480 Hz = 960 m/s² (a smaller a, such as
    // v_max ÷ 0.1 s = 20 m/s², would leave the command slewing through the measured 0.1 s). The rig declares 1000 m/s², which clears it
    // (1000 m/s² ÷ 480 Hz = 2.083 m/s); over the 0.1 s the drives move at most 0.0225 m, so √(2a|d|) ≥ √(2 × 1000 × 0.9775) = 44 m/s and
    // |d| ÷ h ≥ 469 m/s stay far above both maximum speeds and the stopping term never binds either.
    //
    // Run in forward and reverse declaration order (epics :4651): reversed, B's box, joint and drive are declared before A's and the
    // consumer names B first; the split and the budget are the same.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoDrivesOnOneSourceShareItsTickBudgetByRatedPower(bool reversed)
    {
        float[] efforts = [200f, 100f], speeds = [2f, 1f], powers = [300f, 400f];
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.1f));
        var battery = scene.StaticBox(new(0f, 5f, -4f), new(.1f));
        var boxes = new GpuBodyId[2];
        var joints = new PrismaticConstraintId[2];
        int[] order = reversed ? [1, 0] : [0, 1];
        foreach (var i in order)
        {
            var x = i == 0 ? -2f : 2f;
            boxes[i] = scene.Box(new(x, 5f, 0f), new(.1f), 10f, LawMaterial.Domino, gravity: 0f);
            joints[i] = scene.Prismatic(frame, boxes[i], new(new(x, 0f, 0f), Quaternion.Identity), ConstraintFrame.Identity, -.2f, 1.5f, 0f,
                0f, ConnectedCollision.Disabled);
            scene.Drive(joints[i], 1f, speeds[i], 1000f, efforts[i], powers[i]);
        }
        scene.Consumer(frame, scene.Source(battery, power: 120f), [.. order.Select(i => SupplyConsumer.Prismatic(joints[i]))]);
        var world = scene.Admit();
        var engine = new WorkshopPhysicsEngine();
        var final = world.Step(12, (tick, state) =>
        {
            var work = PhysicsGpuAbi.ReadPrismaticMotor(state.World, 0).TickWork + PhysicsGpuAbi.ReadPrismaticMotor(state.World, 1).TickWork;
            var shortfall = 0f;
            foreach (var record in engine.RowDiagnostics.Shortfalls) shortfall += record.Joules;
            Assert.True(work <= 1f + shortfall, $"tick {tick}: the two drives did {work:E4} J against the source's 1 J budget");
        }, supplied: true, engine: engine);

        var budget = 120f / 120f;
        float Rated(int i) => MathF.Min(efforts[i], powers[i] / speeds[i]) * (speeds[i] + Epsilon);
        for (var i = 0; i < 2; i++)
        {
            var grant = budget * Rated(i) / (Rated(0) + Rated(1));
            var expected = grant / 4f / (speeds[i] + Epsilon) * 480f / 10f * .1f;
            var speed = final[boxes[i]].Velocity.Y;
            Assert.True(MathF.Abs(speed - expected) <= .01f * expected,
                $"drive {(i == 0 ? 'A' : 'B')} moves at {speed:F4} m/s at 0.1 s; its share of the grant gives {expected:F4} m/s");
        }
    }

    private const ulong FirstBattery = 1, SecondBattery = 2, ConditionBattery = 3, Gate = 8, Motor = 9;

    // The Run of the Either gate fed by two batteries (ruling R1). Batteries of 120 W and 60 W both feed the gate's PowerIn and a third
    // battery its condition input FirstIn; the gate supplies a default Motor (6 rad/s, 20 N·m, rated at 20 rad/s: a 400 W request).
    // Only the PowerIn path pays: the request splits 2 : 1 over the two supplies by their rated power, each grants its whole tick
    // allowance (1 J and 0.5 J, a grant term of 0.375 J ÷ 6.0001 rad/s per substep, 30 N·m, above the 20 N·m cap), and L8 settles each
    // substep's charge over the two lanes in proportion to those shares. On every tick of a second the first battery is debited twice
    // what the second is (within the f32 rounding of a few products, 10⁻⁵ of the debit), their debits together are the Motor's committed
    // positive work of the tick (10⁻⁶ J, the rounding of its summed work counter), and the condition battery is debited nothing
    // (failure: a drive paid by a condition input, by one supply only, or split by order or equally).
    [Fact]
    public async Task AnEitherGateFedByTwoBatteriesIsPaidByBothByTheirRatings()
    {
        var parts = new IWorkshopInstance[]
        {
            PlacedParts.Battery(new(FirstBattery), -16, 3, 0, powerLimit: 120f),
            PlacedParts.Battery(new(SecondBattery), -10, 3, 0, powerLimit: 60f),
            PlacedParts.Battery(new(ConditionBattery), -4, 3, 0),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, ElectricalOrTests.Kind, new(Gate), 8, 3, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("motor"), new(Motor), 14, 3, 0, 0, 0, 0, 1,
                new([new(new("speed"), 6f), new(new("torque"), 20f)])),
        };
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(parts), Connections: new(
            BothGateTests.Link(FirstBattery, Gate), BothGateTests.Link(SecondBattery, Gate),
            BothGateTests.Link(ConditionBattery, Gate, PortId.FirstIn), BothGateTests.Link(Gate, Motor)));
        await using var harness = await WorkshopIntegrationHarness.Running(construction);
        ElectricalSourceRead Source(WorkshopRead read, ulong owner) =>
            Enumerable.Range(0, read.Electrical.Count).Select(i => read.Electrical[i]).Single(row => row.Owner == new GpuBodyId(owner));
        var previous = 0f;
        var paid = 0;
        for (var tick = 1; tick <= 120; tick++)
        {
            var read = (await harness.Advance(1))[0];
            var work = PhysicsGpuAbi.ReadRevoluteState(harness.Device.CommittedWorld.ToArray(), 0).Work;
            var (first, second) = (Source(read, FirstBattery).Debit.Value, Source(read, SecondBattery).Debit.Value);
            Assert.Equal(0f, Source(read, ConditionBattery).Debit.Value);
            Assert.True(MathF.Abs(first - 2f * second) <= 1e-5f * (first + second),
                $"tick {tick}: the 120 W battery was debited {first:E5} J and the 60 W battery {second:E5} J");
            Assert.True(MathF.Abs(first + second - (work - previous)) <= 1e-6f + 1e-5f * (first + second),
                $"tick {tick}: the batteries were debited {first + second:E5} J for {work - previous:E5} J of Motor work");
            if (first > 0f) paid++;
            previous = work;
        }
        Assert.True(paid > 100, $"guard: the Motor was paid on {paid} ticks");
    }

    private const ulong SharedBattery = 1, FirstGate = 2, SecondGate = 3;

    // Owner decision 24aj item 3 (extending 24ab): every enabled drive requests its rated power, so two default Powered gates (60 N,
    // 2.8 m/s, 120 W: a request of min(60 N, 120 W ÷ 2.8 m/s) × 2.8001 m/s = 120.004 W each) on one default 120 W Battery are granted
    // half its 1 J tick budget each, 0.125 J a substep: at the 2.8 m/s cruise command a bound of 0.125 J ÷ 2.8001 m/s = 0.04464 N·s a
    // substep, 21.43 N. Each 1 kg blade, lifted along +Y against its weight and its 14 N/m return spring, comes to hold where
    // 14·x + 9.81 = 21.43 N, x = 0.830 m, short of its 1.55 m stroke, and keeps half the budget while it holds (its command stays at
    // 2.8 m/s: √(2 × 14 m/s² × 0.72 m) = 4.5 m/s does not bind). Alone on the Battery a gate's 42.86 N opens it fully (the control).
    // Failure: a holding gate requesting less than its rating (the other would rise above 0.83 m, fully open with the whole budget) or
    // each gate granted the whole budget (both fully open); the nearest other reading, a quarter share, holds at 0.064 m, so ±0.1 m
    // discriminates. Four seconds is a stall guard: the blade's damped spring (ζ = 4 ÷ (2√14) = 0.53) settles in about 2 s.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoPoweredGatesOnOneBatteryEachHoldAtHalfForce(bool reversed)
    {
        IWorkshopInstance Gate(ulong id, float x) =>
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(id), x, 3, 0, 0, 0, 0, 1);
        var battery = PlacedParts.Battery(new(SharedBattery), -6, 3, 0);
        IWorkshopInstance[] shared = [battery, Gate(FirstGate, 0), Gate(SecondGate, 4)];
        if (reversed) Array.Reverse(shared);
        var pair = await WorkshopIntegrationHarness.Observe(new(new(2), WorkshopCadenceSettings.Default(), new(shared))
            { Connections = new(BothGateTests.Link(SharedBattery, FirstGate), BothGateTests.Link(SharedBattery, SecondGate)) }, 480);
        var alone = await WorkshopIntegrationHarness.Observe(new(new(2), WorkshopCadenceSettings.Default(), new(battery, Gate(FirstGate, 0)))
            { Connections = new(BothGateTests.Link(SharedBattery, FirstGate)) }, 480);
        static float Coordinate(WorkshopRead read, ulong gate) =>
            read.Presentation.Actuators.ToArray().Single(row => row.Owner == new GpuBodyId(gate)).Coordinate;
        const float held = (120f / 2f / 480f / (2.8f + Epsilon) * 480f - 9.81f) / 14f;
        foreach (var gate in new[] { FirstGate, SecondGate })
        {
            var final = Coordinate(pair[^1], gate);
            Assert.True(MathF.Abs(final - held) <= .1f, $"gate {gate} sharing the Battery holds at {final:F3} m; half its force holds at {held:F3} m");
        }
        Assert.True(Coordinate(alone[^1], FirstGate) >= 1.55f - .01f,
            $"control: a gate alone on the Battery opens to {Coordinate(alone[^1], FirstGate):F3} m, short of its 1.55 m stroke");
    }
}
