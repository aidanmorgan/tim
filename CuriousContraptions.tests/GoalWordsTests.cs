using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>What the page says of the goal (player-experience.md, rule 2 and "Lessons"), on the real page over the shipped engine: why a Run has
/// not solved the lesson, and the way on from one that has.</summary>
public sealed partial class FallenPartTests
{
    private const string NotSolved = "Not solved yet: ", ToBuilding = ". Press Back to building to change the machine.";

    /// <summary>N1, a goal that wants a part in another. The fixtures are moved in the lesson itself. failure: the machine stands still and the
    /// player does not learn what was missing, or the line speaks while the ball still rolls.</summary>
    [Theory]
    [InlineData(-64, 104, 0, 30, "Basketball lies on the bench, not in Basket")]
    [InlineData(40, 60, 1, 30, "Basketball lies on Basket, not in it")]
    [InlineData(152, 40, 0, 30, "Basketball fell off the bench")]
    [InlineData(-64, 104, 0, 1, "Basketball was still moving when the Run ended")]
    public Task ABallThatMissesSaysWhereItLies(int x, int y, int overturned, int seconds, string reason) => PlayLesson("first_principles", lesson =>
    {
        lesson["run_seconds"] = seconds;
        var (ball, basket) = (lesson["placements"]![0]!["instance"]!, lesson["placements"]![1]!["instance"]!);
        ball["cell"] = new JsonArray(x, y, 0);
        if (overturned == 1) basket["rotation"] = new JsonArray(0, 0, 1, 0);
    }, Unbuilt, async page =>
    {
        for (var run = 0; run < 2; run++)
        {
            await page.Run();
            Assert.DoesNotContain("solved", page.Status, StringComparison.OrdinalIgnoreCase); // control: it has only begun to fall
            await page.Until(() => page.Status.StartsWith(NotSolved, StringComparison.Ordinal));
            Assert.Equal(NotSolved + reason + ToBuilding, page.Status);
            page.Press("↶ Reset");
            await page.Until(() => page.Phase == WorkshopSimulationPhase.Building);
            Assert.DoesNotContain("solved", page.Status, StringComparison.OrdinalIgnoreCase);
        }
    });

    /// <summary>N1, a goal part that something holds up: a ball on a level Ramp, or a Balloon that hangs in the air by its rope and touches nothing.
    /// failure: the line names the bench, which the part never reached, or nothing at all.</summary>
    [Theory]
    [InlineData(false, "Basketball lies on Ramp, not in Basket")]
    [InlineData(true, "Balloon came to rest before it reached Basket")]
    public Task APartThatIsHeldUpSaysSo(bool tied, string reason) => PlayLesson("first_principles", lesson =>
    {
        Allow(lesson, "rope_anchor");
        if (!tied) return;
        var payload = lesson["placements"]![0]!["instance"]!;
        payload["part"] = "balloon";
        payload["parameters"] = new JsonObject { ["mass"] = .5f, ["radius"] = .36f, ["bounce"] = .2f, ["buoyancy"] = 11.5f, ["drag"] = .4f };
    }, lesson => tied
        ? With(Unbuilt(lesson), [PlayRun.Part("rope_anchor", 201, new(-4, 4, 0))], Rope(201, lesson.Puzzle.Goal.Body.Value, 3))
        : With(Unbuilt(lesson), [PlayRun.Part("ramp", 201, new(-4, 3, 0))]), async page =>
    {
        await page.Run();
        await page.Until(() => page.Status.StartsWith(NotSolved, StringComparison.Ordinal));
        Assert.Equal(NotSolved + reason + ToBuilding, page.Status);
    });

