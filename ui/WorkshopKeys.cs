using Godot;
using System;
using System.Linq;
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
        else if (_numberRefused && BelongsToThePage(key)) return; // This key gave the number, and the line says why it is refused.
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

    internal static bool IsUndoShortcut(InputEventKey key) => key.Keycode == Key.Z && (key.CtrlPressed || key.MetaPressed);

    /// <summary>Whether this key does its work on the bench also while a number field has the keyboard.</summary>
    internal static bool BelongsToThePage(InputEventKey key) => IsUndoShortcut(key) || key.Keycode is Key.Pageup or Key.Pagedown;

    /// <summary>Takes from Godot's controls the keys that the page has for itself. Space would also press the button that has the keyboard, which
    /// would choose a part or press Run a second time; Enter presses that button. A field for a number would take Undo, Redo and the depth keys,
    /// also when it has no use for them.</summary>
    private static void KeepKeysForThePage()
    {
        Forget("ui_accept", static key => key.Keycode == Key.Space);
        foreach (var action in new[] { "ui_undo", "ui_redo", "ui_text_caret_page_up", "ui_text_caret_page_down" }) Forget(action, static _ => true);

        static void Forget(string action, Func<InputEventKey, bool> isOfThePage)
        {
            foreach (var press in InputMap.ActionGetEvents(action).OfType<InputEventKey>().Where(isOfThePage)) InputMap.ActionEraseEvent(action, press);
        }
    }

    /// <summary>What a key changes on the bench; null for a key that changes nothing there.</summary>
    private Action? EditOf(InputEventKey key)
    {
        if (key.Keycode is Key.Delete or Key.Backspace) return TypesInAField ? null : DeleteSelected;
        if (key.Keycode == Key.Pageup) return () => AskToBuild(() => ChangeDepth(.5f));
        if (key.Keycode == Key.Pagedown) return () => AskToBuild(() => ChangeDepth(-.5f));
        return null;
    }

    /// <summary>Scrolls the lists around a control that has got the keyboard until it is in sight, a number with its name. A press takes what it
    /// lies on, which the player sees: the list stays still under the pointer.</summary>
    private void ShowWhereTheKeyboardIs(Control control)
    {
        if (_workshopUiRemoved || _pressing) return;
        for (var around = control.GetParent(); around is not null; around = around.GetParent())
        {
            if (around is not ScrollContainer list) continue;
            if (control.GetParent() is NumberRow { Caption.Label: { } name } && list.IsAncestorOf(name)) list.EnsureControlVisible(name);
            list.EnsureControlVisible(control);
        }
    }

    /// <summary>On the way back to building the player has pressed it already.</summary>
    private void SayBuildFirst()
    {
        if (!_runWishes.Has(WorkshopCommandKind.Reset)) ShowBuildActionRefusal(ReturnToBuilding);
    }
}
