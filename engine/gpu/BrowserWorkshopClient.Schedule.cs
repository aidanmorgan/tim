using System;
using System.Buffers.Binary;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Gpu;

public sealed partial class BrowserWorkshopClient
{
    private WorkshopSchedule? _schedule;
    private WorkshopRead _installedRead;
    private WorkshopRead _orderedRead;
    private WorkshopSimulationPhase _orderedPhase;
    private WorkshopPhysicalPublicationCursor _physicalPublication;
    private Preparation? _preparation;
    private WorkshopProposalAdmission _proposals;
    private PulseRate _admittedDisplay;
    private PulseOrdinal _lastPresentation;
    private ulong _presentationFrame;
    private bool _hasPresentationFrame, _frameAdmitted, _framePoseTaken;
    private MasterTimeNanoseconds _frameMaster;
    private MonotonicNanoseconds _frameObservedAt;
    private MasterTimeNanoseconds _lastPresentationApplied;
    private ScheduleControlHeader? _awaitingPresented;
    private ulong _animationSequence;
    private WorkshopAnimationControl? _animationPending;
    private CadenceRevision _animationPendingCadence;
    private readonly record struct Preparation(ScheduleControlHeader Header, WorkshopCadenceSettings Settings,
        WorkshopResponse Endpoint, ScheduleTransition Transition, WorkshopConstruction Construction,
        ICompiledScene Scene, CommandDelivery? Owner);
    public WorkshopCadenceSettings Settings => _schedule?.Settings ?? _construction.Settings;

    private void ReceiveSchedule()
    {
        var bytes = _transport.EventBytes(_id.Value);
        var header = _core.Codecs.Schedules.ReadHeader(bytes);
        if (header.Session != Peer.Session || header.MasterGeneration != Peer.Generation ||
            header.Sender != WorkshopRuntimeRole.Simulation || header.Recipient != WorkshopRuntimeRole.Browser)
            throw new ArgumentException("Foreign browser schedule control.");
        var data = bytes.AsSpan(64);
        switch (header.Kind)
        {
            case ScheduleControlKind.Prepare:
                PrepareSchedule(data, header); break;
            case ScheduleControlKind.Commit:
                CommitSchedule(bytes, header); break;
            case ScheduleControlKind.Abort:
                AbortSchedule(header); break;
            default: throw new ArgumentException("Unsupported browser schedule control.");
        }
    }
    private void PrepareSchedule(ReadOnlySpan<byte> data, ScheduleControlHeader header)
    {
        if (_preparation is not null) throw new InvalidOperationException("Browser schedule already prepared.");
        var settings = _core.Codecs.Schedules.ReadCadence(data[..32]);
        if (settings.Presentation == PresentationCadence.AdmittedDisplay && settings.PresentationRate != _admittedDisplay)
            throw new ArgumentException("Unadmitted display rate.");
        if (BinaryPrimitives.ReadUInt64LittleEndian(data[32..]) != (_schedule?.Revision.Value ?? 0) ||
            BinaryPrimitives.ReadUInt64LittleEndian(data[40..]) != (_schedule?.World.Epoch.Value ?? 0) ||
            BinaryPrimitives.ReadUInt32LittleEndian(data[52..]) != 0)
            throw new ArgumentException("Stale browser schedule Prepare.");
        var transition = (ScheduleTransition)BinaryPrimitives.ReadUInt32LittleEndian(data[48..]);
        if (!Enum.IsDefined(transition)) throw new ArgumentException("Unknown projection transition.");
        var endpoint = _core.Codecs.Commands.DecodeResponse(data[_core.Codecs.Schedules.PrepareFieldBytes..]);
        header.ValidatePreparedEndpoint(data, endpoint, transition);
        var proposal = _proposals.Stage(_schedule, _orderedPhase, header, endpoint, transition);
        _preparation = FreezePreparation(header, settings, endpoint, transition);
        _proposals = proposal;
        SendScheduleResult(header, ScheduleControlKind.Prepared);
    }

