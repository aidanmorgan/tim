using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-079 Electric mixer on the production Run, one test per row of its spec (docs/planning/elements/EL-079-electric-mixer.md §5).
/// The mixer stands on the bench and its low sides face +X and, 60 degrees on, the back.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class MixerTests(NativeSceneFixture godot, ITestOutputHelper output)
{
    private const ulong Mixer = 1, Power = 2, First = 3, Second = 4, Third = 5, Stop = 6;
    private static readonly WorkshopConnection Wired = Feed(Power, Mixer);
    private static WorkshopGenericInstance Placed(float speed = 6, float torque = 8) =>
        Part("mixer", Mixer, new(0, Bench, 0), null, ("speed", speed), ("torque", torque));
    private static WorkshopGenericInstance Supply(float energy = 3600, float charge = 1) =>
        Part("battery", Power, new(-4, 2, 3), null, ("capacity", energy), ("initial_charge", charge));
    /// <summary>A ball that lies in the bowl: a radius from the floor, so far out from the spindle and so far round from the low side.</summary>
    private static WorkshopGenericInstance Lying(string ball, ulong id, float radius, float away, float degrees)
    {
        var angle = degrees * MathF.PI / 180;
        return Part(ball, id, new(away * MathF.Cos(angle), Bench + .1f + radius + .002f, away * MathF.Sin(angle)));
    }
    /// <summary>A basketball by one side and two tennis balls in corners.</summary>
    private static IWorkshopInstance[] Balls => [Lying("ball", First, .34f, .5f, 60), Lying("tennis", Second, .25f, .69f, 210), Lying("tennis", Third, .25f, .69f, 330)];
    private static float Away(Machine machine, ulong ball) => new Vector2(machine.At(ball).X, machine.At(ball).Z).Length();
    private static bool Out(Machine machine, ulong ball) => Away(machine, ball) > 1.05f && machine.At(ball).X > 0;
    private static bool AllOut(Machine machine) => Out(machine, First) && Out(machine, Second) && Out(machine, Third);

    // A1, A10, A12. With power, the paddle pushes the balls out over the low sides, and the battery pays for it. Again after a Reset and a load.
    [Fact]
    public async Task APoweredPaddlePushesTheBallsOut()
    {
        var authored = Scene([Placed(), Supply(), .. Balls], Wired);
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        for (var run = 0; run < 2; run++)
        {
            Assert.True(await machine.Until(15 * Hz, () => AllOut(machine)),
                $"run {run}: the balls are at {machine.At(First)}, {machine.At(Second)} and {machine.At(Third)}");
            Assert.True(machine.Paid(Power) > .1f, $"the battery paid {machine.Paid(Power)} J");
            await machine.Run.Reset();
            await machine.Run.Run();
        }
    }

    // A2. Without power every ball stays in the bowl.
    [Fact]
    public async Task WithoutPowerTheBallsStay()
    {
        await using var machine = await Start([Placed(), Supply(), .. Balls]);
        await machine.Advance(8 * Hz);
        Assert.All([First, Second, Third], ball => Assert.InRange(Away(machine, ball), 0f, .85f));
        Assert.Equal(0f, machine.Paid(Power));
    }

    // A5 to A7. A slow paddle stirs a ball round and leaves it in the bowl; a fast one throws it out.
    [Theory]
    [InlineData("bowling", .28f, 1f, false)]
    [InlineData("tennis", .25f, 1f, false)]
    [InlineData("tennis", .25f, 6f, true)]
    public async Task ASlowPaddleOnlyStirs(string ball, float radius, float speed, bool leaves)
    {
        await using var machine = await Start([Placed(speed), Supply(), Lying(ball, First, radius, .55f, 90)], Wired);
        var (from, moved) = (machine.At(First), 0f);
        Assert.Equal(leaves, await machine.Until(20 * Hz, () =>
        {
            moved = MathF.Max(moved, Vector3.Distance(machine.At(First), from));
            return Out(machine, First);
        }));
        output.WriteLine($"{ball} at {speed} rad/s moved up to {moved} m and is at {machine.At(First)}");
        Assert.True(moved > .3f, $"the ball moved {moved} m"); // more than its radius: a ball that is only nudged fails
    }

    // A4. A wall in its way stops the paddle, which then uses no energy; the ball behind the wall stays.
    [Fact]
    public async Task ABlockedPaddleStandsStill()
    {
        var wall = Part("wall", Stop, new(.4f, Bench + .3f, 0), null, ("width", .4f), ("height", .4f), ("thickness", .12f));
        await using var machine = await Start([Placed(), Supply(), wall], Wired);
        await machine.Advance(2 * Hz);
        var (angle, paid) = (machine.Joint(Mixer).Coordinate, machine.Paid(Power));
        await machine.Advance(5 * Hz, () => Assert.InRange(machine.Joint(Mixer).Coordinate, angle - .05f, angle + .05f));
        Assert.InRange(machine.Paid(Power) - paid, 0f, 2.4f); // 1% of 48 W for 5 s
    }

    // A8. A speed set during Run takes effect; Reset brings the authored speed back.
    [Fact]
    public async Task TheSpeedCanBeSetDuringRun()
    {
        await using var machine = await Start([Placed(), Supply()], Wired);
        await machine.Advance(Hz);
        Assert.InRange(machine.Joint(Mixer).Speed, 5.7f, 6.1f);
        await machine.Run.Require(WorkshopCommandKind.ConfigureRunControl,
            runControl: machine.Run.RunControl(new(Mixer), RunControlLane.RevoluteDriveTarget, RunControlValue.Of(2f)));
        await machine.Advance(Hz);
        Assert.InRange(machine.Joint(Mixer).Speed, 1.9f, 2.1f);
        await machine.Run.Reset();
        await machine.Run.Run();
        await machine.Advance(Hz);
        Assert.InRange(machine.Joint(Mixer).Speed, 5.7f, 6.1f);
    }

    // A11. An almost empty battery stops the paddle, and the balls stay in.
    [Fact]
    public async Task AnEmptyBatteryStopsThePaddle()
    {
        await using var machine = await Start([Placed(), Supply(60, .002f), .. Balls], Wired);
        await machine.Advance(10 * Hz);
        Assert.InRange(MathF.Abs(machine.Joint(Mixer).Speed), 0f, .05f);
        Assert.InRange(machine.Paid(Power), .01f, .121f); // all of 0.12 J
        Assert.All([First, Second, Third], ball => Assert.False(Out(machine, ball)));
    }

    // A9. Settings outside their range are refused, and so is a signal where power belongs.
    [Fact]
    public void WrongSettingsAndWiresAreRefused()
    {
        RefusesValue("mixer", "speed", .9f);
        RefusesValue("mixer", "speed", 10.1f);
        RefusesValue("mixer", "torque", .9f);
        RefusesValue("mixer", "torque", 12.1f);
        RefusesConnection([Placed(), Part("switch", Power, new(-3, 1, 0))], Signal(Power, Mixer, input: "PowerIn"));
    }

    [Fact]
    public void TheStripesArePrintedOnThePaddle() => AssertPrinted(godot, "mixer",
        ("Visual/Paddle/StripeA", new(.6f, .3f, .02f), Vector3.UnitZ), ("Visual/Paddle/StripeB", new(-.6f, .3f, -.02f), -Vector3.UnitZ));
}
