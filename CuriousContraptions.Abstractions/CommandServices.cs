using System;
using System.Threading.Tasks;
using System.Buffers.Binary;

namespace CuriousContraptions.Gpu;

/// <summary>Environment ownership around the single command implementation. Hosts never apply commands.</summary>
public interface IWorkshopCommandHost
{
    RuntimeSessionId Session { get; }
    WorkshopSchedule? Schedule { get; }
    ClockGeneration Generation { get; }
    bool InstallationPending { get; }
    bool ReadsIdle { get; }
    IWorkshopCaptureClock Clock { get; }
    IWorkshopInstallation Installation { get; }
    ValueTask Before(WorkshopCommandKind kind, IWorkshopSimulation? simulation);
    ValueTask After(WorkshopCommandKind kind, WorkshopCommandResult result, IWorkshopSimulation simulation);
    WorkshopMemoryMeasurement CaptureMemory();
    void ReserveAcknowledgement(CommandSequence sequence, WorkshopSimulationPhase phase, byte[] response,
        WorkshopAcknowledgementOrder order);
}

public enum WorkshopCommandEffect { None, AuthorityExhausted }

public readonly record struct WorkshopCommandTerminal(WorkshopCommandResult Result, WorkshopCommandEffect Effect = WorkshopCommandEffect.None)
{
    public WorkshopCommandOutcome Outcome => Result.Outcome;
    public WorkshopRejection Reason => Result.Reason;
}

public readonly record struct WorkshopAcknowledgementOrder(bool WritesAuthority, bool EntersFault)
{
    public static WorkshopAcknowledgementOrder ForTerminal(WorkshopCommandKind kind, WorkshopCommandTerminal terminal) =>
        new(WorkshopCommandResultRules.WritesAuthority(kind, terminal.Result),
            terminal.Outcome == WorkshopCommandOutcome.Faulted || terminal.Effect == WorkshopCommandEffect.AuthorityExhausted);

    public static WorkshopAcknowledgementOrder ForReceipt(WorkshopCommandKind kind, WorkshopResponse response,
        WorkshopSimulationPhase predecessor)
    {
        var fault = response.Phase == WorkshopSimulationPhase.Faulted &&
            (response.Result.Outcome == WorkshopCommandOutcome.Faulted ||
             WorkshopCommandResultRules.IsRejectedAuthorityExhaustion(kind, response.Result, response.Read.Revision, predecessor));
        return new(WorkshopCommandResultRules.WritesAuthority(kind, response.Result), fault);
    }

    public void Reserve(CommandSequence sequence, byte[] response, bool observationPending,
        Action<byte[], byte[], bool, bool> send)
    {
        var identity = new byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64LittleEndian(identity, sequence.Value);
        send(response, identity, observationPending, WritesAuthority || EntersFault);
    }
}

public static class WorkshopCommandResultRules
{
    public static bool IsCanonical(WorkshopCommandResult result) => result.Outcome switch
    {
        WorkshopCommandOutcome.Applied or WorkshopCommandOutcome.Superseded => result.Reason == WorkshopRejection.None,
        WorkshopCommandOutcome.Cancelled => result.Reason == WorkshopRejection.Cancelled,
        WorkshopCommandOutcome.Rejected or WorkshopCommandOutcome.Faulted =>
            result.Reason is not (WorkshopRejection.None or WorkshopRejection.Cancelled) && System.Enum.IsDefined(result.Reason),
        _ => false
    };

    public static bool ClassifyPhysicalPublication(WorkshopCommandResult result, WorkshopSimulationPhase phase)
    {
        var reachable = result.Outcome switch
        {
            WorkshopCommandOutcome.Applied => result.Reason == WorkshopRejection.None &&
                phase is WorkshopSimulationPhase.Running or WorkshopSimulationPhase.Completed,
            WorkshopCommandOutcome.Rejected => phase == WorkshopSimulationPhase.Running &&
                result.Reason is WorkshopRejection.Capacity or WorkshopRejection.IdentityExhausted,
            WorkshopCommandOutcome.Faulted => phase == WorkshopSimulationPhase.Faulted &&
                result.Reason is WorkshopRejection.InvalidRead or WorkshopRejection.IdentityExhausted or
                    WorkshopRejection.Capacity or WorkshopRejection.ReliableStalled,
            _ => false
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
            _ => false
        },
        WorkshopRejection.IdentityExhausted => revision.Value == ulong.MaxValue && kind switch
        {
            WorkshopCommandKind.Construct or WorkshopCommandKind.Reset or WorkshopCommandKind.Step => true,
            WorkshopCommandKind.ConfigureCadence => predecessor == WorkshopSimulationPhase.Building,
            _ => false
        },
        _ => false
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
        _ => null
    };

