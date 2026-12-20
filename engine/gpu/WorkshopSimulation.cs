using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Gpu;

public sealed class WorkshopSimulation : IWorkshopSimulation
{
    private readonly Dictionary<RopeRouteId, RopeCutCommit> _pendingCuts = new();
    public WorkshopCommandResult CutRope(RopeSpanId span)
    {
        if (_pending != 0) return Reject(WorkshopRejection.Busy);
        if (Phase is not (WorkshopSimulationPhase.Running or WorkshopSimulationPhase.Paused))
            return Reject(WorkshopRejection.WrongPhase);
        if (!Scene.Physics.TryGetTensileSpan(span, out var declared)) return Reject(WorkshopRejection.UnknownRopeSpan);
        if (_pendingCuts.ContainsKey(declared.Route) || IPhysicsSceneDeclaration.HasCutRoute(Committed, declared.Route))
            return Reject(WorkshopRejection.RopeAlreadyCut);
        _pendingCuts.Add(declared.Route, new(span, Committed.PhysicalRevision));
        return Applied();
    }
    // Held run controls by compiled row. Each applies on every committed step until a lifecycle point (Construct, Configure, Run from
    // Building, a committed Reset) clears the table; a discarded or cancelled operation keeps it.
    private readonly Dictionary<RunControlId, (RunControlRow Row, RunControlValue Value)> _runControls = new(16);
    /// <summary>The value held for row <paramref name="id"/>, or null when no control is held for it.</summary>
    public RunControlValue? HeldRunControl(RunControlId id) => _runControls.TryGetValue(id, out var held) ? held.Value : null;
    /// <summary>Holds a typed run control for the next committed step. Refused while another operation is pending, outside Running
    /// or Paused, for an id the compiled table does not have, for an owner other than the row's, for a value kind the row's lane does
    /// not take, and for a scalar outside the row's declared bounds.</summary>
    public WorkshopCommandResult ConfigureRunControl(WorkshopRunControl control)
    {
        if (!control.IsCanonical) throw new ArgumentException("Invalid run control.", nameof(control));
        if (_pending != 0) return Reject(WorkshopRejection.Busy);
        if (Phase is not (WorkshopSimulationPhase.Running or WorkshopSimulationPhase.Paused)) return Reject(WorkshopRejection.WrongPhase);
        var refusal = Scene.AdmitRunControl(control, out var row);
        if (refusal != WorkshopRejection.None) return Reject(refusal);
        _runControls[row.Id] = (row, control.Value);
        return Applied();
    }
    private readonly IWorkshopGpuDevice _device;
    private readonly IWorkshopCaptureClock _clock;
    private readonly IWorkshopInstallation _installation;
    public WorkshopGpuProfile Profile { get; private set; }
    private ulong _operation, _activeOperation;
    private ulong _firstCancelled, _secondCancelled;
    private WorkshopSimulationPhase _priorPhase;
    public bool HasPendingGpuOperation => _pending != 0;
    public AuthorityRevision Revision => Committed.Revision;
    private ulong _epoch = 1;
    private int _pending;
    // Read-validation declarations belong to the committed compiled installation, including cadence-derived timer durations.
    private (CompiledSceneId Scene, HashSet<ActivationNodeId> Nodes, Dictionary<ActivationNodeId, ActivationNodeDeclaration> Timers) _activationDeclarations;
    private HashSet<ActivationNodeId> MutableActivationNodes()
    {
        if (_activationDeclarations.Nodes is null || _activationDeclarations.Scene != Scene.Identity)
        {
            var nodes = new HashSet<ActivationNodeId>(16);
            var timers = new Dictionary<ActivationNodeId, ActivationNodeDeclaration>(16);
            foreach (var node in Scene.Activation.Nodes)
            {
                if (!ActivationNodeRoute.TryGet(node.Kind, out var route)) continue;
                if (route.Mutable) nodes.Add(node.Id);
                if (route.Input == ActivationInput.Timer) timers.Add(node.Id, node);
            }
            _activationDeclarations = (Scene.Identity, nodes, timers);
        }
        return _activationDeclarations.Nodes;
    }
    private bool _disposed;
    public SimulationEpoch Epoch => new(_epoch);
    public ICompiledScene Scene { get; private set; }
    public WorkshopRead Committed { get; private set; }
    public WorkshopSimulationPhase Phase { get; private set; } = WorkshopSimulationPhase.Uninitialized;
    public WorkshopRejection Fault { get; private set; }
    public IWorkshopDiagnostics Diagnostics { get; }
    public WorkshopSimulation(IWorkshopGpuDevice device, IWorkshopCaptureClock clock, ICompiledScene scene, CadenceRevision revision,
        IWorkshopInstallation installation, GpuDeviceOwnership deviceOwnership, IWorkshopDiagnostics? diagnostics = null,
        CommandSequence initialOperation = default)
    {
        _operation = initialOperation.Value;
        if (!Enum.IsDefined(deviceOwnership)) throw new ArgumentException("Undefined GPU device ownership.", nameof(deviceOwnership));
        Diagnostics = diagnostics ?? new WorkshopDiagnostics();
        _deviceOwnership = deviceOwnership;
        scene.Validate();
        var settings = scene.Settings;
        Profile = new(settings.Simulation, settings.Physical, revision); Profile.Validate();
        Scene = scene;
        _installation = installation ?? throw new ArgumentNullException(nameof(installation));
        _device = device ?? throw new ArgumentNullException(nameof(device));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        if (clock.Generation.Value == 0) throw new ArgumentException("A qualified native clock generation is required.");
    }

