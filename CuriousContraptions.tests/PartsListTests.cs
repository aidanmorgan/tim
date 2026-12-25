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

    /// <summary>The answer to Run is overtaken by the machine's next read, so for a while the machine is only starting. failure: the list keeps
    /// what it showed during the wait: grey for good although the player is building again, or on offer beside a running machine.</summary>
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

    /// <summary>failure: after a part is placed, Space chooses that part again instead of running the machine.</summary>
    [Fact]
    public void ThePlacedPartsRowDoesNotKeepTheKeyboard() => OnTheBench(scene =>
    {
        var row = PaletteButton(scene, new("ball"));
        row.GrabFocus();
        Choose(scene, new("ball"));
        Assert.True(row.HasFocus(), "precondition: the chosen row has the keyboard");
        Assert.Empty(ClickBench(scene));
        Assert.Single(scene.World.Construction.Instances);
        Assert.False(scene.GetViewport().GuiGetFocusOwner() is Button owner && owner.HasMeta("part_kind"));
    });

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

    private static Button[] PaletteRows(Workshop scene) =>
        Descendants<Button>(Named(scene, "PartsScroll")).Where(button => button.HasMeta("part_kind")).ToArray();

    private static string[] ListedParts(Workshop scene) =>
        PaletteRows(scene).Select(row => row.GetMeta("part_kind").AsString()).ToArray();

    /// <summary>The number at the end of a part's row.</summary>
    private static string CountOf(Workshop scene, PartId part) => Descendants<Label>(PaletteButton(scene, part)).Last().Text;
}
