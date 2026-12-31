using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-069 Hanging bucket on the production Run, one test per row of its spec (docs/planning/elements/EL-069-moving-bucket.md §5).
/// The bucket hangs over two pulleys, 2 m apart, against a Weight.</summary>
public sealed class MovingBucketTests(ITestOutputHelper output)
{
    private const ulong Bucket = 1, Left = 2, Right = 3, Load = 4, Ball = 5, Hold = 6;
    private static readonly PortId Tie = new("Tie"), TipTie = new("TipTie");
    /// <summary>Where the handle and the foot of the bucket take a rope, from its base.</summary>
    private static readonly Vector3 Handle = new(0, 1.585f, 0), Foot = new(0, .03f, .73f);
    /// <summary>Beside the handle, where every delivered ball fits between it and the rim.</summary>
    private const float Beside = .42f;

    private static Vector3 Base(float down) => WheelRopes.Wheel + new Vector3(-WheelRopes.Radius, -down, 0) - Handle;
    private static WorkshopGenericInstance Hanging(float down) => Part("hanging_bucket", Bucket, Base(down));

    /// <summary>The bucket's handle hangs so far below the wheels' middle, and the Weight on the other side.</summary>
    private static WorkshopConstruction Balance(float weight, float bucketDown, float weightDown, params IWorkshopInstance[] others)
    {
        var roped = WheelRopes.Roped(Hanging(bucketDown), WheelRopes.Pulley(Left, Vector3.Zero), WheelRopes.Pulley(Right, new(2, 0, 0)),
            WheelRopes.Weight(Load, new(2 + WheelRopes.Radius, -weightDown, 0), weight));
        return roped with { Instances = new([.. roped.Instances, .. others]) };
    }

    /// <summary>A ball just above the rim of the bucket that hangs so far down, and so far in front of its axis.</summary>
    private static WorkshopGenericInstance Above(float down, string ball, float front) => Part(ball, Ball, Base(down) + new Vector3(0, 1.25f, front));

    /// <summary>Whether the ball lies in the bucket: seen from the bucket, over its floor, inside its wall and with its middle under the rim.</summary>
    private static bool Aboard(Machine machine)
    {
        var seen = Vector3.Transform(machine.At(Ball) - machine.At(Bucket), Quaternion.Conjugate(machine.Facing(Bucket)));
        return seen.Y is > .06f and < .76f && new Vector2(seen.X, seen.Z).Length() < .6f + .2f * seen.Y;
    }

    // K1, K3, K8. A Bowling ball that drops in makes the bucket heavier than the 3 kg Weight and rides down in it. A Tennis ball does not, and a
    // ball that misses the rim changes nothing. Twice over a Reset and after a load.
    [Theory]
    [InlineData("bowling", Beside, true, true)]
    [InlineData("tennis", Beside, true, false)]
    [InlineData("bowling", 1.4f, false, false)]
    public async Task OnlyWhatDropsInWeighsOnTheRope(string ball, float front, bool aboard, bool sinks)
    {
        var authored = Balance(3, 3, 2.5f, Above(3, ball, front));
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        for (var run = 0; run < 2; run++)
        {
            var from = machine.At(Bucket).Y;
            Assert.True(await machine.Until(10 * Hz, () => sinks ? machine.At(Bucket).Y < from - 1 : machine.At(Bucket).Y > from + 1),
                $"run {run}: the bucket is at {machine.At(Bucket)}, from {from}, the ball at {machine.At(Ball)}");
            Assert.Equal(aboard, Aboard(machine));
            await machine.Run.Reset();
            await machine.Run.Run();
        }
    }

    // K2. A rope from its foot to an anchor holds the front as the bucket comes down: it turns over and the ball falls out at the top. Without
    // that rope the bucket comes down upright with the ball in it.
    [Theory]
    [InlineData("bowling", true)]
    [InlineData("ball", true)]
    [InlineData("bowling", false)]
    public async Task ARopeAtItsFootTipsItOut(string ball, bool tipped)
    {
        var hold = WheelRopes.Anchor(Hold, new Vector3(-WheelRopes.Radius, -1.5f, 0) - Handle + Foot + new Vector3(0, .8f, .5f));
        var balance = Balance(.25f, 1.5f, 4, Above(1.5f, ball, Beside), hold);
        if (tipped) balance = balance with { Connections = new([.. balance.Connections, new WorkshopConnection(new(Hold), Tie, new(Bucket), TipTie, WorkshopConnectionDomain.Rope, 1.95f)]) };
        await using var machine = await Start(balance);
        var (lowest, from) = (1f, machine.At(Bucket).Y);
        await machine.Advance(6 * Hz, () => lowest = MathF.Min(lowest, Vector3.Transform(Vector3.UnitY, machine.Facing(Bucket)).Y));
        output.WriteLine($"{ball}: axis {lowest}, bucket {machine.At(Bucket)}, ball {machine.At(Ball)}");
        Assert.Equal(!tipped, Aboard(machine));
        if (tipped)
        {
            Assert.True(lowest < .28f, $"the bucket's axis stood no lower than {lowest}"); // 74 degrees, where its wall slopes down to the rim
            Assert.InRange(machine.At(Ball).Y, Bench + .1f, Bench + .4f);
        }
        else
        {
            Assert.True(machine.At(Bucket).Y < from - 1, $"the bucket did not come down: {machine.At(Bucket)}");
            Assert.True(lowest > .9f, $"the bucket tipped by itself to {lowest}");
        }
    }