    /// <summary>N1, two parts with one name: the row of dominoes has a gap before the last, which is the goal's. Its name in a box and the ring of
    /// the chosen part mark it. failure: "Domino was never set off" while fallen Dominoes lie in view, or the marks stay when the words have
    /// gone. Control: the part that the player chose has the ring before the reason, and again while the line says that the machine is paused,
    /// and no name stands on the bench then.</summary>
    [Fact]
    public Task TheDominoThatIsMeantIsMarked() => PlayLesson("domino_effect", static _ => { },
        static lesson => lesson.WithoutInstance(lesson.Instances.Where(part => !part.Locked).MaxBy(part => part.Cell.X)!.Id), async page =>
    {
        var goal = page.Scene.World.Construction.Puzzle.Goal;
        await page.Run();
        page.Choose(goal.Target);
        Assert.Equal([goal.Target], page.Ringed);
        Assert.Empty(page.Named);
        await page.Until(() => page.Status.StartsWith(NotSolved, StringComparison.Ordinal));
        Assert.Equal(NotSolved + "the marked Domino was never set off" + ToBuilding, page.Status);
        Assert.Equal([goal.Body], page.Ringed);
        await page.Until(() => page.Named.Any());
        page.NamedOnlyAndClear(goal.Body, "Domino", "at rest");
        page.Press("Pause");
        await page.Until(() => page.Status.StartsWith("Paused.", StringComparison.Ordinal));
        Assert.Equal([goal.Target], page.Ringed);
        await page.Until(() => !page.Named.Any());
        page.Press("Resume");
        await page.Until(() => page.Status.StartsWith(NotSolved, StringComparison.Ordinal));
        Assert.Equal([goal.Body], page.Ringed);
        await page.Until(() => page.Named.Any());
        page.Press("↶ Reset");
        await page.Until(() => page.Phase == WorkshopSimulationPhase.Building);
        Assert.DoesNotContain(goal.Body, page.Ringed);
        await page.Until(() => !page.Named.Any());
    });

    /// <summary>N1: the name of the marked part goes with the view and the page. failure: after a turn of the view or in a small window the box
    /// stands where the part was, over the part, under the parts list or off the page, or it names a part that the page does not show. Control:
    /// in the next frame after the first, with nothing changed, it stands where it stood.</summary>
    [Fact]
    public Task TheNameOfTheMarkedPartGoesWithTheView() => PlayLesson("wind_then_release", static lesson =>
        lesson["placements"]!.AsArray().Single(part => part!["slot"]!.GetValue<string>() == "payload")!["instance"]!["cell"] = new JsonArray(-64, 20, 0),
    Unbuilt, async page =>
    {
        const string title = "Basketball";
        var goal = page.Scene.World.Construction.Puzzle.Goal;
        await page.Run();
        await page.Until(() => page.Named.Any());
        var first = page.NamedOnlyAndClear(goal.Body, title, "at rest");
        await page.Until(static () => true);
        Assert.Equal(first, page.NamedOnlyAndClear(goal.Body, title, "a frame later"));
        var places = new List<Rect2>();
        for (var turn = 1; turn <= 8; turn++)
        {
            page.Press("View ↷");
            await page.Until(static () => true);
            places.Add(page.NamedOnlyAndClear(goal.Body, title, $"turn {turn}"));
        }
        Assert.True(places.Exists(place => !place.Intersects(first)), $"first at {first}, then at {string.Join("; ", places)}");
        foreach (var size in new Vector2I[] { new(853, 480), new(720, 450) })
            await page.OnWindow(size, () => page.NamedOnlyAndClear(goal.Body, title, $"{size}"));
        // Near enough that the bench is wider than the page, the ball leaves it on the left and comes back.
        for (var step = 0; step < 6; step++) page.Press("Zoom +");
        page.Hold(Key.D);
        Assert.False(page.IsOnPage(goal.Body), "the ball is still on the page");
        Assert.StartsWith(NotSolved, page.Status, StringComparison.Ordinal);
        Assert.Empty(page.Named);
        page.Hold(Key.A);
        page.NamedOnlyAndClear(goal.Body, title, "back on the page");
    });

