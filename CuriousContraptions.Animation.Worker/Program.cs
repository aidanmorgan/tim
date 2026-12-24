using CuriousContraptions.Abstractions;
using System.Buffers.Binary;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;

[assembly: SupportedOSPlatform("browser")]

namespace CuriousContraptions.Animation.Worker;

/// <summary>Independent owner of the declared animation channels; all evaluation uses S master time.</summary>
public static partial class Program
{
    private static IWorkshopDiagnostics? _diagnostics;
    private static IWorkshopDiagnostics Diagnostics => _diagnostics ?? throw new InvalidOperationException("Animation diagnostics are not installed.");
    private static ICoreServices? _core;
    private static ICoreServices Core => _core ?? throw new InvalidOperationException("Core provider is not installed.");
    private static WorkshopClockPeer? _peer;
    private static IClockMapping? _clock;
    private static WorkshopSchedule? _schedule;
    private static Preparation? _prepared;
    private static WorkshopProposalAdmission _proposals;
    private static AuthorityOwner? _authorityOwner;
    private static IWorkshopDeclaredPresentation? _declared;
    private static ICompiledScene? _scene;
    private static WorkshopRead _installedRead;
    private static WorkshopPhysicalPublicationCursor _physicalPublication;
    private static IAnimationControlDeferral? _deferred;
    private static IAnimationControlDeferral Deferred => _deferred ?? throw new InvalidOperationException("Animation deferral is not installed.");
    private static IAnimationServices? _animation;
    private static IWorkshopAnimationTracks? _controls;
    private static IAnimationServices Animation => _animation ?? throw new InvalidOperationException("Animation provider is not installed.");
    private static IWorkshopAnimationTracks Controls => _controls ?? throw new InvalidOperationException("Animation controls are not installed.");
    private static ulong _commandSequence, _lastOrdinal, _evaluationSequence;
    private static MasterTimeNanoseconds _lastApplied;
    // The master time of the last moment this consumer applied: an evaluated pulse's deadline or a started control's time. The
    // animation batch refuses an evaluation before it and would re-emit one at it as a duplicated cosmetic sample, so each Commit
    // derives its pulse floor from it.
    private static MasterTimeNanoseconds _appliedMoment;
    private static byte[]? _output;
    private static byte[] Output => _output ?? throw new InvalidOperationException("Animation output is not installed.");
    private readonly record struct AuthorityOwner(CommandSequence Sequence, AuthorityRevision Revision, SimulationTick Tick);
    private readonly record struct Preparation(ScheduleControlHeader Header, WorkshopCadenceSettings Settings,
        SimulationEpoch World, SimulationTick Tick, WorkshopSimulationPhase Phase, IWorkshopDeclaredPresentation Presentation, WorkshopResponse Endpoint,
        ScheduleTransition Transition, bool Retained);
    private static WorkshopClockPeer Peer => _peer ?? throw new InvalidOperationException("Animation master is not installed.");
    private static IClockMapping Clock => _clock ?? throw new InvalidOperationException("Animation mapping is not installed.");

    [JSImport("observation", "workshopAnimation")]
    private static partial void PublishObservation(byte[] bytes);
    private static void PublishDiagnostic(WorkshopDiagnostic record) =>
        Diagnostics.Publish(record, Peer.Session, WorkshopRuntimeRole.Animation, PublishObservation);
    [JSExport]
    public static void ReportObservationFailure(string detail) =>
        Diagnostics.Fault(FaultSite.TraceFlush, new InvalidOperationException(detail));

    public static void Main() { }
    [JSImport("now", "workshopAnimation")] private static partial double NativeMilliseconds();
    [JSImport("probe", "workshopAnimation")] private static partial void SendProbe(byte[] bytes);
    [JSImport("output", "workshopAnimation")] private static partial void SendOutput(byte[] bytes);
    [JSImport("qualified", "workshopAnimation")] private static partial void Qualified();

