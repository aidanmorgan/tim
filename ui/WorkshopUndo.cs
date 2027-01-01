using CuriousContraptions.Gpu;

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

    private string NothingToUndo => _olderStepsGone ? $"Undo goes back no further: it keeps the last {UndoSteps} changes." : "There is nothing to undo.";
    private string WhyUndoIsOff => _olderStepsGone ? $"it keeps only the last {UndoSteps} changes, and they are all taken back" : "there is nothing to take back";
}
