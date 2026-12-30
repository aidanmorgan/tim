using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>The parts list keeps its rows while a machine is built and run, and shows what may be chosen now.</summary>
public sealed partial class PalettePlacementTests
{
    private static readonly PartId Ramp = new("ramp");

    /// <summary>failure: a lesson offers a ramp that is already used, or does not give it back with Undo.</summary>
    [Fact]
    public void ALessonCountsItsPartsDownAsTheyArePlacedAndUpAgainOnUndo() => OnTheBench(scene =>
    {
        ChooseLesson(scene, new("first_principles"));
        var given = int.Parse(CountOf(scene, Ramp), System.Globalization.CultureInfo.CurrentCulture);
        for (var left = given - 1; left >= 0; left--)
        {
            Choose(scene, Ramp);
            Assert.Empty(ClickBench(scene));
            Assert.Equal(left.ToString(System.Globalization.CultureInfo.CurrentCulture), CountOf(scene, Ramp));
        }
        Assert.True(PaletteButton(scene, Ramp).Disabled, "no ramp is left");

        Assert.Empty(Undo(scene));
        Assert.Equal("1", CountOf(scene, Ramp));
        Assert.False(PaletteButton(scene, Ramp).Disabled, "one ramp is left");
    });

    /// <summary>failure: the list still offers the free workshop's parts in a lesson, or the lesson's in the free workshop.</summary>
    [Fact]
    public void TheListFollowsTheChosenLesson() => OnTheBench(scene =>
    {
        var free = ListedParts(scene);
        ChooseLesson(scene, new("first_principles"));
        Assert.Equal(PuzzleCatalogue.Definition(new("first_principles")).Inventory.Select(row => row.Part.Value), ListedParts(scene));

        ChooseLesson(scene, default);
        Assert.Equal(free, ListedParts(scene));
    });

    /// <summary>failure: a part can be chosen while the machine runs, or none can after Reset.</summary>
    [Fact]
    public void PartsCanBeChosenOnlyWhileBuilding() => OnTheBench(scene =>
    {
        Assert.All(PaletteRows(scene), row => Assert.False(row.Disabled));
        Phase(scene, WorkshopSimulationPhase.Running);
        Assert.All(PaletteRows(scene), row => Assert.True(row.Disabled));
        Phase(scene, WorkshopSimulationPhase.Building);
        Assert.All(PaletteRows(scene), row => Assert.False(row.Disabled));
    });

