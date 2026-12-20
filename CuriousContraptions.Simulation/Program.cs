using System.Runtime.Intrinsics;

using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using CuriousContraptions.Gpu;

[assembly: SupportedOSPlatform("browser")]

namespace CuriousContraptions.Simulation;

public static partial class Program
{
    private static ICoreServices? _core;
    private static ICoreServices Core => _core ?? throw new InvalidOperationException("Core provider is not installed.");
    private static IWorkshopDiagnostics? _diagnostics;
    private static IWorkshopDiagnostics Diagnostics => _diagnostics ?? throw new InvalidOperationException("Worker diagnostics are not installed.");
    private static IWorkshopWorkerDevice? _device;
    private static IWorkshopWorkerDevice Device => _device ?? throw new InvalidOperationException("Worker document has not bootstrapped.");
    private static WorkshopClockPeer? _peer;
    private static IWorkshopSimulation Simulation => Executor.Simulation;
    private static WorkshopClockPeer Peer => _peer ?? throw new InvalidOperationException("Worker clock has not bootstrapped.");
    // The worker's own reliable-read accounting (Story 9A.3): every publication, and every browser receipt matched against it.
    private static IReliableReadLedger? _reads;
    private static IReliableReadLedger Reads => _reads ?? throw new InvalidOperationException("Worker session has not bootstrapped.");
    private static IWorkshopCommandExecutor? _executor;
    private static IWorkshopCommandExecutor Executor => _executor ?? throw new InvalidOperationException("Worker has not bootstrapped.");
    private static IWorkshopCommandRouter? _commands;
    private static IWorkshopCommandRouter Commands => _commands ?? throw new InvalidOperationException("Worker commands are not installed.");
    private static WorkshopPhysicalPublisher? _publisher;
    private static WorkshopPhysicalPublisher Publisher => _publisher ?? throw new InvalidOperationException("Worker publisher is not installed.");
    private static IWorkshopTrace? _trace;
    private static IWorkshopTrace Trace => _trace ?? throw new InvalidOperationException("Worker trace is not installed.");
    [JSImport("observation", "workshopGpu")]
    private static partial void PublishObservation(byte[] bytes);
    private static void PublishDiagnostic(WorkshopDiagnostic record)
    {
        // Pre-session faults stay in the host journal; they never become a future session's events.
        if (_peer is { } peer)
            Diagnostics.Publish(record, peer.Session, WorkshopRuntimeRole.Simulation, PublishObservation);
    }
    [JSExport]
    public static void ReportObservationFailure(string detail) =>
        Diagnostics.Fault(FaultSite.TraceFlush, new InvalidOperationException(detail));

    public static void Main() { }

    [JSExport]
    public static void InitializeHost()
    {
        if (_core is not null) throw new InvalidOperationException("Worker host is already initialized.");
        var core = RuntimeProviders.Core();
        var diagnostics = core.CreateDiagnostics(PublishDiagnostic);
        _core = core; _diagnostics = diagnostics;
    }

    [JSImport("now", "workshopGpu")]
    internal static partial double NativeMilliseconds();

    private sealed class CaptureClock : IWorkshopCaptureClock
    {
        public ClockGeneration Generation => Peer.Generation;
        public WorkshopClockStamp Capture() => new(WorkshopClockDomain.SimulationMonotonic, Generation,
            Core.Clocks.FromMilliseconds(NativeMilliseconds()), Peer.Uncertainty);
    }

    [JSExport]
    public static byte[] Bootstrap(byte[] bytes)
    {
        if (_peer is not null) throw new InvalidOperationException("Worker session is already installed.");
        if (bytes.Length != 16) throw new ArgumentException("Unsupported session bootstrap.");
        var core = Core;
        var session = core.Codecs.Sessions.Read(bytes);
        var origin = core.Clocks.FromMilliseconds(NativeMilliseconds());
        var peer = new WorkshopClockPeer(session, new(1), origin, new(1), new(100_000), WorkshopRuntimeRole.Browser);
        var encoded = core.Codecs.Clocks.EncodePeer(peer);
        var diagnostics = Diagnostics;
        var reads = core.CreateReadLedger(session);
        var trace = core.CreateTrace(diagnostics);
        _scheduleInstallation = core.Scheduling.CreateInstallation(origin, MasterNow,
            (bytes, role) => SendScheduleControl(bytes, (int)role));
        var turns = core.CreateTurnRegistry();
        var derivation = core.Clocks.CreateDerivation(diagnostics);
        var device = core.CreateWorkerDevice(new WorkerEventPublication(), new(session.Low, session.High));
        var executor = core.CreateCommandExecutor(device, new CommandHost(), diagnostics);
        var commands = core.CreateCommandRouter(executor.Execute);
        _reads = reads; _trace = trace; _turns = turns;
        _publisher = new(executor, core.Codecs);
        _clockDerivation = derivation; _device = device; _executor = executor;
        _commands = commands; _peer = peer;
        return encoded;
    }

