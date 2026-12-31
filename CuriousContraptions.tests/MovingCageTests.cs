using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-070 Cage on the production Run, one test per row of its spec (docs/planning/elements/EL-070-moving-cage.md §5).</summary>
public sealed class MovingCageTests(ITestOutputHelper output)
{
    private const ulong Cage = 1, Left = 2, Right = 3, Load = 4, Ball = 5, Hold = 6, Ground = 7;
    /// <summary>The top of the cage's floor, and where its ring takes the rope.</summary>
    private const float Floor = .06f, Ring = 1.17f;

    private static WorkshopGenericInstance Placed(Vector3 at, Quaternion? turn = null, float opening = 0) => Part("moving_cage", Cage, at, turn, ("door_opening", opening));

    /// <summary>Whether the ball's middle lies between the cage's floor, roof, sides and gate.</summary>
    private static bool Inside(Machine machine)
    {
        var seen = Vector3.Transform(machine.At(Ball) - machine.At(Cage), Quaternion.Conjugate(machine.Facing(Cage)));
        return seen.Y is > Floor and < .94f && MathF.Abs(seen.X) < .55f && seen.Z is > -.55f and < .6f;
    }

    // C1, C8. A Basketball in the cage makes it heavier than the 3 kg Weight, and it carries the ball down. Empty, it goes up. Twice over a
    // Reset and after a load.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheBallInsideWeighsOnTheRope(bool loaded)
    {
        var at = WheelRopes.Wheel + new Vector3(-WheelRopes.Radius, -2.5f - Ring, 0);
        var roped = WheelRopes.Roped(Placed(at), WheelRopes.Pulley(Left, Vector3.Zero), WheelRopes.Pulley(Right, new(2, 0, 0)),
            WheelRopes.Weight(Load, new(2 + WheelRopes.Radius, -2.5f, 0), 3));
        var ball = Part("ball", Ball, at + new Vector3(0, Floor + .342f, 0) + (loaded ? Vector3.Zero : new(0, -1, 2)));
        var authored = roped with { Instances = new([.. roped.Instances, ball]) };
        await using var machine = await Start(Reloaded(authored));
        for (var run = 0; run < 2; run++)
        {
            Assert.True(await machine.Until(10 * Hz, () =>
            {
                Assert.Equal(loaded, Inside(machine));
                return loaded ? machine.At(Cage).Y < at.Y - 1 : machine.At(Cage).Y > at.Y + 1;
            }), $"run {run}: the cage is at {machine.At(Cage)}");
            await machine.Run.Reset();
            await machine.Run.Run();
        }
    }

    // C11. A loaded cage keeps its ball when it is stopped short, down or up, with its gate shut and raised.
    [Theory]
    [InlineData(2f, 0f)]
    [InlineData(2f, .9f)]
    [InlineData(8f, 0f)]
    [InlineData(8f, .9f)]
    public async Task ItKeepsItsBallWhenItStopsShort(float weight, float opening)
    {
        var down = weight < 3 ? 3f : 4f;
        var at = WheelRopes.Wheel + new Vector3(-WheelRopes.Radius, -down - Ring, 0);
        var roped = WheelRopes.Roped(Placed(at, null, opening), WheelRopes.Pulley(Left, Vector3.Zero), WheelRopes.Pulley(Right, new(2, 0, 0)),
            WheelRopes.Weight(Load, new(2 + WheelRopes.Radius, weight < 3 ? -2.5f : -4f, 0), weight));
        await using var machine = await Start(roped with { Instances = new([.. roped.Instances, Part("ball", Ball, at + new Vector3(0, Floor + .342f, 0))]) });
        var fastest = 0f;
        await machine.Advance(10 * Hz, () => fastest = MathF.Max(fastest, machine.Velocity(Cage).Length()));
        output.WriteLine($"{weight} kg, open {opening}: cage from {at} to {machine.At(Cage)}, fastest {fastest} m/s, ball {machine.At(Ball)}");
        Assert.True(MathF.Abs(machine.At(Cage).Y - at.Y) > 1, $"the cage is still at {machine.At(Cage)}");
        Assert.InRange(machine.Velocity(Cage).Length(), 0f, .5f);
        Assert.True(Inside(machine), $"the ball is at {machine.At(Ball)}, the cage at {machine.At(Cage)}");
    }

