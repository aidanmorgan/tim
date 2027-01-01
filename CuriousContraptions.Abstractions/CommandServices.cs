using System;
using System.Threading.Tasks;

namespace CuriousContraptions.Gpu;

/// <summary>Environment ownership around the single command implementation. Hosts never apply commands.</summary>
public interface IWorkshopCommandHost
{
    RuntimeSessionId Session { get; }
    WorkshopSchedule? Schedule { get; }
    bool InstallationPending { get; }
    IWorkshopInstallation Installation { get; }
    ValueTask Before(WorkshopCommandKind kind, IWorkshopSimulation? simulation);
    ValueTask After(WorkshopCommandKind kind, WorkshopCommandResult result, IWorkshopSimulation simulation);
    WorkshopMemoryMeasurement CaptureMemory();
    void ReserveAcknowledgement(CommandSequence sequence, WorkshopSimulationPhase phase, byte[] response);
}

public enum WorkshopCommandEffect { None, AuthorityExhausted }

public readonly record struct WorkshopCommandTerminal(WorkshopCommandResult Result, WorkshopCommandEffect Effect = WorkshopCommandEffect.None)
{
    public WorkshopCommandOutcome Outcome => Result.Outcome;
    public WorkshopRejection Reason => Result.Reason;
}

public readonly record struct WorkshopAcknowledgementOrder(bool WritesAuthority, bool EntersFault)
{
    public static WorkshopAcknowledgementOrder ForReceipt(WorkshopCommandKind kind, WorkshopResponse response,
        WorkshopSimulationPhase predecessor)
    {
        var fault = response.Phase == WorkshopSimulationPhase.Faulted &&
            (response.Result.Outcome == WorkshopCommandOutcome.Faulted ||
             WorkshopCommandResultRules.IsRejectedAuthorityExhaustion(kind, response.Result, response.Read.Revision, predecessor));
        return new(WorkshopCommandResultRules.WritesAuthority(kind, response.Result), fault);
    }
}

public static class WorkshopCommandResultRules
{
    public static bool IsCanonical(WorkshopCommandResult result) => result.Outcome switch
    {
        WorkshopCommandOutcome.Applied or WorkshopCommandOutcome.Superseded => result.Reason == WorkshopRejection.None,
        WorkshopCommandOutcome.Cancelled => result.Reason == WorkshopRejection.Cancelled,
        WorkshopCommandOutcome.Rejected or WorkshopCommandOutcome.Faulted =>
            result.Reason is not (WorkshopRejection.None or WorkshopRejection.Cancelled) && ClosedSet.IsDefined(result.Reason),
        _ => false
    };

    public static bool ClassifyPhysicalPublication(WorkshopCommandResult result, WorkshopSimulationPhase phase)
    {
        var reachable = result.Outcome switch
        {
            WorkshopCommandOutcome.Applied => result.Reason == WorkshopRejection.None && phase == WorkshopSimulationPhase.Running,
            WorkshopCommandOutcome.Rejected => phase == WorkshopSimulationPhase.Running &&
                result.Reason is WorkshopRejection.Capacity or WorkshopRejection.IdentityExhausted,
            WorkshopCommandOutcome.Faulted => phase == WorkshopSimulationPhase.Faulted &&
                result.Reason is WorkshopRejection.InvalidRead or WorkshopRejection.IdentityExhausted or
                    WorkshopRejection.Capacity,
            WorkshopCommandOutcome.Superseded or WorkshopCommandOutcome.Cancelled => false,
            _ => throw new ArgumentOutOfRangeException(nameof(result), result.Outcome, null)
        };
        if (!reachable) throw new ArgumentException("Unreachable physical publication result or phase.");
        return result.Outcome == WorkshopCommandOutcome.Applied;
    }