    private WorkshopRead CaptureForCommit(WorkshopRead candidate)
    {
        // Every fallible clock operation occurs before the physical buffer swap.
        var capture = _clock.Capture();
        capture.Validate();
        if (capture.Domain != WorkshopClockDomain.SimulationMonotonic || capture.Generation != _clock.Generation ||
            (Committed.Capture is { } prior && (prior.Generation != capture.Generation || capture.Time.Value < prior.Time.Value)))
            throw new ArgumentException("Physical capture clock reversed or changed origin.");
        return candidate with { Capture = capture };
    }

    public async ValueTask<WorkshopCommandResult> Initialize()
    {
        if (Phase != WorkshopSimulationPhase.Uninitialized) return Reject(WorkshopRejection.WrongPhase);
        if (!Begin(WorkshopSimulationPhase.Initializing, false, out var owner, out var epoch))
            return Reject(WorkshopRejection.IdentityExhausted);
        try
        {
            // Device capability/schema and the empty generation must all be admitted.
            var candidate = await _device.Admit(Scene, epoch, Profile, new(owner));
            var read = CandidateRead(candidate, owner);
            if (!Owns(owner)) return Superseded(owner);
            ValidateInitialRead(read, Scene, epoch);
            read = CaptureForCommit(read);
            await _installation.Prepare(new(owner), read, Scene, Profile, WorkshopSimulationPhase.Building);
            if (!Owns(owner)) return Superseded(owner);
            _device.Commit(new(owner));
            Committed = read;
            Phase = WorkshopSimulationPhase.Building;
            return Applied();
        }
        catch (Exception error) when (error is WorkshopStorageException or OutOfMemoryException) { return StorageRejected(owner); }
        catch (CuriousContraptions.Abstractions.EventPreparationException error) { return EventPreparationRejected(owner, error.Reason); }
        catch (WorkshopInstallationException error) { return InstallationRejected(owner, error); }
        catch (Exception error)
        {
            var failed = Failure(owner, WorkshopRejection.InvalidRead);
            Diagnostics.Fault(FaultSite.Initialize, error);
            return failed;
        }
        finally { DiscardOperation(owner); }
    }

    public async ValueTask<WorkshopCommandResult> Construct(ICompiledScene candidate)
    {
        if (!CanAdvanceRevision(out var nextRevision)) return new(WorkshopCommandOutcome.Faulted, WorkshopRejection.IdentityExhausted);
        if (Phase != WorkshopSimulationPhase.Building) return Reject(WorkshopRejection.WrongPhase);
        if (_pending != 0) return Reject(WorkshopRejection.Busy);
        try { candidate.Validate(); }
        catch (ArgumentException) { return Reject(WorkshopRejection.InvalidConstruction); }
        catch (Exception error) when (error is WorkshopStorageException or OutOfMemoryException) { return Reject(WorkshopRejection.Capacity); }
        if (Scene.Revision.Value == ulong.MaxValue ||
            candidate.Revision.Value != Scene.Revision.Value + 1)
            return Reject(WorkshopRejection.WrongRevision);
        if (!Begin(WorkshopSimulationPhase.Admitting, true, out var owner, out var epoch))
            return Reject(WorkshopRejection.IdentityExhausted);
        try
        {
            var gpuCandidate = await _device.Admit(candidate, epoch, Profile, new(owner));
            var read = CandidateRead(gpuCandidate, owner);
            if (!Owns(owner)) return Superseded(owner);
            ValidateInitialRead(read, candidate, epoch);
            read = CaptureForCommit(read with { Revision = nextRevision });
            await _installation.Prepare(new(owner), read, candidate, Profile, WorkshopSimulationPhase.Building);
            if (!Owns(owner)) return Superseded(owner);
            _device.Commit(new(owner));
            _runControls.Clear();
            Scene = candidate;
            _runControls.Clear();
            Committed = read;
            _epoch = epoch.Value;
            Phase = WorkshopSimulationPhase.Building;
            return Applied();
        }
        catch (GpuAdmissionException)
        {
            if (!Owns(owner)) return Superseded(owner);
            Phase = WorkshopSimulationPhase.Building;
            return Reject(WorkshopRejection.GpuAdmission);
        }
        catch (Exception error) when (error is WorkshopStorageException or OutOfMemoryException) { return StorageRejected(owner); }
        catch (CuriousContraptions.Abstractions.EventPreparationException error) { return EventPreparationRejected(owner, error.Reason); }
        catch (WorkshopInstallationException error) { return InstallationRejected(owner, error); }
        catch (Exception error)
        {
            var failed = Failure(owner, WorkshopRejection.InvalidRead);
            Diagnostics.Fault(FaultSite.Construct, error);
            return failed;
        }
        finally { DiscardOperation(owner); }
    }