    [JSExport]
    public static void Bootstrap(byte[] bytes)
    {
        if (_peer is not null) throw new InvalidOperationException("Animation master cannot be replaced.");
        var core = RuntimeProviders.Core();
        var animation = RuntimeProviders.Animation();
        var peer = core.Codecs.Clocks.DecodePeer(bytes);
        if (peer.RequesterRole != WorkshopRuntimeRole.Animation || peer.RequesterGeneration.Value != 1)
            throw new ArgumentException("Wrong Animation bootstrap role.");
        var diagnostics = core.CreateDiagnostics(PublishDiagnostic);
        var controls = core.CreateAnimationTracks(animation);
        var deferred = core.CreateAnimationDeferral(diagnostics);
        var output = new byte[core.Codecs.Animation.OutputBytes];
        var clock = core.Clocks.CreateMapping(peer, diagnostics);
        _core = core; _animation = animation; _diagnostics = diagnostics; _controls = controls;
        _deferred = deferred; _output = output; _peer = peer; _clock = clock;
    }

    [JSExport]
    public static void Reply(byte[] bytes, double receiptMilliseconds)
    {
        if (ReceiveClockReply(bytes, Core.Clocks.FromMilliseconds(receiptMilliseconds))) Qualified();
    }

    public static bool ReceiveClockReply(byte[] bytes, MonotonicNanoseconds received) =>
        Core.Codecs.Clocks.ReceiveEncoded(Clock, bytes, received) is not null && Clock.IsQualified;

    public static byte[]? CreateClockProbe(MonotonicNanoseconds now) =>
        Clock.BeginProbe(now) is { } probe ? Core.Codecs.Clocks.EncodeProbe(probe, Peer) : null;

    [JSExport]
    public static void Service()
    {
        var now = CaptureNativeTime();
        if (CreateClockProbe(now) is { } probe) SendProbe(probe);
        // A deferred control is applied once master time is available again, and that turn ends there (AnimationControlDeferral).
        var interval = default(ClockInterval);
        var masterTime = _schedule is not null && _prepared is null && Clock.TryMasterNow(now, out interval);
        switch (Deferred.Turn(_schedule is not null, _prepared is not null, masterTime))
        {
            case AnimationServiceTurn.Wait: return;
            case AnimationServiceTurn.ApplyDeferred: DrainControl(); return;
        }
        var schedule = _schedule!.Value;
        var due = Core.Scheduling.Due(schedule.Settings.AnimationRate, new(checked((long)interval.Lower)));
        if (due.Value < schedule.FirstAnimation.Value || due.Value <= _lastOrdinal) return;
        // Coalesce cosmetic evaluation opportunities, never create a Task for an individual pulse.
        var presentationTime = PhysicalTime.FromRatio((UInt128)due.Value * schedule.Settings.AnimationRate.Denominator,
            schedule.Settings.AnimationRate.Numerator);
        Controls.Advance(checked(++_evaluationSequence), presentationTime);
        _lastApplied = Core.Scheduling.Deadline(schedule.Settings.AnimationRate, due);
        _appliedMoment = new(Math.Max(_appliedMoment.Value, _lastApplied.Value));
        for (var i = 0; i < Controls.Capacity; i++)
            if (Controls.TryRead(i, out var control, out var value))
                Emit(AnimationOutputKind.Sample, due.Value, control, value);
        if (_declared is { } declared)
            foreach (var sample in declared.Advance(schedule, presentationTime))
                Emit(AnimationOutputKind.Sample, due.Value,
                    new(sample.Target, schedule.World.WorldGeneration, 1, schedule.World.Epoch.Value,
                        AnimationControlKind.Endpoint, true, 0, 0, .01f, AnimationCurve.Linear, Property: sample.Value.Property),
                    BitConverter.UInt32BitsToSingle(sample.Value.CanonicalBits));
        if (_declared is { } geometryOwner)
            foreach (var sample in geometryOwner.MechanicalSamples(schedule, due, new(checked((long)interval.Lower))))
                SendOutput(Core.Codecs.Animation.Geometry(Peer.Session, Peer.Generation, schedule.Revision, sample));
        _lastOrdinal = due.Value;
    }