    /// <summary>N1, two Basketballs: the one that the goal wants lies on the bench, or has fallen off it, where no mark can be seen. failure: the
    /// other ball is taken for it, or the line speaks of a mark that is nowhere.</summary>
    [Theory]
    [InlineData(-64, "the marked Basketball lies on the bench, not in Basket", true)]
    [InlineData(152, "the Basketball that the goal needs fell off the bench", false)]
    public Task OfTwoBasketballsTheGoalsIsMeant(int x, string reason, bool marked) => PlayLesson("wind_then_release", lesson =>
        lesson["placements"]!.AsArray().Single(part => part!["slot"]!.GetValue<string>() == "payload")!["instance"]!["cell"] = new JsonArray(x, 20, 0),
    Unbuilt, async page =>
    {
        var goal = page.Scene.World.Construction.Puzzle.Goal;
        await page.Run();
        await page.Until(() => page.Status.StartsWith(NotSolved, StringComparison.Ordinal));
        Assert.Equal(NotSolved + reason + ToBuilding, page.Status);
        Assert.Equal(marked ? [goal.Body] : [], page.Ringed);
        await page.Until(static () => true);
        if (marked) page.NamedOnlyAndClear(goal.Body, "Basketball", "at rest");
        else Assert.Empty(page.Named);
    });

    /// <summary>N1 with PLAY-STRANDS R10: the reason marks one of two Basketballs, and the player clicks a rope. failure: the name and the ring of
    /// the ball stay beside the words about the rope, or the rope's name goes at once. Let go, the reason comes back with both, before any
    /// reading time is over.</summary>
    [Fact]
    public Task AStrandChosenBesideTheReasonGoesFirst() => PlayLesson("first_principles", static lesson => Allow(lesson, "rope_anchor", "weight", "ball"),
        static lesson => With(Unbuilt(lesson), [PlayRun.Part("rope_anchor", 201, new(0, 4, 0)), PlayRun.Part("weight", 202, new(0, 2, 0)),
            PlayRun.Part("ball", 203, new(6, 0, 0))], Rope(201, 202, 2)), async page =>
    {
        const string reason = NotSolved + "the marked Basketball lies on the bench, not in Basket" + ToBuilding;
        var goal = page.Scene.World.Construction.Puzzle.Goal;
        await page.Run();
        await page.Until(() => page.Status == reason && page.Named.Any());
        page.NamedOnlyAndClear(goal.Body, "Basketball", "at rest");
        page.Scene.KeepingClock = new StoppedClock();

        page.PressAt(new(0, 3, 0));
        var began = page.Scene.World.DisplaySimulationTime;
        await page.Until(() => page.Scene.World.DisplaySimulationTime.SecondsSince(began) > 2);

        Assert.StartsWith("Rope: Rope anchor to Weight.", page.Status, StringComparison.Ordinal);
        Assert.Empty(page.Named);
        Assert.DoesNotContain(goal.Body, page.Ringed); // A Rope anchor has a ring in its own shape.

        page.PressAt(new(-1.5f, 3, 0));
        await page.Until(() => page.Status == reason && page.Named.Any());
        Assert.Contains(goal.Body, page.Ringed);
        page.NamedOnlyAndClear(goal.Body, "Basketball", "after the rope is let go");
    });

    /// <summary>N1: the ball has fallen off, and then the player cuts a rope. failure: the reason takes the place of "Rope cut." at once, because
    /// the ball is gone. Control: after the reading time it comes.</summary>
    [Fact]
    public Task AfterAFallWordsStillHaveTheirReadingTime() => PlayLesson("first_principles",
        static lesson =>
        {
            Allow(lesson, "rope_anchor", "weight");
            lesson["placements"]![0]!["instance"]!["cell"] = new JsonArray(152, 40, 0);
        },
        static lesson => With(Unbuilt(lesson), [PlayRun.Part("rope_anchor", 201, new(-4, 4, 0)), PlayRun.Part("weight", 202, new(-4, 2, 0))], Rope(201, 202, 2)),
        async page =>
    {
        const string cut = "Rope cut.";
        await page.Run();
        await page.Until(() => page.Status.StartsWith(NotSolved, StringComparison.Ordinal));
        var clock = new StoppedClock();
        page.Scene.KeepingClock = clock;
        page.PressAt(new(-4, 3, 0));
        page.Press("Cut rope");
        await page.Until(() => page.Status == cut);
        var began = page.Scene.World.DisplaySimulationTime;
        await page.Until(() => page.Scene.World.DisplaySimulationTime.SecondsSince(began) > 5);
        Assert.Equal(cut, page.Status);
        clock.Now += TimeSpan.FromMinutes(1);
        await page.Until(() => page.Status == NotSolved + "Basketball fell off the bench" + ToBuilding);
    });

