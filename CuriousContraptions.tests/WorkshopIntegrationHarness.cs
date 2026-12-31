using CuriousContraptions.Abstractions;
using System.Buffers.Binary;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>One production wire/command/device path. Native time advances explicitly, never while observing.</summary>
internal sealed class WorkshopIntegrationHarness : IAsyncDisposable
{
    internal Action<CommandSequence, byte[]>? TerminalProduced { get; set; }
    internal Action<WorkshopResponse, WorkshopPhysicalPublication>? PhysicalProduced { get; set; }
    internal Action<WorkshopPhysicalPublication>? AnimationReadDelivery { get; set; }
    internal WorkerHostStartupTests.AnimationHost Animation { get; }
    private readonly WorkshopPhysicalPublisher _publisher;
    internal Action<WorkshopPublicationException>? TransportRetired { get; set; }
    internal Action? BeforeRunScheduleRead { get; set; }
    internal Action<byte[], byte[], bool>? TerminalReservation { get; set; }
    internal Action? PauseDraining { get; set; }
    internal Func<WorkshopResponse, ValueTask>? BeforePrepared { get; set; }
    internal Func<WorkshopResponse, ValueTask>? AfterPrepared { get; set; }
    /// <summary>Intercepts every one-way schedule control the Simulation sends. Without it, Animation controls reach the real
    /// Animation worker assembly and browser controls reach no consumer: nothing is ever returned to the Simulation.</summary>
    internal Action<byte[], WorkshopRuntimeRole>? ScheduleControl { get; set; }
    internal Action<WorkshopResponse>? BeforeCommit { get; set; }
    internal IWorkshopTrace? Trace { get; set; }

    internal sealed class Clock
    {
        public long Nanoseconds { get; private set; }
        private ulong _physicalSteps;
        private long _offset;
        public void Tick(WorkshopCadenceSettings settings)
        {
            _physicalSteps = checked(_physicalSteps + settings.PhysicalStepsPerCommit);
            SetTime(checked(_offset + (long)(((UInt128)_physicalSteps * 1_000_000_000 + 479) / 480)));
        }

        /// <summary>To the moment at which the tick after <paramref name="prior"/> is due in a run that began at <paramref name="started"/>.</summary>
        public void Tick(WorkshopSchedule schedule, SimulationTick prior, long started)
        {
            Tick(schedule.Settings);
            var due = WorkshopPulse.Deadline(schedule.Settings.SimulationRate, new(checked(prior.Value - schedule.World.AnchorTick.Value + 1)));
            SetTime(checked(started + due.Value));
        }
        public void AdvanceTo(long nanoseconds)
        {
            if (nanoseconds <= Nanoseconds) return;
            _offset += nanoseconds - Nanoseconds;
            SetTime(nanoseconds);
        }

        private void SetTime(long nanoseconds)
        {
            if (nanoseconds <= Nanoseconds) return;
            Nanoseconds = nanoseconds;
        }
    }

    private sealed class Host : IWorkshopCommandHost, IWorkshopInstallation
    {
        private readonly WorkshopIntegrationHarness _harness;
        public IWorkshopScheduleInstallation Coordinator { get; }
        public IWorkshopRunTick RunTick { get; } = RuntimeTestServices.Core.CreateRunTick();
        public RuntimeSessionId Session => new(101, 206);
        public WorkshopSchedule? Schedule => Coordinator.Installed;
        public long RunStarted { get; private set; }
        public bool InstallationPending => Coordinator.Pending;
        public IWorkshopInstallation Installation => this;
        private WorkshopResponse _candidate;
        private ICompiledScene? _candidateScene;
        public WorkshopResponse? InstalledEndpoint { get; private set; }
        private CommandSequence _owner;
        private ScheduleTransition? _commandTransition;
        private ScheduleTransition _transition;
        private ulong _projection;
        public TaskCompletionSource? Hold { get; set; }
        /// <summary>Holds the next candidate after its Prepare controls are sent and before its physical Commit, modelling a
        /// slow command between them. Retirement fails it, as it fails <see cref="Hold"/>.</summary>
        public TaskCompletionSource? PreparedHold { get; set; }
        private TaskCompletionSource? _preparedWindow;
        public bool FailNextStep { get; set; }

