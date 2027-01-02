using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.ConnectionBench;

namespace CuriousContraptions.Tests;

/// <summary>A tie holds any number of ropes, and each section between two ties is a rope of its own
/// (player-experience.md, "What a rope is").</summary>
public sealed class KnotTests
{
    private const float Mass = 4f;
    /// <summary>A part that hangs still moves less than this in metres; one that nothing holds falls 1.2 m in the half second that
    /// <see cref="Fall"/> lasts.</summary>
    private const float Still = .05f, Fell = .6f;
    private const int Fall = 60, Settle = 120;

    private static (ConnectionEnd, ConnectionEnd) Rope(ulong from, ulong to) => (At(from, "Tie"), At(to, "Tie"));

    private static Vector3 Place(WorkshopRead read, ulong part)
    {
        Assert.True(read.Bodies.TryGet(new(part), out var body));
        return new Vector3(body.Body.Cell.X + body.Body.Local.X, body.Body.Cell.Y + body.Body.Local.Y, body.Body.Cell.Z + body.Body.Local.Z) / 16f;
    }

    private static RopeTopology.Route[] Routes(WorkshopConstruction machine) => RopeTopology.Compile(machine.Connections, end =>
        DeclaredPorts.Current.Attachment(machine.Instances.Single(part => part.Id == end.Body).PartId, end.Socket));

    private static ulong[][] Parts(WorkshopConstruction machine) =>
        [.. Routes(machine).Select(route => route.Attachments.Select(end => end.Body.Value).ToArray())];

    /// <summary>S3. failure: the second rope on a weight is refused, or only one of the two holds it, and it swings away.</summary>
    [Fact]
    public async Task ManyRopesHoldOneWeightBetweenThem()
    {
        var parts = Machine(WheelRopes.Anchor(1, new(-2, 2, 0)), WheelRopes.Anchor(2, new(2, 2, 0)), WheelRopes.Weight(3, default, Mass),
            WheelRopes.Anchor(4, new(0, 3, 0)));
        var held = Joined(parts, Rope(1, 3), Rope(2, 3));
        await using var between = await WorkshopIntegrationHarness.Running(held);
        var start = Place(between.Committed, 3);
        Assert.All(await between.Advance(Settle), read => Assert.InRange(Vector3.Distance(Place(read, 3), start), 0f, Still));

        await using var alone = await WorkshopIntegrationHarness.Running(held with { Connections = held.Connections.Without(held.Connections[0]) });
        // It hangs 2 m to the left of the anchor that is left, so it swings through the place below that one.
        Assert.Contains(await alone.Advance(2 * Settle), read => Place(read, 3).X > start.X + 2f);

        await using var three = await WorkshopIntegrationHarness.Running(Joined(held, Rope(4, 3)));
        Assert.Equal(3, three.Committed.Presentation.Ropes.ToArray().Select(rope => rope.Route).Distinct().Count());
        Assert.All(await three.Advance(Settle), read => Assert.InRange(Vector3.Distance(Place(read, 3), start), 0f, Still));
    }

    /// <summary>Three ropes on one anchor: each holds its own weight. failure: the ropes on one tie are taken for one rope with one length.</summary>
    [Fact]
    public async Task OneAnchorHoldsThreeWeights()
    {
        var machine = Joined(Machine(WheelRopes.Anchor(1, default), WheelRopes.Weight(2, new(0, -1, 0), Mass), WheelRopes.Weight(3, new(0, -3, 0), Mass),
            WheelRopes.Weight(4, new(0, -5, 0), Mass)), Rope(1, 2), Rope(1, 3), Rope(1, 4));
        await using var world = await WorkshopIntegrationHarness.Running(machine);
        var start = world.Committed;
        await world.Advance(Settle);
        Assert.All(new ulong[] { 2, 3, 4 }, weight => Assert.InRange(Vector3.Distance(Place(world.Committed, weight), Place(start, weight)), 0f, Still));
        await world.Require(WorkshopCommandKind.CutRope, cut: Assert.Single(world.Committed.Presentation.Ropes.ToArray(), rope => rope.BodyB == new GpuBodyId(3)).Id);
        await world.Advance(Fall);
        Assert.True(Place(start, 3).Y - Place(world.Committed, 3).Y > Fell);
        Assert.InRange(Vector3.Distance(Place(world.Committed, 2), Place(start, 2)), 0f, Still);
        Assert.InRange(Vector3.Distance(Place(world.Committed, 4), Place(start, 4)), 0f, Still);
    }

