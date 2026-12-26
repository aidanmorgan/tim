using System.Numerics;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>What the Pinball bumper's form does to a ball (CAT-015): a round body in layers on the bench, a skirt, a kick ring round a
/// post and a wide domed cap. A ball that rolls in is kicked back level from any side, a ball that lands on the cap comes off it, no ball
/// stays between the cap and the skirt, and a ball that clips the cap's edge goes mainly sideways.</summary>
public sealed class BumperShapeTests
{
    private const float Bench = -.46f, Strength = 8f;
    /// <summary>The cap is the widest layer (m).</summary>
    private const float CapRadius = .65f;
    private static readonly GpuBodyId Ball = new(1), Owner = new(2);

    /// <summary>A ball beside a Bumper that stands on the bench at the origin.</summary>
    private static async Task<List<(Vector3 At, Vector3 Speed)>> Run(string ball, Vector3 at, float strength, int ticks, params IWorkshopInstance[] more)
    {
        await using var harness = await WorkshopIntegrationHarness.Running(new(new(2), WorkshopCadenceSettings.Default(), new([
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(ball), Ball, at.X, at.Y, at.Z, 0f, 0f, 0f, 1f),
            PlacedParts.Bumper(Owner, 0f, 0f, 0f, strength), .. more])));
        await harness.Advance(ticks);
        return [.. harness.Reads.Select(read =>
        {
            Assert.True(read.Bodies.TryGet(Ball, out var row));
            var body = row.Body;
            return (new Vector3((body.Cell.X + body.Local.X) / 16f, (body.Cell.Y + body.Local.Y) / 16f, (body.Cell.Z + body.Local.Z) / 16f),
                new Vector3(body.Velocity.X, body.Velocity.Y, body.Velocity.Z));
        })];
    }

    private static float Aside(Vector3 at) => MathF.Sqrt(at.X * at.X + at.Z * at.Z);

    /// <summary>The speed right after the first kick: the first read faster than gravity and a ramp make a ball here.</summary>
    private static Vector3 Kicked(List<(Vector3 At, Vector3 Speed)> run)
    {
        var kick = run.FindIndex(read => read.Speed.Length() > .9f * Strength);
        Assert.True(kick > 0, $"no kick: the ball is at {run[^1].At}");
        return run[kick].Speed;
    }

    /// <summary>A ball rolls down a ramp to the Bumper, from several sides: it turns back at the drawn kick ring, a tube 0.05 m thick
    /// round a circle of 0.45 m, 0.28 m above the bench, and goes the way it came, along the bench. Failure excluded: an invisible shape
    /// between the cap and the skirt stops it before the ring, or a layer below the ball's middle meets it first and throws it up.</summary>
    [Theory]
    [InlineData("ball", .34f, 0f)]
    [InlineData("ball", .34f, 130f)]
    [InlineData("bowling", .28f, 30f)]
    [InlineData("tennis", .25f, 200f)]
    public async Task ABallThatRollsInIsKickedBackLevelByTheRing(string ball, float radius, float degrees)
    {
        const float slope = 12f * MathF.PI / 180f;
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * MathF.PI / 180f);
        var tilt = turn * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, slope);
        var ramp = Vector3.Transform(new(2.6f, Bench + .09f * MathF.Cos(slope) + MathF.Sin(slope), 0f), turn);
        var run = await Run(ball, Vector3.Transform(new(3.1f, Bench + .9f, 0f), turn), Strength, 480,
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ramp"), new(3), ramp.X, ramp.Y, ramp.Z, tilt.X, tilt.Y, tilt.Z, tilt.W,
                new([new(new("length"), 2f), new(new("width"), 1.3f)])));
        var first = run.FindIndex(read => Vector3.Dot(read.Speed, Vector3.Transform(Vector3.UnitX, turn)) > 1f);
        Assert.True(first > 0, "the ball is sent back");
        var sent = Vector3.Normalize(run[first].Speed);
        Assert.True(Vector3.Dot(sent, Vector3.Transform(Vector3.UnitX, turn)) > .95f, $"the ball leaves along {sent}");
        var ring = .45f + MathF.Sqrt((radius + .05f) * (radius + .05f) - (radius - .28f) * (radius - .28f));
        var nearest = run.Take(first).Min(read => Aside(read.At));
        // A ball rolls less than 0.03 m in a tick here.
        Assert.True(nearest > ring - .01f && nearest < ring + .03f, $"the ball turned back {nearest} m from the middle, the ring is at {ring} m");
    }

    /// <summary>A ball that lands on the cap beside its middle comes off it, with a kick or without one. Only a ball at dead centre may
    /// balance.</summary>
    [Theory]
    [InlineData("ball", .05f, 0f)]
    [InlineData("ball", .3f, 0f)]
    [InlineData("ball", .3f, Strength)]
    [InlineData("bowling", .05f, 0f)]
    [InlineData("bowling", .5f, 0f)]
    [InlineData("tennis", .1f, 0f)]
    [InlineData("tennis", .5f, Strength)]
    public async Task ABallThatLandsOnTheCapDoesNotStayThere(string ball, float x, float strength)
    {
        var run = await Run(ball, new(x, 1f, 0f), strength, 1200);
        Assert.True(Aside(run[^1].At) > CapRadius, $"after ten seconds the ball is still on the cap, at {run[^1].At}");
    }

    /// <summary>A ball small enough to enter between the cap and the skirt comes out again, with a kick or without one, and the Run
    /// goes on. Failure excluded: a ball held between two layers.</summary>
    [Theory]
    [InlineData("bowling", .7f, .05f, 0f)]
    [InlineData("bowling", .7f, .05f, Strength)]
    [InlineData("tennis", .65f, .05f, 0f)]
    [InlineData("tennis", .65f, .05f, Strength)]
    public async Task ABallBetweenTheCapAndTheSkirtComesOut(string ball, float x, float y, float strength)
    {
        var run = await Run(ball, new(x, y, 0f), strength, 600);
        Assert.True(Aside(run[^1].At) > CapRadius + .2f, $"after five seconds the ball is still at {run[^1].At}");
    }

    /// <summary>A ball that falls on the cap's edge, its middle outside the cap, is sent mainly sideways and outward.</summary>
    [Theory]
    [InlineData(1f, 0f)]
    [InlineData(-.6f, .8f)]
    public async Task ABallOnTheCapsEdgeIsKickedMainlySideways(float across, float deep)
    {
        var way = new Vector3(across, 0f, deep);
        var sent = Kicked(await Run("ball", way * .93f + Vector3.UnitY, Strength, 240));
        var outward = Vector3.Dot(sent, way);
        Assert.True(outward > 0f && outward > MathF.Abs(sent.Y), $"the ball leaves with {sent}");
    }
}
