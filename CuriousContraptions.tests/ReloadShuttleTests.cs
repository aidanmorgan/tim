using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using static CuriousContraptions.Tests.Machine;

namespace CuriousContraptions.Tests;

/// <summary>EL-217 Reload shuttle on the production Run, one test per row of its spec (docs/planning/elements/EL-217-reload-shuttle.md §5).</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class ReloadShuttleTests(NativeSceneFixture godot, ITestOutputHelper output)
{
    private const ulong Shuttle = 1, Power = 2, Command = 3, First = 4, Second = 5, Third = 6, Stop = 7, Launcher = 8, Extend = 9, Retract = 10, Eye = 11, Tally = 12, Inverter = 13;
    private const float Deck = 3f;      // the deck's top, the part's own origin
    private const float Same = .02f;    // spec §5: a pocket that reads as standing in the same place (m)
    private const float Stroke = 1.2f;

    private static WorkshopGenericInstance Placed(params (string, float)[] set) => Part("reload_shuttle", Shuttle, new(0, Deck, 0), null, set);
    private static IWorkshopInstance[] Supplies() => [Part("battery", Power, new(-5, 3, 0)), Part("battery", Command, new(-5, 5, 0))];
    private static readonly WorkshopConnection Supplied = Feed(Power, Shuttle), Commanded = Feed(Command, Shuttle, input: "AdvanceIn"), Returned = Feed(Power, Shuttle, input: "ReturnedIn");
    /// <summary>Two balls stacked over the queue's collar, one above the other.</summary>
    private static IWorkshopInstance[] Queue(string part = "ball", float radius = .34f, params (string, float)[] set) =>
        [Part(part, First, new(-.3f, Deck + .85f + radius, 0), null, set), Part(part, Second, new(-.28f, Deck + .87f + 3 * radius, 0), null, set)];

    private static float Travel(Machine machine, Vector3 home) => machine.At(Shuttle, 1).X - home.X;
    /// <summary>A ball that has gone down the drop hole.</summary>
    private static bool Fed(Machine machine, ulong ball) => machine.At(ball).Y < Deck - .5f;

    // A1, A3. With its supply and both conditions held on, it feeds the queue one ball a stroke: when the first has gone down the hole the
    // second is still above the deck, and it follows. Without the advance command, or without the supply, no ball is fed.
    [Theory]
    [InlineData("ball", .34f, true, true)]
    [InlineData("tennis", .31f, true, true)]
    [InlineData("tennis", .39f, true, true)]
    [InlineData("ball", .34f, true, false)]
    [InlineData("ball", .34f, false, true)]
    public async Task TwoQueuedBallsLeaveOnePerStroke(string part, float radius, bool powered, bool commanded)
    {
        WorkshopConnection[] wires = [Returned, .. powered ? [Supplied] : Array.Empty<WorkshopConnection>(), .. commanded ? [Commanded] : Array.Empty<WorkshopConnection>()];
        await using var machine = await Start([.. Supplies(), Placed(), .. Queue(part, radius, part == "tennis" ? [("radius", radius)] : [])], wires);
        var first = await machine.Until(6 * Hz, () => Fed(machine, First) || Fed(machine, Second));
        Assert.Equal(powered && commanded, first);
        if (!first) return;
        Assert.True(Fed(machine, First) && machine.At(Second).Y > Deck, $"the second ball is at {machine.At(Second)}");
        Assert.True(await machine.Until(10 * Hz, () => Fed(machine, Second)), $"the second ball stayed at {machine.At(Second)}");
        Assert.True(machine.At(First).Y < Deck - 2f, $"the first ball is still at {machine.At(First)}");
        output.WriteLine($"{part} {radius}: paid {machine.Paid(Power):F2} J");
    }

    // The slowest and weakest pocket feeds both balls, as does the fastest and strongest, on a default Battery.
    [Theory]
    [InlineData(.5f, 10f)]
    [InlineData(2f, 80f)]
    public async Task ItsSettingsAllFeed(float speed, float force)
    {
        await using var machine = await Start([.. Supplies(), Placed(("speed", speed), ("force", force)), .. Queue()], Supplied, Commanded, Returned);
        Assert.True(await machine.Until(15 * Hz, () => Fed(machine, Second)), $"the second ball stayed at {machine.At(Second)}");
    }

    // A1. A full queue of Bowling balls, the smallest it takes, feeds to the last (failure: a pocket so tall that the waiting balls sink behind
    // its wall and wedge it part way out).
    [Fact]
    public async Task AQueueOfBowlingBallsNeverJams()
    {
        await using var machine = await Start([.. Supplies(), Placed(), .. Queue("bowling", .28f), Part("bowling", Third, new(-.3f, Deck + .89f + 5 * .28f, 0))], Supplied, Commanded, Returned);
        Assert.True(await machine.Until(20 * Hz, () => Fed(machine, First) && Fed(machine, Second) && Fed(machine, Third)),
            $"they stand at {machine.At(First)}, {machine.At(Second)} and {machine.At(Third)}");
    }

    // A5. The interlock: with the outlet walled off the first ball stays on the pad, the pocket goes home and waits there with the second, and
    // no ball is lost.
    [Fact]
    public async Task ABlockedOutletHoldsTheNextBall()
    {
        await using var machine = await Start([.. Supplies(), Placed(), .. Queue(), Part("wall", Stop, new(2.6f, Deck - .8f, 0), Turn(Vector3.UnitY, 90))], Supplied, Commanded, Returned);
        var home = machine.At(Shuttle, 1);
        Assert.True(await machine.Until(6 * Hz, () => Fed(machine, First)), "the first ball was not fed");
        Assert.True(await machine.Until(2 * Hz, () => Travel(machine, home) < Same), "the pocket did not go home");
        await machine.Advance(8 * Hz, () => Assert.InRange(Travel(machine, home), -Same, Same)); // not even while the ball rolls back up the chute
        output.WriteLine($"first {machine.At(First)}, second {machine.At(Second)}");
        Assert.InRange(machine.At(First).Y, Deck - 1.195f + .34f - Same, Deck - 1.195f + .34f + Same); // on the pad
        Assert.InRange(machine.At(Second).Y, Deck + .34f - Same, Deck + .34f + Same);                   // on the deck, in the pocket
    }

    // A4. When the supply goes mid-stroke the pocket holds with its ball on the deck, and finishes when the supply is back. When the command
    // goes instead, the pocket takes its ball home, and feeds it when the command is back.
    [Theory]
    [InlineData(Power)]
    [InlineData(Command)]
    public async Task ACutMidStrokeLosesNoBall(ulong cut)
    {
        await using var machine = await Start([.. Supplies(), Placed(), .. Queue()], Supplied, Commanded, Returned);
        var home = machine.At(Shuttle, 1);
        Assert.True(await machine.Until(4 * Hz, () => Travel(machine, home) > .4f), "the pocket did not set out");
        await machine.Enable(cut, false);
        await machine.Advance(Hz / 4); // it stops at 8 m/s² from at most 1 m/s
        var held = Travel(machine, home);
        await machine.Advance(2 * Hz);
        var after = Travel(machine, home);
        output.WriteLine($"cut {cut}: at {held:F3} m, 2 s later {after:F3} m, first ball {machine.At(First)}");
        if (cut == Power) Assert.InRange(after, held - Same, held + Same);
        else Assert.InRange(after, -Same, Same);
        Assert.InRange(machine.At(First).Y, Deck + .34f - Same, Deck + .34f + Same);
        await machine.Enable(cut, true);
        Assert.True(await machine.Until(10 * Hz, () => Fed(machine, Second)), $"the second ball stayed at {machine.At(Second)}");
        Assert.True(Fed(machine, First));
    }

    // A2. In a machine with a Linear pusher as its launcher, it waits while the pusher is out and feeds once the pusher is back. Meanwhile the
    // second ball has settled as far into the pocket as it goes, and the heaviest balls feed as the default ones do (failure: a pocket that
    // has to lever the waiting ball up over its wall, which jams it from 4 kg).
    [Theory]
    [InlineData(1f, .34f)]
    [InlineData(6f, .32f)]
    public async Task ItWaitsForTheLauncherToReturn(float mass, float radius)
    {
        await using var machine = await Start([.. Supplies(), Placed(), .. Queue("tennis", radius, ("mass", mass), ("radius", radius)), Part("linear_pusher", Launcher, new(0, 7, -4)),
            Part("battery", Extend, new(-5, 7, 0)), Part("battery", Retract, new(-5, 9, 0), null, ("enabled", 0f))],
            Supplied, Commanded, Feed(Power, Launcher), Feed(Launcher, Shuttle, "RetractedOut", "ReturnedIn"), Feed(Extend, Launcher, input: "ExtendIn"), Feed(Retract, Launcher, input: "RetractIn"));
        var home = machine.At(Shuttle, 1);
        await machine.Advance(4 * Hz, () => Assert.InRange(Travel(machine, home), -Same, Same));
        Assert.InRange(machine.At(First).Y, Deck + radius - Same, Deck + radius + Same); // waiting in the pocket
        await machine.Enable(Extend, false);
        await machine.Enable(Retract, true);
        Assert.True(await machine.Until(6 * Hz, () => Fed(machine, First)), "it did not feed once the pusher was back");
        Assert.True(machine.At(Second).Y > Deck, $"the second ball went with it, to {machine.At(Second)}");
    }

    // A6. A Ball detector at the outlet counts the balls; at its target the Counter, through a Nor gate, takes the advance command away. With a
    // target of two, two of three balls leave; with three, all of them.
    [Theory]
    [InlineData(2f, 2)]
    [InlineData(3f, 3)]
    public async Task ACounterStopsTheFeed(float target, int fed)
    {
        // The third ball sinks slowly, so it reaches the queue when the second has gone down into it.
        await using var machine = await Start([.. Supplies(), Placed(), .. Queue(), Part("tennis", Third, new(-.3f, Deck + 11f, 0), null, ("radius", .33f), ("buoyancy", 8.3f), ("bounce", 0f), ("drag", 0f)),
            Part("ball_detector", Eye, new(2.75f, Deck - .9f, 0)), Part("counter", Tally, new(-5, 7, 0), null, ("target_count", target)), Part("electrical_nor", Inverter, new(-5, 9, 0))],
            Supplied, Returned, Signal(Eye, Tally), Feed(Command, Tally), Feed(Command, Inverter), Feed(Tally, Inverter, input: "FirstIn"), Feed(Inverter, Shuttle, input: "AdvanceIn"));
        await machine.Advance(20 * Hz);
        var gone = new[] { First, Second, Third }.Count(ball => machine.At(ball).Y < Deck - 2f); // past the detector and off the outlet
        output.WriteLine($"target {target}: {gone} balls fed; third at {machine.At(Third)}");
        Assert.Equal(fed, gone);
    }

    // The end contacts: HomeOut is on while the pocket is home, DeliveredOut while it is over the hole; each lights its own Motor in turn.
    [Fact]
    public async Task TheEndContactsReportHomeAndDelivered()
    {
        await using var machine = await Start([.. Supplies(), Placed(), Queue()[0], Part("motor", Launcher, new(-5, 7, 0)), Part("motor", Stop, new(-5, 9, 0))],
            Supplied, Commanded, Returned, Feed(Shuttle, Launcher, "HomeOut"), Feed(Shuttle, Stop, "DeliveredOut"));
        var home = machine.At(Shuttle, 1);
        var (delivered, wrong) = (0, 0);
        await machine.Advance(6 * Hz, () =>
        {
            var travel = Travel(machine, home);
            var (atHome, atHole) = (machine.Joint(Launcher).SupplyClosed, machine.Joint(Stop).SupplyClosed);
            if (atHole) delivered++;
            if (atHome && travel > .1f || atHole && travel < Stroke - .1f || atHome && atHole) wrong++;
        });
        Assert.True(delivered > 0, "DeliveredOut never closed");
        Assert.Equal(0, wrong);
        Assert.True(machine.Joint(Launcher).SupplyClosed, "HomeOut is off with the pocket home");
    }

    // A7. Reset mid-stroke brings the pocket home with no ball remembered; the saved machine feeds again.
    [Fact]
    public async Task ResetAndASaveKeepTheMachine()
    {
        var authored = Scene([.. Supplies(), Placed(("speed", 1.5f), ("force", 60f), ("minimum_mass", .5f)), .. Queue()], Supplied, Commanded, Returned);
        Assert.Equal(authored, Reloaded(authored));
        await using var machine = await Start(Reloaded(authored));
        var home = machine.At(Shuttle, 1);
        for (var run = 0; run < 2; run++)
        {
            Assert.True(await machine.Until(4 * Hz, () => Travel(machine, home) > .4f), $"run {run}: the pocket did not set out");
            await machine.Run.Reset();
            Assert.Equal(home, machine.At(Shuttle, 1));
            await machine.Run.Run();
            await machine.Advance(Hz / 8, () => Assert.InRange(Travel(machine, home), -Same, Same)); // no ball has landed yet
        }
        Assert.True(await machine.Until(6 * Hz, () => Fed(machine, First)), "it did not feed after the resets");
    }

    // A8. A signal cannot command it, a shaft cannot power it, and each setting just outside its range is refused.
    [Fact]
    public void WrongConnectionsAndSettingsAreRefused()
    {
        IWorkshopInstance[] parts = [Placed(), Part("switch", Eye, new(-4, 3, 0)), Part("motor", Launcher, new(-4, 5, 0))];
        RefusesConnection(parts, Signal(Eye, Shuttle, input: "AdvanceIn"));
        RefusesConnection(parts, new(new(Launcher), new PortId("Drive"), new(Shuttle), new PortId("PowerIn"), WorkshopConnectionDomain.Mechanical));
        foreach (var (key, low, high) in new[] { ("speed", .4f, 2.1f), ("force", 9f, 81f), ("minimum_mass", .09f, 1.1f) })
        {
            RefusesValue("reload_shuttle", key, low);
            RefusesValue("reload_shuttle", key, high);
        }
    }

    // The three lamps are printed on the deck's front edge.
    [Fact]
    public void TheMarkingsArePrinted() => AssertPrinted(godot, "reload_shuttle", ("Visual/MovingLamp", new(0, 0, .6f), Vector3.UnitZ),
        ("Visual/AboardLamp", new(0, 0, .6f), Vector3.UnitZ), ("Visual/OutletLamp", new(0, 0, .6f), Vector3.UnitZ));
}