    public WorkshopCommandTerminal Save()
    {
        if (AdmitRevisionCommand(WorkshopCommandKind.Save, out var nextRevision) is { } refused) return refused;
        Committed = Committed with { Revision = nextRevision };
        return new(Applied());
    }

    public ValueTask<WorkshopCommandTerminal> Run() => ChangePlayback(WorkshopCommandKind.Run, WorkshopSimulationPhase.Running);
    public ValueTask<WorkshopCommandTerminal> Pause() => ChangePlayback(WorkshopCommandKind.Pause, WorkshopSimulationPhase.Paused);
    public ValueTask<WorkshopCommandTerminal> ResumeRun() => ChangePlayback(WorkshopCommandKind.Resume, WorkshopSimulationPhase.Running);
    private async ValueTask<WorkshopCommandTerminal> ChangePlayback(WorkshopCommandKind kind, WorkshopSimulationPhase target)
    {
        if (AdmitRevisionCommand(kind, out var nextRevision) is { } refused) return refused;
        if (!Begin(Phase, false, out var owner, out _)) throw new InvalidOperationException("Admitted playback identity is no longer available.");
        try
        {
            var read = Committed with { Revision = nextRevision };
            await _installation.Prepare(new(owner), read, Scene, Profile, target);
            if (!Owns(owner)) return new(Superseded(owner));
            if (kind == WorkshopCommandKind.Run) _runControls.Clear();
            Committed = read; Phase = target;
            return new(Applied());
        }
        catch (Exception error) when (error is WorkshopStorageException or OutOfMemoryException) { return new(StorageRejected(owner)); }
        catch (CuriousContraptions.Abstractions.EventPreparationException error) { return new(EventPreparationRejected(owner, error.Reason)); }
        catch (WorkshopInstallationException error) { return new(InstallationRejected(owner, error)); }
        finally { EndOperation(owner); }
    }

    private WorkshopCommandTerminal? AdmitRevisionCommand(WorkshopCommandKind kind, out AuthorityRevision next)
    {
        var terminal = StageRevisionCommand(kind, Phase, Revision, _pending != 0,
            kind == WorkshopCommandKind.Save || _operation < ulong.MaxValue, out var fault, out next);
        ApplyAuthorityFault(fault);
        return terminal;
    }

    internal readonly record struct AuthorityFault(WorkshopSimulationPhase Phase, WorkshopRejection Reason);

    internal static WorkshopCommandTerminal? StageRevisionCommand(WorkshopCommandKind kind, WorkshopSimulationPhase predecessor,
        AuthorityRevision revision, bool busy, bool operationAvailable, out AuthorityFault? fault, out AuthorityRevision next)
    {
        fault = null;
        next = default;
        if (WorkshopCommandResultRules.AuthorityCommandPhase(kind) != predecessor) return new(Reject(WorkshopRejection.WrongPhase));
        if (busy) return new(Reject(WorkshopRejection.Busy));
        var effect = AuthorityAdvanceEffect(revision, out next);
        fault = ProjectAuthorityFault(effect);
        if (fault is { } projected) return new(Reject(projected.Reason), effect);
        return operationAvailable ? null : new(Reject(WorkshopRejection.IdentityExhausted));
    }

    public async ValueTask<WorkshopCommandResult> Configure(ICompiledScene construction, CadenceRevision revision)
    {
        if (Phase != WorkshopSimulationPhase.Building) return Reject(WorkshopRejection.WrongPhase);
        if (_pending != 0) return Reject(WorkshopRejection.Busy);
        if (!CanAdvanceRevision(out var nextRevision)) return new(WorkshopCommandOutcome.Faulted, WorkshopRejection.IdentityExhausted);
        construction.Validate();
        var settings = construction.Settings;
        if (construction.Revision != Scene.Revision) return Reject(WorkshopRejection.WrongRevision);
        settings.Validate(); revision.Validate();
        if (revision.Value <= Profile.Revision.Value) return Reject(WorkshopRejection.StaleGeneration);
        var profile = new WorkshopGpuProfile(settings.Simulation, settings.Physical, revision);
        if (!Begin(WorkshopSimulationPhase.Admitting, false, out var owner, out var epoch))
            return Reject(WorkshopRejection.IdentityExhausted);
        try
        {
            var candidate = await _device.Admit(construction, epoch, profile, new(owner));
            if (!Owns(owner)) return Superseded(owner);
            var read = CandidateRead(candidate, owner);
            ValidateInitialRead(read, construction, epoch);
            read = CaptureForCommit(read with { Revision = nextRevision });
            await _installation.Prepare(new(owner), read, construction, profile, WorkshopSimulationPhase.Building);
            if (!Owns(owner)) return Superseded(owner);
            _device.Commit(new(owner));
            _runControls.Clear();
            Scene = construction; Profile = profile; Committed = read; Phase = WorkshopSimulationPhase.Building;
            return Applied();
        }
        catch (Exception error) when (error is WorkshopStorageException or OutOfMemoryException) { return StorageRejected(owner); }
        catch (CuriousContraptions.Abstractions.EventPreparationException error) { return EventPreparationRejected(owner, error.Reason); }
        catch (WorkshopInstallationException error) { return InstallationRejected(owner, error); }
        catch
        {
            if (_activeOperation != owner) return Superseded(owner);
            if (Owns(owner)) Phase = _priorPhase;
            throw;
        }
        finally { DiscardOperation(owner); }
    }

