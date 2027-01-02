using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>The lists in a small window under a finger. Every touch goes in where the browser's do, at the engine's input, so the
/// engine itself decides what a list or button takes and reports the finger as a mouse too.</summary>
public sealed partial class PalettePlacementTests
{
    /// <summary>Swipes that begin on the parts' names bring the last part into reach and then the first again, and choose nothing. A tap
    /// then chooses the last part, and a tap on the bench places it. failure: a name keeps the finger to itself, so the list stands
    /// still and the parts below its edge cannot be reached; or the part under the swiping finger is chosen.</summary>
    [Theory]
    [InlineData(412, 915)]
    [InlineData(915, 412)]
    public void SwipesOnTheNamesReachEveryPartAndOnlyATapChooses(int width, int height) => InWindow(new(width, height), scene =>
    {
        scene.CancelTool();
        Frame(scene);
        var list = Named(scene, "PartsScroll");
        var rows = Descendants<Button>(list).ToArray();
        Assert.False(Shows(list, rows[^1]), "precondition: the list is longer than its window");

        SwipeUntilShown(scene, list, rows[^1], -1);
        SwipeUntilShown(scene, list, rows[0], 1);
        SwipeUntilShown(scene, list, rows[^1], -1);
        // At the end the list has nowhere to go; the finger still lifts over another name.
        Swipe(scene, Middle(rows[^1]), Middle(rows[^4]));
        Assert.False(HasChosen(scene), "a swipe chose a part");

        var last = rows[^1].GetMeta("part_kind").AsString();
        Tap(scene, Middle(rows[^1]));
        Tap(scene, Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(BenchMiddle));
        Assert.Equal(last, Assert.Single(scene.World.Construction.Instances).PartId.Value);
    });

    /// <summary>A touch that lands on a list that still glides stops it and chooses nothing; the next tap chooses. failure: a player who
    /// stops the list has a part in hand that happened to pass under the finger.</summary>
    [Theory]
    [InlineData(412, 915)]
    [InlineData(915, 412)]
    public void ATapOnAGlidingListOnlyStopsIt(int width, int height) => InWindow(new(width, height), scene =>
    {
        scene.CancelTool();
        Frame(scene);
        var list = Assert.IsAssignableFrom<ScrollContainer>(Named(scene, "PartsScroll"));
        var from = Middle(MiddleButton(list));
        Swipe(scene, from, from + new Vector2(0, -60), flung: true);
        Assert.True(Moves(list), "precondition: the list glides on");

        Tap(scene, Middle(MiddleButton(list)));
        Assert.False(HasChosen(scene), "the touch that stopped the list chose a part");
        Assert.False(Moves(list), "the list glides on under the finger");
        Tap(scene, Middle(MiddleButton(list)));
        Assert.True(HasChosen(scene), "a tap on the standing list chooses");
    });

    /// <summary>A finger that strays sideways or flatly down on one name chooses nothing and scrolls nothing. failure: it chooses the
    /// part, although it was no tap.</summary>
    [Theory]
    [InlineData(412, 915, 0)]
    [InlineData(412, 915, 15)]
    [InlineData(915, 412, 0)]
    [InlineData(915, 412, 15)]
    public void AFingerThatStraysSidewaysOnANameChoosesNothing(int width, int height, float down) => InWindow(new(width, height), scene =>
    {
        scene.CancelTool();
        Frame(scene);
        var list = Assert.IsAssignableFrom<ScrollContainer>(Named(scene, "PartsScroll"));
        var row = MiddleButton(list);
        var to = row.GetGlobalTransformWithCanvas() * (row.Size / 2 + new Vector2(60, down));
        Swipe(scene, Middle(row), to);
        Assert.False(HasChosen(scene));
        Assert.Equal(0, list.ScrollVertical);
        Tap(scene, Middle(row));
        Assert.True(HasChosen(scene), "control: a tap on the same name chooses");
    });

    /// <summary>A finger that leaves the list sideways chooses nothing and puts nothing down. failure: lifting it over the bench places
    /// the part it was pressed on.</summary>
    [Fact]
    public void AFingerThatLeavesTheListOverTheBenchChoosesNothing() => InWindow(new(915, 412), scene =>
    {
        scene.CancelTool();
        Frame(scene);
        var list = Named(scene, "PartsScroll");
        var row = Descendants<Button>(list).First(button => Shows(list, button));
        var bench = Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(BenchMiddle);
        Swipe(scene, Middle(row), bench);
        Tap(scene, bench);
        Assert.Empty(scene.World.Construction.Instances);
    });

