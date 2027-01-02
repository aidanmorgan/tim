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

    /// <summary>The mark beside a lesson that the player has solved.</summary>
    public static Texture2D Tick
    {
        get
        {
            const string key = "tick";
            if (Cache.TryGetValue(key, out var cached)) return cached;
            var texture = Rasterise("<svg xmlns='http://www.w3.org/2000/svg' width='8' height='8' viewBox='0 0 16 16'><path d='M2.5 8.5l4 4 7-9' fill='none' stroke='#293954' stroke-width='2.4' stroke-linecap='round' stroke-linejoin='round'/></svg>", key);
            Cache.Add(key, texture);
            return texture;
        }
    }

    private static ImageTexture Rasterise(string svg, string name)
    {
        using var image = new Image();
        var error = image.LoadSvgFromString(svg, 2);
        if (error != Error.Ok) throw new System.InvalidOperationException("Invalid pictogram: " + name);
        return ImageTexture.CreateFromImage(image);
    }

    public static void Apply(WorkshopButton button, string action) => Show(button, action);

    /// <summary>The picture with its word beside it, for the buttons that stand on the page itself.</summary>
    public static void ApplyWithWord(WorkshopButton button, string action) => button.Text = Show(button, action);

    /// <summary>One line for each action: its word, its picture and what a press on it does (<see cref="ButtonWords"/>). An action without a
    /// line has words of its own that say all.</summary>
    private static (string Word, string Icon, string Does) Of(string action) => action switch
        {
            "▶  Run machine" => ("Run", "play", "start the machine"),
            "■  Back to building" => ("Back to building", "square", "end the Run and put every part back"),
            "↶ Reset" => ("Back to building", "square", "end the Run and put every part back"),
            "↺ Undo" => ("Undo", "undo-2", "take back the last change"),
            "Pause" => ("Pause", "", "hold the machine still"),
            "Resume" => ("Resume", "", "let the machine go on"),
            "Step" => ("Step", "", "let the paused machine go on by a moment"),
            "↶ View" => ("View left", "rotate-ccw", "turn the view to the left"),
            "View ↷" => ("View right", "rotate-cw", "turn the view to the right"),
            "↶ Tilt" => ("Tilt left", "rotate-ccw", "tilt the part to the left by 5°"),
            "Tilt ↷" => ("Tilt right", "rotate-cw", "tilt the part to the right by 5°"),
            "Turn 90°" => ("Quarter turn", "rotate-cw", "turn the part by 90°"),
            "↕ Lift" => ("Lift", "move-vertical", "drag up or down to change the part's height"),
            "↑" => ("Raise", "arrow-up", "lift the part by half a metre"),
            "↓" => ("Lower", "arrow-down", "lower the part by half a metre"),
            "Zoom +" => ("Zoom in", "zoom-in", "show the machine larger"),
            "Zoom −" => ("Zoom out", "zoom-out", "show more of the bench"),
            "Remove" => ("Remove", "trash", "take the chosen part or connection away"),
            "Save" => ("Save", "save", "put this machine away as a new save"),
            "Load" => ("Load", "folder-open", "show your saves"),
            "Close" => ("Close", "x", "put the list away"),
            "Start again" => ("Start again", "rotate-ccw", "put the level back as it was at first"),
            "Next lesson" => ("Next lesson", "", "open the lesson after this one"),
            "Show hint" => ("Hint", "lightbulb", "show or hide help for this lesson"),
            "Cancel / deselect" => ("Put away", "x", "put the part in hand away"),
            "Menu" => ("Menu", "sliders-horizontal", "show or hide saving, playback, difficulty and the camera"),
            "Goal" => ("Goal", "lightbulb", "show or hide what to do"),
            "Reset camera" => ("Reset camera", "rotate-ccw", "go back to the opening view"),
            "Move mode" => ("Move", "custom:move", "show or hide arrows that move the part"),
            "Rotate mode" => ("Turn", "rotate-cw", "show or hide rings that turn the part"),
            "Resize mode" => ("Resize", "custom:resize", "show or hide squares that stretch the part"),
            "Front view" => ("Front view", "custom:front", "look straight at the bench"),
            "3D view" => ("3D view", "custom:cube", "look at the bench from an angle"),
            "Move selected here" => ("Move to layer", "custom:move", "bring the selected part to the depth in use"),
            "Fine rotate" => ("Fine rotate", "sliders-horizontal", "show or hide exact turns, height and depth"),
            "Settings" => ("Settings", "", "change how this part works"),
            "Cut rope" => ("Cut rope", "", "cut this rope for the rest of the Run"),
            _ when action.EndsWith(" −", StringComparison.Ordinal) => (action[..^2], "minus", "turn the part back by 5°"),
            _ when action.EndsWith(" +", StringComparison.Ordinal) => (action[..^2], "plus", "turn the part on by 5°"),
            _ => (action, "", "")
        };

    /// <summary>Gives the button the picture of an action. The word that belongs to it.</summary>
    private static string Show(WorkshopButton button, string action)
    {
        var (word, icon, does) = Of(action);
        button.SetMeta("action_label", action);
        button.Text = "";
        button.Icon = icon.StartsWith("custom:", StringComparison.Ordinal) ? Pictogram(icon[7..]) : icon.Length > 0 ? Load(icon) : Pictogram("move");
        button.ExpandIcon = false;
        button.AddThemeConstantOverride("icon_max_width", 20);
        button.Words = does.Length > 0 ? new(word, does) : null;
        return word;
    }
}

public partial class WorkshopButton : Button
{
    private (StyleBox Normal, StyleBox Hover)? _resting;

    /// <summary>What the hint line says of the button; null when its own words say all.</summary>
    public ButtonWords? Words { get; set; }

    /// <summary>Whether the button keeps its pressed look, because what it asks for has not happened yet.</summary>
    public bool Wanted
    {
        get => _resting is not null;
        set
        {
            if (value == Wanted) return;
            var (normal, hover) = _resting ?? (GetThemeStylebox("pressed"), GetThemeStylebox("pressed"));
            if (value) _resting = (GetThemeStylebox("normal"), GetThemeStylebox("hover"));
            AddThemeStyleboxOverride("normal", normal);
            AddThemeStyleboxOverride("hover", hover);
            if (!value) _resting = null; // Only now: nothing else holds the resting looks while they are put back.
        }
    }
}
