using CuriousContraptions.Bundle;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.InteropServices.JavaScript;
using System.Threading;
using System.Threading.Tasks;

namespace CuriousContraptions.Gpu;

public readonly record struct WorkshopClientId(int Value);
public sealed class WorkshopTransportException(WorkshopCommandIdentity identity, WorkshopTransportState state, Exception cause)
    : Exception("Workshop operation is indeterminate; recovery may require page reload.", cause)
{
    public WorkshopCommandIdentity Identity { get; } = identity;
    public WorkshopTransportState State { get; } = state;
}

/// <summary>Main-thread transport only; canonical state and numerical decisions remain in the worker.</summary>
public sealed partial class BrowserWorkshopClient : IWorkshopClient, ITickSource
{
    private readonly ICoreServices _core;
    private readonly IBundleServices _bundle;
    private readonly IWorkshopBrowserTransport _transport;
    private WorkshopClientId _id;
    private WorkshopClockPeer? _peer;
    private IClockMapping? _clock;
    private bool _started;
    private WorkshopClockPeer Peer => _peer ?? throw new InvalidOperationException("Master bootstrap is not installed.");
    private IClockMapping Clock => _clock ?? throw new InvalidOperationException("Master bootstrap is not installed.");
    private readonly IWorkshopShownTicks _shown;
    private WorkshopConstruction _construction = new(new(1), WorkshopCadenceSettings.Default(), WorkshopInstances.Empty);
    private ulong _sequence;
    private const int ReliableCapacity = 2;
    private readonly List<CommandDelivery> _deliveries = new(ReliableCapacity);
    private int _charged;
    private Exception? _retirementCause;
    private bool _disposed;
    private readonly IMemoryQueryOwner _memoryQuery;
    private readonly IWorkshopClientCursor _cursor;
    private readonly WorkshopObservation _observation;
    public IWorkshopObservation Observation => _observation;
    public IWorkshopDiagnostics Diagnostics { get; }
    public WorkshopCommandIdentity? Pending
    {
        get
        {
            for (var index = _deliveries.Count - 1; index >= 0; index--)
                if (_deliveries[index] is { CancelledAtIngress: false } delivery &&
                    delivery.Command.Kind != WorkshopCommandKind.Cancel) return delivery.Identity;
            return null;
        }
    }
    public WorkshopTransportState TransportState
    {
        get
        {
            if (_disposed) return WorkshopTransportState.RecoveryBlocked;
            var state = (WorkshopTransportState)_transport.Status(_id.Value);
            if (!ClosedSet.IsDefined(state)) throw new InvalidOperationException("Unknown transport state.");
            return state;
        }
    }
    public SimulationEpoch Epoch => _cursor.Epoch;
    public AuthorityRevision Revision => _cursor.Revision;
    private BrowserWorkshopClient(ICoreServices core, IBundleServices bundle, WorkshopObservation observation, IWorkshopBrowserTransport transport, IWorkshopDiagnostics diagnostics)
    {
        var session = observation.Session;
        session.Validate(); _core = core; _bundle = bundle; _cursor = core.CreateClientCursor(session); _transport = transport;
        _shown = core.CreateShownTicks(); _memoryQuery = core.Memory.CreateOwner();
        Diagnostics = diagnostics;
        _observation = observation;
    }

    public static async Task<BrowserWorkshopClient> Create(ICoreServices core, IBundleServices bundle, IWorkshopDiagnostics? diagnostics = null)
    {
        var journal = diagnostics ?? core.CreateDiagnostics();
        var observation = WorkshopObservation.Begin(core, journal);
        try
        {
            if (!OperatingSystem.IsBrowser())
                throw new PlatformNotSupportedException("This Workshop requires a browser environment.");
            await BrowserWorkshopObservation.Start(core.Presentation, observation);
            return await Create(core, bundle, observation, journal);
        }
        catch (Exception error)
        {
            journal.Fault(FaultSite.Startup, error);
            observation.Retire(error.ToString());
            throw;
        }
    }

    internal static async Task<BrowserWorkshopClient> Create(ICoreServices core, IBundleServices bundle, WorkshopObservation observation, IWorkshopDiagnostics diagnostics)
    {
        try
        {
            if (!OperatingSystem.IsBrowser())
                throw new PlatformNotSupportedException("This Workshop requires a browser environment.");
            using var document = JSHost.GlobalThis.GetPropertyAsJSObject("document")
                ?? throw new InvalidOperationException("A browser document is required.");
            var baseUri = document.GetPropertyAsString("baseURI")
                ?? throw new InvalidOperationException("The document resource origin is unavailable.");
            await JSHost.ImportAsync("workshopClient", new Uri(new Uri(baseUri), "workshop-client.js").AbsoluteUri);
            return await Create(core, bundle, observation, new BrowserWorkshopTransport(core.Clocks), diagnostics);
        }
        catch (Exception error)
        {
            diagnostics.Fault(FaultSite.Startup, error);
            observation.Retire(error.ToString());
            throw;
        }
    }

