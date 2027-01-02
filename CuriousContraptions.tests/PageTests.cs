using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>The page on a laptop or desktop window, and the tools in its top row (visual-and-ux-design.md, "Typography &amp; Surface Hierarchy" and
/// "Connection Kinds"). Mouse and keys go in at the engine's input, as the browser's do.</summary>
public sealed partial class PalettePlacementTests
{
    /// <summary>A page of the game in a window of so many CSS pixels, with nothing in hand.</summary>
    private void OnPage(int width, int height, float ratio, Action<Workshop, PlacementClient> play)
    {
        PlacementClient? client = null;
        OnPageOf(() =>
        {
            (var scene, client) = BenchScene(new("ball"), PlacementAnswer.Applied);
            return scene;
        }, width, height, ratio, scene => play(scene, client!));
    }

    private void OnPageOf(Func<Workshop> open, int width, int height, float ratio, Action<Workshop> play)
    {
        var root = godot.Tree.Root;
        var (size, factor) = (root.Size, root.ContentScaleFactor);
        var scene = open();
        try
        {
            Ratio(() => ratio);
            root.Size = new(Mathf.RoundToInt(width * ratio) + 1, Mathf.RoundToInt(height * ratio)); // The second size is a change in any case.
            root.Size = new(Mathf.RoundToInt(width * ratio), Mathf.RoundToInt(height * ratio));
            scene.CancelTool();
            Frame(scene);
            play(scene);
            Assert.Empty(godot.Errors.Drain());
        }
        finally
        {
            Release(scene);
            Ratio(() => 1);
            (root.Size, root.ContentScaleFactor) = (size, factor);
            godot.Engine.Iteration();
        }

        // The engine's own start scene stands in the same window.
        void Ratio(Func<float> screen) { foreach (var page in root.GetChildren().OfType<Workshop>()) page.ScreenScale = screen; }
    }

    /// <param name="twice">It is the second half of a double-click.</param>
    private void Mouse(Vector2 at, MouseButton button, bool pressed, bool twice = false)
    {
        var place = godot.Tree.Root.GetFinalTransform() * at;
        using var press = new InputEventMouseButton { ButtonIndex = button, Pressed = pressed, DoubleClick = twice, Position = place, GlobalPosition = place };
        Send(press);
    }

    private void Press(Workshop scene, Vector2 at)
    {
        Mouse(at, MouseButton.Left, true);
        Mouse(at, MouseButton.Left, false);
        Frame(scene);
    }

    private void Wheel(Workshop scene, Vector2 at, MouseButton way)
    {
        Mouse(at, way, true);
        Mouse(at, way, false);
        Frame(scene);
    }

    /// <summary>A key at this place of the keyboard, which writes this letter.</summary>
    private void Strike(Workshop scene, Key place, Key letter, bool control = false)
    {
        foreach (var pressed in new[] { true, false })
        {
            using var key = new InputEventKey { PhysicalKeycode = place, Keycode = letter, Unicode = pressed && !control ? (long)letter : 0, Pressed = pressed, CtrlPressed = control };
            Send(key);
        }
        Frame(scene);
    }

    private static Rect2 On(Control control) => control.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, control.Size);
    private static Vector2 BenchPlace(Workshop scene) => Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(BenchMiddle);
    private static Button Tool(Workshop scene, string word) => Assert.IsAssignableFrom<Button>(Named(scene, word + "Tool"));
    private static string[] ToolsShown(Workshop scene) =>
        [.. Descendants<Button>(Named(scene, "ConnectionTools")).Where(tool => tool.IsVisibleInTree()).Select(tool => tool.GetMeta("action_label").AsString())];
    /// <summary>The taken tool is the one in the colour of a selection.</summary>
    private static string? ToolTaken(Workshop scene) => ToolsShown(scene)
        .SingleOrDefault(word => ((StyleBoxFlat)Tool(scene, word).GetThemeStylebox("normal")).BgColor == new Color("#efffbd"));

    private void Open(Workshop scene, PuzzleId lesson)
    {
        var picker = Assert.IsAssignableFrom<OptionButton>(Named(scene, "LevelPicker"));
        picker.EmitSignal(OptionButton.SignalName.ItemSelected, LevelList.Item(picker, lesson));
        Assert.Equal(lesson, scene.World.Construction.Puzzle.Id);
        Frame(scene);
    }

    /// <summary>What stands on the page whatever the player does, by name.</summary>
    private static Dictionary<string, Rect2> Standing(Workshop scene)
    {
        var controls = new List<Control> { Named(scene, "LevelPicker"), ActionButton(scene, "Goal"), ActionButton(scene, "Menu"),
            Named(scene, "PartsPanel"), RunButton(scene), ActionButton(scene, "↺ Undo") };
        controls.AddRange(Descendants<Button>(Named(scene, "ConnectionTools")));
        controls.AddRange(Descendants<Label>(scene).Where(label => label.Text == "CURIOUS CONTRAPTIONS"));
        return controls.Where(control => control.IsVisibleInTree()).ToDictionary(control =>
            control.HasMeta("action_label") ? control.GetMeta("action_label").AsString() : control is Label label ? label.Text : control.Name.ToString(), On);
    }

    private static void AssertClearOfEachOther(Dictionary<string, Rect2> standing, Vector2 page)
    {
        foreach (var (name, place) in standing)
        {
            Assert.True(new Rect2(Vector2.Zero, page).Encloses(place), $"{name} at {place} leaves the page of {page}");
            foreach (var (other, covered) in standing)
                Assert.False(string.CompareOrdinal(name, other) < 0 && place.Intersects(covered), $"{name} at {place} covers {other} at {covered}");
        }
    }

    /// <summary>The page fills the window at every pixel ratio, with the same places and with text that can be read. failure: bars beside the
    /// game, letters of ten pixels on a laptop, half as large on a sharp screen, or a button under another.</summary>
    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1366, 650)]
    [InlineData(1440, 900)]
    [InlineData(1920, 1080)]
    [InlineData(1093, 520)]
    [InlineData(930, 600)]
    [InlineData(929, 600)]
    [InlineData(853, 533)]
    [InlineData(720, 450)]
    [InlineData(640, 400)]
    public void ThePageFillsTheWindow(int width, int height)
    {
        Dictionary<string, Rect2>? first = null;
        foreach (var ratio in new[] { 1f, 1.5f, 2f })
            OnPage(width, height, ratio, (scene, _) =>
            {
                var (page, pixels) = (scene.GetViewport().GetVisibleRect().Size, godot.Tree.Root.GetFinalTransform().Scale.X);
                Assert.InRange(page.X * pixels / ratio, width - 1, width + 1);
                Assert.InRange(page.Y * pixels / ratio, height - 1, height + 1);
                var standing = Standing(scene);
                AssertClearOfEachOther(standing, page);
                Assert.True(page.X - standing["Menu"].End.X < 24, "the row ends at the window's edge");
                Assert.Equal(["Rope", "Power", "Signal", "Belt"], ToolsShown(scene));
                Assert.Equal(width >= 1256, standing.ContainsKey("CURIOUS CONTRAPTIONS"));
                first ??= standing;
                Assert.All(first, place => Assert.True(place.Value.Position.DistanceTo(standing[place.Key].Position) < 1.5f, place.Key));
                Assert.All(Descendants<Control>(scene).Where(text => text is Label { Text: not "" } or Button { Text: not "" } && text.IsVisibleInTree()),
                    text => Assert.True(text.GetThemeFontSize("font_size") * pixels / ratio >= 13, text.Name));
            });
    }

    /// <summary>In a narrow or zoomed window a press on a tool takes that tool, and the hint line has its name where the button shows its picture
    /// alone. failure: a press on "Signal" opens Goal, and one on "Belt" opens Menu.</summary>
    [Theory]
    [InlineData(1093, 520, true)]
    [InlineData(853, 533, false)]
    [InlineData(720, 450, false)]
    public void ANarrowPageKeepsEveryToolInReach(int width, int height, bool worded) => OnPage(width, height, 1, (scene, _) =>
    {
        foreach (var word in ToolsShown(scene))
        {
            var tool = Tool(scene, word);
            Assert.Equal(worded, Descendants<Label>(tool).Any(label => label.Text == word && label.IsVisibleInTree()));
            Press(scene, Middle(tool));
            Assert.Equal(word, ToolTaken(scene));
            Assert.False(Named(scene, "PuzzleInfo").IsVisibleInTree(), $"{word} opens Goal");
            Assert.False(Named(scene, "WorkshopMenu").IsVisibleInTree(), $"{word} opens Menu");
            Press(scene, Middle(tool));
            Assert.Null(ToolTaken(scene));
            Point(scene, BenchPlace(scene));
            Point(scene, Middle(tool));
            Assert.StartsWith(word + ":", Assert.IsType<Label>(Named(scene, "ButtonWords")).Text, StringComparison.Ordinal);
        }
    });

    /// <summary>However often the player takes a tool and puts it away, Godot draws the tools with the styles of the first round, also when the
    /// garbage collector ran in between. The styles are told apart by Godot's own number, so the test holds none of them. failure: every
    /// press makes new styles. It does not show that a style outlives the call that hands it over.</summary>
    [Fact]
    public void TakingToolsAgainMakesNoNewStyles() => OnPage(1280, 720, 1, (scene, _) =>
    {
        var known = TakeEachTool();
        for (var round = 0; round < 3; round++)
        {
            CollectUnused();
            Assert.Empty(TakeEachTool().Except(known));
        }

        HashSet<ulong> TakeEachTool()
        {
            var looks = new HashSet<ulong>();
            foreach (var word in ToolsShown(scene))
                foreach (var taken in new[] { word, null })
                {
                    Press(scene, Middle(Tool(scene, word)));
                    Assert.Equal(taken, ToolTaken(scene));
                    foreach (var tool in ToolsShown(scene).Select(shown => Tool(scene, shown)))
                    {
                        foreach (var state in (ReadOnlySpan<string>)["normal", "hover", "pressed", "disabled"]) looks.Add(tool.GetThemeStylebox(state).GetInstanceId());
                        looks.Add(Assert.Single(Descendants<PanelContainer>(tool)).GetThemeStylebox("panel").GetInstanceId());
                    }
                }
            return looks;
        }
    });

    /// <summary>During a Run the row under the bench stays on a narrow page too. failure: the clock hangs out of the window.</summary>
    [Theory]
    [InlineData(1093, 520)]
    [InlineData(853, 533)]
    [InlineData(720, 450)]
    public void TheRowOfTheRunStaysOnThePage(int width, int height) => OnPage(width, height, 1, (scene, _) =>
    {
        StatusLabel(scene).Text = "Part placed."; // Only a sentence of three lines pushes Run up.
        Frame(scene);
        var run = On(RunButton(scene)).Position;
        foreach (var phase in new[] { WorkshopSimulationPhase.Running, WorkshopSimulationPhase.Paused })
        {
            Phase(scene, phase);
            var clock = Assert.Single(Descendants<Label>(scene), label => label.Text.EndsWith(" s", StringComparison.Ordinal) && label.IsVisibleInTree());
            var row = On(clock.GetParent<Control>());
            Assert.True(scene.GetViewport().GetVisibleRect().Encloses(row), $"{phase}: the row at {row}");
            Assert.True(run.DistanceTo(On(RunButton(scene)).Position) < 1, "Run does not move under the pointer");
        }
    });

    /// <summary>Every name in the list is whole. failure: "Reverse transm" leaves the player to guess the part.</summary>
    [Fact]
    public void NoNameInTheListIsCutOff() => OnPage(1366, 650, 1, (scene, _) =>
    {
        var names = Descendants<Label>(Named(scene, "PartsScroll")).ToArray();
        Assert.All(scene.World.Registry.Definitions.Values, part => Assert.Contains(names, name => name.Text == part.Title));
        Assert.All(names, name => Assert.True(name.GetThemeFont("font").GetStringSize(name.Text, fontSize: name.GetThemeFontSize("font_size")).X <= name.Size.X, name.Text));
    });

    /// <summary>Every lesson opens with all its parts in sight. failure: a part that the solution needs hides behind the list, or the player
    /// must find it with the camera first.</summary>
    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1366, 650)]
    [InlineData(1440, 900)]
    [InlineData(1920, 1080)]
    [InlineData(853, 533)]
    public void EveryLessonOpensWithAllItsPartsInSight(int width, int height) => OnPage(width, height, 1, (scene, _) =>
    {
        foreach (var lesson in PuzzleCatalogue.Playable)
        {
            Open(scene, lesson);
            var (page, camera) = (scene.GetViewport().GetVisibleRect(), Assert.Single(Descendants<Camera3D>(scene)));
            var covers = Standing(scene);
            covers.Add("PuzzleInfo", Named(scene, "PuzzleInfo") is { Visible: true } goal ? On(goal) : default);
            Assert.NotEmpty(scene.World.Parts);
            foreach (var part in scene.World.Parts)
                foreach (var mesh in part.AuthoredRenderMeshes.ToArray())
                    for (var corner = 0; corner < 8; corner++)
                    {
                        var at = camera.UnprojectPosition(mesh.GlobalTransform * mesh.GetAabb().GetEndpoint(corner));
                        Assert.True(page.HasPoint(at), $"{part.PartId} of {lesson} leaves the page at {at}");
                        Assert.All(covers, cover => Assert.False(cover.Value.HasPoint(at), $"{cover.Key} covers {part.PartId} of {lesson}"));
                    }
        }
    });

    /// <summary>The status line shows all its words, those of every lesson and the longest that the page can say. failure: the second line
    /// hangs below the window, and the player does not read what to do.</summary>
    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1366, 650)]
    [InlineData(1440, 900)]
    [InlineData(1920, 1080)]
    [InlineData(1093, 520)]
    [InlineData(853, 533)]
    [InlineData(720, 450)]
    public void TheStatusLineShowsAllItsWords(int width, int height) => OnPage(width, height, 1, (scene, _) =>
    {
        var status = Assert.IsType<StatusLine>(Named(scene, "WorkshopStatus"));
        foreach (var lesson in PuzzleCatalogue.Playable)
        {
            Open(scene, lesson);
            Whole();
        }
        status.Text = "This device has no memory free to go back to building. Try again, or reload the page. This browser does not keep " +
            "your machine in \"One thing leads to another\". A reload loses it. What was still waiting is not done.";
        Frame(scene);
        Whole();

        void Whole()
        {
            var (page, words, run) = (scene.GetViewport().GetVisibleRect(), On(status), On(RunButton(scene)));
            Assert.True(status.GetLineCount() * status.GetLineHeight() <= words.Size.Y + 1, $"'{status.Text}' has {status.GetLineCount()} lines in {words}");
            Assert.True(page.Encloses(words) && words.Position.Y >= run.End.Y, $"'{status.Text}' at {words} on a page of {page} under Run at {run}");
        }
    });

    /// <summary>The panels of Goal and Menu fit the page whatever its height, and shut each other. failure: the last rows of the menu lie
    /// below the window, or a panel covers Run.</summary>
    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1366, 650)]
    [InlineData(1440, 900)]
    [InlineData(1920, 1080)]
    [InlineData(1093, 520)]
    [InlineData(853, 533)]
    [InlineData(720, 450)]
    public void TheGoalAndTheMenuFitThePage(int width, int height) => OnPage(width, height, 1, (scene, _) =>
    {
        Open(scene, new("saved_for_later"));
        var page = scene.GetViewport().GetVisibleRect().Size;
        foreach (var (button, name, other) in new[] { ("Goal", "PuzzleInfo", "WorkshopMenu"), ("Menu", "WorkshopMenu", "PuzzleInfo") })
        {
            Press(scene, Middle(ActionButton(scene, button)));
            Frame(scene);
            var panel = Named(scene, name);
            Assert.True(panel.IsVisibleInTree());
            Assert.False(Named(scene, other).IsVisibleInTree());
            var standing = Standing(scene);
            standing.Add(name, On(panel));
            AssertClearOfEachOther(standing, page);
            var list = Assert.Single(Descendants<ScrollContainer>(panel));
            var last = Descendants<Control>(list).Where(row => row is Godot.Label or Godot.Button && row.IsVisibleInTree()).MaxBy(row => On(row).End.Y)!;
            for (var turn = 0; turn < 60 && !On(list).Encloses(On(last)); turn++) Wheel(scene, Middle(list), MouseButton.WheelDown);
            Assert.True(On(list).Encloses(On(last)), $"the last row stands at {On(last)} in {On(list)}");
        }
    });

    private static readonly string[] ScrollingPanels = ["PartsPanel", "WorkshopMenu"];

    /// <summary>The wheel zooms wherever the bench is seen. failure: at the right half of a wide page the wheel does nothing, or it zooms
    /// while the player scrolls the list.</summary>
    [Fact]
    public void TheWheelZoomsWhereverTheBenchIsSeen() => OnPage(1920, 1080, 1, (scene, _) =>
    {
        var (page, camera) = (scene.GetViewport().GetVisibleRect().Size, Assert.Single(Descendants<Camera3D>(scene)));
        foreach (var x in new[] { On(Named(scene, "PartsPanel")).End.X + 10, page.X - 10 })
        {
            var before = camera.Size;
            Wheel(scene, new(x, page.Y / 2), MouseButton.WheelUp);
            Assert.True(camera.Size < before, $"the wheel at {x} brings the bench nearer");
        }
        Press(scene, Middle(ActionButton(scene, "Menu")));
        foreach (var panel in ScrollingPanels)
        {
            var before = camera.Size;
            for (var turn = 0; turn < 40; turn++) Wheel(scene, Middle(Named(scene, panel)), MouseButton.WheelDown);
            Assert.Equal(before, camera.Size);
        }
    });

    /// <summary>A lesson shows the tools that its parts can use and no other. failure: a beginner is offered ropes in a lesson about pipes, or
    /// cannot supply a fan that can be switched to its own power.</summary>
    [Fact]
    public void ALessonShowsTheToolsItsPartsCanUse() => OnPage(1440, 900, 1, (scene, _) =>
    {
        Open(scene, new("clear_pipe"));
        Assert.Empty(ToolsShown(scene));
        Open(scene, new("domino_effect"));
        Assert.Equal(["Signal"], ToolsShown(scene));
        Open(scene, default);
        Assert.Equal(["Rope", "Power", "Signal", "Belt"], ToolsShown(scene));

        // A fan takes power through a socket that one of its settings switches on.
        Assert.Contains(WorkshopConnectionDomain.Electrical, LessonTools.For(scene.World.Registry.Ports, [(new("battery"), false), (new("fan"), false)]));
        Assert.DoesNotContain(WorkshopConnectionDomain.Electrical, LessonTools.For(scene.World.Registry.Ports, [(new("fan"), false)]));
        Assert.DoesNotContain(WorkshopConnectionDomain.Rope, LessonTools.For(scene.World.Registry.Ports, [(new("weight"), false)]));
        Assert.Contains(WorkshopConnectionDomain.Rope, LessonTools.For(scene.World.Registry.Ports, [(new("weight"), true)])); // control: two of them
    });

    /// <summary>A tool is taken and left by its button and by its key, one at a time, and Escape and choosing a part leave it. failure: the
    /// player cannot get rid of the rope, holds two tools at once, or takes one while typing a number.</summary>
    [Fact]
    public void AToolIsTakenAndLeftByButtonAndKey() => OnPage(1366, 650, 1, (scene, _) =>
    {
        // Each tool finds two parts here that it can join.
        foreach (var (part, x, y) in new (string, float, float)[] { ("rope_anchor", -5, 6), ("weight", -5, 3), ("battery", -2, 6), ("switch", -2, 3),
            ("lamp", 1, 6), ("motor", 1, 3), ("conveyor", 5, 3) })
            PlaceAt(scene, new(part), new(x, y, 0));
        Assert.Null(ToolTaken(scene));
        foreach (var (word, place) in ToolsShown(scene).Select((word, place) => (word, place)))
        {
            Press(scene, Middle(Tool(scene, word)));
            Assert.Equal(word, ToolTaken(scene));
            Assert.StartsWith(word + ":", Status(scene), StringComparison.Ordinal);
            Press(scene, Middle(Tool(scene, word)));
            Assert.Null(ToolTaken(scene));
            // On a French keyboard the first key writes "&".
            Strike(scene, Key.Key1 + place, place == 0 ? Key.Ampersand : Key.Key1 + place);
            Assert.Equal(word, ToolTaken(scene));
        }
        Strike(scene, Key.Key1, Key.Key1);
        Assert.Equal("Rope", ToolTaken(scene));
        Strike(scene, Key.Escape, Key.Escape);
        Assert.Null(ToolTaken(scene));

        Strike(scene, Key.Key2, Key.Key2);
        Choose(scene, new("battery"));
        Frame(scene);
        Assert.Null(ToolTaken(scene));
        var before = scene.World.Parts.Count;
        Press(scene, BenchPlace(scene));
        Assert.Equal(before + 1, scene.World.Parts.Count);
        OpenSettings(scene);
        Descendants<LineEdit>(Choices(scene)).First().GrabFocus();
        Strike(scene, Key.Key2, Key.Key2);
        Assert.Null(ToolTaken(scene));
        EndTyping(scene);
    });

    /// <summary>Taking a tool lets go of the selected part, and no tool can be taken during Run. failure: the settings of a part and the points
    /// of all others fight for the page.</summary>
    [Fact]
    public void AToolLetsGoOfThePartAndRestsDuringRun() => OnPage(1366, 650, 1, (scene, _) =>
    {
        Choose(scene, new("battery"));
        Press(scene, BenchPlace(scene));
        Assert.True(ActionButton(scene, "Remove").IsVisibleInTree(), "precondition: the part is selected");
        Strike(scene, Key.Key2, Key.Key2);
        Assert.False(ActionButton(scene, "Remove").IsVisibleInTree());

        Press(scene, Middle(RunButton(scene)));
        Assert.Empty(ToolsShown(scene));
        Strike(scene, Key.Key2, Key.Key2);
        Press(scene, Middle(RunButton(scene)));
        Assert.Contains("Power", ToolsShown(scene));
        Assert.Null(ToolTaken(scene));
    });
}
