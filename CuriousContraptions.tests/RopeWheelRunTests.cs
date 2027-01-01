using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>spec-rope-wheel-plane W5, W6, W8 to W10 and W13: Weights that swing on a rope over a wheel. All places are eyes, from the centre
/// of the wheel.</summary>
public sealed class RopeWheelRunTests
{
    private const int WholeRun = 30 * 120;
    /// <summary>10 s, several swings.</summary>
    private const int Part = 10 * 120;
    /// <summary>2 cm, one unit of the page in the opening view.</summary>
    private const float Still = .02f;
    /// <summary>The Weight hangs from the left of the wheel, opposite an anchor to the right.</summary>
    private static readonly Vector3 Anchor = new(2.5f, -1, 0);

    /// <summary>A Weight that is put down under the middle of the wheel swings about its place beside it, and as wide after half a minute as
    /// one on a straight rope of like length. failure: the wheel's rope pumps the swing up or eats it.</summary>
    [Fact]
    public async Task AWeightUnderTheWheelSwingsAsLongAsOneOnAStraightRope()
    {
        var place = new Vector3(-WheelRopes.Radius, 0, 0);
        var under = new Vector3(0, -2.5f, 0);
        var wheel = await Widths(WheelRopes.Roped(WheelRopes.Anchor(1, Anchor), WheelRopes.Pulley(2, default), WheelRopes.Weight(3, under, 4)));
        var straight = await Widths(WheelRopes.Roped(WheelRopes.Anchor(1, place), WheelRopes.Weight(3, under, 4)));

        Assert.InRange(wheel.First, WheelRopes.Radius - Still, WheelRopes.Radius + Still);
        Assert.True(wheel.Last < wheel.First + Still, $"The swing grew from {wheel.First} to {wheel.Last} m.");
        Assert.True(wheel.First - wheel.Last < straight.First - straight.Last + Still,
            $"The swing fell from {wheel.First} to {wheel.Last} m, on a straight rope from {straight.First} to {straight.Last} m.");

        async Task<(float First, float Last)> Widths(WorkshopConstruction machine)
        {
            await using var world = await WorkshopIntegrationHarness.Running(machine);
            var aside = (await world.Advance(WholeRun)).Select(read => MathF.Abs(WheelRopes.LastEye(read).X - place.X)).ToArray();
            return (aside[..Part].Max(), aside[^Part..].Max());
        }
    }

    /// <summary>A Weight that swings gains nothing: what it has in height and motion never comes to 2 cm of height more than at the start.
    /// In the plane of the wheel, across it, and closely past the direction of the anchor, where the plane of the rope swings round.
    /// failure: a pull that is not the change of the rope's length throws the Weight higher than it began.</summary>
    [Theory]
    [InlineData(2.5f, -1f, 0f, -2.5f, 0f)]
    [InlineData(2.5f, -1f, -.4f, -2.5f, .8f)]
    [InlineData(.3f, -1.5f, 1.5f, -2.6f, .1f)]
    public async Task ASwingingWeightGainsNothing(float anchorX, float anchorY, float x, float y, float z)
    {
        var weight = WheelRopes.Weight(3, new(x, y, z), 4);
        await using var world = await WorkshopIntegrationHarness.Running(
            WheelRopes.Roped(WheelRopes.Anchor(1, new(anchorX, anchorY, 0)), WheelRopes.Pulley(2, default), weight));
        var reads = await world.Advance(WholeRun);
        var gained = reads.Max(read => WheelRopes.Worth(read, weight)) - WheelRopes.Worth(reads[0], weight);
        Assert.True(gained < Still, $"The Weight had {gained} m of height more than at the start.");
        Assert.True(reads.Max(read => Vector3.Distance(WheelRopes.LastEye(read), new(x, y, z))) > .5f, "The Weight did not swing.");
    }