    internal static async Task<BrowserWorkshopClient> Create(ICoreServices core, IBundleServices bundle, WorkshopObservation observation, IWorkshopBrowserTransport transport, IWorkshopDiagnostics diagnostics)
    {
        ArgumentNullException.ThrowIfNull(transport);
        var session = observation.Session;
        var identity = new byte[16];
        BinaryPrimitives.WriteUInt64LittleEndian(identity, session.Low);
        BinaryPrimitives.WriteUInt64LittleEndian(identity.AsSpan(8), session.High);
        var client = new BrowserWorkshopClient(core, bundle, observation, transport, diagnostics);
        try
        {
            var settings = client._construction.Settings;
            client._id = new(await client._transport.CreateClient(identity,
                [core.Codecs.Clocks.PeerBytes, core.Codecs.Clocks.ProbeBytes, core.Codecs.Clocks.ReplyBytes],
                (int)WorkshopBuild.CaptureMode, settings.Presentation == PresentationCadence.AdmittedDisplay, client.ReceiveClockReply, client.ReceiveRead, client.ReceiveSchedule, client.ReceiveAnimation, client.ReceiveChannels,
                client.Service, client.ReceiveObservation, client.ReceiveObservationFailure, client.ReceiveRetirement, client.ReceiveAnimationRetirement));
            client._observation.BindEvents(() => client._transport.OpenObservationEvents(client._id.Value),
                (cursor, epoch) => client._transport.ReadObservationEvents(client._id.Value, cursor, epoch.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                cursor => client._transport.CloseObservationEvents(client._id.Value, cursor));
            var peer = core.Codecs.Clocks.DecodePeer(client._transport.MasterBootstrap(client._id.Value));
            if (peer.Session != session || peer.Generation.Value != 1 || peer.RequesterGeneration.Value != 1 ||
                peer.RequesterRole != WorkshopRuntimeRole.Browser)
                throw new ArgumentException("Unexpected master bootstrap identity.");
            client._peer = peer;
            client._clock = core.Clocks.CreateMapping(peer, client.Diagnostics);
            client._transport.ActivateClient(client._id.Value);
            if (settings.Presentation == PresentationCadence.AdmittedDisplay)
            {
                var display = client._transport.DisplayRate(client._id.Value);
                client._admittedDisplay = new(checked((uint)display[0]), checked((uint)display[1]));
                settings = settings with { PresentationRate = client._admittedDisplay };
            }
            while (!client.Clock.IsQualified || !client._transport.AnimationReady(client._id.Value))
            {
                client.ThrowIfTransportFailed();
                await Task.Delay(10);
            }
            var initialized = await client.Execute(WorkshopCommandKind.Initialize, settings: settings);
            if (initialized.Response.Result.Outcome != WorkshopCommandOutcome.Applied)
                throw new InvalidOperationException("The WebGPU simulation worker could not initialize.");
            client._started = true;
            return client;
        }
        catch (Exception error)
        {
            client.Diagnostics.Fault(FaultSite.Startup, error);
            observation.Retire(error.ToString());
            // An unstarted client retires locally (DisposeAsync's startup path); the worker never saw a command.
            await client.DisposeAsync();
            throw;
        }
    }

    public Task<WorkshopDelivery> Execute(WorkshopCommandKind kind, WorkshopConstruction? construction = null, WorkshopCommandIdentity? target = null, WorkshopCadenceSettings? settings = null, WorkshopRunControl? runControl = null, RopeSpanId? cut = null, Action<ICompiledScene>? beforeConstruct = null)
    {
        WorkshopNativePreparation.Validate(kind, construction, beforeConstruct);
        _memoryQuery.AdmitCommand(kind);
        return ExecuteCore(kind, construction, target, settings, runControl, cut, beforeConstruct);
    }

    public IPhysicsSceneDeclaration InstalledPhysics => (_compiledScene ??
        throw new InvalidOperationException("Workshop has no installed scene.")).Physics;
    public System.Collections.Immutable.ImmutableArray<RunControlRow> RunControls => _compiledScene?.RunControls ?? [];

    internal sealed class CommandDelivery(WorkshopCommand command, WorkshopConstruction? authored, ulong readOrder)
    {
        public WorkshopCommand Command { get; } = command;
        public WorkshopConstruction? Authored { get; } = authored;
        public ulong ReadOrder { get; } = readOrder;
        public WorkshopCommandIdentity Identity => new(Command.Sequence, Command.Epoch, Command.Revision, Command.Cadence, Command.Projection);
        public CommittedInstallation? Installation { get; set; }
        public AcknowledgementOwner? Arrival { get; set; }
        public bool CancelledAtIngress { get; set; }
        public bool PreparationAborted { get; set; }
        public bool CancelTargetAbortedBeforeSend { get; set; }
        public System.Runtime.ExceptionServices.ExceptionDispatchInfo? ArrivalFault { get; set; }
    }

    internal readonly record struct ReadOwner(WorkshopSchedule Schedule, ICompiledScene Scene, WorkshopRead Seed, WorkshopRead Latest,
        WorkshopRead Witness, ImmutableDictionary<RopeRouteId, RopeCutCommit> PendingCuts);
    internal enum CancelPreparation { Unprepared, AwaitingAbort, AbortedBeforeSend, AbortedAfterSend }
    internal sealed record AcknowledgementOwner(ReadOwner? Read, WorkshopSimulationPhase Phase, ulong ReadOrder,
        bool AwaitingInstallation, bool OtherOperationBusy,
        CommandDelivery? CancelTarget, CancelPreparation Preparation);
    internal sealed record CommittedInstallation(WorkshopSchedule Schedule, ulong ReadOrder);
    internal readonly record struct OrderedAcknowledgement(WorkshopSchedule? Schedule, ulong ReadOrder, bool Publishes,
        WorkshopSimulationPhase NextPhase, RopeRouteId? CutRoute);

    private ImmutableDictionary<RopeRouteId, RopeCutCommit> _pendingCutRoutes = ImmutableDictionary<RopeRouteId, RopeCutCommit>.Empty;

    private ReadOwner? InstalledReadOwner() =>
        _schedule is { } schedule && _compiledScene is { } scene
            ? new(schedule, scene, _installedRead, _orderedRead, _physicalPublication.Endpoint, _pendingCutRoutes) : null;

    private async Task<WorkshopDelivery> ExecuteCore(WorkshopCommandKind kind, WorkshopConstruction? construction = null, WorkshopCommandIdentity? target = null, WorkshopCadenceSettings? settings = null, WorkshopRunControl? runControl = null, RopeSpanId? cut = null, Action<ICompiledScene>? beforeConstruct = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfTransportFailed();
        if (_charged >= ReliableCapacity) throw new InvalidOperationException("Workshop command queue is full.");
        if (kind == WorkshopCommandKind.Construct && _deliveries.Exists(delivery =>
            delivery.Authored is not null && delivery.Installation is null && delivery.Arrival is null))
            throw new InvalidOperationException("A construction candidate already owns the client.");
        var delivery = PrepareCommand(kind, construction, target, settings, runControl, cut);
        var command = delivery.Command;
        WorkshopNativePreparation.Stage(command.Scene, beforeConstruct);
        var bytes = _core.Codecs.Commands.EncodeCommand(command);
        var key = new byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64LittleEndian(key, command.Sequence.Value);
        _deliveries.Add(delivery);
        _charged++;
        _sequence = command.Sequence.Value;
        try
        {
            if (delivery.Authored is { } original) _observation.Associate(command, original);
            if (kind == WorkshopCommandKind.Run) _observation.BeginRun(command);
            try
            {
                delivery.CancelTargetAbortedBeforeSend = EligibleCancelTarget(command)?.PreparationAborted == true;
                await _transport.Send(_id.Value, bytes, key, () => CaptureAcknowledgementArrival(delivery));
            }
            catch (Exception error)
            {
                if (_retirementCause is WorkshopDispatchRetiredException disposed) throw Indeterminate(delivery, disposed);
                throw new WorkshopTransportException(delivery.Identity, IndeterminateState(error), error);
            }
            if (_retirementCause is { } cause) throw Indeterminate(delivery, cause);
            var received = _transport.Acknowledgement(_id.Value, key);
            delivery.ArrivalFault?.Throw();
            var arrival = delivery.Arrival ?? throw new ArgumentException("Acknowledgement has no ordered transport arrival.");
            var response = _core.Codecs.Commands.DecodeResponse(received);
            return AdmitAcknowledgement(delivery, arrival, response, _orderedPhase, _ =>
            {
                _transport.CompleteAcknowledgement(_id.Value, key);
                _charged--;
            });
        }
        catch (JSException) when (_retirementCause is { } cause)
        {
            throw Indeterminate(delivery, cause);
        }
        finally
        {
            // An early refused response still owns its transport seat and exact target until settlement or retirement.
            if (_disposed || delivery.ArrivalFault is null || delivery.Arrival is not { AwaitingInstallation: true } ||
                delivery.Installation is not null || delivery.CancelledAtIngress)
                CompleteDelivery(delivery);
        }
    }

    private WorkshopTransportException Indeterminate(CommandDelivery delivery, Exception cause) =>
        new(delivery.Identity, IndeterminateState(cause), cause);

    private WorkshopTransportState IndeterminateState(Exception cause) =>
        cause is WorkshopDispatchRetiredException || _retirementCause is not null ? WorkshopTransportState.Indeterminate : TransportState;

    private void CompleteDelivery(CommandDelivery delivery)
    {
        if (_deliveries.Remove(delivery)) _observation.CompleteCandidate(delivery.Command);
    }



    private CommandDelivery PrepareCommand(WorkshopCommandKind kind, WorkshopConstruction? construction,
        WorkshopCommandIdentity? target, WorkshopCadenceSettings? settings, WorkshopRunControl? runControl, RopeSpanId? cut)
    {
        if (_sequence == ulong.MaxValue) throw new InvalidOperationException("Workshop command sequence is exhausted.");
        var sequence = new CommandSequence(_sequence + 1);
        // Pause targets the current drained endpoint; physical commits may advance after B sends it.
        var revisionKind = kind is WorkshopCommandKind.Pause or WorkshopCommandKind.Reset or WorkshopCommandKind.Cancel or WorkshopCommandKind.Dispose or WorkshopCommandKind.ConfigureRunControl
            or WorkshopCommandKind.ObserveMemory or WorkshopCommandKind.CutRope
            ? ExpectedRevisionKind.Any : ExpectedRevisionKind.Exact;
        WorkshopConstruction? authored = kind switch
        {
            WorkshopCommandKind.Initialize => _construction with { Settings = settings!.Value },
            WorkshopCommandKind.Construct => construction!.Value,
            WorkshopCommandKind.ConfigureCadence => _construction with { Settings = settings!.Value },
            _ => null
        };
        var scene = authored is { } source
            ? WorkshopSceneCompiler.Compile(_core, _bundle, source, new(Peer.Session.Low, Peer.Session.High), new(sequence.Value)) : null;
        var command = new WorkshopCommand(sequence, kind, Epoch,
            revisionKind == ExpectedRevisionKind.Any ? default : Revision, scene, target, revisionKind, Peer.Session,
            _schedule?.Revision ?? default, _schedule?.World.Epoch ?? default, runControl, cut);
        return new(command, authored, _cursor.ReadOrder);
    }

    internal AcknowledgementOwner CaptureAcknowledgementOwner(CommandDelivery delivery)
    {
        var target = EligibleCancelTarget(delivery.Command);
        var preparation = target?.PreparationAborted == true
            ? delivery.CancelTargetAbortedBeforeSend ? CancelPreparation.AbortedBeforeSend : CancelPreparation.AbortedAfterSend
            : target is not null && target == _preparation?.Owner ? CancelPreparation.AwaitingAbort : CancelPreparation.Unprepared;
        var otherOperationBusy = (_preparation is { } other && other.Owner != delivery) ||
            EarlierWorkerOperationAwaitingTerminal(delivery);
        return new(InstalledReadOwner(), _orderedPhase, _cursor.ReadOrder, _preparation?.Owner == delivery,
            otherOperationBusy, target, preparation);
    }

    // Worker terminal reservations are FIFO.
    private bool EarlierWorkerOperationAwaitingTerminal(CommandDelivery delivery) =>
        _schedule is { } active && _deliveries.Exists(candidate =>
            candidate.Command.Sequence.Value < delivery.Command.Sequence.Value && candidate.Arrival is null &&
            candidate.Command.Kind is not (WorkshopCommandKind.Cancel or WorkshopCommandKind.Dispose or WorkshopCommandKind.ObserveMemory) &&
            (candidate.Installation?.Schedule == active || MatchesRoute(candidate.Command, active)));

    private void CaptureAcknowledgementArrival(CommandDelivery delivery)
    {
        var arrival = CaptureAcknowledgementOwner(delivery);
        delivery.Arrival = arrival;
        try
        {
            var response = _core.Codecs.Commands.DecodeResponse(_transport.EventBytes(_id.Value));
            var order = WorkshopAcknowledgementOrder.ForReceipt(delivery.Command.Kind, response, _orderedPhase);
            var received = _transport.EventTime(_id.Value);
            var lost = LostTick(response, order.WritesAuthority ? 1u : 0u, received);
            if (lost is not null) delivery.Arrival = arrival = arrival with { Read = lost };
            var (phase, latest) = (_orderedPhase, _orderedRead);
            var ordered = AdmitAcknowledgementArrival(delivery, arrival, response, received, ref phase, ref latest);
            if (lost is { } place) MoveTo(place);
            (_orderedPhase, _orderedRead) = (phase, latest);
            if (ordered.CutRoute is { } route)
                _pendingCutRoutes = _pendingCutRoutes.Add(route, new(delivery.Command.Cut!.Value, response.Read.PhysicalRevision));
            if (response.Result.Outcome == WorkshopCommandOutcome.Applied && arrival.CancelTarget is { } cancelled)
            {
                cancelled.CancelledAtIngress = true;
                if (cancelled.ArrivalFault is not null) CompleteDelivery(cancelled);
            }
        }
        catch (Exception error) when (error is ArgumentException or WireFaultException)
        {
            delivery.ArrivalFault = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error);
        }
    }

