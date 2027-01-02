using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

/// <summary>Strands laid and taken away on the real page, for tests about something else.</summary>
internal static class StrandsByHand
{
    /// <summary>Connects two sockets in the line of presses, as the last press with a tool does.</summary>
    public static Task<bool> LayStrand(this Workshop scene, WorkshopConnection link) =>
        scene.Ask(_ => scene.JoinAsync([new(new(link.Source, link.Output), new(link.Target, link.Input))], rowBegan: null));

    /// <summary>Clicks on the first strand that lies open and presses Delete. A rope goes with all its legs.</summary>
    public static Task<bool> TakeStrandAway(this Workshop scene)
    {
        using var letGo = new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = true };
        scene._UnhandledInput(letGo); // The handles of a chosen part would take a click before the strand does.
        scene.World._Process(0);
        scene._Process(0); // The player clicks on what the page shows now.
        var camera = scene.FindChildren("*", nameof(Camera3D), true, false).OfType<Camera3D>().Single();
        var tried = new List<string>();
        foreach (var piece in scene.GetNode("WorkshopConnections").GetChildren().OfType<MeshInstance3D>().Where(piece => piece.Visible && piece.Mesh is CylinderMesh))
        {
            var at = camera.UnprojectPosition(piece.GlobalPosition);
            foreach (var pressed in new[] { true, false })
            {
                using var click = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at };
                scene._UnhandledInput(click);
            }
            var said = scene.FindChild("WorkshopStatus", true, false).Get("text").AsString();
            tried.Add($"{at}: {said}");
            if (!said.EndsWith("Delete or Remove takes it away.", StringComparison.Ordinal)) continue;
            using var delete = new InputEventKey { Keycode = Key.Delete, PhysicalKeycode = Key.Delete, Pressed = true };
            scene._UnhandledInput(delete);
            return scene.Ask(_ => Task.FromResult(true));
        }
        throw new InvalidOperationException($"No strand can be clicked. {string.Join(" / ", tried)}");
    }
}
