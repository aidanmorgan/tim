using System;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>What a player reads when the simulation refuses a request or stops: one sentence for each reason, without its name.</summary>
internal static class WorkshopRejectionWords
{
    /// <summary>The words of a defect. Its cause is in the diagnostics, never on the page.</summary>
    public const string Defect = "Something went wrong, and it was logged. Try again.";

    public const string StillWorking = "The last change is still being worked on. Choose again in a moment.";
    public const string ChangedMeanwhile = "The machine changed in the meantime. Try again.";
    public const string OutsideRange = "This number is outside the range shown.";

    /// <summary>The words of a request that was not carried out. One that a newer request took over names no reason of its own.</summary>
    public static string Of(WorkshopCommandResult result) =>
        Of(result.Outcome == WorkshopCommandOutcome.Superseded ? WorkshopRejection.WrongRevision : result.Reason);

    private static string Of(WorkshopRejection reason) => reason switch
    {
        WorkshopRejection.Busy => StillWorking,
        WorkshopRejection.WrongPhase => "That is not possible at this moment. Run or pause the machine, or press Back to building first.",
        WorkshopRejection.WrongRevision or WorkshopRejection.StaleGeneration or WorkshopRejection.AlreadyCommitted => ChangedMeanwhile,
        WorkshopRejection.Cancelled => "Cancelled. Nothing changed.",
        WorkshopRejection.UnknownRopeSpan => "That rope is no longer there.",
        WorkshopRejection.RopeAlreadyCut => "This rope is already cut.",
        WorkshopRejection.RunControlOutOfRange => OutsideRange,
        WorkshopRejection.UnknownRunControl or WorkshopRejection.ForeignRunControl or WorkshopRejection.RunControlKindMismatch =>
            "This cannot be changed while the machine runs. Press Back to building first.",
        WorkshopRejection.InvalidConstruction or WorkshopRejection.GpuAdmission =>
            "This machine cannot be built like that, so nothing changed. Try another place or setting.",
        WorkshopRejection.Capacity => "This machine is too large for this device. Take some parts away.",
        WorkshopRejection.InvalidRead => Defect,
        // A newer installation may have taken the place of this one, which is no defect and is not logged.
        WorkshopRejection.Transport => "That did not get through, so nothing changed. Try again.",
        WorkshopRejection.IdentityExhausted => "Something went wrong, and it was logged. Reload the page.",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Only a refusal has words.")
    };

    /// <summary>The words of a stopped simulation. Until Reset nothing else can be done with it, so they name Reset alone, or the
    /// reload where Reset cannot help. A stop that the simulation did not name is an exception of the page, which Reset ends.</summary>
    public static string Stopped(WorkshopRejection fault) => fault switch
    {
        WorkshopRejection.IdentityExhausted => Of(fault),
        WorkshopRejection.Capacity => "This device could not keep up with the machine. Press Back to building.",
        _ => "Something went wrong, and it was logged. Press Back to building."
    };

    /// <summary>The words of a refused Reset. The run goes on, so no part can be taken away to make room.</summary>
    public static string OfReset(WorkshopCommandResult result) => result.Reason == WorkshopRejection.Capacity
        ? "This device has no memory free to go back to building. Try again, or reload the page. Reloading loses changes since your last save."
        : Of(result);

    /// <summary>The words that answer Cancel. A request that was answered already may have been carried out or refused; its own answer
    /// says which.</summary>
    public static string OfCancel(WorkshopCommandResult result) => result switch
    {
        { Outcome: WorkshopCommandOutcome.Applied } => "Cancelled.",
        { Reason: WorkshopRejection.AlreadyCommitted or WorkshopRejection.StaleGeneration } => "Too late to cancel.",
        // The request itself goes on, and nothing is logged.
        { Reason: WorkshopRejection.IdentityExhausted } => "This can no longer be cancelled. Wait for the answer, or reload the page.",
        _ => Of(result)
    };
}
