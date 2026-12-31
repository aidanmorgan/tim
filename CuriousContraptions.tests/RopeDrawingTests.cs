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
    /// <summary>The radius of the drawn strand.</summary>
    private const float Strand = .05f;
    /// <summary>From one wheel of a row to the next.</summary>
    private const float Apart = 1.5f;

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

    /// <summary>A loose rope over a row of wheels lies on top of each and hangs between them, also on a wheel that stands 5 cm too low for
    /// the tight rope, and in a row that climbs. failure: it is drawn as one arc from the first wheel to the last, up to .5 m deep, through or under those between, or
    /// it bends in one point of a rim and cuts 5 to 6 cm into it.</summary>
    [Theory]
    [InlineData(3, 0f, 0f)]
    [InlineData(3, .05f, 0f)]
    [InlineData(4, 0f, 0f)]
    [InlineData(5, 0f, 0f)]
    [InlineData(5, .02f, .3f)]
    public async Task ALooseRopeRestsOnEveryWheelItWasLaidOver(int wheels, float lowered, float rise)
    {
        var centres = Row(wheels, lowered).Select((centre, i) => centre + new Vector3(0, i * rise, 0)).ToArray();
        await using var world = await WorkshopIntegrationHarness.Running(Loosened(.4f, [Left, .. Pulleys(centres), Right(wheels)]));
        var ropes = (await world.Advance(1))[0].Presentation.Ropes.ToArray();
        var path = Path(ropes);

        Assert.InRange(Length(path), ropes.Sum(rope => rope.MaximumLength) - Drawn, ropes.Sum(rope => rope.MaximumLength) + Drawn);
        foreach (var centre in centres)
        {
            Assert.True(HeightAt(path, centre.X) > centre.Y, "The rope runs below the wheel.");
            Assert.InRange(path.Min(point => Vector3.Distance(point, WheelRopes.Wheel + centre)), Radius - Drawn, Radius + AtTheRim);
        }
        foreach (var (one, next) in centres.Zip(centres.Skip(1)))
            Assert.True(HeightAt(path, (one.X + next.X) / 2) < (one.Y + next.Y) / 2 + Radius - Strand, "The rope does not hang between two wheels.");
    }

    /// <summary>A rope that runs under a row hangs away from a middle wheel that stands 5 cm higher, and one that hangs .25 m deep does not
    /// reach a wheel that stands .35 m lower. failure: it is drawn up or down to a wheel that it does not touch.</summary>
    [Theory]
    [InlineData(.05f, true, .4f)]
    [InlineData(-.35f, false, .1f)]
    public async Task ALooseRopeThatDoesNotReachAWheelHangsFree(float middle, bool under, float loose)
    {
        Vector3[] centres = [default, new(Apart, middle, 0), new(2 * Apart, 0, 0)];
        var pulleys = centres.Select((at, i) => WheelRopes.Pulley((ulong)i + 2, at, under));
        var end = new Vector3(2, under ? 1 : -1, 0);
        await using var world = await WorkshopIntegrationHarness.Running(Loosened(loose,
            [WheelRopes.Anchor(1, end with { X = -2 }), .. pulleys, WheelRopes.Anchor(9, centres[^1] + end)]));
        var path = Path((await world.Advance(1))[0].Presentation.Ropes.ToArray());

        Assert.True(path.Min(point => Vector3.Distance(point, WheelRopes.Wheel + centres[1])) > Radius + Strand, "The rope is drawn on the wheel.");
        Assert.True(HeightAt(path, Apart) < HeightAt(path, Apart / 2) - .02f, "The rope does not hang deepest in the middle.");
    }

    /// <summary>A Weight falls until it has drawn .3 m of loose rope tight, over three wheels of which the middle one stands 5 cm low: the rope
    /// rests on it, lifts off and is straight. At 2.4 m/s it takes in 2 cm a tick, and by that a piece between two wheels can lose
    /// √(3/8 · 1.5 · .02) = .106 m of its depth. failure: the rope jumps from below the wheel to above it, or its length changes.</summary>
    [Fact]
    public async Task ALooseRopeIsDrawnTightWithoutAJump()
    {
        const float low = .05f, step = .106f;
        var last = 2 * Apart;
        await using var world = await WorkshopIntegrationHarness.Running(Loosened(.3f,
            [Left, .. Pulleys(Row(3, low)), WheelRopes.Weight(9, new(last + Radius, -2, 0), 4)]));
        var drawn = (await world.Advance(60)).Select(read => read.Presentation.Ropes.ToArray()).ToArray();
        float[] places = [Apart / 2, Apart, 3 * Apart / 2];
        var heights = drawn.Select(ropes => places.Select(x => HeightAt(Path(ropes), x)).ToArray()).ToArray();

        Assert.All(drawn.Where(ropes => ropes[0].State == RopeState.Slack), ropes =>
            Assert.InRange(Length(Path(ropes)), ropes.Sum(rope => rope.MaximumLength) - Drawn, ropes.Sum(rope => rope.MaximumLength) + Drawn));
        Assert.InRange(heights[0][1], Radius - low - AtTheRim, Radius - low + AtTheRim);
        Assert.InRange(heights[^1][1], Radius - AtTheRim, Radius + AtTheRim);
        Assert.All(heights.Zip(heights.Skip(1)), pair => Assert.All(pair.First.Zip(pair.Second), at => Assert.InRange(at.Second - at.First, -step, step)));
    }

    /// <summary>One wheel stands half a metre behind another, so that the rope runs across from rim to rim. With 2 mm to spare it is drawn as the
    /// tight one. failure: what the straight pieces run into the rims counts as hanging, and the rope is drawn .8 m longer at once.</summary>
    [Fact]
    public async Task ARopeThatIsHardlyLooseIsDrawnAsATightOne()
    {
        async Task<float> Drawn(float loose)
        {
            await using var world = await WorkshopIntegrationHarness.Running(Loosened(loose, [WheelRopes.Anchor(1, new(-2, -1.65f, -.16f)),
                .. Pulleys([default, new(.03f, .17f, .43f)]), WheelRopes.Anchor(9, new(1.44f, -.39f, .43f))]));
            return Length(Path((await world.Advance(1))[0].Presentation.Ropes.ToArray()));
        }
        Assert.InRange(await Drawn(.002f) - await Drawn(0), -RopeDrawingTests.Drawn, RopeDrawingTests.Drawn);
    }

    /// <summary>In the later tick the rope has lifted off a wheel on which it only rested. failure: a path halfway between the two, which goes
    /// to a place where the rope never is.</summary>
    [Fact]
    public void ARopeThatLiftsOffAWheelBetweenTwoTicksIsDrawnAsBefore()
    {
        RopeSpanRead[] earlier = [Leg(1, 1, 0, 1), Leg(2, 1, 0, 1)], later = [Leg(1, 1, 0, 2), Leg(2, 1, 0, 0)];
        Assert.Equal(earlier, RopeSpanRead.Between(earlier, later, .5f));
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

    /// <summary>The centres of wheels in one row, those between the first and the last lowered.</summary>
    private static Vector3[] Row(int wheels, float lowered) =>
        [.. Enumerable.Range(0, wheels).Select(i => new Vector3(i * Apart, i == 0 || i == wheels - 1 ? 0 : -lowered, 0))];

    private static WorkshopGenericInstance[] Pulleys(Vector3[] centres) => [.. centres.Select((at, i) => WheelRopes.Pulley((ulong)i + 2, at))];

    private static WorkshopGenericInstance Left => WheelRopes.Anchor(1, new(-2, -1, 0));
    private static WorkshopGenericInstance Right(int wheels) => WheelRopes.Anchor(9, new((wheels - 1) * Apart + 2, -1, 0));

    /// <summary>One rope through the parts, longer than it need be by <paramref name="loose"/>.</summary>
    private static WorkshopConstruction Loosened(float loose, WorkshopGenericInstance[] parts)
    {
        var machine = WheelRopes.Roped(parts);
        return machine with { Connections = new(machine.Connections.Select(leg => leg with { RopeLength = leg.RopeLength + loose / (parts.Length - 1) }).ToArray()) };
    }

    /// <summary>How high above the first wheel's centre the rope is drawn at a place along the row.</summary>
    private static float HeightAt(Vector3[] path, float x)
    {
        var at = WheelRopes.Wheel.X + x;
        var (from, to) = path.Zip(path.Skip(1)).First(piece => piece.First.X <= at && piece.Second.X >= at && piece.Second.X > piece.First.X);
        return float.Lerp(from.Y, to.Y, (at - from.X) / (to.X - from.X)) - WheelRopes.Wheel.Y;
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
