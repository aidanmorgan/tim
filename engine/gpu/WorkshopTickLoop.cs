using System;
using System.Threading.Tasks;

namespace CuriousContraptions.Gpu;

/// <summary>
/// The Simulation run loop (Worker Transport §5): it executes at most <see cref="TicksPerTurn"/> whole ticks per scheduler turn, or
/// ticks for <see cref="TurnNanoseconds"/>, and then yields for controls. Before every tick it gives the page a sign that it works. The
/// worker is no longer the clock master's thread, so the bound protects command and receipt latency, not probe
/// stamping. The yield is an immediate macrotask (no 4 ms timer clamp), so catch-up keeps whole-tick throughput:
/// a worker that can execute a tick faster than its period catches up after a hiccup. A run is never stopped for being
/// slow: beyond a bounded lateness it gives the time up and goes on, slower, with every tick.
/// </summary>
public static class WorkshopTickLoop
{
    public const int TicksPerTurn = 4;
    /// <summary>A turn also ends once it has taken this long, so that Pause, Reset and an edit wait for one slow tick at most.</summary>
    public const long TurnNanoseconds = 8_000_000;

    public static async Task Run(ITickLoopHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        // Tick attempts since the current scheduler turn began (committed or superseded: a superseded attempt costs a
        // whole tick of work too, so a run of supersedes still yields to controls and timers); every wait or yield ends
        // the turn.
        var batch = 0;
        var began = default(MonotonicNanoseconds);
        while (host.Owns)
        {
            if (host.Blocked) { batch = 0; await host.AwaitWork(); continue; }
            host.DropLateTime();
            if (host.AtRunLimit) { await host.CompleteRun(); return; }
            if (host.CaughtUp) { batch = 0; await host.AwaitWork(); continue; }
            if (batch == 0) began = host.Now;
            host.Beat();
            var attempt = await host.Advance();
            switch (attempt)
            {
                case TickAttempt.Stopped: return;
                case TickAttempt.Superseded: break;
                case TickAttempt.Committed: break;
                default: throw new InvalidOperationException($"Unknown tick attempt {attempt}.");
            }
            if (++batch == TicksPerTurn || host.Now.Value - began.Value >= TurnNanoseconds) { batch = 0; await host.YieldTurn(); }
        }
    }
}

internal sealed class WorkshopRunTick : IWorkshopRunTick
{
    private TaskCompletionSource? _active;
    public ulong Owner { get; private set; }
    public ulong TakeOwnership() => Owner = checked(Owner + 1);
    private WorkshopPublicationException? _publicationFailure;

    public async Task DrainForPause(IWorkshopSimulation simulation)
    {
        TakeOwnership();
        if (_active is { } active) await active.Task;
        RequireHealthyPublication();
        while (simulation.HasPendingGpuOperation) await Task.Delay(1);
    }

    public void RequireHealthyPublication()
    {
        if (_publicationFailure is { } error) throw error;
    }

    public async ValueTask<WorkshopCommandResult> Advance(IWorkshopSimulation simulation, Func<WorkshopSchedule?> installed,
        Action<WorkshopCommandResult> publish, Action<WorkshopPublicationException> retire)
    {
        RequireHealthyPublication();
        if (_active is not null || installed() is not { } incumbent)
            throw new InvalidOperationException("Run tick requires its single installed owner.");
        var drained = _active = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var result = await simulation.Advance();
            if (installed() == incumbent && simulation.Phase != WorkshopSimulationPhase.Disposed &&
                result.Outcome is not (WorkshopCommandOutcome.Superseded or WorkshopCommandOutcome.Cancelled))
                Publish(simulation, result, publish, retire);
            return result;
        }
        finally
        {
            _active = null;
            drained.SetResult();
        }
    }

    public void HandleLoopFailure(IWorkshopSimulation simulation, ulong owner, Exception cause,
        Action<WorkshopPublicationException> retire)
    {
        if (_publicationFailure is not null) return;
        if (owner != Owner)
        {
            simulation.Diagnostics.Fault(FaultSite.StaleRunLoop, cause);
            return;
        }
        Retire(simulation, cause, retire);
    }

    private void Publish(IWorkshopSimulation simulation, WorkshopCommandResult result,
        Action<WorkshopCommandResult> publish, Action<WorkshopPublicationException> retire)
    {
        try { publish(result); }
        catch (Exception error)
        {
            // Its installed projection still owns the physical publication after a Pause takes the scheduler turn.
            Retire(simulation, error, retire);
            throw;
        }
    }

    private void Retire(IWorkshopSimulation simulation, Exception cause, Action<WorkshopPublicationException> retire)
    {
        var failure = _publicationFailure = new(cause);
        TakeOwnership();
        simulation.StopForTransport();
        simulation.Diagnostics.Fault(FaultSite.RunLoop, cause);
        retire(failure);
    }
}
