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
        var list = Assert.IsType<ScrollContainer>(Named(scene, "PartsScroll"));
        var rows = Descendants<Button>(list).ToArray();
        Assert.False(Shows(list, rows[^1]), "precondition: the list is longer than its window");

        SwipeUntilShown(scene, list, rows[^1], -1);
        SwipeUntilShown(scene, list, rows[0], 1);
        SwipeUntilShown(scene, list, rows[^1], -1);
        // At the end the list has nowhere to go; the finger still lifts over another name.
        Swipe(scene, Middle(rows[^1]), Middle(rows[^4]));
        Assert.False(Descendants<Button>(scene).Single(button => Label(button) == "Cancel / deselect").IsVisibleInTree(), "a swipe chose a part");

        var last = rows[^1].GetMeta("part_kind").AsString();
        Tap(scene, Middle(rows[^1]));
        Tap(scene, Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(new(0, 3f, 0)));
        Assert.Equal(last, Assert.Single(scene.World.Construction.Instances).PartId.Value);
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
        var bench = Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(new(0, 3f, 0));
        Swipe(scene, Middle(row), bench);
        Tap(scene, bench);
        Assert.Empty(scene.World.Construction.Instances);
    });

    /// <summary>The menu scrolls under a finger on its buttons, which act on a tap alone. The Lift button keeps its drag. failure: the
    /// menu stands still, a swipe presses the button under it, or the menu slides away under a part being lifted.</summary>
    [Fact]
    public void TheMenuScrollsUnderAFingerAndLiftKeepsItsDrag() => InWindow(new(915, 412), scene =>
    {
        Tap(scene, Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(new(0, 3f, 0)));
        var part = Assert.Single(scene.World.Parts);
        Tap(scene, Middle(Named(scene, WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Menu))));
        var list = Assert.Single(Descendants<ScrollContainer>(Named(scene, "WorkshopMenu")));
        Button Action(string label) => Assert.Single(Descendants<Button>(list), button => Label(button) == label);
        var (fine, lift) = (Action("Fine rotate"), Action("↕ Lift"));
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
    [Fact]
    public void AChoiceInTheMenuOpensOnATapAndNotOnASwipe() => InWindow(new(915, 412), scene =>
    {
        Tap(scene, Middle(Named(scene, WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Menu))));
        var choice = Assert.IsType<OptionButton>(Named(scene, "Atmosphere"));
        Swipe(scene, Middle(choice), Middle(choice) + new Vector2(0, -200));
        Assert.False(choice.GetPopup().Visible);
        SwipeUntilShown(scene, Assert.Single(Descendants<ScrollContainer>(Named(scene, "WorkshopMenu"))), choice, 1);
        Tap(scene, Middle(choice));
        Assert.True(choice.GetPopup().Visible);
        choice.GetPopup().Hide();
    });

    /// <summary>What a button says; a pictogram keeps its words beside it.</summary>
    private static string Label(Button button) => button.HasMeta("action_label") ? button.GetMeta("action_label").AsString() : button.Text;
    private static bool Shows(Control list, Control row) => list.GetGlobalRect().Encloses(row.GetGlobalRect());

    /// <summary>Swipes from the middle of a shown button, one after another as a player does, until the wanted one is in the list's
    /// window.</summary>
    private void SwipeUntilShown(Workshop scene, Control list, Button wanted, int direction)
    {
        var swipes = 0;
        while (!Shows(list, wanted))
        {
            Assert.True(++swipes <= 40, $"40 swipes did not bring {Label(wanted)} into the list");
            var shown = Descendants<Button>(list).Where(button => button.IsVisibleInTree() && Shows(list, button)).ToArray();
            var from = Middle(shown[shown.Length / 2]);
            Swipe(scene, from, from + new Vector2(0, direction * 200));
        }
    }

    private void InWindow(Vector2I window, Action<Workshop> play)
    {
        var root = godot.Tree.Root;
        var size = root.Size;
        root.Size = window;
        // The headless display has no touchscreen of its own; with this it says that it has one, as a phone's does.
        Godot.Input.EmulateTouchFromMouse = true;
        var (scene, _) = BenchScene(new PartId("ball"), PlacementAnswer.Applied);
        try
        {
            Frame(scene);
            play(scene);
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
    private void Tap(Workshop scene, Vector2 at)
    {
        Touch(at, true);
        Touch(at, false);
        Frame(scene);
    }
    private void Swipe(Workshop scene, Vector2 from, Vector2 to)
    {
        Touch(from, true);
        const int steps = 12;
        for (var step = 1; step <= steps; step++) Drag(from.Lerp(to, (step - 1f) / steps), from.Lerp(to, (float)step / steps));
        Touch(to, false);
        Frame(scene);
    }

    // Fingers arrive in window pixels; the page's units come from the window's stretch.
    private void Touch(Vector2 at, bool pressed)
    {
        using var touch = new InputEventScreenTouch { Position = godot.Tree.Root.GetFinalTransform() * at, Pressed = pressed };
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