        public Host(WorkshopIntegrationHarness harness)
        {
            _harness = harness;
            Coordinator = RuntimeTestServices.Core.Scheduling.CreateInstallation(() => new(harness.Time.Nanoseconds), SendControl);
        }

        public async ValueTask Prepare(CommandSequence command, WorkshopRead read, ICompiledScene construction,
            WorkshopGpuProfile profile, WorkshopSimulationPhase phase)
        {
            _owner = command; _candidateScene = construction;
            (_candidate, _transition) = WorkshopSchedule.PrepareEndpoint(_harness.Executor.Pending, _commandTransition,
                phase, read, construction, Session, profile.Revision, new(checked(++_projection)));
            try
            {
                if (FailNextStep && _transition == ScheduleTransition.Step)
                    throw new WorkshopInstallationException(new InvalidOperationException("Native installation refused."));
                if (_harness.BeforePrepared is { } observe) await observe(_candidate);
                if (Hold is { } held) await held.Task;
                if (_owner != command) return;
                Coordinator.Prepare(command, _candidate, construction, _transition);
                if (PreparedHold is { } window)
                {
                    _preparedWindow = window;
                    PreparedHold = null;
                    await window.Task;
                }
                if (_harness.AfterPrepared is { } beforeCommit) await beforeCommit(_candidate);
            }
            catch
            {
                Abort(command);
                throw;
            }
        }

        private void SendControl(byte[] bytes, WorkshopRuntimeRole recipient)
        {
            if (_harness.ScheduleControl is { } send)
            {
                send(bytes, recipient);
                return;
            }
            if (recipient == WorkshopRuntimeRole.Animation) _harness.DeliverAnimationControl(bytes);
        }

        public void Abort(CommandSequence command)
        {
            if (_owner == command) Retire();
        }
        public void Retire()
        {
            Coordinator.Retire();
            _owner = default;
            Hold?.TrySetException(new WorkshopInstallationException());
            Hold = null;
            _preparedWindow?.TrySetException(new WorkshopInstallationException());
            _preparedWindow = null;
        }
        public async ValueTask Before(WorkshopCommandKind kind, IWorkshopSimulation? simulation)
        {
            RunTick.RequireHealthyPublication();
            _commandTransition = WorkshopSchedule.TransitionFor(kind);
            if (kind == WorkshopCommandKind.Pause)
            {
                var drain = RunTick.DrainForPause(simulation!);
                if (!drain.IsCompleted) _harness.PauseDraining?.Invoke();
                await drain;
            }
        }
        public ValueTask After(WorkshopCommandKind kind, WorkshopCommandResult result, IWorkshopSimulation simulation)
        {
            if (result.Outcome == WorkshopCommandOutcome.Applied && Coordinator.Pending && kind != WorkshopCommandKind.Dispose)
            {
                CommitCandidate();
                if (kind is WorkshopCommandKind.Run or WorkshopCommandKind.Resume) RunTick.TakeOwnership();
            }
            return ValueTask.CompletedTask;
        }

        public void CommitCandidate()
        {
            _harness.BeforeCommit?.Invoke(_candidate);
            Install(_candidate);
            Coordinator.Commit(_harness.Simulation.Profile, _harness.Trace, _harness.TraceSample);
            if (Schedule is { World.Playback: WorldPlayback.Running }) RunStarted = _harness.Time.Nanoseconds;
        }

        private void Install(WorkshopResponse endpoint)
        {
            var cursor = _harness._cursor.PrepareInstallation(endpoint);
            _harness._cursor.Commit(cursor);
            _harness.BindSamplingEndpoint(endpoint, _candidateScene!);
            InstalledEndpoint = endpoint;
        }

        public WorkshopMemoryMeasurement CaptureMemory() => WorkshopMemorySampler.Capture();
        public void ReserveAcknowledgement(CommandSequence sequence, WorkshopSimulationPhase phase, byte[] response)
        {
            RunTick.RequireHealthyPublication();
            if (_harness.TerminalReservation is { } reserve)
            {
                var identity = new byte[sizeof(ulong)];
                BinaryPrimitives.WriteUInt64LittleEndian(identity, sequence.Value);
                reserve(response, identity, _harness.Trace?.CanFlush(phase) == true);
            }
            _harness.TerminalProduced?.Invoke(sequence, response);
        }
    }

