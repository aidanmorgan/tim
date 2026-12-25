using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using CuriousContraptions.Abstractions;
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
    private bool _hasPresentationFrame, _frameAdmitted;
    private MasterTimeNanoseconds _frameMaster;
    private ulong _animationSequence;
    private WorkshopAnimationControl? _animationPending;
    private CadenceRevision _animationPendingCadence;
    private readonly record struct Preparation(ScheduleControlHeader Header, WorkshopCadenceSettings Settings,
        WorkshopResponse Endpoint, ScheduleTransition Transition, WorkshopConstruction Construction,
        ICompiledScene Scene, CommandDelivery? Owner, IReadOnlyList<DeclaredPresentationSample>? FirstSamples,
        IReadOnlyList<MechanicalLinkGeometry> Links);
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
        if (!ClosedSet.IsDefined(transition)) throw new ArgumentException("Unknown projection transition.");
        var endpoint = _core.Codecs.Commands.DecodeResponse(data[_core.Codecs.Schedules.PrepareFieldBytes..]);
        header.ValidatePreparedEndpoint(data, endpoint, transition);
        if (!WorkshopSchedule.IsAuthored(transition) && LostTick(endpoint.Read,
                transition == ScheduleTransition.Completed ? 0u : 1u, _transport.EventTime(_id.Value)) is { } place)
            MoveTo(place);
        var proposal = _proposals.Stage(_schedule, _orderedPhase, header, endpoint, transition);
        _preparation = FreezePreparation(header, settings, endpoint, transition);
        _proposals = proposal;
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
        ValidatePreparedAuthority(kind, endpoint.Read.Revision, transition);
        if (transition is ScheduleTransition.Run or ScheduleTransition.Pause or ScheduleTransition.Resume)
            ValidatePlaybackEndpoint(transition, endpoint.Read);
        _core.Presentation.ValidateMotionCadence(settings, endpoint.Read);
        ValidateCaptureAtReceipt(endpoint.Read, _transport.EventTime(_id.Value));
        var construction = owner?.Authored ?? _construction;
        var scene = owner?.Command.Scene ?? _compiledScene;
        if (scene is null || endpoint.Scene is not { } supplied || scene.Settings != settings ||
            !_core.Codecs.Commands.MatchesScene(scene, supplied))
            throw new ArgumentException("Prepared endpoint compiled scene mismatch.");
        IReadOnlyList<DeclaredPresentationSample>? first = null;
        if (WorkshopSchedule.IsAuthored(transition))
        {
            _core.Presentation.ValidateAuthoredRead(endpoint.Read, scene, epoch);
            first = _core.Presentation.CommittedSamples(scene, endpoint.Read);
        }
        else
        {
            _core.Presentation.ValidateSceneRead(endpoint.Read, scene);
            ValidatePendingCuts(_orderedRead, endpoint.Read, _pendingCutRoutes);
        }
        return new(header, settings, endpoint with { Scene = scene }, transition, construction, scene, owner, first,
            _core.Presentation.CommittedLinks(scene, endpoint.Read));
    }

    private void ValidatePreparedAuthority(WorkshopCommandKind? kind, AuthorityRevision reported, ScheduleTransition transition)
    {
        var effect = kind is null or WorkshopCommandKind.Initialize ? 0 : 1;
        // A Reset does not tell how far the Run went that it ends, and the last ticks of it may have been lost.
        var lost = WorkshopSchedule.IsAuthored(transition) && _schedule is { World.Playback: WorldPlayback.Running } running
            ? running.Settings.RunTickLimit - _orderedRead.Tick.Value : 0;
        var ticks = (Int128)reported.Value - _orderedRead.Revision.Value - effect;
        if (ticks < 0 || ticks > lost)
            throw new ArgumentException("Authority does not follow the ordered committed tick and command effect.");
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
        InstallMechanicalLinks(schedule, prepared.Links);
        _installedRead = prepared.Endpoint.Read;
        if (prepared.FirstSamples is { } firstSamples) InstallFirstCommittedSamples(prepared.Endpoint.Read.Epoch, firstSamples);
        if (WorkshopSchedule.IsAuthored(prepared.Transition)) _pendingCutRoutes = _pendingCutRoutes.Clear();
        else _pendingCutRoutes = CutsAfter(_pendingCutRoutes, prepared.Endpoint.Read.PhysicalRevision);
        _orderedRead = prepared.Endpoint.Read;
        _orderedPhase = prepared.Endpoint.Phase;
        _physicalPublication = _physicalPublication with { Endpoint = prepared.Endpoint.Read };
        _transport.InstallWorld(_id.Value, prepared.Endpoint.Read.Epoch);
        // This consumer's own floor keeps it from presenting a moment twice across installations, at any pair of rates: it is
        // re-derived from the master time of the last presented moment (_frameMaster), never from a converted ordinal.
        _lastPresentation = _core.Scheduling.InstalledFloor(schedule.Settings.PresentationRate, schedule.InstalledAt, _frameMaster);
        Clock.Prove(schedule.InstalledAt, now);
        _schedule = schedule;
        _construction = prepared.Construction;
        _observation.Install(prepared.Endpoint, prepared.Scene.Identity, prepared.Transition);
        if (prepared.Owner is { } owner)
        {
            owner.Installation = new(schedule, _cursor.ReadOrder);
            if (owner.ArrivalFault is not null) CompleteDelivery(owner);
        }
        _preparation = null;
        _frameAdmitted = false;
    }

    private void AbortSchedule(ScheduleControlHeader header)
    {
        if (_preparation is not { } pending || !SameInstallation(pending.Header, header))
            throw new ArgumentException("Foreign browser Abort.");
        if (pending.Owner is { } owner) owner.PreparationAborted = true;
        _preparation = null;
        if (_schedule is { } old)
            _lastPresentation = new(Math.Max(_lastPresentation.Value, _core.Scheduling.Due(old.Settings.PresentationRate, Clock.Reached(_transport.EventTime(_id.Value))).Value));
    }

    private static bool SameInstallation(ScheduleControlHeader a, ScheduleControlHeader b) =>
        a.Session == b.Session && a.MasterGeneration == b.MasterGeneration && a.Revision == b.Revision && a.Projection == b.Projection;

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
        if (_schedule?.World.WorldGeneration != schedule.World.WorldGeneration) RetireGoalFeedback();
        if (_schedule?.Revision != schedule.Revision) { _declaredSamples.Clear(); _hintOrdinal = _goalOrdinal = 0; }
    }
    /// <summary>Whether a world's Animation output names an installation whose Commit has not reached the browser yet. Each worker installs
    /// on its own, so the Animation worker can publish for the next world first. That output is not drawn, because its scene is not
    /// installed here; the worker publishes every channel again at each pulse, so the first output after the Commit is drawn.
    /// Every installation takes the next projection and never an earlier world; any other order belongs to no installation.</summary>
    private static bool PrecedesCommit(WorkshopSchedule active, CadenceRevision cadence, SimulationEpoch world, ulong projection)
    {
        var later = projection > active.World.Epoch.Value;
        if (later ? world.Value < active.World.WorldGeneration.Value : cadence.Value > active.Revision.Value)
            throw new ArgumentException("Foreign Animation installation.");
        return later;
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
        if (_schedule is { } installed && cadence.Value < installed.Revision.Value) return;
        // Target ranges are declared identities: the fixed UI targets, then the declared (package binding) range. Every one-shot cue is
        // a declared binding the Animation worker drives from the event ring (Story 9A.25b); the main thread relays none.
        var ui = sample.Target == _core.UiCurves.Hint.AnimationTarget || sample.Target == _core.UiCurves.Goal.AnimationTarget;
        if (!ui && sample.Target.Value < _core.Presentation.TargetBase) throw new ArgumentException("Unowned animation output target.");
        // A UI channel outlives worlds, so its installation is known by cadence alone.
        if (_schedule is not { } active || (ui ? cadence.Value > active.Revision.Value
            : PrecedesCommit(active, cadence, sample.World, sample.Generation)))
            return;
        if (sample.Target == _core.UiCurves.Hint.AnimationTarget) ReceiveHintSample(sample, kind);
        else if (sample.Target == _core.UiCurves.Goal.AnimationTarget) ReceiveGoalSample(sample, kind, active);
        else ReceiveDeclaredSample(sample, kind, active);
        // The JS ACK lease releases after this callback returns; next presentation pumps the next owner.
    }
    /// <summary>The presentation clock's one observation. Only <see cref="TryPresent"/> makes it, once for each display frame, and uses it
    /// at once, so no worker message can come between the time a frame is given and its use. Every other presentation read
    /// answers for the frame last admitted here, and may run between display frames.</summary>
    private bool AdmitPresentationFrame(ulong frame, out MonotonicNanoseconds observedAt)
    {
        observedAt = default;
        if (_hasPresentationFrame && frame < _presentationFrame) throw new ArgumentException("Display frame identity reversed.");
        if (_hasPresentationFrame && frame == _presentationFrame) return false;
        _hasPresentationFrame = true; _presentationFrame = frame;
        _frameAdmitted = _frameHintTaken = _frameGoalTaken = false;
        observedAt = _transport.NativeNow();
        if (_preparation is not null || _schedule is not { } schedule) return false;
        var due = _core.Scheduling.Due(schedule.Settings.PresentationRate, Clock.Reached(observedAt));
        if (due.Value < schedule.FirstPresentation.Value || due.Value <= _lastPresentation.Value) return false;
        _lastPresentation = due;
        _frameMaster = _core.Scheduling.Deadline(schedule.Settings.PresentationRate, due);
        _frameAdmitted = true;
        return true;
    }
}