    /// <summary>An anchor stands above the left rim and the Weight swings under the wheel: to the right its rope lies on the wheel, to the left
    /// it hangs free, as it does at the start. It comes off and lies on again more than once, always at the left for the whole Run, and nothing jerks the Weight. A
    /// pendulum at the end of its rope is never pulled by more than its weight and what its swing adds, here below three times its weight.
    /// failure: a length that jumps as the rope comes off or lies on, which is a blow of many times that in one tick.</summary>
    [Fact]
    public async Task ARopeLeavesAWheelAndLiesOnItAgainWithoutAJerk()
    {
        const float angle = 37 * MathF.PI / 180;
        var weight = WheelRopes.Weight(3, new(-4.5f * MathF.Sin(angle) - WheelRopes.Radius, 2 - 4.5f * MathF.Cos(angle), 0), 4);
        await using var world = await WorkshopIntegrationHarness.Running(
            WheelRopes.Roped(WheelRopes.Anchor(1, new(-WheelRopes.Radius, 2, 0)), WheelRopes.Pulley(2, default), weight));
        var reads = await world.Advance(WholeRun);

        var lays = reads.Select(read => read.Presentation.Ropes[0].Lay).ToArray();
        Assert.InRange(lays.Zip(lays.Skip(1)).Count(pair => pair.First.Sweep > 0 && pair.Second.Sweep == 0), 2, int.MaxValue);
        Assert.InRange(lays.Zip(lays.Skip(1)).Count(pair => pair.First.Sweep == 0 && pair.Second.Sweep > 0), 2, int.MaxValue);
        Assert.All(lays.Where(lay => lay.Sweep > 0), lay => Assert.True(WheelRopes.Side(lay).X < 0, "The rope lies on the other side of the wheel."));

        var speeds = reads.Select(read => WheelRopes.Velocity(read, weight)).ToArray();
        var jerk = speeds.Zip(speeds.Skip(1), Vector3.Distance).Max() * 120 / WheelRopes.Gravity;
        Assert.True(jerk < 3, $"The Weight was pulled at {jerk} times its weight.");
    }

    /// <summary>Four pulleys level on the grid, threaded out of their order, and a Weight that swings from the last. After 2.6 s the rope leaves a
    /// wheel, and another one that it had left then stands on one line with its two new neighbours. The Weight swings on: it goes on moving,
    /// and never has more than it began with. failure: the wheel on the line loses its direction, and the Run stops at once.</summary>
    [Fact]
    public async Task ARopeThatLeavesAWheelOfAStraightRowSwingsOn()
    {
        const int past = 320;
        var weight = WheelRopes.Weight(6, new(4.22609f, 1.2359838f, 0), 1);
        await using var world = await WorkshopIntegrationHarness.Running(WheelRopes.Roped(WheelRopes.Anchor(1, new(-1, 0, 0)),
            WheelRopes.Pulley(2, new(5, 0, 0)), WheelRopes.Pulley(3, new(3, 0, 0)), WheelRopes.Pulley(4, default),
            WheelRopes.Pulley(5, new(1.5f, 0, 0)), weight));
        var reads = await world.Advance(Part);

        var eyes = reads.Skip(past).Select(WheelRopes.LastEye).ToArray();
        Assert.True(eyes.Max(eye => eye.X) - eyes.Min(eye => eye.X) > .5f, "The Weight stopped swinging.");
        var gained = reads.Max(read => WheelRopes.Worth(read, weight)) - WheelRopes.Worth(reads[0], weight);
        Assert.True(gained < Still, $"The Weight had {gained} m of height more than at the start.");
    }