    /// <summary>The menu scrolls under a finger on its buttons, which act on a tap alone. The Lift button keeps its drag. failure: the
    /// menu stands still, a swipe presses the button under it, or the menu slides away under a part being lifted.</summary>
    [Theory]
    [InlineData(412, 915)]
    [InlineData(915, 412)]
    public void TheMenuScrollsUnderAFingerAndLiftKeepsItsDrag(int width, int height) => InWindow(new(width, height), scene =>
    {
        Tap(scene, Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(BenchMiddle));
        var part = Assert.Single(scene.World.Parts);
        var list = OpenMenu(scene);
        var (fine, lift) = (MenuButton(list, "Fine rotate"), MenuButton(list, "↕ Lift"));
        SwipeUntilShown(scene, list, fine, -1);
        Assert.False(lift.IsVisibleInTree(), "a swipe pressed the button");
        Tap(scene, Middle(fine));
        Assert.True(lift.IsVisibleInTree(), "a tap opens the fine controls");

        SwipeUntilShown(scene, list, lift, -1);
        var (standing, scrolled) = (part.Position, list.ScrollVertical);
        Swipe(scene, Middle(lift), Middle(lift) + new Vector2(0, -80));
        Assert.True(part.Position.Y > standing.Y, "the part did not rise with the finger");
        Assert.Equal(scrolled, list.ScrollVertical);
    });

    /// <summary>A choice in the menu opens under a tap and stays shut under a swipe. failure: it opens at the press, over the menu that
    /// the finger is about to scroll, and takes every touch after it.</summary>
    [Theory]
    [InlineData(412, 915)]
    [InlineData(915, 412)]
    public void AChoiceInTheMenuOpensOnATapAndNotOnASwipe(int width, int height) => InWindow(new(width, height), scene =>
    {
        var list = OpenMenu(scene);
        var choice = Assert.IsType<OptionButton>(Named(scene, "Atmosphere"));
        SwipeUntilShown(scene, list, choice, -1);
        Swipe(scene, Middle(choice), Middle(choice) + new Vector2(0, -200));
        Assert.False(choice.GetPopup().Visible);
        SwipeUntilShown(scene, list, choice, 1);
        Tap(scene, Middle(choice));
        Assert.True(choice.GetPopup().Visible);
        choice.GetPopup().Hide();
    });

