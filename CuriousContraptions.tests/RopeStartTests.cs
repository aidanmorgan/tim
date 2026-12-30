using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>A rope at the start of a Run: it pulls nothing in by itself, whatever length is stored with it, and still holds, lifts and
/// hangs loose as a rope does.</summary>
public sealed class RopeStartTests
{
    private static readonly PortId Tie = new("Tie");
    private static readonly float Bench = WorkshopConstruction.WorkbenchSurface.Value;
    /// <summary>2 cm, one unit of the page in the opening view: a player who looks away and back sees the same picture.</summary>
    private const float Still = .02f;
    private const int WholeRun = 30 * 120;

    private static WorkshopGenericInstance Part(string id, ulong body, Vector3 at) =>
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new(id), new(body), at.X, at.Y, at.Z, 0, 0, 0, 1);
    private static WorkshopGenericInstance Weight(ulong body, Vector3 at, float mass) => WeightTests.Placed(body, at.X, at.Y, at.Z, mass);
    private static Vector3 Eye(WorkshopGenericInstance part, Vector3 at) => at + DeclaredPorts.Current.LocalPosition(part, Tie);

    /// <summary>One rope through the parts in their order, stored with <paramref name="share"/> of its way.</summary>
    private static WorkshopConstruction Roped(float share, params WorkshopGenericInstance[] parts)
    {
        var instances = new WorkshopInstances(parts.Cast<IWorkshopInstance>().ToArray());
        var links = parts.Zip(parts.Skip(1), (from, to) =>
            new WorkshopConnection(from.Id, Tie, to.Id, Tie, WorkshopConnectionDomain.Rope, 1f)).ToArray();
        var route = Assert.Single(RopeTopology.Compile(links, end =>
            DeclaredPorts.Current.Attachment(parts.Single(part => part.Id == end.Body).PartId, end.Socket)));
        var ways = RopeSections.Ways(RuntimeTestServices.Core.Geometry, instances, route);
        return new(new(2), WorkshopCadenceSettings.Default(), instances,
            Connections: new(route.Spans.Select((span, leg) => span with { RopeLength = share * ways[leg] }).ToArray()));
    }

    private static Vector3 LastEye(WorkshopRead read) => read.Presentation.Ropes.ToArray()[^1].AttachmentB;

    private static async Task AssertStill(WorkshopConstruction machine, Vector3 eye)
    {
        await using var world = await WorkshopIntegrationHarness.Running(machine);
        var moved = (await world.Advance(WholeRun)).Max(read => Vector3.Distance(LastEye(read), eye));
        Assert.True(moved < Still, $"Nothing pulls the Weight, yet its eye moved {moved} m.");
    }

    /// <summary>A Weight on the bench, roped over a pulley to an anchor beside it, for a whole Run. With the straight measure of its legs
    /// the rope was 0.17 to 1.4 m short here and drew the Weight in by that. The share is that of the stored length in the way: too short,
    /// as short as fits, loose. The last row is the control without a pulley.</summary>
    [Theory]
    [InlineData(.5f, .5f, true)]
    [InlineData(.5f, 1f, true)]
    [InlineData(.5f, 1.2f, true)]
    [InlineData(1f, .5f, true)]
    [InlineData(-.5f, .5f, true)]
    [InlineData(0f, .5f, true)]
    [InlineData(.5f, .5f, false)]
    public async Task AWeightThatNothingPullsStaysOnTheBench(float x, float share, bool wheel)
    {
        var anchor = Part("rope_anchor", 1, new(3, Bench + .4f, 0));
        var at = new Vector3(x, Bench, 1.3f);
        var weight = Weight(3, at, 4);
        await AssertStill(wheel ? Roped(share, anchor, Part("pulley", 2, new(0, Bench + .45f, 0)), weight) : Roped(share, anchor, weight), Eye(weight, at));
    }

    /// <summary>A Weight that hangs from the side of a pulley, its rope tied to an anchor lower down. It was lifted by 0.25 m.</summary>
    [Theory]
    [InlineData(.5f)]
    [InlineData(1f)]
    public async Task AHangingWeightStaysWhereItWasPut(float share)
    {
        var (machine, eye) = Hanging(share);
        await AssertStill(machine, eye);
    }

    /// <summary>A Weight hangs opposite its anchor. Here the anchor's eye stands .6 m in front of the groove, so the Weight, put down beside
    /// the wheel, swings about the place behind it: .4 m from the centre, away from the anchor. For a whole Run it swings no wider than it
    /// began, and the middle of its swing, over the first and over the last 10 s (three swings), is that place: it does not creep.</summary>
    [Fact]
    public async Task AWeightSwingsToOppositeAnAnchorInFrontOfTheWheel()
    {
        const float groove = .12f, before = .6f;
        var at = new Vector3(-.4f, Bench + .7f, groove);
        var weight = Weight(3, at, 4);
        var machine = Roped(1f, Part("rope_anchor", 1, new(2.2f, Bench + .3f, groove + before - .18f)), Part("pulley", 2, new(0, Bench + 3, 0)), weight);
        var opposite = new Vector2(0, groove) - .4f * Vector2.Normalize(new(2.2f, before));
        await using var world = await WorkshopIntegrationHarness.Running(machine);
        var places = (await world.Advance(WholeRun)).Select(read => new Vector2(LastEye(read).X, LastEye(read).Z)).ToArray();
        var widest = Vector2.Distance(new(Eye(weight, at).X, Eye(weight, at).Z), opposite);
        Assert.True(places.Max(place => Vector2.Distance(place, opposite)) < widest + Still, "The Weight swings wider than it began.");
        foreach (var part in new[] { places[..1200], places[^1200..] })
            Assert.InRange(Vector2.Distance(part.Aggregate(Vector2.Zero, (sum, place) => sum + place) / part.Length, opposite), 0f, Still);
    }

    /// <summary>The control to it: a rope that is stored longer keeps that length, so the Weight falls by the difference and is held
    /// there. 5 cm is the measure of a held fall; a rope cut to its way would not let it fall at all.</summary>
    [Fact]
    public async Task ALongerRopeLetsTheWeightFallByTheDifference()
    {
        const float longer = .4f;
        var (machine, eye) = Hanging(1f);
        var last = machine.Connections[^1];
        machine = machine with { Connections = machine.Connections.Without(last).With(last with { RopeLength = last.RopeLength + longer }) };
        await using var world = await WorkshopIntegrationHarness.Running(machine);
        Assert.InRange(eye.Y - LastEye((await world.Advance(1200))[^1]).Y, longer - .05f, longer + .05f);
    }

    /// <summary>The eye of the anchor stands .18 m before it, so both eyes are at the depth of the wheel's groove, .12 m: a Weight hangs
    /// opposite its anchor and would swing if the anchor stood in front.</summary>
    private static (WorkshopConstruction Machine, Vector3 Eye) Hanging(float share)
    {
        var at = new Vector3(-.4f, Bench + .7f, .12f);
        var weight = Weight(3, at, 4);
        return (Roped(share, Part("rope_anchor", 1, new(2.2f, Bench + .3f, -.06f)), Part("pulley", 2, new(0, Bench + 3, 0)), weight), Eye(weight, at));
    }

    /// <summary>A heavy end lifts a light one by the length that it falls itself, also where the stored rope is too short, and over a second
    /// wheel that stands deeper than the first.</summary>
    [Theory]
    [InlineData(.5f, 0f)]
    [InlineData(1f, 0f)]
    [InlineData(1f, 2f)]
    public async Task AHeavyEndPullsALightOneUpByAsMuchAsItFalls(float share, float deeper)
    {
        Vector3 heavyAt = new(-2.4f, 3.5f, 0), lightAt = new(2.4f, 2, -deeper);
        var (heavy, light) = (Weight(1, heavyAt, 4), Weight(4, lightAt, 1));
        await using var world = await WorkshopIntegrationHarness.Running(
            Roped(share, heavy, Part("pulley", 2, new(-2, 6, -.12f)), Part("pulley", 3, new(2, 6, -.12f - deeper)), light));
        var end = (await world.Advance(60))[^1];
        var fallen = Eye(heavy, heavyAt).Y - end.Presentation.Ropes.ToArray()[0].AttachmentA.Y;
        var risen = LastEye(end).Y - Eye(light, lightAt).Y;
        Assert.True(fallen > .2f, $"The heavy end fell only {fallen} m.");
        Assert.InRange(risen, fallen - .05f, fallen + .05f);
    }

    /// <summary>A machine that was saved with a rope shorter than its way loads and runs, and its stored lengths stay as they were.</summary>
    [Fact]
    public async Task ASavedRopeShorterThanItsWayRunsAndKeepsItsStoredLength()
    {
        var core = RuntimeTestServices.Core;
        var machine = Roped(.5f, Part("rope_anchor", 1, new(-2, 2, 0)), Part("pulley", 2, new(0, 5, 0)), Part("rope_anchor", 3, new(2, 3, 0)));
        var loaded = WorkshopSaveCodec.Decode(core.Codecs.Commands, core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,
            WorkshopSaveCodec.Encode(core.Supply, RuntimeTestServices.Bundle, new(machine, new(4)))).Construction;
        await using var world = await WorkshopIntegrationHarness.Running(loaded);
        await world.Advance(2);
        Assert.All(world.Committed.Presentation.Ropes.ToArray(), rope => Assert.Equal(RopeIntegrity.Intact, rope.Integrity));
        Assert.Equal(machine.Connections, world.Construction.Connections);
    }

    /// <summary>A stored leg has 0.05 to 200 m, but a way can lie outside of that: 3 cm from an eye to the wheel beside it, 211 m from
    /// one corner of the workshop to the other. Such a machine starts all the same.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALegWhoseWayIsOutsideTheLimitsStarts(bool far)
    {
        var wheel = far ? new Vector3(60, 60, 60) : new(0, 5, 0);
        Vector3 besideTheEye = new(0, 0, .18f), groove = new(0, .4f, .12f);
        var first = far ? new Vector3(-62, -62, -62) : wheel + groove - new Vector3(.03f, 0, 0);
        var machine = Roped(1f, Part("rope_anchor", 1, first - besideTheEye), Part("pulley", 2, wheel),
            Part("rope_anchor", 3, wheel + groove + new Vector3(3, 0, 0) - besideTheEye));
        machine = machine with { Connections = new(machine.Connections.Select(link => link with { RopeLength = 1f }).ToArray()) };
        await using var world = await WorkshopIntegrationHarness.Running(machine);
        await world.Advance(2);
        Assert.Equal([RopeIntegrity.Intact, RopeIntegrity.Intact], world.Committed.Presentation.Ropes.ToArray().Select(rope => rope.Integrity));
    }
}