    private byte[] TraceSample()
    {
#if PLAYTEST
        return Device.DiagnosticCommitted;
#else
        return [];
#endif
    }

    public Clock Time { get; }
    /// <summary>The Simulation's own time at which the installed run began or was resumed.</summary>
    internal long RunStarted => _host.RunStarted;
    /// <summary>How far the Animation worker's own clock is ahead of the Simulation's. Nothing may depend on it.</summary>
    internal long AnimationClockAhead { get; set; }
    private MonotonicNanoseconds AnimationNow => new(checked(Time.Nanoseconds + AnimationClockAhead));
    public EventRingPublication Publication { get; } = new();
    public WorkshopGpuDevice Device { get; }
    public WorkshopCommandExecutor Executor { get; }
    public WorkshopCommandRouter Router { get; }
    public IWorkshopSimulation Simulation => Executor.Simulation;
    public WorkshopResponse Latest { get; private set; }
    public WorkshopRead Committed => Latest.Read;
    public WorkshopConstruction Construction => _authored[Simulation.Scene.Identity];
    private readonly Dictionary<CompiledSceneId, WorkshopConstruction> _authored = new();
    public WorkshopSchedule Schedule => _host.Schedule ?? throw new InvalidOperationException("No schedule installed.");
    internal IWorkshopScheduleInstallation Installation => _host.Coordinator;
    internal WorkshopResponse? InstalledEndpoint => _host.InstalledEndpoint;
    public bool FailNextStep { set => _host.FailNextStep = value; }
    public EventRingMemory? Shared => Publication.Memory;
    public List<SimulationEventRecord> Records { get; } = [];
    public List<byte[]> Publications { get; } = [];
    public List<WorkshopRead> Reads { get; } = [];
    // Accounting diagnostics are explicit; ordinary integration assertions use decoded reads and ring deliveries.
    public List<ContactWorkLedger> Ledgers { get; } = [];
    public WorkshopDeclaredPresentation? Presentation { get; private set; }

    /// <summary>The declared channels at the moment of the committed tick.</summary>
    public IReadOnlyList<DeclaredPresentationSample> CommittedChannels() =>
        Presentation!.Advance(new PhysicalTime(Committed.Tick.Value * Construction.Settings.PhysicalStepsPerCommit));

    /// <summary>The belts at the committed tick.</summary>
    public IReadOnlyList<MechanicalLinkGeometry> CommittedLinks() =>
        RuntimeTestServices.Core.Presentation.CommittedLinks(Simulation.Scene, Committed);

    private void BindSamplingEndpoint(WorkshopResponse endpoint, ICompiledScene scene)
    {
        if (Presentation is { } presentation && presentation.CanRetain(scene, endpoint))
            presentation.Rebind(scene, endpoint);
        else
            Presentation = new(new CuriousContraptions.Presentation.AnimationServices(), scene, endpoint);
    }

    internal void DeliverAnimationControl(byte[] control) =>
        Animation.Receive(control, AnimationNow);

    /// <summary>The real Animation worker's reply to one main-thread animation control.</summary>
    internal byte[]? ReplyToAnimationControl(byte[] control) =>
        Animation.Control(control, AnimationNow);

    /// <summary>The tick is in the ring, and the real Animation worker takes a turn.</summary>
    internal void DeliverAnimationRead(WorkshopPhysicalPublication publication)
    {
        Animation.Commit(publication.Response.Read, publication.Read);
        AnimationTurn();
    }

    /// <summary>One turn of the real Animation worker at its own time.</summary>
    internal void AnimationTurn() => Animation.Turn(AnimationNow);

    // The Simulation writes only committed (Applied) ticks into the ring that the Animation worker reads (ENGINE-ONE-TICK):
    // a failed advance carries no new physical state.
    private void ForwardAnimationRead(WorkshopPhysicalPublication publication)
    {
        if (AnimationReadDelivery is { } intercept) intercept(publication);
        else if (publication.Committed) DeliverAnimationRead(publication);
    }

