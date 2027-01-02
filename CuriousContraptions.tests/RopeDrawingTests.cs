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
    /// <summary>How far the flanks of the Pulley's groove stand out from its rim. A rope that comes in askew lies on one of them.</summary>
    private const float Flank = .04f;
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
        // In line with its wheel the rope lies on the floor of the groove.
        var lies = anchorBefore == 0f && weightBefore == 0f ? Radius : Radius + Flank;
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
            Assert.True(distances.Count(distance => distance < lies + AtTheRim) >= 3, "The rope is not drawn along the rim or the flank.");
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
    /// the tight rope, in a row that climbs, and on one far below its neighbours. failure: it is drawn as one arc from the first wheel to the
    /// last, up to .5 m deep, through or under those between, or it bends in one point of a rim and cuts 5 to 11 cm into it.
    ///
    /// The last row: with .085 m to spare the rope first meets the middle wheel and then hangs in two pieces of 4 m, up to .28 m deep. So it
    /// rests on the wheel that is .2 m low, and stays clear of the one that is .35 m low. failure: the wheels are taken as they stand in the
    /// row. A piece of 8 m hangs .38 m deep at the second wheel, and the rope is drawn down to it.</summary>
    [Theory]
    [InlineData(1.5f, .4f, new[] { 0f, 0, 0 }, new[] { RopeTouch.On, RopeTouch.On, RopeTouch.On })]
    [InlineData(1.5f, .4f, new[] { 0f, -.05f, 0 }, new[] { RopeTouch.On, RopeTouch.On, RopeTouch.On })]
    [InlineData(1.5f, .4f, new[] { 0f, 0, 0, 0 }, new[] { RopeTouch.On, RopeTouch.On, RopeTouch.On, RopeTouch.On })]
    [InlineData(1.5f, .4f, new[] { 0f, 0, 0, 0, 0 }, new[] { RopeTouch.On, RopeTouch.On, RopeTouch.On, RopeTouch.On, RopeTouch.On })]
    [InlineData(1.5f, .4f, new[] { 0f, .28f, .58f, .88f, 1.2f }, new[] { RopeTouch.On, RopeTouch.On, RopeTouch.On, RopeTouch.On, RopeTouch.On })]
    [InlineData(1.5f, 1f, new[] { 0f, -.6f, -.6f, 0 }, new[] { RopeTouch.On, RopeTouch.On, RopeTouch.On, RopeTouch.On })]
    [InlineData(2f, .085f, new[] { 0f, -.35f, 0, -.2f, 0 }, new[] { RopeTouch.On, RopeTouch.Off, RopeTouch.On, RopeTouch.On, RopeTouch.On })]
    public async Task ALooseRopeRestsOnTheWheelsThatItReaches(float apart, float loose, float[] heights, RopeTouch[] touches)
    {
        var centres = heights.Select((height, i) => new Vector3(i * apart, height, 0)).ToArray();
        await using var world = await WorkshopIntegrationHarness.Running(Loosened(loose,
            [Left, .. Pulleys(centres), WheelRopes.Anchor(9, new(centres[^1].X + 2, -1, 0))]));
        var ropes = (await world.Advance(1))[0].Presentation.Ropes.ToArray();
        var path = Path(ropes);

        Assert.InRange(Length(path), ropes.Sum(rope => rope.MaximumLength) - Drawn, ropes.Sum(rope => rope.MaximumLength) + Drawn);
        foreach (var (centre, touch) in centres.Zip(touches))
        {
            Assert.True(HeightAt(path, centre.X) > centre.Y, "The rope runs below the wheel.");
            var nearest = Nearest(path, centre);
            if (touch == RopeTouch.On) Assert.InRange(nearest, Radius - Drawn, Radius + AtTheRim);
            else Assert.True(nearest > Radius + Strand, $"The rope is drawn {nearest} m from the centre of a wheel that it does not reach.");
        }
        var rests = centres.Where((_, i) => touches[i] == RopeTouch.On).ToArray();
        foreach (var (one, next) in rests.Zip(rests.Skip(1)))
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

    /// <summary>A rope hangs just clear of two wheels .6 m below their neighbours, and one that is 1 cm longer just rests on them. A piece 4.5 m
    /// long that hangs .68 m deep sinks by 1.3 cm for that. failure: with the first touch the arcs on the outer wheels get shorter at once, and
    /// the rope between the wheels jumps by 3.9 cm; or the slack is shared by the length of the pieces, and the rope is still far above the
    /// wheels. The bound is 2.6 cm: the 1.3 cm and half the gap from there to the jump.</summary>
    [Fact]
    public async Task ARopeThatJustRestsOnAWheelIsDrawnAsOneThatJustHangsClear()
    {
        const float touching = .28f, step = .01f, sinks = .026f;
        var centres = Row(4, .6f);
        async Task<Vector3[]> Drawn(float loose)
        {
            await using var world = await WorkshopIntegrationHarness.Running(Loosened(loose, [Left, .. Pulleys(centres), Right(4)]));
            return Path((await world.Advance(1))[0].Presentation.Ropes.ToArray());
        }
        var (clear, rests) = (await Drawn(touching - step / 2), await Drawn(touching + step / 2));
        float[] places = [Apart / 2, Apart, 3 * Apart / 2, 2 * Apart, 5 * Apart / 2];

        Assert.All(centres[1..3], centre => Assert.InRange(Nearest(clear, centre), Radius + AtTheRim, Radius + .02f));
        Assert.All(centres[1..3], centre => Assert.InRange(Nearest(rests, centre), Radius - AtTheRim, Radius + AtTheRim));
        Assert.All(places, x => Assert.InRange(HeightAt(rests, x) - HeightAt(clear, x), -sinks, sinks));
    }

    /// <summary>One wheel stands half a metre behind another, so that the rope runs across from rim to rim. With 2 mm to spare it is drawn as the
    /// tight one. failure: what the straight pieces run into the rims counts as hanging, and the rope is drawn .8 m longer at once.</summary>
    [Fact]
    public async Task ARopeThatIsHardlyLooseIsDrawnAsATightOne()
    {
        static async Task<float> Drawn(float loose)
        {
            await using var world = await WorkshopIntegrationHarness.Running(Loosened(loose, [WheelRopes.Anchor(1, new(-2, -1.65f, -.16f)),
                .. Pulleys([default, new(.03f, .17f, .43f)]), WheelRopes.Anchor(9, new(1.44f, -.39f, .43f))]));
            return Length(Path((await world.Advance(1))[0].Presentation.Ropes.ToArray()));
        }
        Assert.InRange(await Drawn(.002f) - await Drawn(0), -RopeDrawingTests.Drawn, RopeDrawingTests.Drawn);
    }

    /// <summary>spec-rope-sag S1 to S4: the eye of a loose rope stands 2 cm to one side and then 2 cm to the other of the place straight
    /// below the rim, or below the other eye, in the second row also .3 m in front of the wheel. The rope hangs down from the rim to it in
    /// both, and moves no more than the eye does, 2 cm. failure: the piece stands out to one side by .2 to .8 m, and turns over to the other
    /// side between the two; or it hangs through the wheel. The bounds of 5 cm are the strand's radius.</summary>
    [Theory]
    [InlineData(true, .4f, 0f)]
    [InlineData(true, .4f, .3f)]
    [InlineData(false, 0f, 0f)]
    public async Task ALooseRopeHangsDownAndDoesNotTurnOver(bool wheel, float below, float before)
    {
        const float beside = .01f;
        async Task<Vector3[]> Hung(float x)
        {
            var end = WheelRopes.Anchor(9, new(x, -1, before));
            await using var world = await WorkshopIntegrationHarness.Running(Loosened(.8f, wheel
                ? [Left, WheelRopes.Pulley(2, default), end] : [WheelRopes.Anchor(1, new(0, Radius, 0)), end]));
            var ropes = (await world.Advance(1))[0].Presentation.Ropes.ToArray();
            var path = Path(ropes);
            Assert.InRange(Length(path), ropes.Sum(rope => rope.MaximumLength) - Drawn, ropes.Sum(rope => rope.MaximumLength) + Drawn);
            var lay = ropes[^1].Lay;
            Assert.All(RuntimeTestServices.Core.Geometry.DrawRope(ropes[^1]), point =>
                Assert.InRange(Aside(point, lay.Start, lay.End), 0f, Strand));
            if (wheel) Assert.True(Nearest(path, default) > Radius - AtTheRim, $"The rope is drawn {Nearest(path, default)} m from the centre, inside the wheel.");
            return Evenly(path);
        }
        var (one, other) = (await Hung(below + beside), await Hung(below - beside));
        Assert.All(one.Zip(other, Vector3.Distance), moved => Assert.InRange(moved, 0f, Strand));
    }

    /// <summary>spec-rope-sag S7: a loose rope carries a wheel from below. One leg, or both, runs up 1 cm to one side and then 1 cm to the
    /// other of upright; the other leg is upright, or stands far out. failure: a leg that leans in is wound once or twice more round the wheel,
    /// and the rope is drawn 1.3 to 2.7 m too long. A leg that leans in by 1 cm may hang into the wheel by that much, and as it passes upright
    /// the rope may shift by what it has to spare.</summary>
    [Theory]
    [InlineData(-Radius, false)]
    [InlineData(-1.5f, false)]
    [InlineData(-Radius, true)]
    public async Task ALooseRopeThatCarriesAWheelIsNotWoundRoundItAgain(float other, bool both)
    {
        const float beside = .01f, loose = .1f;
        async Task<Vector3[]> Hung(float outwards)
        {
            await using var world = await WorkshopIntegrationHarness.Running(Loosened(loose, [WheelRopes.Anchor(1, new(both ? other - outwards : other, 2, 0)),
                WheelRopes.Pulley(2, default, true), WheelRopes.Anchor(9, new(Radius + outwards, 2, 0))]));
            return AsLongAsItIs((await world.Advance(1))[0].Presentation.Ropes.ToArray());
        }
        var (outside, inside) = (await Hung(beside), await Hung(-beside));
        Assert.All([outside, inside], path => Assert.True(Nearest(path, default) > Radius - beside - AtTheRim, "The rope is drawn inside the wheel."));
        Assert.All(Evenly(outside).Zip(Evenly(inside), Vector3.Distance), moved => Assert.InRange(moved, 0f, loose));
    }

    /// <summary>spec-rope-sag S8: the first row has two wheels that touch, so that the piece between them has no length; the second has one
    /// nearly below the other; the third has two that touch at a slant. failure: in the first the rope has no place at all and the Run stops;
    /// in the second it is wound once more round the lower wheel, and is drawn 1 m too long; in the third the arcs take more rope than there
    /// is, .5 m.</summary>
    [Theory]
    [InlineData(-1.5f, -.7f, 0f, true, -3.5f, -1f, 1.3f, 1f)]
    [InlineData(0f, .1f, -1.4f, false, -.4f, -2f, .8f, -3.6f)]
    [InlineData(-.1f, .54f, .48f, false, -2.4f, -.3f, -1.76f, 2.88f)]
    public async Task ALooseRopeOverWheelsThatStandCloseIsDrawnAsLongAsItIs(float first, float x, float y, bool under, float fromX, float fromY, float toX, float toY)
    {
        Vector3[] centres = [new(first, 0, 0), new(x, y, 0)];
        await using var world = await WorkshopIntegrationHarness.Running(Loosened(.5f, [WheelRopes.Anchor(1, new(fromX, fromY, 0)),
            WheelRopes.Pulley(2, centres[0]), WheelRopes.Pulley(3, centres[1], under), WheelRopes.Anchor(9, new(toX, toY, 0))]));
        var path = AsLongAsItIs((await world.Advance(1))[0].Presentation.Ropes.ToArray());
        Assert.All(centres, centre => Assert.True(Nearest(path, centre) > Radius - Drawn, "The rope is drawn inside a wheel."));
    }

    /// <summary>spec-rope-sag S9: a tight rope clears one of two wheels, and a loose one comes to rest on it where the rim is steep. It runs over
    /// that wheel. failure: in the first row the place on the rim is not found, and the rope is drawn .26 m deep through the wheel; in the second
    /// the arc goes round the wrong way, and the rope passes below the wheel.</summary>
    [Theory]
    [InlineData(-.5f, .2f, .6f, -.2f, .7f, .7f, false, .7f)]
    [InlineData(-.6f, -.1f, 1.6f, -.9f, .9f, 1.2f, true, 0f)]
    public async Task ALooseRopeRunsOverAWheelThatItMeetsOnASteepRim(float fromX, float fromY, float toX, float toY, float x, float y, bool under, float over)
    {
        await using var world = await WorkshopIntegrationHarness.Running(Loosened(1.1f, [WheelRopes.Anchor(1, new(fromX, fromY, 0)),
            WheelRopes.Pulley(2, default), WheelRopes.Pulley(3, new(x, y, 0), under), WheelRopes.Anchor(9, new(toX, toY, 0))]));
        var path = AsLongAsItIs((await world.Advance(1))[0].Presentation.Ropes.ToArray());
        Assert.All([default, new Vector3(x, y, 0)], centre => Assert.True(Nearest(path, centre) > Radius - Drawn, "The rope is drawn inside a wheel."));
        var above = over > 0f ? y : 0f;
        Assert.True(path.Where(point => MathF.Abs(point.X - WheelRopes.Wheel.X - over) < .1f).Max(point => point.Y) > WheelRopes.Wheel.Y + above + Radius - Strand,
            "The rope does not run over the wheel.");
    }

    /// <summary>spec-rope-sag S6: .6 m to spare over two wheels 3 m apart, with a leg of 3 m straight down on both sides. One pull goes
    /// through the whole rope, and a leg that hangs down has nothing to bend it, so all of it hangs between the wheels: √(3/8 · 3 · .6) = .82 m
    /// deep. failure: each of the three pieces gets a third, and the middle one hangs √(3/8 · 3 · .2) = .47 m deep.</summary>
    [Fact]
    public async Task WhatARopeHasToSpareHangsBetweenTheWheelsAndNotInItsUprightLegs()
    {
        await using var world = await WorkshopIntegrationHarness.Running(Loosened(.6f, [WheelRopes.Anchor(1, new(-Radius, -3, 0)),
            .. Pulleys([default, new(3, 0, 0)]), WheelRopes.Anchor(9, new(3 + Radius, -3, 0))]));
        var path = Path((await world.Advance(1))[0].Presentation.Ropes.ToArray());
        Assert.InRange(Radius - HeightAt(path, 1.5f), .65f, .99f);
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

    /// <summary>How near to a wheel's centre the rope is drawn.</summary>
    private static float Nearest(Vector3[] path, Vector3 centre) => path.Min(point => Vector3.Distance(point, WheelRopes.Wheel + centre));

    /// <summary>How far a point lies to the side of the upright strip between two others, seen from above.</summary>
    private static float Aside(Vector3 point, Vector3 from, Vector3 to)
    {
        Vector2 at = new(point.X - from.X, point.Z - from.Z), way = new(to.X - from.X, to.Z - from.Z);
        var along = way.LengthSquared() > 0 ? Math.Clamp(Vector2.Dot(at, way) / way.LengthSquared(), 0f, 1f) : 0f;
        return Vector2.Distance(at, way * along);
    }

    /// <summary>A hundred places along a path, evenly by its length.</summary>
    private static Vector3[] Evenly(Vector3[] path)
    {
        var gaps = Length(path) / 99;
        var places = new List<Vector3> { path[0] };
        var gone = 0f;
        foreach (var (from, to) in path.Zip(path.Skip(1)))
        {
            var step = Vector3.Distance(from, to);
            for (; places.Count < 99 && places.Count * gaps <= gone + step; ) places.Add(Vector3.Lerp(from, to, (places.Count * gaps - gone) / step));
            gone += step;
        }
        return [.. places, path[^1]];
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

    /// <summary>The path of a rope, which must be drawn as long as the rope is.</summary>
    private static Vector3[] AsLongAsItIs(RopeSpanRead[] ropes)
    {
        var path = Path(ropes);
        Assert.InRange(Length(path), ropes.Sum(rope => rope.MaximumLength) - Drawn, ropes.Sum(rope => rope.MaximumLength) + Drawn);
        return path;
    }

    private static float Length(Vector3[] path) => path.Zip(path.Skip(1), Vector3.Distance).Sum();
}