    public ValueTask<WorkshopCommandResult> Advance() => AdvanceCore(false);
    public ValueTask<WorkshopCommandResult> StepOnce() => AdvanceCore(true);
    private async ValueTask<WorkshopCommandResult> AdvanceCore(bool step)
    {
        if (!CanAdvanceRevision(out var nextRevision)) return new(WorkshopCommandOutcome.Faulted, WorkshopRejection.IdentityExhausted);
        if (Phase != (step ? WorkshopSimulationPhase.Paused : WorkshopSimulationPhase.Running)) return Reject(WorkshopRejection.WrongPhase);
        if (Committed.Tick.Value >= Profile.RunTickLimit) return Reject(WorkshopRejection.WrongPhase);
        if (_pending != 0) return Reject(WorkshopRejection.Busy);
        var source = Committed;
        if (!Begin(step ? WorkshopSimulationPhase.Paused : WorkshopSimulationPhase.Running, false, out var owner, out _))
            return Reject(WorkshopRejection.IdentityExhausted);
        try
        {
            var cuts = _pendingCuts.Values.Select(cut => cut.Span).ToArray();
            var candidate = await _device.Advance(source, new(owner), TickControlComposition.For(source.Electrical, source.DriveTargets, _runControls.Values) with { Cuts = cuts, Guides = Scene.Physics.RopeGuides.ToArray() });
            var read = CandidateRead(candidate, owner);
            if (!Owns(owner)) return Superseded(owner);
            ValidateAdvancedRead(source, read);
            read = CaptureForCommit(read with { Revision = nextRevision });
            var phase = step ? WorkshopSchedule.StepEndpointPhase(read.Tick, Profile.RunTickLimit) : WorkshopSimulationPhase.Running;
            if (step) await _installation.Prepare(new(owner), read, Scene, Profile, phase);
            if (!Owns(owner)) return Superseded(owner);
            _device.Commit(new(owner));
            Committed = read;
            Phase = phase;
            _pendingCuts.Clear();
            return Applied();
        }
        catch (Exception error) when (error is WorkshopStorageException or OutOfMemoryException) { return StorageRejected(owner); }
        catch (CuriousContraptions.Abstractions.EventPreparationException error) { return EventPreparationRejected(owner, error.Reason); }
        catch (WorkshopInstallationException error) { return InstallationRejected(owner, error); }
        catch (Exception error)
        {
            var failed = Failure(owner, WorkshopRejection.InvalidRead);
            Diagnostics.Fault(FaultSite.Advance, error);
            return failed;
        }
        // Counts every request, independently of ownership. A stale completion cannot clear a new one.
        finally { DiscardOperation(owner); }
    }

    public async ValueTask<WorkshopCommandResult> Reset()
    {
        if (!CanAdvanceRevision(out var nextRevision)) return new(WorkshopCommandOutcome.Faulted, WorkshopRejection.IdentityExhausted);
        if (Phase is WorkshopSimulationPhase.Uninitialized or WorkshopSimulationPhase.Initializing or WorkshopSimulationPhase.Disposed)
            return Reject(WorkshopRejection.WrongPhase);
        if (Phase == WorkshopSimulationPhase.Resetting || _pending >= 2)
            return Reject(WorkshopRejection.Busy);
        if (!Begin(WorkshopSimulationPhase.Resetting, true, out var owner, out var epoch))
            return Reject(WorkshopRejection.IdentityExhausted);
        try
        {
            var candidate = await _device.Admit(Scene, epoch, Profile, new(owner));
            var read = CandidateRead(candidate, owner);
            if (!Owns(owner)) return Superseded(owner);
            ValidateInitialRead(read, Scene, epoch);
            read = CaptureForCommit(read with { Revision = nextRevision });
            await _installation.Prepare(new(owner), read, Scene, Profile, WorkshopSimulationPhase.Building);
            if (!Owns(owner)) return Superseded(owner);
            _device.Commit(new(owner));
            // Reset alone restores the authored enable: in-run supply controls end with the run they changed.
            _runControls.Clear();
            _pendingCuts.Clear();
            Committed = read;
            _epoch = epoch.Value;
            Phase = WorkshopSimulationPhase.Building;
            Fault = WorkshopRejection.None;
            return Applied();
        }
        catch (Exception error) when (error is WorkshopStorageException or OutOfMemoryException) { return StorageRejected(owner); }
        catch (CuriousContraptions.Abstractions.EventPreparationException error) { return EventPreparationRejected(owner, error.Reason); }
        catch (WorkshopInstallationException error) { return InstallationRejected(owner, error); }
        catch (Exception error)
        {
            var failed = Failure(owner, WorkshopRejection.InvalidRead);
            Diagnostics.Fault(FaultSite.Reset, error);
            return failed;
        }
        finally { DiscardOperation(owner); }
    }