    [JSExport]
    public static void ScheduleControl(byte[] bytes) =>
        ReceiveScheduleControl(bytes, CaptureNativeTime());

    private static MonotonicNanoseconds CaptureNativeTime() => Core.Clocks.FromMilliseconds(NativeMilliseconds());

    /// <summary>Receives a one-way control from the Simulation transport. Nothing is sent back.</summary>
    public static void ReceiveScheduleControl(byte[] bytes, MonotonicNanoseconds received)
    {
        var header = Core.Codecs.Schedules.ReadHeader(bytes);
        if (header.Session != Peer.Session || header.MasterGeneration != Peer.Generation ||
            header.Sender != WorkshopRuntimeRole.Simulation || header.Recipient != WorkshopRuntimeRole.Animation)
            throw new ArgumentException("Wrong Animation schedule identity or route.");
        var data = bytes.AsSpan(Core.Codecs.Schedules.HeaderBytes);
        switch (header.Kind)
        {
            case ScheduleControlKind.Prepare:
                PrepareSchedule(data, header, received); return;
            case ScheduleControlKind.Commit:
                CommitSchedule(bytes, header); return;
            case ScheduleControlKind.Abort:
                AbortSchedule(header, received); return;
            default: throw new ArgumentException("Unsupported Animation schedule control.");
        }
    }

    private static void PrepareSchedule(ReadOnlySpan<byte> data, ScheduleControlHeader header, MonotonicNanoseconds received)
    {
        if (_prepared is not null) throw new InvalidOperationException("Animation installation already prepared.");
        var settings = Core.Codecs.Schedules.ReadCadence(data[..32]);
        var expectedRevision = new CadenceRevision(BinaryPrimitives.ReadUInt64LittleEndian(data[32..]));
        var expectedProjection = new ProjectionEpoch(BinaryPrimitives.ReadUInt64LittleEndian(data[40..]));
        var transition = (ScheduleTransition)BinaryPrimitives.ReadUInt32LittleEndian(data[48..]);
        if (!ClosedSet.IsDefined(transition) || BinaryPrimitives.ReadUInt32LittleEndian(data[52..]) != 0 ||
            expectedRevision != (_schedule?.Revision ?? default) || expectedProjection != (_schedule?.World.Epoch ?? default))
            throw new ArgumentException("Stale Animation installation.");
        var endpoint = Core.Codecs.Commands.DecodeResponse(data[Core.Codecs.Schedules.PrepareFieldBytes..]);
        header.ValidatePreparedEndpoint(data, endpoint, transition);
        Core.Clocks.ValidateCaptureAtReceipt(Clock, endpoint.Read.Capture, received);
        ValidatePlaybackEndpoint(endpoint.Read, transition);
        var proposal = _proposals.Stage(_schedule, _declared?.Endpoint.Phase ?? WorkshopSimulationPhase.Uninitialized, header, endpoint, transition);
        ValidateAuthority(endpoint, transition);
        var construction = ValidatePreparedScene(endpoint, settings, transition);
        if (transition == ScheduleTransition.Step)
        {
            var current = _declared!.Endpoint;
            Core.Presentation.ValidateStepEndpoint(_schedule, current.Phase, current.Read, endpoint);
        }
        Core.Presentation.ValidateMotionCadence(settings, endpoint.Read);
        var retained = transition != ScheduleTransition.Reset && _declared is not null && _declared.CanRetain(construction, endpoint);
        if (retained) _declared!.ValidateRebind(construction, endpoint);
        _prepared = new(header, settings, endpoint.Read.Epoch, endpoint.Read.Tick, endpoint.Phase,
            retained ? _declared! : Core.Presentation.Create(Animation, construction, endpoint), endpoint, transition, retained);
        _proposals = proposal;
    }