    /// <summary>During a Run a tap on Pause, Resume or Step gives that one command, and a swipe that begins there scrolls the menu and gives
    /// none. The page sets these buttons anew in every frame, also while the finger is down. failure: a swipe stops or steps the machine,
    /// or the frames under the finger take its tap away.</summary>
    [Theory]
    [InlineData(WorkshopCommandKind.Pause)]
    [InlineData(WorkshopCommandKind.Resume)]
    [InlineData(WorkshopCommandKind.Step)]
    public void ATapOnAPlaybackButtonPressesItAndASwipeDoesNot(WorkshopCommandKind kind) => InWindow(new(915, 412), new("ball"), (scene, client) =>
    {
        Phase(scene, WorkshopSimulationPhase.Running);
        if (kind != WorkshopCommandKind.Pause) Phase(scene, WorkshopSimulationPhase.Paused);
        var list = OpenMenu(scene);
        var button = MenuButton(list, kind switch
        {
            WorkshopCommandKind.Pause => "Pause",
            WorkshopCommandKind.Resume => "Resume",
            WorkshopCommandKind.Step => "Step",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "This command has no playback button.")
        });
        SwipeUntilShown(scene, list, button, -1);
        var (asked, scrolled, from) = (client.Commands.Count, list.ScrollVertical, Middle(button));
        var to = from + new Vector2(0, -60);
        Touch(from, true);
        DrawFrames();
        Drag(from, to);
        DrawFrames();
        Touch(to, false);
        DrawFrames();
        Assert.NotEqual(scrolled, list.ScrollVertical);
        Assert.Equal(asked, client.Commands.Count);

        SwipeUntilShown(scene, list, button, 1);
        Touch(Middle(button), true);
        DrawFrames();
        Assert.Equal(asked, client.Commands.Count);
        Touch(Middle(button), false);
        DrawFrames();
        Assert.Equal(kind, Assert.Single(client.Commands.Skip(asked)).Kind);

        void DrawFrames()
        {
            for (var frame = 0; frame < 3; frame++) Frame(scene);
        }
    });

    /// <summary>A swipe that begins on the difficulty scrolls the menu and leaves the difficulty; a sideways drag and a tap set it.
    /// failure: scrolling past it changes how the puzzle is judged, or it can no longer be set by a finger.</summary>
    [Theory]
    [InlineData(412, 915)]
    [InlineData(915, 412)]
    public void ASwipeFromTheDifficultyScrollsAndOnlyADragOrTapSetsIt(int width, int height) => InWindow(new(width, height), scene =>
    {
        var list = OpenMenuWithFineControls(scene);
        var slider = Assert.Single(Descendants<HSlider>(list));
        SwipeUntilShown(scene, list, slider, 1);
        slider.Value = 10; // The finger lands on the middle, which stands for 50.
        AssertScrollsFrom(scene, list, slider);
        Assert.Equal(10, slider.Value);

        SwipeUntilShown(scene, list, slider, 1);
        var scrolled = list.ScrollVertical;
        Swipe(scene, Middle(slider), slider.GetGlobalTransformWithCanvas() * new Vector2(slider.Size.X * .9f, slider.Size.Y / 2));
        Assert.InRange(slider.Value, 75, 100);
        Assert.Equal(scrolled, list.ScrollVertical);
        Tap(scene, slider.GetGlobalTransformWithCanvas() * new Vector2(slider.Size.X * .2f, slider.Size.Y / 2));
        Assert.InRange(slider.Value, 5, 35);
    });

    /// <summary>A swipe that begins on the depth's number scrolls the menu and leaves the number alone; a tap brings up the digits.
    /// failure: a swipe opens the digits over the menu, or a tap leaves the player without any.</summary>
    [Theory]
    [InlineData(412, 915)]
    [InlineData(915, 412)]
    public void ASwipeFromTheDepthNumberScrollsAndOnlyATapBringsTheDigits(int width, int height) => InWindow(new(width, height), scene =>
    {
        var list = OpenMenuWithFineControls(scene);
        var field = Named(scene, "LayerDepth");
        SwipeUntilShown(scene, list, field, -1);
        AssertScrollsFrom(scene, list, field);
        Assert.False(Digits(scene).IsVisibleInTree());

        SwipeUntilShown(scene, list, field, -1);
        Tap(scene, Middle(field));
        Assert.True(Digits(scene).IsVisibleInTree());
    });

    /// <summary>A lift counts as a tap only on the list where the finger landed. failure: when the list has closed, or the finger has left
    /// it, the press goes to whatever stands there and puts a part down or chooses one.</summary>
    [Theory]
    [InlineData(412, 915)]
    [InlineData(915, 412)]
    public void ALiftOffTheListPressesNothing(int width, int height) => InWindow(new(width, height), scene =>
    {
        // The menu stands over the middle of the bench here, and the tool is in hand, so a press that reaches the bench places a part.
        OpenMenu(scene);
        var menu = Named(scene, "WorkshopMenu");
        var at = Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(BenchMiddle);
        menu.Position += menu.GetGlobalTransformWithCanvas().AffineInverse() * at - menu.Size / 2;
        Touch(at, true);
        menu.Visible = false;
        Touch(at, false);
        Frame(scene);
        Assert.Empty(scene.World.Construction.Instances);
        Tap(scene, at); // control: the next tap is the bench's
        Assert.Single(scene.World.Construction.Instances);

        scene.CancelTool();
        Frame(scene);
        var row = MiddleButton(Named(scene, "PartsScroll"));
        var edge = row.GetGlobalTransformWithCanvas() * new Vector2(4, row.Size.Y / 2);
        Swipe(scene, edge, row.GetGlobalTransformWithCanvas() * new Vector2(-8, row.Size.Y / 2));
        Assert.False(HasChosen(scene), "the finger lifted beside the list");
        Tap(scene, edge);
        Assert.True(HasChosen(scene), "control: a tap at the same edge chooses");
    });

    /// <summary>A list that is built anew under the finger gets no press. failure: the player chooses a part that was not there when the
    /// finger landed.</summary>
    [Fact]
    public void ALiftOnARebuiltListPressesNothing() => InWindow(new(915, 412), scene =>
    {
        // The lesson's list is short. The free workshop's is long, so another part's row comes to stand under the finger.
        scene.CancelTool();
        ChooseLesson(scene, new("first_principles"));
        Frame(scene);
        var row = MiddleButton(Named(scene, "PartsScroll"));
        var at = Middle(row);
        Touch(at, true);
        ChooseLesson(scene, default);
        Frame(scene);
        Assert.False(GodotObject.IsInstanceValid(row), "precondition: the list was built anew");
        Touch(at, false);
        Frame(scene);
        Assert.False(HasChosen(scene), "the lift chose a part that was not there when the finger landed");
        Tap(scene, at);
        Assert.True(HasChosen(scene), "control: a fresh tap at the same place chooses");
    });

    /// <summary>A finger that rests on a name and then swipes scrolls. failure: resting has pressed the name, so the list stands still or a
    /// part is chosen.</summary>
    [Theory]
    [InlineData(412, 915)]
    [InlineData(915, 412)]
    public void AFingerThatRestsOnANameStillScrolls(int width, int height) => InWindow(new(width, height), scene =>
    {
        scene.CancelTool();
        Frame(scene);
        var list = Assert.IsAssignableFrom<ScrollContainer>(Named(scene, "PartsScroll"));
        var from = Middle(MiddleButton(list));
        Swipe(scene, from, from + new Vector2(0, -60), rest: 1);
        Assert.NotEqual(0, list.ScrollVertical);
        Assert.False(HasChosen(scene));
    });

    public enum HoldEnd { Lift, CancelledTouch, MenuCloses, RunStarts }

    /// <summary>A finger that rests on a step button steps the depth on until it lifts or the button is gone. failure: a phone sets the
    /// depth one tap for each tenth; or the depth runs on by itself, or takes another press.</summary>
    [Theory]
    [InlineData(412, 915, HoldEnd.Lift)]
    [InlineData(915, 412, HoldEnd.Lift)]
    [InlineData(915, 412, HoldEnd.CancelledTouch)]
    [InlineData(915, 412, HoldEnd.MenuCloses)]
    [InlineData(915, 412, HoldEnd.RunStarts)]
    public void AHeldButtonStepsOnUntilTheHoldEnds(int width, int height, HoldEnd end) => InWindow(new(width, height), scene =>
    {
        scene.CancelTool();
        var list = OpenMenuWithFineControls(scene);
        var (depth, more) = (DepthRow(scene), StepOf(scene, "LayerDepth", 1));
        SwipeUntilShown(scene, list, more, -1);
        var (before, at) = (depth.Value, Middle(more));
        // No finger lies still: it moves before the button is held, and a little and then more while it is.
        Vector2[] places = [at, at + new Vector2(-4, 3), at + new Vector2(-4, 2), at + new Vector2(-4, -3)];
        Touch(at, true);
        Rest(scene, .2);
        Drag(places[0], places[1]);
        Rest(scene, 1.3);
        Assert.True(depth.Value >= before + .3f, $"held, the depth went from {before} to {depth.Value}");
        for (var move = 2; move < places.Length; move++)
        {
            var held = depth.Value;
            Drag(places[move - 1], places[move]);
            Rest(scene, .5);
            Assert.True(depth.Value >= held + .3f, $"held at {places[move] - at}, the depth went from {held} to {depth.Value}");
        }
        Assert.True(depth.Value < depth.Range.Maximum - .5f, "precondition: there is room to step on");

        switch (end)
        {
            case HoldEnd.Lift: Touch(at, false); break;
            case HoldEnd.CancelledTouch: Touch(at, false, cancelled: true); break;
            case HoldEnd.MenuCloses: Named(scene, "WorkshopMenu").Visible = false; break;
            case HoldEnd.RunStarts: RunButton(scene).EmitSignal(Button.SignalName.Pressed); break;
            default: throw new ArgumentOutOfRangeException(nameof(end));
        }
        Frame(scene);
        var ended = depth.Value;
        Rest(scene, 1);
        if (end is HoldEnd.MenuCloses or HoldEnd.RunStarts) Touch(at, false);
        Rest(scene, 1);
        Assert.Equal(ended, depth.Value);
        Assert.Empty(scene.World.Construction.Instances);
        Assert.Empty(godot.Errors.Drain());
    });

    /// <summary>The button where the finger landed says which way a hold steps, wherever the finger slips. failure: a thumb that slips a
    /// few pixels counts back what it has just set, or the depth stands still under it.</summary>
    [Theory]
    [InlineData(1, 0, 4)]
    [InlineData(1, 0, 14)]
    [InlineData(1, -14, 0)]
    [InlineData(1, 0, 70)]
    [InlineData(-1, 0, -4)]
    [InlineData(-1, 0, -14)]
    [InlineData(-1, -14, 0)]
    [InlineData(-1, 0, -70)]
    public void AHoldKeepsItsWayWhenTheFingerSlips(int way, float right, float down) => InWindow(new(915, 412), scene =>
    {
        scene.CancelTool();
        var list = OpenMenuWithFineControls(scene);
        var (depth, button) = (DepthRow(scene), StepOf(scene, "LayerDepth", way));
        SwipeUntilShown(scene, list, button, -1);
        var at = Middle(button);
        var slipped = at + new Vector2(right, down);
        var (values, stood) = (new List<float>(), list.ScrollVertical);
        depth.Stepped += () => values.Add(depth.Value);
        Touch(at, true);
        Rest(scene, .8);
        Assert.True(values.Count > 1, "precondition: the button is held");
        for (var slip = 0; slip < 3; slip++)
        {
            var before = values.Count;
            Drag(slip % 2 == 0 ? at : slipped, slip % 2 == 0 ? slipped : at);
            Rest(scene, .5);
            Assert.InRange(values.Count - before, 3, 7);
        }
        Touch(slipped, false);
        Assert.All(values.Zip(values.Skip(1)), step => Assert.True(way * (step.Second - step.First) > 0, $"{step.First} went to {step.Second}"));
        Assert.Equal(stood, list.ScrollVertical);
        Assert.Empty(godot.Errors.Drain());
    });

    /// <summary>A hold begins at the number that stands in the field and ends at the field's limit. failure: the hold forgets a number that
    /// was typed, or goes past the depth that a bench has.</summary>
    [Fact]
    public void AHoldGoesFromTheTypedNumberToTheLimit() => InWindow(new(915, 412), scene =>
    {
        var list = OpenMenuWithFineControls(scene);
        var (depth, more) = (DepthRow(scene), StepOf(scene, "LayerDepth", 1));
        SwipeUntilShown(scene, list, more, -1);
        depth.Typed = "3.2";
        var values = new List<float>();
        depth.Stepped += () => values.Add(depth.Value);
        var at = Middle(more);
        Touch(at, true);
        Rest(scene, 2);
        Touch(at, false);
        Assert.Equal([3.4, 3.6, 3.8, 4], values.Distinct().Select(value => Math.Round(value, 2)));
    });

    /// <summary>Slow frames right after a touch are no rest of the finger. failure: on a slow phone a swipe that begins on a step
    /// button sets the depth, and the menu stands still.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ASwipeFromAStepButtonScrollsAlsoAfterSlowFrames(int frames) => InWindow(new(915, 412), scene =>
    {
        var list = OpenMenuWithFineControls(scene);
        var (depth, more) = (DepthRow(scene), StepOf(scene, "LayerDepth", 1));
        SwipeUntilShown(scene, list, more, -1);
        var (before, stood) = (depth.Value, list.ScrollVertical);
        var at = Middle(more);
        Touch(at, true);
        for (var frame = 0; frame < frames; frame++) more._Process(.5);
        for (var step = 0; step < 12; step++) Drag(at + new Vector2(0, 5 * step), at + new Vector2(0, 5 * (step + 1)));
        Touch(at + new Vector2(0, 60), false);
        Frame(scene);
        Assert.Equal(before, depth.Value);
        Assert.True(list.ScrollVertical < stood, $"the menu stands at {list.ScrollVertical}");
    });

    /// <summary>A finger that stops a gliding menu on a step button holds nothing. failure: it sets a depth that the player did not aim
    /// at.</summary>
    [Fact]
    public void AFingerThatStopsTheMenuOnAStepButtonHoldsNothing() => InWindow(new(915, 412), scene =>
    {
        var list = OpenMenuWithFineControls(scene);
        var (depth, more) = (DepthRow(scene), StepOf(scene, "LayerDepth", 1));
        SwipeUntilShown(scene, list, more, -1);
        Swipe(scene, Middle(MiddleButton(list)), Middle(MiddleButton(list)) + new Vector2(0, -60)); // It shall not leave at the lower edge.
        var from = Middle(Named(scene, "LayerDepth"));
        Swipe(scene, from, from + new Vector2(0, 40), flung: true);
        Assert.True(Moves(list), "precondition: the menu glides on");
        Assert.True(Shows(list, more), "precondition: the button is in the window");
        var before = depth.Value;
        Touch(Middle(more), true);
        Rest(scene, 2);
        Assert.Equal(before, depth.Value);
        Touch(Middle(more), false);
    });

    /// <summary>A quick sideways drag that arrives as one movement takes the difficulty along. failure: the movement that decides the
    /// direction is lost, and the difficulty stays where the finger landed.</summary>
    [Theory]
    [InlineData(412, 915)]
    [InlineData(915, 412)]
    public void AQuickDragTakesTheDifficultyAlong(int width, int height) => InWindow(new(width, height), scene =>
    {
        var list = OpenMenu(scene);
        var slider = Assert.Single(Descendants<HSlider>(list));
        SwipeUntilShown(scene, list, slider, -1);
        Vector2 At(float share) => slider.GetGlobalTransformWithCanvas() * new Vector2(slider.Size.X * share, slider.Size.Y / 2);
        Swipe(scene, At(.2f), At(.9f), steps: 1);
        Assert.InRange(slider.Value, 75, 100);
    });

    private ScrollContainer OpenMenu(Workshop scene)
    {
        Tap(scene, Middle(Named(scene, WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Menu))));
        return Assert.Single(Descendants<ScrollContainer>(Named(scene, "WorkshopMenu")));
    }
    private ScrollContainer OpenMenuWithFineControls(Workshop scene)
    {
        var list = OpenMenu(scene);
        var fine = MenuButton(list, "Fine rotate");
        SwipeUntilShown(scene, list, fine, -1);
        Tap(scene, Middle(fine));
        for (var frame = 0; !scene.FineScroll.IsCompleted; frame++)
        {
            Assert.True(frame < 60, "the list did not scroll to the exact controls");
            godot.Engine.Iteration();
        }
        return list;
    }
    private static NumberRow DepthRow(Workshop scene) => Assert.IsType<NumberRow>(Named(scene, "LayerDepth").GetParent());
    private static StepButton StepOf(Workshop scene, string number, int way) => Assert.Single(Descendants<StepButton>(scene),
        button => Label(button) == number + (way > 0 ? " +" : " −"));
    private static NumberPad Digits(Workshop scene) => Assert.Single(Descendants<NumberPad>(scene));
    private static Button MenuButton(Control list, string label) => Assert.Single(Descendants<Button>(list), button => Label(button) == label);

    /// <summary>One of the two directions has room, whatever the list shows now.</summary>
    private void AssertScrollsFrom(Workshop scene, ScrollContainer list, Control control)
    {
        var (before, from) = (list.ScrollVertical, Middle(control));
        Swipe(scene, from, from + new Vector2(0, before > 100 ? 60 : -60));
        Assert.NotEqual(before, list.ScrollVertical);
    }

    /// <summary>Whether a placed part is selected.</summary>
    private static bool HasSelected(Workshop scene) => ActionButton(scene, "Remove").IsVisibleInTree();
    /// <summary>Whether a part from the list is in hand, to be put down.</summary>
    private static bool HasChosen(Workshop scene) =>
        Descendants<Button>(scene).Single(button => Label(button) == "Cancel / deselect").IsVisibleInTree();
    /// <summary>What a button says; a pictogram keeps its words beside it.</summary>
    private static string Label(Button button) => button.HasMeta("action_label") ? button.GetMeta("action_label").AsString() : button.Text;
    private static bool Shows(Control list, Control row) => list.GetGlobalRect().Encloses(row.GetGlobalRect());
    private static Button[] ShownButtons(Control list) =>
        [.. Descendants<Button>(list).Where(button => button.IsVisibleInTree() && Shows(list, button))];
    private static Button MiddleButton(Control list)
    {
        var shown = ShownButtons(list);
        return shown[shown.Length / 2];
    }

    /// <summary>Swipes from the middle of a shown button, one after another as a player does, until the wanted control is in the list's
    /// window; from the middle of the list where it shows only words and a slider. A swipe is shorter than the window, so that nothing goes
    /// past unseen.</summary>
    private void SwipeUntilShown(Workshop scene, Control list, Control wanted, int direction)
    {
        var (swipes, length) = (0, MathF.Min(200, list.Size.Y / 2));
        while (!Shows(list, wanted))
        {
            Assert.True(++swipes <= 40, $"40 swipes did not bring {wanted.Name} into the list");
            var from = Middle(ShownButtons(list).Length > 0 ? MiddleButton(list) : list);
            Swipe(scene, from, from + new Vector2(0, direction * length));
        }
    }

    private void InWindow(Vector2I window, Action<Workshop> play) => InWindow(window, new("ball"), (scene, _) => play(scene));
    private void InWindow(Vector2I window, PartId tool, Action<Workshop, PlacementClient> play)
    {
        var root = godot.Tree.Root;
        var size = root.Size;
        root.Size = window;
        // The headless display has no touchscreen of its own; with this it says that it has one, as a phone's does.
        Godot.Input.EmulateTouchFromMouse = true;
        var (scene, client) = BenchScene(tool, PlacementAnswer.Applied);
        try
        {
            Frame(scene);
            play(scene, client);
        }
        finally
        {
            Release(scene);
            Godot.Input.EmulateTouchFromMouse = false;
            root.Size = size;
            godot.Engine.Iteration();
        }
    }

    private static Control Named(Workshop scene, string name) => Assert.IsAssignableFrom<Control>(scene.FindChild(name, true, false));
    private static Vector2 Middle(Control control) => control.GetGlobalTransformWithCanvas() * (control.Size / 2);

    private void Frame(Workshop scene)
    {
        godot.Engine.Iteration();
        scene._Process(0);
        godot.Engine.Iteration();
    }
    /// <summary>Whether the list moves by itself within the next frames.</summary>
    private bool Moves(ScrollContainer list)
    {
        var before = list.ScrollVertical;
        for (var frame = 0; frame < 30 && list.ScrollVertical == before; frame++) godot.Engine.Iteration();
        return list.ScrollVertical != before;
    }
    private void Tap(Workshop scene, Vector2 at)
    {
        Touch(at, true);
        Touch(at, false);
        Frame(scene);
    }
    /// <summary>Frames for so many seconds of the engine's time.</summary>
    private void Rest(Workshop scene, double seconds)
    {
        for (var rested = 0d; rested < seconds; rested += scene.GetProcessDeltaTime()) godot.Engine.Iteration();
    }
    /// <summary>A flung finger moves over several frames, so the list knows its speed and glides on after it.</summary>
    private void Swipe(Workshop scene, Vector2 from, Vector2 to, bool flung = false, int steps = 12, double rest = 0)
    {
        Touch(from, true);
        Rest(scene, rest);
        for (var step = 1; step <= steps; step++)
        {
            Drag(from.Lerp(to, (step - 1f) / steps), from.Lerp(to, (float)step / steps));
            if (flung) godot.Engine.Iteration();
        }
        Touch(to, false);
        if (!flung) Frame(scene);
    }

    // Fingers arrive in window pixels; the page's units come from the window's stretch.
    private void Touch(Vector2 at, bool pressed, bool cancelled = false)
    {
        using var touch = new InputEventScreenTouch { Position = godot.Tree.Root.GetFinalTransform() * at, Pressed = pressed, Canceled = cancelled };
        Send(touch);
    }
    private void Drag(Vector2 from, Vector2 to)
    {
        var window = godot.Tree.Root.GetFinalTransform();
        using var drag = new InputEventScreenDrag { Position = window * to, Relative = window.BasisXform(to - from) };
        Send(drag);
    }
    private static void Send(InputEvent input)
    {
        Godot.Input.ParseInputEvent(input);
        Godot.Input.FlushBufferedEvents();
    }
}
