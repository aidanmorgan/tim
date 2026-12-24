using System;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>What a player reads when the simulation refuses a request or stops: one sentence for each reason, without its name.</summary>
internal static class WorkshopRejectionWords
{
    public static string Of(WorkshopRejection reason) => reason switch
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
        WorkshopRejection.InvalidConstruction => "This machine cannot be built like that.",
        WorkshopRejection.Capacity => "This device could not keep up with the machine. Press Reset, or take some parts away.",
        WorkshopRejection.GpuAdmission or WorkshopRejection.InvalidRead or WorkshopRejection.Transport =>
            "Something went wrong, and it was logged. Try again, or press Reset.",
        WorkshopRejection.IdentityExhausted => "Something went wrong, and it was logged. Reload the page.",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Only a refusal has words.")
    };

    /// <summary>The words of a stopped simulation. A stop that the simulation did not name is an exception of the page, which Reset ends.</summary>
    public static string Stopped(WorkshopRejection fault) => Of(fault == WorkshopRejection.None ? WorkshopRejection.InvalidRead : fault);

    /// <summary>The words that answer Cancel. A change that was already made can only be undone.</summary>
    public static string OfCancel(WorkshopCommandResult result) => result switch
    {
        { Outcome: WorkshopCommandOutcome.Applied } => "Cancelled.",
        { Reason: WorkshopRejection.AlreadyCommitted } => "Too late to cancel. Undo takes it back.",
        _ => Of(result.Reason)
    };
}