    private static ICompiledScene ValidatePreparedScene(WorkshopResponse endpoint,
        WorkshopCadenceSettings settings, ScheduleTransition transition)
    {
        if (endpoint.Scene is not { } construction || construction.Settings != settings)
            throw new ArgumentException("Animation Prepare has a different compiled scene cadence.");
        if (_scene is { } incumbent && incumbent.Identity == construction.Identity)
        {
            if (!Core.Codecs.Commands.MatchesScene(incumbent, construction))
                throw new ArgumentException("Animation Prepare changes the installed compiled scene.");
        }
        else if (transition != ScheduleTransition.Configure)
            throw new ArgumentException("Animation Prepare changes the installed compiled scene.");
        if (WorkshopSchedule.IsAuthored(transition))
            Core.Presentation.ValidateAuthoredRead(endpoint.Read, construction, endpoint.Read.Epoch);
        else Core.Presentation.ValidateSceneRead(endpoint.Read, construction);
        return construction;
    }

    private static void ValidatePlaybackEndpoint(WorkshopRead endpoint, ScheduleTransition transition)
    {
        var predecessor = transition switch
        {
            ScheduleTransition.Run => WorkshopSimulationPhase.Building,
            ScheduleTransition.Pause or ScheduleTransition.Completed => WorkshopSimulationPhase.Running,
            ScheduleTransition.Resume => WorkshopSimulationPhase.Paused,
            _ => (WorkshopSimulationPhase?)null
        };
        if (predecessor is null) return;
        var matches = MatchesPlaybackEndpoint(endpoint, predecessor.Value);
        if (transition == ScheduleTransition.Completed)
        {
            if (!matches || _schedule is not { World.Playback: WorldPlayback.Running } run ||
                endpoint.Tick.Value != run.Settings.RunTickLimit)
                throw new ArgumentException("Animation completion requires the installed Run's committed terminal endpoint.");
        }
        else if (!matches)
            throw new ArgumentException("Animation playback Prepare changes the committed timed endpoint.");
    }

    // Only a running world commits ticks without a control, so only a Prepare out of Running may name a tick this latest-only
    // consumer never adopted; every other predecessor's endpoint arrived with its own install.
    private static bool MatchesPlaybackEndpoint(WorkshopRead endpoint, WorkshopSimulationPhase predecessor) =>
        _declared?.Endpoint is { } current && current.Phase == predecessor &&
        (predecessor == WorkshopSimulationPhase.Running
            ? Core.Presentation.FollowsRunningEndpoint(endpoint, current.Read)
            : endpoint.Epoch == current.Read.Epoch && endpoint.Tick == current.Read.Tick &&
                Core.Presentation.MatchesTimedEndpoint(endpoint, current.Read));

    private static void ValidateAuthority(WorkshopResponse endpoint, ScheduleTransition transition)
    {
        if (!MatchesAuthority(endpoint, transition))
            throw new ArgumentException("Animation Prepare authority contradicts its committed command and observed progress.");
    }

    private static bool MatchesAuthority(WorkshopResponse endpoint, ScheduleTransition transition)
    {
        var revision = (Int128)endpoint.Read.Revision.Value;
        if (_authorityOwner is not { } owner) return revision == 0;
        var incumbent = _declared!.Endpoint;
        if (transition == ScheduleTransition.Completed) return revision >= incumbent.Read.Revision.Value;
        if (revision <= incumbent.Read.Revision.Value) return false;

        var gap = (Int128)endpoint.Sequence.Value - owner.Sequence.Value - 1;
        // A latest-only consumer sees a running world's ticks only through the reads it adopted (ENGINE-ONE-WAY-INSTALL D5). A Prepare
        // out of Running counts them to its endpoint when that endpoint follows the adopted read; any other endpoint (a Reset's
        // authored read) leaves them unobserved, and they are bounded by the Run's tick limit, the most the world can have committed.
        var observed = incumbent.Phase != WorkshopSimulationPhase.Running ? incumbent.Read.Tick.Value
            : Core.Presentation.FollowsRunningEndpoint(endpoint.Read, incumbent.Read) ? endpoint.Read.Tick.Value
            : _schedule!.Value.Settings.RunTickLimit;
        var ticks = (Int128)observed - owner.Tick.Value;
        // Outside Building an unseen Cancel needs both an earlier target and its own command.
        var possibleWriters = incumbent.Phase == WorkshopSimulationPhase.Building ? gap : gap / 2;
        return gap >= 0 && ticks >= 0 && revision <= (Int128)owner.Revision.Value + ticks + 1 + possibleWriters;
    }