    /// <summary>The answer to Run is overtaken by the machine's next read, so for a while the machine is only starting. failure: the page keeps
    /// what it showed during the wait: the list grey for good although the player is building again, or a machine that runs and is said to be
    /// starting.</summary>
    [Theory]
    [InlineData(WorkshopSimulationPhase.Building)]
    [InlineData(WorkshopSimulationPhase.Running)]
    public void TheListFollowsThePhaseThatEndsAWait(WorkshopSimulationPhase end)
    {
        var (scene, client) = BenchScene(new PartId("ball"), PlacementAnswer.Applied);
        try
        {
            scene.CancelTool();
            client.HoldNextCompletion = true;
            RunButton(scene).EmitSignal(Button.SignalName.Pressed);
            client.Complete(applicable: false);
            scene._Process(0);
            Assert.Equal(WorkshopSimulationPhase.Starting, scene.World.WorkshopPhase);
            Assert.All(PaletteRows(scene), row => Assert.True(row.Disabled));
            var status = Assert.IsType<StatusLine>(Named(scene, "WorkshopStatus"));
            var waiting = status.Text;

            if (end == WorkshopSimulationPhase.Building) Action(scene, "↶ Reset");
            else
                client.NextRead = client.LastAcknowledgement with
                {
                    Sequence = default, Kind = WorkshopResponseKind.Read, Phase = end, Publication = new(1),
                    Read = client.LastAcknowledgement.Read with { Tick = new(1), PhysicalRevision = new(1) }
                };
            scene.World._Process(0);
            scene._Process(0);
            Assert.Equal(end, scene.World.WorkshopPhase);
            if (end == WorkshopSimulationPhase.Running) Assert.NotEqual(waiting, status.Text);
            Assert.All(PaletteRows(scene), row => Assert.Equal(end != WorkshopSimulationPhase.Building, row.Disabled));
            if (end == WorkshopSimulationPhase.Building)
            {
                Choose(scene, new("ball"));
                Assert.Empty(ClickBench(scene));
                Assert.Single(scene.World.Construction.Instances);
            }
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>failure: Enter takes a part in hand although no row shows that it has the keyboard, because the player pressed that row before:
    /// to choose it, or while it was grey during a run.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARowPressedWithMouseOrFingerDoesNotAnswerToEnter(bool finger) => OnTheBench(scene =>
    {
        Frame(scene);
        var row = PaletteRows(scene)[1];
        PressRow();
        Assert.True(HasChosen(scene), "the press chooses the part");
        Assert.Empty(Cancel(scene));
        Press(scene, Key.Enter);
        Assert.False(HasChosen(scene), "Enter chose the part that was pressed before");

        Phase(scene, WorkshopSimulationPhase.Running);
        Frame(scene);
        PressRow();
        Phase(scene, WorkshopSimulationPhase.Building);
        Frame(scene);
        Press(scene, Key.Enter);
        Assert.False(HasChosen(scene), "Enter chose the part that was pressed while it was grey");

        void PressRow()
        {
            if (finger) Tap(scene, Middle(row));
            else Click(scene, row);
        }
    });

    /// <summary>failure: the rows cannot be reached or chosen with the keyboard, scrolling over the reached row takes the keyboard away from it, or
    /// Enter chooses a part again after it is placed.</summary>
    [Fact]
    public void APartIsChosenWithTheKeyboardOnce() => OnTheBench(scene =>
    {
        Frame(scene);
        var rows = PaletteRows(scene);
        rows[0].GrabFocus();
        Press(scene, Key.Tab);
        Assert.True(rows[1].HasFocus(ignoreHiddenFocus: true), "Tab shows the next row as reached");
        Click(scene, rows[1], MouseButton.WheelDown);
        Assert.True(rows[1].HasFocus(ignoreHiddenFocus: true), "a turn of the wheel presses no row");
        Press(scene, Key.Enter);
        Assert.True(HasChosen(scene), "Enter chooses the part");

        Assert.Empty(ClickBench(scene));
        Assert.Single(scene.World.Construction.Instances);
        Assert.Empty(Cancel(scene));
        Press(scene, Key.Enter);
        Assert.False(HasChosen(scene), "Enter chose the placed part again");
    });

    /// <summary>Space is the key for Run. failure: the player deletes a part, presses Space to run while the delete is checked, and has the part of
    /// the outlined row in hand.</summary>
    [Fact]
    public void SpaceHeldWhileAChangeIsCheckedChoosesNoPart()
    {
        var (scene, client) = BenchScene(new PartId("ball"), PlacementAnswer.Applied);
        try
        {
            Assert.Empty(ClickBench(scene));
            PaletteRows(scene)[1].GrabFocus();
            client.HoldNextCompletion = true;
            PressKey(scene, Key.Delete);
            Stroke(scene, Key.Space, pressed: true);
            client.Complete();
            Assert.Empty(scene.World.Parts);
            Stroke(scene, Key.Space, pressed: false);
            Assert.False(HasChosen(scene), "Space chose the outlined part");
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>A button keeps the keyboard after a click. failure: a player clicks Run and later presses Space to go back to building, and Space
    /// also presses the Run button, so that the machine starts again.</summary>
    [Fact]
    public void SpaceAfterAClickOnRunOnlyEndsTheRun()
    {
        var (scene, client) = BenchScene(new PartId("ball"), PlacementAnswer.Applied);
        try
        {
            scene.CancelTool();
            Frame(scene);
            client.Phase = WorkshopSimulationPhase.Running;
            Click(scene, RunButton(scene));
            Assert.Equal(WorkshopSimulationPhase.Running, scene.World.WorkshopPhase);
            Assert.True(RunButton(scene).HasFocus(), "the button has the keyboard");

            var sent = client.Commands.Count;
            client.Phase = WorkshopSimulationPhase.Building;
            Press(scene, Key.Space);
            Assert.Equal(WorkshopSimulationPhase.Building, scene.World.WorkshopPhase);
            Assert.Equal(sent + 1, client.Commands.Count);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    /// <summary>Architecture guard: placing, Run and Reset change the rows of the list and never build them again. Building the rows of
    /// all parts takes about a tenth of a second on a slow computer, in the moment in which the machine should begin to move.</summary>
    [Fact]
    public void GuardTheRowsAreBuiltOnceForAnInventory() => OnTheBench(scene =>
    {
        var rows = PaletteRows(scene);
        Choose(scene, new("ball"));
        Assert.Empty(ClickBench(scene));
        Phase(scene, WorkshopSimulationPhase.Running);
        Phase(scene, WorkshopSimulationPhase.Building);
        Assert.Equal(rows, PaletteRows(scene));
    });

    /// <summary>Architecture guard: the page does its work once for each drawn frame. The physics runs in the worker, and Godot repeats its own
    /// physics step up to eight times in a late frame, so work in it makes a slow computer slower still.</summary>
    [Fact]
    public void GuardNothingOnThePageWorksInGodotsPhysicsStep() =>
        Assert.DoesNotContain(typeof(Workshop).Assembly.GetTypes(), type => type.GetMethod(nameof(Node._PhysicsProcess),
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly) is not null);

    private void OnTheBench(Action<Workshop> play)
    {
        var (scene, _) = BenchScene(new PartId("ball"), PlacementAnswer.Applied);
        try
        {
            scene.CancelTool();
            play(scene);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { Release(scene); }
    }

    private static void ChooseLesson(Workshop scene, PuzzleId lesson)
    {
        var picker = Assert.IsType<OptionButton>(Named(scene, WorkshopUiControlBoundary.NodeName(WorkshopUiControl.LevelPicker)));
        var title = lesson.IsAuthored ? PuzzleCatalogue.Presentation(lesson).Title : Workshop.FreeWorkshopTitle;
        var index = Enumerable.Range(0, picker.ItemCount).Single(item => picker.GetItemText(item) == title);
        picker.Select(index);
        picker.EmitSignal(OptionButton.SignalName.ItemSelected, index);
        Assert.Equal(lesson, scene.World.Construction.Puzzle.Id);
    }

    /// <summary>A click with the mouse, sent through the window as the player's is.</summary>
    private void Click(Workshop scene, Control control, MouseButton button = MouseButton.Left)
    {
        var at = godot.Tree.Root.GetFinalTransform() * Middle(control);
        foreach (var pressed in new[] { true, false })
        {
            using var click = new InputEventMouseButton { ButtonIndex = button, Pressed = pressed, Position = at, GlobalPosition = at };
            Send(click);
        }
        Frame(scene);
    }

    private void Press(Workshop scene, Key key)
    {
        Stroke(scene, key, pressed: true);
        Stroke(scene, key, pressed: false);
    }

    private void Stroke(Workshop scene, Key key, bool pressed)
    {
        using var stroke = new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pressed };
        Send(stroke);
        Frame(scene);
    }

    private static Button[] PaletteRows(Workshop scene) =>
        Descendants<Button>(Named(scene, "PartsScroll")).Where(button => button.HasMeta("part_kind")).ToArray();

    private static string[] ListedParts(Workshop scene) =>
        PaletteRows(scene).Select(row => row.GetMeta("part_kind").AsString()).ToArray();

    /// <summary>The number at the end of a part's row.</summary>
    private static string CountOf(Workshop scene, PartId part) => Descendants<Label>(PaletteButton(scene, part)).Last().Text;
}