    /// <summary>N1: the goal's ball falls off first and the other ball after it, and then nothing moves. failure: the reason takes the place of
    /// the second fall at once, and the player never sees it. Control: after the reading time the reason comes.</summary>
    [Fact]
    public Task AFallAfterTheGoalsPartHasItsReadingTime() => PlayLesson("wind_then_release", static lesson =>
    {
        foreach (var (slot, y, z) in new[] { ("payload", 20, 0), ("striker", 112, -32) })
            lesson["placements"]!.AsArray().Single(part => part!["slot"]!.GetValue<string>() == slot)!["instance"]!["cell"] = new JsonArray(152, y, z);
    }, Unbuilt, async page =>
    {
        const string second = "Another Basketball fell off the bench, 2 so far.";
        var clock = new StoppedClock();
        page.Scene.KeepingClock = clock;
        await page.Run();
        await page.Until(() => page.Status == second);
        var began = page.Scene.World.DisplaySimulationTime;
        await page.Until(() => page.Scene.World.DisplaySimulationTime.SecondsSince(began) > 5);
        Assert.Equal(second, page.Status);
        clock.Now += TimeSpan.FromMinutes(1);
        await page.Until(() => page.Status == NotSolved + "the Basketball that the goal needs fell off the bench" + ToBuilding);
    });

    /// <summary>Lets the player of a lesson place two of each of these parts too, and connect them.</summary>
    private static void Allow(JsonNode lesson, params string[] parts)
    {
        lesson["connections_allowed"] = true;
        foreach (var part in parts)
        {
            var row = lesson["inventory"]![0]!.DeepClone();
            (row["part"], row["count"]) = (part, 2);
            lesson["inventory"]!.AsArray().Add(row);
        }
    }

    private static WorkshopConstruction With(WorkshopConstruction lesson, IWorkshopInstance[] parts, params WorkshopConnection[] connections) =>
        parts.Aggregate(lesson, static (built, part) => built.WithInstance(RuntimeTestServices.Bundle, part)) with { Connections = new(connections) };

    private static WorkshopConnection Rope(ulong from, ulong to, float length) =>
        new(new(from), new PortId("Tie"), new(to), new PortId("Tie"), WorkshopConnectionDomain.Rope, length);

    private sealed class StoppedClock : TimeProvider
    {
        public TimeSpan Now { get; set; }
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Now.Ticks;
    }

    /// <summary>N1, a goal that wants one signal after another. failure: the lamp lights and nothing says that it was too early, or why it stays
    /// dark.</summary>
    [Theory]
    [InlineData(true, false, "Impact switch was set off, but Signal lamp never came on")]
    [InlineData(false, false, "Impact switch was never set off")]
    [InlineData(true, true, "Signal lamp came on at the same moment as Impact switch, and has to come later")]
    public Task ALampThatMissesItsTurnSaysHow(bool struck, bool wired, string reason) => PlayLesson("delayed_signal", lesson =>
    {
        lesson["run_seconds"] = 6;
        if (!struck) lesson["placements"]![0]!["instance"]!["cell"] = new JsonArray(0, 64, 0); // The ball falls between the two.
    }, lesson =>
    {
        lesson = Unbuilt(lesson);
        return wired ? lesson with { Connections = new([PlayRun.Signal(lesson.Puzzle.Goal.Body.Value, lesson.Puzzle.Goal.Target.Value)]) } : lesson;
    }, async page =>
    {
        await page.Run();
        await page.Until(() => page.Status.StartsWith(NotSolved, StringComparison.Ordinal));
        Assert.Equal(NotSolved + reason + ToBuilding, page.Status);
    });

    /// <summary>N1, the same goal the other way round: the switch is struck and nothing reaches the lamp, which has to be first. failure: the
    /// line names the wrong part.</summary>
    [Fact]
    public Task ASignalThatCameWithoutTheFirstIsNamed() => PlayLesson("delayed_signal", LampFirst, Unbuilt, async page =>
    {
        await page.Run();
        await page.Until(() => page.Status.StartsWith(NotSolved, StringComparison.Ordinal));
        Assert.Equal(NotSolved + "Impact switch came on, but Signal lamp was never set off" + ToBuilding, page.Status);
    });

