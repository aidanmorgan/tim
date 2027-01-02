using System;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Gpu;
using Godot;
using Xunit;

namespace CuriousContraptions.Tests;

/// <summary>The number fields of the settings panel, seven faults of 2 January 2027 (spec-panel-numbers.md). The bench is 14 m wide, so its
/// right edge lies at 7 m; a new Wall is 3 m wide.</summary>
public sealed partial class PalettePlacementTests
{
    /// <summary>How the player gives a size.</summary>
    public enum SizeGiven : byte { Typed, Stepped, ByHandle }

    /// <summary>A Wall whose middle stands 2 m from the edge can be 4 m wide there, however the size is given. failure: it becomes 8 m wide and
    /// 2 m of it hang over the edge, and nothing says so. Control: 3.5 m is taken as it is.</summary>
    [Theory]
    [InlineData(SizeGiven.Typed)]
    [InlineData(SizeGiven.Stepped)]
    [InlineData(SizeGiven.ByHandle)]
    public void ASizeStopsWhereThePartWouldLeaveTheBench(SizeGiven given) => WithAPartAt(new(5, 3, 0), Quaternion.Identity, scene =>
    {
        Enter(scene, "width", "3.5");
        Assert.Equal((3.5f, false), (Setting(scene, "width"), Status(scene).Contains("here", StringComparison.Ordinal)));
        switch (given)
        {
            case SizeGiven.Typed: Enter(scene, "width", "8"); break;
            case SizeGiven.Stepped: for (var step = 0; step < 20; step++) StepOnce(scene, "width", 1); break;
            case SizeGiven.ByHandle:
                DragResizeX(scene, Assert.Single(scene.World.Parts), 2);
                Assert.Empty(EndGesture(scene, false));
                break;
            default: throw new ArgumentOutOfRangeException(nameof(given), given, null);
        }
        Assert.Equal(4f, Setting(scene, "width"), .011f);
        Assert.Equal(5f, Assert.Single(scene.World.Parts).Position.X, .001f);
        Assert.Equal("Width can be at most 4 m here, so that it stays on the bench.", Status(scene));
    });

    /// <summary>A Wall that leans 30 degrees reaches cos 30° of half its width and sin 30° of half its height (1 m) to the side, so 2 m of room
    /// take a width of 3.46 m. failure: the page reckons with the upright Wall and lets it hang over, or stops it at 4 m.</summary>
    [Fact]
    public void ATurnedPartStopsByItsRealOutline() => WithAPartAt(new(5, 4, 0), new(Vector3.Back, MathF.PI / 6), scene =>
    {
        Enter(scene, "width", "8");
        Assert.Equal(3.464f, Setting(scene, "width"), .011f);
        Assert.Contains("stays on the bench", Status(scene), StringComparison.Ordinal);
    });

    /// <summary>A Wall at 6 m hangs half a metre over the edge. failure: no size is taken any more because the part is over the edge, or it
    /// may hang over further.</summary>
    [Fact]
    public void APartThatHangsOverTheEdgeCanOnlyHangOverLess() => WithAPartAt(new(6, 3, 0), Quaternion.Identity, scene =>
    {
        Enter(scene, "width", "2.5");
        Assert.Equal((2.5f, "Settings changed."), (Setting(scene, "width"), Status(scene)));
        Enter(scene, "width", "3");
        Assert.Equal((2.5f, "Width can be at most 2.5 m here, so that it stays on the bench."), (Setting(scene, "width"), Status(scene)));
        Enter(scene, "height", "2.5");
        Assert.Equal((2.5f, "Settings changed."), (Setting(scene, "height"), Status(scene)));
    });

    /// <summary>The lists on the page that the keyboard goes through.</summary>
    public enum ListOfThePage : byte { Parts, Settings }

