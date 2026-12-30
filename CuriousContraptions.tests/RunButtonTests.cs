using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>What a press on Run, on Undo and on Pause does at each moment, and in which view the player builds (player-experience.md,
/// "Run, Undo and the view").</summary>
public sealed partial class PalettePlacementTests
{
    public enum RunPresses { One, DoubleClick, Two, KeyTwice, KeyHeld }

    public static TheoryData<RunPresses, bool> RunPressesAtBothMoments
    {
        get
        {
            var rows = new TheoryData<RunPresses, bool>();
            foreach (var presses in Enum.GetValues<RunPresses>())
                foreach (var slowChange in new[] { false, true }) rows.Add(presses, slowChange);
            return rows;
        }
    }

    /// <summary>Two presses on Run are two wishes, and the second half of a double-click is none: while a slow change is checked and while the
    /// machine starts. failure: a double-click starts the machine and stops it again, or a player who changes his mind cannot go
    /// back.</summary>
    [Theory]
    [MemberData(nameof(RunPressesAtBothMoments))]
    public void RunDoesWhatItsButtonSaysAtThePress(RunPresses presses, bool slowChange) => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        var run = AskedSlowly(scene, client, slowChange);
        switch (presses)
        {
            case RunPresses.One: Press(scene, run); break;
            case RunPresses.DoubleClick: DoubleClick(scene, run); break;
            case RunPresses.Two: Press(scene, run); Press(scene, Middle(RunButton(scene))); break;
            case RunPresses.KeyTwice: Strike(scene, Key.Space, Key.Space); Strike(scene, Key.Space, Key.Space); break;
            case RunPresses.KeyHeld: HoldKey(scene, Key.Space); break;
            default: throw new ArgumentOutOfRangeException(nameof(presses));
        }
        var goesBack = presses is RunPresses.Two or RunPresses.KeyTwice;
        if (!goesBack) Assert.Equal("Back to building", RunWord(scene));
        client.Complete();
        Frame(scene);
        Assert.Equal(goesBack ? (WorkshopSimulationPhase.Building, "Run") : (WorkshopSimulationPhase.Running, "Back to building"),
            (scene.World.WorkshopPhase, RunWord(scene)));
    }));

    /// <summary>A double-click on "Back to building" leads back once. failure: its second half starts the machine again.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADoubleClickOnTheWayBackStartsNothing(bool slowChange) => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        Press(scene, AskedSlowly(scene, client, slowChange));
        Assert.Equal("Back to building", RunWord(scene));
        DoubleClick(scene, Middle(RunButton(scene)));
        client.Complete();
        Frame(scene);
        Assert.Equal((WorkshopSimulationPhase.Building, "Run", slowChange ? 0 : 1), (scene.World.WorkshopPhase, RunWord(scene),
            client.Commands.Count(command => command.Kind == WorkshopCommandKind.Run)));
    }));

    /// <summary>Holds the next answer back: that of a part being placed, or that of the Run itself. The place of the Run button.</summary>
    private Vector2 AskedSlowly(Workshop scene, PlacementClient client, bool slowChange)
    {
        Choose(scene, new("ball"));
        client.HoldNextCompletion = slowChange;
        Press(scene, BenchPlace(scene));
        Assert.Equal(slowChange, client.HasHeldCompletion);
        client.HoldNextCompletion = !slowChange;
        return Middle(RunButton(scene));
    }

    private static string RunWord(Workshop scene) => RunButton(scene).Text;

    /// <summary>Two quick clicks as the system reports them: it marks the second press.</summary>
    private void DoubleClick(Workshop scene, Vector2 at)
    {
        Press(scene, at);
        var place = godot.Tree.Root.GetFinalTransform() * at;
        foreach (var pressed in new[] { true, false })
        {
            using var second = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, DoubleClick = pressed, Position = place, GlobalPosition = place };
            Send(second);
        }
        Frame(scene);
    }

    private void HoldKey(Workshop scene, Key code)
    {
        for (var beat = 0; beat < 6; beat++)
        {
            using var held = new InputEventKey { PhysicalKeycode = code, Keycode = code, Pressed = beat < 5, Echo = beat is > 0 and < 5 };
            Send(held);
            Frame(scene);
        }
    }

    /// <summary>Pause and then Step, pressed at once, are both taken. failure: Step is still off until the machine has answered, and the player
    /// presses it for nothing.</summary>
    [Fact]
    public void PauseAndThenStepAtOnceAreBothTaken() => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        Action(scene, "Menu");
        RunButton(scene).EmitSignal(Button.SignalName.Pressed);
        Frame(scene);
        client.HoldNextCompletion = true;
        Press(scene, Middle(ActionButton(scene, "Pause")));
        Press(scene, Middle(ActionButton(scene, "Step")));
        client.Complete();
        Frame(scene);
        Assert.Equal([WorkshopCommandKind.Run, WorkshopCommandKind.Pause, WorkshopCommandKind.Step], client.Commands.Select(command => command.Kind));
        Assert.Equal(WorkshopSimulationPhase.Paused, scene.World.WorkshopPhase);
    }));

    /// <summary>However late the answer to Pause or Resume comes, the line then says what the machine does. The page may have been drawn
    /// meanwhile or not. failure: on a slow page the line still says something general, and the player cannot tell whether the machine
    /// stands or runs.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(20)]
    public void ALateAnswerToPauseSaysWhatTheMachineDoes(int picturesMeanwhile) => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        Press(scene, Middle(RunButton(scene)));
        var running = Status(scene);
        Answered("Pause");
        Assert.Contains("Paused", Status(scene), StringComparison.Ordinal);
        Answered("Resume");
        Assert.Equal(running, Status(scene));

        void Answered(string action)
        {
            client.HoldNextCompletion = true;
            Action(scene, action);
            for (var picture = 0; picture < picturesMeanwhile; picture++) Frame(scene);
            client.Complete();
        }
    }));

    /// <summary>Undo can be pressed while there is something to take back or a change is being checked, the first one too, and never during a
    /// Run or on the way back. failure: the button promises what it does not do, or it is off while a slow change could be taken
    /// back.</summary>
    [Fact]
    public void UndoIsOnWhenItCanTakeSomethingBack() => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        bool On() { Frame(scene); return !ActionButton(scene, "↺ Undo").Disabled; }
        Assert.False(On(), "nothing is built yet");
        Choose(scene, new("ball"));
        client.HoldNextCompletion = true;
        Press(scene, BenchPlace(scene));
        Assert.True(On(), "the first change is being checked");
        client.Complete();
        Assert.True(On(), "the ball can be taken back");

        client.HoldNextCompletion = true;
        Press(scene, Middle(RunButton(scene)));
        Assert.False(On(), "the machine starts");
        client.Complete();
        Assert.False(On(), "the machine runs");
        client.HoldNextCompletion = true;
        Press(scene, Middle(RunButton(scene)));
        Assert.False(On(), "the machine goes back");
        client.Complete();
        Assert.True(On(), "the player builds again");

        Press(scene, Middle(ActionButton(scene, "↺ Undo")));
        Assert.Empty(scene.World.Parts);
        Assert.False(On(), "all is taken back");
    }));

    /// <summary>The key for Undo says why it does nothing during a Run. failure: the player presses it again and again.</summary>
    [Fact]
    public void TheKeyForUndoSaysWhyItRestsDuringARun() => InTurn(() => OnPage(1366, 650, 1, (scene, client) =>
    {
        Choose(scene, new("ball"));
        Press(scene, BenchPlace(scene));
        Press(scene, Middle(RunButton(scene)));
        var asked = client.Commands.Count;
        Strike(scene, Key.Z, Key.Z, control: true);
        Assert.Equal((asked, 1, "Press Back to building first."), (client.Commands.Count, scene.World.Parts.Count, Status(scene)));
    }));

    /// <summary>Every lesson and the Free workshop open in the angled view, also when the player was in the front view. The one before it was
    /// left there each time. failure: a lesson opens flat, and the player does not see that the bench is deep.</summary>
    [Fact]
    public void EveryLevelOpensInTheAngledView() => OnPage(1366, 650, 1, (scene, _) =>
    {
        PuzzleId[] levels = [.. PuzzleCatalogue.Playable, default];
        Assert.All(levels, level =>
        {
            Action(scene, "Front view");
            Assert.False(IsAngled(scene), "precondition: the front view is flat");
            Open(scene, level);
            Assert.True(IsAngled(scene), $"{scene.World.Construction.Puzzle.Id} opens flat");
        });
    });

    /// <summary>Where the slope stands before the receiver, the lesson opens from an angle that shows the receiver's mouth: a press on its
    /// left, right and near side takes the receiver. Over its far side the pointer meets the wall behind. failure: the slope hides the place where the ball has to go.</summary>
    [Fact]
    public void BounceIntoDepthOpensWithItsReceiverInSight() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Open(scene, new("bumper_depth"));
        var receiver = Assert.Single(scene.World.Parts, part => part.PartId == new PartId("basket"));
        Vector3[] sides = [new(.5f, .6f, 0), new(-.5f, .6f, 0), new(0, .6f, .5f)];
        Assert.All(sides, side =>
        {
            Press(scene, OnBench(scene, receiver.Position + side));
            Assert.Contains(Descendants<Label>(scene), label => label.IsVisibleInTree() && label.Text == receiver.Definition.Title + " · fixed");
            Strike(scene, Key.Escape, Key.Escape);
        });
    });

    /// <summary>The first page and a loaded machine show the angled view too. failure: Load puts the player into the flat view.</summary>
    [Fact]
    public void TheFirstPageAndALoadedMachineAreShownAngled()
    {
        var (scene, _) = BenchScene(new("ball"), PlacementAnswer.Applied, new MemoryStore());
        try
        {
            Assert.True(IsAngled(scene), "the first page is flat");
            Assert.Empty(ClickBench(scene));
            Action(scene, "Save");
            Action(scene, "Front view");
            Action(scene, "Load");
            Assert.Equal("Construction loaded. Ready to run.", Status(scene));
            Assert.True(IsAngled(scene), "the loaded machine is shown flat");
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>A Run and the way back leave the camera where the player put it, in a lesson and in the front view that he has chosen.
    /// failure: after each try the player has to turn and zoom again.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARunAndTheWayBackKeepThePlayersCamera(bool front) => OnPage(1366, 650, 1, (scene, _) =>
    {
        Open(scene, PuzzleCatalogue.Playable[0]);
        var opened = Camera(scene);
        Action(scene, front ? "Front view" : "View ↷");
        Wheel(scene, EmptyBench(scene), MouseButton.WheelUp);
        var chosen = Camera(scene);
        Assert.False(chosen.Pose.IsEqualApprox(opened.Pose), "precondition: the player has moved the camera");
        Press(scene, Middle(RunButton(scene)));
        Assert.Equal(WorkshopSimulationPhase.Running, scene.World.WorkshopPhase);
        Press(scene, Middle(RunButton(scene)));
        Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
        var kept = Camera(scene);
        Assert.True(chosen.Pose.IsEqualApprox(kept.Pose) && Mathf.IsEqualApprox(chosen.Size, kept.Size), $"{chosen} became {kept}");
    });

    private static (Transform3D Pose, float Size) Camera(Workshop scene)
    {
        var camera = Assert.Single(Descendants<Camera3D>(scene));
        return (camera.GlobalTransform, camera.Size);
    }

    /// <summary>Seen from above and from the side: a square on the bench has a height and no upright edges on the page.</summary>
    private static bool IsAngled(Workshop scene)
    {
        var camera = Assert.Single(Descendants<Camera3D>(scene));
        var way = camera.UnprojectPosition(BenchMiddle + Vector3.Back) - camera.UnprojectPosition(BenchMiddle);
        return Math.Abs(way.X) > 1 && Math.Abs(way.Y) > 1;
    }
}
