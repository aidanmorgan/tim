using Godot;

namespace CuriousContraptions;

/// <summary>The one look of a list of choices, closed, opened and switched off (visual-and-ux-design.md, "Lists").</summary>
internal static class ListLook
{
    private static readonly Color Ink = new("#293954"), Fill = new("#eee5cc"), Under = new("#fff4d8"), Taken = new("#cbbd9b"), Sheet = new("#fff8e9"), Edge = new("#48556a");
    /// <summary>Between the side of the list and its words or its arrow.</summary>
    private const int Side = 12;

    public static OptionButton Dress(OptionButton list)
    {
        Closed(list, Fill, "normal");
        Closed(list, Under, "hover");
        Closed(list, Taken, "pressed", "hover_pressed");
        foreach (var words in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" })
            list.AddThemeColorOverride(words, Ink);
        list.AddThemeConstantOverride("modulate_arrow", 1); // The arrow has the ink of the words.
        list.AddThemeConstantOverride("arrow_margin", Side);
        Open(list.GetPopup());
        return SwitchedOff.Dress(list);
    }

    private static void Closed(OptionButton list, Color fill, params string[] states)
    {
        using var box = Box(fill); // The list keeps it.
        foreach (var state in states) list.AddThemeStyleboxOverride(state, box);
    }

    private static void Open(PopupMenu choices)
    {
        using var sheet = Box(Sheet);
        choices.AddThemeStyleboxOverride("panel", sheet);
        using var row = Workshop.Style(Taken);
        row.SetBorderWidthAll(0);
        row.SetCornerRadiusAll(6);
        choices.AddThemeStyleboxOverride("hover", row);
        choices.AddThemeColorOverride("font_color", Ink);
        choices.AddThemeColorOverride("font_hover_color", Ink);
        choices.AddThemeColorOverride("font_disabled_color", SwitchedOff.Ink);
        choices.AddThemeIconOverride("radio_checked", WorkshopIcons.Choice(true));
        choices.AddThemeIconOverride("radio_unchecked", WorkshopIcons.Choice(false));
    }

    private static StyleBoxFlat Box(Color fill)
    {
        var box = Workshop.Style(fill, Edge);
        (box.ContentMarginLeft, box.ContentMarginRight, box.ContentMarginTop, box.ContentMarginBottom) = (Side, Side, 6, 6);
        return box;
    }
}