    private Preparation FreezePreparation(ScheduleControlHeader header, WorkshopCadenceSettings settings,
        WorkshopResponse endpoint, ScheduleTransition transition)
    {
        var owner = ResolveScheduleCommand(endpoint, transition);
        var kind = owner?.Command.Kind;
        var nextEpoch = kind is WorkshopCommandKind.Construct or WorkshopCommandKind.Reset;
        var epoch = nextEpoch ? new SimulationEpoch(checked(Epoch.Value + 1)) : Epoch;
        if (endpoint.Read.Epoch != epoch)
            throw new ArgumentException("Prepared endpoint names another world generation.");
        ValidateAuthority(_orderedRead.Revision, endpoint.Read.Revision,
            kind is null or WorkshopCommandKind.Initialize ? 0 : 1);
        if (transition is ScheduleTransition.Run or ScheduleTransition.Pause or ScheduleTransition.Resume)
            ValidatePlaybackEndpoint(transition, endpoint.Read);
        _core.Presentation.ValidateMotionCadence(settings, endpoint.Read);
        ValidateCaptureAtReceipt(endpoint.Read, _transport.EventTime(_id.Value));
        var construction = owner?.Authored ?? _construction;
        var scene = owner?.Command.Scene ?? _compiledScene;
        if (scene is null || endpoint.Scene is not { } supplied || scene.Settings != settings ||
            !_core.Codecs.Commands.MatchesScene(scene, supplied))
            throw new ArgumentException("Prepared endpoint compiled scene mismatch.");
        if (WorkshopSchedule.IsAuthored(transition))
            _core.Presentation.ValidateAuthoredRead(endpoint.Read, scene, epoch);
        else
        {
            _core.Presentation.ValidateSceneRead(endpoint.Read, scene);
            ValidatePendingCuts(_orderedRead, endpoint.Read, _pendingCutRoutes);
        }
        return new(header, settings, endpoint with { Scene = scene }, transition, construction, scene, owner);
    }

    private void ValidatePlaybackEndpoint(ScheduleTransition transition, WorkshopRead endpoint)
    {
        var predecessor = transition switch
        {
            ScheduleTransition.Run => WorkshopSimulationPhase.Building,
            ScheduleTransition.Pause => WorkshopSimulationPhase.Running,
            ScheduleTransition.Resume => WorkshopSimulationPhase.Paused,
            _ => throw new ArgumentOutOfRangeException(nameof(transition))
        };
        if (_orderedPhase != predecessor || !_core.Presentation.MatchesTimedEndpoint(endpoint, _orderedRead))
            throw new ArgumentException("Playback Prepare must keep the exact incumbent physical endpoint.");
    }

    private CommandDelivery? ResolveScheduleCommand(WorkshopResponse endpoint, ScheduleTransition transition)
    {
        if (transition == ScheduleTransition.Completed)
        {
            ValidateAutonomousCompletion(endpoint.Read);
            return null;
        }
        var owner = _deliveries.Find(delivery => delivery.Command.Sequence == endpoint.Sequence);
        if (owner is null || owner.Installation is not null || owner.Arrival is not null || owner.CancelledAtIngress ||
            WorkshopSchedule.TransitionFor(owner.Command.Kind) != transition ||
            owner.Command.Epoch != Epoch || owner.Command.Cadence != (_schedule?.Revision ?? default) ||
            owner.Command.Projection != (_schedule?.World.Epoch ?? default))
            throw new ArgumentException("Schedule Prepare lacks its matching command.");
        if (owner.Command.RevisionKind == ExpectedRevisionKind.Exact && owner.Command.Revision != _orderedRead.Revision)
            throw new ArgumentException("Schedule Prepare's original dispatch authority is stale.");
        if (transition == ScheduleTransition.Step)
            _core.Presentation.ValidateStepEndpoint(_schedule, _orderedPhase, _orderedRead, endpoint);
        return owner;
    }

    private void ValidateAutonomousCompletion(WorkshopRead endpoint)
    {
        if (_schedule is not { World.Playback: WorldPlayback.Running } running ||
            _orderedPhase != WorkshopSimulationPhase.Running ||
            endpoint.Tick.Value != running.Settings.RunTickLimit ||
            !_core.Presentation.MatchesTimedEndpoint(endpoint, _physicalPublication.Endpoint))
            throw new ArgumentException("Autonomous completion requires the installed Run's committed terminal endpoint.");
    }