    private CommandDelivery? EligibleCancelTarget(WorkshopCommand cancel)
    {
        if (cancel.Kind != WorkshopCommandKind.Cancel || cancel.Target is not { } identity ||
            _schedule is not { } schedule || cancel.Session != Peer.Session ||
            !MatchesRoute(cancel, schedule) || identity.Sequence.Value >= cancel.Sequence.Value || identity.Epoch != cancel.Epoch ||
            identity.Cadence != cancel.Cadence || identity.Projection != cancel.Projection)
            return null;
        // The transport callback pins the exact outer reservation even if its payload later refuses.
        return _deliveries.Find(target => target.Identity == identity &&
            target.Arrival is not { AwaitingInstallation: false } &&
            target.Installation is null && !target.CancelledAtIngress && target.Command.Kind is
                WorkshopCommandKind.Construct or WorkshopCommandKind.ConfigureCadence or WorkshopCommandKind.Reset);
    }

    private static void RecordOrderedRead(ref WorkshopRead latest, WorkshopRead read)
    {
        if (read.Tick.Value >= latest.Tick.Value) latest = read;
    }

    private static void ValidatePendingCuts(WorkshopRead previous, WorkshopRead next,
        ImmutableDictionary<RopeRouteId, RopeCutCommit> cuts)
    {
        if (previous.Epoch == next.Epoch && next.PhysicalRevision.Value > previous.PhysicalRevision.Value)
            IPhysicsSceneDeclaration.ValidateRopeAdvance(previous, next, cuts);
    }