    /// <summary>N1, both signals come and the second too early: after half of the second that the goal asks for, or in the wrong order. The
    /// ball falls about 2.5 m onto the switch, which takes 0.71 s, and the Delay adds its own time. failure: the two times are exchanged or in
    /// ticks, at least 0.5 s beside the right ones.</summary>
    [Theory]
    [InlineData(false, .5f, 1.21f, .71f, "Signal lamp", "Impact switch", ", and Signal lamp has to follow at least 1 s later")]
    [InlineData(true, 1f, .71f, 1.71f, "Impact switch", "Signal lamp", " and has to be first")]
    public Task ASignalThatCameTooEarlySaysBothTimes(bool lampFirst, float delay, float came, float began, string second, string first, string rule) =>
        PlayLesson("delayed_signal", lesson =>
        {
            lesson["solution"]![0]!["instance"]!["parameters"]!["delay_seconds"] = delay;
            if (lampFirst) LampFirst(lesson);
        }, static lesson => lesson, async page =>
        {
            await page.Run();
            await page.Until(() => page.Status.StartsWith(NotSolved, StringComparison.Ordinal));
            var said = Regex.Match(page.Status, $@"^{NotSolved}{second} came on too early, at (?<came>\d+\.\d\d) s\. {first} was set off at (?<began>\d+\.\d\d) s{Regex.Escape(rule + ToBuilding)}$",
                RegexOptions.ExplicitCapture);
            Assert.True(said.Success, page.Status);
            Assert.Equal(came, float.Parse(said.Groups["came"].Value, CultureInfo.InvariantCulture), .1f);
            Assert.Equal(began, float.Parse(said.Groups["began"].Value, CultureInfo.InvariantCulture), .1f);
        });

    private static void LampFirst(JsonNode lesson)
    {
        var goal = lesson["goal"]!;
        (goal["source"], goal["target"], goal["minimum_seconds"]) = ("fixture_3", "fixture_2", 0);
    }

    /// <summary>N1, a goal that wants a part broken: nothing strikes the Balloon, which rises until the Run is over. failure: the clock stops and
    /// the line does not say what was missing.</summary>
    [Fact]
    public Task ABalloonThatIsNotStruckIsStillWhole() => PlayLesson("burst_of_motion", lesson => lesson["run_seconds"] = 2, Unbuilt, async page =>
    {
        await page.Run();
        await page.Until(() => page.Phase == WorkshopSimulationPhase.Completed && page.Status.StartsWith(NotSolved, StringComparison.Ordinal));
        Assert.Equal(NotSolved + "Balloon is still whole" + ToBuilding, page.Status);
    });

    /// <summary>N1, control: where nothing is asked for nothing is missing. failure: the free workshop scolds the player.</summary>
    [Fact]
    public Task TheFreeWorkshopHasNothingToSolve() => Play(PlayRun.Scene(PlayRun.Part("ball", 101, new(0, 1, 0))), async page =>
    {
        await page.Run();
        var began = page.Scene.World.DisplaySimulationTime;
        await page.Until(() =>
        {
            Assert.DoesNotContain("solved", page.Status, StringComparison.OrdinalIgnoreCase);
            return page.Scene.World.DisplaySimulationTime.SecondsSince(began) > 8;
        });
    });

    /// <summary>N1. failure: a goal of a new kind is added and its lessons end without a word.</summary>
    [Fact]
    public void EveryKindOfGoalHasItsReason() => Assert.All(Enum.GetValues<WorkshopGoalKind>(), kind => Assert.NotNull(Workshop.ReasonOf(kind)));

