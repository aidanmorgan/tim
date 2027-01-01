using CuriousContraptions.Abstractions;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;

[assembly: SupportedOSPlatform("browser")]

namespace CuriousContraptions.Animation.Worker;

/// <summary>Independent owner of the declared animation channels. A world's channels have no clock of their own: this worker reads every
/// committed tick in order, so nothing that lasts for one tick is missed, and evaluates the channels at the animation pulses of the world's
/// time, each from the first tick at or after it. They leave as one batch that names its world and moment, and the page draws them at that
/// moment, however late they come.</summary>
public static partial class Program
{
    // The page draws at most this far behind the newest tick, so a worker that was held up longer goes on from here: a tenth of a second.
    private const uint LongestLagSteps = PhysicalTime.Frequency / 10;
    private const int NoTick = -1;

    private static IWorkshopDiagnostics? _diagnostics;
    private static IWorkshopDiagnostics Diagnostics => _diagnostics ?? throw new InvalidOperationException("Animation diagnostics are not installed.");
    private static ICoreServices? _core;
    private static ICoreServices Core => _core ?? throw new InvalidOperationException("Core provider is not installed.");
    private static RuntimeSessionId? _session;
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
    private static ulong _commandSequence, _controlFrame, _controlPulse;
    /// <summary>The first animation pulse of the world's time that is not evaluated yet, and the moment evaluated last.</summary>
    private static ulong _nextPulse;
    private static PhysicalTime _shown;
    /// <summary>A tick of a later installation was read before that installation's own control; the ring keeps it until then.</summary>
    private static bool _awaitingInstallation;
    private static ImmutableArray<AnimationChannelValue> _sentControls = [];
    private static byte[]? _output;
    private static byte[] Output => _output ?? throw new InvalidOperationException("Animation output is not installed.");
    private readonly record struct AuthorityOwner(CommandSequence Sequence, AuthorityRevision Revision, SimulationTick Tick);
    private readonly record struct Preparation(ScheduleControlHeader Header, WorkshopCadenceSettings Settings,
        SimulationEpoch World, SimulationTick Tick, WorkshopSimulationPhase Phase, IWorkshopDeclaredPresentation Presentation, WorkshopResponse Endpoint,
        ICompiledScene Scene, ScheduleTransition Transition, bool Retained);
    private static RuntimeSessionId Session => _session ?? throw new InvalidOperationException("Animation session is not installed.");

    [JSImport("observation", "workshopAnimation")]
    private static partial void PublishObservation(byte[] bytes);
    [JSExport]
    public static void ReportObservationFailure(string detail) =>
        Diagnostics.Fault(FaultSite.TraceFlush, new InvalidOperationException(detail));

    public static void Main() { }
    [JSImport("now", "workshopAnimation")] private static partial double NativeMilliseconds();
    [JSImport("reply", "workshopAnimation")] private static partial void SendReply(byte[] bytes);
    [JSImport("batch", "workshopAnimation")] private static partial void SendBatch(byte[] bytes);

    [JSExport]
    public static void Bootstrap(byte[] bytes) => Start(bytes, PublishObservation);

    /// <summary>Starts the worker for the session that <paramref name="bytes"/> names; its diagnostics go to <paramref name="observe"/>.</summary>
    public static void Start(byte[] bytes, Action<byte[]> observe)
    {
        if (_session is not null) throw new InvalidOperationException("Animation session cannot be replaced.");
        var core = RuntimeProviders.Core();
        var animation = RuntimeProviders.Animation();
        var session = core.Codecs.Sessions.Read(bytes);
        IWorkshopDiagnostics diagnostics = null!;
        diagnostics = core.CreateDiagnostics(record => diagnostics.Publish(record, session,WorkshopRuntimeRole.Animation, observe));
        var controls = core.CreateAnimationTracks(animation);
        var deferred = core.CreateAnimationDeferral(diagnostics);
        var output = new byte[core.Codecs.Animation.OutputBytes];
        _core = core; _animation = animation; _diagnostics = diagnostics; _controls = controls;
        _deferred = deferred; _output = output; _session = session;
    }

