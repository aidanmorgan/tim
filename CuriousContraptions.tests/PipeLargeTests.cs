using System.Numerics;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-102 Large clear pipe on the production Run, one test per row of its spec
/// (docs/planning/elements/EL-102-large-bore-ball-pipe.md §5). A tennis ball of a chosen radius stands for a big ball. The joining rows are
/// in <see cref="TubeMouthSnapTests"/>.</summary>
public sealed class PipeLargeTests(ITestOutputHelper output)
{
    private const ulong Pipe = 1, Next = 2, Cargo = 3;
    private const float Bore = 1f, Reach = .14f;
    /// <summary>What a ball may sink into the wall before a player sees it.</summary>
    private const float Sunk = .02f;

    private static WorkshopGenericInstance Ball(float radius, Vector3 at) => Part("tennis", Cargo, at, null, ("radius", radius));
    /// <summary>How far the ball's middle is along the pipe from the pipe's middle, and how far off its axis.</summary>
    private static (float Along, float Off) In(Machine machine, Vector3 middle, Quaternion turn)
    {
        var local = Vector3.Transform(machine.At(Cargo) - middle, Quaternion.Conjugate(turn));
        return (local.X, new Vector2(local.Y, local.Z).Length());
    }

    // A1, A2, A3. Dropped onto the mouth of an upright pipe, a ball 1.6 m across falls through the large pipe and lies on top of the Clear
    // pipe; one 2.2 m across lies on top of the large pipe; and a Basketball's size falls through both.
    [Theory]
    [InlineData("pipe_large", .8f, true)]
    [InlineData("pipe_large", 1.1f, false)]
    [InlineData("pipe", .8f, false)]
    [InlineData("pipe", .34f, true)]
    public async Task OnlyABallNarrowerThanTheBoreGoesIn(string pipe, float radius, bool through)
    {
        var middle = new Vector3(0, 5.5f, 0);
        await using var machine = await Start([Part(pipe, Pipe, middle, Turn(Vector3.UnitZ, -90)), Ball(radius, middle + new Vector3(0, 2.1f + radius, 0))]);
        await machine.Advance(5 * Hz);
        output.WriteLine($"the ball is at {machine.At(Cargo)}");
        if (through) Assert.True(machine.At(Cargo).Y < middle.Y - 1.94f, $"the ball is at {machine.At(Cargo)}");
        else Assert.True(machine.At(Cargo).Y > middle.Y + 1.94f, $"the ball is at {machine.At(Cargo)}");
    }

    // A4. In a pipe that slopes 10 degrees, balls of every size roll along the wall and out at the lower mouth, at every length.
    [Theory]
    [InlineData("tennis", .25f, 2f)]
    [InlineData("bowling", .28f, 3.6f)]
    [InlineData("ball", .34f, 8f)]
    public async Task BallsRollOutAtEveryLength(string ball, float radius, float length)
    {
        var turn = Turn(Vector3.UnitZ, -10);
        var middle = new Vector3(0, 4, 0);
        await using var machine = await Start([Part("pipe_large", Pipe, middle, turn, ("length", length)),
            Part(ball, Cargo, middle + Vector3.Transform(new(-length / 2 + .2f, -(Bore - radius - .01f), 0), turn))]);
        await RollsOut(machine, middle, turn, length, radius);
    }

    // A5. A ball 1.6 m across rolls through two joined pipes without catching at the joint, again after a Reset and after a load.
    [Fact]
    public async Task ABigBallCrossesTheJointOfTwoPipes()
    {
        const float length = 3.6f, radius = .8f;
        var turn = Turn(Vector3.UnitZ, -10);
        var middle = new Vector3(-2, 5, 0);
        var second = middle + Vector3.Transform(new(length + 2 * Reach, 0, 0), turn);
        var authored = Scene([Part("pipe_large", Pipe, middle, turn), Part("pipe_large", Next, second, turn),
            Ball(radius, middle + Vector3.Transform(new(-length / 2 + .2f, -(Bore - radius - .01f), 0), turn))]);
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        for (var run = 0; run < 2; run++)
        {
            await RollsOut(machine, second, turn, length, radius);
            await machine.Run.Reset();
            await machine.Run.Run();
        }
    }

    // A7. A length outside its range is refused.
    [Fact]
    public void WrongLengthsAreRefused()
    {
        RefusesValue("pipe_large", "length", 1.9f);
        RefusesValue("pipe_large", "length", 8.1f);
    }

    private static async Task RollsOut(Machine machine, Vector3 middle, Quaternion turn, float length, float radius)
    {
        var farthest = 0f;
        Assert.True(await machine.Until(15 * Hz, () =>
        {
            var (along, off) = In(machine, middle, turn);
            if (along < length / 2) farthest = MathF.Max(farthest, off);
            return along > length / 2 + Reach;
        }), $"the ball is at {machine.At(Cargo)}");
        Assert.InRange(farthest, 0f, Bore - radius + Sunk);
    }
}
