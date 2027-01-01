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

    // Also said by the page itself, before anything is asked of the machine.
    public const string FixedPart = "This part belongs to the puzzle and stays as it is.";
    public const string NoMoreOfThese = "There are no more of these parts to place.";
    public const string MachineFull = "This machine cannot take any more parts.";
    public const string NothingToSet = "This part has nothing to set.";
    public const string ChooseMovable = "Choose a part that can be moved first.";
    public const string ChooseToRemove = "Choose a part or a connection first.";

    // Said of the machine that the browser keeps by itself.
    public const string NotKept = "This browser does not keep your machine. A reload loses it.";
    /// <summary><see cref="NotKept"/>, said of a level that the player has left.</summary>
    public static string NotKeptIn(PuzzleId level) =>
        $"This browser does not keep your machine in {NameOf(level)}. A reload loses it.";
    /// <summary>A level as it is called within a sentence.</summary>
    public static string NameOf(PuzzleId level) => level.IsAuthored ? $"\"{PuzzleCatalogue.Presentation(level).Title}\"" : "the Free workshop";
    public const string NotFetched = "Your machine here could not be fetched. It may still be in Load.";
    public const string KeptFromElsewhere = "Your last machine here cannot be opened in this version of the game.";
    public static string SavesFromElsewhere(int count) => $"{count} {(count == 1 ? "save" : "saves")} cannot be opened in this version of the game.";

    private const string LevelNotBuilt = "This level cannot be opened.";

    private const string SaveFromElsewhere = "This save comes from another version of the game and cannot be opened.";

    /// <summary>The words of a declared refusal that reached the page as an exception, for what was asked. Its message goes to the log
    /// alone.</summary>
    public static string OfThrown(Exception refusal, RefusedRequest request = RefusedRequest.Edit) => refusal switch
    {
        WorkshopTransportException => "It is not clear whether this was done. If the machine no longer answers, reload the page.",
        WorkshopEditRejectedException edit => request switch
        {
            RefusedRequest.Load => OfReason(edit.Reason).Save,
            RefusedRequest.Lesson or RefusedRequest.StartAgain => LevelNotBuilt,
            RefusedRequest.Kept => KeptFromElsewhere,
            // A change of difficulty can meet the same rules as an edit.
            RefusedRequest.Edit or RefusedRequest.Difficulty => OfReason(edit.Reason).Edit,
            _ => throw new ArgumentOutOfRangeException(nameof(request), request, "Not a request.")
        },
        // Only counted in the list of saves, so it is told of a kept machine alone.
        WorkshopSaveRejectedException => KeptFromElsewhere,
        _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal, "Only a declared refusal has words.")
    };

    private const string SaveDoesNotFit = "This save does not fit this lesson any more.";

    /// <summary>Why a change was refused, and why a saved machine is not put on the bench. With a save the player has changed nothing, so
    /// those words are about the save.</summary>
    private static (string Edit, string Save) OfReason(WorkshopEditRejection reason) => reason switch
    {
        WorkshopEditRejection.FixedPart => (FixedPart, SaveDoesNotFit),
        WorkshopEditRejection.NotConfigurable => (NothingToSet, SaveDoesNotFit),
        WorkshopEditRejection.OutOfRange => (OutsideRange, SaveDoesNotFit),
        WorkshopEditRejection.IdentityExhausted => (MachineFull, "This save has more parts than a machine can take."),
        WorkshopEditRejection.PuzzleSettings => ("The lesson does not allow this, so nothing changed.", SaveDoesNotFit),
        WorkshopEditRejection.InventoryUnsupported => ("This lesson does not use this part.", SaveDoesNotFit),
        WorkshopEditRejection.InventoryExceeded => (NoMoreOfThese, SaveDoesNotFit),
        WorkshopEditRejection.UnsupportedPart => ("This game does not have this part.", "This save uses a part that this game does not have."),
        WorkshopEditRejection.SaveSettingsMismatch => (SaveFromElsewhere, SaveFromElsewhere),
        WorkshopEditRejection.InitialOverlap =>
            ("Two parts would start inside each other. Move one of them away.", "In this save two parts start inside each other."),
        WorkshopEditRejection.LogicInputsExceeded => ("This part has more inputs than the game can use.", SaveDoesNotFit),
        WorkshopEditRejection.MalformedConnection or WorkshopEditRejection.ConnectionsNotAllowed or WorkshopEditRejection.PartHasNoSocket or
            WorkshopEditRejection.SocketKindDiffers or WorkshopEditRejection.SocketDirectionSame or WorkshopEditRejection.SamePart or
            WorkshopEditRejection.PulseIntoLevelInput or WorkshopEditRejection.AlreadyConnected or WorkshopEditRejection.DriveInputTaken or
            WorkshopEditRejection.DriveOutputTaken or WorkshopEditRejection.RopeEndTaken or WorkshopEditRejection.LevelIntoPulsedInput or
            WorkshopEditRejection.RopeTooShort or WorkshopEditRejection.RopeTooLong or WorkshopEditRejection.RopeClosesRing or
            WorkshopEditRejection.RopeMeetsBodyTwice or WorkshopEditRejection.SecondPowerSource or
            WorkshopEditRejection.LevelDrivesLevelInputOnly or WorkshopEditRejection.LevelInputFollowsOneLevel or
            WorkshopEditRejection.PowerInputSupplied or WorkshopEditRejection.NonmonotoneFeedback or WorkshopEditRejection.InactivePort or
            WorkshopEditRejection.StoreRouteTarget =>
            (ConnectionCauses.Text(reason), "This save connects parts in a way that this game does not allow."),
        WorkshopEditRejection.None or _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Only a refusal has words.")
    };

    /// <summary>The words of a request that was not carried out, for what was asked. One that a newer request took over names no reason of its
    /// own.</summary>
    public static string Of(WorkshopCommandResult result, RefusedRequest request = RefusedRequest.Edit) =>
        request != RefusedRequest.Edit && RefusesTheMachine(result) ? OfMachine(request, tooLarge: result.Reason == WorkshopRejection.Capacity)
            : Of(result.Outcome == WorkshopCommandOutcome.Superseded ? WorkshopRejection.WrongRevision : result.Reason);

    /// <summary>Whether the simulation refused the machine that it was given, and not the moment or the way in which it was asked.</summary>
    public static bool RefusesTheMachine(WorkshopCommandResult result) => result is { Outcome: WorkshopCommandOutcome.Rejected,
        Reason: WorkshopRejection.InvalidConstruction or WorkshopRejection.GpuAdmission or WorkshopRejection.Capacity };

    /// <summary>Why a machine that the player did not change himself is not put on the bench.</summary>
    private static string OfMachine(RefusedRequest request, bool tooLarge) => request switch
    {
        RefusedRequest.Load => tooLarge ? "The machine in this save is too large for this device." : "The machine in this save cannot be built.",
        RefusedRequest.Lesson or RefusedRequest.StartAgain => tooLarge ? "This level is too large for this device." : LevelNotBuilt,
        RefusedRequest.Difficulty => tooLarge ? "At this difficulty the machine is too large for this device." : "This difficulty is not possible with your machine.",
        RefusedRequest.Kept => tooLarge ? "Your last machine here is now too large for this device. It is still in Load." : KeptFromElsewhere,
        RefusedRequest.Edit or _ => throw new ArgumentOutOfRangeException(nameof(request), request, "Not a request for a whole machine.")
    };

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
        WorkshopRejection.None or _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Only a refusal has words.")
    };

    /// <summary>The words of a stopped simulation. Until Reset nothing else can be done with it, so they name Reset alone, or the
    /// reload where Reset cannot help. A stop that the simulation did not name is an exception of the page, which Reset ends.</summary>
    public static string Stopped(WorkshopRejection fault) => fault switch
    {
        WorkshopRejection.IdentityExhausted => Of(fault),
        WorkshopRejection.Capacity => "This device could not keep up with the machine. Press Back to building.",
        WorkshopRejection.None or WorkshopRejection.Busy or WorkshopRejection.InvalidConstruction or WorkshopRejection.WrongRevision or
            WorkshopRejection.WrongPhase or WorkshopRejection.GpuAdmission or WorkshopRejection.InvalidRead or WorkshopRejection.StaleGeneration or
            WorkshopRejection.Cancelled or WorkshopRejection.AlreadyCommitted or WorkshopRejection.Transport or WorkshopRejection.UnknownRopeSpan or
            WorkshopRejection.RopeAlreadyCut or WorkshopRejection.UnknownRunControl or WorkshopRejection.ForeignRunControl or
            WorkshopRejection.RunControlKindMismatch or WorkshopRejection.RunControlOutOfRange =>
            "Something went wrong, and it was logged. Press Back to building.",
        _ => throw new ArgumentOutOfRangeException(nameof(fault), fault, "Not a reason for a stop.")
    };

    /// <summary>The words of a refused Reset. The run goes on, so no part can be taken away to make room.</summary>
    /// <param name="lost">What a reload loses, in words; null when nothing.</param>
    public static string OfReset(WorkshopCommandResult result, string? lost) => result.Reason == WorkshopRejection.Capacity
        ? $"This device has no memory free to go back to building. Try again, or reload the page. {OfReload(lost)}"
        : Of(result);

    /// <summary>The words of a lost connection, which only a reload mends.</summary>
    /// <param name="lost">What a reload loses, in words; null when nothing.</param>
    public static string Disconnected(string? lost) => $"The machine no longer answers. Reload the page. {OfReload(lost)}";

    private static string OfReload(string? lost) => lost ?? "Your machine is kept.";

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