    /// <summary>N2. The solved lesson with a pause in it, for a timer counts while nothing moves. One press leads on, and Back to building shows the
    /// machine that solved it. failure: "Not solved yet" stands while the timer still counts, or the player must search the list for what comes
    /// next.</summary>
    [Fact]
    public async Task ASolvedLessonLeadsToTheNext()
    {
        var store = new MemoryStore();
        var lesson = new PuzzleId("delayed_signal");
        var next = PuzzleCatalogue.Playable.SkipWhile(level => level != lesson).ElementAt(1);
        await PlayLesson(lesson.Value, static _ => { }, static solution => solution, async page =>
        {
            var solution = page.Scene.World.Construction;
            await page.Run();
            Assert.False(page.Shows("Next lesson"));
            await Solved(page);
            Assert.Equal("Solved. Go on to the next lesson, or press Back to building; your machine is still there.", page.Status);
            page.Press("↶ Reset");
            await page.Until(() => page.Phase == WorkshopSimulationPhase.Building);
            Assert.False(page.Shows("Next lesson"));
            Assert.Equal(solution.Instances, page.Scene.World.Construction.Instances);

            await page.Run();
            await Solved(page);
            await page.OnWindow(new(720, 450), () =>
            {
                string[] row = ["LevelPicker", "PuzzleSolved","Next lesson", "Goal", "Menu"];
                var places = row.Select(page.Place).ToArray();
                for (var left = 1; left < row.Length; left++)
                    Assert.True(places[left - 1].End.X <= places[left].Position.X, $"{row[left]} at {places[left]} lies over {row[left - 1]} at {places[left - 1]}");
            });
            page.Press("Next lesson");
            await page.Until(() => page.Scene.Choosing.IsCompleted);
            Assert.Equal((next, WorkshopSimulationPhase.Building), (page.Scene.World.Construction.Puzzle.Id, page.Phase));
            Assert.Equal([lesson], page.Ticked);
            await page.Scene.Ticking;
        }, store);
        // N3: the tick is there after a reload, and only that one.
        await Play(PlayRun.Scene(), async page =>
        {
            await page.Scene.Ticking;
            Assert.Equal([lesson], page.Ticked);
        }, store);
    }

    /// <summary>N2. After the last lesson the page says that it was the last. failure: the button "Next lesson" leads nowhere.</summary>
    [Fact]
    public Task TheLastLessonSaysThatItWasTheLast() => PlayLesson(PuzzleCatalogue.Playable[^1].Value, static _ => { }, static solution => solution, async page =>
    {
        await page.Run();
        await Solved(page);
        Assert.Equal("Solved. That was the last lesson. Press Back to building; your machine is still there.", page.Status);
        Assert.False(page.Shows("Next lesson"));
    });

    /// <summary>N1, V1. "Saved for later" is solved after a moment in which nothing moves and no timer counts: its second Delay box has just ended,
    /// and the Wound spring lets go a tick later. The page is drawn at every tick, so it meets that moment. failure: "Not solved yet" stands there,
    /// about 2 s before the lesson is solved.</summary>
    [Fact]
    public Task AWorkingMachineIsNotCalledUnsolvedBetweenTwoSignals() => PlayLesson("saved_for_later", static _ => { }, static solution => solution, async page =>
    {
        var stoodStill = new List<ulong>();
        page.TicksPerFrame = 1;
        await page.Run();
        await page.Until(() =>
        {
            var tick = page.Scene.World.WorkshopRead.Tick.Value;
            if (tick > 0 && StandsStill(page)) stoodStill.Add(tick);
            Assert.False(page.Status.Contains(NotSolved, StringComparison.Ordinal), $"At tick {tick} the line says: {page.Status} It stood still at {string.Join(", ", stoodStill)}.");
            return page.Status.StartsWith("Solved", StringComparison.Ordinal);
        });
        Assert.True(stoodStill.Count > 0, "precondition: the page meets a tick at which nothing moves and no timer counts");
    });

    /// <summary>V2, the control of V1. A machine that has failed is told so a quarter of a second of its own time after it has come to rest, on a fast
    /// and on a slow page, and after a pause in between. Design: 0.25 s, and on the slow page at most one frame of 0.1 s more. failure: 0 s, the
    /// verdict of a moment; 0 s after a pause too, if the wait is counted in frames or on the wall clock; or a wait of half a second and more, which a player
    /// notices. Tolerance: 0.1 s.</summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(12, false)]
    [InlineData(2, true)]
    public Task AMachineThatHasFailedIsToldSoonAfterItsRest(int ticksPerFrame, bool pauses) => PlayLesson("first_principles", static _ => { }, Unbuilt, async page =>
    {
        ulong? since = null;
        page.TicksPerFrame = ticksPerFrame;
        await page.Run();
        await page.Until(() => Rests() || IsTold());
        Assert.False(IsTold(), $"At tick {page.Scene.World.WorkshopRead.Tick.Value}, as soon as nothing moves, the line says: {page.Status}");
        if (pauses)
        {
            page.Press("Pause");
            await page.Until(() => page.Phase == WorkshopSimulationPhase.Paused);
            var frames = 0;
            await page.Until(() => ++frames == 120);
            page.Press("Resume");
        }
        await page.Until(() => Rests() && IsTold());
        Assert.InRange((page.Scene.World.WorkshopRead.Tick.Value - since!.Value) / 120f, .15f, .4f);

        bool IsTold() => page.Status.StartsWith(NotSolved, StringComparison.Ordinal);
        bool Rests()
        {
            var tick = page.Scene.World.WorkshopRead.Tick.Value;
            if (tick == 0 || !StandsStill(page)) since = null;
            else since ??= tick;
            return since is not null;
        }
    });