    private void CommitSchedule(byte[] bytes, ScheduleControlHeader header)
    {
        var schedule = _core.Codecs.Schedules.ReadCommit(bytes, out _);
        if (schedule.Settings.Presentation == PresentationCadence.AdmittedDisplay)
            _core.Scheduling.ValidateDisplay(schedule, _admittedDisplay);
        if (_preparation is not { } prepared || !SameInstallation(prepared.Header, header) ||
            prepared.Owner?.CancelledAtIngress == true || prepared.Settings != schedule.Settings || schedule.MasterNativeOrigin != Peer.MasterOrigin)
            throw new ArgumentException("Browser Commit lacks its matching preparation.");
        var stamp = prepared.Endpoint.Read.Capture!.Value;
        var now = _transport.EventTime(_id.Value);
        MappedCapture? mapped = Clock.TryMap(stamp, now, out var value) ? value : null;
        var history = _history.PrepareInstall(schedule, prepared.Endpoint, mapped, Clock.DisplayEpoch);
        var cursor = _cursor.PrepareInstallation(prepared.Endpoint);
        _history.Commit(history); _cursor.Commit(cursor);
        ReconcileAnimationSchedule(schedule);
        InstallScene(prepared.Scene);
        _installedRead = prepared.Endpoint.Read;
        if (WorkshopSchedule.IsAuthored(prepared.Transition)) _pendingCutRoutes = _pendingCutRoutes.Clear();
        else RetireWitnessedCuts(prepared.Endpoint.Read.PhysicalRevision);
        _orderedRead = prepared.Endpoint.Read;
        _orderedPhase = prepared.Endpoint.Phase;
        _physicalPublication = _physicalPublication.Install(prepared.Endpoint.Read, prepared.Transition);
        _schedule = schedule;
        _construction = prepared.Construction;
        _observation.Install(prepared.Endpoint, prepared.Scene.Identity, prepared.Transition);
        _awaitingPresented = WorkshopSchedule.RequiresPresentation(prepared.Transition) ? header : null;
        if (prepared.Owner is { } owner)
        {
            owner.Installation = new(schedule, _cursor.ReadOrder, _awaitingPresented);
            if (owner.ArrivalFault is not null) CompleteDelivery(owner);
        }
        _preparation = null;
        _lastPresentation = new(schedule.FirstPresentation.Value - 1);
        _frameAdmitted = false;
        SendScheduleResult(header, ScheduleControlKind.Applied);
    }

    private void AbortSchedule(ScheduleControlHeader header)
    {
        if (_preparation is not { } pending || !SameInstallation(pending.Header, header))
            throw new ArgumentException("Foreign browser Abort.");
        if (pending.Owner is { } owner) owner.PreparationAborted = true;
        _preparation = null;
        if (_schedule is { } old && Clock.TryMasterNow(_transport.EventTime(_id.Value), out var current))
            _lastPresentation = new(Math.Max(_lastPresentation.Value, _core.Scheduling.Due(old.Settings.PresentationRate, new(checked((long)current.Lower))).Value));
    }

