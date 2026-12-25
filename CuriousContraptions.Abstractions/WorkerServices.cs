using System;
using System.Threading.Tasks;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>What one attempt to advance the committed world produced.</summary>
public enum TickAttempt { Committed, Superseded, Stopped }

/// <summary>The Simulation worker's side effects the run loop schedules; the worker supplies them, tests fake them.</summary>
public interface ITickLoopHost
{
    /// <summary>This loop still owns a Running world.</summary>
    bool Owns { get; }
    /// <summary>A command, GPU operation or installation owns the world; ticks wait for it.</summary>
    bool Blocked { get; }
    /// <summary>Gives up the lateness that the run cannot be expected to make good.</summary>
    void DropLateTime();
    bool AtRunLimit { get; }
    /// <summary>The committed tick has reached the tick that is due now.</summary>
    bool CaughtUp { get; }
    MonotonicNanoseconds Now { get; }
    /// <summary>Tells the page that this loop is alive, before each tick, however long that tick will take.</summary>
    void Beat();
    ValueTask<TickAttempt> Advance();
    ValueTask CompleteRun();
    /// <summary>Ends this scheduler turn so controls and queued messages run, then resumes without a timer clamp.</summary>
    ValueTask YieldTurn();
    /// <summary>Waits for work (a due tick or a released block) on the ordinary wake-up timer.</summary>
    ValueTask AwaitWork();
}

public sealed class WorkshopPublicationException(Exception cause)
    : Exception("The incumbent physical publication failed after the tick settled.", cause);

public interface IWorkshopRunTick
{
    ulong Owner { get; }
    ulong TakeOwnership();
    Task DrainForPause(IWorkshopSimulation simulation);
    void RequireHealthyPublication();
    void HandleLoopFailure(IWorkshopSimulation simulation, ulong owner, Exception cause, Action<WorkshopPublicationException> retire);
    ValueTask<WorkshopCommandResult> Advance(IWorkshopSimulation simulation, Func<WorkshopSchedule?> installed,
        Action<WorkshopCommandResult> publish, Action<WorkshopPublicationException> retire);
}

public interface IWorkshopWorkerDevice : IWorkshopGpuDevice
{
    Task Prepare();
    byte[] DrainEvents();
#if PLAYTEST
    byte[] DiagnosticCommitted { get; }
#endif
}

public interface IWorkshopTrace
{
    IWorkshopDiagnostics Diagnostics { get; }
    void Begin(RuntimeSessionId session, ICompiledScene construction, SimulationEpoch epoch, ProjectionEpoch projection, WorkshopGpuProfile profile);
#if PLAYTEST
    void Append(byte[] record);
#endif
    void RecordTickDuration(SimulationTick tick, double milliseconds);
    void FinishCapture(TraceEnd reason);
    bool CanFlush(WorkshopSimulationPhase phase);
    void Flush(WorkshopSimulationPhase phase);
}