    /// <summary>The ring keeps the newest ticks only, so a page that was held up can meet a message about a tick that never reached it. The
    /// message carries that tick and its revision, and it is checked against that tick. A lost tick is never a fault. Returns the page's
    /// place at the lost tick, or nothing if none was lost. For an answer the page moves there only when it accepts the whole answer; a
    /// Prepare moves it at once, because its other checks start from that place.</summary>
    /// <param name="effect">How far the message's own command moved the authority revision after that tick.</param>
    private ReadOwner? LostTick(WorkshopRead read, uint effect, MonotonicNanoseconds received)
    {
        if (InstalledReadOwner() is not { Schedule.World.Playback: WorldPlayback.Running } owner ||
            read.Epoch != owner.Latest.Epoch || read.Tick.Value <= owner.Latest.Tick.Value) return null;
        if (read.Revision.Value < effect) throw new ArgumentException("A command effect needs an earlier authority revision.");
        var committed = read with { Revision = new(read.Revision.Value - effect) };
        ValidateCaptureAtReceipt(committed, received);
        ValidateOrderedAuthority(owner.Latest, committed, writer: false);
        ValidatePendingCuts(owner.Latest, committed, owner.PendingCuts);
        return owner with { Latest = committed, Witness = committed, PendingCuts = CutsAfter(owner.PendingCuts, committed.PhysicalRevision) };
    }

    /// <summary>The same for a message of the installed Run, which must also be possible from where the page stands now.</summary>
    private ReadOwner? LostTick(WorkshopResponse message, uint effect, MonotonicNanoseconds received)
    {
        if (LostTick(message.Read, effect, received) is not { } place) return null;
        ValidateInstalledRead(InstalledReadOwner()!.Value, message);
        return place;
    }

    private void MoveTo(ReadOwner place)
    {
        _orderedRead = place.Latest;
        _physicalPublication = _physicalPublication with { Endpoint = place.Witness };
        _pendingCutRoutes = place.PendingCuts;
    }

    private static ImmutableDictionary<RopeRouteId, RopeCutCommit> CutsAfter(ImmutableDictionary<RopeRouteId, RopeCutCommit> cuts,
        PhysicalCommitRevision revision)
    {
        foreach (var (route, cut) in cuts)
            if (cut.AppliesAt(revision)) cuts = cuts.Remove(route);
        return cuts;
    }

    private static void ValidateOrderedAuthority(WorkshopRead predecessor, WorkshopRead read, bool writer)
    {
        var priorTick = predecessor.Tick.Value;
        var tick = read.Tick.Value;
        if (writer && tick < priorTick)
            throw new ArgumentException("An authority writer cannot precede its witnessed committed tick.");
        ValidateAuthority(predecessor.Revision, read.Revision, (Int128)tick - priorTick + (writer ? 1 : 0));
    }

    private static void ValidateAuthority(AuthorityRevision predecessor, AuthorityRevision reported, Int128 change)
    {
        if ((Int128)predecessor.Value + change != reported.Value)
            throw new ArgumentException("Authority does not follow the ordered committed tick and command effect.");
    }

    private void ValidateCaptureAtReceipt(WorkshopRead read, MonotonicNanoseconds received) =>
        _core.Clocks.ValidateCaptureAtReceipt(Clock, read.Capture, received);

    internal OrderedAcknowledgement AdmitAcknowledgementArrival(CommandDelivery delivery, AcknowledgementOwner arrival,
        WorkshopResponse response, MonotonicNanoseconds received, ref WorkshopSimulationPhase phase, ref WorkshopRead latest)
    {
        var ordered = ValidateOrderedAcknowledgement(delivery, arrival, response);
        _cursor.PrepareAcknowledgement(delivery.Command, response, delivery.ReadOrder, disposed: true);
        ValidateCaptureAtReceipt(response.Read, received);
        if (arrival.Read.HasValue) RecordOrderedRead(ref latest, response.Read);
        phase = ordered.NextPhase;
        return ordered;
    }

    private OrderedAcknowledgement ValidateOrderedAcknowledgement(CommandDelivery delivery, AcknowledgementOwner arrival,
        WorkshopResponse response)
    {
        var command = delivery.Command;
        _core.Memory.ValidateCarriage(command.Kind, response);
        var order = WorkshopAcknowledgementOrder.ForReceipt(command.Kind, response, arrival.Phase);
        var publish = ValidateAcknowledgementOwner(delivery, arrival, response, order, out var cut);
        var readOrder = order.EntersFault ? arrival.ReadOrder : delivery.Installation?.ReadOrder ?? delivery.ReadOrder;
        var nextPhase = publish && order.EntersFault ? WorkshopSimulationPhase.Faulted : arrival.Phase;
        return new(arrival.Read?.Schedule, readOrder, publish, nextPhase, cut);
    }

    internal WorkshopDelivery AdmitAcknowledgement(CommandDelivery delivery, AcknowledgementOwner arrival,
        WorkshopResponse response, WorkshopSimulationPhase orderedPhase, Action<CommandSequence> complete)
    {
        var ordered = ValidateOrderedAcknowledgement(delivery, arrival, response);
        var command = delivery.Command;
        var (schedule, readOrder, publishes, _, _) = ordered;
        var applicableOwner = schedule.HasValue && schedule == _schedule;
        var canPublishNow = publishes && CanPublishAfterFault(response.Phase, orderedPhase);
        var cursor = _cursor.PrepareAcknowledgement(command, response, readOrder, _disposed || !applicableOwner || !canPublishNow);
        if (cursor.Applicable)
        {
            _cursor.Commit(cursor);
            _observation.Commit(response);
            // In a machine that goes on, the picture shows the ticks and not the answers between them.
            if (response.Phase != WorkshopSimulationPhase.Running) _shown.EndAt(response);
        }
        _observation.Receipt(command, response, cursor.Applicable);
        complete(command.Sequence);
        return new(response, cursor.Applicable);
    }

    private bool ValidateAcknowledgementOwner(CommandDelivery delivery, AcknowledgementOwner arrival, WorkshopResponse response,
        WorkshopAcknowledgementOrder order, out RopeRouteId? cut)
    {
        ValidateResult(response.Result);
        if (delivery.CancelledAtIngress != (response.Result.Outcome == WorkshopCommandOutcome.Cancelled))
            throw new ArgumentException("Cancellation result contradicts the ordered command lease.");
        ValidateControlResult(delivery.Command, arrival, response);
        ValidateFaultEntry(response, arrival.Phase, order.EntersFault);
        if (arrival.AwaitingInstallation)
            throw new ArgumentException("Acknowledgement preceded its schedule Commit.");
        ValidateAppliedCommand(delivery.Command, response);
        cut = ValidateAcknowledgementRoute(delivery, arrival, response, order.EntersFault);

        if (arrival.Read is not { } owner)
        {
            if (response.Read.Epoch.Value != 0 || response.Scene is not null || response.Result.Outcome == WorkshopCommandOutcome.Applied)
                throw new ArgumentException("Acknowledgement has no installed read owner.");
            return false;
        }
        ValidateInstalledRead(owner, response);
        ValidateOrderedAuthority(owner.Latest, response.Read, order.WritesAuthority);
        ValidatePendingCuts(owner.Latest, response.Read, owner.PendingCuts);
        var publish = ValidateAcknowledgementPlayback(delivery.Command.Kind, owner.Schedule.World.Playback, response);
        if (publish && !CanPublishAfterFault(response.Phase, arrival.Phase))
            throw new ArgumentException("Acknowledgement contradicts faulted playback at arrival.");
        return publish;
    }