    // Invalidates only an operation that has not crossed its synchronous Commit boundary.
    public WorkshopCommandResult CancelPending()
    {
        if (!HasCancellableOperation) return Reject(WorkshopRejection.AlreadyCommitted);
        if (_operation == ulong.MaxValue) return Reject(WorkshopRejection.IdentityExhausted);
        // The active cancellable operation checked authority before entry and owns the next revision.
        if (AuthorityAdvanceEffect(Revision, out var nextRevision) != WorkshopCommandEffect.None)
            throw new InvalidOperationException("Active cancellable operation has no reserved authority revision.");
        var owner = _activeOperation;
        _activeOperation = 0;
        _operation++;
        if (_firstCancelled == 0) _firstCancelled = owner;
        else _secondCancelled = owner;
        Phase = _priorPhase;
        Committed = Committed with { Revision = nextRevision };
        _installation.Abort(new(owner));
        return Applied();
    }

    public void StopSimulation(WorkshopRejection reason)
    {
        if (_disposed) return;
        if (reason is not (WorkshopRejection.Capacity or WorkshopRejection.ReliableStalled or WorkshopRejection.Transport))
            throw new ArgumentException("Unsupported scheduling fault.");
        Phase = WorkshopSimulationPhase.Faulted;
        Fault = reason;
    }

    public async ValueTask CompleteRun()
    {
        if (Phase != WorkshopSimulationPhase.Running || _pending != 0 || Committed.Tick.Value != Profile.RunTickLimit)
            throw new InvalidOperationException("Only the committed Workshop timeout may complete a Run.");
        if (!Begin(WorkshopSimulationPhase.Running, false, out var owner, out _)) throw new InvalidOperationException("Completion owner exhausted.");
        try
        {
            await _installation.Prepare(new(owner), Committed, Scene, Profile, WorkshopSimulationPhase.Completed);
            if (!Owns(owner)) { _installation.Abort(new(owner)); throw new WorkshopInstallationException(); }
            Phase = WorkshopSimulationPhase.Completed;
        }
        finally { EndOperation(owner); }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        _installation.Retire();
        Phase = WorkshopSimulationPhase.Disposed;
        // Disposal never needs to allocate another identity, including at counter exhaustion.
        if (_deviceOwnership == GpuDeviceOwnership.Owned) await _device.DisposeAsync();
    }
    private readonly GpuDeviceOwnership _deviceOwnership;

    private bool CanAdvanceRevision(out AuthorityRevision next)
    {
        var effect = AuthorityAdvanceEffect(Revision, out next);
        ApplyAuthorityFault(ProjectAuthorityFault(effect));
        return effect == WorkshopCommandEffect.None;
    }

    private static WorkshopCommandEffect AuthorityAdvanceEffect(AuthorityRevision revision, out AuthorityRevision next) =>
        revision.TryAdvance(out next) ? WorkshopCommandEffect.None : WorkshopCommandEffect.AuthorityExhausted;

    private static AuthorityFault? ProjectAuthorityFault(WorkshopCommandEffect effect) =>
        effect == WorkshopCommandEffect.AuthorityExhausted
            ? new(WorkshopSimulationPhase.Faulted, WorkshopRejection.IdentityExhausted) : null;

    private void ApplyAuthorityFault(AuthorityFault? fault)
    {
        if (fault is not { } projected) return;
        Phase = projected.Phase;
        Fault = projected.Reason;
    }

    private bool HasCancellableOperation => _activeOperation != 0 &&
        Phase is WorkshopSimulationPhase.Admitting or WorkshopSimulationPhase.Resetting;

    private bool Begin(WorkshopSimulationPhase phase, bool nextEpoch, out ulong owner, out SimulationEpoch epoch)
    {
        owner = _operation;
        epoch = new(_epoch);
        if (_operation == ulong.MaxValue || (nextEpoch && _epoch == ulong.MaxValue)) return false;
        owner = ++_operation;
        if (nextEpoch) epoch = new(_epoch + 1);
        _pending++;
        if (!HasCancellableOperation) _priorPhase = Phase;
        _activeOperation = owner;
        Phase = phase;
        return true;
    }
    private bool WasCancelled(ulong owner) => owner == _firstCancelled || owner == _secondCancelled;

    private void DiscardOperation(ulong owner)
    {
        try { _device.Discard(new(owner)); }
        finally { EndOperation(owner); }
    }

    private void EndOperation(ulong owner)
    {
        if (_activeOperation == owner) _activeOperation = 0;
        if (_firstCancelled == owner) _firstCancelled = 0;
        if (_secondCancelled == owner) _secondCancelled = 0;
        _pending--;
    }

