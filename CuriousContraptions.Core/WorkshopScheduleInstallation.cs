using System.Buffers.Binary;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Runtime;

/// <summary>Owns the worker's reliable schedule installation and exact recipient receipts.</summary>
internal sealed class WorkshopScheduleInstallation(MonotonicNanoseconds origin,
    Func<MasterTimeNanoseconds> now, Action<byte[], WorkshopRuntimeRole> send) : IWorkshopScheduleInstallation
{
    private static readonly WorkshopRuntimeRole[] Recipients = [WorkshopRuntimeRole.Browser, WorkshopRuntimeRole.Animation];
    private WorkshopResponse? _endpoint;
    [Flags]
    private enum ReceiptSlot
    {
        None = 0, BrowserPrepared = 1, AnimationPrepared = 2,
        BrowserApplied = 4, AnimationApplied = 8, BrowserPresented = 16
    }
    private sealed class Retirement(ScheduleControlHeader identity, ReceiptSlot owed)
    {
        public ScheduleControlHeader Identity { get; } = identity;
        public ReceiptSlot Owed { get; set; } = owed;
        public TaskCompletionSource Drained { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    private Retirement? _retirement;
    private ReceiptSlot _issued, _owed;
    private CommandSequence _owner;
    private ScheduleTransition _transition;
    private bool _committed;
    private ScheduleControlKind _awaiting;
    private TaskCompletionSource? _receipts, _presented;
    private MasterTimeNanoseconds _browserApplied, _animationApplied;

    public WorkshopSchedule? Installed { get; private set; }
    public bool Pending => _endpoint is not null;

    public async ValueTask Prepare(CommandSequence owner, WorkshopResponse endpoint, ScheduleTransition transition)
    {
        if (owner.Value == 0 || Pending) throw new InvalidOperationException("A schedule candidate is already owned.");
        var retired = _retirement;
        if (retired is not null && transition != ScheduleTransition.Completed)
            throw new WorkshopInstallationException(WorkshopRejection.Capacity);
        var encoded = WorkshopWireFlatBuffers.EncodeResponse(endpoint);
        _endpoint = endpoint; _owner = owner; _transition = transition;
        _committed = false;
        var prepared = Begin(ScheduleControlKind.Prepared);
        if (retired is not null)
        {
            var ready = await Task.WhenAny(prepared, retired.Drained.Task).WaitAsync(ReceiptLimit);
            await ready;
            RequireOwner(endpoint);
        }
        foreach (var recipient in Recipients) SendPrepare(recipient, endpoint, encoded);
        await Require(prepared);
    }

    public async Task Commit(WorkshopGpuProfile profile, IWorkshopTrace? trace, Func<byte[]> sample,
        Action<WorkshopResponse> install)
    {
        ArgumentNullException.ThrowIfNull(install);
        if (_endpoint is not { } endpoint || _awaiting != ScheduleControlKind.Prepared ||
            _receipts?.Task.IsCompletedSuccessfully != true || _committed)
            throw new InvalidOperationException("Physical commit lacks both prepared recipients.");
        _committed = true;
        install(endpoint);
        var schedule = BuildSchedule(endpoint);
        Installed = schedule;
        var applied = Begin(ScheduleControlKind.Applied);
        var presented = WorkshopSchedule.RequiresPresentation(_transition)
            ? _presented = new(TaskCreationOptions.RunContinuationsAsynchronously) : null;
        foreach (var recipient in Recipients)
        {
            var bytes = new byte[WorkshopScheduleWire.HeaderBytes + WorkshopScheduleWire.ScheduleBytes];
            WorkshopScheduleWire.WriteCommit(Header(ScheduleControlKind.Commit, recipient), schedule, bytes);
            Issue(bytes, recipient, Slot(ScheduleControlKind.Applied, recipient));
        }
        await Require(applied);
        RequireOwner(endpoint);
        if (presented is not null) await Require(presented.Task);
        RequireOwner(endpoint);
        CaptureTrace(trace, endpoint, schedule, profile, sample);
        Clear();
    }

    private WorkshopSchedule BuildSchedule(WorkshopResponse endpoint)
    {
        var installed = now();
        var playback = endpoint.Phase switch
        {
            WorkshopSimulationPhase.Building => WorldPlayback.Building,
            WorkshopSimulationPhase.Running => WorldPlayback.Running,
            WorkshopSimulationPhase.Paused => WorldPlayback.Paused,
            WorkshopSimulationPhase.Completed => WorldPlayback.Completed,
            _ => throw new ArgumentException("Unsupported installed phase.")
        };
        return WorkshopScheduleRules.Create(endpoint.Scene!.Settings, endpoint.Cadence, endpoint.MasterGeneration, origin,
            installed, _animationApplied, _browserApplied, new(endpoint.Read.Epoch, endpoint.Projection, endpoint.Read.Tick, installed, playback));
    }

    private void CaptureTrace(IWorkshopTrace? trace, WorkshopResponse endpoint, WorkshopSchedule schedule,
        WorkshopGpuProfile profile, Func<byte[]> sample)
    {
        if (trace is null) return;
        if (_transition == ScheduleTransition.Run)
            trace.Begin(endpoint.Session, endpoint.Scene!, endpoint.Read.Epoch, schedule.World.Epoch, profile);
#if PLAYTEST
        if (_transition is ScheduleTransition.Run or ScheduleTransition.Step) trace.Append(sample());
#endif
        if (endpoint.Phase == WorkshopSimulationPhase.Completed)
            trace.FinishCapture(TraceEnd.Complete);
    }

    private ScheduleControlHeader Header(ScheduleControlKind kind, WorkshopRuntimeRole recipient)
    {
        var endpoint = _endpoint!.Value;
        return new(kind, endpoint.Session, endpoint.MasterGeneration, endpoint.Cadence, endpoint.Projection,
            WorkshopRuntimeRole.Simulation, recipient);
    }

    private void SendPrepare(WorkshopRuntimeRole recipient, WorkshopResponse endpoint, byte[] encoded)
    {
        var payload = WorkshopScheduleWire.PrepareBytes(encoded.Length);
        var bytes = new byte[WorkshopScheduleWire.HeaderBytes + payload];
        WorkshopScheduleWire.WriteHeader(Header(ScheduleControlKind.Prepare, recipient), bytes.AsSpan(0, WorkshopScheduleWire.HeaderBytes), payload);
        var data = bytes.AsSpan(WorkshopScheduleWire.HeaderBytes);
        WorkshopCadenceWire.Write(endpoint.Scene!.Settings, data[..32]);
        BinaryPrimitives.WriteUInt64LittleEndian(data[32..], Installed?.Revision.Value ?? 0);
        BinaryPrimitives.WriteUInt64LittleEndian(data[40..], Installed?.World.Epoch.Value ?? 0);
        BinaryPrimitives.WriteUInt32LittleEndian(data[48..], (uint)_transition);
        BinaryPrimitives.WriteUInt64LittleEndian(data[56..], endpoint.Read.Epoch.Value);
        BinaryPrimitives.WriteUInt64LittleEndian(data[64..], endpoint.Read.Tick.Value);
        BinaryPrimitives.WriteUInt64LittleEndian(data[72..], endpoint.Publication.Value);
        encoded.CopyTo(data[WorkshopScheduleWire.PrepareFieldBytes..]);
        Issue(bytes, recipient, Slot(ScheduleControlKind.Prepared, recipient));
    }

    private void Issue(byte[] bytes, WorkshopRuntimeRole recipient, ReceiptSlot slot)
    {
        _issued |= slot;
        _owed |= slot;
        var sent = false;
        try { send(bytes, recipient); sent = true; }
        finally
        {
            if (!sent) { _issued &= ~slot; _owed &= ~slot; }
        }
    }

    private Task Begin(ScheduleControlKind kind)
    {
        _awaiting = kind;
        _receipts = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _issued = _owed = ReceiptSlot.None;
        return _receipts.Task;
    }

    private static readonly TimeSpan ReceiptLimit = TimeSpan.FromMilliseconds(250);
    private static Task Require(Task received) => received.WaitAsync(ReceiptLimit);

    private void RequireOwner(WorkshopResponse endpoint)
    {
        if (_endpoint?.Projection != endpoint.Projection) throw new WorkshopDispatchRetiredException();
    }

    public void Receive(byte[] bytes, WorkshopRuntimeRole source)
    {
        var header = WorkshopScheduleWire.ReadHeader(bytes);
        var applied = header.ValidateReceipt(source, bytes, now());
        var slot = Slot(header.Kind, source);
        if (_retirement is { } retired && SameIdentity(retired.Identity, header))
        {
            Drain(retired, slot, applied, source);
            return;
        }
        if (!Pending || !SameIdentity(Header(_awaiting, WorkshopRuntimeRole.Browser), header))
            throw new ArgumentException("Unexpected schedule receipt.");
        _owed = ReceiveSlot(_owed, slot, applied, source, _presented is not null);
        if (slot == ReceiptSlot.BrowserPresented)
        {
            _presented!.SetResult();
            return;
        }
        var recipients = _awaiting == ScheduleControlKind.Prepared
            ? ReceiptSlot.BrowserPrepared | ReceiptSlot.AnimationPrepared
            : ReceiptSlot.BrowserApplied | ReceiptSlot.AnimationApplied;
        if ((_issued & recipients) != recipients || (_owed & recipients) != ReceiptSlot.None) return;
        if (_awaiting == ScheduleControlKind.Applied && _presented is not null)
            _awaiting = ScheduleControlKind.Presented;
        _receipts!.SetResult();
    }

    private static ReceiptSlot Slot(ScheduleControlKind kind, WorkshopRuntimeRole source) => (kind, source) switch
    {
        (ScheduleControlKind.Prepared, WorkshopRuntimeRole.Browser) => ReceiptSlot.BrowserPrepared,
        (ScheduleControlKind.Prepared, WorkshopRuntimeRole.Animation) => ReceiptSlot.AnimationPrepared,
        (ScheduleControlKind.Applied, WorkshopRuntimeRole.Browser) => ReceiptSlot.BrowserApplied,
        (ScheduleControlKind.Applied, WorkshopRuntimeRole.Animation) => ReceiptSlot.AnimationApplied,
        (ScheduleControlKind.Presented, WorkshopRuntimeRole.Browser) => ReceiptSlot.BrowserPresented,
        _ => throw new ArgumentException("Invalid schedule receipt role or kind.")
    };

    private static bool SameIdentity(ScheduleControlHeader a, ScheduleControlHeader b) =>
        a.Session == b.Session && a.MasterGeneration == b.MasterGeneration &&
        a.Revision == b.Revision && a.Projection == b.Projection;

    private ReceiptSlot ReceiveSlot(ReceiptSlot owed, ReceiptSlot slot, MasterTimeNanoseconds applied,
        WorkshopRuntimeRole source, bool presents)
    {
        if ((owed & slot) == ReceiptSlot.None) throw new ArgumentException("Unissued or repeated schedule receipt.");
        if (slot == ReceiptSlot.BrowserPresented) RequireEligiblePulse(applied);
        ref var last = ref (source == WorkshopRuntimeRole.Browser ? ref _browserApplied : ref _animationApplied);
        if (applied.Value < last.Value) throw new ArgumentException("Reversed schedule receipt.");
        last = applied;
        owed &= ~slot;
        if (presents && slot == ReceiptSlot.BrowserApplied) owed |= ReceiptSlot.BrowserPresented;
        return owed;
    }

    private void Drain(Retirement retired, ReceiptSlot slot, MasterTimeNanoseconds applied, WorkshopRuntimeRole source)
    {
        retired.Owed = ReceiveSlot(retired.Owed, slot, applied, source, presents: false);
        if (retired.Owed != ReceiptSlot.None) return;
        _retirement = null;
        retired.Drained.SetResult();
    }

    private void RequireEligiblePulse(MasterTimeNanoseconds applied)
    {
        var schedule = Installed!.Value;
        var rate = schedule.Settings.PresentationRate;
        var due = WorkshopPulse.Due(rate, applied);
        if (due.Value < schedule.FirstPresentation.Value || WorkshopPulse.Deadline(rate, due) != applied)
            throw new ArgumentException("Presented must name a canonical eligible presentation deadline.");
    }

    public void Abort(CommandSequence owner)
    {
        if (_owner == owner && !_committed) Retire();
    }

    public void Retire()
    {
        if (!Pending) return;
        try
        {
            if (_owed != ReceiptSlot.None)
                _retirement = new(Header(ScheduleControlKind.Abort, WorkshopRuntimeRole.Browser), _owed);
            if (!_committed) AbortRecipients();
        }
        finally
        {
            Exception interrupted = _committed ? new WorkshopDispatchRetiredException() : new WorkshopInstallationException();
            if (_awaiting == ScheduleControlKind.Presented) _presented?.TrySetException(interrupted);
            else _receipts?.TrySetException(interrupted);
            Clear();
        }
    }

    private void AbortRecipients()
    {
        try { AbortIfPrepareIssued(WorkshopRuntimeRole.Browser); }
        catch (Exception browserFailure)
        {
            try { AbortIfPrepareIssued(WorkshopRuntimeRole.Animation); }
            catch (Exception animationFailure) { throw new AggregateException(browserFailure, animationFailure); }
            throw;
        }
        AbortIfPrepareIssued(WorkshopRuntimeRole.Animation);
    }

    private void AbortIfPrepareIssued(WorkshopRuntimeRole recipient)
    {
        if ((_issued & Slot(ScheduleControlKind.Prepared, recipient)) == ReceiptSlot.None) return;
        var bytes = new byte[WorkshopScheduleWire.HeaderBytes + WorkshopScheduleWire.AbortBytes];
        WorkshopScheduleWire.WriteHeader(Header(ScheduleControlKind.Abort, recipient), bytes.AsSpan(0, WorkshopScheduleWire.HeaderBytes));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(WorkshopScheduleWire.HeaderBytes), (uint)WorkshopRejection.Transport);
        send(bytes, recipient);
    }

    private void Clear()
    {
        _receipts = _presented = null; _endpoint = null; _owner = default; _issued = _owed = ReceiptSlot.None;
    }
}
