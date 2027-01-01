using System.Text.Json.Nodes;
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

    /// <summary>N1, a goal that wants one signal after another. failure: the lamp lights and nothing says that it was too early, or why it stays
    /// dark.</summary>
    [Theory]
    [InlineData(true, false, "Impact switch was set off, but Signal lamp never came on")]
    [InlineData(false, false, "Impact switch was never set off")]
    [InlineData(true, true, "Signal lamp came on too early, at ")]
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
        Assert.StartsWith(NotSolved + reason, page.Status, StringComparison.Ordinal);
        Assert.EndsWith(wired ? "s, and Signal lamp has to follow at least 1 s later" + ToBuilding : ToBuilding, page.Status, StringComparison.Ordinal);
    });

    /// <summary>N1, the same goal the other way round, with no time between the two. failure: the order is the wrong way round and the line
    /// names the wrong part.</summary>
    [Theory]
    [InlineData(false, "Impact switch came on, but Signal lamp was never set off")]
    [InlineData(true, "Impact switch came on too early, at ")]
    public Task TwoSignalsInTheWrongOrderAreNamed(bool wired, string reason) => PlayLesson("delayed_signal", static lesson =>
    {
        var goal = lesson["goal"]!;
        (goal["source"], goal["target"], goal["minimum_seconds"]) = ("fixture_3", "fixture_2", 0);
    }, lesson => wired ? lesson : Unbuilt(lesson), async page =>
    {
        await page.Run();
        await page.Until(() => page.Status.StartsWith(NotSolved, StringComparison.Ordinal));
        Assert.StartsWith(NotSolved + reason, page.Status, StringComparison.Ordinal);
        Assert.Equal(wired, page.Status.EndsWith(" s and has to be first" + ToBuilding, StringComparison.Ordinal));
    });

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

    /// <summary>N2. failure: the button after the last lesson leads nowhere.</summary>
    [Fact]
    public Task TheLastLessonSaysThatItWasTheLast() => PlayLesson(PuzzleCatalogue.Playable[^1].Value, static _ => { }, static solution => solution, async page =>
    {
        await page.Run();
        await Solved(page);
        Assert.Equal("Solved. That was the last lesson. Press Back to building; your machine is still there.", page.Status);
        Assert.False(page.Shows("Next lesson"));
    });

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