    private static void CommitSchedule(byte[] bytes, ScheduleControlHeader header)
    {
        var schedule = Core.Codecs.Schedules.ReadCommit(bytes, out _);
        if (_prepared is not { } candidate || !Matches(candidate.Header, header) ||
            candidate.Settings != schedule.Settings || candidate.World != schedule.World.WorldGeneration ||
            candidate.Tick != schedule.World.AnchorTick || !Core.Presentation.MatchesPlayback(candidate.Phase, schedule.World.Playback) ||
            schedule.MasterNativeOrigin != Peer.MasterOrigin)
            throw new ArgumentException("Animation Commit lacks its matching prepared endpoint.");
        Controls.RetireWorld(schedule.World.WorldGeneration);
        if (candidate.Retained) candidate.Presentation.Rebind(candidate.Endpoint.Scene!, candidate.Endpoint);
        _declared = candidate.Presentation;
        _scene = candidate.Endpoint.Scene!;
        _installedRead = candidate.Endpoint.Read;
        _physicalPublication = _physicalPublication.Install(candidate.Endpoint.Read, candidate.Transition);
        if (candidate.Transition != ScheduleTransition.Completed)
            _authorityOwner = new(candidate.Endpoint.Sequence, candidate.Endpoint.Read.Revision, candidate.Endpoint.Read.Tick);
        // This consumer's own floor keeps it from evaluating a moment twice across installations, at any pair of rates: it is
        // re-derived from the master time of the last applied moment, never from a converted ordinal.
        _lastOrdinal = Core.Scheduling.InstalledFloor(schedule.Settings.AnimationRate, schedule.InstalledAt, _appliedMoment).Value;
        _schedule = schedule; _prepared = null;
        DrainControl();
    }

    private static void AbortSchedule(ScheduleControlHeader header, MonotonicNanoseconds received)
    {
        if (_prepared is not { } aborting || !Matches(aborting.Header, header))
            throw new ArgumentException("Animation Abort does not own preparation.");
        _prepared = null;
        if (_schedule is { } old && Clock.TryMasterNow(received, out var current))
            _lastOrdinal = Math.Max(_lastOrdinal, Core.Scheduling.Due(old.Settings.AnimationRate,
                new(checked((long)current.Lower))).Value);
        DrainControl();
    }

    /// <summary>Story 9A.23 D5: the epoch whose event ring this worker reads, the installed world's (0 while none is installed or an
    /// installation is being prepared). The shared reader holds a newer ring unread and ignores an older one.</summary>
    [JSExport]
    public static string EventEpoch() =>
        (_schedule is { } schedule && _prepared is null && _declared is not null ? schedule.World.WorldGeneration.Value : 0)
            .ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Story 9A.23 D1: the records the shared reader copied at the start of this Service turn, for the declared one-shot cues.</summary>
    [JSExport]
    public static void EventRecords(byte[] delivery)
    {
        if (_schedule is not { } schedule || _prepared is not null || _declared is null)
            throw new InvalidOperationException("Event records arrived without an installed world.");
        _declared.AcceptEvents(Abstractions.EventRingDelivery.Read(delivery), schedule.World);
    }

    [JSExport]
    public static int CommittedRead(byte[] bytes) => (int)ReceiveCommittedRead(bytes, CaptureNativeTime());