    private RopeRouteId? ValidateAcknowledgementRoute(CommandDelivery delivery, AcknowledgementOwner arrival, WorkshopResponse response,
        bool entersFault)
    {
        var command = delivery.Command;
        if (delivery.Installation is { } claim)
        {
            ValidateInstalledAcknowledgement(claim, arrival.Read?.Schedule, response);
            return null;
        }
        if (response.Result.Outcome == WorkshopCommandOutcome.Applied)
        {
            if (WorkshopSchedule.TransitionFor(command.Kind) is not null || arrival.Read is not { } read ||
                !MatchesDispatch(command, read))
                throw new ArgumentException("Applied acknowledgement lacks its originating route or matching Schedule Commit.");
            if (arrival.OtherOperationBusy && command.Kind is WorkshopCommandKind.CutRope or WorkshopCommandKind.ConfigureRunControl)
                throw new ArgumentException("Applied command cannot cross another worker operation.");
            if (command.Kind == WorkshopCommandKind.CutRope)
                return ValidateAppliedCut(command, read, response.Read);
            if (command.Kind == WorkshopCommandKind.ConfigureRunControl &&
                read.Scene.AdmitRunControl(command.RunControl!.Value, out _) != WorkshopRejection.None)
                throw new ArgumentException("Applied run control contradicts its compiled declaration.");
        }
        if (entersFault) ValidateFaultOwner(command, arrival, response);
        return null;
    }

    private static RopeRouteId ValidateAppliedCut(WorkshopCommand command, ReadOwner owner, WorkshopRead response)
    {
        if (command.Cut is not { } span || !owner.Scene.Physics.TryGetTensileSpan(span, out var declared))
            throw new ArgumentException("Applied rope cut requires its exact declared span.");
        if (IPhysicsSceneDeclaration.HasCutRoute(response, declared.Route) ||
            IPhysicsSceneDeclaration.HasCutRoute(owner.Latest, declared.Route))
            throw new ArgumentException("Applied rope cut requires an intact declared route.");
        if (response.Tick.Value < owner.Latest.Tick.Value)
            throw new ArgumentException("Applied rope cut cannot name an older physical commit.");
        if (owner.PendingCuts.ContainsKey(declared.Route))
            throw new ArgumentException("Applied rope cut requires a route without a pending cut.");
        return declared.Route;
    }

    private void ValidateFaultOwner(WorkshopCommand command, AcknowledgementOwner arrival, WorkshopResponse response)
    {
        if (arrival.OtherOperationBusy ||
            response.Result.Outcome == WorkshopCommandOutcome.Faulted &&
            !WorkshopCommandResultRules.CanFaultCommand(command.Kind, response.Result.Reason, response.Read.Revision, arrival.Phase) ||
            command.Kind == WorkshopCommandKind.Step && response.Result.Reason == WorkshopRejection.InvalidRead &&
            arrival.Read is { } installed && response.Read.Tick.Value >= installed.Schedule.Settings.RunTickLimit)
            throw new ArgumentException("Faulted acknowledgement cannot be produced by this command.");
        var valid = command.Kind == WorkshopCommandKind.Initialize
            ? arrival.Read is null && command.Matches(new(1), default, Peer.Session, default, default)
            : arrival.Read is { } owner && WorkshopCommandResultRules.MatchesFaultedRead(command, response, Peer.Session,
                owner.Schedule, owner.Latest, owner.Witness);
        if (!valid) throw new ArgumentException("Faulted acknowledgement must name its witnessed physical endpoint.");
    }


    private bool MatchesDispatch(WorkshopCommand command, ReadOwner owner) =>
        command.Matches(owner.Schedule.World.WorldGeneration, owner.Latest.Revision, Peer.Session,
            owner.Schedule.Revision, owner.Schedule.World.Epoch);

    private static bool MatchesRoute(WorkshopCommand command, WorkshopSchedule schedule) =>
        command.Epoch == schedule.World.WorldGeneration && command.Cadence == schedule.Revision &&
        command.Projection == schedule.World.Epoch;

    private static void ValidateControlResult(WorkshopCommand command, AcknowledgementOwner arrival, WorkshopResponse response)
    {
        if (command.Kind is not (WorkshopCommandKind.Cancel or WorkshopCommandKind.Dispose)) return;

        var result = response.Result;
        var current = arrival.Read is { } read && MatchesRoute(command, read.Schedule);
        var produced = !current
            ? result == new WorkshopCommandResult(WorkshopCommandOutcome.Rejected, WorkshopRejection.StaleGeneration)
            : command.Kind == WorkshopCommandKind.Dispose
                ? result.Outcome == WorkshopCommandOutcome.Applied && response.Phase == WorkshopSimulationPhase.Disposed
                : CanProduceCancelResult(arrival, response);
        if (!produced) throw new ArgumentException("Control result cannot be produced for its ordered command route.");
    }

    private static bool CanProduceCancelResult(AcknowledgementOwner arrival, WorkshopResponse response)
    {
        var targetPhase = arrival.CancelTarget?.Command.Kind switch
        {
            WorkshopCommandKind.Construct or WorkshopCommandKind.ConfigureCadence => WorkshopSimulationPhase.Admitting,
            WorkshopCommandKind.Reset => WorkshopSimulationPhase.Resetting,
            _ => (WorkshopSimulationPhase?)null
        };
        var liveTarget = arrival.CancelTarget is not null;
        return response.Result switch
        {
            { Outcome: WorkshopCommandOutcome.Applied } => liveTarget &&
                arrival.Preparation is CancelPreparation.Unprepared or CancelPreparation.AbortedAfterSend &&
                response.Phase is WorkshopSimulationPhase.Building or WorkshopSimulationPhase.Running or
                    WorkshopSimulationPhase.Paused or WorkshopSimulationPhase.Completed or WorkshopSimulationPhase.Faulted,
            { Outcome: WorkshopCommandOutcome.Rejected, Reason: WorkshopRejection.AlreadyCommitted } =>
                !liveTarget || arrival.Preparation == CancelPreparation.AbortedBeforeSend,
            { Outcome: WorkshopCommandOutcome.Rejected, Reason: WorkshopRejection.IdentityExhausted } =>
                liveTarget && arrival.Preparation is CancelPreparation.Unprepared or CancelPreparation.AwaitingAbort &&
                arrival.Read is { Latest.Revision.Value: < ulong.MaxValue } && response.Phase == targetPhase,

            _ => false
        };
    }

    private void ValidateInstalledAcknowledgement(CommittedInstallation claim, WorkshopSchedule? arrival, WorkshopResponse response)
    {
        if (claim.Schedule != arrival || response.Result.Outcome != WorkshopCommandOutcome.Applied ||
            !_core.Presentation.MatchesPlayback(response.Phase, claim.Schedule.World.Playback))
            throw new ArgumentException("Acknowledgement contradicts its committed installation.");
    }