    /// <summary>The player interface's channels run on this worker's own elapsed time: they belong to no world.</summary>
    [JSExport]
    public static void Service() => EvaluateControls(CaptureNativeTime(), SendBatch);

    /// <summary>Evaluates the interface's channels at each animation pulse of this worker's own time and sends them when one has changed.</summary>
    public static void EvaluateControls(MonotonicNanoseconds now, Action<byte[]> send)
    {
        if (_schedule is not { } schedule || _prepared is not null) return;
        var pulse = Core.Scheduling.Due(schedule.Settings.AnimationRate, new(now.Value)).Value;
        if (pulse <= _controlPulse) return;
        _controlPulse = pulse;
        var time = PhysicalTime.FromNanoseconds(now.Value);
        Controls.Advance(checked(++_controlFrame), time);
        var values = ImmutableArray.CreateBuilder<AnimationChannelValue>();
        for (var i = 0; i < Controls.Capacity; i++)
            if (Controls.TryRead(i, out var control, out var value))
                values.Add(new(control.Target, control.Generation, control.Property, value));
        var channels = values.ToImmutable();
        if (channels.AsSpan().SequenceEqual(_sentControls.AsSpan())) return;
        _sentControls = channels;
        send(Core.Codecs.Animation.Channels(new(Session, default, time, channels)));
    }

    /// <summary>The number of the tick to read next, or <see cref="NoTick"/>: the one after the tick read last, once
    /// <paramref name="newest"/> has reached it. Only a worker that was held up passes over ticks, with the pulses that the page can no
    /// longer draw.</summary>
    [JSExport]
    public static int WantedTick(int newest)
    {
        if (_awaitingInstallation || _prepared is not null || _schedule is not { World.Playback: WorldPlayback.Running } schedule) return NoTick;
        var steps = schedule.Settings.PhysicalStepsPerCommit;
        var next = checked((int)_declared!.Endpoint.Read.Tick.Value + 1);
        var lag = (int)(LongestLagSteps / steps);
        if (newest > next + lag)
        {
            next = newest - lag;
            _nextPulse = Math.Max(_nextPulse, PulseAfter(schedule.Settings.AnimationRate, new(checked((ulong)(next - 1) * steps))));
        }
        return next <= newest ? next : NoTick;
    }

    private static PhysicalTime Moment(PulseRate rate, ulong pulse) =>
        PhysicalTime.FromRatio((UInt128)pulse * rate.Denominator, rate.Numerator);

    private static ulong PulseAfter(PulseRate rate, PhysicalTime moment)
    {
        var pulse = checked((ulong)((UInt128)moment.Ordinal * rate.Numerator / (PhysicalTime.Frequency * (ulong)rate.Denominator)));
        while (Moment(rate, pulse) <= moment) pulse++;
        return pulse;
    }

    [JSExport]
    public static void ScheduleControl(byte[] bytes) => ReceiveScheduleControl(bytes, CaptureNativeTime(), SendBatch, SendReply);

    private static MonotonicNanoseconds CaptureNativeTime() => MonotonicNanoseconds.FromMilliseconds(NativeMilliseconds());

    /// <summary>Receives a one-way control from the Simulation transport. Nothing is sent back to it; an installation's channels, and the
    /// answer to a control that waited for it, go to the page.</summary>
    public static void ReceiveScheduleControl(byte[] bytes, MonotonicNanoseconds now, Action<byte[]> send, Action<byte[]> reply)
    {
        var header = Core.Codecs.Schedules.ReadHeader(bytes);
        if (header.Session != Session || header.Sender != WorkshopRuntimeRole.Simulation || header.Recipient != WorkshopRuntimeRole.Animation)
            throw new ArgumentException("Wrong Animation schedule identity or route.");
        _awaitingInstallation = false;
        Preparation? takenBack = null;
        var data = bytes.AsSpan(Core.Codecs.Schedules.HeaderBytes);
        switch (header.Kind)
        {
            case ScheduleControlKind.Prepare:
                PrepareSchedule(data, header); return;
            case ScheduleControlKind.Commit:
                CommitSchedule(bytes, header, send); break;
            case ScheduleControlKind.Abort:
                takenBack = _prepared; AbortSchedule(header); break;
            default: throw new ArgumentException("Unsupported Animation schedule control.");
        }
        if (Deferred.Release() is { } held && AnswerHeld(held, takenBack, now, send) is { } answer) reply(answer);
    }