    // C2. On a slope that falls towards its gate, a ball rolls out when the gate is raised, and stays when it is shut or not far enough open.
    [Theory]
    [InlineData(.9f, true)]
    [InlineData(.6f, true)]
    [InlineData(.3f, false)]
    [InlineData(0f, false)]
    public async Task ARaisedGateLetsTheBallOut(float opening, bool leaves)
    {
        var end = new Vector3(0, Bench + 1, 0);
        var turn = Turn(Vector3.UnitZ, -12) * Turn(Vector3.UnitY, 90); // the gate looks down the slope
        Vector3 On(float up) => OnSlope(end, 12, 2, up);
        await using var machine = await Start([Slope(Ground, end, 12, 4), Placed(On(0), turn, opening), Part("bowling", Ball, On(Floor + .281f))]);
        Assert.Equal(leaves, await machine.Until(6 * Hz, () => machine.At(Ball).X > .5f));
        output.WriteLine($"open {opening}: ball {machine.At(Ball)}, cage {machine.At(Cage)}");
        Assert.Equal(!leaves, Inside(machine));
        Assert.True(machine.At(Cage).X < -1.5f, $"the cage slid to {machine.At(Cage)}");
    }

    // C3. A ball thinner than the gap between two bars, 0.25 m, falls out of a cage that lies on its side over nothing; a thicker one stays.
    [Theory]
    [InlineData(.1f, false)]
    [InlineData(.15f, true)]
    [InlineData(.25f, true)]
    public async Task OnlyBallsThinnerThanTheGapSlipOut(float radius, bool stays)
    {
        var side = Turn(Vector3.UnitZ, 90);
        IWorkshopInstance[] parts =
        [
            Part("wall", 10, new(-.1f, Bench + 1, -.8f), null, ("width", 3), ("height", .4f), ("thickness", .4f)),
            Part("wall", 11, new(-.1f, Bench + 1, .8f), null, ("width", 3), ("height", .4f), ("thickness", .4f)),
            Placed(new(.5f, Bench + 1.82f, 0), side), Part("tennis", Ball, new(0, Bench + 1.82f, .15f), null, ("radius", radius))
        ];
        await using var machine = await Start(parts);
        await machine.Advance(4 * Hz);
        output.WriteLine($"{radius}: ball {machine.At(Ball)}, cage {machine.At(Cage)}");
        Assert.Equal(stays, Inside(machine));
        if (!stays) Assert.True(machine.At(Ball).Y < Bench + 1, $"the ball left the cage but not downwards: {machine.At(Ball)}"); // the lowest bars lie 1.2 m up
    }

    // C4. A ball that rolls against a barred side stops there; the same ball rolls in at the open gate.
    [Theory]
    [InlineData(0f, false)]
    [InlineData(-90f, true)]
    public async Task OnlyTheGateLetsABallIn(float turn, bool enters)
    {
        var end = new Vector3(-1, Bench + .2f, 0);
        await using var machine = await Start([Slope(Ground, end, 20, 4), Part("bowling", Ball, OnSlope(end, 20, 3, .28f)),
            Placed(new(0, Bench, 0), Turn(Vector3.UnitY, turn), .9f), Part("wall", 10, new(.8f, Bench + 1, 0), Turn(Vector3.UnitY, 90), ("width", 2), ("height", 2))]);
        var nearest = float.MaxValue;
        var entered = await machine.Until(5 * Hz, () =>
        {
            nearest = MathF.Min(nearest, MathF.Abs(machine.At(Ball).X - machine.At(Cage).X));
            return Inside(machine);
        });
        output.WriteLine($"turn {turn}: ball {machine.At(Ball)}, cage {machine.At(Cage)}, nearest {nearest}");
        Assert.Equal(enters, entered);
        Assert.InRange(nearest, 0f, .95f); // it came to the cage: half its depth, the ball's radius and 7 cm
    }

    // C5. Hung from an anchor by its ring it hangs level, whether the gate is shut or raised.
    [Theory]
    [InlineData(0f)]
    [InlineData(.9f)]
    public async Task ItHangsLevel(float opening)
    {
        var at = WheelRopes.Wheel + new Vector3(0, -2 - Ring, 0);
        await using var machine = await Start(WheelRopes.Roped(WheelRopes.Anchor(Hold, Vector3.Zero), Placed(at, null, opening)));
        await machine.Advance(5 * Hz);
        Assert.InRange(Vector3.Distance(machine.At(Cage), at), 0f, .05f);
        Assert.True(Vector3.Transform(Vector3.UnitY, machine.Facing(Cage)).Y > MathF.Cos(3 * MathF.PI / 180), $"it hangs at {machine.Facing(Cage)}");
    }

    // C7, C9. An opening outside its range is refused, and so is a wire at the rope's socket.
    [Fact]
    public void WrongSettingsAndConnectionsAreRefused()
    {
        RefusesValue("moving_cage", "door_opening", -.01f);
        RefusesValue("moving_cage", "door_opening", .91f);
        RefusesConnection([Placed(new(0, 2, 0)), Part("battery", Load, new(3, 2, 0))], Feed(Load, Cage, input: "Tie"));
    }
}
