using Godot;
using System;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>What the keys do, apart from those of the camera. A key that only builds says during a Run what to press first.</summary>
public partial class Workshop
{
    private void HandleShortcut(InputEventKey key)
    {
        if (TakesToolKey(key)) return;
        if (key.Keycode == Key.Space) ToggleRun();
        else if (key.Keycode == Key.Escape) HearEscape();
        else if (IsUndoShortcut(key))
        {
            if (BuildsUnasked) Undo();
            else SayBuildFirst();
        }
        else if (EditOf(key) is { } edit)
        {
            if (_inRun) SayBuildFirst();
            else edit();
        }
    }

    private static bool IsUndoShortcut(InputEventKey key) => key.Keycode == Key.Z && (key.CtrlPressed || key.MetaPressed);

    /// <summary>What a key changes on the bench; null for a key that changes nothing there.</summary>
    private Action? EditOf(InputEventKey key)
    {
        if (key.Keycode is Key.Delete or Key.Backspace) return TypesInAField ? null : DeleteSelected;
        if (key.Keycode == Key.Pageup) return () => AskToBuild(() => ChangeDepth(.5f));
        if (key.Keycode == Key.Pagedown) return () => AskToBuild(() => ChangeDepth(-.5f));
        return null;
    }

    /// <summary>On the way back to building the player has pressed it already.</summary>
    private void SayBuildFirst()
    {
        if (!_runWishes.Has(WorkshopCommandKind.Reset)) ShowBuildActionRefusal(ReturnToBuilding);
    }
}
