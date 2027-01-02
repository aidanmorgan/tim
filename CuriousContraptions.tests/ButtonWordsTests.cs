using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>The hint line names a button and says what it does, while the mouse rests on it or the keyboard has it (visual-and-ux-design.md,
/// "Text and states").</summary>
public sealed partial class PalettePlacementTests
{
    /// <summary>Every button with a picture says its name and what it does, each in words of its own and wholly on the page, and the line then
    /// goes back to what the player can do. failure: a player cannot learn what an icon is for, or does not see any more what to do
    /// next.</summary>
    [Theory]
    [InlineData(1440, 900)]
    [InlineData(1366, 650)]
    public void EveryIconIsNamedInTheHintLine(int width, int height) => OnPage(width, height, 1, (scene, _) =>
    {
        PlaceAt(scene, new("wall"), new(0, 3, 0));
        Point(scene, EmptyBench(scene));
        var resting = Shown(scene).Text;
        var said = new Dictionary<string, string>(40);
        ReadIcons();
        Action(scene, "Goal");
        ReadIcons();
        Action(scene, "Menu");
        Action(scene, "Fine rotate");
        ReadIcons();

        void ReadIcons()
        {
            Frame(scene);
            foreach (var button in IconsShown(scene))
            {
                Point(scene, Reveal(scene, button));
                Assert.Same(button, scene.GetViewport().GuiGetHoveredControl());
                var (name, line) = (Label(button), Shown(scene));
                Assert.True(line.Text != resting && line.Text.IndexOf(": ", StringComparison.Ordinal) > 0 && line.Text.EndsWith('.'), $"{name} says '{line.Text}'");
                AssertWhole(scene, line);
                said[name] = line.Text;
                Point(scene, EmptyBench(scene));
                Assert.Equal(resting, Shown(scene).Text);
            }
        }
        Assert.True(said.Count > 20, $"only {string.Join(", ", said.Keys)}");
        Assert.Distinct(said.Values);
        Assert.Equal("Undo: take back the last change.", said["↺ Undo"]);
    });

    /// <summary>The font has every character of the texts on the page, the menu and all parts among them, and of every unit. failure: the player
    /// sees a box in the middle of a word or a unit.</summary>
    [Fact]
    public void TheFontHasEveryCharacterOfThePage() => OnPage(1440, 900, 1, (scene, _) =>
    {
        Action(scene, "Menu");
        Action(scene, "Fine rotate");
        Frame(scene);
        var font = ThemeDB.Singleton.FallbackFont;
        var texts = Descendants<Control>(scene).Where(control => control.IsVisibleInTree()).SelectMany(control => control switch
        {
            OptionButton list => Enumerable.Range(0, list.ItemCount).Select(list.GetItemText),
            Button button => [button.Text],
            Label label => [label.Text],
            LineEdit field => [field.Text],
            _ => Enumerable.Empty<string>()
        }).Concat(Enum.GetValues<ParameterUnit>().Select(ParameterUnitLabels.Of)).ToArray();
        Assert.Contains("Tennis ball", texts);
        Assert.All(texts, text => Assert.All(text.EnumerateRunes(), letter => Assert.True(letter.Value == '\n' || font.HasChar(letter.Value), $"'{letter}' in '{text}'")));
    });

    /// <summary>A switched-off button says why. failure: the player presses it again and again.</summary>
    [Fact]
    public void ASwitchedOffButtonSaysWhy() => OnPage(1440, 900, 1, (scene, _) =>
    {
        Action(scene, "Menu");
        Frame(scene);
        Assert.Equal("Undo: there is nothing to take back.", Says("↺ Undo"));
        Assert.Equal("Pause: run the machine first.", Says("Pause"));
        Press(scene, Middle(RunButton(scene)));
        Assert.Equal("Undo: press Back to building first.", Says("↺ Undo"));
        Assert.Equal("Step: pause the machine first.", Says("Step"));
        Action(scene, "Pause");
        Assert.Equal("Pause: the machine is paused already.", Says("Pause"));

        string Says(string action)
        {
            Point(scene, EmptyBench(scene));
            Point(scene, Middle(ActionButton(scene, action)));
            return Shown(scene).Text;
        }
    });

    /// <summary>A button reached with the keyboard is named too, and one that was only clicked is not once the mouse has left it. failure: a
    /// player without a mouse learns nothing, or the last pressed button's words stay for good.</summary>
    [Fact]
    public void AButtonReachedWithTheKeyboardIsNamed() => OnPage(1440, 900, 1, (scene, _) =>
    {
        Point(scene, EmptyBench(scene));
        var resting = Shown(scene).Text;
        Press(scene, Middle(ActionButton(scene, "Menu")));
        Point(scene, EmptyBench(scene));
        Assert.Equal(resting, Shown(scene).Text);
        var named = 0;
        for (var step = 0; step < 40; step++)
        {
            Strike(scene, Key.Tab, Key.Tab);
            if (scene.GetViewport().GuiGetFocusOwner() is not Button reached || reached.Icon is null || reached.HasMeta("part_kind")) continue;
            Assert.NotEqual(resting, Shown(scene).Text);
            named++;
        }
        Assert.True(named > 5, $"the keyboard reached {named} icons");
    });

    /// <summary>The words of a button never cover a refusal or a check that is under way, and what the page says after the press is read at
    /// once. failure: the player does not learn why nothing happened.</summary>
    [Fact]
    public void AButtonNeverCoversARefusalACheckOrAnAnswer() => InTurn(() =>
    {
        var (scene, client) = BenchScene(new("ball"), PlacementAnswer.Applied, new MemoryStore());
        try
        {
            Frame(scene);
            client.Answer = PlacementAnswer.Rejected;
            Assert.Empty(Click(scene, BenchPlace(scene)));
            var refusal = VisibleStatus(scene);
            Point(scene, Middle(ActionButton(scene, "Goal")));
            Assert.Equal(refusal, Shown(scene).Text);

            client.Answer = PlacementAnswer.Applied;
            client.HoldNextCompletion = true;
            Assert.Empty(Click(scene, BenchPlace(scene)));
            Point(scene, Middle(ActionButton(scene, "Menu")));
            Assert.DoesNotContain("Menu: ", Shown(scene).Text, StringComparison.Ordinal);
            client.Complete();
            Frame(scene);

            Action(scene, "Menu");
            Point(scene, EmptyBench(scene));
            Point(scene, Middle(ActionButton(scene, "Save")));
            Assert.StartsWith("Save: ", Shown(scene).Text, StringComparison.Ordinal);
            Press(scene, Middle(ActionButton(scene, "Save")));
            Assert.Equal(SavedWords, Shown(scene).Text);
        }
        finally { Release(scene); }
    });

    /// <summary>The same press answers with the same words, and they stay the second time as well. A look at the button without a press
    /// brings the earlier line back. failure: the answer to the second Save flashes by, and the player does not know whether it was done.</summary>
    [Fact]
    public void AnAnswerThatIsGivenAgainStays() => InTurn(() =>
    {
        const string action = "Save", answer = SavedWords;
        var (scene, _) = BenchScene(new("ball"), PlacementAnswer.Applied, new MemoryStore());
        try
        {
            for (var time = 1; time <= 2; time++)
            {
                PlaceAt(scene, new("ball"), new(-6 + 3 * time, 3, 0));
                Frame(scene);
                if (!ActionButton(scene, action).IsVisibleInTree()) Action(scene, "Menu");
                Point(scene, EmptyBench(scene));
                var earlier = Shown(scene).Text;
                Point(scene, Middle(ActionButton(scene, action)));
                Assert.StartsWith(action + ": ", Shown(scene).Text, StringComparison.Ordinal);
                Point(scene, EmptyBench(scene));
                Assert.Equal(earlier, Shown(scene).Text);

                Point(scene, Middle(ActionButton(scene, action)));
                Press(scene, Middle(ActionButton(scene, action)));
                for (var frame = 0; frame < 3; frame++) Frame(scene);
                Assert.True(answer == Shown(scene).Text, $"time {time}: '{Shown(scene).Text}'");
            }
        }
        finally { Release(scene); }
    });

    /// <summary>Two parts of a kind are taken back with the same words. failure: the player sees the second Undo only as the button's words.</summary>
    [Fact]
    public void ASecondUndoWithTheSameWordsIsReadAsWell() => OnPage(1440, 900, 1, (scene, _) =>
    {
        PlaceAt(scene, new("wall"), new(-3, 3, 0));
        PlaceAt(scene, new("wall"), new(3, 3, 0));
        var said = new List<string>(2);
        for (var time = 0; time < 2; time++)
        {
            Point(scene, EmptyBench(scene));
            Point(scene, Middle(ActionButton(scene, "↺ Undo")));
            Press(scene, Middle(ActionButton(scene, "↺ Undo")));
            Frame(scene);
            said.Add(Shown(scene).Text);
        }
        Assert.Empty(scene.World.Parts);
        Assert.All(said, words => Assert.StartsWith("Undone: ", words, StringComparison.Ordinal));
        Assert.Equal(said[0], said[1]);
    });

    /// <summary>The page goes on finding out where a rope can start while the mouse rests on a button. failure: the button's words go away
    /// although nothing new was said.</summary>
    [Fact]
    public void AButtonIsNamedWhileThePointsAreJudged() => OnPage(1440, 900, 1, (scene, _) =>
    {
        for (var x = -4; x <= 4; x += 2) PlaceAt(scene, new("rope_anchor"), new(x, 3, 0));
        scene.JudgingTime = TimeSpan.Zero;
        Strike(scene, Key.Key1, Key.Key1);
        Assert.StartsWith("Rope: ", Shown(scene).Text, StringComparison.Ordinal);
        Point(scene, Middle(ActionButton(scene, "Goal")));
        for (var frame = 0; frame < 12; frame++)
        {
            Assert.StartsWith("Goal: ", Shown(scene).Text, StringComparison.Ordinal);
            Frame(scene);
        }
    });

    /// <summary>Nothing floats over the page while the mouse rests on a button. failure: a dark bar without a word covers the hint line, as it
    /// did on every icon.</summary>
    [Fact]
    public void NothingFloatsBesideAButton() => OnPage(1440, 900, 1, (scene, _) =>
    {
        Point(scene, Middle(ActionButton(scene, "↺ Undo")));
        using var rest = godot.Tree.CreateTimer(1); // Longer than the engine waits before it shows its own bar.
        while (rest.TimeLeft > 0) Frame(scene);
        Assert.StartsWith("Undo: ", Shown(scene).Text, StringComparison.Ordinal);
        Assert.DoesNotContain(godot.Tree.Root.FindChildren("*", "Popup", true, false).Concat(godot.Tree.Root.GetChildren(true)),
            node => node is Popup { Visible: true });
    });

    /// <summary>Whatever the page can say stands whole on the hint line, inside the page and over no button: each refusal, also with the words
    /// for what still waited. failure: the second line hangs below the window.</summary>
    [Theory]
    [InlineData(1440, 900)]
    [InlineData(1366, 650)]
    public void EveryRefusalStandsWholeOnTheHintLine(int width, int height) => OnPage(width, height, 1, (scene, _) =>
    {
        var lost = WorkshopRejectionWords.NotKeptIn(PuzzleCatalogue.Playable.MaxBy(lesson => PuzzleCatalogue.Presentation(lesson).Title.Length));
        var refusals = Enum.GetValues<WorkshopRejection>().Where(reason => reason != WorkshopRejection.None).SelectMany(reason =>
        {
            var result = new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, reason);
            return new[] { WorkshopRejectionWords.Of(result), WorkshopRejectionWords.Of(result, RefusedRequest.Load) + " Your machine stays as it is.", WorkshopRejectionWords.OfReset(result, lost), WorkshopRejectionWords.OfCancel(result), WorkshopRejectionWords.Stopped(reason) };
        })
            .Concat(PuzzleCatalogue.Playable.SelectMany(lesson => new[] { WorkshopRejectionWords.KeptFromElsewhere, WorkshopRejectionWords.NotFetched, WorkshopRejectionWords.NotKept,
                "Your last machine here is now too large for this device. It is still in Load." }.Select(news => $"{news} {PuzzleCatalogue.Presentation(lesson).Task}")))
            .Concat(Enum.GetValues<PlacementRefusal>().Where(refusal => refusal != PlacementRefusal.None).Select(WorkshopBenchPlacement.RefusalMessage))
            .Concat(ConnectionAdmissionTests.Causes.Select(cause => ConnectionCauses.Text(cause.Data)))
            .Concat(PuzzleCatalogue.Playable.Select(lesson => PuzzleCatalogue.Presentation(lesson).Task))
            .Concat(RefusedLoads.All("Compiled identity storage is exhausted.").Select(refusal => WorkshopRejectionWords.OfThrown(refusal, RefusedRequest.Load) + " Your machine stays as it is."))
            .Concat([
                WorkshopRejectionWords.FixedPart, WorkshopRejectionWords.NoMoreOfThese, WorkshopRejectionWords.MachineFull,
                WorkshopRejectionWords.NothingToSet, WorkshopRejectionWords.ChooseMovable, WorkshopRejectionWords.ChooseToRemove,
                "Nothing at this depth can be joined by a power wire yet. Put down Exactly one gate and Repeating clock first.",
                "Nothing at this depth can be joined by a power wire yet. In the settings of Fan, set \"Runs on\" to \"Its own power\" first.",
                "This part is not set to use that. In its settings, set \"Runs on\" to \"Its own power\".",
                "This part is not set to use that. This part belongs to the puzzle and stays as it is.",
                "Rope: choose where it ends. It may run over Pulley on the way. Escape puts it away.",
                "The rope was too short for this and is longer now. Click Impact lever again to go on from there.",
                "Connected: Rope anchor to Impact lever. Click Impact lever again to go on from there.",
                "The rope runs over Pulley. Choose where it goes on. Escape leaves the end loose.",
                "The rope was too short for this and is longer now. The rope ends loose at Pulley. Click Pulley to go on.",
                "Connected: Rope anchor to Pulley. The rope ends loose at Pulley. Click Pulley to go on.",
                "Connected: Rope anchor to Pulley. The other end is still loose at Pulley.",
                "The Run is over after 12 s. Press Back to building to change the machine.",
                "The browser does not answer. Look in Load whether your machine was saved.",
                "The browser does not answer. Look in Load whether your last Save in \"" +
                    PuzzleCatalogue.Playable.Select(lesson => PuzzleCatalogue.Presentation(lesson).Title).MaxBy(title => title.Length) + "\" worked.",
                "This browser did not save your machine.", "The browser did not delete this.", "Loaded, but not everything can be shown. Reload the page."
            ]);
        foreach (var refusal in refusals.Distinct())
        {
            StatusLabel(scene).Text = refusal + " What was still waiting is not done.";
            Frame(scene);
            AssertWhole(scene, Shown(scene));
        }
    });

    /// <summary>The words that stand on the hint line now.</summary>
    private static Label Shown(Workshop scene) =>
        Assert.Single(Named(scene, "WorkshopStatus").GetParent().GetChildren().OfType<Label>(), line => line.IsVisibleInTree());

    private static void AssertWhole(Workshop scene, Label line)
    {
        var (page, words) = (scene.GetViewport().GetVisibleRect(), On(line.GetParent<Control>()));
        Assert.True(line.GetLineCount() * line.GetLineHeight() <= On(line).Size.Y + 1, $"'{line.Text}' has {line.GetLineCount()} lines in {On(line)}");
        Assert.True(page.Encloses(words), $"'{line.Text}' at {words} on a page of {page}");
        Assert.All(Standing(scene), control => Assert.False(control.Value.Intersects(words), $"'{line.Text}' at {words} covers {control.Key} at {control.Value}"));
    }

    private static Button[] IconsShown(Workshop scene) =>
        [.. Descendants<Button>(scene).Where(button => button.IsVisibleInTree() && button.HasMeta("action_label") && !button.HasMeta("part_kind") &&
            (button.Icon is not null || button.Name.ToString().EndsWith("Tool", StringComparison.Ordinal)))];

    /// <summary>Scrolls the list of the button to it. The button's middle.</summary>
    private Vector2 Reveal(Workshop scene, Button button)
    {
        for (var parent = button.GetParent(); parent is not null; parent = parent.GetParent())
            if (parent is ScrollContainer list) { list.EnsureControlVisible(button); Frame(scene); }
        return Middle(button);
    }

    /// <summary>The mouse moves here and rests.</summary>
    private void Point(Workshop scene, Vector2 at)
    {
        var place = godot.Tree.Root.GetFinalTransform() * at;
        using var move = new InputEventMouseMotion { Position = place, GlobalPosition = place };
        Send(move);
        Frame(scene);
    }
}