    private readonly Host _host;
    private readonly EventRingConsumer _consumer = new();
    private ulong _sequence;
    private bool _holdEventDrain;
    private bool _disposed;

    private readonly ObservedWorldTransport? _worldObserver;
    private readonly CandidateBoundaryTransport _candidateBoundary;
    // One-shot corruption at the real worker response boundary; the production device still validates and discards.
    public Action<byte[]>? ChangeNextCandidate { set => _candidateBoundary.Change = value; }

    internal Func<Task>? BeforeAdvanceCandidate { set => _candidateBoundary.BeforeAdvance = value; }

    private sealed class CandidateBoundaryTransport(IWorkshopGpuTransport inner) : IWorkshopGpuTransport
    {
        public Action<byte[]>? Change { get; set; }
        public Task Initialize() => inner.Initialize();
        public Func<Task>? BeforeAdvance { get; set; }
        public async Task Stage(ReadOnlyMemory<byte> input, WorkshopGpuOperation operation, PhysicsTickInputs inputs)
        {
            if (operation == WorkshopGpuOperation.Advance && BeforeAdvance is { } held)
            {
                BeforeAdvance = null;
                await held();
            }
            await inner.Stage(input, operation, inputs);
        }
        public WorkshopTransportCandidate Read()
        {
            var value = inner.Read();
            if (Change is not { } change) return value;
            Change = null;
            var bytes = value.World.ToArray();
            change(bytes);
            return value with { World = bytes };
        }
        public void PrepareEvents(byte[] batch) => inner.PrepareEvents(batch);
        public void PublishEvents() => inner.PublishEvents();
        public void Commit() => inner.Commit();
        public void Discard() => inner.Discard();
        public bool DeviceReady() => inner.DeviceReady();
        public void Dispose() => inner.Dispose();
    }
    /// <summary>Read only after a successful enclosing command; transport commit alone is not command acceptance.</summary>
    public ReadOnlyMemory<byte> CommittedWorld
    {
        get
        {
            var world = _worldObserver?.TransportCommitted ?? throw new InvalidOperationException("World observation was not requested.");
            if (world.IsEmpty || Simulation.HasPendingGpuOperation || Latest.Result.Outcome != WorkshopCommandOutcome.Applied ||
                BinaryPrimitives.ReadUInt64LittleEndian(world.Span[PhysicsGpuAbi.HeaderEpochOffset..]) != Committed.Epoch.Value ||
                BinaryPrimitives.ReadUInt64LittleEndian(world.Span[PhysicsGpuAbi.HeaderTickOffset..]) != Committed.Tick.Value)
                throw new InvalidOperationException("No world matches the accepted command observation.");
            return world;
        }
    }

    internal WorkshopIntegrationHarness(bool observeWorld = false, CommandSequence initialOperation = default)
    {
        var entries = PartRegistry.Read(RuntimeTestServices.Bundle, File.ReadAllText(Path.Combine(twodog.Engine.ResolveProjectDir(), "elements", "elements.bundle.json")));
        DeclaredPhysics.Install(RuntimeTestServices.Bundle, entries);
        DeclaredPorts.Install(ElementPortCatalogue.FromBundle(entries));
        IWorkshopGpuTransport transport = new BrowserGpuTransport(Publication);
        if (observeWorld) transport = _worldObserver = new ObservedWorldTransport(transport);
        _candidateBoundary = new(transport);
        Device = new(_candidateBoundary, new(101, 206));
        Animation = new();
        Time = new();
        _host = new(this);
        Animation.Start(_host.Session);
        Executor = new(Device, _host, initialOperation: initialOperation);
        _publisher = new(Executor, RuntimeTestServices.Core.Codecs);
        Router = new(Executor.Execute);
    }

    internal const string CleanupFailureDiagnostic = "WorkshopHarnessCleanupFailure";