    [JSExport]
    public static async Task PrepareGpu()
    {
        await Device.Prepare();
    }

    /// <summary>Publishes one committed read with its 24-byte receipt identity and its composed pose-ring slot: the worker copies
    /// the slot into the ring verbatim and the browser echoes the identity, so no script parses the read.</summary>
    [JSImport("publish", "workshopGpu")]
    private static partial void Publish(byte[] read, byte[] readIdentity, byte[] poseSlot, bool observationPending, bool committed);
    [JSImport("prepareEvents", "workshopGpu")] private static partial int PrepareEvents(byte[] batch);
    [JSImport("commitEvents", "workshopGpu")] private static partial void CommitEvents();
    [JSImport("discardEvents", "workshopGpu")] private static partial void DiscardEvents();
    [JSImport("publishEvents", "workshopGpu")] private static partial void PublishEvents();
    [JSImport("disposeEvents", "workshopGpu")] private static partial void DisposeEvents();

    private sealed class WorkerEventPublication : CuriousContraptions.Abstractions.IEventRingPublication
    {
        public CuriousContraptions.Abstractions.EventPublicationPreparation Prepare(byte[] batch)
        {
            var result = (CuriousContraptions.Abstractions.EventPublicationPreparation)PrepareEvents(batch);
            if (!Enum.IsDefined(result)) throw new ArgumentException("Undefined event preparation result.");
            return result;
        }
        public void Commit() => CommitEvents();
        public void Discard() => DiscardEvents();
        public void Publish() => PublishEvents();
        public void Dispose() => DisposeEvents();
    }

    /// <summary>Reserves one terminal reply's ordered egress before execution can resume another command.</summary>
    [JSImport("reserveAcknowledgement", "workshopGpu")]
    private static partial void ReserveAcknowledgement(byte[] response, byte[] sequence, bool observationPending, bool requiresEarlierRead);
    [JSImport("retire", "workshopGpu")]
    private static partial void Retire(string detail);

    [JSExport]
    public static int CaptureMode() => (int)WorkshopBuild.CaptureMode;

    // Called only after the existing read/command transport admission barrier.
    [JSExport]
    public static void FlushObservation() => Trace.Flush(Simulation.Phase);
    private static double ObservationMilliseconds()
    {
        try { return NativeMilliseconds(); }
        catch (JSException) { return double.NaN; } // Incomplete observation never replaces the physical result.
    }

    private static void RecordObservedTickDuration(SimulationTick tick, double started) =>
        Trace.RecordTickDuration(tick, ObservationMilliseconds() - started);

    /// <summary>Matches the browser's receipt of a posted read (its 24-byte identity, echoed unread) and retires every read up to it.
    /// A mismatch throws its typed <see cref="ReadReceiptRejectedException"/>; the worker reports it as a transport failure.</summary>
    [JSExport]
    public static void AcknowledgeRead(byte[] receipt) => Reads.Receipt(receipt);

    /// <summary>Refuses an envelope no handler owns, naming its keys, and records it in this worker's fault log; returns the
    /// rejection the worker reports to the browser.</summary>
    [JSExport]
    public static string RejectUnknownEnvelope(string[] keys) =>
        RejectEnvelope(new(WorkerEnvelopeRejection.UnknownEnvelope, keys));

    [JSExport]
    public static string RejectSaturatedCommand() => RejectEnvelope(new(WorkerEnvelopeRejection.CommandTransportSaturated, []));

    private static string RejectEnvelope(WorkerEnvelopeRejectedException rejection)
    {
        Diagnostics.Fault(FaultSite.WorkerEnvelope, rejection);
        return rejection.Message;
    }