    private bool Owns(ulong operation) => !_disposed && _activeOperation == operation &&
        Phase != WorkshopSimulationPhase.Faulted;
    // A superseded installation carries no cause and is an ordinary transport rejection; a failed one is also a fault.
    private WorkshopCommandResult EventPreparationRejected(ulong owner, CuriousContraptions.Abstractions.EventPublicationPreparation reason)
    {
        if (!Owns(owner)) return Superseded(owner);
        Phase = _priorPhase;
        return Reject(reason switch
        {
            CuriousContraptions.Abstractions.EventPublicationPreparation.StorageUnavailable => WorkshopRejection.Capacity,
            CuriousContraptions.Abstractions.EventPublicationPreparation.SequenceExhausted => WorkshopRejection.IdentityExhausted,
            _ => throw new ArgumentOutOfRangeException(nameof(reason))
        });
    }

    private WorkshopCommandResult StorageRejected(ulong owner)
    {
        if (!Owns(owner)) return Superseded(owner);
        Phase = _priorPhase;
        return Reject(WorkshopRejection.Capacity);
    }

    private WorkshopCommandResult InstallationRejected(ulong owner, WorkshopInstallationException error)
    {
        if (_activeOperation != owner) return Superseded(owner);
        _installation.Abort(new(owner));
        if (Owns(owner)) Phase = _priorPhase;
        if (error.InnerException is { } cause) Diagnostics.Fault(FaultSite.Installation, cause);
        return Reject(error.Reason);
    }

    private WorkshopCommandResult Failure(ulong owner, WorkshopRejection reason)
    {
        if (!Owns(owner)) return Superseded(owner);
        Phase = WorkshopSimulationPhase.Faulted;
        Fault = reason;
        return new(WorkshopCommandOutcome.Faulted, reason);
    }
    private static WorkshopCommandResult Applied() => new(WorkshopCommandOutcome.Applied, WorkshopRejection.None);
    private WorkshopCommandResult Superseded(ulong owner)
    {
        _installation.Abort(new(owner));
        return WasCancelled(owner) ? new(WorkshopCommandOutcome.Cancelled, WorkshopRejection.Cancelled)
            : new(WorkshopCommandOutcome.Superseded, WorkshopRejection.None);
    }
    private static WorkshopCommandResult Reject(WorkshopRejection reason) => new(WorkshopCommandOutcome.Rejected, reason);

    private static WorkshopRead CandidateRead(WorkshopGpuCandidate candidate, ulong owner)
    {
        if (candidate.Sequence.Value != owner || candidate.Read.Revision.Value != 0) throw new ArgumentException("GPU candidate command sequence does not match.");
        return candidate.Read;
    }

    internal static void ValidateInitialRead(WorkshopRead read, ICompiledScene construction, SimulationEpoch epoch)
    {
        WorkshopMessages.ValidatePresentationOwners(read,construction);
        var physics = construction.Physics;
        ValidateInitialPhysicalStores(read, physics);
        ValidateInitialActuatorsAndGuides(read.Presentation);

        foreach (var load in read.Presentation.Loads)
            if (load.Phase != ContactLoadPhase.Empty || load.MeasuredMass != 0)
                throw new ArgumentException("Admission retained contact load.");
        for (var i = 0; i < read.Airflow.Count; i++)
        {
            var source = read.Airflow[i];
            if (source.Availability != AirflowAvailability.Unavailable || source.FlowSpeed != 0 || source.TransferPower != 0 ||
                source.Work.Value != 0 || source.JetLoss.Value != 0 || source.CommitWork.Value != 0 || source.CommitLoss.Value != 0)
                throw new ArgumentException("Admission retained airflow work.");
        }
        // The occurrence rows are device-private (Story 9A.23 D9): the device admits them against the scene; the read carries the stores.
        read.ContactWorks.ValidateScene(physics);
        var network = construction.Activation;
        var initial = network.Clear();
        var timers = network.ClearTimers();
        if (read.Timers.Count != timers.Count) throw new ArgumentException("Admission timer population changed.");
        for (var i = 0; i < timers.Count; i++)
            if (read.Timers[i] != timers[i]) throw new ArgumentException("Admission retained timer state.");
        if (!read.Memory.HasSameBits(network.ClearMemory())) throw new ArgumentException("Admission retained counter or clock memory.");
        if (read.Activations.Count != initial.Count) throw new ArgumentException("Admission activation population changed.");
        for (var i = 0; i < initial.Count; i++)
            if (read.Activations[i] != initial[i]) throw new ArgumentException("Admission retained activation state.");
        if (read.Epoch != epoch || read.Tick.Value != 0 || !read.PhysicalRevision.IsAdmission)
            throw new ArgumentException("GPU admission read does not match the construction transaction.");
        if(read.Captures.Count!=0) throw new ArgumentException("Fresh admission contains interaction state.");
        read.Bodies.ValidateScene(physics, epoch, read.Tick, read.PhysicalRevision);
    }

