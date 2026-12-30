using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>spec-rope-wheel-plane W11: a rope over wheels is drawn where its law has it.</summary>
public sealed class RopeDrawingTests
{
    /// <summary>3 cm, W11: a little more than half the strand's radius of 5 cm.</summary>
    private const float Drawn = .03f;
    /// <summary>2 mm at the rim of a wheel, a small part of the strand's radius.</summary>
    private const float AtTheRim = .002f;
    private const float Radius = WheelRopes.Radius;

    /// <summary>A Weight of 4 kg hangs from a rope over one or two wheels after a second of the Run. In the second and the third row its eye
    /// or the anchor's stands in front of the wheel, in the third the second wheel is 2 m deeper. failure: a rope drawn to the marks on top
    /// of the wheels is .2 to .6 m shorter than the law's and runs through the wheels.</summary>
    [Theory]
    [InlineData(0f, 0f, 1)]
    [InlineData(1f, .3f, 1)]
    [InlineData(1f, 0f, 2)]
    public async Task ATightRopeIsDrawnAlongTheRimsAndAsLongAsItIs(float anchorBefore, float weightBefore, int wheels)
    {
        Vector3[] centres = wheels == 1 ? [default] : [default, new(-3, 0, -2)];
        var last = centres[^1];
        await using var world = await WorkshopIntegrationHarness.Running(WheelRopes.Roped(
            [WheelRopes.Anchor(1, new(2.5f, -1, anchorBefore)), .. centres.Select((at, i) => WheelRopes.Pulley((ulong)i + 2, at)),
                WheelRopes.Weight(9, last + new Vector3(-Radius, -2, weightBefore), 4)]));
        var ropes = (await world.Advance(120))[^1].Presentation.Ropes.ToArray();
        var path = Path(ropes);

        Assert.InRange(Length(path), ropes.Sum(rope => rope.MaximumLength) - Drawn, ropes.Sum(rope => rope.MaximumLength) + Drawn);
        foreach (var centre in centres)
        {
            var distances = path.Select(point => Vector3.Distance(point, WheelRopes.Wheel + centre)).ToArray();
            Assert.True(distances.Min() > Radius - AtTheRim, $"The rope is drawn {distances.Min()} m from the centre, inside the wheel.");
            Assert.True(distances.Count(distance => distance < Radius + AtTheRim) >= 3, "The rope is not drawn along the rim.");
        }
    }

    /// <summary>A rope that is .6 m too long hangs loose by that much, on both sides of the wheel. failure: it is drawn tight, or its slack is
    /// left out on one side.</summary>
    [Fact]
    public async Task ALooseRopeHangsBetweenTheWheelAndItsEnds()
    {
        const float loose = .6f;
        var machine = WheelRopes.Roped([WheelRopes.Anchor(1, new(2.5f, -1, 0)), WheelRopes.Pulley(2, default), WheelRopes.Anchor(3, new(-2.5f, -1, 0))]);
        machine = machine with { Connections = new(machine.Connections.Select(leg => leg with { RopeLength = leg.RopeLength + loose / 2 }).ToArray()) };
        await using var world = await WorkshopIntegrationHarness.Running(machine);
        var ropes = (await world.Advance(1))[0].Presentation.Ropes.ToArray();

        Assert.InRange(Length(Path(ropes)), ropes.Sum(rope => rope.MaximumLength) - Drawn, ropes.Sum(rope => rope.MaximumLength) + Drawn);
        Assert.All(ropes, rope => Assert.True(rope.Lay.Length > Vector3.Distance(rope.Lay.Start, rope.Lay.End) + .1f, "This side is drawn tight."));
    }

    /// <summary>Halfway between two ticks a rope is drawn halfway. failure: it stands still at the wheel while its Weight moves on.</summary>
    [Fact]
    public void BetweenTwoTicksARopeIsDrawnBetweenThem()
    {
        var (earlier, later) = (Leg(1, 1, .5f, 2), Leg(1, 1, .6f, 2.2f));
        var between = Assert.Single(RopeSpanRead.Between([earlier], [later], .5f));
        Assert.InRange(between.Lay.Sweep, .549f, .551f);
        Assert.InRange(between.Lay.Length, 2.099f, 2.101f);
        Assert.InRange(between.AttachmentA.Y, 2.099f, 2.101f);
    }

    /// <summary>A rope that has left a wheel in the later tick is drawn as it was in the earlier one, on every span, and another rope is not
    /// held back. failure: a path halfway between two different ones, which crosses the wheel or tears at it.</summary>
    [Fact]
    public void ARopeThatLeavesAWheelBetweenTwoTicksIsDrawnAsBefore()
    {
        RopeSpanRead[] earlier = [Leg(1, 1, .5f, 2), Leg(2, 1, 0, 2), Leg(3, 2, .5f, 2)], later = [Leg(1, 1, 0, 2.2f), Leg(2, 1, 0, 2.2f), Leg(3, 2, .5f, 2.2f)];
        var between = RopeSpanRead.Between(earlier, later, .5f);
        Assert.Equal(earlier[..2], between[..2]);
        Assert.InRange(between[2].Lay.Length, 2.099f, 2.101f);
    }

    /// <summary>A span that hangs from above onto the right side of a wheel at the origin and lies on it over an angle.</summary>
    private static RopeSpanRead Leg(ulong span, ulong route, float sweep, float length)
    {
        Vector3 from = new(Radius, length, 0), to = new(Radius, 0, 0);
        return new(new(span), new(route), (uint)span - 1, new(10), new(11), from, to, length, Vector3.Distance(from, to), RopeIntegrity.Intact,
            RopeState.Taut, default, new(from, to, length, default, -Vector3.UnitZ, sweep));
    }

    /// <summary>The points through which a whole rope is drawn. Each span goes on where the one before it ended.</summary>
    private static Vector3[] Path(RopeSpanRead[] ropes)
    {
        var path = new List<Vector3> { ropes[0].AttachmentA };
        foreach (var rope in ropes)
        {
            var points = RuntimeTestServices.Core.Geometry.DrawRope(rope);
            Assert.InRange(Vector3.Distance(path[^1], points[0]), 0f, AtTheRim);
            path.AddRange(points);
        }
        Assert.InRange(Vector3.Distance(path[^1], ropes[^1].AttachmentB), 0f, AtTheRim);
        return [.. path];
    }

    private static float Length(Vector3[] path) => path.Zip(path.Skip(1), Vector3.Distance).Sum();
}
