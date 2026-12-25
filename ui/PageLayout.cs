using Godot;

namespace CuriousContraptions;

/// <summary>Where the controls stand on a page of this size (visual-and-ux-design.md, "Typography &amp; Surface Hierarchy"). The page fills the window;
/// one unit is one CSS pixel, and more on a window larger than <see cref="Base"/>. It knows no control and no part.</summary>
internal readonly record struct PageLayout(Vector2 Page)
{
    private static readonly Vector2 Base = new(1440, 900);
    private const float Edge = 16, Gap = 16, RowTop = 10, RowHeight = 48, UnderRow = 74, PartsWidth = 250, PickerWidth = 240;
    /// <summary>The title and its gap, which the picker and the tools take over on a page too narrow for the whole row.</summary>
    private const float TitleRoom = 220;
    private const float WholeRow = 1256, RowWithoutTitle = WholeRow - TitleRoom;
    /// <summary>Run stands this far above the lower edge, and the status line under it, with room for two lines.</summary>
    private const float RunRise = 112, StatusRise = 56;

    /// <summary>How many pixels of the window one unit takes. <paramref name="screen"/> is the number of pixels in one CSS pixel.</summary>
    public static float UnitPixels(Vector2 window, float screen)
    {
        var css = window / screen / Base;
        return Mathf.Max(1, Mathf.Min(css.X, css.Y)) * screen;
    }

    public bool ShowsTitle => Page.X >= WholeRow;
    /// <summary>Whether the tool buttons have room for the number of their key.</summary>
    public bool ShowsKeys => Page.X >= RowWithoutTitle;
    public static Rect2 Title => new(Edge, RowTop, TitleRoom - Gap, RowHeight);
    public Rect2 Picker => new(ShowsTitle ? Edge + TitleRoom : Edge, RowTop, PickerWidth, RowHeight);
    public Vector2 Tools => new(Picker.End.X + Gap, RowTop);
    /// <summary>The sign of a solved lesson takes the place of the tools, which are away during a Run, so that it lies over no part.</summary>
    public Rect2 Solved => new(Tools, new(Goal.Position.X - Gap - Tools.X, RowHeight));
    public Rect2 Goal =>new(Page.X - 204, RowTop, 88, RowHeight);
    public Rect2 Menu => new(Page.X - 108, RowTop, 92, RowHeight);
    /// <summary>The parts list may take all of this height.</summary>
    public Rect2 Parts => new(Edge, UnderRow, PartsWidth, Page.Y - UnderRow - Edge);
    /// <summary>What no control covers while the panels at the right are shut.</summary>
    public Rect2 Bench => new(Parts.End.X + Gap, UnderRow, Page.X - Parts.End.X - Gap - Edge, Page.Y - RunRise - Gap - UnderRow);
    public float RunTop => Page.Y - RunRise;
    public float StatusTop => Page.Y - StatusRise;

    /// <summary>A panel under the Goal and Menu buttons, at most this high: it ends above Run.</summary>
    public Rect2 SidePanel(float width) => new(Page.X - Edge - width, UnderRow, width, RunTop - RowTop - UnderRow);
}