    public static bool MatchesFaultedRead(WorkshopCommand command, WorkshopResponse response, RuntimeSessionId session,
        WorkshopSchedule schedule, WorkshopRead ordered, WorkshopRead witness) =>
        command.Matches(schedule.World.WorldGeneration, ordered.Revision, session, schedule.Revision, schedule.World.Epoch) &&
        (response.Read with { Revision = witness.Revision }).HasSameContent(witness);

    public static bool WritesAuthority(WorkshopCommandKind kind, WorkshopCommandResult result) =>
        result.Outcome == WorkshopCommandOutcome.Applied && kind is WorkshopCommandKind.Save or WorkshopCommandKind.Cancel;
}

/// <summary>The physical publication supplied to the worker transport by the managed producer.</summary>
public readonly record struct WorkshopPhysicalPublication(WorkshopResponse Response, byte[] Read, byte[] Identity,
    byte[] Pose, bool Committed);

/// <summary>Owns the session's physical publications, including the physical result of autonomous completion.</summary>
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
        var capture = response.Read.Capture ?? throw new InvalidOperationException("Physical publication requires its admitted capture.");
        var committed = WorkshopCommandResultRules.ClassifyPhysicalPublication(response.Result, response.Phase);
        var publication = new WorkshopPhysicalPublication(response, _encoder.EncodeResponse(response), codecs.Commands.ReadIdentity(response),
            codecs.Poses.ComposeSlot(capture.Time.Value, response.Read.Bodies), committed);
        _sequence = sequence.Value;
        return publication;
    }

    public async ValueTask CompleteRun(Func<Task> commit, Action<WorkshopPhysicalPublication> publish)
    {
        await executor.Simulation.CompleteRun();
        await commit();
        publish(Encode(new(WorkshopCommandOutcome.Applied, WorkshopRejection.None)));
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

public enum ReadReceiptRejection
{
    /// <summary>Not the 24-byte receipt identity (session, then publication) the worker published with its read.</summary>
    Malformed = 1,
    /// <summary>Another runtime session's receipt, or none.</summary>
    WrongSession,
    /// <summary>A publication this worker has not published.</summary>
    Unpublished,
    /// <summary>A publication an earlier receipt already retired: a duplicate or out-of-order receipt.</summary>
    Retired,
}

/// <summary>A refused physical read receipt. It retires nothing, and the worker reports it as a transport failure.</summary>
public sealed class ReadReceiptRejectedException : Exception
{
    public ReadReceiptRejectedException(ReadReceiptRejection reason, string message) : base(message)
    {
        if (!Enum.IsDefined(reason)) throw new ArgumentOutOfRangeException(nameof(reason), reason, "Undefined read receipt rejection.");
        Reason = reason;
    }

    public ReadReceiptRejection Reason { get; }
}

/// <summary>A published physical read the browser has not yet receipted, and when it was published on the master clock.</summary>
public readonly record struct UnreceiptedRead(PublicationSequence Publication, MasterTimeNanoseconds Published);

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

public interface IReliableReadLedger
{
    bool Idle { get; }
    UnreceiptedRead? Oldest { get; }
    void Publish(PublicationSequence publication, MasterTimeNanoseconds published);
    PublicationSequence Receipt(ReadOnlySpan<byte> receipt);
    bool Stalled(MasterTimeNanoseconds now);
    WorkshopRejection DebtReason(MasterTimeNanoseconds now);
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
    WorkshopCommandResult Admit(WorkshopSimulationPhase phase, bool gpuOperationPending, bool readsReceipted);
    void ValidateCarriage(WorkshopCommandKind kind, WorkshopResponse acknowledgement);
    WorkshopMemoryReply Complete(WorkshopCommandKind kind, WorkshopResponse acknowledgement, bool applicable, Func<WorkshopMemoryMeasurement> captureBrowser);
    IMemoryQueryOwner CreateOwner();
}