    private static void ValidateResult(WorkshopCommandResult result)
    {
        if (!WorkshopCommandResultRules.IsCanonical(result))
            throw new ArgumentException("Incoherent Workshop command result.");
    }

    private void ValidateAppliedCommand(WorkshopCommand command, WorkshopResponse response)
    {
        if (response.Result.Outcome != WorkshopCommandOutcome.Applied) return;
        if (command.Kind == WorkshopCommandKind.Save &&
            (!command.Revision.TryAdvance(out var saved) || response.Read.Revision != saved))
            throw new ArgumentException("Applied Save must own the next authority revision.");
        var phase = response.Phase;
        var allowed = command.Kind switch
        {
            WorkshopCommandKind.Initialize or WorkshopCommandKind.Construct or WorkshopCommandKind.ConfigureCadence or
                WorkshopCommandKind.Reset or WorkshopCommandKind.Save => phase == WorkshopSimulationPhase.Building,
            WorkshopCommandKind.Run or WorkshopCommandKind.Resume => phase == WorkshopSimulationPhase.Running,
            WorkshopCommandKind.Pause => phase == WorkshopSimulationPhase.Paused,
            WorkshopCommandKind.Step => phase is WorkshopSimulationPhase.Paused or WorkshopSimulationPhase.Completed,
            WorkshopCommandKind.ObserveMemory => _core.Memory.IsStopped(phase),
            WorkshopCommandKind.CutRope or WorkshopCommandKind.ConfigureRunControl =>
                phase is WorkshopSimulationPhase.Running or WorkshopSimulationPhase.Paused,
            WorkshopCommandKind.Cancel or WorkshopCommandKind.Dispose => true,
            _ => false
        };
        if (!allowed) throw new ArgumentException("Applied acknowledgement has an incompatible command phase.");
    }

    private bool ValidateAcknowledgementPlayback(WorkshopCommandKind command, WorldPlayback playback, WorkshopResponse response)
    {
        if (response.Phase == WorkshopSimulationPhase.Disposed) return false;
        if (_core.Presentation.MatchesPlayback(response.Phase, playback) || response.Phase == WorkshopSimulationPhase.Faulted) return true;
        if (IsTransientRefusal(command, response, playback)) return false;
        throw new ArgumentException("Acknowledgement contradicts installed playback.");
    }

    private void ValidateInstalledRead(ReadOwner owner, WorkshopResponse response) =>
        _core.Presentation.ValidateInstalledRead(Peer.Session, owner.Schedule, owner.Scene, owner.Seed, owner.Latest, response);

    private static void ValidateFaultEntry(WorkshopResponse response, WorkshopSimulationPhase incumbent, bool entersFault)
    {
        if (response.Result.Outcome == WorkshopCommandOutcome.Faulted)
        {
            if (response.Phase != WorkshopSimulationPhase.Faulted)
                throw new ArgumentException("Faulted result lacks its terminal phase.");
        }
        else if (response.Phase == WorkshopSimulationPhase.Faulted && !entersFault &&
            (incumbent != WorkshopSimulationPhase.Faulted || response.Kind == WorkshopResponseKind.Read))
            throw new ArgumentException("Only a typed fault can enter faulted playback.");
    }

    private static bool CanPublishAfterFault(WorkshopSimulationPhase phase, WorkshopSimulationPhase incumbent) =>
        incumbent != WorkshopSimulationPhase.Faulted || phase == WorkshopSimulationPhase.Faulted;

    private static bool IsTransientRefusal(WorkshopCommandKind command, WorkshopResponse response, WorldPlayback playback)
    {
        var mayCarryTransient = response.Result is
            { Outcome: WorkshopCommandOutcome.Rejected, Reason: WorkshopRejection.Busy or WorkshopRejection.StaleGeneration } or
            { Outcome: WorkshopCommandOutcome.Superseded } ||
            command == WorkshopCommandKind.Cancel && response.Result is
                { Outcome: WorkshopCommandOutcome.Rejected, Reason: WorkshopRejection.AlreadyCommitted or WorkshopRejection.IdentityExhausted };
        if (!mayCarryTransient) return false;
        return response.Phase switch
        {
            WorkshopSimulationPhase.Admitting or WorkshopSimulationPhase.Starting => playback == WorldPlayback.Building,
            WorkshopSimulationPhase.Resetting => true,
            _ => false
        };
    }