    /// <summary>Admits the newest committed read the worker copied from the one-way latest-read slot (ENGINE-ONE-WAY-INSTALL D5).
    /// The read's projection names its install: below the applied Commit's, or not after the last adopted publication, it is
    /// Superseded; above it, or while a Prepare is pending, it is Held until the next control; otherwise it is validated and
    /// Adopted. A read that fails validation is refused with its typed error.</summary>
    public static CommittedReadAdmission ReceiveCommittedRead(byte[] bytes, MonotonicNanoseconds received)
    {
        var response = Core.Codecs.Commands.DecodeResponse(bytes);
        var applied = _schedule?.World.Epoch ?? default;
        if (response.Projection.Value < applied.Value || response.Publication.Value <= _physicalPublication.Publication.Value)
            return CommittedReadAdmission.Superseded;
        if (response.Projection.Value > applied.Value || _prepared is not null)
            return CommittedReadAdmission.Held;
        if (_schedule is not { } schedule || _declared is null || _scene is null)
            throw new ArgumentException("Animation physical delivery requires its installed owner.");
        var committed = _declared.Endpoint;
        var publication = Core.Presentation.StagePhysicalPublication(schedule, committed.Phase, committed.Read,
            _physicalPublication, response);
        Core.Presentation.ValidateInstalledRead(Peer.Session, schedule, _scene, _installedRead, committed.Read, response);
        Core.Clocks.ValidateCaptureAtReceipt(Clock, response.Read.Capture, received);
        var ticks = (Int128)response.Read.Tick.Value - committed.Read.Tick.Value;
        if (ticks < 0 || (Int128)committed.Read.Revision.Value + ticks > response.Read.Revision.Value)
            throw new ArgumentException("Animation publication regresses committed authority.");
        _declared.Accept(response);
        _physicalPublication = publication;
        return CommittedReadAdmission.Adopted;
    }

    private static bool Matches(ScheduleControlHeader first, ScheduleControlHeader second) =>
        first.Session == second.Session && first.MasterGeneration == second.MasterGeneration &&
        first.Revision == second.Revision && first.Projection == second.Projection;

    private static void DrainControl()
    {
        if (Deferred.Release() is not { } bytes) return;
        AnimationControl(bytes);
    }

    [JSExport]
    public static void AnimationControl(byte[] bytes)
    {
        if (ReceiveAnimationControl(bytes, CaptureNativeTime()) is { } reply) SendOutput(reply);
    }