    [JSExport]
    [return: JSMarshalAs<JSType.Promise<JSType.String>>]
    public static Task<string> Dispatch(byte[] bytes) => Commands.Dispatch(bytes).AwaitOriginalReservation();


    private static IWorkshopRunTick? _runTick;
    private static IWorkshopRunTick RunTick => _runTick ??= Core.CreateRunTick();

    private sealed class CommandHost : IWorkshopCommandHost
    {
        public RuntimeSessionId Session => Peer.Session;
        public WorkshopSchedule? Schedule => _schedule;
        public ClockGeneration Generation => Peer.Generation;
        public bool InstallationPending => ScheduleInstallation.Pending;
        public bool ReadsIdle => Reads.Idle;
        public IWorkshopCaptureClock Clock { get; } = new CaptureClock();
        public IWorkshopInstallation Installation { get; } = new Installation();
        public WorkshopMemoryMeasurement CaptureMemory() => Core.Memory.Capture();

        public void ReserveAcknowledgement(CommandSequence sequence, WorkshopSimulationPhase phase, byte[] response, WorkshopAcknowledgementOrder order)
        {
            RunTick.RequireHealthyPublication();
            _ = Device.DrainEvents();
            order.Reserve(sequence, response, Trace.CanFlush(phase), Program.ReserveAcknowledgement);
        }

        public async ValueTask Before(WorkshopCommandKind kind, IWorkshopSimulation? simulation)
        {
            RunTick.RequireHealthyPublication();
            _commandTransition = WorkshopSchedule.TransitionFor(kind);
            if (kind == WorkshopCommandKind.Pause) await RunTick.DrainForPause(Simulation);
            if (kind == WorkshopCommandKind.Reset) Trace.FinishCapture(TraceEnd.Reset);
            if (kind == WorkshopCommandKind.Dispose)
            {
                Trace.FinishCapture(TraceEnd.Disposed);
                RunTick.TakeOwnership();
            }
            if (kind is WorkshopCommandKind.Construct or WorkshopCommandKind.Run or WorkshopCommandKind.Reset)
                GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        }

        public ValueTask After(WorkshopCommandKind kind, WorkshopCommandResult result, IWorkshopSimulation simulation)
        {
            if (kind == WorkshopCommandKind.Pause && result.Outcome != WorkshopCommandOutcome.Applied &&
                simulation.Phase == WorkshopSimulationPhase.Running) _ = RunLoop(RunTick.TakeOwnership());
            if (kind == WorkshopCommandKind.Reset && result.Outcome == WorkshopCommandOutcome.Applied) RunTick.TakeOwnership();
            if (result.Outcome != WorkshopCommandOutcome.Applied || !ScheduleInstallation.Pending) return ValueTask.CompletedTask;
            CommitInstallation();
            if (kind is WorkshopCommandKind.Run or WorkshopCommandKind.Resume) _ = RunLoop(RunTick.TakeOwnership());
            return ValueTask.CompletedTask;
        }
    }

    private static async Task RunLoop(ulong owner)
    {
        try { await RunTicks(owner); }
        catch (Exception error) { RunTick.HandleLoopFailure(Simulation, owner, error, RetireRunTransport); }
    }

    private static void RetireRunTransport(WorkshopPublicationException failure)
    {
        Trace.FinishCapture(TraceEnd.Fault);
        Retire(failure.Message + " " + failure.InnerException!.Message);
    }

    private static Task RunTicks(ulong owner) => Core.RunTicks(new RunLoopHost(owner));

    // One-hop scheduler turns (Story 9.4b). A Task completed from a JS promise resumes its .NET continuation through a
    // second runtime macrotask (the background-job timer), so every yield cost two turns of any competing work (measured
    // under the 20 ms injection: evidence-9-4b/tick-loop). The worker instead calls ResumeTurn from the MessageChannel or
    // timer task itself, and the awaiting loop continues inline in that same task.
    private static IWorkshopTurnRegistry? _turns;
    private static IWorkshopTurnRegistry Turns => _turns ?? throw new InvalidOperationException("Worker turns are not installed.");

    [JSImport("scheduleTurn", "workshopGpu")] private static partial void ScheduleTurn(int turn, int waitMilliseconds);

