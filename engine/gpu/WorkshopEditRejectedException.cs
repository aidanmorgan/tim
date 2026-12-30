using System;

namespace CuriousContraptions.Gpu;

/// <summary>Why a proposed Workshop edit was refused. Closed set. The page has words of its own where the exception
/// message is not meant for a player.</summary>
public enum WorkshopEditRejection : uint
{
    /// <summary>Never a rejection; constructing one with it is a programmer error.</summary>
    None = 0,
    /// <summary>A fixed puzzle part, fixture or authored declaration would change.</summary>
    FixedPart,
    /// <summary>The selected part has no setting of that kind to edit.</summary>
    NotConfigurable,
    /// <summary>A player-entered value is outside its authored range.</summary>
    OutOfRange,
    /// <summary>No part identity is left to allocate.</summary>
    IdentityExhausted,
    /// <summary>The stored browser save uses other simulation settings.</summary>
    SaveSettingsMismatch,
    /// <summary>A connection record that no pair of declared sockets could give: a defect, never an answer to a player.</summary>
    MalformedConnection,
    /// <summary>The puzzle allows no connections.</summary>
    ConnectionsNotAllowed,
    /// <summary>The other part declares no socket.</summary>
    PartHasNoSocket,
    /// <summary>The two sockets are of different kinds.</summary>
    SocketKindDiffers,
    /// <summary>Both sockets give, or both take.</summary>
    SocketDirectionSame,
    /// <summary>A rope or a turning connection would join a part to itself.</summary>
    SamePart,
    /// <summary>A pulse would drive an input that admits a level only.</summary>
    PulseIntoLevelInput,
    /// <summary>These two sockets are connected already.</summary>
    AlreadyConnected,
    /// <summary>The turning input is driven already.</summary>
    DriveInputTaken,
    /// <summary>The turning output already drives a part.</summary>
    DriveOutputTaken,
    /// <summary>A rope end has its one rope, or a guide its two.</summary>
    RopeEndTaken,
    /// <summary>A level would drive an input that already receives pulses.</summary>
    LevelIntoPulsedInput,
    /// <summary>A rope would be shorter than 0.05 m.</summary>
    RopeTooShort,
    /// <summary>A rope would be longer than 200 m.</summary>
    RopeTooLong,
    /// <summary>A rope would have no ends.</summary>
    RopeClosesRing,
    /// <summary>A rope would meet one body twice, at an end or a guide.</summary>
    RopeMeetsBodyTwice,
    /// <summary>Two sources or two stores would reach a part that is paid by one.</summary>
    SecondPowerSource,
    /// <summary>A level output may drive only an input that admits a level.</summary>
    LevelDrivesLevelInputOnly,
    /// <summary>An input that follows a level output takes no other signal.</summary>
    LevelInputFollowsOneLevel,
    /// <summary>The power input already has a supplier.</summary>
    PowerInputSupplied,
    /// <summary>The puzzle's inventory is used up.</summary>
    InventoryExceeded,
    /// <summary>The puzzle does not admit that part, or lacks one it requires.</summary>
    InventoryUnsupported,
    /// <summary>The puzzle's authored settings do not admit the change.</summary>
    PuzzleSettings,
    /// <summary>The Workshop has no bench placement for that part.</summary>
    UnsupportedPart,
    /// <summary>A wire would close a loop that cannot settle: through a gate whose output more input power can switch off, or a signal
    /// loop without a delay.</summary>
    NonmonotoneFeedback,
    /// <summary>A part would start inside another: a dynamic body inside another dynamic body or a hollow wall beyond the 0.1 mm placement
    /// tolerance. Its one producer is admission's initial overlap rule; <c>AdmissionRefusal.InitialInterpenetration</c> is the cause.</summary>
    InitialOverlap,
    /// <summary>A connection names a port unavailable in the selected Build configuration.</summary>
    InactivePort,
    /// <summary>An energy store on a supply route would feed a storage or continuous-work target; it feeds drives and reading
    /// consumers only.</summary>
    StoreRouteTarget,
    /// <summary>A logic node would declare more inputs than the engine maximum (<see cref="LogicGateRoutes.MaximumInputs"/>).</summary>
    LogicInputsExceeded,
}

/// <summary>
/// A declared rule refused a proposed Workshop edit: a construction, a part's settings, a connection or a puzzle change
/// (a stored save is refused by WorkshopSaveRejectedException). It is the only edit refusal a UI handler shows as one (with
/// an indeterminate transport and a save refusal); any other exception, ArgumentException included,
/// is a defect. It is an ArgumentException
/// so the decode and admission boundaries that reject invalid input by that type keep rejecting it.
/// </summary>
public sealed class WorkshopEditRejectedException : ArgumentException
{
    public WorkshopEditRejection Reason { get; }
    /// <summary>What a refused connection says of its ends and of what is in the way; null for a refusal of anything else.</summary>
    public ConnectionRefusal? Connection { get; }

    internal WorkshopEditRejectedException(ConnectionRefusal refusal, string message) : this(refusal.Cause, message) => Connection = refusal;

    public WorkshopEditRejectedException(WorkshopEditRejection reason, string message, Exception? cause = null) : base(message, cause)
    {
        if (reason == WorkshopEditRejection.None || !ClosedSet.IsDefined(reason))
            throw new ArgumentOutOfRangeException(nameof(reason), reason, "Undefined edit rejection.");
        Reason = reason;
    }
}
