using System;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>What the player asked for when it was refused: a change of the machine, the machine that is saved, another level, the difficulty, or
/// the level as it was at first. Kept is what the page asks for itself: the machine that the browser has kept of a level.</summary>
public enum RefusedRequest { Edit, Load, Lesson, Difficulty, StartAgain, Kept }

/// <summary>
/// How a Workshop UI handler reports an exception it caught. A declared refusal is an ordinary outcome: it is logged
/// as a typed UI rejection and its words are shown. Anything else is a defect: it is logged whole
/// as a typed fault and the player reads the words of a defect, never the exception.
/// </summary>
public static class WorkshopUiFailure
{
    /// <summary>The declared refusals, each a sealed type: a rule refusing the edit (WorkshopEditRejectedException, with
    /// its WorkshopEditRejection reason), an
    /// indeterminate transport, and a stored save its pre-validation refused (WorkshopSaveRejectedException, with its
    /// WorkshopSaveRejection reason). Every other exception is a defect, ArgumentException included: a programmer's
    /// argument guard, a framework failure such as a duplicate dictionary key, ArgumentOutOfRangeException,
    /// InvalidOperationException and the rest.</summary>
    public static bool IsRejection(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return error is WorkshopEditRejectedException or WorkshopTransportException or WorkshopSaveRejectedException;
    }

    /// <summary>Records the failure on its channel and returns the status-line text to show the player, for what was asked.</summary>
    public static string Report(Exception error, IWorkshopDiagnostics diagnostics, RefusedRequest request = RefusedRequest.Edit)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (IsRejection(error))
        {
            diagnostics.Rejection(error);
            return WorkshopRejectionWords.OfThrown(error, request);
        }
        diagnostics.Fault(FaultSite.UiHandler, error);
        return WorkshopRejectionWords.Defect;
    }
}
