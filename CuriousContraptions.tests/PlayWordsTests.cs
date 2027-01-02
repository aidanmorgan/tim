using System.Text.RegularExpressions;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>What the page says to a player who has never seen the game (spec-play-clear.md, PLAY-WORDS: W1 to W5 and W8 to W13). The words are
/// read where the player reads them.</summary>
public sealed partial class PalettePlacementTests
{
    private const string Resting = "Choose a part to place it, or a tool at the top to connect parts.";
    private const string PartSelected = "Drag the part to slide it, or choose Move or Turn.";
    private static readonly string[] EndingKeys = ["press", "Escape"];
    private static readonly int[] Difficulties = [80, 10, 50];
    private static readonly string[] SaveAndLoad = ["Save", "Load"];

    /// <summary>All that can be read on the page now: words, buttons, the entries of its lists, fields, and the names drawn at the points.</summary>
    private static string[] Reads(Workshop scene) =>
    [
        .. Descendants<Control>(scene).Where(control => control.IsVisibleInTree()).SelectMany(control => control switch
        {
            OptionButton list => Enumerable.Range(0, list.ItemCount).Select(list.GetItemText),
            Button button => [button.Text],
            Label label => [label.Text],
            LineEdit field => [field.Text, field.PlaceholderText],
            _ => []
        }),
        .. Names(scene)
    ];

    /// <summary>W1. failure: a lesson opens without a word about what to do, or its task stays when the player has a part in hand.</summary>
    [Fact]
    public void ALessonSaysItsTaskWhenItOpens() => OnPage(1366, 650, 1, (scene, _) =>
    {
        foreach (var lesson in PuzzleCatalogue.Playable)
        {
            Open(scene, lesson);
            Assert.Equal(PuzzleCatalogue.Presentation(lesson).Task, VisibleStatus(scene));
            Choose(scene, PuzzleCatalogue.Definition(lesson).Inventory[0].Part);
            Frame(scene);
            Assert.Equal("Choose a place on the bench.", VisibleStatus(scene));
        }
        Open(scene, default);
        Assert.Equal(Resting, VisibleStatus(scene)); // Control: the Free workshop asks for nothing.
    });