    /// <summary>S2 in the engine, with its control S4. At a knot each section has its own length: the lower one lets go of the lower weight
    /// alone. Over a pulley the two sides share one length: the heavier goes down and the lighter up.</summary>
    [Fact]
    public async Task AWeightUnderAWeightHangsByASectionOfItsOwn()
    {
        var machine = Joined(Machine(WheelRopes.Anchor(1, default), WheelRopes.Weight(2, new(0, -1, 0), Mass), WheelRopes.Weight(3, new(0, -4, 0), Mass)),
            Rope(1, 2), Rope(2, 3));
        foreach (var (cut, upperFalls) in new[] { (0, true), (1, false) })
        {
            await using var world = await WorkshopIntegrationHarness.Running(machine);
            var start = world.Committed;
            await world.Advance(Settle);
            Assert.InRange(Vector3.Distance(Place(world.Committed, 2), Place(start, 2)), 0f, Still);
            Assert.InRange(Vector3.Distance(Place(world.Committed, 3), Place(start, 3)), 0f, Still);
            await world.Require(WorkshopCommandKind.CutRope, cut: world.Committed.Presentation.Ropes[cut].Id);
            await world.Advance(Fall);
            Assert.True(Place(start, 3).Y - Place(world.Committed, 3).Y > Fell);
            if (upperFalls) Assert.True(Place(start, 2).Y - Place(world.Committed, 2).Y > Fell);
            else Assert.InRange(Vector3.Distance(Place(world.Committed, 2), Place(start, 2)), 0f, Still);
        }

        await using var shared = await WorkshopIntegrationHarness.Running(WheelRopes.Roped(WheelRopes.Weight(1, new(-WheelRopes.Radius, -2, 0), Mass),
            WheelRopes.Pulley(2, default), WheelRopes.Weight(3, new(WheelRopes.Radius, -3, 0), Mass / 4)));
        var (heavy, light) = (Place(shared.Committed, 1).Y, Place(shared.Committed, 3).Y);
        await shared.Advance(Fall);
        Assert.True(heavy - Place(shared.Committed, 1).Y > Fell / 2);
        Assert.InRange(Place(shared.Committed, 3).Y - light, heavy - Place(shared.Committed, 1).Y - Still, heavy - Place(shared.Committed, 1).Y + Still);
    }

    /// <summary>S11. The stored answers of "A helping weight" and "The long way round" in content/puzzles.json. Both are planned lessons, which
    /// the catalogue does not open yet, so the machine is built here. They give the middle of a Weight, and its place is now that of its
    /// base: 0.16 m lower at 1 kg and 0.28 m at 4 kg. failure: the sections over the two
    /// pulleys are ropes of their own, the heavy weight hangs still, and the small load never reaches the switch above it. Control: the
    /// same machine without the middle leg, where nothing pulls the load up.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(2f)]
    public async Task ARopeLessonLightsItsLampWithItsStoredAnswer(float heavyDepth)
    {
        const ulong load = 1, left = 2, right = 3, heavy = 4, lamp = 6;
        var upsideDown = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("switch"), new(5), -2, 3.2f, 0, 0, 0, 1, 0);
        var machine = Joined(Machine(WeightTests.Placed(load, -2, .84, 0, 1),Part("pulley", left, -2, 6), Part("pulley", right, 2, 6, heavyDepth),
            WeightTests.Placed(heavy, 2, 4.72, heavyDepth, 4), upsideDown, Part("lamp", lamp, 5, 1)),
            Rope(load, left), Rope(left, right), Rope(right, heavy), (At(5, "ActivationOut"), At(lamp, "ActivationIn")));
        var middle = Assert.Single(machine.Connections, link => link.Source.Value == left && link.Target.Value == right);

        Assert.True(await Lights(machine));
        Assert.False(await Lights(machine with { Connections = machine.Connections.Without(middle) }));

