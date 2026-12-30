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
    /// own shows a player an identifier or a developer's word.</summary>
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
                Read("at another difficulty");
            }
            foreach (var tool in ToolsShown(scene))
            {
                TakeTool(scene, tool);
                Read("with a tool");
                foreach (var body in scene.World.Construction.Instances.Select(row => row.Id.Value).ToArray())
                {
                    Press(scene, BodyAt(scene, body));
                    Read("after a press with a tool");
                }
                Strike(scene, Key.Escape, Key.Escape);
                Read("with a strand put away");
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

    /// <summary>W4 and the coordinator's addition. The line says what can be done now after each step, and never keeps the words of an older one.
    /// failure: "Undone: Ball moved." stands there after the ball was turned or taken away.</summary>
    [Fact]
    public void TheLineSaysWhatCanBeDoneAfterEachStep() => OnPage(1366, 650, 1, (scene, client) =>
    {
        PlaceAt(scene, new("motor"), new(5, 3, 0));
        Choose(scene, new("battery"));
        Says("Choose a place on the bench.");
        Press(scene, BenchPlace(scene));
        var battery = scene.World.Construction.Instances[^1].Id.Value;
        Says(PartSelected);
        Strike(scene, Key.Escape, Key.Escape);
        Says(Resting);

        TakeTool(scene, "Power");
        Says("Power: choose where it starts. Escape leaves the tool.");
        Strike(scene, Key.Escape, Key.Escape);
        Says(Resting);

        AfterAnUndo(() => Drag(scene, BodyAt(scene, battery), BodyAt(scene, battery) + new Vector2(60, 0)), PartSelected);
        AfterAnUndo(() => Action(scene, "Turn 90°"), PartSelected);
        AfterAnUndo(() => Action(scene, "↑"), PartSelected);
        AfterAnUndo(() => Action(scene, "Remove"), Resting);

        Phase(scene, WorkshopSimulationPhase.Running);
        Phase(scene, WorkshopSimulationPhase.Building);
        Says(Resting);

        // Control: a refusal stays until something is accepted or chosen.
        Press(scene, BodyAt(scene, battery));
        client.Answer = PlacementAnswer.Rejected;
        Action(scene, "Turn 90°");
        for (var frame = 0; frame < 5; frame++) Frame(scene);
        Says("This machine cannot be built like that, so nothing changed. Try another place or setting.");
        client.Answer = PlacementAnswer.Applied;
        Choose(scene, new("wall"));
        Says("Choose a place on the bench.");

        void Says(string words) { Frame(scene); Assert.Equal(words, Status(scene)); }

        void AfterAnUndo(Action edit, string words)
        {
            Assert.Empty(Select(scene, PartOf(scene, battery)));
            Action(scene, "Turn 90°");
            Assert.Empty(Undo(scene));
            Assert.Equal("Undone: Battery turned.", Status(scene));
            Assert.Empty(Select(scene, PartOf(scene, battery)));
            var before = scene.World.Construction.Instances;
            edit();
            Assert.False(before.Equals(scene.World.Construction.Instances), "precondition: the edit was made");
            Says(words);
            if (scene.World.Construction.Instances.Count < before.Count) { Assert.Empty(Undo(scene)); Frame(scene); }
        }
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
        string[] takeARope = ["Rope anchor", "Weight", "Pulley", "Balloon"];

        TakeTool(scene, "Rope");
        AssertNamesTwo();
        Lay(scene, ("weight", 2, 3));
        AssertNamesTwo();
        Assert.True(MarkAt(scene, "Rope", SocketAt(scene, 1, "Tie")).Faint);

        Lay(scene, ("weight", 2, 3), ("pulley", -2, 5)); // Control: these two fit.
        Assert.Equal("Rope: choose where it starts. Escape leaves the tool.", Status(scene));
        Assert.All(Marks(scene, "Rope"), mark => Assert.False(mark.Faint));

        void AssertNamesTwo()
        {
            var said = Regex.Match(Status(scene), "^Nothing here can be joined by a rope yet\\. Put down (.+) or (.+) first\\.$");
            Assert.True(said.Success, Status(scene));
            Assert.Contains(said.Groups[1].Value, takeARope);
            Assert.Contains(said.Groups[2].Value, takeARope);
            Assert.NotEqual(said.Groups[1].Value, said.Groups[2].Value);
        }
    });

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

    /// <summary>W9. failure: a Weight that has its rope looks as if another one could start there, and a press on it does nothing.</summary>
    [Fact]
    public Task AFullPointIsFaintAndSaysWhy() => OnTheRealMachine(scene =>
    {
        scene.JudgingTime = TimeSpan.FromMinutes(1);
        Lay(scene, ("weight", -4, 3), ("pulley", -2, 5), ("weight", 0, 3), ("weight", 2, 3), ("weight", 4, 3));
        Rope(1, 2);
        Rope(2, 3);
        TakeTool(scene, "Rope");
        Assert.Equal([true, true, true, false, false], new ulong[] { 1, 2, 3, 4, 5 }.Select(part => MarkAt(scene, "Rope", SocketAt(scene, part, "Tie")).Faint));

        Press(scene, SocketAt(scene, 1, "Tie"));
        Assert.Equal("Weight already has a rope.", Status(scene));
        Press(scene, SocketAt(scene, 2, "Tie"));
        Assert.Equal("Pulley already has a rope running over it.", Status(scene));
        // Point 13: the rope in hand is refused with the name of the part that has no room.
        Press(scene, SocketAt(scene, 4, "Tie"));
        Press(scene, SocketAt(scene, 3, "Tie"));
        Assert.Equal("Weight already has a rope.", Status(scene));

        void Rope(ulong from, ulong to) => Ended(scene.ChangeConnectionAsync(new(new(from), new("Tie"), new(to), new("Tie"), WorkshopConnectionDomain.Rope), true));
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
                Assert.Equal($"{tool}: choose where it ends. Escape puts it away.", Status(scene));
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
        Assert.Equal("Connected: Pulley to Weight.", Status(scene));
        MoveTo(scene, EmptyBench(scene));
        Assert.Null(StrandEnd(scene, "Rope"));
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
        Assert.Equal("The rope ends loose at Pulley. Click Pulley to go on.", Status(scene));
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

    /// <summary>W11, a slow answer. failure: the rope comes back into the hand of a player who has taken another tool meanwhile.</summary>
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
            Press(scene, SocketAt(scene, 2, "Tie"));
            Assert.Empty(scene.World.Construction.Connections);
            Strike(scene, Key.Key2, Key.Key2);
            machine.ReleaseAcknowledgement();
            Frame(scene);
            Assert.Single(scene.World.Construction.Connections);
            Assert.Equal("Power", ToolTaken(scene));
            MoveTo(scene, EmptyBench(scene));
            Assert.Null(StrandEnd(scene, "Rope"));
            Assert.Null(StrandEnd(scene, "Power"));
            Press(scene, SocketAt(scene, 4, "Supply"));
            Press(scene, SocketAt(scene, 5, "PowerIn"));
            Frame(scene);
            Assert.Equal("Connected: Battery to Electric motor.", Status(scene));
            Assert.Equal([WorkshopConnectionDomain.Rope, WorkshopConnectionDomain.Electrical], scene.World.Construction.Connections.Select(link => link.Domain));
        });
    });

    /// <summary>A rope that had to grow while it was led over a Pulley. failure: the words for what comes next stand in the place of the news.</summary>
    [Fact]
    public Task ARopeThatGrewOverAPulleySaysSoFirst() => OnTheRealMachine(scene =>
    {
        Lay(scene, ("pulley", -3, 3), ("pulley", 0, 5), ("pulley", 3, 3));
        Ended(scene.ChangeConnectionAsync(new(new(1), new("Tie"), new(2), new("Tie"), WorkshopConnectionDomain.Rope), true));
        var tight = scene.World.Construction;
        Install(scene, tight with { Connections = new([.. tight.Connections.Select(leg => leg with { RopeLength = leg.RopeLength + .01f })]) });
        TakeTool(scene, "Rope");
        Press(scene, SocketAt(scene, 2, "Tie"));
        Press(scene, SocketAt(scene, 3, "Tie"));
        Assert.Equal("The rope was too short for this and is longer now. The rope runs over Pulley. Choose where it goes on. Escape leaves the end loose.", Status(scene));
    });

    /// <summary>W12. failure: two rows both say "Disconnect rope", and the player takes the wrong rope away; or the strands stay pale.</summary>
    [Fact]
    public Task ARowOfThePanelShowsItsStrand() => OnTheRealMachine(scene =>
    {
        LayRope(scene, RopeBench.OverAPulley);
        Assert.Empty(Select(scene, PartOf(scene, 2)));
        Frame(scene);
        var rows = Descendants<Button>(Choices(scene)).Where(button => button.Text.StartsWith("Remove rope", StringComparison.Ordinal)).ToArray();
        Assert.Equal(["Remove rope to Rope anchor", "Remove rope to Weight"], rows.Select(row => row.Text).Order());
        Settle(scene);
        Assert.Equal((true, true), Strong());
        foreach (var row in rows)
        {
            Point(scene, Reveal(scene, row));
            Assert.Equal(row.Text.EndsWith("Weight", StringComparison.Ordinal) ? (false, true) : (true, false), Strong());
        }
        Point(scene, EmptyBench(scene)); // Control: no row is meant.
        Assert.Equal((true, true), Strong());

        // Whether the rope to the anchor on the left and the one to the Weight on the right have their strength.
        (bool Left, bool Right) Strong()
        {
            var pieces = Descendants<Node3D>(scene).Single(node => node.Name == "WorkshopConnections").GetChildren().OfType<MeshInstance3D>()
                .Where(piece => piece.Visible && Math.Abs(piece.Position.X) > 1).ToArray();
            return (Side(piece => piece.Position.X < 0), Side(piece => piece.Position.X > 0));

            bool Side(Func<MeshInstance3D, bool> there) => Assert.Single(pieces.Where(there)
                .Select(piece => Assert.IsType<StandardMaterial3D>(piece.MaterialOverride).AlbedoColor.A == 1f).Distinct());
        }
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

    private static IEnumerable<(ulong, ulong)> Legs(Workshop scene) => scene.World.Construction.Connections
        .Select(link => (Math.Min(link.Source.Value, link.Target.Value), Math.Max(link.Source.Value, link.Target.Value))).Order();
}
