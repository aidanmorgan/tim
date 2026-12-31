using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>A load on a rope over a wheel at the right edge of the bench, 8.5 m from its middle. The wheel stands 3 m above the bench, so
/// that a load hangs free beside it.</summary>
public sealed class RopeBenchEdgeTests
{
    private const float Edge = 8.5f;
    private const int Part = 10 * 120;
    /// <summary>2 cm, one unit of the page in the opening view.</summary>
    private const float Still = .02f;
    /// <summary>5 cm, the measure of a held fall in this game's rope tests.</summary>
    private const float Held = .05f;
    /// <summary>From the wheel of <see cref="WheelRopes"/>, which is 6 m above the middle of the bench.</summary>
    private static readonly Vector3 Centre = new(8.8f, -3, 0);

    /// <summary>A Weight hangs with its body beside the bench and its eye .1 m above the top. Let go 1.6 m further out it swings in against
    /// the side.
    /// failure: it passes into the bench or the rope gives way, or the blow and the rope together throw it higher than it began.</summary>
    [Fact]
    public async Task ALoadThatSwingsAgainstTheSideOfTheBenchIsTurnedBack()
    {
        var (reads, weight) = await Run(Centre + new Vector3(2, -2.4f, 0), 0);
        var eyes = reads.Select(read => WheelRopes.LastEye(read).X).ToArray();
        Assert.True(eyes.Min() < Centre.X + .2f, "The Weight did not swing in to the bench.");
        Assert.True(eyes.Min() > Edge, $"The Weight's middle came to {eyes.Min()} m, into the bench.");
        Assert.True(reads.Max(read => WheelRopes.Worth(read, weight)) < WheelRopes.Worth(reads[0], weight) + Still, "The Weight gained height or speed.");
    }

    /// <summary>A Weight that stands with its middle past the edge tips over it, falls by the slack of its rope and hangs. failure: the bench
    /// goes on in the air, or the rope does not hold what fell off.</summary>
    [Fact]
    public async Task ALoadThatFallsOverTheEdgeIsHeldByItsRope()
    {
        // The eye of a 4 kg Weight is .5771 m above its foot.
        const float loose = 1.5f, eye = .5771f;
        var standing = new Vector3(Edge + .1f, eye - 6, 0);
        var (reads, _) = await Run(standing, loose);
        var fallen = standing.Y - WheelRopes.LastEye(reads[^1]).Y;
        Assert.True(fallen > loose / 2, $"The Weight fell only {fallen} m.");
    }

    /// <summary>A 4 kg Weight on a rope that is longer than its way by <paramref name="loose"/>, for 10 s. The rope never gives by more than
    /// the measure of a held fall.</summary>
    private static async Task<(WorkshopRead[] Reads, WorkshopGenericInstance Weight)> Run(Vector3 eye, float loose)
    {
        var weight = WheelRopes.Weight(3, eye, 4);
        var machine = WheelRopes.Roped(WheelRopes.Anchor(1, Centre + new Vector3(-2.5f, -1, 0)), WheelRopes.Pulley(2, Centre), weight);
        var last = machine.Connections[^1];
        machine = machine with { Connections = machine.Connections.Without(last).With(last with { RopeLength = last.RopeLength + loose }) };
        await using var world = await WorkshopIntegrationHarness.Running(machine);
        WorkshopRead[] reads = [.. await world.Advance(Part)];
        Assert.All(reads, read =>
        {
            var ropes = read.Presentation.Ropes.ToArray();
            var path = ropes.Sum(rope => Vector3.Distance(rope.Lay.Start, rope.Lay.End) + WheelRopes.Radius * rope.Lay.Sweep);
            Assert.True(path < ropes.Sum(rope => rope.MaximumLength) + Held, $"The rope is {path} m long.");
        });
        return (reads, weight);
    }
}