    /// <summary>Tab goes through a list that is longer than its window, and Shift+Tab goes back. failure: the keyboard is on a row or a number
    /// that the player does not see.</summary>
    [Theory]
    [InlineData(ListOfThePage.Parts)]
    [InlineData(ListOfThePage.Settings)]
    public void TheKeyboardBringsWhatItReachesIntoSight(ListOfThePage which) => InTurn(() => OnPage(1280, 720, 1, (scene, _) =>
    {
        ScrollContainer list;
        Control[] stops;
        switch (which)
        {
            case ListOfThePage.Parts:
                list = Assert.IsAssignableFrom<ScrollContainer>(Named(scene, "PartsScroll"));
                stops = PaletteRows(scene)[..20];
                break;
            case ListOfThePage.Settings:
                Lay(scene, ("fan", 0, 3));
                Press(scene, BodyAt(scene, 1));
                OpenSettings(scene);
                Frame(scene);
                list = Assert.IsAssignableFrom<ScrollContainer>(Named(scene, "PartSettings"));
                stops = [.. Descendants<LineEdit>(Choices(scene))];
                break;
            default: throw new ArgumentOutOfRangeException(nameof(which), which, null);
        }
        Assert.False(Shows(list, stops[^1]), "the list is longer than its window");
        stops[0].GrabFocus();
        foreach (var stop in stops[1..]) Reaches(stop, back: false);
        foreach (var stop in stops[..^1].Reverse()) Reaches(stop, back: true);

        void Reaches(Control stop, bool back)
        {
            for (var keys = 0; !stop.HasFocus() && keys < 6; keys++) // Between two numbers Tab may stop at a choice.
            {
                using (var tab = new InputEventKey { Keycode = Key.Tab, PhysicalKeycode = Key.Tab, ShiftPressed = back, Pressed = true }) Send(tab);
                Frame(scene);
            }
            Assert.True(stop.HasFocus());
            Assert.True(Shows(list, stop), $"{stop.Name} has the keyboard and is in sight");
        }
    }));

    /// <summary>A row that is cut off by the edge of the list stays where it is when it is pressed. failure: the list moves the row away under
    /// the pointer, and the lift lies on another one.</summary>
    [Fact]
    public void AMousePressScrollsNoList() => OnPage(1280, 720, 1, (scene, _) =>
    {
        Godot.Input.EmulateTouchFromMouse = false;
        var list = Assert.IsAssignableFrom<ScrollContainer>(Named(scene, "PartsScroll"));
        var row = PaletteRows(scene).First(row => On(row).Intersects(On(list)));
        list.ScrollVertical += Mathf.RoundToInt(On(row).Position.Y - On(list).Position.Y + On(row).Size.Y / 2);
        Frame(scene);
        var (stood, seen) = (list.ScrollVertical, On(row).Intersection(On(list)));
        Assert.True(seen.HasArea() && !Shows(list, row), "half of the row is in sight");
        Press(scene, seen.GetCenter());
        Assert.Equal((stood, true), (list.ScrollVertical, HasChosen(scene)));
    });

