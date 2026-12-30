using System;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace CuriousContraptions.Gpu;

public enum FaultSite
{
    None = 0, Initialize = 1, Construct, Advance, Reset, Startup, LateDispose, RunLoop, StaleRunLoop, Presentation,
    Disposal, TraceFlush, Installation, UiHandler, WorkerEnvelope, Transport
}
/// <summary>Why the browser observation port refused a query, a cursor or a read; workshop-observation.ts reads it.</summary>
[CuriousContraptions.Abstractions.MirroredToTypeScript]
public enum WorkshopObservationRefusal { None, Retired, ForeignSession, UnknownQuery, NotCommitted, ClosedCursor, InvalidCursor }
/// <summary>The kind of committed-state query workshop-observation.ts asks the observation port for.</summary>
[CuriousContraptions.Abstractions.MirroredToTypeScript]
public enum WorkshopObservationQuery { Committed }
/// <summary>The category of one observed diagnostic record; workshop-observation.ts narrows each record by it.</summary>
[CuriousContraptions.Abstractions.MirroredToTypeScript]
public enum WorkshopDiagnosticCategory { Fault, Rejection, AfterRetirement, AnimationControlDeferred, TickFailed, Capture }
/// <summary>The browser client's transport state, which workshop-client.ts reports through its <c>status</c> export and the
/// managed caller reads back.</summary>
[CuriousContraptions.Abstractions.MirroredToTypeScript]
public enum WorkshopTransportState { Ready, Backpressure, TimedOut, Indeterminate, RecoveryBlocked }
public enum WorkshopFaultKind { Fault, Rejection, AfterRetirement }
public enum WorkshopCaptureKind { Pose, Timing }
public enum WorkshopCaptureStage { Begin, Chunk, End }
public enum TraceEnd { Complete = 0, Reset = 1, Disposed = 2, Fault = 4, InvalidRecord = 5, Overflow = 6 }
public enum TraceTimingStatus { Complete, Incomplete }

public abstract record WorkshopDiagnostic
{
    public abstract WorkshopDiagnosticCategory Category { get; }
    private protected WorkshopDiagnostic() { }
}
public sealed record WorkshopFaultDiagnostic(WorkshopFaultKind Kind, FaultSite Site, string ExceptionType, string Detail) : WorkshopDiagnostic
{
    public override WorkshopDiagnosticCategory Category => Kind switch
    {
        WorkshopFaultKind.Fault => WorkshopDiagnosticCategory.Fault,
        WorkshopFaultKind.Rejection => WorkshopDiagnosticCategory.Rejection,
        WorkshopFaultKind.AfterRetirement => WorkshopDiagnosticCategory.AfterRetirement,
        _ => throw new InvalidOperationException("Undefined fault kind.")
    };
}
public sealed record AnimationDeferralDiagnostic(AnimationDeferralCause Cause, ulong Count) : WorkshopDiagnostic
{ public override WorkshopDiagnosticCategory Category => WorkshopDiagnosticCategory.AnimationControlDeferred; }
public sealed record WorkshopTickFailureDiagnostic(WorkshopCommandResult Result, WorkshopRejection Fault) : WorkshopDiagnostic
{ public override WorkshopDiagnosticCategory Category => WorkshopDiagnosticCategory.TickFailed; }
public readonly record struct WorkshopTraceSample(SimulationEpoch Epoch, SimulationTick Tick,
    PhysicsBodyReadSet Bodies, PhysicsCaptureRead Captures);
public sealed record WorkshopCaptureDiagnostic(WorkshopCaptureKind Kind, WorkshopCaptureStage Stage, RuntimeSessionId Session,
    ulong Identity, SimulationEpoch Epoch, WorkshopGpuProfile Profile, TraceEnd End, TraceTimingStatus Status,
    int ExpectedCount, int Count, int Chunk, int Chunks, int First,
    CompiledSceneId? Scene, ImmutableArray<WorkshopTraceSample> Samples, ImmutableArray<double> Milliseconds) : WorkshopDiagnostic
{ public override WorkshopDiagnosticCategory Category => WorkshopDiagnosticCategory.Capture; }
public readonly record struct WorkshopDiagnosticReceipt(WorkshopObservationOrdinal Ordinal, WorkshopDiagnostic Record);

public interface IWorkshopDiagnostics
{
    string? Incomplete { get; }
    event Action<string>? BecameIncomplete;
    void MarkIncomplete(string detail);
    void Publish(WorkshopDiagnostic record, RuntimeSessionId session, WorkshopRuntimeRole role, Action<byte[]> publish);
    /// <summary>The scene of a Run whose whole capture had to go for a newer one.</summary>
    event Action<CompiledSceneId>? CaptureDropped;
    /// <summary>The records still kept, oldest first.</summary>
    WorkshopDiagnostic[] Snapshot();
    /// <summary>The ordinal of the last record, which counts every record of the session, kept or not.</summary>
    WorkshopObservationOrdinal Newest { get; }
    /// <summary>The records still kept after that one, oldest first.</summary>
    WorkshopDiagnosticReceipt[] Since(WorkshopObservationOrdinal after);
    void Record(WorkshopDiagnostic record);
    void Capture(Func<WorkshopDiagnostic> capture);
    void Fault(FaultSite site, Exception exception);
    void AfterRetirement(FaultSite site, Exception exception);
    void Rejection(Exception exception);
}

public readonly record struct WorkshopObservationBatch(RuntimeSessionId Session, WorkshopRuntimeRole Role,
    ImmutableArray<WorkshopDiagnostic> Records, string? Incomplete = null);