    /// <summary>Ends this scheduler turn: a wait of 0 resumes on the next macrotask with no timer clamp; a positive wait
    /// resumes on the ordinary timer.</summary>
    private static Task NextTurn(int waitMilliseconds)
    {
        var (turn, resumed) = Turns.Begin();
        ScheduleTurn(turn, waitMilliseconds);
        return resumed;
    }

    [JSExport]
    public static void ResumeTurn(int turn) => Turns.ResumeTurn(turn);

    /// <summary>The worker's side of the run loop (WorkshopTickLoop owns the scheduling and its per-turn bound).</summary>
    private sealed class RunLoopHost(ulong owner) : ITickLoopHost
    {
        private static WorkshopSchedule Schedule => _schedule ?? throw new InvalidOperationException("Missing physical schedule.");
        public bool Owns => owner == RunTick.Owner && Simulation.Phase == WorkshopSimulationPhase.Running;
        public bool Blocked => Simulation.HasPendingGpuOperation || ScheduleInstallation.Pending || Executor.Pending is not null;
        public bool DebtExceeded
        {
            get
            {
                var now = MasterNow();
                return Reads.Stalled(now) || Core.Scheduling.ExceedsPhysicalDebt(Schedule, Simulation.Committed.Tick, now);
            }
        }
        public bool AtRunLimit => Simulation.Committed.Tick.Value == Simulation.Profile.RunTickLimit;
        public bool CaughtUp => Simulation.Committed.Tick.Value >= Core.Scheduling.DueTick(Schedule.World, Schedule.Settings, MasterNow()).Value;

        public ValueTask StopForDebt()
        {
            var now = MasterNow();
            var reason = Reads.DebtReason(now);
            var oldest = Reads.Oldest;
            var age = oldest is { } read ? (now.Value - read.Published.Value) / 1_000_000 : 0;
            Diagnostics.Capture(() => new WorkshopDebtDiagnostic(Simulation.Committed.Tick, reason,
                oldest?.Publication ?? default, age));
            Simulation.StopSimulation(reason);
            Trace.FinishCapture(TraceEnd.Fault);
            EmitRead(new(WorkshopCommandOutcome.Faulted, Simulation.Fault));
            return ValueTask.CompletedTask;
        }

        public ValueTask CompleteRun() => Publisher.CompleteRun(CommitInstallation, PublishRead);

        public async ValueTask<TickAttempt> Advance()
        {
            var tickStarted = ObservationMilliseconds();
            var result = await RunTick.Advance(Simulation, () => _schedule, PublishTick, RetireRunTransport);
            if (owner != RunTick.Owner) return TickAttempt.Stopped;
            if (result.Outcome is WorkshopCommandOutcome.Superseded or WorkshopCommandOutcome.Cancelled) return TickAttempt.Superseded;
            if (result.Outcome != WorkshopCommandOutcome.Applied) return TickAttempt.Stopped;
            RecordObservedTickDuration(Simulation.Committed.Tick, tickStarted);
            return TickAttempt.Committed;
        }

        private static void PublishTick(WorkshopCommandResult result)
        {
#if PLAYTEST
            if (result.Outcome == WorkshopCommandOutcome.Applied) Trace.Append(Device.DiagnosticCommitted);
#endif
            if (result.Outcome != WorkshopCommandOutcome.Applied)
            {
                Diagnostics.Capture(() => new WorkshopTickFailureDiagnostic(result, Simulation.Fault));
                Trace.FinishCapture(TraceEnd.Fault);
            }
            EmitRead(result);
        }

        public async ValueTask YieldTurn() => await NextTurn(0);
        public async ValueTask AwaitWork() => await NextTurn(1);
    }

    private static void EmitRead(WorkshopCommandResult result) => PublishRead(Publisher.Encode(result));

    /// <summary>Publishes the event ring before the coalescible physical read.</summary>
    private static void PublishRead(WorkshopPhysicalPublication publication)
    {
        Reads.Publish(publication.Response.Publication, MasterNow());
        // Preserve transfers before the browser coalesces ordinary reads.
        Diagnostics.RetainTransfer(publication.Response);
        _ = Device.DrainEvents();
        Publish(publication.Read, publication.Identity, publication.Pose, Trace.CanFlush(Simulation.Phase), publication.Committed);
    }
}
