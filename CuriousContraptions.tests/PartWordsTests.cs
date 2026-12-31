using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>What a part does is read on the page (player-experience.md, "What a part does"; PLAY-PARTS: P1 to P3). The words are the part's own.</summary>
public sealed partial class PalettePlacementTests
{
    /// <summary>P1. Every row says what its part does while the mouse rests on it, whole, over no control and no longer than that. failure: a
    /// new player learns only the name "Clutch", or reads half a sentence.</summary>
    [Theory]
    [InlineData(1440, 900)]
    [InlineData(1366, 650)]
    [InlineData(1280, 720)]
    public void EveryRowSaysWhatItsPartDoes(int width, int height) => OnPage(width, height, 1, (scene, _) =>
    {
        Point(scene, EmptyBench(scene));
        var resting = Shown(scene).Text;
        foreach (var entry in TestBundle.Entries)
        {
            var row = PaletteButton(scene, new(entry.Metadata.Id));
            Point(scene, Reveal(scene, row));
            Assert.Equal($"{entry.Metadata.DisplayName}: {entry.Metadata.Description}", Shown(scene).Text);
            AssertWhole(scene, Shown(scene));
        }
        Point(scene, EmptyBench(scene));
        Assert.Equal(resting, Shown(scene).Text);
    });

    /// <summary>P1. The keyboard reads the rows as well. failure: a player without a mouse learns only the names.</summary>
    [Fact]
    public void ARowReachedWithTheKeyboardSaysWhatItsPartDoes() => OnPage(1440, 900, 1, (scene, _) =>
    {
        Point(scene, EmptyBench(scene));
        PaletteRows(scene)[0].GrabFocus();
        var read = new HashSet<string>();
        for (var step = 0; step < 30; step++)
        {
            Strike(scene, Key.Tab, Key.Tab);
            if (scene.GetViewport().GuiGetFocusOwner() is not Button reached || !reached.HasMeta("part_kind")) continue;
            var part = TestBundle.Entry(new(reached.GetMeta("part_kind").AsString())).Metadata;
            Assert.Equal($"{part.DisplayName}: {part.Description}", Shown(scene).Text);
            read.Add(part.Id);
        }
        Assert.True(read.Count > 5, $"the keyboard reached {read.Count} rows");
    });

    /// <summary>P1. A grey row says why it is grey and still what the part does, also the longest one. failure: in a Run the player presses it in
    /// vain, or cannot look up what a part does.</summary>
    [Fact]
    public void AGreyRowSaysWhyAndWhatItsPartDoes() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Press(scene, Middle(RunButton(scene)));
        foreach (var entry in TestBundle.Entries)
        {
            Point(scene, Reveal(scene, PaletteButton(scene, new(entry.Metadata.Id))));
            Assert.Equal($"{entry.Metadata.DisplayName}: press Back to building first. {entry.Metadata.Description}", Shown(scene).Text);
            AssertWhole(scene, Shown(scene));
        }
    });

    /// <summary>P1. A lesson gives so many of a part, and the row of a used-up part says so. failure: the row is grey for no reason.</summary>
    [Fact]
    public void ARowWithoutPartsSaysThatAllAreUsed() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Open(scene, new("wind_then_release"));
        PlaceAt(scene, new("wound_spring"), new(0, 3, 0));
        Frame(scene);
        var row = PaletteButton(scene, new("wound_spring"));
        Assert.True(row.Disabled, "precondition: the lesson has one spring");
        Point(scene, Reveal(scene, row));
        Assert.Equal($"Wound spring: all of these are on the bench. {DescriptionOf("wound_spring")}", Shown(scene).Text);
    });

    /// <summary>P2. The panel of a chosen part says what it does, placed or fixed and also in a Run, and says nothing once no part is chosen.
    /// failure: the player clicks on a strange machine of a lesson and learns only its name.</summary>
    [Fact]
    public void ThePanelSaysWhatTheChosenPartDoes() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Open(scene, new("wind_then_release"));
        Assert.Null(PanelWords(scene));
        var locked = scene.World.Parts.First(part => part.Locked);
        Assert.Empty(Select(scene, locked));
        Frame(scene);
        Assert.Equal(DescriptionOf(locked.PartId.Value), PanelWords(scene));
        Strike(scene, Key.Escape, Key.Escape);
        Assert.Null(PanelWords(scene));

        Lay(scene, ("flipper", -2, 3), ("wall", 2, 3));
        foreach (var (id, part) in new[] { (1ul, "flipper"), (2ul, "wall") })
        {
            Assert.Empty(Select(scene, PartOf(scene, id)));
            Frame(scene);
            Assert.Equal(DescriptionOf(part), PanelWords(scene));
        }
        Press(scene, Middle(RunButton(scene)));
        Assert.Empty(Select(scene, PartOf(scene, 1)));
        Frame(scene);
        Assert.Equal(DescriptionOf("flipper"), PanelWords(scene));
    });

    private static readonly string[] FirstControls = ["Remove", "Move mode"];

    /// <summary>P2. With the words of any part the panel still shows its first controls without scrolling. failure: the words push Remove and the
    /// handles out of sight in a small window.</summary>
    [Fact]
    public void TheWordsLeaveTheControlsInSight() => OnPage(1366, 650, 1, (scene, _) =>
    {
        foreach (var entry in TestBundle.Entries)
        {
            Lay(scene, (entry.Metadata.Id, 0, 3));
            Assert.Empty(Select(scene, PartOf(scene, 1)));
            for (var frame = 0; frame < 2; frame++) Frame(scene);
            var (panel, words) = (On(Named(scene, "PartSettings")), On(Named(scene, "PartWords")));
            Assert.True(panel.Encloses(words), $"{entry.Metadata.Id}: the words at {words} in {panel}");
            Assert.True(words.Size.Y <= panel.Size.Y / 2, $"{entry.Metadata.Id}: the words take {words.Size.Y} of {panel.Size.Y}");
            foreach (var action in FirstControls)
            {
                var button = ActionButton(scene, action);
                Assert.True(button.IsVisibleInTree() && panel.Encloses(On(button)), $"{entry.Metadata.Id}: {action} at {On(button)} in {panel}");
            }
        }
    });

    private static string DescriptionOf(string part) => TestBundle.Entry(new(part)).Metadata.Description;

    /// <summary>The words about the chosen part in its panel, or nothing.</summary>
    private static string? PanelWords(Workshop scene) => Named(scene, "PartWords") is Label { Visible: true } words && words.IsVisibleInTree() ? words.Text : null;
}
