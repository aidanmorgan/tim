using System;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>What a player reads when the simulation refuses a request or stops: one sentence for each reason, without its name.</summary>
internal static class WorkshopRejectionWords
{
    /// <summary>The words of a request that was not carried out. One that a newer request took over names no reason of its own.</summary>
    public static string Of(WorkshopCommandResult result) =>
        Of(result.Outcome == WorkshopCommandOutcome.Superseded ? WorkshopRejection.WrongRevision : result.Reason);

    private static string Of(WorkshopRejection reason) => reason switch
    {
        WorkshopRejection.Busy => "The last change is still being worked on. Choose again in a moment.",
        WorkshopRejection.WrongPhase => "That is not possible at this moment.",
        WorkshopRejection.WrongRevision or WorkshopRejection.StaleGeneration or WorkshopRejection.AlreadyCommitted =>
            "The machine changed in the meantime. Try again.",
        WorkshopRejection.Cancelled => "Cancelled. Nothing changed.",
        WorkshopRejection.UnknownRopeSpan => "That rope is no longer there.",
        WorkshopRejection.RopeAlreadyCut => "This rope is already cut.",
        WorkshopRejection.RunControlOutOfRange => "This number is outside the range shown.",
        WorkshopRejection.UnknownRunControl or WorkshopRejection.ForeignRunControl or WorkshopRejection.RunControlKindMismatch =>
            "This cannot be changed while the machine runs.",
        WorkshopRejection.InvalidConstruction or WorkshopRejection.GpuAdmission => "This machine cannot be built like that.",
        WorkshopRejection.Capacity => "This device could not keep up with the machine. Press Reset, or take some parts away.",
        WorkshopRejection.InvalidRead or WorkshopRejection.Transport => "Something went wrong, and it was logged. Try again, or press Reset.",
        WorkshopRejection.IdentityExhausted => "Something went wrong, and it was logged. Reload the page.",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Only a refusal has words.")
    };

    /// <summary>The words of a stopped simulation. A stop that the simulation did not name is an exception of the page, which Reset ends.</summary>
    public static string Stopped(WorkshopRejection fault) => Of(fault == WorkshopRejection.None ? WorkshopRejection.InvalidRead : fault);

    /// <summary>The words that answer Cancel. <paramref name="undoable"/> says whether Undo takes back the request that was to be
    /// cancelled: it does for a change of the machine, and not for Run or Reset.</summary>
    public static string OfCancel(WorkshopCommandResult result, bool undoable) => result switch
    {
        { Outcome: WorkshopCommandOutcome.Applied } => "Cancelled.",
        { Reason: WorkshopRejection.AlreadyCommitted } => undoable ? "Too late to cancel. Undo takes it back." : "Too late to cancel.",
        _ => Of(result)
    };
}
