using System;
using System.Globalization;
using System.Linq;
using CuriousContraptions.Abstractions;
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

    // Said of the machine that the browser keeps by itself.
    public const string NotKept = "This browser does not keep your machine. A reload loses it.";
    /// <summary><see cref="NotKept"/>, said of a level that the player has left.</summary>
    public static string NotKeptIn(PuzzleId level) => $"This browser does not keep your machine in {NameOf(level)}. A reload loses it.";
    /// <summary>Another tab has changed the machine of the level on the bench, or of the one that is named.</summary>
    public static string ChangedInOtherTab(string where) =>
        $"Another tab has changed your machine {where}. Changes in this tab are not kept: a reload opens the other machine.";
    /// <summary>How a level is called within a sentence.</summary>
    public static string NameOf(PuzzleId level) => level.IsAuthored ? $"\"{PuzzleCatalogue.Presentation(level).Title}\"" : "the Free workshop";
    public const string NotFetched = "Your machine here could not be fetched. Changes here are not kept. A reload tries again.";
    public const string KeptFromElsewhere = "Your last machine here comes from another version of the game and cannot be opened.";

    /// <summary>Why the changes in a level are not kept; null when they are, or when that is told by <see cref="NotKept"/>.</summary>
    internal static string? NotWritten(Keeping state) => state switch
    {
        Keeping.NotFetched => NotFetched,
        Keeping.Withheld => "Your machine is still in this browser. Changes here are not kept.",
        Keeping.WithheldUnwritten => "This browser may not have your machine yet. Changes here are not kept.",
        Keeping.Overtaken or Keeping.OvertakenAndTold => ChangedInOtherTab("here") + " Save puts this one away.",
        _ => null
    };

    private const string LevelNotBuilt = "This level cannot be opened.";

    // Said of a save, whether its own check or a rule of the machine refuses it, or Save asks before it replaces it.
    public const string SaveFromElsewhere = "This save comes from another version of the game and cannot be opened.";
    public const string SaveDamaged = "This save is damaged and cannot be opened.";
    private const string SaveWithUnknownPart = "This save uses a part that this game does not have.";
    private const string SaveWithWrongConnection = "This save connects parts in a way that this game does not allow.";

    /// <summary>The words of a declared refusal that reached the page as an exception, for what was asked. Its message goes to the log
    /// alone.</summary>
    public static string OfThrown(Exception refusal, RefusedRequest request = RefusedRequest.Edit) => refusal switch
    {
        WorkshopTransportException => "It is not clear whether this was done. If the machine no longer answers, reload the page.",
        WorkshopEditRejectedException edit => request switch
        {
            RefusedRequest.Load => OfSavedMachine(edit.Reason),
            RefusedRequest.Lesson or RefusedRequest.StartAgain => LevelNotBuilt,
            RefusedRequest.Kept => KeptFromElsewhere,
            // A change of difficulty can meet the same rules as an edit.
            RefusedRequest.Edit or RefusedRequest.Difficulty => OfEdit(edit.Reason),
            _ => throw new ArgumentOutOfRangeException(nameof(request), request, "Not a request.")
        },
        WorkshopSaveRejectedException when request == RefusedRequest.Kept => KeptFromElsewhere,
        WorkshopSaveRejectedException { Setting: { } setting } => "This save cannot be loaded: " + OfSetting(setting),
        WorkshopSaveRejectedException save => OfSave(save.Reason),
        _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal, "Only a declared refusal has words.")
    };

    private static string OfEdit(WorkshopEditRejection reason) => reason switch
    {
        WorkshopEditRejection.FixedPart => FixedPart,
        WorkshopEditRejection.NotConfigurable => NothingToSet,
        WorkshopEditRejection.OutOfRange => OutsideRange,
        WorkshopEditRejection.IdentityExhausted => MachineFull,
        WorkshopEditRejection.PuzzleSettings => "The lesson does not allow this, so nothing changed.",
        WorkshopEditRejection.InventoryUnsupported => "This lesson does not use this part.",
        WorkshopEditRejection.InventoryExceeded => NoMoreOfThese,
        WorkshopEditRejection.UnsupportedPart => "This game does not have this part.",
        WorkshopEditRejection.SaveSettingsMismatch => SaveFromElsewhere,
        WorkshopEditRejection.InitialOverlap => "Two parts would start inside each other. Move one of them away.",
        WorkshopEditRejection.LogicInputsExceeded => "This part has more inputs than the game can use.",
        // What is left are the causes of a refused connection, which throw for any other value.
        _ => ConnectionCauses.Text(reason)
    };

    /// <summary>Why the saved machine is not put on the bench. The player has changed nothing, so the words are about the save.</summary>
    private static string OfSavedMachine(WorkshopEditRejection reason) => reason switch
    {
        WorkshopEditRejection.SaveSettingsMismatch => SaveFromElsewhere,
        WorkshopEditRejection.UnsupportedPart => SaveWithUnknownPart,
        WorkshopEditRejection.InitialOverlap => "In this save two parts start inside each other.",
        WorkshopEditRejection.IdentityExhausted => "This save has more parts than a machine can take.",
        WorkshopEditRejection.FixedPart or WorkshopEditRejection.NotConfigurable or WorkshopEditRejection.OutOfRange or
            WorkshopEditRejection.PuzzleSettings or WorkshopEditRejection.InventoryUnsupported or WorkshopEditRejection.InventoryExceeded or
            WorkshopEditRejection.LogicInputsExceeded => "This save does not fit this lesson any more.",
        _ when ConnectionCauses.Has(reason) => SaveWithWrongConnection,
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Only a refusal has words.")
    };

    private static string OfSave(WorkshopSaveRejection reason) => reason switch
    {
        WorkshopSaveRejection.UnknownElement => SaveWithUnknownPart,
        WorkshopSaveRejection.InvalidConnection => SaveWithWrongConnection,
        WorkshopSaveRejection.NotBase64 or WorkshopSaveRejection.Truncated or WorkshopSaveRejection.TrailingBytes or
            WorkshopSaveRejection.UnknownIdentifier or WorkshopSaveRejection.VerifierRejected or WorkshopSaveRejection.MissingField or
            WorkshopSaveRejection.UndefinedEnum or WorkshopSaveRejection.NonFinite or WorkshopSaveRejection.OutOfRange or
            WorkshopSaveRejection.DuplicateInstance or WorkshopSaveRejection.UnresolvedReference or WorkshopSaveRejection.InvalidAllocator =>
            SaveDamaged,
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Only a refusal has words.")
    };

    /// <summary>The settings that do not fit, by the names and the limits that their part shows.</summary>
    private static string OfSetting(RefusedSetting refused)
    {
        var part = DeclaredPhysics.Of(refused.Part).Metadata;
        if (refused.Parameter is not { } parameter) return $"the settings of the part \"{part.DisplayName}\" are not those that it has in this game.";
        var setting = part.Parameters.Single(declared => declared.Key == parameter.Value);
        return string.Create(CultureInfo.InvariantCulture,
            $"\"{setting.Label}\" of the part \"{part.DisplayName}\" must be from {setting.Minimum} to {setting.Maximum}{ParameterUnitLabels.After(setting.Unit)}.");
    }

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
        RefusedRequest.Kept => tooLarge ? "Your last machine here is now too large for this device." : KeptFromElsewhere,
        _ => throw new ArgumentOutOfRangeException(nameof(request), request, "Not a request for a whole machine.")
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