    /// <summary>Applies one main-thread control and returns the reply that settles its lease: an Acknowledgement, or a Rejected when
    /// the control's installation has retired. A deferred control has no reply until it is released.</summary>
    public static byte[]? ReceiveAnimationControl(byte[] bytes, MonotonicNanoseconds received)
    {
        if (_schedule is not { } schedule || bytes.Length != Core.Codecs.Animation.ControlBytes)
            throw new InvalidOperationException("Animation installation is not available.");
        var cadence = new CadenceRevision(BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(Core.Codecs.Animation.CadenceOffset)));
        cadence.Validate();
        var control = Core.Codecs.Animation.ReadControl(bytes, Peer.Session, Peer.Generation, cadence);
        if (control.Sequence <= _commandSequence || cadence.Value > schedule.Revision.Value ||
            control.World.Value > schedule.World.WorldGeneration.Value)
            throw new ArgumentException("Foreign channel control.");
        if (_prepared is not null)
        {
            Deferred.Hold(bytes, AnimationDeferralCause.Preparation);
            return null;
        }
        if (cadence.Value < schedule.Revision.Value ||
            (control.World.Value != 0 && control.World != schedule.World.WorldGeneration))
        {
            _commandSequence = control.Sequence;
            return Encode(AnimationOutputKind.Rejected, control.Sequence, control, control.From, cadence);
        }
        if (control.Target.Value >= Core.Presentation.TargetBase)
        {
            if (control.Kind != AnimationControlKind.Visibility || control.World != schedule.World.WorldGeneration ||
                control.Generation != schedule.World.Epoch.Value || _declared is null)
                throw new ArgumentException("Foreign declared visibility control.");
            _declared.SetVisible(control.Target, control.Property, control.Visible);
            _commandSequence = control.Sequence;
            return Encode(AnimationOutputKind.Acknowledgement, control.Sequence, control, control.From);
        }
        Controls.Validate(control);
        if (!Clock.TryMasterNow(received, out var now))
        {
            // A recalibrating mapping (counted ClockRecalibrated diagnostics) has no master time yet: the control
            // waits unapplied and unacknowledged, so the browser sends no other, until the mapping requalifies (Story 9.4b).
            Deferred.Hold(bytes, AnimationDeferralCause.Recalibrating);
            return null;
        }
        var applied = Controls.Apply(control,
            PhysicalTime.FromNanoseconds(checked((long)now.Lower)));
        if (applied.Started)
        {
            _lastOrdinal = Math.Max(_lastOrdinal, Core.Scheduling.Due(schedule.Settings.AnimationRate,
                new(checked((long)now.Lower))).Value);
            _appliedMoment = new(Math.Max(_appliedMoment.Value, checked((long)now.Lower)));
        }
        _commandSequence = control.Sequence;
        return Encode(AnimationOutputKind.Acknowledgement, control.Sequence, control, applied.Value);
    }

    private static void Emit(AnimationOutputKind kind, ulong ordinal, WorkshopAnimationControl control, float channel) =>
        SendOutput(Encode(kind, ordinal, control, channel));

    /// <summary>Writes one output record into the worker's one output buffer, which the next record overwrites.</summary>
    private static byte[] Encode(AnimationOutputKind kind, ulong ordinal, WorkshopAnimationControl control, float channel, CadenceRevision? cadence = null)
    {
        _ = Core.Codecs.Animation.Value(control.Property, channel);
        Output.AsSpan().Clear();
        Core.Codecs.Sessions.WriteTo(Peer.Session, Output.AsSpan(Core.Codecs.Animation.SessionOffset, RuntimeSessionId.ByteLength));
        BinaryPrimitives.WriteUInt64LittleEndian(Output.AsSpan(Core.Codecs.Animation.MasterOffset), Peer.Generation.Value);
        BinaryPrimitives.WriteUInt64LittleEndian(Output.AsSpan(Core.Codecs.Animation.CadenceOffset), (cadence ?? _schedule!.Value.Revision).Value);
        BinaryPrimitives.WriteUInt64LittleEndian(Output.AsSpan(Core.Codecs.Animation.OutputGenerationOffset), control.Generation);
        BinaryPrimitives.WriteUInt64LittleEndian(Output.AsSpan(Core.Codecs.Animation.OutputPulseOffset), ordinal);
        BinaryPrimitives.WriteInt64LittleEndian(Output.AsSpan(Core.Codecs.Animation.OutputAppliedAtOffset), _lastApplied.Value);
        BinaryPrimitives.WriteSingleLittleEndian(Output.AsSpan(Core.Codecs.Animation.OutputValueOffset), channel);
        BinaryPrimitives.WriteUInt16LittleEndian(Output.AsSpan(Core.Codecs.Animation.OutputPropertyOffset), (ushort)control.Property);
        BinaryPrimitives.WriteUInt32LittleEndian(Output.AsSpan(Core.Codecs.Animation.OutputKindOffset), (uint)kind);
        BinaryPrimitives.WriteUInt64LittleEndian(Output.AsSpan(Core.Codecs.Animation.OutputTargetOffset), control.Target.Value);
        BinaryPrimitives.WriteUInt64LittleEndian(Output.AsSpan(Core.Codecs.Animation.OutputWorldOffset), control.World.Value);
        BinaryPrimitives.WriteUInt32LittleEndian(Output.AsSpan(Core.Codecs.Animation.OutputEventOrdinalOffset), control.EventOrdinal);
        BinaryPrimitives.WriteSingleLittleEndian(Output.AsSpan(Core.Codecs.Animation.OutputEventPhaseOffset), control.EventPhase);
        return Output;
    }
}
