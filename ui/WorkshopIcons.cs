using Godot;
using System;
using System.Collections.Generic;

namespace CuriousContraptions;

public static class WorkshopIcons
{
    private static readonly Dictionary<string, Texture2D> Cache = new(16);
    public static Texture2D Load(string name)
    {
        if (!Cache.TryGetValue(name, out var texture))
        {
            // Resource loading follows SVG import remaps in exported Godot packs.
            texture = WorkshopResources.LoadIcon("res://assets/icons/" + name + ".svg");
            if (texture == null) throw new System.InvalidOperationException("Cannot load icon: " + name);
            Cache.Add(name, texture);
        }
        return texture;
    }

    /// <summary>The palette icon an element package ships (ElementMetadata.IconPath, Story 9A.18), exported byte for byte and rasterised at
    /// twice its 24 px design size, as the UI pictograms are.</summary>
    public static Texture2D Element(string iconPath)
    {
        var key = "element:" + iconPath;
        if (Cache.TryGetValue(key, out var cached)) return cached;
        if (!Godot.FileAccess.FileExists(iconPath)) throw new System.InvalidOperationException("Cannot load element icon: " + iconPath);
        var texture = Rasterise(Godot.FileAccess.GetFileAsString(iconPath), iconPath);
        Cache.Add(key, texture);
        return texture;
    }

    // Small original vector pictograms for UI controls share the toolbar's stroke and palette. Element icons ship in their packages
    // (Element); no element is drawn here.
    public static Texture2D Pictogram(string kind)
    {
        var key = "pictogram:" + kind;
        if (Cache.TryGetValue(key, out var cached)) return cached;
        var drawing = kind switch
        {
            "resize" => "<path d='M4 9V4h5M15 20h5v-5M4 4l6 6m4 4 6 6'/><rect x='9' y='9' width='6' height='6'/>",
            "move" => "<path d='M12 2v20M2 12h20M9 5l3-3 3 3M9 19l3 3 3-3M5 9l-3 3 3 3M19 9l3 3-3 3'/>",
            "front" => "<rect x='3' y='3' width='18' height='18' rx='2'/><path d='M3 16h18'/>",
            "cube" => "<path d='m12 2 9 5v10l-9 5-9-5V7Zm0 10L3 7m9 5 9-5m-9 5v10'/>",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No UI pictogram has this name; element icons ship in their packages.")
        };
        var texture = Rasterise("<svg xmlns='http://www.w3.org/2000/svg' width='24' height='24' viewBox='0 0 24 24' fill='none' stroke='#293954' stroke-width='1.7' stroke-linecap='round' stroke-linejoin='round'>" + drawing + "</svg>", kind);
        Cache.Add(key, texture);
        return texture;
    }

    /// <summary>The mark beside a choice of an opened list, as large as it is drawn there: a ring, with a dot in it for the one that counts.</summary>
    public static Texture2D Choice(bool chosen)
    {
        var key = chosen ? "choice:chosen" : "choice:open";
        if (Cache.TryGetValue(key, out var cached)) return cached;
        var texture = Rasterise("<svg xmlns='http://www.w3.org/2000/svg' width='8' height='8' viewBox='0 0 16 16'><circle cx='8' cy='8' r='6.5' fill='none' stroke='#293954' stroke-width='1.5'/>"
            + (chosen ? "<circle cx='8' cy='8' r='3.5' fill='#293954'/>" : "") + "</svg>", key);
        Cache.Add(key, texture);
        return texture;
    }

    private static ImageTexture Rasterise(string svg, string name)
    {
        using var image = new Image();
        var error = image.LoadSvgFromString(svg, 2);
        if (error != Error.Ok) throw new System.InvalidOperationException("Invalid pictogram: " + name);
        return ImageTexture.CreateFromImage(image);
    }

    public static void Apply(Button button, string action) => Show(button, action, Picture(action).Icon);

    /// <summary>The picture with its word beside it, for the buttons that stand on the page itself.</summary>
    public static void ApplyWithWord(Button button, string action)
    {
        var (word, icon) = Picture(action);
        Show(button, action, icon);
        button.Text = word;
    }

    private static (string Word, string Icon) Picture(string action) => action switch
        {
            "▶  Run machine" => ("Run", "play"),
            "■  Back to building" => ("Back to building", "square"),
            "↶  Build again" => ("Build again", "rotate-ccw"),
            "↶ Reset" => ("Back to building", "square"),
            "↺ Undo" => ("Undo", "undo-2"),
            "↶ View" => ("View left", "rotate-ccw"),
            "View ↷" => ("View right", "rotate-cw"),
            "↶ Tilt" => ("Tilt left", "rotate-ccw"),
            "Tilt ↷" => ("Tilt right", "rotate-cw"),
            "Turn 90°" => ("Quarter turn", "rotate-cw"),
            "↕ Lift" => ("Lift", "move-vertical"),
            "↑" => ("", "arrow-up"),
            "↓" => ("", "arrow-down"),
            "Zoom +" => ("Zoom in", "zoom-in"),
            "Zoom −" => ("Zoom out", "zoom-out"),
            "Remove" => ("Remove", "trash"),
            "Save" => ("Save", "save"),
            "Load" => ("Load", "folder-open"),
            "Show hint" => ("Hint", "lightbulb"),
            "Cancel / deselect" => ("Deselect", "x"),
            "More…" => ("More", "sliders-horizontal"),
            "Menu" => ("Menu", "sliders-horizontal"),
            "Goal" => ("Goal", "lightbulb"),
            "Reset camera" => ("Reset camera", "rotate-ccw"),
            "Move mode" => ("Move", "custom:move"),
            "Rotate mode" => ("Turn", "rotate-cw"),
            "Resize mode" => ("Resize", "custom:resize"),
            "Front view" => ("Front view", "custom:front"),
            "3D view" => ("3D view", "custom:cube"),
            "Move selected here" => ("Move to layer", "custom:move"),
            "Fine rotate" => ("Fine rotate", "sliders-horizontal"),
            _ when action.EndsWith(" −", StringComparison.Ordinal) => (action[..^2], "minus"),
            _ when action.EndsWith(" +", StringComparison.Ordinal) => (action[..^2], "plus"),
            _ => (action, "")
        };

    private static void Show(Button button, string action, string icon)
    {
        button.SetMeta("action_label", action);
        button.Text = "";
        button.Icon = icon.StartsWith("custom:", StringComparison.Ordinal) ? Pictogram(icon[7..]) : icon.Length > 0 ? Load(icon) : Pictogram("move");
        button.ExpandIcon = false;
        button.TooltipText = "";
        button.AddThemeConstantOverride("icon_max_width", 20);
    }
}

// Compact, wrapped tooltips; long explanations belong in the side panel.
public partial class WorkshopButton : Button
{
    private (StyleBox Normal, StyleBox Hover)? _resting;

    /// <summary>Whether the button keeps its pressed look, because what it asks for has not happened yet.</summary>
    public bool Wanted
    {
        get => _resting is not null;
        set
        {
            if (value == Wanted) return;
            var (normal, hover) = _resting ?? (GetThemeStylebox("pressed"), GetThemeStylebox("pressed"));
            _resting = value ? (GetThemeStylebox("normal"), GetThemeStylebox("hover")) : null;
            AddThemeStyleboxOverride("normal", normal);
            AddThemeStyleboxOverride("hover", hover);
        }
    }

    public override GodotObject _MakeCustomTooltip(string forText)
    {
        return new Label
        {
            Text = forText, CustomMinimumSize = new(180, 0),
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
    }
}