    private void ValidateAdvancedRead(WorkshopRead source, WorkshopRead read)
    {
        WorkshopMessages.ValidatePresentationOwners(read,Scene);
        IPhysicsSceneDeclaration.ValidateRopeAdvance(source, read, _pendingCuts);
        if (!source.PhysicalRevision.TryAdvance(out var nextPhysicalRevision) || read.PhysicalRevision != nextPhysicalRevision ||
            source.Tick.Value == ulong.MaxValue || read.Epoch != source.Epoch ||
            read.Tick.Value != source.Tick.Value + 1 || read.Bodies.Count != source.Bodies.Count)
            throw new ArgumentException("GPU tick read does not match the active transaction.");
        if (read.Activations.Count != source.Activations.Count || read.Timers.Count != source.Timers.Count || read.ContactWorks.Count != source.ContactWorks.Count ||
            read.Memory.Count != source.Memory.Count)
            throw new ArgumentException("Physical read population changed.");
        for (var i = 0; i < read.Memory.Count; i++)
            if (read.Memory[i].Node != source.Memory[i].Node || read.Memory[i].Kind != source.Memory[i].Kind)
                throw new ArgumentException("Committed counter or clock memory identity changed.");
        read.ContactWorks.ValidateAdvance(source.ContactWorks);
        ValidateEnergyTransactionCounts(source, read);
        read.Electrical.ValidateAdvance(source.Electrical);
        read.EnergyStores.ValidateAdvance(source.EnergyStores);
        ChamberReadValidation.ValidateAdvance(read, source);
        GasReadValidation.ValidateAdvance(read, source);
        CoordinateTravelReadValidation.Advance(read, source);
        ValidateAppliedControls(source, read);
        read.Bodies.ValidateTime(read.Epoch, read.Tick);
        read.Captures.ValidateAdvance(source.Captures);
        ValidateActivationAdvance(source, read);
        ValidateTimerAdvance(source, read);
        for (var i = 0; i < read.Bodies.Count; i++)
        {
            var value = read.Bodies[i]; value.Validate();
            if (value.Body.Id != source.Bodies[i].Body.Id ||
                !F32Bits.Equal(value.LocalCentreOfMass, source.Bodies[i].LocalCentreOfMass))
                throw new ArgumentException("GPU body identity or centre of mass changed.");
        }
    }

    private void ValidateEnergyTransactionCounts(WorkshopRead before, WorkshopRead after)
    {
        var steps = Profile.Substeps;
        var ticks = after.Tick.Value - before.Tick.Value;
        // Per tick: each lane (airflow source or drive slot) pays at most once per substep, each storage route is credited once and
        // each standing draw is paid once.
        var maximumSourceTransactions = ticks * ((ulong)steps * ((uint)Scene.Physics.AirflowSources.Length +
            (uint)Scene.Physics.Prismatics.Length + (uint)Scene.Physics.Revolutes.Length) + (ulong)Scene.Physics.Electrical.Bindings.Length +
            (ulong)Scene.Physics.Electrical.StandingDraws.Length);
        for (var i = 0; i < after.Electrical.Count; i++)
            if (after.Electrical[i].Transactions > maximumSourceTransactions)
                throw new ArgumentException("Source transaction count exceeds installed consumers.");
        for (var i = 0; i < after.EnergyStores.Count; i++)
        {
            var store = after.EnergyStores[i];
            ulong maximum = (1UL + (uint)Scene.Physics.AirflowSources.Length) * steps;
            for (var j = 0; j < after.ContactWorks.Count; j++)
                if (after.ContactWorks[j].Store == store.Id)
                    maximum += after.ContactWorks[j].OccurrenceCount - before.ContactWorks[j].OccurrenceCount;
            for (var j = 0; j < after.FiniteWorkActuators.Count; j++)
            {
                var next = after.FiniteWorkActuators[j]; var prior = before.FiniteWorkActuators[j];
                if (next.OccurrenceCount < prior.OccurrenceCount)
                    throw new ArgumentException("Actuator occurrence count reversed.");
                if (next.Store == store.Id) maximum += next.OccurrenceCount - prior.OccurrenceCount;
            }
            if (store.Transactions > maximum)
                throw new ArgumentException("Store transaction count exceeds installed consumers.");
        }
    }

    private static void ValidateInitialActuatorsAndGuides(PhysicsPresentationRead presentation)
    {
        foreach (var actuator in presentation.Actuators)
        {
            if (actuator.SupplyClosed)
                throw new ArgumentException("Admission supplied an actuator before a physical commit.");
            if (actuator.Motor is { } motor &&
                (motor.Phase != PrismaticDrivePhase.Unpowered || motor.Work != 0 || motor.TickWork != 0))
                throw new ArgumentException("Admission retained powered motor state or work.");
            if (SupplyConsumerRoutes.CoordinateOf(actuator.Drive.Kind) == CuriousContraptions.Abstractions.CoordinateKind.Revolute && actuator.Coordinate != 0)
                throw new ArgumentException("Admission retained revolute travel.");
        }
        foreach (var guide in presentation.Guides)
            if (guide.Travel != 0 || guide.Angle != 0)
                throw new ArgumentException("Admission retained rope guide motion.");
    }