    public static bool CanFaultCommand(WorkshopCommandKind kind, WorkshopRejection reason, AuthorityRevision revision,
        WorkshopSimulationPhase predecessor) => reason switch
    {
        WorkshopRejection.InvalidRead => revision.Value < ulong.MaxValue && kind switch
        {
            WorkshopCommandKind.Initialize => predecessor == WorkshopSimulationPhase.Uninitialized,
            WorkshopCommandKind.Construct => predecessor == WorkshopSimulationPhase.Building,
            WorkshopCommandKind.Step => predecessor == WorkshopSimulationPhase.Paused,
            WorkshopCommandKind.Reset => true,
            WorkshopCommandKind.Run or WorkshopCommandKind.Dispose or WorkshopCommandKind.Cancel or WorkshopCommandKind.ConfigureCadence or
                WorkshopCommandKind.Pause or WorkshopCommandKind.Resume or WorkshopCommandKind.Save or WorkshopCommandKind.ObserveMemory or
                WorkshopCommandKind.CutRope or WorkshopCommandKind.ConfigureRunControl => false,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
        },
        WorkshopRejection.IdentityExhausted => revision.Value == ulong.MaxValue && kind switch
        {
            WorkshopCommandKind.Construct or WorkshopCommandKind.Reset or WorkshopCommandKind.Step => true,
            WorkshopCommandKind.ConfigureCadence => predecessor == WorkshopSimulationPhase.Building,
            WorkshopCommandKind.Initialize or WorkshopCommandKind.Run or WorkshopCommandKind.Dispose or WorkshopCommandKind.Cancel or
                WorkshopCommandKind.Pause or WorkshopCommandKind.Resume or WorkshopCommandKind.Save or WorkshopCommandKind.ObserveMemory or
                WorkshopCommandKind.CutRope or WorkshopCommandKind.ConfigureRunControl => false,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
        },
        WorkshopRejection.None or WorkshopRejection.Busy or WorkshopRejection.InvalidConstruction or WorkshopRejection.WrongRevision or
            WorkshopRejection.WrongPhase or WorkshopRejection.GpuAdmission or WorkshopRejection.StaleGeneration or WorkshopRejection.Cancelled or
            WorkshopRejection.AlreadyCommitted or WorkshopRejection.Capacity or WorkshopRejection.Transport or WorkshopRejection.UnknownRopeSpan or
            WorkshopRejection.RopeAlreadyCut or WorkshopRejection.UnknownRunControl or WorkshopRejection.ForeignRunControl or
            WorkshopRejection.RunControlKindMismatch or WorkshopRejection.RunControlOutOfRange => false,
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null)
    };

    internal static bool IsRejectedAuthorityExhaustion(WorkshopCommandKind kind, WorkshopCommandResult result, AuthorityRevision revision,
        WorkshopSimulationPhase predecessor) =>
        result == new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.IdentityExhausted) &&
        revision.Value == ulong.MaxValue && AuthorityCommandPhase(kind) == predecessor;

    public static WorkshopSimulationPhase? AuthorityCommandPhase(WorkshopCommandKind kind) => kind switch
    {
        WorkshopCommandKind.Save or WorkshopCommandKind.Run => WorkshopSimulationPhase.Building,
        WorkshopCommandKind.Pause => WorkshopSimulationPhase.Running,
        WorkshopCommandKind.Resume => WorkshopSimulationPhase.Paused,
        WorkshopCommandKind.Initialize or WorkshopCommandKind.Construct or WorkshopCommandKind.Reset or WorkshopCommandKind.Dispose or
            WorkshopCommandKind.Cancel or WorkshopCommandKind.ConfigureCadence or WorkshopCommandKind.Step or WorkshopCommandKind.ObserveMemory or
            WorkshopCommandKind.CutRope or WorkshopCommandKind.ConfigureRunControl => null,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };

    public static bool MatchesFaultedRead(WorkshopCommand command, WorkshopResponse response, RuntimeSessionId session,
        WorkshopSchedule schedule, WorkshopRead ordered, WorkshopRead witness) =>
        command.Matches(schedule.World.WorldGeneration, ordered.Revision, session, schedule.Revision, schedule.World.Epoch) &&
        (response.Read with { Revision = witness.Revision }).HasSameContent(witness);

    public static bool WritesAuthority(WorkshopCommandKind kind, WorkshopCommandResult result) =>
        result.Outcome == WorkshopCommandOutcome.Applied && kind is WorkshopCommandKind.Save or WorkshopCommandKind.Cancel;
}