    private static bool SameInstallation(ScheduleControlHeader a, ScheduleControlHeader b) =>
        a.Session == b.Session && a.MasterGeneration == b.MasterGeneration && a.Revision == b.Revision && a.Projection == b.Projection;
    private void SendScheduleResult(ScheduleControlHeader request, ScheduleControlKind kind)
    {
        var result = new byte[80];
        _core.Codecs.Schedules.WriteHeader(request with { Kind = kind, Sender = WorkshopRuntimeRole.Browser,
            Recipient = WorkshopRuntimeRole.Simulation }, result.AsSpan(0,64));
        BinaryPrimitives.WriteInt64LittleEndian(result.AsSpan(64), _lastPresentationApplied.Value);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(72), (uint)WorkshopCommandOutcome.Applied);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(76), (uint)WorkshopRejection.None);
        _transport.ScheduleResult(_id.Value, result);
    }

    /// <summary>The single animation lease: every pump checks <see cref="_animationPending"/> before building a control.</summary>
    private void SendAnimation(WorkshopAnimationControl control, WorkshopSchedule schedule)
    {
        if (_animationPending is not null) throw new InvalidOperationException("An animation control is pending.");
        var bytes = _core.Codecs.Animation.Control(Peer.Session, Peer.Generation, schedule.Revision, control);
        // The lease is owned once the validated control exists; a failed send faults the transport, never a second lease.
        _animationSequence = control.Sequence; _animationPending = control; _animationPendingCadence = schedule.Revision;
        _transport.SendAnimationControl(_id.Value, bytes);
    }
    private void ReconcileAnimationSchedule(WorkshopSchedule schedule)
    {
        _declaredVisibilitySent.Clear();
        if (_schedule?.World.Epoch != schedule.World.Epoch) _mechanicalSamples.Clear();
        if (_schedule?.World.WorldGeneration != schedule.World.WorldGeneration) RetireGoalFeedback();
        if (_schedule?.Revision != schedule.Revision) { _declaredSamples.Clear(); _mechanicalSamples.Clear(); _hintOrdinal = _goalOrdinal = 0; }
    }
    private void ReceiveAnimation() => ReceiveAnimation(_transport.EventBytes(_id.Value));
    internal void ReceiveAnimation(byte[] bytes)
    {
        if (bytes.Length < _core.Codecs.Animation.OutputBytes) throw new ArgumentException("Invalid Animation frame.");
        if ((AnimationOutputKind)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(_core.Codecs.Animation.OutputKindOffset)) == AnimationOutputKind.Geometry)
        { ReceiveMechanicalGeometry(bytes); return; }
        var cadence = new CadenceRevision(BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(24)));
        cadence.Validate();
        var sample = _core.Codecs.Animation.Read(bytes, Peer.Session, Peer.Generation, cadence, out var kind);
        var active = _schedule ?? throw new InvalidOperationException("Animation output before schedule.");
        if (cadence.Value > active.Revision.Value) throw new ArgumentException("Future Animation cadence.");
        // Reliable ACK belongs to its exact sent command even if a world transition has since retired its target.
        if (kind is AnimationOutputKind.Acknowledgement or AnimationOutputKind.Rejected)
        {
            if (_animationPending is not { } command || cadence != _animationPendingCadence || sample.Pulse.Value != command.Sequence ||
                sample.Property != command.Property || sample.Target != command.Target || sample.World != command.World || sample.Generation != command.Generation ||
                sample.EventOrdinal != command.EventOrdinal || !F32Bits.Equal(sample.EventPhase, command.EventPhase))
                throw new ArgumentException("Unowned animation acknowledgement.");
            _animationPending = null;
            if (kind == AnimationOutputKind.Rejected) { RetryRejectedGoal(command); RetryDeclaredVisibility(command); return; }
        }
        if (cadence.Value < active.Revision.Value) return;
        // Target ranges are declared identities: the fixed UI targets, then the declared (package binding) range. Every one-shot cue is
        // a declared binding the Animation worker drives from the event ring (Story 9A.25b); the main thread relays none.
        if (sample.Target == _core.UiCurves.Hint.AnimationTarget) ReceiveHintSample(sample, kind);
        else if (sample.Target == _core.UiCurves.Goal.AnimationTarget) ReceiveGoalSample(sample, kind, active);
        else if (sample.Target.Value >= _core.Presentation.TargetBase) ReceiveDeclaredSample(sample, kind, active);
        else throw new ArgumentException("Unowned animation output target.");
        Diagnostics.Capture(() => new WorkshopAnimationDiagnostic(cadence, kind, sample));
        // The JS ACK lease releases after this callback returns; next presentation pumps the next owner.
    }
    private bool AdmitPresentationFrame(ulong frame)
    {
        if (_hasPresentationFrame && frame < _presentationFrame) throw new ArgumentException("Display frame identity reversed.");
        if (_hasPresentationFrame && frame == _presentationFrame) return _frameAdmitted;
        _hasPresentationFrame = true; _presentationFrame = frame;
        _frameAdmitted = _framePoseTaken = _frameHintTaken = _frameGoalTaken = false;
        _frameObservedAt = _transport.NativeNow();
        if (_preparation is not null || _schedule is not { } schedule ||
            !Clock.TryMasterNow(_frameObservedAt, out var master)) return false;
        var due = _core.Scheduling.Due(schedule.Settings.PresentationRate, new(checked((long)master.Lower)));
        if (due.Value < schedule.FirstPresentation.Value || due.Value <= _lastPresentation.Value) return false;
        _lastPresentation = due;
        _frameMaster = _core.Scheduling.Deadline(schedule.Settings.PresentationRate, due);
        _frameAdmitted = true;
        return true;
    }
}
