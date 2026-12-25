using Godot;

namespace CuriousContraptions;

/// <summary>The one look of a button or list that is switched off (visual-and-ux-design.md, "Text and states"): its words can still be read,
/// and the cream of the panels with a thin edge takes the place of its fill, also on the open page.</summary>
internal static class SwitchedOff
{
    public static readonly Color Ink = new("#48556a"), Edge = new("#c5bca8");
    private static readonly Color Ground = new("#fff8e9"), Picture = new(1, 1, 1, .7f);

    /// <summary>Gives the button this look, as large as it is when it is on.</summary>
    public static T Dress<T>(T button) where T : BaseButton
    {
        using var box = Box(button.GetThemeStylebox("normal")); // The button keeps it.
        button.AddThemeStyleboxOverride("disabled", box);
        button.AddThemeColorOverride("font_disabled_color", Ink);
        button.AddThemeColorOverride("icon_disabled_color", Picture);
        return button;
    }

    private static StyleBoxFlat Box(StyleBox on)
    {
        var box = new StyleBoxFlat
        {
            BgColor = Ground, BorderColor = Edge,
            ContentMarginLeft = on.GetMargin(Side.Left), ContentMarginRight = on.GetMargin(Side.Right),
            ContentMarginTop = on.GetMargin(Side.Top), ContentMarginBottom = on.GetMargin(Side.Bottom)
        };
        box.SetBorderWidthAll(1);
        box.SetCornerRadiusAll(10);
        return box;
    }
}
