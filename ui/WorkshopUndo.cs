using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions;

/// <summary>How far Undo goes back, and what it says when it goes back no further.</summary>
public partial class Workshop
{
    internal const int UndoSteps = 40;
    /// <summary>Whether this machine has had more changes than Undo keeps.</summary>
    private bool _olderStepsGone;

    private void PushUndo(WorkshopConstruction construction)
    {
        _undo.Add(construction);
        if (_undo.Count <= UndoSteps) return;
        _undo.RemoveAt(0);
        _olderStepsGone = true;
    }

    private void ForgetUndo()
    {
        _undo.Clear();
        _olderStepsGone = false;
    }

    /// <summary>The number of the chosen part that a step back changes. Null when it changes something else.</summary>
    private ParameterId? NumberTakenBack(WorkshopConstruction step)
    {
        if (_selected is not { } part || step.Puzzle.Id != World.Construction.Puzzle.Id) return null;
        if (Of(World.Construction) is not { } now || Of(step) is not { } then || now.PartId != then.PartId) return null;
        foreach (var descriptor in part.Definition.Parameters)
        {
            var key = new ParameterId(descriptor.Key);
            if (descriptor.Kind != ParameterKind.Choice && now.Parameters[key] != then.Parameters[key]) return key;
        }
        return null;

        WorkshopGenericInstance? Of(WorkshopConstruction construction) =>
            construction.Instances.FirstOrDefault(instance => instance.Id == part.AuthoredId) as WorkshopGenericInstance?;
    }

    /// <summary>The player changes a number again after Undo: what is typed next goes there, also when another field had the keyboard. What
    /// is being typed already stays.</summary>
    private void ReturnTo(ParameterId? number)
    {
        if (number is not { } key || !SettingsStay() || _settings is not { } open || HoldsTyping) return;
        open.Numbers.GetValueOrDefault(key)?.TakeKeyboard();
    }

    /// <summary>Whether a text that is not given yet stands in the active field.</summary>
    private bool HoldsTyping => GetViewport().GuiGetFocusOwner() is LineEdit active &&
        (active.GetParent() is NumberRow row ? row.IsTyping : active.Text.Length > 0);

    private string NothingToUndo => _olderStepsGone ? $"Undo goes back no further: it keeps the last {UndoSteps} changes." : "There is nothing to undo.";
    private string WhyUndoIsOff => _olderStepsGone ? $"it keeps only the last {UndoSteps} changes, and they are all taken back" : "there is nothing to take back";
}