    private static void PrepareSchedule(ReadOnlySpan<byte> data, ScheduleControlHeader header)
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
        ValidatePlaybackEndpoint(endpoint.Read, transition);
        var proposal = _proposals.Stage(_schedule, _declared?.Endpoint.Phase ?? WorkshopSimulationPhase.Uninitialized, header, settings, endpoint, transition);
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
            retained ? _declared! : Core.Presentation.Create(Animation, construction, endpoint), endpoint, construction, transition, retained);
        _proposals = proposal;
    }

    private static ICompiledScene ValidatePreparedScene(WorkshopResponse endpoint,
        WorkshopCadenceSettings settings, ScheduleTransition transition)
    {
        var construction = WorkshopSchedule.PreparedScene(endpoint, _scene);
        if (construction.Settings != settings)
            throw new ArgumentException("Prepared endpoint has other settings than its scene.");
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
            ScheduleTransition.Configure or ScheduleTransition.Step or ScheduleTransition.Reset => (WorkshopSimulationPhase?)null,
            _ => throw new ArgumentOutOfRangeException(nameof(transition), transition, null)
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

    // Only a running world commits ticks without a control, so only a Prepare out of Running may name a tick this consumer
    // never read; every other predecessor's endpoint arrived with its own install.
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
        // This consumer sees a running world's ticks only through the reads it took (ENGINE-ONE-WAY-INSTALL D5). A Prepare
        // out of Running counts them to its endpoint when that endpoint follows the last read; any other endpoint (a Reset's
        // authored read) leaves them unobserved, and they are bounded by the Run's tick limit, the most the world can have committed.
        var observed = incumbent.Phase != WorkshopSimulationPhase.Running ? incumbent.Read.Tick.Value
            : Core.Presentation.FollowsRunningEndpoint(endpoint.Read, incumbent.Read) ? endpoint.Read.Tick.Value
            : _schedule!.Value.Settings.RunTickLimit;
        var ticks = (Int128)observed - owner.Tick.Value;
        // Outside Building an unseen Cancel needs both an earlier target and its own command.
        var possibleWriters = incumbent.Phase == WorkshopSimulationPhase.Building ? gap : gap / 2;
        return gap >= 0 && ticks >= 0 && revision <= (Int128)owner.Revision.Value + ticks + 1 + possibleWriters;
    }

    private static void CommitSchedule(byte[] bytes, ScheduleControlHeader header, Action<byte[]> send)
    {
        var schedule = Core.Codecs.Schedules.ReadCommit(bytes, out _);
        if (_prepared is not { } candidate || !Matches(candidate.Header, header) ||
            candidate.Settings != schedule.Settings || candidate.World != schedule.World.WorldGeneration ||
            candidate.Tick != schedule.World.AnchorTick || !Core.Presentation.MatchesPlayback(candidate.Phase, schedule.World.Playback))
            throw new ArgumentException("Animation Commit lacks its matching prepared endpoint.");
        Controls.RetireWorld(schedule.World.WorldGeneration);
        if (candidate.Retained) candidate.Presentation.Rebind(candidate.Scene, candidate.Endpoint);
        _declared = candidate.Presentation;
        _scene = candidate.Scene;
        _installedRead = candidate.Endpoint.Read;
        _physicalPublication = _physicalPublication with { Endpoint = candidate.Endpoint.Read };
        if (candidate.Transition != ScheduleTransition.Completed)
            _authorityOwner = new(candidate.Endpoint.Sequence, candidate.Endpoint.Read.Revision, candidate.Endpoint.Read.Tick);
        _schedule = schedule; _prepared = null;
        _shown = new(checked(schedule.World.AnchorTick.Value * schedule.Settings.PhysicalStepsPerCommit));
        _nextPulse = PulseAfter(schedule.Settings.AnimationRate, _shown);
        PublishWorld(_shown, send);
    }

    private static void AbortSchedule(ScheduleControlHeader header)
    {
        if (_prepared is not { } aborting || !Matches(aborting.Header, header))
            throw new ArgumentException("Animation Abort does not own preparation.");
        _prepared = null;
    }

    /// <summary>Evaluates the installed world's channels at one moment and sends them together.</summary>
    private static void PublishWorld(PhysicalTime moment, Action<byte[]> send)
    {
        var samples = _declared!.Advance(moment);
        _shown = moment;
        if (_scene!.Presentation.Length == 0) return;
        var values = ImmutableArray.CreateBuilder<AnimationChannelValue>(samples.Count);
        foreach (var sample in samples)
            values.Add(new(sample.Target, 0, sample.Value.Property, BitConverter.UInt32BitsToSingle(sample.Value.CanonicalBits)));
        send(Core.Codecs.Animation.Channels(new(Session, _schedule!.Value.World.WorldGeneration, moment, values.ToImmutable())));
    }

    /// <summary>Story 9A.23 D5: the world whose events and ticks this worker reads, the installed one (0 while none is installed or an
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
    public static void CommittedRead(byte[] bytes) => ReceiveCommittedRead(bytes, SendBatch);

    /// <summary>Takes the tick that <see cref="WantedTick"/> asked for and evaluates every animation pulse up to it. A tick that belongs to
    /// an installation still on its way is read again after the next schedule control.</summary>
    public static void ReceiveCommittedRead(byte[] bytes, Action<byte[]> send)
    {
        var response = Core.Codecs.Commands.DecodeResponse(bytes);
        if (_schedule is not { } schedule || _declared is null || _scene is null || _prepared is not null)
            throw new ArgumentException("Animation physical delivery requires its installed owner.");
        if (response.Projection.Value > schedule.World.Epoch.Value) { _awaitingInstallation = true; return; }
        var committed = _declared.Endpoint;
        var publication = Core.Presentation.StagePhysicalPublication(schedule, committed.Phase, committed.Read,
            _physicalPublication, response);
        Core.Presentation.ValidateInstalledRead(Session, schedule, _scene, _installedRead, committed.Read, response);
        var ticks = (Int128)response.Read.Tick.Value - committed.Read.Tick.Value;
        if (ticks < 0 || (Int128)committed.Read.Revision.Value + ticks > response.Read.Revision.Value)
            throw new ArgumentException("Animation publication regresses committed authority.");
        _declared.Accept(response);
        _physicalPublication = publication;
        var rate = schedule.Settings.AnimationRate;
        var reached = new PhysicalTime(checked(response.Read.Tick.Value * schedule.Settings.PhysicalStepsPerCommit));
        for (var moment = Moment(rate, _nextPulse); moment <= reached; moment = Moment(rate, ++_nextPulse))
            PublishWorld(moment, send);
    }

    private static bool Matches(ScheduleControlHeader first, ScheduleControlHeader second) =>
        first.Session == second.Session && first.Revision == second.Revision && first.Projection == second.Projection;

    [JSExport]
    public static void AnimationControl(byte[] bytes)
    {
        if (ReceiveAnimationControl(bytes, CaptureNativeTime(), SendBatch) is { } reply) SendReply(reply);
    }

    /// <summary>Applies one main-thread control and returns the reply that settles its lease: an Acknowledgement, or a Rejected when
    /// the control's installation has retired. A deferred control has no reply until it is released. The page hears of an installation by
    /// another route than this worker, so a control can come before the installation that it names; it waits for it.</summary>
    public static byte[]? ReceiveAnimationControl(byte[] bytes, MonotonicNanoseconds now, Action<byte[]> send)
    {
        var (control, cadence) = ReadControl(bytes);
        if (control.Sequence <= _commandSequence) throw new ArgumentException("Foreign channel control.");
        if (_prepared is not null || _schedule is not { } schedule ||
            NamesLater(control, cadence, schedule.Revision, schedule.World.WorldGeneration, schedule.World.Epoch))
        {
            Deferred.Hold(bytes, AnimationDeferralCause.Preparation);
            return null;
        }
        if (cadence.Value < schedule.Revision.Value ||
            (control.World.Value != 0 && control.World != schedule.World.WorldGeneration))
            return Refuse(control, cadence);
        if (control.Target.Value >= Core.Presentation.TargetBase)
        {
            // Run, Pause and the like keep the world and its presentation, so a change sent just before one of them still holds.
            if (control.Kind != AnimationControlKind.Visibility || control.World != schedule.World.WorldGeneration || _declared is null)
                throw new ArgumentException("Foreign declared visibility control.");
            _declared.SetVisible(control.Target, control.Property, control.Visible);
            _commandSequence = control.Sequence;
            // The world may stand still, so the change does not wait for its next pulse.
            PublishWorld(_shown, send);
            return Encode(AnimationOutputKind.Acknowledgement, control, control.From, cadence);
        }
        Controls.Validate(control);
        var applied = Controls.Apply(control, PhysicalTime.FromNanoseconds(now.Value));
        _commandSequence = control.Sequence;
        return Encode(AnimationOutputKind.Acknowledgement, control, applied.Value, cadence);
    }

    private static (WorkshopAnimationControl Control, CadenceRevision Cadence) ReadControl(byte[] bytes)
    {
        if (bytes.Length != Core.Codecs.Animation.ControlBytes) throw new ArgumentException("Animation control has another length.");
        var cadence = new CadenceRevision(BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(Core.Codecs.Animation.CadenceOffset)));
        cadence.Validate();
        return (Core.Codecs.Animation.ReadControl(bytes, Session, cadence), cadence);
    }

    /// <summary>Whether a control names a later installation than the one given. A control of a declared channel has the projection as its
    /// generation; one of the interface counts its own.</summary>
    private static bool NamesLater(WorkshopAnimationControl control, CadenceRevision cadence, CadenceRevision revision, SimulationEpoch world,
        ProjectionEpoch projection) =>
        cadence.Value > revision.Value || control.World.Value > world.Value ||
        (control.Target.Value >= Core.Presentation.TargetBase && control.Generation > projection.Value);

    private static byte[] Refuse(WorkshopAnimationControl control, CadenceRevision cadence)
    {
        _commandSequence = control.Sequence;
        return Encode(AnimationOutputKind.Rejected, control, control.From, cadence);
    }

    /// <summary>Answers a control that has waited: refused when it waited for the installation that was taken back just now, or else as if it
    /// came now, so it may wait on.</summary>
    private static byte[]? AnswerHeld(byte[] held, Preparation? takenBack, MonotonicNanoseconds now, Action<byte[]> send)
    {
        var (control, cadence) = ReadControl(held);
        var installed = _schedule ?? default;
        return takenBack is { } gone &&
            NamesLater(control, cadence, installed.Revision, installed.World.WorldGeneration, installed.World.Epoch) &&
            !NamesLater(control, cadence, gone.Header.Revision, gone.World, gone.Header.Projection)
            ? Refuse(control, cadence) : ReceiveAnimationControl(held, now, send);
    }

    /// <summary>Writes one reply into the worker's one output buffer, which the next reply overwrites.</summary>
    private static byte[] Encode(AnimationOutputKind kind, WorkshopAnimationControl control, float channel, CadenceRevision cadence)
    {
        _ = Core.Codecs.Animation.Value(control.Property, channel);
        Output.AsSpan().Clear();
        Core.Codecs.Sessions.WriteTo(Session, Output.AsSpan(Core.Codecs.Animation.SessionOffset, RuntimeSessionId.ByteLength));
        BinaryPrimitives.WriteUInt64LittleEndian(Output.AsSpan(Core.Codecs.Animation.CadenceOffset), cadence.Value);
        BinaryPrimitives.WriteUInt64LittleEndian(Output.AsSpan(Core.Codecs.Animation.OutputGenerationOffset), control.Generation);
        BinaryPrimitives.WriteUInt64LittleEndian(Output.AsSpan(Core.Codecs.Animation.OutputSequenceOffset), control.Sequence);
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
