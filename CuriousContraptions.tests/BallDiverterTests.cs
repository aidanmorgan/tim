using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-162 Ball diverter on the production Run, one test per row of its spec (docs/planning/elements/EL-162-fixed-ball-diverter.md §5).</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class BallDiverterTests(NativeSceneFixture godot, ITestOutputHelper output)
{
    private const ulong Tray = 1, First = 2, Second = 3, Third = 4, Feeder = 5;
    private static readonly Quaternion Tilt = Turn(Vector3.UnitZ, -8);
    private static WorkshopGenericInstance Placed(float position) => Part("ball_diverter", Tray, new(0, 2, 0), null, ("position", position));
    private static Vector3 On(float along, float above, float across) => new Vector3(0, 2, 0) + Vector3.Transform(new(along, above, across), Tilt);

    // A1, A2. With the wedge at either end every ball leaves by the open lane, light or heavy, small or large, in the middle of the inlet or
    // against its side, let go on the tray or rolling in fast (failure: a ball that leaks past the wedge, climbs it or stops against it).
    [Theory]
    [InlineData("ball", .34f)]
    [InlineData("tennis", .425f)] // the largest that the part's description promises
    [InlineData("cannonball", .32f)]
    [InlineData("pool_ball", .2f)]
    public async Task EveryBallTakesTheOpenLane(string ball, float radius)
    {
        (string, float)[] set = ball == "tennis" ? [("radius", radius), ("mass", 6f)] : [];
        var end = On(-1.38f, .08f, 0);
        foreach (var open in new[] { 1, -1 }) // 1 is the gold lane
            foreach (var place in new[] { On(-1.08f, radius, 0), On(-1.08f, radius, .11f), On(-1.08f, radius, -.11f), OnSlope(end, 25, 2.4f, radius) })
            {
                await using var machine = await Start([Placed(-.5f * open), Slope(Feeder, end, 25, 3), Part(ball, First, place, null, set)]);
                Assert.True(await machine.Until(8 * Hz, () => machine.At(First).X > 1.1f), $"from {place} with lane {open} open the ball is still at {machine.At(First)}");
                output.WriteLine($"{ball} lane {open} from {place}: out at {machine.At(First)}, {machine.Velocity(First).Length():F2} m/s");
                Assert.Equal(open, MathF.Sign(machine.At(First).Z));
                Assert.True(machine.At(First).Y > 1.8f, $"the ball fell off the tray at {machine.At(First)}");
            }
    }

    // A3. Three Cannonballs that come down together all leave by the open lane.
    [Fact]
    public async Task ACrowdLeavesByTheOpenLane()
    {
        var end = On(-1.38f, .08f, 0);
        await using var machine = await Start([Placed(-.5f), Slope(Feeder, end, 10, 3), Part("cannonball", First, On(-1.08f, .32f, 0)),
            Part("cannonball", Second, OnSlope(end, 10, .5f, .32f)), Part("cannonball", Third, OnSlope(end, 10, 1.15f, .32f))]);
        foreach (var ball in new[] { First, Second, Third })
        {
            Assert.True(await machine.Until(8 * Hz, () => machine.At(ball).X > 1.1f), $"ball {ball} is still at {machine.At(ball)}");
            Assert.True(machine.At(ball).Z > 0, $"ball {ball} left at {machine.At(ball)}");
        }
    }

    // A4. In the middle the wedge leaves two narrow ways: a Pool ball goes by on the side where it meets the wedge, and a Basketball stops.
    // Parts sit on a grid, so a ball often comes down exactly on the centre line; it goes by too, on
    // the blue side, away from the nose (failure: a blunt nose that a ball rests on, or a nose on the line, where it balances).
    [Theory]
    [InlineData("pool_ball", .2f, 0f, -1)]
    [InlineData("pool_ball", .2f, .08f, 1)]
    [InlineData("pool_ball", .2f, -.08f, -1)]
    [InlineData("ball", .34f, 0f, 0)]
    public async Task InTheMiddleOnlySmallBallsPass(string ball, float radius, float across, int lane)
    {
        await using var machine = await Start([Placed(0), Part(ball, First, On(-1.08f, radius, across))]);
        Assert.Equal(lane != 0, await machine.Until(6 * Hz, () => machine.At(First).X > 1.1f));
        if (lane != 0) Assert.Equal(lane, MathF.Sign(machine.At(First).Z));
        else Assert.InRange(machine.Velocity(First).Length(), 0f, .05f);
    }

    // A5. Reset and a save keep the wedge where it was set, and a position outside the rail is refused.
    [Fact]
    public async Task ResetAndASaveKeepTheWedge()
    {
        var authored = Scene([Placed(.5f), Part("ball", First, On(-1.08f, .34f, 0))]);
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        for (var run = 0; run < 2; run++)
        {
            Assert.True(await machine.Until(6 * Hz, () => machine.At(First).X > 1.1f), $"run {run}: the ball is at {machine.At(First)}");
            Assert.True(machine.At(First).Z < 0, $"run {run}: the ball left at {machine.At(First)}");
            await machine.Run.Reset();
            await machine.Run.Run();
        }
        RefusesValue("ball_diverter", "position", -.51f);
        RefusesValue("ball_diverter", "position", .51f);
    }

    [Fact]
    public void TheMarkingsArePrinted()
    {
        var up = Vector3.Transform(Vector3.UnitY, Tilt);
        AssertPrinted(godot, "ball_diverter", ("Visual/Tray/GoldStripe", Vector3.Zero, up), ("Visual/Tray/BlueStripe", Vector3.Zero, up));
    }
}