        static async Task<bool> Lights(WorkshopConstruction machine)
        {
            var signal = machine.Instances.Identities[new(lamp)].Signals[new("signal")].Node;
            await using var world = await WorkshopIntegrationHarness.Running(machine);
            for (var tick = 0; tick < 1200; tick++) // 10 s.
            {
                await world.Advance(1);
                for (var i = 0; i < world.Committed.Activations.Count; i++)
                    if (world.Committed.Activations[i] is { Phase: ActivationPhase.Latched } row && row.Node == signal) return true;
            }
            return false;
        }
    }

    /// <summary>S10. failure: a machine behaves otherwise after it is laid again in another order, because its ropes are worked out in the
    /// order in which they were laid.</summary>
    [Fact]
    public async Task TheOrderOfLayingDoesNotChangeTheRopes()
    {
        var parts = Machine(WheelRopes.Anchor(1, default), WheelRopes.Weight(2, new(-3, -2, 0), Mass), WheelRopes.Weight(3, new(-3, -5, 0), Mass),
            WheelRopes.Pulley(4, new(3, 0, 0)), WheelRopes.Anchor(5, new(6, -2, 0)));
        (ConnectionEnd, ConnectionEnd)[] laid = [Rope(1, 2), Rope(1, 3), Rope(1, 4), Rope(4, 5), Rope(2, 3)];
        string[] expected = ["1-2", "1-3", "1-4-5", "2-3"];
        for (var first = 0; first < laid.Length; first++)
        {
            (ConnectionEnd, ConnectionEnd)[] turned = [.. laid[first..], .. laid[..first]];
            Assert.Equal(expected, Ropes(Joined(parts, turned)));
            Assert.Equal(expected, Ropes(Joined(parts, [.. turned.Reverse().Select(pair => (pair.Item2, pair.Item1))])));
        }

        var machine = Joined(parts, [.. laid.Reverse()]);
        var saved = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,
            WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(machine, new(49)))).Construction;
        Assert.Equal(expected, Ropes(saved));
        await using var world = await WorkshopIntegrationHarness.Running(saved);
        Assert.Equal(expected, WholeRopes(world.Committed));
        await world.Require(WorkshopCommandKind.CutRope, cut: Assert.Single(world.Committed.Presentation.Ropes.ToArray(),
            span => Named(span.BodyA.Value, span.BodyB.Value) == "1-2").Id);
        await world.Advance(Fall);
        Assert.Equal(["1-3", "1-4-5", "2-3"], WholeRopes(world.Committed));
        await world.Reset();
        Assert.Equal(expected, WholeRopes(world.Committed));

        // A rope is the parts that it goes over, told from the end with the lower number. Which rope comes first, and its own number, mean nothing.
        static string Named(params ulong[] parts) => string.Join('-', parts[0] < parts[^1] ? parts : parts.Reverse());
        static string[] Ropes(WorkshopConstruction machine) => [.. Parts(machine).Select(Named).Order(StringComparer.Ordinal)];
        static string[] WholeRopes(WorkshopRead read) => [.. read.Presentation.Ropes.ToArray().GroupBy(span => span.Route)
            .Where(rope => rope.All(span => span.Integrity == RopeIntegrity.Intact))
            .Select(rope => Named([rope.First().BodyA.Value, .. rope.Select(span => span.BodyB.Value)])).Order(StringComparer.Ordinal)];
    }

    /// <summary>The same two ties are joined once. A second rope between them that runs over a pulley is another rope.</summary>
    [Fact]
    public void TheSameTwoTiesAreJoinedOnce()
    {
        var machine = Joined(Machine(ConnectionBench.Parts("rope_anchor", "weight", "pulley")), Rope(1, 2));
        var refusal = Question(machine).Ask(new ConnectionPair(At(2, "Tie"), At(1, "Tie"))).Refusal;
        Assert.Equal(WorkshopEditRejection.AlreadyConnected, refusal?.Cause);
        Assert.Equal([machine.Connections[0]], refusal!.Connections);
        Assert.Equal([[1, 2], [1, 3, 2]], Parts(Joined(machine, Rope(1, 3), Rope(3, 2))));
    }
}
