using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-055 Brake on the production Run, one test per row of its spec (docs/planning/elements/EL-055-mechanical-brake.md §5). A motor
/// turns the brake's shaft, and the shaft turns a conveyor with a basketball on it.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class MechanicalBrakeTests(NativeSceneFixture godot, ITestOutputHelper output)
{
    private const ulong Motor = 1, Brake = 2, Belt = 3, Cargo = 4, MotorPower = 5, BrakePower = 6, Gate = 7, Order = 8, Lift = 9, Lifted = 10;
    /// <summary>A held shaft's travel (rad): 2 mm at the pulley's rim, less than a player can see.</summary>
    private const float Held = .01f;
    private static readonly WorkshopConnection[] Belts = [Feed(MotorPower, Motor), Shaft(Motor, Brake), Shaft(Brake, Belt)];
    private static readonly WorkshopConnection Applied = Feed(BrakePower, Brake);
    private static readonly Vector3 BeltAt = new(3, 2, 0);

    private static IWorkshopInstance[] Line(float capacity = 30, float force = 20) =>
    [
        Part("motor", Motor, new(-3, 2, 0), null, ("torque", force)), Part("brake", Brake, new(0, 2, 0), null, ("torque_capacity", capacity)),
        Part("conveyor", Belt, BeltAt), Part("ball", Cargo, BeltAt + new Vector3(-1, .55f, 0)),
        Part("battery", MotorPower, new(-3, 5, 0), null, ("power_limit", 480f), ("capacity", 14400f)), Part("battery", BrakePower, new(0, 5, 0))
    ];

    // C1, C2, C7. With power, the brake holds the motor, the belt and what lies on it, and the motor does no work. The same machine without
    // power for the brake runs at the motor's speed and carries the ball along.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlyAPoweredBrakeHoldsTheMotorAndItsLoad(bool powered)
    {
        await using var machine = await Start(Line(), powered ? [.. Belts, Applied] : Belts);
        await machine.Advance(Hz);
        var (from, at, paid) = (machine.Joint(Brake).Coordinate, machine.At(Cargo).X, machine.Paid(MotorPower));
        var farthest = 0f;
        await machine.Advance(Hz, () => farthest = MathF.Max(farthest, MathF.Abs(machine.Joint(Brake).Coordinate - from)));
        var moved = machine.At(Cargo).X - at;
        output.WriteLine($"powered {powered}: the shaft turned {farthest} rad, the ball moved {moved} m, the motor used {machine.Paid(MotorPower) - paid} J");
        if (powered)
        {
            Assert.InRange(farthest, 0f, Held);
            Assert.InRange(MathF.Abs(moved), 0f, .02f);
            Assert.InRange(machine.Paid(MotorPower) - paid, 0f, 1.2f); // 1% of what the motor can use in this second
        }
        else
        {
            Assert.InRange(machine.Joint(Brake).Speed, 5.7f, 6.1f); // the motor's 6 rad/s
            Assert.True(moved > .5f, $"the ball moved {moved} m");
        }
    }

    // C3. Power for the brake stops a turning shaft. It never turns back, and the brake uses no energy.
    [Fact]
    public async Task ATurningShaftStopsAndStaysStopped()
    {
        await using var machine = await Start(Line(), [.. Belts, Applied]);
        await machine.Enable(BrakePower, false);
        Assert.True(await machine.Until(4 * Hz, () => machine.Joint(Brake).Speed > 5.5f), $"the shaft turns at {machine.Joint(Brake).Speed}");
        var before = machine.Paid(BrakePower);
        await machine.Enable(BrakePower, true);
        Assert.True(await machine.Until(2 * Hz, () => MathF.Abs(machine.Joint(Brake).Speed) < Held), $"the shaft turns at {machine.Joint(Brake).Speed}");
        var stopped = machine.Joint(Brake).Coordinate;
        await machine.Advance(2 * Hz, () => Assert.InRange(machine.Joint(Brake).Coordinate, stopped - Held, stopped + Held));
        Assert.InRange(machine.Paid(BrakePower) - before, 0f, .01f);
    }

    // C15. A holding brake leaves the power of its Battery to the other parts: on the same ordinary Battery a default Airlift still lifts a
    // Basketball. A brake that asked for its force at a motor's 20 rad/s (600 W, 4000 W) would leave it 14 W or 2 W, and the ball would stay
    // down. The control has no brake on the Battery, and the shaft turns.
    [Theory]
    [InlineData(30f, true)]
    [InlineData(200f, true)]
    [InlineData(30f, false)]
    public async Task AHoldingBrakeLeavesThePowerToTheOtherParts(float capacity, bool braked)
    {
        await using var machine = await Start(
            [.. Line(capacity), Part("airlift", Lift, new(9, Bench, 0)), Part("ball", Lifted, new(9, Bench + .6f + .342f, 0))],
            [.. Belts, Feed(BrakePower, Lift), .. braked ? new[] { Applied } : []]);
        Assert.True(await machine.Until(10 * Hz, () => machine.At(Lifted).Y > Bench + 4 - .31f), $"the ball is at {machine.At(Lifted)}");
        if (braked) Assert.InRange(MathF.Abs(machine.Joint(Brake).Coordinate), 0f, Held);
        else Assert.InRange(machine.Joint(Brake).Speed, 5.7f, 6.1f);
    }

    // C16. The first machine a player builds: one ordinary Battery for the motor and its brake. The brake holds the motor. Without its wire the
    // motor runs.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnOneBatteryTheBrakeHoldsItsMotor(bool braked)
    {
        await using var machine = await Start(Line(), [Feed(BrakePower, Motor), Shaft(Motor, Brake), Shaft(Brake, Belt), .. braked ? new[] { Applied } : []]);
        await machine.Advance(3 * Hz);
        if (braked) Assert.InRange(MathF.Abs(machine.Joint(Brake).Coordinate), 0f, Held);
        else Assert.InRange(machine.Joint(Brake).Speed, 5.7f, 6.1f);
    }

    // C17. A slipping brake keeps its whole force at speed. A motor of 480 W pushes with 40 N·m at 12 rad/s and turns the shaft against the
    // brake's 30 N·m, so in one second it pays 30 × 12 = 360 J and a little drag. A brake whose force faded with the speed would leave only
    // the drag to pay, about 10 J.
    [Fact]
    public async Task ASlippingBrakeKeepsItsForceAtSpeed()
    {
        await using var machine = await Start(
            [Part("motor", Motor, new(-3, 2, 0), null, ("torque", 100f), ("speed", 12f)), .. Line()[1..]], [.. Belts, Applied]);
        Assert.True(await machine.Until(5 * Hz, () => machine.Joint(Brake).Speed > 11.5f), $"the shaft turns at {machine.Joint(Brake).Speed}");
        await machine.Advance(Hz);
        var before = machine.Paid(MotorPower);
        await machine.Advance(Hz);
        var paid = machine.Paid(MotorPower) - before;
        output.WriteLine($"the shaft slips at {machine.Joint(Brake).Speed} rad/s, the motor paid {paid} J, the brake {machine.Paid(BrakePower)} J");
        Assert.InRange(paid, 320f, 400f);
        Assert.InRange(machine.Paid(BrakePower), 0f, .01f);
    }

    // C14. At its greatest force the brake stops the strongest, fastest motor with the heaviest ball on the belt, each on an ordinary Battery
    // of its own, and holds it with its load until the brake loses its power.
    [Fact]
    public async Task ItStopsAndHoldsTheStrongestMotorWithItsLoad()
    {
        await using var machine = await Start(
        [
            Part("motor", Motor, new(-3, 2, 0), null, ("torque", 100f), ("speed", 20f)), Part("brake", Brake, new(0, 2, 0), null, ("torque_capacity", 200f)),
            Part("conveyor", Belt, BeltAt), Part("cannonball", Cargo, BeltAt + new Vector3(-1, .55f, 0)),
            Part("battery", MotorPower, new(-3, 5, 0)), Part("battery", BrakePower, new(0, 5, 0))
        ], [.. Belts, Applied]);
        await machine.Enable(BrakePower, false);
        var from = machine.At(Cargo).X;
        Assert.True(await machine.Until(4 * Hz, () => machine.Joint(Brake).Speed > 5 && machine.At(Cargo).X > from + .1f),
            $"the shaft turns at {machine.Joint(Brake).Speed}, the ball is at {machine.At(Cargo)}");
        await machine.Enable(BrakePower, true);
        Assert.True(await machine.Until(2 * Hz, () => MathF.Abs(machine.Joint(Brake).Speed) < Held), $"the shaft turns at {machine.Joint(Brake).Speed}");
        var held = machine.Joint(Brake).Coordinate;
        await machine.Advance(3 * Hz, () => Assert.InRange(machine.Joint(Brake).Coordinate, held - Held, held + Held));
        await machine.Enable(BrakePower, false);
        Assert.True(await machine.Until(4 * Hz, () => machine.Joint(Brake).Speed > 5), $"the shaft turns at {machine.Joint(Brake).Speed}");
    }

    // C4, C5. The brake holds a motor a tenth weaker than itself and slips against one a tenth stronger, without using energy of its own.
    [Theory]
    [InlineData(20f, 22f, true)]
    [InlineData(20f, 18f, false)]
    [InlineData(100f, 200f, true)]
    [InlineData(.5f, 1f, true)]
    public async Task TheBrakeHoldsBelowItsForceAndSlipsAboveIt(float motor, float capacity, bool holds)
    {
        await using var machine = await Start(Line(capacity, motor), [.. Belts, Applied]);
        await machine.Advance(3 * Hz);
        output.WriteLine($"motor {motor}, brake {capacity}: the shaft turned {machine.Joint(Brake).Coordinate} rad");
        if (holds) Assert.InRange(MathF.Abs(machine.Joint(Brake).Coordinate), 0f, Held);
        else Assert.True(machine.Joint(Brake).Speed > 1f, $"the shaft turns at {machine.Joint(Brake).Speed}");
        Assert.InRange(machine.Paid(BrakePower), 0f, .01f);
    }

    // C6. Behind a Neither gate the brake works the other way round: it holds until the gate gets power, and then lets go. Twice over a Reset
    // and after a load.
    [Fact]
    public async Task AGateMakesTheBrakeLetGoOnAnOrder()
    {
        var authored = Scene([.. Line(), Part("electrical_nor", Gate, new(0, 8, 0)), Part("battery", Order, new(-3, 8, 0))],
            [.. Belts, Feed(BrakePower, Gate), Feed(Order, Gate, input: "FirstIn"), Feed(Gate, Brake)]);
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        for (var run = 0; run < 2; run++)
        {
            await machine.Enable(Order, false);
            Assert.True(await machine.Until(Hz, () => machine.Joint(Brake).SupplyClosed), $"run {run}: the brake got no power");
            await machine.Advance(Hz / 2);
            var held = machine.Joint(Brake).Coordinate;
            await machine.Advance(Hz);
            Assert.InRange(MathF.Abs(machine.Joint(Brake).Coordinate - held), 0f, Held);
            await machine.Enable(Order, true);
            Assert.True(await machine.Until(4 * Hz, () => machine.Joint(Brake).Speed > 5.5f), $"run {run}: the shaft turns at {machine.Joint(Brake).Speed}");
            await machine.Run.Reset();
            await machine.Run.Run();
        }
    }

    // Integration. A clutch before the brake chooses between driving and holding: closed with the brake off, the belt runs; open with the
    // brake on, the belt stands while the motor turns.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AClutchAndABrakeChooseDriveOrHold(bool drive)
    {
        await using var machine = await Start([.. Line(), Part("clutch", Gate, new(-1.5f, 4, 0))],
            [Feed(MotorPower, Motor), Shaft(Motor, Gate), Shaft(Gate, Brake), Shaft(Brake, Belt), Feed(BrakePower, drive ? Gate : Brake)]);
        await machine.Advance(3 * Hz);
        Assert.InRange(machine.Joint(Motor).Speed, 5.7f, 6.1f);
        if (drive) Assert.InRange(machine.Joint(Brake).Speed, 5.7f, 6.1f);
        else Assert.InRange(MathF.Abs(machine.Joint(Brake).Coordinate), 0f, Held);
    }

    // C12. The lamp lights while the brake has power.
    [Fact]
    public async Task TheLampShowsThatTheBrakeHolds()
    {
        await using var machine = await Start(Line(), [.. Belts, Applied]);
        await machine.Advance(Hz / 2);
        Assert.True(machine.Lit(Brake, "Visual/Lamp"));
        await machine.Enable(BrakePower, false);
        await machine.Advance(Hz / 2);
        Assert.False(machine.Lit(Brake, "Visual/Lamp"));
    }

    // C10, C11. A force outside its range is refused, and so are power on the shaft and a belt on the socket.
    [Fact]
    public void WrongSettingsAndWiresAreRefused()
    {
        RefusesValue("brake", "torque_capacity", .9f);
        RefusesValue("brake", "torque_capacity", 201f);
        var parts = Line();
        RefusesConnection(parts, Feed(BrakePower, Brake, input: "DriveIn"));
        RefusesConnection(parts, new(new(Motor), new PortId("Drive"), new(Brake), new PortId("PowerIn"), WorkshopConnectionDomain.Mechanical));
    }

    [Fact]
    public void TheMarksArePrintedOnTheDrum()
    {
        var drum = new Vector3(0, 0, .12f + .08f);
        AssertPrinted(godot, "brake", ("Visual/Drum/Mark", new(0, 0, .12f + .32f), Vector3.UnitZ),
            ("Visual/Drum/DrumMark0", drum, Vector3.UnitZ), ("Visual/Drum/DrumMark1", drum, Vector3.UnitZ));
    }
}
