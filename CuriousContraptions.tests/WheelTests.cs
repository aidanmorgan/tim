using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-116 Wheel on the production Run, one test per row of its spec (docs/planning/elements/EL-116-passive-wheel.md §5).</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class WheelTests(ITestOutputHelper output)
{
    private const ulong Wheel = 1, Leaning = 2, Hill = 3, Ball = 4, Stop = 5;
    private const float Radius = .3f;
    private static readonly Vector3 Foot = new(0, Bench + .02f, 0); // where a slope ends on the bench

    // W1. On the level a wheel stands and does not start by itself, and one that leans ten degrees rights itself and comes to rest.
    [Fact]
    public async Task ItStandsStillOnTheLevel()
    {
        var lean = Turn(Vector3.UnitX, 10);
        await using var machine = await Start([Part("passive_wheel", Wheel, new(0, Bench + Radius, 0)),
            Part("passive_wheel", Leaning, new(0, Bench + Radius * MathF.Cos(MathF.PI / 18) + .1f * MathF.Sin(MathF.PI / 18), 4), lean)]);
        await machine.Advance(10 * Hz);
        Assert.InRange(Vector3.Distance(machine.At(Wheel), new(0, Bench + Radius, 0)), 0f, .005f);
        Assert.InRange(machine.Spin(Wheel).Length(), 0f, .01f);
        var axle = Vector3.Transform(Vector3.UnitZ, machine.Facing(Leaning));
        output.WriteLine($"the leaning wheel stands at {machine.At(Leaning)}, its axle {axle}");
        Assert.InRange(MathF.Abs(axle.Y), 0f, .02f);
        Assert.InRange(machine.Velocity(Leaning).Length(), 0f, .01f);
    }

    // W2, W4. Down a ten-degree slope it rolls without slipping: its spin is its speed over its radius. A sixty-degree slope is steeper than
    // its tyre can grip, and it slides as it turns.
    [Theory]
    [InlineData(10f, .95f, 1.05f)]
    [InlineData(60f, 0f, .9f)]
    public async Task ItRollsDownASlope(float degrees, float least, float most)
    {
        await using var machine = await Start([Slope(Hill, Foot, degrees, 3), Part("passive_wheel", Wheel, OnSlope(Foot, degrees, 2.5f, Radius))]);
        for (var sample = 0; sample < 2; sample++)
        {
            await machine.Advance(Hz * 3 / 10);
            var (speed, rim) = (machine.Velocity(Wheel).Length(), -machine.Spin(Wheel).Z * Radius);
            output.WriteLine($"{degrees} degrees: {speed:F3} m/s, rim {rim:F3} m/s");
            Assert.True(speed > .2f, $"it only does {speed} m/s");
            Assert.InRange(rim / speed, least, most);
        }
    }

    // W3. Past the slope's foot nothing drives it: it never goes faster again, rolls on for at least a metre, and comes to rest standing.
    [Fact]
    public async Task ItCoastsToAStopOnTheBench()
    {
        await using var machine = await Start([Slope(Hill, Foot, 10, 3), Part("passive_wheel", Wheel, OnSlope(Foot, 10, 1.5f, Radius))]);
        Assert.True(await machine.Until(8 * Hz, () => machine.At(Wheel).X > .2f), $"it stands at {machine.At(Wheel)}");
        var (foot, fastest) = (machine.Velocity(Wheel).Length(), 0f);
        Assert.True(await machine.Until(30 * Hz, () => { var v = machine.Velocity(Wheel).Length(); fastest = MathF.Max(fastest, v); return v < .01f; }), "it never stops");
        output.WriteLine($"{foot:F2} m/s at the foot, stopped at {machine.At(Wheel)}");
        Assert.InRange(fastest, 0f, foot * 1.01f);
        Assert.True(machine.At(Wheel).X > 1.2f, $"it stopped at {machine.At(Wheel)}");
        Assert.InRange(machine.At(Wheel).Y, Bench + Radius - .005f, Bench + Radius + .005f);
    }

    // W5. A Basketball that rolls into a standing wheel sets it rolling, and a Wall stops the wheel without letting it in.
    [Fact]
    public async Task ABallSetsItRollingAndAWallStopsIt()
    {
        await using var machine = await Start([Slope(Hill, Foot + new Vector3(-1, 0, 0), 15, 3), Part("ball", Ball, OnSlope(Foot + new Vector3(-1, 0, 0), 15, 2, .34f)),
            Part("passive_wheel", Wheel, new(0, Bench + Radius, 0)), Part("wall", Stop, new(1.625f, Bench + 1, 0), Turn(Vector3.UnitY, 90))]);
        var (fastest, furthest) = (0f, 0f);
        await machine.Advance(10 * Hz, () => (fastest, furthest) = (MathF.Max(fastest, machine.Velocity(Wheel).X), MathF.Max(furthest, machine.At(Wheel).X)));
        output.WriteLine($"rolled at up to {fastest:F2} m/s to {furthest:F3}");
        Assert.True(fastest > .2f, $"it only did {fastest} m/s");
        Assert.InRange(furthest, 1.5f - Radius - .02f, 1.5f - Radius + .005f); // it touched the wall and stayed outside it
    }

    // W6. Reset while it rolls puts it back at rest, and the saved machine rolls again.
    [Fact]
    public async Task ResetAndASaveRepeatTheRoll()
    {
        var start = OnSlope(Foot, 10, 2.5f, Radius);
        var authored = Scene([Slope(Hill, Foot, 10, 3), Part("passive_wheel", Wheel, start)]);
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        for (var run = 0; run < 2; run++)
        {
            await machine.Advance(Hz);
            Assert.True(machine.Spin(Wheel).Length() > 1f, $"run {run}: it does not roll");
            await machine.Run.Reset();
            Assert.InRange(Vector3.Distance(machine.At(Wheel), start), 0f, .001f);
            Assert.Equal(Vector3.Zero, machine.Spin(Wheel));
            await machine.Run.Run();
        }
    }
}
