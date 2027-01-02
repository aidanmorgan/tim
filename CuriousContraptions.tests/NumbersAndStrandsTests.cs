using System;
using System.Linq;
using System.Threading.Tasks;
using CuriousContraptions.Gpu;
using Godot;
using Xunit;

namespace CuriousContraptions.Tests;

/// <summary>A number is set while the player also works on ropes and wires (player-experience.md, rules 4.1, 10.6 and 10.12). The Capacity of a
/// Battery is 3600 J and goes from 60 to 14400 J, the working depth from -4 to 4 m.</summary>
public sealed partial class PalettePlacementTests
{
    /// <summary>The depth is typed while a rope over a Pulley is in hand. failure: Escape in the field puts the rope away with the typing, a digit
    /// takes another tool, or Enter ends the rope. Control: Escape outside the field puts the rope away.</summary>
    [Fact]
    public Task ANumberIsTypedWithARopeInHand() => OnTheSlowMachine((scene, _) =>
    {
        LayPulleys(scene);
        ClickTies(scene, 1, 2);
        Action(scene, "Menu");
        Action(scene, "Fine rotate");
        var (depth, field) = (DepthRow(scene), Assert.IsType<LineEdit>(Named(scene, "LayerDepth")));
        for (var frame = 0; !scene.FineScroll.IsCompleted; frame++)
        {
            Assert.True(frame < 60, "the list did not scroll to the exact controls");
            Frame(scene);
        }
        field.GrabFocus(); // As Tab does, so the list shows it.
        Frame(scene);

        TypeByMouse(scene, field, "2");
        TypeLetters(scene, "\u001b");
        Assert.Equal((0f, "Rope", true), (depth.Value, ToolTaken(scene), IsRopeInHand(scene)));

        TypeByMouse(scene, field, "9");
        TypeLetters(scene, "\n");
        Assert.Equal("Depth can be at most 4 m, so it is set to that.", Status(scene));
        TypeLetters(scene, "3\n");
        Assert.Equal((3f, "Rope", true), (depth.Value, ToolTaken(scene), IsRopeInHand(scene)));

        Action(scene, "Menu"); // It lies over the right end of the bench.
        Frame(scene);
        ClickTies(scene, 3, 4);
        Assert.Equal([(1ul, 2ul), (2ul, 3ul), (3ul, 4ul)], Legs(scene));
        ClickTies(scene, 1);
        Assert.True(IsRopeInHand(scene));
        StrikeKey(scene, Key.Escape);
        Assert.Equal(("Rope", false), (ToolTaken(scene), IsRopeInHand(scene)));
    });

    /// <summary>What the player clicks while a number is still being typed.</summary>
    public enum ClickedWhileTyping : byte { Wire, Tool }

    /// <summary>A wire, or a tool, is clicked while a number of a part is still being typed. failure: the number is lost with its panel, or the click
    /// counts although the number was refused, and the words of the refusal go with the panel. 20000 is set to the limit, and the click then
    /// has the line.</summary>
    [Theory]
    [InlineData(ClickedWhileTyping.Wire, "20000", 14400)]
    [InlineData(ClickedWhileTyping.Wire, "-", 3600)]
    [InlineData(ClickedWhileTyping.Tool, "20000", 14400)]
    [InlineData(ClickedWhileTyping.Tool, "-", 3600)]
    public Task AClickOnAStrandOrAToolCountsBehindTheTypedNumber(ClickedWhileTyping clicked, string typed, float capacity) => OnTheSlowMachine((scene, _) =>
    {
        var taken = typed != "-";
        WireABattery(scene);
        TypeByMouse(scene, CapacityField(scene), typed);
        switch (clicked)
        {
            case ClickedWhileTyping.Wire: ClickOnce(scene, MiddleOfWire(scene), false); break;
            case ClickedWhileTyping.Tool: ClickOnce(scene, Middle(Tool(scene, "Rope")), false); break;
            default: throw new ArgumentOutOfRangeException(nameof(clicked), clicked, null);
        }
        Assert.Equal(capacity, CapacityOf(scene));
        Assert.Equal((taken && clicked == ClickedWhileTyping.Wire, taken && clicked == ClickedWhileTyping.Tool), (Bands(scene).Any(band => band.Chosen), ToolTaken(scene) == "Rope"));
        Assert.Equal(!taken, Status(scene) == "Capacity must be between 60 and 14400 J.");
    });

    /// <summary>A wire is taken away, and then the Capacity of the Battery that it was on is changed. failure: the two are one step of Undo, Undo of
    /// the number brings the wire back or closes the panel, or Delete in the number field takes the Battery away.</summary>
    [Fact]
    public Task AWireIsTakenAwayAndThenANumberOfItsPartIsChanged() => OnTheSlowMachine((scene, _) =>
    {
        WireABattery(scene);
        ClickOnce(scene, MiddleOfWire(scene), false);
        StrikeKey(scene, Key.Delete);
        Assert.Empty(scene.World.Construction.Connections);

        Press(scene, BodyAt(scene, 1));
        TypeByMouse(scene, CapacityField(scene), "1250");
        TypeLetters(scene, "\n");
        Assert.Equal(1250f, CapacityOf(scene));

        StrikeKey(scene, Key.Z, control: true);
        Frame(scene);
        Assert.Equal((3600f, 0, true), (CapacityOf(scene), scene.World.Construction.Connections.Count, CapacityField(scene).HasFocus()));
        StrikeKey(scene, Key.Delete);
        Assert.Equal((2, ""), (scene.World.Construction.Instances.Count, CapacityField(scene).Text));

        TypeLetters(scene, "\u001b");
        StrikeKey(scene, Key.Z, control: true);
        Assert.Equal((3600f, 1), (CapacityOf(scene), scene.World.Construction.Connections.Count));
    });

    /// <summary>A Battery, which is chosen and has its settings open, with a wire to a Motor.</summary>
    private void WireABattery(Workshop scene)
    {
        Lay(scene, ("battery", -3, 4), ("motor", 3, 4));
        Ended(scene.LayStrand(Link("Power", 1, 2)));
        Frame(scene);
        Assert.Empty(Select(scene, PartOf(scene, 1)));
        Assert.Empty(EndGesture(scene, false));
    }

    private LineEdit CapacityField(Workshop scene)
    {
        OpenSettings(scene);
        Frame(scene);
        return Assert.Single(Descendants<LineEdit>(Choices(scene)), number => number.Name == "capacity");
    }

    private static Vector2 MiddleOfWire(Workshop scene) => OnPage(scene, StrandPlaces(scene, above: 0).MinBy(at => Math.Abs(at.X)));
}