    private static void ValidateInitialPhysicalStores(WorkshopRead read, IPhysicsSceneDeclaration physics)
    {
        if (read.ContactWorks.Count != physics.ContactWorks.Length) throw new ArgumentException("Admission work population changed.");
        for (var i = 0; i < read.ContactWorks.Count; i++)
        {
            var work = physics.ContactWorks[i];
            var expected = new ContactWorkRead(work.Id, work.Owner, 0, work.Store);
            if (read.ContactWorks[i] != expected) throw new ArgumentException("Admission retained spent contact work.");
        }
        WorkshopMessages.ValidateElectricalAndDriveOwners(read, physics);
        for (var i = 0; i < read.Electrical.Count; i++)
        {
            var source = physics.Electrical.Sources[i]; var actual = read.Electrical[i];
            if (actual.Enabled != source.Enabled || actual.Balance != new FiniteEnergyBalance(source.InitialEnergy.Value, 0f) ||
                actual.Debit.Value != 0 || actual.Transactions != 0)
                throw new ArgumentException("Admission retained source work.");
        }
        for (var i = 0; i < read.DriveTargets.Count; i++)
            if (!F32Bits.Equal(read.DriveTargets[i].TargetSpeed, physics.RevoluteDrives[i].TargetSpeed))
                throw new ArgumentException("Admission did not commit the declared drive target.");
    }

    private void ValidateAppliedControls(WorkshopRead source, WorkshopRead read)
    {
        // Every source keeps its committed enable unless a held control drives it; the tick's supply step applies the held value on
        // every committed step (per-tick grants, Multi-Domain §1).
        var expected = TickControlComposition.For(source.Electrical, source.DriveTargets, _runControls.Values).SourceEnable;
        for (var i = 0; i < read.Electrical.Count; i++)
            if (read.Electrical[i].Enabled != expected[i]) throw new ArgumentException("The tick's supply step did not apply the authorised enable state.");
        // Every driven revolute keeps its owner and commits the held target when a control drives it, its previous target otherwise.
        // No electrical phase gates a drive target: it applies on every committed step.
        var targets = TickControlComposition.For(source.Electrical, source.DriveTargets, _runControls.Values).DriveTarget;
        if (read.DriveTargets.Count != targets.Length) throw new ArgumentException("Committed drive population changed.");
        for (var i = 0; i < targets.Length; i++)
            if (read.DriveTargets[i].Joint != source.DriveTargets[i].Joint || read.DriveTargets[i].Owner != source.DriveTargets[i].Owner || !F32Bits.Equal(read.DriveTargets[i].TargetSpeed, targets[i]))
                throw new ArgumentException("Committed drive target differs from the authorised target.");
    }

    private void ValidateActivationAdvance(WorkshopRead source, WorkshopRead read)
    {
        var mutable = MutableActivationNodes();
        for (var i = 0; i < read.Activations.Count; i++)
        {
            var before = source.Activations[i]; var after = read.Activations[i]; after.Validate();
            // Declared levels can change and occurrence sinks clear after consumption; other latched sources are immutable.
            if (after.Node != before.Node || after.Owner != before.Owner ||
                (!mutable.Contains(after.Node) && before.Phase == ActivationPhase.Latched && after != before))
                throw new ArgumentException("Committed activation identity or latch changed.");
        }
    }

    private void ValidateTimerAdvance(WorkshopRead source, WorkshopRead read)
    {
        for (var i = 0; i < read.Timers.Count; i++)
        {
            var before = source.Timers[i]; var after = read.Timers[i]; after.Validate();
            if (!_activationDeclarations.Timers.TryGetValue(before.Node, out var declaration) || before.Node != after.Node)
                throw new ArgumentException("Committed timer identity changed.");
            if (declaration.Completion == CuriousContraptions.Abstractions.Signal.TimerCompletionPolicy.Rearm)
            {
                if (after.Phase == ActivationTimerPhase.Finished ||
                    (before.Phase == ActivationTimerPhase.Counting && before.DueTick > read.Tick.Value && after != before) ||
                    (after.Phase == ActivationTimerPhase.Counting &&
                        (after.DueTick != checked(after.StartedTick + declaration.DurationTicks) || after.DueTick <= read.Tick.Value ||
                         after.StartedTick > read.Tick.Value || after.Input.Time.CeilingTick(Profile.Substeps) != after.StartedTick ||
                         ((before.Phase == ActivationTimerPhase.Ready || before.DueTick <= read.Tick.Value) && after.StartedTick <= source.Tick.Value) ||
                         (before.Phase == ActivationTimerPhase.Counting && before.DueTick <= read.Tick.Value && after.StartedTick < before.DueTick))))
                    throw new ArgumentException("Committed rearming timer changed outside its boundary.");
                continue;
            }
            if (after.Phase < before.Phase ||
                (before.Phase != ActivationTimerPhase.Ready &&
                    (after.StartedTick != before.StartedTick || after.DueTick != before.DueTick || after.Input != before.Input)))
                throw new ArgumentException("Committed timer identity or countdown changed.");
        }
    }


}
