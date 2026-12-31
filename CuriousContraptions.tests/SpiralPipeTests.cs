using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-107 Spiral tube on the production Run, one test per row of its spec (docs/planning/elements/EL-107-spiral-delay-tube.md §5).</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class SpiralPipeTests(ITestOutputHelper output)
{
    private const ulong Tube = 1, Feeder = 2, Ball = 3, Above = 5, Below = 6;
    private const float Drop = 3.2f, Bore = .65f, Side = 1.025f; // from mouth to mouth, the tube's inner radius, and the mouths' distance from the middle
    private static readonly Vector3 Top = new(-.09f, 7.6f, Side), Bottom = new(.09f, 4.4f, Side), Sill = new(-.12f, 6.97f, Side);
    private static readonly WorkshopGenericInstance Placed = Part("spiral_pipe", Tube, new(0, 6, 0));

    /// <summary>Lets a ball into the top from a slope and returns how long it stays in the tube (s). It must come out through the lower mouth.</summary>
    private async Task<float> Transit(string ball, float radius, float back, params (string, float)[] set)
    {
        await using var machine = await Start([Placed, Slope(Feeder, Sill, 12, 4), Part(ball, Ball, OnSlope(Sill, 12, back, radius), null, set)]);
        var (tick, entered, speed) = (0, 0, 0f);
        Assert.True(await machine.Until(30 * Hz, () =>
        {
            tick++;
            var at = machine.At(Ball);
            if (entered == 0 && at.X > 0) (entered, speed) = (tick, machine.Velocity(Ball).Length());
            return entered != 0 && (at.X > Bottom.X && at.Y < Bottom.Y + Bore && at.Z > Side - Bore || at.Y < Bottom.Y - Bore);
        }), $"the {ball} is still in the tube at {machine.At(Ball)}");
        var end = machine.At(Ball);
        output.WriteLine($"{ball} {radius}: in at {speed:F2} m/s, {(tick - entered) / (float)Hz:F2} s, out at {end} with {machine.Velocity(Ball).Length():F2} m/s");
        // Through the mouth: inside the bore's circle, to 2 cm.
        Assert.True(new Vector2(end.Y - Bottom.Y, end.Z - Bottom.Z).Length() < Bore - radius + .02f, $"the {ball} left the tube at {end}");
        return (tick - entered) / (float)Hz;
    }

    // A1, A4. Every ball rolls all the way down inside the tube, and takes at least three times as long as a plain fall over the
    // same height, 0.81 s for 3.2 m.
    [Theory]
    [InlineData("ball", .34f)]
    [InlineData("bowling", .28f)]
    [InlineData("cannonball", .32f)]
    [InlineData("pool_ball", .2f)]
    [InlineData("tennis", .39f, 6f)]
    [InlineData("tennis", .6f, 1f)]
    public async Task EveryBallTakesTheLongWayDown(string ball, float radius, float mass = 0)
    {
        (string, float)[] set = ball == "tennis" ? [("radius", radius), ("mass", mass)] : [];
        Assert.InRange(await Transit(ball, radius, .3f, set), 3 * MathF.Sqrt(2 * Drop / 9.81f), 30f);
    }

    // A2. A ball that comes in faster is through sooner.
    [Fact]
    public async Task AFasterBallIsThroughSooner()
    {
        var (slow, fast) = (await Transit("ball", .34f, .3f), await Transit("ball", .34f, 3.5f));
        Assert.True(fast < slow - .1f, $"{fast} s against {slow} s");
    }

    // A3. A ball let go inside the upper mouth without speed still comes out below: no part of the tube is level.
    [Fact]
    public async Task ABallAtRestInTheMouthRollsDown()
    {
        await using var machine = await Start([Placed, Part("ball", Ball, new(.3f, Top.Y - Bore + .36f, Side))]);
        Assert.True(await machine.Until(30 * Hz, () => machine.At(Ball).Y < Bottom.Y - Bore), $"the ball lies at {machine.At(Ball)}");
        Assert.True(machine.At(Ball).X > Bottom.X, $"the ball left the tube at {machine.At(Ball)}");
    }

    // A4. A ball wider than the bore stays outside.
    [Fact]
    public async Task ATooLargeBallStaysOutside()
    {
        await using var machine = await Start([Placed, Slope(Feeder, Sill, 12, 4), Part("tennis", Ball, OnSlope(Sill, 12, 2, .7f), null, ("radius", .7f))]);
        await machine.Advance(6 * Hz, () => Assert.True(machine.At(Ball).X < 0 || machine.At(Ball).Y > Top.Y + Bore, $"the ball got in at {machine.At(Ball)}"));
    }

    // A5. Clear pipes joined to both mouths carry a ball in and on, past both joints.
    [Fact]
    public async Task PipesJoinBothMouths()
    {
        var (down, on) = (Turn(Vector3.UnitZ, -10), Turn(Vector3.UnitZ, -5));
        Vector3 above = Top - Vector3.Transform(new(1.89f, 0, 0), down), below = Bottom + Vector3.Transform(new(1.89f, 0, 0), on);
        await using var machine = await Start([Placed, Part("pipe", Above, above, down), Part("pipe", Below, below, on),
            Part("ball", Ball, above + Vector3.Transform(new(-1.2f, -Bore + .35f, 0), down))]);
        Assert.True(await machine.Until(30 * Hz, () => machine.At(Ball).X > Bottom.X + 3.7f), $"the ball is at {machine.At(Ball)}");
        Assert.InRange(machine.At(Ball).Y, 3f, 5f); // at the lower pipe's far mouth, not on the bench
    }

    // A6. Reset takes the ball out of the tube again, and the saved machine runs it through once more.
    [Fact]
    public async Task ResetAndASaveRepeatTheRun()
    {
        var start = new Vector3(.3f, Top.Y - Bore + .36f, Side);
        var authored = Scene([Placed, Part("ball", Ball, start)]);
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        await machine.Advance(4 * Hz);
        Assert.True(machine.At(Ball).Y < start.Y - .3f, $"the ball has only reached {machine.At(Ball)}");
        await machine.Run.Reset();
        Assert.True(Vector3.Distance(machine.At(Ball), start) < .001f, $"the ball stands at {machine.At(Ball)}");
        await machine.Run.Run();
        Assert.True(await machine.Until(30 * Hz, () => machine.At(Ball).Y < Bottom.Y - Bore), $"the ball lies at {machine.At(Ball)}");
    }
}