    /// <summary>8 kg draw a Weight up that hangs in front of the wheel. It crosses to the far side, and the two together never have more
    /// height and motion than at the start, so the Weight is as fast as the fall of the other explains and no faster. failure: the rope
    /// flings the Weight across the wheel with energy that nothing gave.</summary>
    [Fact]
    public async Task AWeightThatIsDrawnUpInFrontOfTheWheelCrossesItWithNoMoreThanTheFallGives()
    {
        const float mass = 4, pull = 8;
        var (heavy, light) = (WheelRopes.Weight(1, new(WheelRopes.Radius, -2, 0), pull), WheelRopes.Weight(3, new(0, -2, 1.2f), mass));
        await using var world = await WorkshopIntegrationHarness.Running(WheelRopes.Roped(heavy, WheelRopes.Pulley(2, default), light));
        var reads = await world.Advance(4 * 120);

        Assert.True(reads.Min(read => WheelRopes.LastEye(read).Z) < -.1f, "The Weight stayed in front of the wheel.");
        var energies = reads.Select(read => WheelRopes.Energy(read, (heavy, pull), (light, mass))).ToArray();
        Assert.True(energies.Max() - energies[0] < mass * WheelRopes.Gravity * Still, $"The two gained {energies.Max() - energies[0]} J.");
    }

    /// <summary>W12. 6 kg draw 4 kg up over a wheel for half a second, straight or with their eye 1 m in front of the wheel. The
    /// drawn wheel turns by the rope that passed it over the radius. failure: it turns by the way that the eye goes, or by how much of that
    /// lies in the wheel's own plane. In front of the wheel .22 m of rope pass it; the first defect turns it by .64 m, the second by .34 m.
    /// 2 cm at the rim is what a player does not see.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(1f)]
    public async Task ADrawnWheelTurnsByTheRopeThatPassesIt(float before)
    {
        var machine = WheelRopes.Roped(WheelRopes.Weight(1, new(-WheelRopes.Radius, -3, 0), 4), WheelRopes.Pulley(2, default),
            WheelRopes.Weight(3, new(WheelRopes.Radius, -1.5f, before), 6));
        await using var world = await WorkshopIntegrationHarness.Running(machine);
        var hung = world.Committed.Presentation.Ropes[0].Lay.Length;
        var read = (await world.Advance(60))[^1];
        var passed = hung - read.Presentation.Ropes[0].Lay.Length;
        Assert.True(passed > .04f, $"Only {passed} m of rope passed the wheel.");
        Assert.InRange(Assert.Single(read.Presentation.Guides.ToArray()).Angle * WheelRopes.Radius, passed - .02f, passed + .02f);
    }

    /// <summary>W13, one of the layouts that a search found: the anchor's eye stands steeply above the wheel and .55 m before it, and a Weight
    /// that is let go 1 m to the right leads the rope round the front, from over the wheel to under it. Reset lays the rope again as it lay
    /// at the start. The control swings in the plane of the wheel, and its rope stays over it. failure: Reset keeps the side of the Run,
    /// or a plain swing pulls the rope off the top.</summary>
    [Theory]
    [InlineData(30f, .5f, true)]
    [InlineData(0f, 0f, false)]
    public async Task ARopeLedRoundTheFrontSlidesUnderTheWheelAndResetLaysItOver(float aside, float before, bool under)
    {
        var turn = aside * MathF.PI / 180;
        var anchor = 2.2f * new Vector3(MathF.Cos(turn) / 2, MathF.Sqrt(3) / 2, MathF.Sin(turn) / 2);
        await using var world = await WorkshopIntegrationHarness.Running(WheelRopes.Roped(
            WheelRopes.Anchor(1, anchor), WheelRopes.Pulley(2, default), WheelRopes.Weight(3, new(1, -3, before), 4)));
        var start = world.Committed.Presentation.Ropes[0].Lay;
        Assert.True(WheelRopes.Side(start).Y > 0, "The rope starts under the middle of the wheel.");

        var lowest = (await world.Advance(Part)).Select(read => read.Presentation.Ropes[0].Lay).Where(lay => lay.Sweep > .05f).Min(lay => WheelRopes.Side(lay).Y);
        Assert.Equal(under, lowest < -.2f);

        await world.Reset();
        var again = world.Committed.Presentation.Ropes[0].Lay;
        Assert.InRange(Vector3.Distance(WheelRopes.Side(again), WheelRopes.Side(start)), 0f, .01f);
    }
}