    public static async Task<WorkshopIntegrationHarness> Initialized(WorkshopCadenceSettings settings,
        Action<WorkshopIntegrationHarness>? acquired = null, bool observeWorld = false)
    {
        var harness = new WorkshopIntegrationHarness(observeWorld);
        try
        {
            acquired?.Invoke(harness);
            await harness.Require(WorkshopCommandKind.Initialize, settings: settings);
            return harness;
        }
        catch (Exception error)
        {
            try { await harness.DisposeAsync(); }
            catch (AggregateException cleanup) { error.Data[CleanupFailureDiagnostic] = cleanup; }
            throw;
        }
    }
    public static async Task<WorkshopIntegrationHarness> Building(WorkshopConstruction construction,
        Action<WorkshopIntegrationHarness>? acquired = null)
    {
        var harness = await Initialized(construction.Settings, acquired);
        try
        {
            await harness.Require(WorkshopCommandKind.Construct, construction);
            return harness;
        }
        catch (Exception error)
        {
            try { await harness.DisposeAsync(); }
            catch (AggregateException cleanup) { error.Data[CleanupFailureDiagnostic] = cleanup; }
            throw;
        }
    }
    public static async Task<WorkshopIntegrationHarness> Running(WorkshopConstruction construction,
        Action<WorkshopIntegrationHarness>? acquired = null)
    {
        var harness = await Building(construction, acquired);
        try
        {
            await harness.Run();
            return harness;
        }
        catch (Exception error)
        {
            try { await harness.DisposeAsync(); }
            catch (AggregateException cleanup) { error.Data[CleanupFailureDiagnostic] = cleanup; }
            throw;
        }
    }

    /// <summary>What happens on the page while a Cut travels to the worker, and while the worker's answer travels back. In the browser the
    /// machine runs on and is drawn in both.</summary>
    public Func<Task>? CutOnItsWay { get; set; }
    public Func<Task>? CutAnswerOnItsWay { get; set; }