    /// <summary>W2. Each lesson is played and all that stands on the page is read. failure: one of the many places that write a sentence of their
    /// own shows a player an identifier or a developer's word. It is one sweep and not one test for each step, because it checks one rule for the
    /// whole page, and most words stand there only after the steps before. A failure names the lesson, the step, the word and the sentence.</summary>
    [Fact]
    public void NoDevelopersWordStandsOnThePageWhileItIsPlayed() => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("ball"), PlacementAnswer.Applied, new MemoryStore());
        try
        {
            Read("with a part in hand");
            foreach (var lesson in PuzzleCatalogue.Playable.Append(default)) Play(lesson);
        }
        finally { Release(scene); }

        void Play(PuzzleId lesson)
        {
            Open(scene, lesson);
            Read("opened");
            Action(scene, "Show hint");
            Read("with its hint");
            var part = lesson.IsAuthored ? PuzzleCatalogue.Definition(lesson).Inventory[0].Part : new("battery");
            Choose(scene, part);
            Read("with a part in hand");
            Press(scene, BenchPlace(scene));
            Read("after a press on the bench");
            PlaceAt(scene, part, new(0, 6, 0));
            Read("with a part put down");
            Assert.Empty(Select(scene, scene.World.Parts[0]));
            Read("with a part chosen");
            Action(scene, "Turn 90°");
            Read("with a part turned, or refused as fixed");
            Assert.Empty(Cancel(scene));
            foreach (var value in Difficulties)
            {
                Assert.Single(Descendants<HSlider>(scene)).Value = value;
                Read($"at difficulty {value}");
            }
            foreach (var tool in ToolsShown(scene))
            {
                TakeTool(scene, tool);
                Read($"with the {tool} tool");
                foreach (var body in scene.World.Construction.Instances.Select(row => row.Id.Value).ToArray())
                {
                    Press(scene, BodyAt(scene, body));
                    Read($"after a press with the {tool} tool on {PartOf(scene, body).Definition.Title} ({body})");
                }
                Strike(scene, Key.Escape, Key.Escape);
                Read($"after Escape with the {tool} tool");
            }
            Assert.Empty(Cancel(scene));
            Assert.Empty(Cancel(scene));
            client.Answer = PlacementAnswer.Rejected;
            Assert.Empty(Select(scene, scene.World.Parts[^1]));
            Action(scene, "Turn 90°");
            Read("after a refusal of the machine");
            client.Answer = PlacementAnswer.Applied;
            Assert.Empty(Cancel(scene));

            Phase(scene, WorkshopSimulationPhase.Running);
            Read("running");
            Phase(scene, WorkshopSimulationPhase.Paused);
            Read("paused");
            Action(scene, "Resume");
            Frame(scene);
            client.NextRead = new(default, WorkshopResponseKind.AutonomousEndpoint, new(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
                WorkshopSimulationPhase.Completed, scene.World.WorkshopRead with { Revision = new(client.Revision.Value + 1) });
            client.Revision = new(client.Revision.Value + 1);
            Frame(scene);
            Assert.Equal(WorkshopSimulationPhase.Completed, scene.World.WorkshopPhase);
            Read("at the end of the Run");
            Phase(scene, WorkshopSimulationPhase.Building);
            Read("back to building");

            Assert.Empty(Undo(scene));
            Read("after Undo");
            Action(scene, "Menu");
            Frame(scene);
            foreach (var icon in IconsShown(scene))
            {
                Point(scene, Reveal(scene, icon));
                Read("on " + icon.GetMeta("action_label").AsString());
            }
            foreach (var press in SaveAndLoad)
            {
                Action(scene, press);
                Read(press);
            }
            Action(scene, "Menu");

            void Read(string when) => PlainWords.AssertPlain(Reads(scene), $"{(lesson.IsAuthored ? lesson.Value : "Free workshop")}, {when}");
        }

        void Read(string when) => PlainWords.AssertPlain(Reads(scene), when);
    });

    /// <summary>W3. failure: after an Undo the button says "Put away" and nobody knows what.</summary>
    [Fact]
    public void ThePartInHandKeepsItsNameAfterAnUndo() => OnPage(1366, 650, 1, (scene, _) =>
    {
        PlaceAt(scene, new("ball"), new(0, 3, 0));
        Choose(scene, new("wall"));
        Frame(scene);
        Assert.Empty(Undo(scene));
        Frame(scene);
        Assert.Empty(scene.World.Parts);
        var name = Assert.Single(NamesAbove(), label => label.Text == "Wall");
        var away = ActionButton(scene, "Cancel / deselect");
        Assert.Equal("Put away", away.Text);
        Assert.True(away.IsVisibleInTree());
        Assert.True(On(name).End.Y <= On(away).Position.Y, $"{On(name)} is not above {On(away)}");

        Strike(scene, Key.Escape, Key.Escape); // Control: nothing in hand.
        Assert.DoesNotContain(NamesAbove(), label => label.Text.Length > 0);
        Assert.False(away.IsVisibleInTree());

        IEnumerable<Label> NamesAbove() => Descendants<Label>(Named(scene, "PartSettings")).Where(label => label.IsVisibleInTree());
    });

    private void AssertSays(Workshop scene, string words) { Frame(scene); Assert.Equal(words, Status(scene)); }

    /// <summary>W4. failure: a part has been put down, and the line still asks for a place on the bench.</summary>
    [Fact]
    public void TheLineSaysWhatCanBeDoneWithAPart() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Choose(scene, new("battery"));
        AssertSays(scene, "Choose a place on the bench.");
        Press(scene, BenchPlace(scene));
        AssertSays(scene, PartSelected);
        Strike(scene, Key.Escape, Key.Escape);
        AssertSays(scene, Resting);
    });

    /// <summary>W4. failure: a tool is taken or put away, and the line speaks of what was there before.</summary>
    [Fact]
    public void TheLineSaysWhatCanBeDoneWithATool() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Lay(scene, ("battery", -2, 3), ("motor", 2, 3));
        TakeTool(scene, "Power");
        AssertSays(scene, "Power: choose where it starts. Escape leaves the tool.");
        Strike(scene, Key.Escape, Key.Escape);
        AssertSays(scene, Resting);
    });

    public enum EditAfterAnUndo { Slide, Turn, Lift, Remove }

    /// <summary>The coordinator's addition. failure: "Undone: Battery turned." stands there after the battery was slid, turned or taken
    /// away.</summary>
    [Theory]
    [InlineData(EditAfterAnUndo.Slide, PartSelected)]
    [InlineData(EditAfterAnUndo.Turn, PartSelected)]
    [InlineData(EditAfterAnUndo.Lift, PartSelected)]
    [InlineData(EditAfterAnUndo.Remove, Resting)]
    public void AnEditPutsTheWordsOfAnUndoAway(EditAfterAnUndo edit, string words) => OnPage(1366, 650, 1, (scene, _) =>
    {
        Lay(scene, ("battery", 0, 3));
        Assert.Empty(Select(scene, PartOf(scene, 1)));
        Action(scene, "Turn 90°");
        Assert.Empty(Undo(scene));
        Assert.Equal("Undone: Battery turned.", Status(scene));
        Assert.Empty(Select(scene, PartOf(scene, 1)));
        var before = scene.World.Construction.Instances;
        switch (edit)
        {
            case EditAfterAnUndo.Slide: Drag(scene, BodyAt(scene, 1), BodyAt(scene, 1) + new Vector2(60, 0)); break;
            case EditAfterAnUndo.Turn: Action(scene, "Turn 90°"); break;
            case EditAfterAnUndo.Lift: Action(scene, "↑"); break;
            case EditAfterAnUndo.Remove: Action(scene, "Remove"); break;
            default: throw new ArgumentOutOfRangeException(nameof(edit));
        }
        Assert.False(before.Equals(scene.World.Construction.Instances), "precondition: the edit was made");
        AssertSays(scene, words);
    });

    /// <summary>W4. failure: the player is back at the building and reads news of the Run.</summary>
    [Fact]
    public void BackAtBuildingTheLineSaysWhatCanBeDone() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Lay(scene, ("battery", 0, 3));
        Phase(scene, WorkshopSimulationPhase.Running);
        Phase(scene, WorkshopSimulationPhase.Building);
        AssertSays(scene, Resting);
    });

    /// <summary>W4. failure: the reason of a refusal is gone before the player has read it, or it stays after he has chosen something else.</summary>
    [Fact]
    public void ARefusalStaysUntilSomethingIsChosen() => OnPage(1366, 650, 1, (scene, client) =>
    {
        PlaceAt(scene, new("battery"), new(0, 3, 0));
        Assert.Empty(Select(scene, Assert.Single(scene.World.Parts)));
        client.Answer = PlacementAnswer.Rejected;
        Action(scene, "Turn 90°");
        for (var frame = 0; frame < 5; frame++) Frame(scene);
        AssertSays(scene, "This machine cannot be built like that, so nothing changed. Try another place or setting.");
        client.Answer = PlacementAnswer.Applied;
        Choose(scene, new("wall"));
        AssertSays(scene, "Choose a place on the bench.");
    });

    /// <summary>Point 4. failure: a player drags a fixed part again and again, and nothing says that it stays.</summary>
    [Fact]
    public void AFixedPartSaysThatItStays() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Open(scene, new("first_principles"));
        Press(scene, BodyAt(scene, scene.World.Parts.First(part => part.Locked).AuthoredId.Value));
        Assert.Equal("This part belongs to the puzzle and stays as it is.", Status(scene));
    });

    /// <summary>W5. failure: a lesson says "Capture region 0.35 m", and the next one nothing at all.</summary>
    [Fact]
    public void ANewDifficultyIsSaidAlikeInEveryLesson() => OnPage(1366, 650, 1, (scene, _) =>
    {
        foreach (var lesson in PuzzleCatalogue.Playable)
        {
            Open(scene, lesson);
            Assert.Equal(["Precise: harder to solve.", "Forgiving: easier to solve.", "Balanced."], Difficulties.Select(Set));
        }
        Open(scene, default);
        Assert.Equal([Resting, Resting, Resting], Difficulties.Select(Set)); // Control: nothing to solve, so nothing changes.

        string Set(int value) { Assert.Single(Descendants<HSlider>(scene)).Value = value; Frame(scene); return Status(scene); }
    });

    /// <summary>W8. failure: the player holds a rope over a bench where nothing takes one, and is asked where it starts.</summary>
    [Fact]
    public void AToolWithNothingToDoNamesWhatToPutDown() => OnPage(1366, 650, 1, (scene, _) =>
    {
        scene.JudgingTime = TimeSpan.FromMinutes(1);
        Lay(scene, ("weight", 2, 3));
        TakeTool(scene, "Rope");
        Assert.True(MarkAt(scene, "Rope", SocketAt(scene, 1, "Tie")).Faint);
        Assert.Single(PutDownFirst(scene, "Rope"));

        Lay(scene, ("weight", 2, 3), ("pulley", -2, 5)); // Control: these two fit.
        TakeAgain(scene, "Rope");
        Assert.Equal("Rope: choose where it starts. Escape leaves the tool.", Status(scene));
        Assert.All(Marks(scene, "Rope"), mark => Assert.False(mark.Faint));
    });

    /// <summary>W8 in a lesson. failure: "Wind, then release" has its motor, and the player is told nothing of the spring that the belt is for.</summary>
    [Fact]
    public void ALessonNamesThePartThatItsBeltIsFor() => OnPage(1366, 650, 1, (scene, _) =>
    {
        scene.JudgingTime = TimeSpan.FromMinutes(1);
        Open(scene, new("wind_then_release"));
        TakeTool(scene, "Belt");
        Assert.Equal("Nothing here can be joined by a belt yet. Put down Wound spring first.", Status(scene));
        PlaceAt(scene, new("wound_spring"), new(0, 3, 0));
        Assert.True(scene.World.Parts.Any(part => part.PartId == new PartId("wound_spring")), $"precondition: the spring lies on the bench. {Status(scene)}");
        TakeAgain(scene, "Belt");
        Assert.Equal("Belt: choose where it starts. Escape leaves the tool.", Status(scene));
    });

    /// <summary>W8, a part on the bench whose setting keeps it from a strand. failure: the player has a motor and a fan, and is sent for a further
    /// part although the fan takes a belt as soon as it is set to. Controls: a fan that belongs to the puzzle, and one whose wire the setting
    /// would cut off, cannot be set so, and the line names a part of the list.</summary>
    [Fact]
    public Task AToolWithNothingToDoNamesTheSettingThatHelps() => OnTheRealMachine(scene =>
    {
        scene.JudgingTime = TimeSpan.FromMinutes(1);
        Lay(scene, ("motor", -3, 3), ("fan", 3, 3), ("battery", 0, 6));
        TakeTool(scene, "Belt");
        Assert.Equal("Nothing here can be joined by a belt yet. In the settings of Fan, set \"Runs on\" to \"Belt\" first.", Status(scene));
        var apart = scene.World.Construction;
        SetTheFan("Belt");
        TakeAgain(scene, "Belt");
        Assert.Equal("Belt: choose where it starts. Escape leaves the tool.", Status(scene));

        Install(scene, apart);
        FixInPlace(scene, 2);
        TakeAgain(scene, "Belt");
        Assert.Single(PutDownFirst(scene, "Belt"));

        Install(scene, apart);
        SetTheFan("Power");
        Ended(scene.LayStrand(new(new(3), new("Supply"), new(2), new("PowerIn"), WorkshopConnectionDomain.Electrical)));
        TakeAgain(scene, "Belt");
        Assert.Single(PutDownFirst(scene, "Belt"));

        void SetTheFan(string option)
        {
            var fan = InstanceOf(scene, 2);
            var setting = PartOf(scene, 2).Definition.Parameters.Single(row => row.Label == "Runs on");
            var values = new Dictionary<ParameterId, float>(fan.Parameters.ToDictionary()) { [new(setting.Key)] = setting.Options.ToList().IndexOf(option) };
            Install(scene, scene.World.Construction.WithInstance(RuntimeTestServices.Bundle, fan with { Parameters = new(values) }));
        }
    });

    /// <summary>W8, each part alone on the bench, and the empty bench, with each tool. failure: the player puts down what the line names, and
    /// the tool still has nothing to do.</summary>
    [Fact]
    public void WhatTheLineNamesMakesAStrandPossible() => OnPage(1366, 650, 1, (scene, _) =>
    {
        scene.JudgingTime = TimeSpan.FromMinutes(1);
        var parts = TestBundle.Entries.Select(entry => (entry.Metadata.Id, Title: entry.Metadata.DisplayName)).ToArray();
        var tools = Kinds().Select(row => row.Data.Item1).ToArray();
        var advised = 0;
        foreach (var there in parts.Select(part => part.Id).Prepend(null))
            foreach (var tool in tools)
            {
                (string, float, float)[] bench = there is null ? [] : [(there, -3, 4)];
                Lay(scene, bench);
                TakeTool(scene, tool);
                if (Status(scene) == $"{tool}: choose where it starts. Escape leaves the tool.") continue;
                var ids = PutDownFirst(scene, tool).Select(title => parts.Single(part => part.Title == title).Id).ToArray();
                if (there is null) Assert.Equal(2, ids.Length);
                (string, float, float)[] followed = [.. bench, .. ids.Select((id, place) => (id, 1f + 3 * place, 4f))];
                Lay(scene, followed);
                TakeAgain(scene, tool);
                Assert.True(Status(scene) == $"{tool}: choose where it starts. Escape leaves the tool.",
                    $"{there ?? "nothing"} on the bench, {tool}, then {string.Join(" and ", ids)}: {Status(scene)}");
                advised++;
            }
        Assert.True(advised > parts.Length, "precondition: the line has named parts");
    });

    /// <summary>PLAY-PARTS P6. failure: the first machine of a new player is a Pinball bumper and an Impact switch, which give each other no
    /// power, so nothing happens. The first part named gives, and the second shows it by itself.</summary>
    [Theory]
    [InlineData("Power", "Battery", "Powered gate")]
    [InlineData("Signal", "Domino", "Signal lamp")]
    [InlineData("Belt", "Mouse motor", "Conveyor belt")]
    [InlineData("Rope", "Rope anchor", "Weight")]
    public void AnEmptyBenchGetsAPairThatShowsSomething(string tool, string gives, string shows) => OnPage(1366, 650, 1, (scene, _) =>
    {
        TakeTool(scene, tool);
        Assert.Equal([gives, shows], PutDownFirst(scene, tool));
    });

    /// <summary>PLAY-PARTS P6. A turn of the view does not work the advice out again; a part put down does. The work is seen in what it allocates.
    /// failure: with an empty bench each picture of a turning view goes through every pair of the list, and the view stutters.</summary>
    [Fact]
    public void TurningTheViewDoesNotAskForTheAdviceAgain() => OnPage(1366, 650, 1, (scene, _) =>
    {
        scene.JudgingTime = TimeSpan.FromMinutes(1);
        Lay(scene, ("battery", -2, 3), ("motor", 2, 3));
        TakeTool(scene, "Power");
        Turn();
        var withoutAdvice = Turn(); // Control: a strand can start, so there is none to give.
        Lay(scene, ("ball", 0, 3));
        TakeAgain(scene, "Power");
        Turn();
        var said = Status(scene);
        Assert.Equal(["Battery", "Powered gate"], PutDownFirst(scene, "Power"));
        var withAdvice = Turn();
        Assert.Equal(said, Status(scene));
        Assert.True(withAdvice < 2 * withoutAdvice, $"a turn takes {withAdvice} bytes with the advice and {withoutAdvice} without");

        Lay(scene, ("battery", 0, 3));
        for (var frame = 0; frame < 2; frame++) Frame(scene);
        Assert.Equal(["Powered gate"], PutDownFirst(scene, "Power"));

        long Turn()
        {
            var camera = Assert.Single(Descendants<Camera3D>(scene));
            var (at, stood) = (EmptyBench(scene), camera.Rotation);
            Mouse(at, MouseButton.Right, true);
            Frame(scene);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var step = 1; step <= 20; step++) MoveTo(scene, at, new(3, 0));
            var taken = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.NotEqual(stood, camera.Rotation);
            Mouse(at, MouseButton.Right, false);
            Frame(scene);
            return taken;
        }
    });

    /// <summary>A tool that is taken while a slow change is checked says afterwards that nothing here can be joined. failure: "Belt: choose
    /// where it starts." stays over a bench where nothing takes a belt.</summary>
    [Fact]
    public void AToolTakenDuringASlowChangeSaysThatNothingCanBeJoined() => InTurn(() => OnPage(1440, 900, 1, (scene, client) =>
    {
        var checks = new SearchClock();
        scene.SearchClock = checks;
        scene.JudgingTime = TimeSpan.FromMinutes(1);
        Lay(scene, ("battery", -2, 3));
        var edit = AskForCapacity(scene, client);
        Frame(scene);
        checks.Wait(2);
        Frame(scene);
        Assert.Equal("The last change is still being checked.", Status(scene));
        // The press waits for its turn behind the change.
        ActionButton(scene, "Belt").EmitSignal(Button.SignalName.Pressed);
        client.Complete();
        Ended(edit);
        for (var frame = 0; frame < 3; frame++) Frame(scene);
        Assert.Equal("Belt", ToolTaken(scene));
        Assert.StartsWith("Nothing here can be joined by a belt yet. Put down ", Status(scene), StringComparison.Ordinal);
    }));

    /// <summary>Puts the tool that is in hand away and takes it again, so that the line speaks of the bench as it is now.</summary>
    private void TakeAgain(Workshop scene, string tool)
    {
        Strike(scene, Key.Escape, Key.Escape);
        TakeTool(scene, tool);
    }

    /// <summary>The parts that the line names for a tool with nothing to do.</summary>
    private static string[] PutDownFirst(Workshop scene, string tool)
    {
        var strand = Kinds().Select(row => row.Data).Single(row => row.Item1 == tool).Item6;
        var said = Regex.Match(Status(scene), $"^Nothing here can be joined by a {strand} yet\\. Put down (.+?)(?: and (.+))? first\\.$");
        Assert.True(said.Success, Status(scene));
        return [.. said.Groups.Values.Skip(1).Where(name => name.Success).Select(name => name.Value)];
    }

    /// <summary>W8, with strands there already. failure: the player looks for a place that the tool could still use.</summary>
    [Fact]
    public void AToolWhoseStrandsAreAllLaidSaysSo() => OnPage(1366, 650, 1, (scene, _) =>
    {
        scene.JudgingTime = TimeSpan.FromMinutes(1);
        Lay(scene, ("battery", -2, 3), ("motor", 2, 3));
        TakeTool(scene, "Power");
        Press(scene, SocketAt(scene, 1, "Supply"));
        Press(scene, SocketAt(scene, 2, "PowerIn"));
        Assert.Equal("Connected: Battery to Electric motor.", Status(scene));
        Strike(scene, Key.Escape, Key.Escape);
        TakeTool(scene, "Power");
        Assert.Equal("Every power wire that fits here is laid.", Status(scene));
    });

    /// <summary>W9. failure: a Pulley with a rope over it looks as if another one could start there, and a press on it does nothing; or a Weight
    /// takes no second rope.</summary>
    [Fact]
    public Task AFullPointIsFaintAndSaysWhy() => OnTheRealMachine(scene =>
    {
        scene.JudgingTime = TimeSpan.FromMinutes(1);
        Lay(scene, ("weight", -4, 3), ("pulley", -2, 5), ("weight", 0, 3), ("weight", 2, 3), ("weight", 4, 3));
        Rope(1, 2);
        Rope(2, 3);
        TakeTool(scene, "Rope");
        Assert.Equal([false, true, false, false, false], new ulong[] { 1, 2, 3, 4, 5 }.Select(part => MarkAt(scene, "Rope", SocketAt(scene, part, "Tie")).Faint));

        Press(scene, SocketAt(scene, 2, "Tie"));
        Assert.Equal("Pulley already has a rope running over it. It is chosen now, and Remove takes it away.", Status(scene));
        // Point 13: the rope in hand is refused with the name of the part that has no room.
        Press(scene, SocketAt(scene, 4, "Tie"));
        Press(scene, SocketAt(scene, 2, "Tie"));
        Assert.Equal("Pulley already has a rope running over it.", Status(scene));
        Press(scene, SocketAt(scene, 3, "Tie")); // It is still in hand, and this Weight takes a second rope.
        Assert.Equal("Connected: Weight to Weight. Click Weight again to go on from there.", Status(scene));

        void Rope(ulong from, ulong to) => Ended(scene.LayStrand(new(new(from), new("Tie"), new(to), new("Tie"), WorkshopConnectionDomain.Rope)));
    });

    /// <summary>W9 for strands with two ends. failure: a motor that has its power says "Nothing on the bench fits here yet.", and the player
    /// looks for another part; or what it says depends on a part that has nothing to do with it.</summary>
    [Theory]
    [InlineData("Power", "battery", "Supply", "motor", "PowerIn", "conveyor", "These are already connected.", "This part already gets power.", "power wire")]
    [InlineData("Belt", "motor", "Drive", "conveyor", "DriveIn", "battery", "This part already turns another.", "Something already turns this part.", "belt")]
    [InlineData("Signal", "switch", "ActivationOut", "lamp", "ActivationIn", "battery", "These are already connected.", "These are already connected.", "signal wire")]
    public void AConnectedPointSaysWhatItHas(string tool, string giver, string output, string taker, string input, string other, string gives, string takes, string strand) =>
        OnPage(1366, 650, 1, (scene, _) =>
        {
            scene.JudgingTime = TimeSpan.FromMinutes(1);
            foreach (var alone in EitherWay)
            {
                (string, float, float)[] joined = [(giver, -2, 4), (taker, 2, 4)];
                Lay(scene, alone ? joined : [.. joined, (other, 5, 4)]);
                TakeTool(scene, tool);
                Press(scene, SocketAt(scene, 1, output));
                Press(scene, SocketAt(scene, 2, input));
                Assert.Single(scene.World.Construction.Connections);
                Press(scene, SocketAt(scene, 1, output));
                Assert.Equal($"{gives} The {strand} is chosen now, and Remove takes it away.", Status(scene));
                Press(scene, SocketAt(scene, 2, input));
                Assert.Equal($"{takes} The {strand} is chosen now, and Remove takes it away.", Status(scene));
                Strike(scene, Key.Escape, Key.Escape);
                Strike(scene, Key.Escape, Key.Escape);
            }
        });

    /// <summary>W9 for a rope with nothing beside it on the bench. failure: the Pulley between two Weights says "Nothing on the bench fits
    /// here yet.", or a Pulley with a free side says that a rope runs over it.</summary>
    [Fact]
    public Task ARopeOnItsOwnSaysWhatItsPointsHave() => OnTheRealMachine(scene =>
    {
        scene.JudgingTime = TimeSpan.FromMinutes(1);
        Lay(scene, ("weight", -3, 3), ("pulley", 0, 5));
        TakeTool(scene, "Rope");
        Press(scene, SocketAt(scene, 1, "Tie"));
        Press(scene, SocketAt(scene, 2, "Tie"));
        Strike(scene, Key.Escape, Key.Escape);
        Press(scene, SocketAt(scene, 2, "Tie"));
        Assert.Equal("These are already connected. The rope is chosen now, and Remove takes it away.", Status(scene));
        Press(scene, SocketAt(scene, 1, "Tie"));
        Assert.Equal("These are already connected. The rope is chosen now, and Remove takes it away.", Status(scene));
        Strike(scene, Key.Escape, Key.Escape);
        Strike(scene, Key.Escape, Key.Escape);

        LayRope(scene, RopeBench.OverAPulley);
        TakeTool(scene, "Rope");
        Press(scene, SocketAt(scene, 2, "Tie"));
        Assert.Equal("Pulley already has a rope running over it. It is chosen now, and Remove takes it away.", Status(scene));
    });

    /// <summary>W9, "Wait for it". failure: the player has to choose between "Signal in" and "Signal out" although only one of them can begin.</summary>
    [Fact]
    public void APressOnTheDelayTakesTheOnlyPointThatCanBegin() => OnPage(1366, 650, 1, (scene, _) =>
    {
        scene.JudgingTime = TimeSpan.FromMinutes(1);
        Open(scene, new("delayed_signal"));
        PlaceAt(scene, new("delay"), new(0, 4, 0));
        Frame(scene);
        var delay = scene.World.Construction.Instances[^1].Id.Value;
        TakeTool(scene, "Signal");
        Press(scene, BodyAt(scene, delay)); // Control: both points can begin.
        Assert.Contains("has more than one point. Choose one.", Status(scene), StringComparison.Ordinal);
        Strike(scene, Key.Escape, Key.Escape);

        Press(scene, SocketAt(scene, 2, "ActivationOut"));
        Press(scene, SocketAt(scene, delay, "ActivationIn"));
        Assert.Single(scene.World.Construction.Connections);
        Press(scene, BodyAt(scene, delay));
        Assert.Equal("Signal: choose where it ends. Escape puts it away.", Status(scene));
        Press(scene, SocketAt(scene, 3, "ActivationIn"));
        Assert.Equal([(2ul, delay), (delay, 3ul)], scene.World.Construction.Connections.Select(link => (link.Source.Value, link.Target.Value)).OrderBy(link => link.Item1));
    });

    public static TheoryData<string, string, string, string, string, string> Kinds() => new()
    {
        { "Rope", "rope_anchor", "Tie", "weight", "Tie", "rope" },
        { "Power", "battery", "Supply", "motor", "PowerIn", "power wire" },
        { "Signal", "switch", "ActivationOut", "lamp", "ActivationIn", "signal wire" },
        { "Belt", "motor", "Drive", "conveyor", "DriveIn", "belt" }
    };

    /// <summary>W10. failure: the strand is gone from the pointer, and the player does not know whether it was laid.</summary>
    [Theory]
    [MemberData(nameof(Kinds))]
    public void AStrandThatIsPutAwayIsSpokenOf(string tool, string giver, string output, string taker, string input, string strand) => OnPage(1366, 650, 1, (scene, _) =>
    {
        scene.JudgingTime = TimeSpan.FromMinutes(1);
        Lay(scene, (giver, -2, 4), (taker, 2, 4));
        TakeTool(scene, tool);
        foreach (var (part, socket) in new[] { (1ul, output), (2ul, input) })
            foreach (var end in EndingKeys)
            {
                Press(scene, SocketAt(scene, part, socket));
                // Of these strands only a rope has a part that it can run over, and the workshop's list has it.
                Assert.Equal($"{tool}: choose where it ends. {(tool == "Rope" ? "It may run over Pulley on the way. " : "")}Escape puts it away.", Status(scene));
                if (end == "press") Press(scene, EmptyBench(scene));
                else Strike(scene, Key.Escape, Key.Escape);
                Assert.Equal($"The {strand} is put away. Choose where a new one starts.", Status(scene));
                Assert.Equal(tool, ToolTaken(scene));
                Press(scene, EmptyBench(scene)); // Control: nothing in hand, so nothing changes.
                Assert.Equal($"The {strand} is put away. Choose where a new one starts.", Status(scene));
            }
        Assert.Empty(scene.World.Construction.Connections);
    });

    /// <summary>W11. failure: the player has to click a Pulley twice, or a rope that is finished stays in hand.</summary>
    [Fact]
    public Task ARopeGoesOnOverPulleysUntilAPartHoldsIt() => OnTheRealMachine(scene =>
    {
        LayPulleys(scene);
        Press(scene, SocketAt(scene, 1, "Tie"));
        Press(scene, SocketAt(scene, 2, "Tie"));
        Assert.Equal("The rope runs over Pulley. Choose where it goes on. Escape leaves the end loose.", Status(scene));
        Press(scene, SocketAt(scene, 3, "Tie"));
        Press(scene, SocketAt(scene, 4, "Tie"));
        Assert.Equal([(1ul, 2ul), (2ul, 3ul), (3ul, 4ul)], Legs(scene));
        Assert.Equal("Connected: Weight to Weight. Click Weight again to go on from there.", Status(scene));
        MoveTo(scene, EmptyBench(scene));
        Assert.Null(StrandEnd(scene, "Rope"));
    });

    /// <summary>W11 by drags, and by drags and clicks in turn. failure: the player drags the rope on from the Pulley where it is in his hand,
    /// and nothing happens.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public Task ARopeIsDraggedOnFromAPulley(bool dragsFirst, bool dragsOn) => OnTheRealMachine(scene =>
    {
        LayPulleys(scene);
        if (dragsFirst) Drag(scene, SocketAt(scene, 1, "Tie"), SocketAt(scene, 2, "Tie"));
        else { Press(scene, SocketAt(scene, 1, "Tie")); Press(scene, SocketAt(scene, 2, "Tie")); }
        Assert.Equal("The rope runs over Pulley. Choose where it goes on. Escape leaves the end loose.", Status(scene));
        for (var from = 2ul; from < 4; from++)
            if (dragsOn) Drag(scene, SocketAt(scene, from, "Tie"), SocketAt(scene, from + 1, "Tie"));
            else Press(scene, SocketAt(scene, from + 1, "Tie"));
        Assert.Equal([(1ul, 2ul), (2ul, 3ul), (3ul, 4ul)], Legs(scene));
        Assert.Equal("Connected: Weight to Weight. Click Weight again to go on from there.", Status(scene));
    });

    /// <summary>The same for a wire that a click has begun. failure: the player clicks a battery, then drags from it to the motor, and nothing
    /// happens; or a drag from another part ends the wire that is in his hand.</summary>
    [Fact]
    public void AStrandInHandIsDraggedOnOnlyFromItsStart() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Lay(scene, ("battery", -3, 3), ("ball", 0, 5), ("motor", 3, 3));
        TakeTool(scene, "Power");
        Press(scene, SocketAt(scene, 1, "Supply"));
        Drag(scene, BodyAt(scene, 2), SocketAt(scene, 3, "PowerIn"));
        Assert.Empty(scene.World.Construction.Connections);
        Assert.NotNull(StrandEnd(scene, "Power"));
        Drag(scene, SocketAt(scene, 1, "Supply"), SocketAt(scene, 3, "PowerIn"));
        Assert.Single(scene.World.Construction.Connections);
    });

    /// <summary>Point 12, a rope between two Pulleys. failure: the line speaks of one loose end, and the other one is forgotten.</summary>
    [Fact]
    public Task ARopeWithTwoLooseEndsSaysSo() => OnTheRealMachine(scene =>
    {
        LayPulleys(scene);
        Press(scene, SocketAt(scene, 2, "Tie"));
        Press(scene, SocketAt(scene, 3, "Tie"));
        Strike(scene, Key.Escape, Key.Escape);
        Assert.Equal("Connected: Pulley to Pulley. Both ends are still loose. Click Pulley to go on.", Status(scene));
    });

    /// <summary>W11, a rope that is left at a Pulley. failure: nothing says that the end hangs loose, or the player cannot go on from there.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ARopeThatIsLeftAtAPulleyCanGoOn(bool byEscape) => OnTheRealMachine(scene =>
    {
        LayPulleys(scene);
        foreach (var part in new ulong[] { 1, 2, 3 }) Press(scene, SocketAt(scene, part, "Tie"));
        if (byEscape) Strike(scene, Key.Escape, Key.Escape);
        else Press(scene, EmptyBench(scene));
        Assert.Equal("Connected: Weight to Pulley. The rope ends loose at Pulley. Click Pulley to go on.", Status(scene));
        Assert.Equal([(1ul, 2ul), (2ul, 3ul)], Legs(scene));
        MoveTo(scene, EmptyBench(scene));
        Assert.Null(StrandEnd(scene, "Rope"));

        Press(scene, SocketAt(scene, 3, "Tie"));
        Press(scene, SocketAt(scene, 4, "Tie"));
        Assert.Equal([(1ul, 2ul), (2ul, 3ul), (3ul, 4ul)], Legs(scene));
    });

    /// <summary>Point 12, a rope that began at a Pulley. failure: "Connected" and nothing more, while one end hangs loose.</summary>
    [Fact]
    public Task ARopeThatBeganAtAPulleySaysItsOtherEndIsLoose() => OnTheRealMachine(scene =>
    {
        LayPulleys(scene);
        Press(scene, SocketAt(scene, 3, "Tie"));
        Press(scene, SocketAt(scene, 4, "Tie"));
        Assert.Equal("Connected: Pulley to Weight. The other end is still loose at Pulley.", Status(scene));
        MoveTo(scene, EmptyBench(scene));
        Assert.Null(StrandEnd(scene, "Rope"));
    });

    /// <summary>W11, control: a wire goes on nowhere. failure: every strand sticks to the hand.</summary>
    [Fact]
    public void AWireLeavesTheHandAtItsEnd() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Lay(scene, ("switch", -2, 4), ("lamp", 2, 4), ("lamp", 4, 4));
        TakeTool(scene, "Signal");
        Press(scene, SocketAt(scene, 1, "ActivationOut"));
        Press(scene, SocketAt(scene, 2, "ActivationIn"));
        MoveTo(scene, EmptyBench(scene));
        Assert.Single(scene.World.Construction.Connections);
        Assert.Null(StrandEnd(scene, "Signal"));
    });

    /// <summary>W11, a slow answer. failure: the rope stays in the hand of a player who has taken another tool meanwhile.</summary>
    [Fact]
    public void ARopeDoesNotTakeTheHandThatHoldsSomethingElse() => InTurn(() =>
    {
        using var machine = new WorkshopActivationAnimationTests.NativeClient();
        OnPageOf(() => BenchSceneWithClient(new("ball"), () => Task.FromResult<IWorkshopClient>(machine.Client)), 1366, 650, 1, scene =>
        {
            scene.JudgingTime = TimeSpan.FromMinutes(1);
            Lay(scene, ("weight", -3, 3), ("pulley", 0, 5), ("weight", 3, 3), ("battery", -1.2f, 2.5f), ("motor", 1.2f, 2.5f));
            TakeTool(scene, "Rope");
            Press(scene, SocketAt(scene, 1, "Tie"));
            machine.HoldNextAcknowledgement = true;
            Press(scene, SocketAt(scene, 3, "Tie"));
            Press(scene, SocketAt(scene, 1, "Tie"));
            Press(scene, SocketAt(scene, 2, "Tie")); // This rope would go on from here, but it waits for the one before it.
            Assert.Empty(scene.World.Construction.Connections);
            Strike(scene, Key.Key2, Key.Key2);
            machine.ReleaseAcknowledgement();
            Frame(scene);
            Assert.Equal([(1ul, 2ul), (1ul, 3ul)], Legs(scene));
            Assert.Equal("Power", ToolTaken(scene));
            MoveTo(scene, EmptyBench(scene));
            Assert.Null(StrandEnd(scene, "Rope"));
            Assert.Null(StrandEnd(scene, "Power"));
            Press(scene, SocketAt(scene, 4, "Supply"));
            Press(scene, SocketAt(scene, 5, "PowerIn"));
            Frame(scene);
            Assert.Equal("Connected: Battery to Electric motor.", Status(scene));
            Assert.Equal([WorkshopConnectionDomain.Rope, WorkshopConnectionDomain.Rope, WorkshopConnectionDomain.Electrical],scene.World.Construction.Connections.Select(link => link.Domain));
        });
    });

    public enum WayOutOfTheHand { AnotherTool, SameTool, APart, Undo, Remove, Save, StartAgain, Run, Escape, Load, Lesson }

    /// <summary>S12, each thing that ends a rope at a Pulley. What is laid of it is the page's own until then. failure: the rope stays at the
    /// pointer while the player does something else; the Run or the save knows nothing of its legs; Undo takes back the last part with them;
    /// or they are lost when another machine comes on the bench, and the one that was left comes back without them.</summary>
    [Theory]
    [InlineData(WayOutOfTheHand.Load)]
    [InlineData(WayOutOfTheHand.Lesson)]
    [InlineData(WayOutOfTheHand.AnotherTool)]
    [InlineData(WayOutOfTheHand.SameTool)]
    [InlineData(WayOutOfTheHand.APart)]
    [InlineData(WayOutOfTheHand.Undo)]
    [InlineData(WayOutOfTheHand.Remove)]
    [InlineData(WayOutOfTheHand.Save)]
    [InlineData(WayOutOfTheHand.StartAgain)]
    [InlineData(WayOutOfTheHand.Run)]
    [InlineData(WayOutOfTheHand.Escape)]
    public async Task ARopeLeavesTheHandAtAPulley(WayOutOfTheHand way)
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        var store = new MemoryStore();
        OnPageOf(() => BenchSceneWithClient(new("ball"), () => Task.FromResult<IWorkshopClient>(new WorkshopIntegrationClient(harness)), store), 1366, 650, 1, scene =>
        {
            scene.JudgingTime = TimeSpan.FromMinutes(1);
            PlaceAt(scene, new("weight"), new(-4, 3, 0));
            PlaceAt(scene, new("pulley"), new(-1.5f, 5, 0));
            PlaceAt(scene, new("pulley"), new(1.5f, 5, 0));
            if (way == WayOutOfTheHand.Load) Action(scene, "Save");
            var before = scene.World.Construction;
            var parts = scene.World.Parts.Select(part => part.AuthoredId.Value).Order().ToArray();
            TakeTool(scene, "Rope");
            foreach (var part in parts) Press(scene, SocketAt(scene, part, "Tie"));
            MoveTo(scene, EmptyBench(scene));
            Assert.NotNull(StrandEnd(scene, "Rope")); // Control: until then it follows the pointer.
            AssertBuiltAs(before, scene);
            switch (way)
            {
                case WayOutOfTheHand.AnotherTool: TakeTool(scene, "Power"); break;
                case WayOutOfTheHand.SameTool: Strike(scene, Key.Key1, Key.Key1); break;
                case WayOutOfTheHand.APart: Choose(scene, new("ball")); break;
                case WayOutOfTheHand.Undo: Assert.Empty(Undo(scene)); break;
                case WayOutOfTheHand.Remove: Strike(scene, Key.Delete, Key.Delete); break;
                case WayOutOfTheHand.StartAgain:
                    Action(scene, "Start again");
                    Assert.Empty(scene.World.Construction.Instances);
                    Assert.Empty(Undo(scene)); // It brings back the machine with the rope that was laid before the change.
                    break;
                case WayOutOfTheHand.Save: Action(scene, "Save"); break;
                case WayOutOfTheHand.Run: RunButton(scene).EmitSignal(BaseButton.SignalName.Pressed); break;
                case WayOutOfTheHand.Escape: Strike(scene, Key.Escape, Key.Escape); break;
                case WayOutOfTheHand.Load:
                    LoadFirst(scene);
                    AssertBuiltAs(before, scene);
                    Assert.Empty(Undo(scene)); // As after Start again.
                    break;
                case WayOutOfTheHand.Lesson:
                    Open(scene, new("domino_effect"));
                    Assert.Empty(Legs(scene));
                    Open(scene, default); // The level that was left is kept with the rope.
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(way));
            }
            MoveTo(scene, EmptyBench(scene));
            Assert.Null(StrandEnd(scene, "Rope"));
            (ulong, ulong)[] laid = way == WayOutOfTheHand.Undo ? [] : [(parts[0], parts[1]), (parts[1], parts[2])];
            Assert.Equal(laid, Legs(scene));
            if (way == WayOutOfTheHand.Remove) Assert.Equal(before.Instances, scene.World.Construction.Instances);
            if (way == WayOutOfTheHand.SameTool) Assert.Null(ToolTaken(scene));
            if (way == WayOutOfTheHand.Undo) AssertBuiltAs(before, scene);
            Assert.Equal(way == WayOutOfTheHand.Run ? WorkshopSimulationPhase.Running : WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
            if (way == WayOutOfTheHand.Save) Assert.Equal(scene.World.Construction.Connections, SavedIn(store).Connections);
        });

        static WorkshopConstruction SavedIn(MemoryStore store) => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands,
            RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, store.Bytes).Construction;
    }

    /// <summary>A rope that had to grow while it was led over a Pulley. failure: the words for what comes next stand in the place of the news.</summary>
    [Fact]
    public Task ARopeThatGrewOverAPulleySaysSoFirst() => OnTheRealMachine(scene =>
    {
        Lay(scene, ("pulley", -3, 3), ("pulley", 0, 5), ("pulley", 3, 3));
        Ended(scene.LayStrand(new(new(1), new("Tie"), new(2), new("Tie"), WorkshopConnectionDomain.Rope)));
        var tight = scene.World.Construction;
        Install(scene, tight with { Connections = new([.. tight.Connections.Select(leg => leg with { RopeLength = leg.RopeLength + .01f })]) });
        TakeTool(scene, "Rope");
        Press(scene, SocketAt(scene, 2, "Tie"));
        Press(scene, SocketAt(scene, 3, "Tie"));
        Strike(scene, Key.Escape, Key.Escape);
        Assert.Equal("The rope was too short for this and is longer now. Both ends are still loose. Click Pulley to go on.", Status(scene));
    });

    /// <summary>W12, point 15. failure: a floppy disk and a folder, and nobody younger than thirty knows which is which.</summary>
    [Fact]
    public void TheButtonsOfTheMenuShowTheirWords() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Action(scene, "Menu");
        Frame(scene);
        Assert.Equal("Save", ActionButton(scene, "Save").Text);
        Assert.Equal("Load", ActionButton(scene, "Load").Text);
        Assert.All(Descendants<Button>(Named(scene, "WorkshopMenu")).Where(button => button.IsVisibleInTree()), button => Assert.NotEmpty(button.Text));
    });

    /// <summary>W13. failure: "Wait for it" offers Power, which nothing in it can use; or a lesson lacks the tool that it is solved with.</summary>
    [Fact]
    public void ALessonShowsTheToolsOfItsSolution() => OnPage(1440, 900, 1, (scene, _) =>
    {
        Open(scene, new("delayed_signal"));
        Assert.Equal(["Signal"], ToolsShown(scene));
        Open(scene, new("wind_then_release")); // Control: here all three are needed.
        Assert.Equal(["Power", "Signal", "Belt"], ToolsShown(scene));
        foreach (var lesson in PuzzleCatalogue.Playable)
        {
            Open(scene, lesson);
            Assert.Subset(ToolsShown(scene).ToHashSet(), PuzzleCatalogue.Definition(lesson).SolutionConnections.Select(link => Word(link.Domain)).ToHashSet());
        }

        static string Word(WorkshopConnectionDomain domain) => domain switch
        {
            WorkshopConnectionDomain.Rope => "Rope",
            WorkshopConnectionDomain.Electrical => "Power",
            WorkshopConnectionDomain.Activation => "Signal",
            WorkshopConnectionDomain.Mechanical => "Belt",
            _ => throw new ArgumentOutOfRangeException(nameof(domain))
        };
    });

    /// <summary>A Weight, two Pulleys and a Weight, with the Rope tool in hand.</summary>
    private void LayPulleys(Workshop scene)
    {
        scene.JudgingTime = TimeSpan.FromMinutes(1);
        Lay(scene, ("weight", -4, 3), ("pulley", -1.5f, 5), ("pulley", 1.5f, 5), ("weight", 4, 3));
        TakeTool(scene, "Rope");
    }

    private static IEnumerable<(ulong, ulong)> Legs(Workshop scene) => LegsOf(scene.World.Construction);
    private static IEnumerable<(ulong, ulong)> LegsOf(WorkshopConstruction machine) => machine.Connections
        .Select(link => (Math.Min(link.Source.Value, link.Target.Value), Math.Max(link.Source.Value, link.Target.Value))).Order();
}
