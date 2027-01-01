using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-108 Airlift on the production Run, one test per row of its spec (docs/planning/elements/EL-108-powered-airlift.md §5).</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class AirliftTests(NativeSceneFixture godot, ITestOutputHelper output)
{
    private const ulong Lift = 1, Power = 2, Cargo = 3, Beside = 4, In = 5, Out = 6;
    private const float Floor = .6f, Outlet = 4f, Entry = .79f, Exit = 1.22f;
    /// <summary>The upper mouth slopes down, and so does a pipe that joins it.</summary>
    private static readonly Quaternion Sloping = Turn(Vector3.UnitZ, -7.5f);
    private static readonly WorkshopConnection Wired = Feed(Power, Lift);
    private static WorkshopGenericInstance Placed(float force = 20, float height = Outlet) =>
        Part("airlift", Lift, new(0, Bench, 0), null, ("force", force), ("height", height));
    private static WorkshopGenericInstance Supply(float watts = 120, float charge = 10000) =>
        Part("battery", Power, new(-5, 2, 4), null, ("power_limit", watts), ("capacity", charge));
    /// <summary>A ball that stands on the blower's floor.</summary>
    private static WorkshopGenericInstance Standing(string ball, float radius, float x = 0, float z = 0) =>
        Part(ball, Cargo, new(x, Bench + Floor + radius + .002f, z));
    private static bool Delivered(Machine machine, float height = Outlet) =>
        machine.At(Cargo).X > Exit + .2f && machine.At(Cargo).Y < Bench + height;

    // A1. With power, a light ball goes up and out through the upper mouth from anywhere on the floor, low tower or high. Without a supply it stays.
    [Theory]
    [InlineData("ball", .34f, 0f, 0f, 4f)]
    [InlineData("ball", .34f, .2f, .2f, 4f)]
    [InlineData("tennis", .25f, .25f, -.25f, 4f)]
    [InlineData("pool_ball", .2f, -.4f, 0f, 4f)]
    [InlineData("ball", .34f, 0f, 0f, 3f)]
    [InlineData("ball", .34f, .3f, 0f, 7f)]
    public async Task APoweredBallGoesUpAndOut(string ball, float radius, float x, float z, float height)
    {
        await using var machine = await Start([Placed(height: height), Supply(), Standing(ball, radius, x, z)], Wired);
        var top = 0f;
        var done = false;
        await machine.Advance(12 * Hz, () =>
        {
            top = MathF.Max(top, machine.At(Cargo).Y);
            done |= Delivered(machine, height) && machine.At(Cargo).Y > Bench + height - .65f;
        });
        output.WriteLine($"{ball} from ({x}, {z}) in {height}: top {top - Bench:F2}, now {machine.At(Cargo)}, paid {machine.Paid(Power):F0} J");
        Assert.True(done, $"the ball is at {machine.At(Cargo)} after reaching {top - Bench} m");
    }

    [Fact]
    public async Task WithoutPowerTheBallStays()
    {
        await using var machine = await Start([Placed(), Supply(), Standing("ball", .34f)]);
        await machine.Advance(3 * Hz);
        Assert.InRange(machine.At(Cargo).Y, Bench + Floor + .33f, Bench + Floor + .35f);
    }

    // A2. It sorts by weight: 9 N cannot raise a Basketball of 1 kg (9.8 N), 14 N can; a Bowling ball of 4 kg (39.2 N) needs far more, and a
    // stronger supply to go with it.
    [Theory]
    [InlineData("ball", .34f, 9f, 120f, false)]
    [InlineData("ball", .34f, 14f, 120f, true)]
    [InlineData("bowling", .28f, 20f, 120f, false)]
    [InlineData("bowling", .28f, 60f, 240f, true)] // 60 N at 4 m/s: all the power it can use
    [InlineData("bowling", .28f, 60f, 120f, false)]
    [InlineData("cannonball", .32f, 60f, 480f, false)] // 58.9 N: too heavy, as the description says
    [InlineData("tennis", .25f, 60f, 120f, true)]
    public async Task TheForceDecidesWhatRises(string ball, float radius, float force, float watts, bool rises)
    {
        await using var machine = await Start([Placed(force), Supply(watts), Standing(ball, radius)], Wired);
        Assert.Equal(rises, await machine.Until(10 * Hz, () => machine.At(Cargo).Y > Bench + Outlet - .31f));
    }

    // A9. On one ordinary Battery with a part that stands idle, a Basketball still rises. Empty, the Airlift asks for 80 W of the 120, and so
    // does the mixer, so each gets 60 W, which is 15 N here. Air of 8 m/s at 14 N would get no more than 9 N, less than the 9.8 N that the ball weighs.
    [Theory]
    [InlineData("airlift")]
    [InlineData("mixer")]
    [InlineData("linear_pusher")]
    public async Task ItStillLiftsBesideAnIdlePart(string other)
    {
        await using var machine = await Start([Placed(), Supply(), Standing("ball", .34f), Part(other, Beside, new(8, Bench + 1.2f, 0))], Wired, Feed(Power, Beside));
        Assert.True(await machine.Until(10 * Hz, () => Delivered(machine)), $"the ball is at {machine.At(Cargo)}");
    }

    // A3. The air works only inside the tower, and an empty tower costs nothing.
    [Fact]
    public async Task OnlyWhatIsInsideIsBlown()
    {
        await using var machine = await Start([Placed(), Supply(), Part("ball", Beside, new(0, Bench + .341f, 1.3f))], Wired);
        var start = machine.At(Beside);
        await machine.Advance(4 * Hz);
        Assert.InRange(Vector3.Distance(machine.At(Beside), start), 0f, .05f);
        Assert.Equal(0f, machine.Paid(Power));
    }

    // A4. When the supply is switched off on the way up, the ball falls back to the floor; switched on again, it is lifted.
    [Fact]
    public async Task ABallFallsBackWhenThePowerStops()
    {
        await using var machine = await Start([Placed(height: 7), Supply(), Standing("ball", .34f)], Wired);
        Assert.True(await machine.Until(10 * Hz, () => machine.At(Cargo).Y > Bench + 3));
        await machine.Enable(Power, false);
        await machine.Advance(4 * Hz);
        Assert.InRange(machine.At(Cargo).Y, Bench + Floor + .3f, Bench + Floor + .4f);
        await machine.Enable(Power, true);
        Assert.True(await machine.Until(12 * Hz, () => machine.At(Cargo).Y > Bench + 6.7f), $"the ball is at {machine.At(Cargo)}");
    }

    // A5. A ball that rolls down a ramp goes in at the lower mouth and leaves through a pipe on the upper one, twice over a Reset and after a load.
    [Fact]
    public async Task BallsRollInAndOutThroughPipes()
    {
        var turn = Turn(Vector3.UnitZ, -8);
        var middle = new Vector3(-Entry, Bench + 1.25f, 0) - Vector3.Transform(new(1.89f, 0, 0), turn);
        var authored = Scene([Placed(), Supply(), Part("pipe", In, middle, turn), Part("pipe", Out, new Vector3(Exit, Bench + Outlet - .02f, 0) + Vector3.Transform(new(1.89f, 0, 0), Sloping), Sloping),
            Part("ball", Cargo, middle + Vector3.Transform(new(-1.2f, -.3f, 0), turn))], Wired);
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        for (var run = 0; run < 2; run++)
        {
            // Past the far end of the second pipe, which it can only reach by rolling all the way through.
            Assert.True(await machine.Until(20 * Hz, () => machine.At(Cargo).X > Exit + 3.78f), $"run {run}: the ball is at {machine.At(Cargo)}");
            await machine.Run.Reset();
            await machine.Run.Run();
        }
    }

    // A6. Settings outside their range are refused, and so is a signal where power belongs.
    [Fact]
    public void WrongSettingsAndWiresAreRefused()
    {
        RefusesValue("airlift", "force", -1);
        RefusesValue("airlift", "force", 61);
        RefusesValue("airlift", "height", 2.9f);
        RefusesValue("airlift", "height", 7.1f);
        RefusesConnection([Placed(), Part("switch", Power, new(-3, 1, 0))], Signal(Power, Lift, input: "PowerIn"));
    }

    [Fact]
    public void TheMarkingsArePrinted()
    {
        var front = new Vector3(0, 0, .8f);
        AssertPrinted(godot, "airlift", ("Visual/Well", front, Vector3.UnitZ), ("Visual/Blades/Blade0", front, Vector3.UnitZ),
            ("Visual/Blades/Blade1", front, Vector3.UnitZ), ("Visual/Grille/Bar0", new(0, Floor, 0), Vector3.UnitY));
    }
}