    /// <summary>The stopped memory observation query (Story 9A.3): one typed command whose acknowledgement carries the Simulation
    /// worker's measurement, paired with this context's own measurement taken after it.</summary>
    public Task<WorkshopMemoryReply> QueryMemory()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfTransportFailed();
        return _memoryQuery.Execute(_charged, () => ExecuteCore(WorkshopCommandKind.ObserveMemory),
            () => !_disposed && _charged == 0, _core.Memory.Capture);
    }

    public Task<WorkshopDelivery> CancelPending()
    {
        ThrowIfTransportFailed();
        var target = Pending ?? throw new InvalidOperationException("No pending operation to cancel.");
        return Execute(WorkshopCommandKind.Cancel, target: target);
    }

    public bool TryRead(out WorkshopResponse response)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfTransportFailed();
        return _shown.TryTake(out response);
    }

    private void Service()
    {
        if (_disposed) return;
        var now = _transport.NativeNow();
        Clock.Observe(now);
        var pending = Clock.Pending;
        if (Clock.BeginProbe(now) is { } probe)
        {
            if (pending is { } expired) Diagnostics.Capture(() => new WorkshopClockSampleDiagnostic(expired, null, ClockProbeOutcome.Expired, default, now));
            _transport.SendProbe(_id.Value, _core.Codecs.Clocks.EncodeProbe(probe, Peer));
        }
    }

    private void ReceiveObservation()
    {
        try
        {
            var batch = _core.Codecs.Commands.DecodeObservations(_transport.EventBytes(_id.Value));
            if (batch.Session != Observation.Session || batch.Role is not (WorkshopRuntimeRole.Simulation or WorkshopRuntimeRole.Animation))
                throw new ArgumentException("Foreign observation session or runtime.");
            foreach (var record in batch.Records) Diagnostics.Record(record);
            if (batch.Incomplete is { } detail)
            {
                Diagnostics.MarkIncomplete(detail);
                _observation.Retire(detail);
            }
        }
        catch (Exception error) when (error is WireFaultException or ArgumentException or InvalidOperationException)
        {
            Diagnostics.Fault(FaultSite.WorkerEnvelope, error);
            _observation.Retire(error.ToString());
        }
    }
    private void ReceiveObservationFailure(string detail)
    {
        Diagnostics.Fault(FaultSite.WorkerEnvelope, new InvalidOperationException(detail));
        _observation.Retire(detail);
    }

    private void ReceiveRetirement(string detail)
    {
        if (_retirementCause is not null) return;
        _retirementCause = new InvalidOperationException(detail);
        _pendingCutRoutes = _pendingCutRoutes.Clear();
        _deliveries.Clear();
        _preparation = null;
        _charged = 0;
        Diagnostics.Fault(FaultSite.Transport, _retirementCause);
        _observation.Retire(detail);
    }

    // ENGINE-ONE-WAY-INSTALL D7: a qualified Animation worker that fails retires only itself. The session keeps running and the crash
    // stays a fault, so close checks still flag it.
    private void ReceiveAnimationRetirement(string detail) =>
        Diagnostics.Fault(FaultSite.Presentation, new InvalidOperationException(detail));

    private void ReceiveClockReply()
    {
        if (_disposed) return;
        var bytes = _transport.EventBytes(_id.Value);
        var received = _transport.EventTime(_id.Value);
        // The requesters' one reply path: a malformed reply is one counted, typed rejection, never applied or dropped.
        if (_core.Codecs.Clocks.ReceiveEncoded(Clock, bytes, received) is { } observation)
            Diagnostics.Capture(() => new WorkshopClockSampleDiagnostic(observation.Reply.Probe, observation.Reply, observation.Outcome, observation.Offset, received));
    }

    /// <summary>An attempt that failed is a message, and it says where the machine still is.</summary>
    private void ReceiveRead()
    {
        var bytes = _transport.EventBytes(_id.Value);
        var received = _transport.EventTime(_id.Value);
        var response = _core.Codecs.Commands.DecodeResponse(bytes);
        if (_disposed) return;
        if (response.Result.Outcome == WorkshopCommandOutcome.Applied)
            throw new ArgumentException("A committed tick comes in the ring of ticks, not as a message.");
        var owner = LostTick(response, 0, received) ?? InstalledReadOwner() ??
            throw new ArgumentException("Physical publication preceded Schedule Commit.");
        AdmitRead(owner, response, received);
        if (response.Result.Outcome == WorkshopCommandOutcome.Faulted)
            _orderedPhase = WorkshopSimulationPhase.Faulted;
        if (response.Phase == WorkshopSimulationPhase.Faulted) _shown.EndAt(response);
    }

    private void AdmitRead(ReadOwner owner, WorkshopResponse response, MonotonicNanoseconds received)
    {
        var publication = StageReadAdmission(owner, _orderedPhase, _physicalPublication with { Endpoint = owner.Witness }, response, received);
        var prepared = _cursor.PrepareRead(response);
        _cursor.Commit(prepared);
        _physicalPublication = publication;
        RecordOrderedRead(ref _orderedRead, response.Read);
        _pendingCutRoutes = CutsAfter(_pendingCutRoutes, publication.Endpoint.PhysicalRevision);
        if (prepared.Applicable) _observation.Commit(response);
    }

    /// <summary>The Run whose ticks the picture shows. The picture is a little behind, so it still needs them after the Run has ended.</summary>
    private readonly record struct ShownRun(WorkshopSchedule Schedule, ICompiledScene Scene, WorkshopRead Seed);
    private ShownRun? _run;

    SimulationTick? ITickSource.Newest(SimulationEpoch world) =>
        _transport.NewestTick(_id.Value, world) is var tick and >= 0 ? new((ulong)tick) : null;

    /// <summary>One decode: a refused tick is its WireFaultException, never retried through another codec. A tick that a message has gone
    /// past is only drawn; any other one also moves the page's place in the Run.</summary>
    WorkshopResponse? ITickSource.Read(SimulationEpoch world, SimulationTick tick)
    {
        if (_run is not { } run || _transport.ReadTick(_id.Value, world, tick) is not { } bytes) return null;
        var response = _core.Codecs.Commands.DecodeResponse(bytes);
        if (response.Read.Epoch != world || response.Read.Tick != tick || response.Phase != WorkshopSimulationPhase.Running ||
            response.Result.Outcome != WorkshopCommandOutcome.Applied)
            throw new ArgumentException("The ring of ticks holds another record than it says.");
        if (_schedule == run.Schedule && tick.Value > _orderedRead.Tick.Value)
            AdmitRead(InstalledReadOwner()!.Value, response, _transport.NativeNow());
        else _core.Presentation.ValidateInstalledRead(Peer.Session, run.Schedule, run.Scene, run.Seed, run.Seed, response);
        return response;
    }

    internal WorkshopPhysicalPublicationCursor StageReadAdmission(ReadOwner owner, WorkshopSimulationPhase phase,
        WorkshopPhysicalPublicationCursor physical, WorkshopResponse response, MonotonicNanoseconds received)
    {
        var publication = _core.Presentation.StagePhysicalPublication(owner.Schedule, phase, owner.Latest, physical, response);
        ValidateInstalledRead(owner, response);
        ValidateCaptureAtReceipt(response.Read, received);
        ValidateOrderedAuthority(owner.Latest, response.Read, writer: false);
        ValidatePendingCuts(physical.Endpoint, response.Read, owner.PendingCuts);
        return publication;
    }

    /// <summary>A frame may come a little early and still count as due, or a display at the chosen rate would skip one now and then.</summary>
    private const float EarlyFrame = .25f;
    private ulong? _frame;
    private MonotonicNanoseconds _frameAt;
    private float _undrawnSeconds;
    /// <summary>The first frame of all is due at once.</summary>
    private float _dueFrames = 1f;

    /// <summary>The page's only look at a clock: the time since its last frame, on its own clock.</summary>
    public bool TryPresent(ulong frame, out WorkshopPresentationSample sample)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfTransportFailed();
        sample = default;
        if (frame < _frame) throw new ArgumentException("Display frame identity reversed.");
        if (frame == _frame) return false;
        var now = _transport.NativeNow();
        if (now.Value < _frameAt.Value) throw new InvalidOperationException("The page's own clock ran backwards.");
        var seconds = _frame is null ? 0f : (now.Value - _frameAt.Value) * 1e-9f;
        (_frame, _frameAt) = (frame, now);
        if (_schedule is not { } schedule) return false;
        _undrawnSeconds += seconds;
        if (schedule.Settings.Presentation != PresentationCadence.AdmittedDisplay)
        {
            var rate = schedule.Settings.PresentationRate;
            _dueFrames += seconds * rate.Numerator / rate.Denominator;
            if (_dueFrames < 1f - EarlyFrame) return false;
            _dueFrames -= MathF.Floor(_dueFrames + EarlyFrame);
        }
        seconds = _undrawnSeconds;
        _undrawnSeconds = 0f;
        return _shown.TryPresent(seconds, this, out sample);
    }

    private void ThrowIfTransportFailed()
    {
        if (TransportRetired)
            throw new InvalidOperationException("Worker session is unavailable; its unacknowledged operations remain indeterminate.", _retirementCause);
    }

    private bool TransportRetired => _retirementCause is not null ||
        TransportState is WorkshopTransportState.Indeterminate or WorkshopTransportState.RecoveryBlocked;

    private ICompiledScene? _compiledScene;
    private void InstallScene(ICompiledScene scene)
    {
        if (_compiledScene?.Identity == scene.Identity) return;
        _compiledScene = scene;
        InstallDeclaredTargets(scene);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        try
        {
            if (!_started || TransportRetired) return;
            var disposal = Execute(WorkshopCommandKind.Dispose);
            if (await Task.WhenAny(disposal, Task.Delay(1000)) == disposal) await disposal;
            // A late disposal failure is observed and logged; the client is already retired below.
            else _ = disposal.ContinueWith(task => Diagnostics.Fault(FaultSite.LateDispose, task.Exception!),
                CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        }
        catch (WorkshopTransportException error) when (_retirementCause is not null)
        {
            Diagnostics.AfterRetirement(FaultSite.Disposal, error);
        }
        finally
        {
            _retirementCause ??= new WorkshopDispatchRetiredException();
            _observation.Retire("Worker session disposed.");
            _disposed = true; _deliveries.Clear(); _preparation = null; _charged = 0;
            _pendingCutRoutes = _pendingCutRoutes.Clear();
            _clock?.Retire();
            if (_id.Value != 0) _transport.DisposeClient(_id.Value);
        }
    }
}

