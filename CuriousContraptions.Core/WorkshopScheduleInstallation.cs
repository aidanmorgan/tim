using System.Buffers.Binary;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Runtime;

/// <summary>Owns the worker's one-way schedule installation. Prepare, Commit and Abort are sent to every consumer and the physical
/// commit never waits for one: nothing flows from a presentation consumer back to the simulation (transport §7).</summary>
internal sealed class WorkshopScheduleInstallation(Func<MonotonicNanoseconds> now,
    Action<byte[], WorkshopRuntimeRole> send) : IWorkshopScheduleInstallation
{
    private static readonly WorkshopRuntimeRole[] Recipients = [WorkshopRuntimeRole.Browser, WorkshopRuntimeRole.Animation];
    private readonly List<WorkshopRuntimeRole> _prepared = new(Recipients.Length);
    private WorkshopResponse? _endpoint;
    private CommandSequence _owner;
    private ICompiledScene? _scene;
    private ScheduleTransition _transition;

    public WorkshopSchedule? Installed { get; private set; }
    private WorkshopRunClock? _run;
    public bool Pending => _endpoint is not null;
    private WorkshopCadenceSettings Settings => (Installed ?? throw new InvalidOperationException("Missing physical schedule.")).Settings;

    public bool CaughtUp(SimulationTick committed) =>
        _run is not { } run || committed.Value >= run.DueTick(Settings, now()).Value;

    public void DropLateTime(SimulationTick committed) =>
        _run = _run?.WithoutLateTime(Settings, committed, now());

    public void Prepare(CommandSequence owner, WorkshopResponse endpoint, ICompiledScene scene, ScheduleTransition transition)
    {
        if (owner.Value == 0 || Pending) throw new InvalidOperationException("A schedule candidate is already owned.");
        var encoded = WorkshopWireFlatBuffers.EncodeResponse(endpoint);
        _endpoint = endpoint; _owner = owner; _scene = scene; _transition = transition;
        foreach (var recipient in Recipients) SendPrepare(recipient, endpoint, scene.Settings, encoded);
    }

    public void Commit(WorkshopGpuProfile profile, IWorkshopTrace? trace, Func<byte[]> sample)
    {
        if (_endpoint is not { } endpoint || _scene is not { } scene) throw new InvalidOperationException("Physical commit lacks its prepared candidate.");
        WorkshopSchedule schedule;
        try { schedule = BuildSchedule(endpoint, scene.Settings); }
        catch
        {
            // No Commit was sent: each consumer still holds this Prepare, so it is aborted rather than left live.
            Retire();
            throw;
        }
        try
        {
            Installed = schedule;
            _run = schedule.World.Playback == WorldPlayback.Running ? new(schedule.World.AnchorTick, now()) : null;
            foreach (var recipient in Recipients)
            {
                var bytes = new byte[WorkshopScheduleWire.HeaderBytes + WorkshopScheduleWire.ScheduleBytes];
                WorkshopScheduleWire.WriteCommit(Header(ScheduleControlKind.Commit, recipient), schedule, bytes);
                send(bytes, recipient);
            }
            CaptureTrace(trace, endpoint, scene, schedule, profile, sample);
        }
        finally { Clear(); }
    }

    private static WorkshopSchedule BuildSchedule(WorkshopResponse endpoint, WorkshopCadenceSettings settings)
    {
        var playback = endpoint.Phase switch
        {
            WorkshopSimulationPhase.Building => WorldPlayback.Building,
            WorkshopSimulationPhase.Running => WorldPlayback.Running,
            WorkshopSimulationPhase.Paused => WorldPlayback.Paused,
            WorkshopSimulationPhase.Completed => WorldPlayback.Completed,
            WorkshopSimulationPhase.Uninitialized or WorkshopSimulationPhase.Initializing or WorkshopSimulationPhase.Admitting or
                WorkshopSimulationPhase.Starting or WorkshopSimulationPhase.Resetting or WorkshopSimulationPhase.Faulted or
                WorkshopSimulationPhase.Disposed or _ => throw new ArgumentException($"Unsupported installed phase {endpoint.Phase}.")
        };
        var schedule = new WorkshopSchedule(settings, endpoint.Cadence,
            new(endpoint.Read.Epoch, endpoint.Projection, endpoint.Read.Tick, playback));
        schedule.Validate();
        return schedule;
    }

    private void CaptureTrace(IWorkshopTrace? trace, WorkshopResponse endpoint, ICompiledScene scene, WorkshopSchedule schedule,
        WorkshopGpuProfile profile, Func<byte[]> sample)
    {
        if (trace is null) return;
        if (_transition == ScheduleTransition.Run)
            trace.Begin(endpoint.Session, scene, endpoint.Read.Epoch, schedule.World.Epoch, profile);
#if PLAYTEST
        if (_transition is ScheduleTransition.Run or ScheduleTransition.Step) trace.Append(sample());
#endif
        if (endpoint.Phase == WorkshopSimulationPhase.Completed)
            trace.FinishCapture(TraceEnd.Complete);
    }

    private ScheduleControlHeader Header(ScheduleControlKind kind, WorkshopRuntimeRole recipient)
    {
        var endpoint = _endpoint!.Value;
        return new(kind, endpoint.Session, endpoint.Cadence,endpoint.Projection,
            WorkshopRuntimeRole.Simulation, recipient);
    }

    private void SendPrepare(WorkshopRuntimeRole recipient, WorkshopResponse endpoint, WorkshopCadenceSettings settings, byte[] encoded)
    {
        var payload = WorkshopScheduleWire.PrepareBytes(encoded.Length);
        var bytes = new byte[WorkshopScheduleWire.HeaderBytes + payload];
        WorkshopScheduleWire.WriteHeader(Header(ScheduleControlKind.Prepare, recipient), bytes.AsSpan(0, WorkshopScheduleWire.HeaderBytes), payload);
        var data = bytes.AsSpan(WorkshopScheduleWire.HeaderBytes);
        WorkshopCadenceWire.Write(settings, data[..32]);
        BinaryPrimitives.WriteUInt64LittleEndian(data[32..], Installed?.Revision.Value ?? 0);
        BinaryPrimitives.WriteUInt64LittleEndian(data[40..], Installed?.World.Epoch.Value ?? 0);
        BinaryPrimitives.WriteUInt32LittleEndian(data[48..], (uint)_transition);
        BinaryPrimitives.WriteUInt64LittleEndian(data[56..], endpoint.Read.Epoch.Value);
        BinaryPrimitives.WriteUInt64LittleEndian(data[64..], endpoint.Read.Tick.Value);
        BinaryPrimitives.WriteUInt64LittleEndian(data[72..], endpoint.Publication.Value);
        encoded.CopyTo(data[WorkshopScheduleWire.PrepareFieldBytes..]);
        send(bytes, recipient);
        _prepared.Add(recipient);
    }

    public void Abort(CommandSequence owner)
    {
        if (_owner == owner) Retire();
    }

    /// <summary>Aborts an uncommitted candidate at each consumer its Prepare reached. A committed installation is never retired.</summary>
    public void Retire()
    {
        if (!Pending) return;
        try { AbortRecipients(); }
        finally { Clear(); }
    }

    private void AbortRecipients()
    {
        try { AbortIfPrepared(WorkshopRuntimeRole.Browser); }
        catch (Exception browserFailure)
        {
            try { AbortIfPrepared(WorkshopRuntimeRole.Animation); }
            catch (Exception animationFailure) { throw new AggregateException(browserFailure, animationFailure); }
            throw;
        }
        AbortIfPrepared(WorkshopRuntimeRole.Animation);
    }

    private void AbortIfPrepared(WorkshopRuntimeRole recipient)
    {
        if (!_prepared.Contains(recipient)) return;
        var bytes = new byte[WorkshopScheduleWire.HeaderBytes + WorkshopScheduleWire.AbortBytes];
        WorkshopScheduleWire.WriteHeader(Header(ScheduleControlKind.Abort, recipient), bytes.AsSpan(0, WorkshopScheduleWire.HeaderBytes));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(WorkshopScheduleWire.HeaderBytes), (uint)WorkshopRejection.Transport);
        send(bytes, recipient);
    }

    private void Clear()
    {
        _endpoint = null; _owner = default; _scene = null; _prepared.Clear();
    }
}