    /// <summary>V3. Everything on the bench rests, and the line says why the goal is not reached. But a Weight has fallen over the edge on a rope of
    /// 60 m, which is taut after about 3.5 s and pulls the Balloon along that lies on the bench. failure: the line, the mark and the name go on saying
    /// that the machine has failed while it moves. Once the Balloon is gone too, the reason is told again.</summary>
    [Fact]
    public Task AReasonIsTakenBackWhenTheMachineMovesOn() => PlayWithALateWeight(async page =>
    {
        var goal = page.Scene.World.Construction.Puzzle.Goal;
        var clock = new StoppedClock();
        page.Scene.KeepingClock = clock;
        await page.Run();
        await Told();
        await page.Until(() => !StandsStill(page));
        Assert.Equal("Back to building restores the starting arrangement.", page.Status);
        Assert.Empty(page.Ringed);
        Assert.Empty(page.Named);
        await page.Until(() => page.Status.Contains("fell off the bench", StringComparison.Ordinal));
        clock.Now += TimeSpan.FromMinutes(1);
        await Told();

        async Task Told()
        {
            await page.Until(() => page.Status.StartsWith(NotSolved, StringComparison.Ordinal));
            Assert.Equal(WorkshopSimulationPhase.Running, page.Phase);
            Assert.Equal([goal.Body], page.Ringed);
            Assert.Equal(["Basketball"], page.Named);
        }
    });

    /// <summary>V5. The reason stands, the player sets a motor's speed, and the answer takes long. The page's words about the wait cover
    /// the reason, and meanwhile the rope pulls the Balloon along. failure: with the answer the reason comes back over a machine that moves.</summary>
    [Fact]
    public Task AReasonThatTheMachineHasOvertakenDoesNotComeBackAfterAWait() => PlayWithALateWeight(async page =>
    {
        await page.Run();
        page.Choose(Motor);
        await page.Until(() => page.Status.StartsWith(NotSolved, StringComparison.Ordinal));
        page.Transport.HoldNextAcknowledgement = true;
        page.Speed.Text = "7";
        page.Speed.EmitSignal(LineEdit.SignalName.TextSubmitted, "7");
        page.Transport.AnswerOverdue = true;
        await page.Until(() => page.Status.StartsWith("This takes longer than usual.", StringComparison.Ordinal));
        await page.Until(() => !StandsStill(page));

        page.Transport.AnswerOverdue = false;
        page.Transport.ReleaseAcknowledgement();
        await page.Until(() => !page.Status.StartsWith("This takes longer than usual.", StringComparison.Ordinal));
        Assert.False(StandsStill(page), "precondition: the Balloon is still on its way when the answer comes");
        await page.Until(() =>
        {
            if (!StandsStill(page)) Assert.DoesNotContain(NotSolved, page.Status, StringComparison.Ordinal);
            return page.Status.Contains("fell off the bench", StringComparison.Ordinal);
        });
    });

    private static readonly GpuBodyId Motor = new(204);