/// <summary>JavaScript implementation of the browser transport boundary.</summary>
internal sealed partial class BrowserWorkshopTransport(IClockServices clocks) : IWorkshopBrowserTransport
{
    [JSImport("animationReady", "workshopClient")]
    private static partial bool JsAnimationReady(int client);
    public bool AnimationReady(int client) => JsAnimationReady(client);
    [JSImport("displayRate", "workshopClient")]
    private static partial int[] JsDisplayRate(int client);
    public int[] DisplayRate(int client) => JsDisplayRate(client);
    [JSImport("animationControl", "workshopClient")]
    private static partial void JsSendAnimationControl(int client, byte[] bytes);
    public void SendAnimationControl(int client, byte[] bytes) => JsSendAnimationControl(client, bytes);
    [JSImport("now", "workshopClient")]
    private static partial double JsNativeMilliseconds();
    public MonotonicNanoseconds NativeNow() => clocks.FromMilliseconds(JsNativeMilliseconds());
    [JSImport("probe", "workshopClient")]
    private static partial void JsSendProbe(int client, byte[] probe);
    public void SendProbe(int client, byte[] probe) => JsSendProbe(client, probe);
    [JSImport("create", "workshopClient")]
    private static partial Task<int> JsCreateClient(byte[] bootstrap, int[] clockAbi, int captureMode, bool admitDisplay,
        [JSMarshalAs<JSType.Function>] Action clockReply,
        [JSMarshalAs<JSType.Function>] Action physicalRead,
        [JSMarshalAs<JSType.Function>] Action scheduleControl,
        [JSMarshalAs<JSType.Function>] Action animationOutput,
        [JSMarshalAs<JSType.Function>] Action animationBatch,
        [JSMarshalAs<JSType.Function>] Action service,
        [JSMarshalAs<JSType.Function>] Action observation,
        [JSMarshalAs<JSType.Function<JSType.String>>] Action<string> observationUnavailable,
        [JSMarshalAs<JSType.Function<JSType.String>>] Action<string> retired,
        [JSMarshalAs<JSType.Function<JSType.String>>] Action<string> animationRetired);
    public Task<int> CreateClient(byte[] bootstrap, int[] clockAbi, int captureMode, bool admitDisplay,
        Action clockReply,
        Action physicalRead,
        Action scheduleControl,
        Action animationOutput,
        Action animationBatch,
        Action service, Action observation, Action<string> observationUnavailable, Action<string> retired,
        Action<string> animationRetired) =>
        JsCreateClient(bootstrap, clockAbi, captureMode, admitDisplay, clockReply, physicalRead, scheduleControl,
            animationOutput, animationBatch, service, observation, observationUnavailable, retired, animationRetired);
    [JSImport("bootstrap", "workshopClient")]
    private static partial byte[] JsMasterBootstrap(int client);
    public byte[] MasterBootstrap(int client) => JsMasterBootstrap(client);
    [JSImport("activate", "workshopClient")]
    private static partial void JsActivateClient(int client);
    public void ActivateClient(int client) => JsActivateClient(client);
    [JSImport("eventBytes", "workshopClient")]
    private static partial byte[] JsEventBytes(int client);
    public byte[] EventBytes(int client) => JsEventBytes(client);

    [JSImport("newestTick", "workshopClient")]
    private static partial int JsNewestTick(int client, int world);
    public int NewestTick(int client, SimulationEpoch world) => JsNewestTick(client, checked((int)world.Value));
    [JSImport("readTick", "workshopClient")]
    private static partial byte[]? JsReadTick(int client, int world, int tick);
    public byte[]? ReadTick(int client, SimulationEpoch world, SimulationTick tick) =>
        JsReadTick(client, checked((int)world.Value), checked((int)tick.Value));
    [JSImport("eventMilliseconds", "workshopClient")]
    private static partial double JsEventMilliseconds(int client);
    public MonotonicNanoseconds EventTime(int client) => clocks.FromMilliseconds(JsEventMilliseconds(client));
    [JSImport("status", "workshopClient")]
    private static partial int JsStatus(int client);
    public int Status(int client) => JsStatus(client);
    [JSImport("send", "workshopClient")]
    private static partial Task JsSend(int client, byte[] command, byte[] sequence,
        [JSMarshalAs<JSType.Function>] Action arrived);
    public Task Send(int client, byte[] command, byte[] sequence, Action arrived) => JsSend(client, command, sequence, arrived);
    [JSImport("acknowledgement", "workshopClient")]
    private static partial byte[] JsAcknowledgement(int client, byte[] sequence);
    public byte[] Acknowledgement(int client, byte[] sequence) => JsAcknowledgement(client, sequence);
    [JSImport("completeAcknowledgement", "workshopClient")]
    private static partial void JsCompleteAcknowledgement(int client, byte[] sequence);
    public void CompleteAcknowledgement(int client, byte[] sequence) => JsCompleteAcknowledgement(client, sequence);
    [JSImport("dispose", "workshopClient")]
    private static partial void JsDisposeClient(int client);
    public void DisposeClient(int client) => JsDisposeClient(client);
    [JSImport("openObservationEvents", "workshopClient")]
    private static partial int JsOpenObservationEvents(int client);
    public int OpenObservationEvents(int client) => JsOpenObservationEvents(client);
    [JSImport("readObservationEvents", "workshopClient")]
    private static partial byte[] JsReadObservationEvents(int client, int cursor, string epoch);
    public byte[] ReadObservationEvents(int client, int cursor, string epoch) => JsReadObservationEvents(client, cursor, epoch);
    [JSImport("closeObservationEvents", "workshopClient")]
    private static partial void JsCloseObservationEvents(int client, int cursor);
    public void CloseObservationEvents(int client, int cursor) => JsCloseObservationEvents(client, cursor);
    [JSImport("readEvents", "workshopClient")]
    private static partial byte[] JsReadEvents(int client, string epoch);
    public byte[] ReadEvents(int client, string epoch) => JsReadEvents(client, epoch);
}