    /// <summary>After Undo of a number the player types another one at once. failure: the panel is closed, and the 2 of 2000 takes the Power
    /// tool. Control: Undo of a move leaves no part chosen, as before.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UndoOfANumberLeavesItsFieldReady(bool withKeys) => WithABattery((scene, _, field, _) =>
    {
        ClickOnce(scene, Middle(field), true);
        TypeLetters(scene, "1250\n");
        if (withKeys) StrikeKey(scene, Key.Z, control: true);
        else Action(scene, "↺ Undo");
        Frame(scene);
        var back = Assert.Single(Descendants<LineEdit>(Choices(scene)), number => number.Name == "capacity");
        Assert.Equal(("3600", "3600", true), (back.Text, back.GetSelectedText(), back.HasFocus()));
        TypeLetters(scene, "2000\n");
        Assert.Equal(2000f, CapacityOf(scene));

        TypeLetters(scene, "\u001b");
        StrikeKey(scene, Key.Pageup);
        StrikeKey(scene, Key.Z, control: true);
        Assert.Equal((2000f, false), (CapacityOf(scene), HasSelected(scene)));
    });

    /// <summary>A Wall that is made wider, or moved back, into a Basketball beside or behind it. failure: one part stands in the other and the
    /// line says only that the settings have changed. Control: beside each other nothing is said of the Basketball.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ThePageSaysWhenOnePartReachesIntoAnother(bool bySize) => OnPage(1440, 900, 1, (scene, _) =>
    {
        Install(scene, new(new(2), WorkshopCadenceSettings.Default(), new([PartAt("wall", 1, new(0, 3, 0), Quaternion.Identity),
            PartAt("ball", 2, bySize ? new(2.5f, 3, 0) : new(0, 3, 2), Quaternion.Identity)])));
        Frame(scene);
        Assert.Empty(Select(scene, PartOf(scene, 1)));
        Assert.Empty(EndGesture(scene, false));
        OpenSettings(scene);
        foreach (var (size, keys, inside) in new[] { ("3.2", 1, false), ("6", 3, true) }) // One key moves the part half a metre: to 0.5 m, then to 2 m.
        {
            if (bySize) Enter(scene, "width", size);
            else for (var key = 0; key < keys; key++) StrikeKey(scene, Key.Pageup);
            Assert.Equal(inside, Status(scene).Contains("The Wall now reaches into the Basketball.", StringComparison.Ordinal));
        }
        Assert.Equal(bySize ? 6f : 3f, Assert.IsType<WorkshopGenericInstance>(scene.World.Construction.Instances[0]).Parameters[new("width")]);
    });

    /// <summary>− or + after a text that the field refuses. failure: the text is thrown away and the number steps from the old one, and nothing
    /// says that 99 was not taken. Control: 4 is taken, and the step goes on from there.</summary>
    [Theory]
    [InlineData("99", 1)]
    [InlineData("99", -1)]
    [InlineData("-", 1)]
    [InlineData("-", -1)]
    public void AStepWithARefusedTextStepsNothing(string refused, int way) => WithAPartAt(new(0, 3, 0), Quaternion.Identity, scene =>
    {
        var field = Assert.Single(Descendants<LineEdit>(RowOf(scene, "width")));
        TypeByMouse(scene, field, refused);
        for (var presses = 0; presses < 2; presses++)
        {
            ClickOnce(scene, Middle(StepOf(scene, "width", way)), false);
            Assert.Equal((3f, "Width must be between 0.4 and 8 m."), (Setting(scene, "width"), Status(scene)));
            Assert.Equal((refused, refused, true), (field.Text, field.GetSelectedText(), field.HasFocus()));
        }
        TypeLetters(scene, "4");
        ClickOnce(scene, Middle(StepOf(scene, "width", way)), false);
        Assert.Equal(way, MathF.Sign(Setting(scene, "width") - 4f));
    });

    /// <summary>− or + where the number can go no further. failure: the press does nothing and the line says nothing. Control: the step that
    /// reaches the limit says nothing of it.</summary>
    [Theory]
    [InlineData("wall", "width", "7.95", 1, 8f, "Width can be at most 8 m, so it is set to that.")]
    [InlineData("wall", "width", "0.41", -1, .4f, "Width can be no less than 0.4 m, so it is set to that.")]
    [InlineData("counter", "target_count", "8", 1, 9f, "Target count can be at most 9, so it is set to that.")]
    [InlineData("counter", "target_count", "2", -1, 1f, "Target count can be no less than 1, so it is set to that.")]
    public void AStepAtALimitSaysTheLimit(string part, string setting, string near, int way, float limit, string words) =>
        WithAPartAt(new(0, 3, 0), Quaternion.Identity, scene =>
        {
            Enter(scene, setting, near);
            StepOnce(scene, setting, way);
            Assert.Equal((limit, false), (Setting(scene, setting), Status(scene).Contains("so it is set to that", StringComparison.Ordinal)));
            StepOnce(scene, setting, way);
            Assert.Equal((limit, words), (Setting(scene, setting), Status(scene)));
        }, part);

    /// <summary>A hold of − or + that goes on past a limit, also when the machine answers only after the lift. failure: a Wall with 2 m of room
    /// ends 4 m wide and the line says "at most 8 m"; or "Settings changed." takes the place of the limit.</summary>
    [Theory]
    [InlineData(5, "4", 1, false, 4f, "Width can be at most 4 m here, so that it stays on the bench.")]
    [InlineData(5, "3", 1, false, 4f, "Width can be at most 4 m here, so that it stays on the bench.")]
    [InlineData(5, "3", 1, true, 4f, "Width can be at most 4 m here, so that it stays on the bench.")]
    [InlineData(0, "7", 1, false, 8f, "Width can be at most 8 m, so it is set to that.")]
    [InlineData(0, "7", 1, true, 8f, "Width can be at most 8 m, so it is set to that.")]
    [InlineData(5, "1", -1, false, .4f, "Width can be no less than 0.4 m, so it is set to that.")]
    [InlineData(5, "1", -1, true, .4f, "Width can be no less than 0.4 m, so it is set to that.")]
    public void AHoldPastALimitSaysWhereTheNumberEnded(float x, string from, int way, bool late, float ends, string words) =>
        InTurn(() => OnPage(1440, 900, 1, (scene, client) =>
        {
            OpenPartAt(scene, "wall", new(x, 3, 0), Quaternion.Identity);
            Enter(scene, "width", from);
            NextKey(scene);
            client.HoldNextCompletion = late;
            var button = StepOf(scene, "width", way);
            button.Hold();
            for (var step = 0; step < 40; step++) button._Process(.1);
            button.Release();
            if (late) client.Complete();
            Frame(scene);
            Assert.Equal(ends, Setting(scene, "width"), .011f);
            Assert.Equal(words, Status(scene));
        }));

    /// <summary>A Battery's Capacity ends at 14,400 J. − or + after a greater number that was typed goes on from that limit. failure: the text
    /// is refused although Enter takes it, or the step goes on from the old number. At the limit + says so.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void AStepGoesOnFromTheLimitOfANumberBeyondIt(int way) => WithABattery((scene, _, field, _) =>
    {
        TypeByMouse(scene, field, "99999");
        ClickOnce(scene, Middle(StepOf(scene, "capacity", way)), false);
        if (way > 0) Assert.Equal((14400f, "Capacity can be at most 14400 J, so it is set to that."), (CapacityOf(scene), Status(scene)));
        else Assert.InRange(CapacityOf(scene), 12000f, 14399f);
    });

    /// <summary>A number is given, Tab leads to the next field, and Ctrl+Z takes the number back. failure: the keyboard stays in the other
    /// field, and the next number changes the wrong setting. What is typed there and not given goes first, and its field stays active.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UndoLeadsBackToItsNumberFromAnotherField(bool typed) => WithABattery((scene, _, field, other) =>
    {
        ClickOnce(scene, Middle(field), true);
        TypeLetters(scene, "1250\n\t");
        Assert.True(other.HasFocus());
        if (typed)
        {
            TypeLetters(scene, "7");
            StrikeKey(scene, Key.Z, control: true);
            Assert.Equal((1250f, true, "The typed number is not taken."), (CapacityOf(scene), other.HasFocus(), Status(scene)));
        }
        StrikeKey(scene, Key.Z, control: true);
        Frame(scene);
        Assert.Equal(3600f, CapacityOf(scene));
        TypeLetters(scene, "2000\n");
        Assert.Equal(2000f, CapacityOf(scene));
    });

    /// <summary>A Weight hangs on a rope that is 1 cm longer than its way. It is moved half a metre into a Wall, or made heavier beside a Wall
    /// and the edge of the bench. failure: the line tells only of the rope, so nothing says why the number ended or what the Weight lies in
    /// now. All of it fits the line of the smallest window.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ALongerRopeTakesNoOtherWordsAway(bool moved) => OnTheRealMachine((scene, _) =>
    {
        const string Rope = "The rope was too short for this and is longer now.", Into = "The Weight now reaches into the Wall.";
        // The Weight reaches .36 m from its middle, and the Wall is .25 m thick. The heavier Weight has .5 m to the edge and .42 m to the Wall.
        var (weight, wall, anchor) = moved ? (new Vector3(2, 3, 0), new Vector3(2, 3, .9f), new Vector3(-2, 5, 0))
            : (new(6.5f, 3, 0), new(5.4f, 3, .545f), new(3, 1, 0));
        Install(scene, new(new(2), WorkshopCadenceSettings.Default(), new([PartAt("weight", 1, weight, Quaternion.Identity),
            PartAt("wall", 2, wall, Quaternion.Identity), PartAt("rope_anchor", 3, anchor, Quaternion.Identity)])));
        Frame(scene);
        Ended(scene.LayStrand(new(new(3), new("Tie"), new(1), new("Tie"), WorkshopConnectionDomain.Rope)));
        var tight = scene.World.Construction;
        var rope = Assert.Single(tight.Connections);
        Install(scene, tight with { Connections = new(rope with { RopeLength = rope.RopeLength + .01f }) });
        Frame(scene);
        Assert.Empty(Select(scene, PartOf(scene, 1)));
        Assert.Empty(EndGesture(scene, false));
        OpenSettings(scene);
        if (moved)
        {
            StrikeKey(scene, Key.Pageup);
            Assert.Equal($"{Into} {Rope}", Status(scene));
        }
        else
        {
            Enter(scene, "mass", "8");
            Assert.StartsWith("Mass can be at most ", Status(scene), StringComparison.Ordinal);
            Assert.EndsWith($" here, so that it stays on the bench. {Into} {Rope}", Status(scene), StringComparison.Ordinal);
        }
        Frame(scene);
        AssertWhole(scene, Shown(scene));
    }, 1280, 720);

    /// <summary>A tube part is dragged to the mouth of another until they join. failure: the line says that one reaches into the other, as if
    /// something were wrong, although the join is what the player wanted.</summary>
    [Theory]
    [InlineData("pipe", "end")]
    [InlineData("pipe_bend_90", "end")]
    [InlineData("airlift", "end")]
    [InlineData("airlift", "start")]
    public void PartsThatJoinDoNotReachIntoEachOther(string standing, string mouth) => InTurn(() =>
    {
        foreach (var moved in new PartId[] { new("pipe"), new("pipe_bend_45"), new("pipe_bend_90"), new("funnel"), new("powered_gate"), new("ball_detector") })
            OnPage(1440, 900, 1, (scene, _) =>
            {
                var definitions = scene.World.Registry.Definitions;
                // A Funnel joins with its narrow mouth.
                var (opening, own) = (TubeMouths.Of(definitions[new(standing)], new(mouth)),
                    TubeMouths.Of(definitions[moved], moved == new PartId("funnel") ? TubeMouths.End : TubeMouths.Start));
                // The mouth looks to the right, 3 cm from where the drag brings the other part's, which looks to the left.
                var (turn, ownTurn) = (Facing(opening, Vector3.Right), Facing(own, Vector3.Left));
                var height = mouth == "end" && standing == "airlift" ? 4f : 2f;
                var place = new Vector3(.03f, height, 0) + ownTurn * own.Position - turn * opening.Position;
                Install(scene, new(new(2), WorkshopCadenceSettings.Default(), new([PartAt(standing, 1, place, turn),
                    PartAt(moved.Value, 2, new(1, height, 0), ownTurn)])));
                Frame(scene);
                var part = PartOf(scene, 2);
                Assert.Empty(Select(scene, part));
                using (var motion = new InputEventMouseMotion { Position = Assert.Single(Descendants<Camera3D>(scene)).UnprojectPosition(new(0, height, 0)) })
                    Assert.Empty(Input(scene, motion));
                scene._Process(0);
                Assert.Empty(EndGesture(scene, false));
                Frame(scene);
                Assert.True((part.Position + part.Quaternion * own.Position).DistanceTo(place + turn * opening.Position) < .001f, $"{moved.Value} stands at {part.Position}: {Status(scene)}");
                Assert.False(Status(scene).Contains("reaches into", StringComparison.Ordinal), $"{moved.Value}: {Status(scene)}");
            });

        static Quaternion Facing(TubeMouth mouth, Vector3 way)
        {
            var outward = mouth.Rotation * Vector3.Right;
            return outward.Dot(way) < -.99f ? new Quaternion(Vector3.Up, MathF.PI) : new Quaternion(outward, way);
        }
    });

    /// <summary>The player opens the menu, or the saves, and goes on with the numbers. failure: Move, Turn and Remove go, and the field that
    /// was under the pointer lies somewhere else. The buttons still work there.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheMenuMovesNoField(bool saves) => WithAPartAt(new(0, 3, 0), Quaternion.Identity, scene =>
    {
        Godot.Input.EmulateTouchFromMouse = false;
        var (row, remove) = (RowOf(scene, "height"), ActionButton(scene, "Remove"));
        var stood = (On(row), On(remove));
        Press(scene, Middle(Named(scene, "Menu")));
        if (saves) Press(scene, Middle(ActionButton(scene, "Load")));
        Assert.True(Named(scene, saves ? "SavesPanel" : "WorkshopMenu").IsVisibleInTree());
        Assert.Equal((stood, true), ((On(row), On(remove)), remove.IsVisibleInTree()));
        Press(scene, Middle(remove));
        Assert.Empty(scene.World.Construction.Instances);
    });

    /// <summary>The belt of a Conveyor goes two thirds of a metre in a turn. failure: the field shows 0.6666667, or the setting is rounded to
    /// 0.67 because the player looked at it. Control: a typed 0.25 is shown as typed.</summary>
    [Fact]
    public void ANumberShowsTwoDecimalsAndKeepsItsValue() => WithAPartAt(new(0, 3, 0), Quaternion.Identity, scene =>
    {
        var row = RowOf(scene, "surface_per_radian");
        var field = Assert.Single(Descendants<LineEdit>(row));
        Assert.Equal("0.67", field.Text);
        NextKey(scene);
        row.End();
        Assert.Equal(2f / 3f, Setting(scene, "surface_per_radian"), 1e-6f);
        Enter(scene, "surface_per_radian", "0.25");
        Assert.Equal((.25f, "0.25"), (Setting(scene, "surface_per_radian"), Assert.Single(Descendants<LineEdit>(RowOf(scene, "surface_per_radian"))).Text));
    }, "conveyor");

    /// <summary>The open settings of the only part on the bench, a Wall unless another is named.</summary>
    private void WithAPartAt(Vector3 at, Quaternion turned, Action<Workshop> play, string part = "wall") => InTurn(() => OnPage(1440, 900, 1, (scene, _) =>
    {
        OpenPartAt(scene, part, at, turned);
        play(scene);
    }));

    private void OpenPartAt(Workshop scene, string part, Vector3 at, Quaternion turned)
    {
        Install(scene, new(new(2), WorkshopCadenceSettings.Default(), new([PartAt(part, 1, at, turned)])));
        Frame(scene);
        Assert.Empty(Select(scene, PartOf(scene, 1)));
        Assert.Empty(EndGesture(scene, false));
        OpenSettings(scene);
        Frame(scene);
    }

    private static WorkshopGenericInstance PartAt(string part, ulong id, Vector3 at, Quaternion turned) => WorkshopInput.Generic(
        RuntimeTestServices.Bundle, new(part), new(id), at.X, at.Y, at.Z, turned.X, turned.Y, turned.Z, turned.W);

    private static void StepOnce(Workshop scene, string setting, int way)
    {
        NextKey(scene);
        var button = StepOf(scene, setting, way);
        Press(button);
        button.EmitSignal(BaseButton.SignalName.Pressed);
        LetGo(button);
        NextKey(scene);
    }
}