    public WorkshopCommand Command(WorkshopCommandKind kind, WorkshopConstruction? construction = null,
        WorkshopCommandIdentity? target = null, WorkshopCadenceSettings? settings = null, WorkshopRunControl? runControl = null, RopeSpanId? cut = null, Action<ICompiledScene>? beforeConstruct = null)
    {
        WorkshopNativePreparation.Validate(kind, construction, beforeConstruct);
        var sequence = new CommandSequence(checked(_sequence + 1));
        ICompiledScene? scene = null;
        WorkshopConstruction? source = kind switch
        {
            WorkshopCommandKind.Initialize => new WorkshopConstruction(new(1), settings!.Value, WorkshopInstances.Empty),
            WorkshopCommandKind.Construct => construction!.Value,
            WorkshopCommandKind.ConfigureCadence => Construction with { Settings = settings!.Value },
            _ => null
        };
        if (source is { } authored)
        {
            scene = WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, authored, new(101, 206), new(sequence.Value));
            WorkshopNativePreparation.Stage(scene, beforeConstruct);
            _authored.Add(scene.Identity, authored);
        }
        return new(sequence, kind, Latest.Read.Epoch.Value == 0 ? new(1) : Latest.Read.Epoch,
            Latest.Read.Revision, scene, target, Session: _host.Session,
            Cadence: _host.Schedule?.Revision ?? default, Projection: _host.Schedule?.World.Epoch ?? default,
            RunControl: runControl, Cut: cut);
    }

    private readonly WorkshopClientCursor _cursor = new(new(101, 206));

    public Task<WorkshopResponse> Dispatch(WorkshopCommand command) =>
        Dispatch(command, WorkshopWireFlatBuffers.EncodeCommand(command), out _);

    internal Task<WorkshopResponse> Dispatch(WorkshopCommand command, byte[] packet, out WorkshopRoutedCommand routed)
    {
        var readOrder = _cursor.ReadOrder;
        routed = Router.Dispatch(packet);
        _sequence = Math.Max(_sequence, command.Sequence.Value);
        return AcceptDispatch(command, readOrder, routed.Response);
    }

    private async Task<WorkshopResponse> AcceptDispatch(WorkshopCommand command, ulong readOrder, Task<byte[]> terminal)
    {
        var bytes = await terminal;
        var response = WorkshopWireFlatBuffers.DecodeResponse(bytes);
        var prepared = _cursor.PrepareAcknowledgement(command, response, readOrder, false);
        _cursor.Commit(prepared);
        if (prepared.Applicable)
        {
            Accept(response);
        }
        return response;
    }
    public Task<WorkshopResponse> Execute(WorkshopCommandKind kind, WorkshopConstruction? construction = null,
        WorkshopCommandIdentity? target = null, WorkshopCadenceSettings? settings = null, WorkshopRunControl? runControl = null, RopeSpanId? cut = null) =>
        Dispatch(Command(kind, construction, target, settings, runControl, cut));
    /// <summary>The typed control that sets <paramref name="owner"/>'s <paramref name="lane"/> to <paramref name="value"/>, through its
    /// row in the installed run-control table. The owner must have a row on that lane.</summary>
    public static WorkshopRunControl RunControl(RunControlRow row, RunControlValue value) => new(row.Owner, row.Id, value);

    public WorkshopRunControl RunControl(GpuBodyId owner, CuriousContraptions.Abstractions.RunControlLane lane, RunControlValue value, ElectricalSourceId source = default, RevoluteConstraintId joint = default) =>
        RunControl(Simulation.Scene, owner, lane, value, source, joint);

    /// <summary>The typed control that sets <paramref name="owner"/>'s <paramref name="lane"/> in <paramref name="scene"/>'s run-control
    /// table, found through <see cref="RunControlLanes.Find"/>. The owner must have a row on that lane.</summary>
    public static WorkshopRunControl RunControl(ICompiledScene scene, GpuBodyId owner, CuriousContraptions.Abstractions.RunControlLane lane,
        RunControlValue value, ElectricalSourceId source = default, RevoluteConstraintId joint = default)
    {
        if (lane == CuriousContraptions.Abstractions.RunControlLane.SourceEnable && source == default)
            source = scene.RunControls.Where(r => r.Owner == owner && r.Lane == lane).Select(r => r.Source).Single();
        int laneIndex = -1;
        if (joint != default)
        {
            var drives = scene.Physics.RevoluteDrives;
            for (var i = 0; i < drives.Length; i++)
                if (drives[i].Joint == joint) { laneIndex = i; break; }
            if (laneIndex == -1)
                throw new ArgumentException($"Joint {joint.Value} has no revolute drive.", nameof(joint));
        }
        else if (lane == CuriousContraptions.Abstractions.RunControlLane.RevoluteDriveTarget)
        {
            var singleRow = scene.RunControls.Where(r => r.Owner == owner && r.Lane == lane).Single();
            laneIndex = singleRow.LaneIndex;
        }
        return new(owner, (RunControlLanes.Find(scene.RunControls, owner, lane, source, laneIndex) ??
            throw new InvalidOperationException($"Owner {owner.Value} has no {lane} run control.")).Id, value);
    }

    /// <summary>The typed control that sets the one lane of <paramref name="owner"/>'s rows that takes <paramref name="value"/>'s kind.</summary>
    public static WorkshopRunControl RunControl(ICompiledScene scene, GpuBodyId owner, RunControlValue value) =>
        RunControl(scene, owner, scene.RunControls.Where(row => row.Owner == owner).Select(row => row.Lane)
            .Single(lane => RunControlLanes.ValueKind(lane) == value.Kind), value);
    public async Task<WorkshopCommandResult> Require(WorkshopCommandKind kind, WorkshopConstruction? construction = null,
        WorkshopCadenceSettings? settings = null, WorkshopRunControl? runControl = null, RopeSpanId? cut = null)
    {
        var response = await Execute(kind, construction, settings: settings, runControl: runControl, cut: cut);
        Assert.True(response.Result.Outcome == WorkshopCommandOutcome.Applied,
            $"{kind} refused: {response.Result.Reason}; {string.Join("\n", Simulation.Diagnostics.Snapshot().Select(row => row.ToString()))}");
        return response.Result;
    }
    private void Accept(WorkshopResponse response)
    {
        Latest = response;
        if (!_holdEventDrain) Publish();
        if (response.Kind == WorkshopResponseKind.Read) Presentation?.Accept(response);
    }
    public byte[] Publish()
    {
        var batch = Device.DrainEvents();
        if (batch.Length != 0) Publications.Add(batch);
        if (Shared is not { } memory) return batch;
        var before = _consumer.Lapped;
        var delivered = new List<SimulationEventRecord>();
        while (_consumer.TryRead(memory, SimulationDomain.None, out var record)) delivered.Add(record);
        Records.AddRange(delivered);
        if (Presentation is not null && _host.Schedule is { } schedule)
            Presentation.AcceptEvents(EventRingDelivery.Read(EventRingDelivery.Write(memory.Epoch,
                _consumer.Lapped - before, delivered.ToArray())), schedule.World);
        return batch;
    }
    public async Task Run()
    {
        await Require(WorkshopCommandKind.Run);
        Reads.Clear(); Ledgers.Clear(); Record();
    }
    public async Task<List<WorkshopRead>> Advance(int ticks)
    {
        var result = new List<WorkshopRead>(ticks);
        for (var i = 0; i < ticks; i++)
        {
            var advance = await AdvanceOne();
            Assert.True(advance.Outcome == WorkshopCommandOutcome.Applied,
                $"Advance refused: {advance.Reason}; {string.Join("\n", Simulation.Diagnostics.Snapshot().Select(row => row.ToString()))}");
            Record(); result.Add(Committed);
        }
        return result;
    }
    /// <summary>The installation of the finished Run carries its last tick; nothing is published besides.</summary>
    public async Task<WorkshopResponse> CompleteRun()
    {
        await Simulation.CompleteRun();
        _host.CommitCandidate();
        return Latest = _host.InstalledEndpoint!.Value;
    }

    /// <summary>A tick is committed at the clock's present time, which the test moves itself: the worker is as late as the test makes it.
    /// Otherwise each tick moves the clock to its own deadline.</summary>
    public bool ClockHeld { get; set; }

    public async Task<WorkshopCommandResult> AdvanceOne()
    {
        var schedule = _host.Schedule!.Value;
        if (!ClockHeld) Time.Tick(schedule, Simulation.Committed.Tick, RunStarted);
        if (schedule.World.Playback != WorldPlayback.Running)
            return await Simulation.Advance();
        var owner = _host.RunTick.Owner;
        try { return await _host.RunTick.Advance(Simulation, ReadRunSchedule, PublishRunTick, RetireRunTransport); }
        catch (Exception error)
        {
            _host.RunTick.HandleLoopFailure(Simulation, owner, error, RetireRunTransport);
            throw;
        }
    }

    private WorkshopSchedule? ReadRunSchedule()
    {
        BeforeRunScheduleRead?.Invoke();
        return _host.Schedule;
    }

    public Action<Exception> CaptureRunLoopFailure()
    {
        var owner = _host.RunTick.Owner;
        return cause => _host.RunTick.HandleLoopFailure(Simulation, owner, cause, RetireRunTransport);
    }

    private void RetireRunTransport(WorkshopPublicationException failure) => TransportRetired?.Invoke(failure);

    private void PublishRunTick(WorkshopCommandResult result)
    {
#if PLAYTEST
        if (result.Outcome == WorkshopCommandOutcome.Applied) Trace?.Append(TraceSample());
#endif
        PublishRead(result);
    }

    private void PublishRead(WorkshopCommandResult result) => AcceptPublication(_publisher.Encode(result));

    private void AcceptPublication(WorkshopPhysicalPublication publication)
    {
        var response = RuntimeTestServices.Core.Codecs.Commands.DecodeResponse(publication.Read);
        AcceptRead(response);
        ForwardAnimationRead(publication);
        PhysicalProduced?.Invoke(response, publication);
    }
    public async Task<List<WorkshopRead>> AdvanceIncludingCurrent(int ticks)
    {
        var before = Committed;
        return [before, .. await Advance(ticks)];
    }
    public async Task<byte[]> AdvanceUndrained(int ticks)
    {
        _holdEventDrain = true;
        try { await Advance(ticks); }
        finally { _holdEventDrain = false; }
        return Publish();
    }

    private void AcceptRead(WorkshopResponse response)
    {
        var prepared = _cursor.PrepareRead(response);
        _cursor.Commit(prepared);
        if (prepared.Applicable) Accept(response);
    }
    private void Record() { Reads.Add(Committed); Ledgers.Add(Device.CommittedContactWork); }
    public Task<WorkshopCommandResult> Reset() => Require(WorkshopCommandKind.Reset);
    public IEnumerable<SimulationEventRecord> Of(SimulationEventKind kind) => Records.Where(record => record.Kind == kind);
    public TaskCompletionSource HoldInstallation() => _host.Hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public void CompleteInstallation() { var held = _host.Hold; _host.Hold = null; held?.SetResult(); }
    public TaskCompletionSource HoldPreparedCandidate() => _host.PreparedHold = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        // Terminal ownership prevents duplicate commands, even when a teardown reports failure.
        _disposed = true;
        try
        {
            if (Latest.Read.Epoch.Value != 0) await Require(WorkshopCommandKind.Dispose);
        }
        catch (Exception wire)
        {
            try { await DisposeOwnedResources(); }
            catch (AggregateException local) { throw new AggregateException("Workshop harness teardown failed.", wire, local); }
            throw new AggregateException("Workshop wire teardown failed.", wire);
        }
        await DisposeOwnedResources();
    }

    internal async ValueTask RetireBrowser()
    {
        if (_disposed) return;
        _disposed = true;
        await DisposeOwnedResources();
    }

    private async ValueTask DisposeOwnedResources()
    {
        try { await DisposeSimulation(); }
        finally { Animation.Dispose(); }
    }

    private async ValueTask DisposeSimulation()
    {
        // A partially initialized harness can own a device without a simulation.
        try { await Executor.DisposeAsync(); }
        catch (Exception executor)
        {
            try { await Device.DisposeAsync(); }
            catch (Exception device) { throw new AggregateException("Workshop owned resource teardown failed.", executor, device); }
            throw new AggregateException("Workshop executor teardown failed.", executor);
        }
        try { await Device.DisposeAsync(); }
        catch (Exception device) { throw new AggregateException("Workshop device teardown failed.", device); }
    }

    public static async Task<List<WorkshopRead>> Observe(WorkshopConstruction construction, int ticks) =>
        (await ObserveAccounting(construction, ticks)).Reads;
    /// <summary>The production Simulation on the worker's transport: Construct, Run, `ticks` Advances, Reset (Story 9R.6 reuses it).</summary>
    public static async Task<(WorkshopRead Built, List<WorkshopRead> Run, WorkshopRead Reset, IPhysicsSceneDeclaration Physics)>
        ObserveReset(WorkshopConstruction construction, int ticks, SimulationCadence? cadence = null, bool includeBuilt = false)
    {
        if (cadence is { } selected) construction = construction with { Settings = construction.Settings with { Simulation = selected } };
        await using var harness = await Building(construction);
        var built = harness.Committed;
        await harness.Run();
        var reads = await harness.Advance(ticks);
        if (includeBuilt) reads.Insert(0, built);
        var installed = harness.Simulation.Scene.Physics;
        await harness.Reset();
        return (built, reads, harness.Committed, installed);
    }
    public static async Task<(List<WorkshopRead> Reads, List<ContactWorkLedger> Ledgers)> ObserveAccounting(WorkshopConstruction construction, int ticks)
    {
        await using var harness = await Running(construction);
        await harness.Advance(ticks);
        return (harness.Reads, harness.Ledgers);
    }
    public static async Task<List<List<WorkshopRead>>> ObservePhases(WorkshopConstruction construction,
        params ((GpuBodyId Owner, RunControlValue Value)[] Controls, int Ticks)[] phases)
    {
        await using var harness = await Running(construction);
        var result = new List<List<WorkshopRead>>();
        foreach (var (controls, ticks) in phases)
        {
            foreach (var (owner, value) in controls)
                await harness.Require(WorkshopCommandKind.ConfigureRunControl, runControl: RunControl(harness.Simulation.Scene, owner, value));
            result.Add(await harness.Advance(ticks));
        }
        return result;
    }
}