/// <summary>One attempt at a tick, for the page: a tick that was committed goes into the ring, an attempt that failed is a message.</summary>
public readonly record struct WorkshopPhysicalPublication(WorkshopResponse Response, byte[] Read, bool Committed);

/// <summary>Owns the numbers and the encoding of the session's physical publications.</summary>
public sealed class WorkshopPhysicalPublisher(IWorkshopCommandExecutor executor, IRuntimeCodecs codecs)
{
    private readonly IWorkshopResponseEncoder _encoder = codecs.Commands.CreateResponseEncoder();
    private ulong _sequence;

    public WorkshopPhysicalPublication Encode(WorkshopCommandResult result)
    {
        var simulation = executor.Simulation;
        var sequence = new PublicationSequence(checked(_sequence + 1));
        var response = executor.Populate(new WorkshopResponse(default, WorkshopResponseKind.Read, result,
            simulation.Phase, simulation.Committed, Publication: sequence));
        var committed = WorkshopCommandResultRules.ClassifyPhysicalPublication(response.Result, response.Phase);
        var publication = new WorkshopPhysicalPublication(response, _encoder.EncodeResponse(response), committed);
        _sequence = sequence.Value;
        return publication;
    }
}

public enum WorkshopCommandRoute { Original = 1, Retained }

/// <summary>Explicit disposal overtook an operation before its acknowledgement could settle.</summary>
public sealed class WorkshopDispatchRetiredException() : Exception("Workshop disposal overtook the operation's acknowledgement.");

/// <summary>A routed result and the exact execution identity. Only an original terminal response owns transport egress.</summary>
public readonly record struct WorkshopRoutedCommand(CommandSequence Sequence, Task<byte[]> Response, WorkshopCommandRoute Route)
{
    public async Task<string> AwaitOriginalReservation()
    {
        // Expected disposal leaves this lease indeterminate until the browser has taken the Dispose ACK.
        try { await Response; }
        catch (WorkshopDispatchRetiredException) { return string.Empty; }
        return Route == WorkshopCommandRoute.Original
            ? Sequence.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : string.Empty;
    }
}

public enum WorkshopCaptureMode : uint { Production = 1, Diagnostic = 2 }

public static class WorkshopBuild
{
#if PLAYTEST
    public const WorkshopCaptureMode CaptureMode = WorkshopCaptureMode.Diagnostic;
#else
    public const WorkshopCaptureMode CaptureMode = WorkshopCaptureMode.Production;
#endif
}

public interface IWorkshopCommandExecutor : IAsyncDisposable
{
    IWorkshopSimulation Simulation { get; }
    WorkshopCommandIdentity? Pending { get; }
    Task<byte[]> Execute(WorkshopCommand command);

    WorkshopResponse Populate(WorkshopResponse response);
}

public interface IWorkshopCommandRouter
{
    WorkshopRoutedCommand Dispatch(byte[] bytes);
}

public interface IWorkshopTurnRegistry
{
    int Outstanding { get; }
    (int Turn, Task Resumed) Begin();
    void ResumeTurn(int turn);
}

public interface IMemoryQueryOwner
{
    bool Active { get; }
    void AdmitCommand(WorkshopCommandKind kind);
    Task<WorkshopMemoryReply> Execute(int pending, Func<Task<WorkshopDelivery>> query, Func<bool> current, Func<WorkshopMemoryMeasurement> captureBrowser);
}

public interface IMemoryServices
{
    WorkshopMemoryMeasurement Capture();
    bool IsStopped(WorkshopSimulationPhase phase);
    WorkshopCommandResult Admit(WorkshopSimulationPhase phase, bool gpuOperationPending);
    void ValidateCarriage(WorkshopCommandKind kind, WorkshopResponse acknowledgement);
    WorkshopMemoryReply Complete(WorkshopCommandKind kind, WorkshopResponse acknowledgement, bool applicable, Func<WorkshopMemoryMeasurement> captureBrowser);
    IMemoryQueryOwner CreateOwner();
}
