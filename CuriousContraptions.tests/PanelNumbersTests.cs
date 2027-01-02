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

    /// <summary>The player opens the menu and goes on with the numbers. failure: Move, Turn and Remove go, and the field that was under the
    /// pointer lies somewhere else. The buttons still work there.</summary>
    [Fact]
    public void TheMenuMovesNoField() => WithAPartAt(new(0, 3, 0), Quaternion.Identity, scene =>
    {
        Godot.Input.EmulateTouchFromMouse = false;
        var (row, remove) = (RowOf(scene, "height"), ActionButton(scene, "Remove"));
        var stood = (On(row), On(remove));
        Press(scene, Middle(Named(scene, "Menu")));
        Assert.True(Named(scene, "WorkshopMenu").IsVisibleInTree());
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
        Install(scene, new(new(2), WorkshopCadenceSettings.Default(), new([PartAt(part, 1, at, turned)])));
        Frame(scene);
        Assert.Empty(Select(scene, PartOf(scene, 1)));
        Assert.Empty(EndGesture(scene, false));
        OpenSettings(scene);
        Frame(scene);
        play(scene);
    }));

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