    /// <summary>A lesson that has failed and comes to rest, until a Weight that fell over the edge pulls its rope of 60 m taut and a Balloon along. A
    /// motor without power hangs above.</summary>
    private Task PlayWithALateWeight(Func<Page, Task> play) => PlayLesson("first_principles", static lesson =>
        {
            Allow(lesson, "ball", "balloon", "weight", "motor");
            lesson["placements"]![0]!["instance"]!["cell"] = new JsonArray(-64, 2, 0); // The goal's ball rests long before the rope is taut.
        },
        static lesson => With(Unbuilt(lesson), [PlayRun.Part("ball", 201, new(-7, 0, 0)), PlayRun.Part("balloon", 202, new(8, 0, 0), set: [("buoyancy", 0)]),
            PlayRun.Part("weight", 203, new(10, 2, 0)), PlayRun.Part("motor", Motor.Value, new(0, 7, 0))], Rope(202, 203, 60)), play);

    /// <summary>V4.Nothing moves and no timer counts, but a Repeating clock with power sends its next signal after 5 s. failure: about 3 s before
    /// that the line says that the machine has failed. Control: the Run is over, so nothing can happen any more, and the line says it.</summary>
    [Fact]
    public Task AClockThatWillStillTickHoldsTheReasonBack() => PlayLesson("first_principles", static lesson =>
    {
        Allow(lesson, "battery", "clock");
        lesson["run_seconds"] = 8;
    }, static lesson => With(Unbuilt(lesson), [PlayRun.Part("battery", 201, new(0, 7, 0)), PlayRun.Part("clock", 202, new(3, 7, 0), set: [("interval_seconds", 5)])],
        PlayRun.Supply(201, 202)), async page =>
    {
        var stoodStill = false;
        await page.Run();
        await page.Until(() =>
        {
            stoodStill |= page.Scene.World.WorkshopRead.Tick.Value > 0 && StandsStill(page);
            if (page.Phase == WorkshopSimulationPhase.Running) Assert.DoesNotContain(NotSolved, page.Status, StringComparison.Ordinal);
            return page.Phase == WorkshopSimulationPhase.Completed && page.Status.StartsWith(NotSolved, StringComparison.Ordinal);
        });
        Assert.True(stoodStill, "precondition: the ball comes to rest before the Run is over");
    });

    /// <summary>Whether no part on the bench moves and no timer counts in the tick that the page shows. What is 3 m below has fallen off.</summary>
    private static bool StandsStill(Page page)
    {
        var read = page.Scene.World.WorkshopRead;
        return Enumerable.Range(0, read.Bodies.Count).Select(index => read.Bodies[index]).All(body => body.Body.Cell.Y < -3 * 16 ||
                (body.Body.Velocity == default && body.AngularVelocity == default)) &&
            Enumerable.Range(0, read.Timers.Count).All(index => read.Timers[index].Phase != ActivationTimerPhase.Counting);
    }

    private static Task Solved(Page page) => page.Until(() =>
    {
        Assert.DoesNotContain(NotSolved, page.Status, StringComparison.Ordinal);
        return page.Status.StartsWith("Solved", StringComparison.Ordinal);
    });

    /// <summary>The lesson without what the player has to place.</summary>
    private static WorkshopConstruction Unbuilt(WorkshopConstruction solution) =>
        solution.Instances.Where(part => !part.Locked).Aggregate(solution, (left, part) => left.WithoutInstance(part.Id));

    /// <summary>Plays a shipped lesson, changed as the test says, with the machine that <paramref name="build"/> makes of its solution.</summary>
    private async Task PlayLesson(string id, Action<JsonNode> change, Func<WorkshopConstruction, WorkshopConstruction> build, Func<Page, Task> play,
        MemoryStore? store = null)
    {
        var content = JsonNode.Parse(await File.ReadAllTextAsync(
            Path.Combine(twodog.Engine.ResolveProjectDir(), "content/puzzles.json"), TestContext.Current.CancellationToken))!.AsArray();
        change(content.Single(lesson => lesson!["id"]!.GetValue<string>() == id)!);
        await Play(PlayRun.Scene(), async page =>
        {
            // The page installs the shipped lessons when it starts, so this one takes their place only now.
            using var catalogue = PuzzleCatalogue.Scoped(PuzzleCatalogue.ReadDefinitions(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
                content.ToJsonString()));
            await page.Scene.World.ReplaceConstruction(build(PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle,
                new(id), new(3), WorkshopCadenceSettings.Default(), new(101), new(1f))));
            await play(page);
        }, store);
    }
}