    // K11. A loaded bucket keeps its ball when it is stopped short: on the way down when the Weight meets the pulley, on the way up when the
    // Weight lands on the bench.
    [Theory]
    [InlineData("bowling", 3f, 3f, 2.5f)]
    [InlineData("bowling", 6f, 4f, 4f)]
    [InlineData("bowling", 8f, 4f, 4f)]
    [InlineData("tennis", 3f, 4f, 4f)]
    [InlineData("tennis", 8f, 4f, 4f)]
    public async Task ItKeepsItsBallWhenItStopsShort(string ball, float weight, float bucketDown, float weightDown)
    {
        await using var machine = await Start(Balance(weight, bucketDown, weightDown,
            Part(ball, Ball, Base(bucketDown) + new Vector3(0, .36f, .2f))));
        var from = machine.At(Bucket).Y;
        var fastest = 0f;
        await machine.Advance(10 * Hz, () => fastest = MathF.Max(fastest, machine.Velocity(Bucket).Length()));
        output.WriteLine($"{ball} against {weight} kg: bucket from {from} to {machine.At(Bucket)}, fastest {fastest} m/s, ball {machine.At(Ball)}");
        Assert.True(MathF.Abs(machine.At(Bucket).Y - from) > 1, $"the bucket is still at {machine.At(Bucket)}");
        Assert.InRange(machine.Velocity(Bucket).Length(), 0f, .5f);
        Assert.True(Aboard(machine), $"the ball is at {machine.At(Ball)}, the bucket at {machine.At(Bucket)}");
    }

    // K4. The rim lets in every delivered ball beside the handle; one 1.6 m across lies on top.
    [Theory]
    [InlineData("ball", .34f, true)]
    [InlineData("bowling", .28f, true)]
    [InlineData("tennis", .25f, true)]
    [InlineData("tennis", .8f, false)]
    public async Task OnlyABallThatFitsGoesIn(string ball, float radius, bool fits)
    {
        await using var machine = await Start([Part("hanging_bucket", Bucket, new(0, Bench, 0)),
            Part(ball, Ball, new(0, Bench + 1.7f + radius, fits ? Beside : 0), null, ball == "tennis" ? [("radius", radius)] : [])]);
        await machine.Advance(5 * Hz);
        output.WriteLine($"{ball} {radius}: ball {machine.At(Ball)}, bucket {machine.At(Bucket)}");
        Assert.Equal(fits, Aboard(machine));
    }

    // K5. Hung from an anchor by its handle, it hangs straight and comes to rest.
    [Fact]
    public async Task ItHangsUpright()
    {
        await using var machine = await Start(WheelRopes.Roped(WheelRopes.Anchor(Hold, new(-WheelRopes.Radius, 0, 0)), Hanging(1)));
        var at = machine.At(Bucket);
        await machine.Advance(5 * Hz);
        Assert.InRange(Vector3.Distance(machine.At(Bucket), at), 0f, .05f);
        Assert.True(Vector3.Transform(Vector3.UnitY, machine.Facing(Bucket)).Y > MathF.Cos(3 * MathF.PI / 180), $"it hangs at {machine.Facing(Bucket)}");
    }

    // K6. On the bench it stands still on its base; laid on its side it comes to rest.
    [Theory]
    [InlineData(0f)]
    [InlineData(90f)]
    public async Task ItComesToRestOnTheBench(float tilt)
    {
        await using var machine = await Start([Part("hanging_bucket", Bucket, new(0, Bench + (tilt > 0 ? .9f : 0), 0), Turn(Vector3.UnitX, tilt))]);
        await machine.Advance(20 * Hz);
        var at = machine.At(Bucket);
        await machine.Advance(3 * Hz);
        Assert.InRange(Vector3.Distance(machine.At(Bucket), at), 0f, .01f);
    }

    // K9. Its two sockets take a rope and nothing else.
    [Theory]
    [InlineData("Tie")]
    [InlineData("TipTie")]
    public void ItsSocketsTakeOnlyARope(string socket) =>
        RefusesConnection([Part("hanging_bucket", Bucket, new(0, 2, 0)), Part("battery", Load, new(3, 2, 0))], Feed(Load, Bucket, input: socket));
}
