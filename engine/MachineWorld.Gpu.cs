using WorkshopPhase = CuriousContraptions.Gpu.WorkshopSimulationPhase;
using Godot;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace CuriousContraptions;

/// <summary>Current admitted game path. Scene nodes are render/input adapters; the worker owns physics.</summary>
public partial class MachineWorld
{
    public IWorkshopDiagnostics Diagnostics { get; init; } = null!;
    private readonly WorkshopPhysicalPresentation _physicalPresentation = new();
    private IWorkshopClient? _workshopClient;
    private IPhysicsSceneDeclaration _installedPhysics = null!;
    private bool _workshopPending;
    private bool _workshopRemoved;
    private ulong _workshopOperation;
    private ulong _workshopWriteFrame;
    private uint _workshopPositionWrites;
    private WorkshopPresentationSample _workshopPresentation;
    /// <summary>The newest sample presented while an edit waited for its answer: its parts are installed only with the answer.</summary>
    private WorkshopPresentationSample? _editPresentation;
    public WorkshopPhase WorkshopPhase { get; private set; } = WorkshopPhase.Uninitialized;
    public WorkshopConstruction Construction { get; private set; } = new(new(1), WorkshopCadenceSettings.Default(), WorkshopInstances.Empty);
    public WorkshopRead WorkshopRead { get; private set; }
    public string? WorkshopFault { get; private set; }
    internal WorkshopRejection AuthorityFault { get; private set; }
    public bool HasPendingCommand => _workshopClient?.Pending is not null;
    public WorkshopTransportState TransportState => _workshopClient?.TransportState ?? WorkshopTransportState.Ready;
    public async Task<WorkshopCompletion> CancelPendingWorkshop()
    {
        var client = _workshopClient ?? throw new InvalidOperationException("Worker is unavailable.");
        var delivery = await client.CancelPending();
        var response = delivery.Response;
        if (_workshopRemoved || !delivery.Applicable) return new(response.Result, false);
        if (response.Result.Outcome == WorkshopCommandOutcome.Applied)
        {
            WorkshopPhase = response.Phase;
            Running = response.Phase == WorkshopPhase.Running;
            WorkshopFault = "Pending candidate cancelled. Its original result remains tracked; Reset after completion or reload if recovery is blocked.";
        }
        return new(response.Result, delivery.Applicable);
    }
    public WorkshopGoalPhase GoalPhase => _workshopClient is null ? WorkshopGoalPhase.NotApplicable :
        WorkshopGoalEvaluator.Evaluate(Construction.Puzzle.Goal, WorkshopRead, _workshopClient.Epoch, Construction.Instances.Identities, _installedPhysics);

    // A retired worker session (Indeterminate or RecoveryBlocked) is already an explicit, player-visible fault: its
    // failure overlay and Workshop state are shown and the presentation path stops (PresentWorkshopRead). UI animation
    // bindings stop with it rather than throwing from every frame into the engine loop.
    private bool TransportRetired => TransportState is WorkshopTransportState.Indeterminate or WorkshopTransportState.RecoveryBlocked;
    public void ControlUi(WorkshopUiTarget target, AnimationControlKind kind, bool visible)
    {
        if (!TransportRetired) _workshopClient?.ControlUi(target, kind, visible);
    }
    public bool TryUiFrame(WorkshopUiTarget target, out AnimationOpacity opacity)
    {
        opacity = default;
        return _workshopClient is not null && !TransportRetired &&
            _workshopClient.TryUiFrame(_workshopPresentation, target, out opacity);
    }
    /// <summary>The belts to draw. They change only with the parts they join: when an authored installation places the parts, and with each
    /// pose sample applied to them.</summary>
    public System.Collections.Generic.IReadOnlyList<CuriousContraptions.Abstractions.MechanicalLinkGeometry> MechanicalFrames { get; private set; } = [];

    public Task InitializeWorkshop() => InitializeWorkshop(async () => await BrowserWorkshopClient.Create(Core, Bundle));

    internal async Task InitializeWorkshop(Func<Task<IWorkshopClient>> createClient)
    {
        if (WorkshopPhase != WorkshopPhase.Uninitialized) throw new InvalidOperationException("Workshop already initialized.");
        WorkshopPhase = WorkshopPhase.Initializing;
        try
        {
            var client = await createClient();
            if (_workshopRemoved) { await client.DisposeAsync(); return; }
            _workshopClient = client;
            Construction = Construction with { Settings = client.Settings };
            _installedPhysics = client.InstalledPhysics;
            WorkshopRead = new(client.Epoch, new(0), new(0), default);
            WorkshopPhase = WorkshopPhase.Building;
        }
        catch (Exception error)
        {
            if (!_workshopRemoved) { WorkshopPhase = WorkshopPhase.Faulted; WorkshopFault = error.Message; }
            throw;
        }
    }

    public InstanceParameterCollection CaptureParameters(PartId part, GpuBodyId owner, Vector3? dimensions)
    {
        if (!Registry.Definitions.ContainsKey(part))
            throw new WorkshopEditRejectedException(WorkshopEditRejection.UnsupportedPart, $"Unsupported instance part id '{part}'.");
        var current = Construction.Instances.FirstOrDefault(instance => instance.Id == owner) is WorkshopGenericInstance generic
            ? generic.Parameters : InstanceParameterCollection.Defaults(part);
        if (dimensions is not { } size) return current;
        var values = current.ToDictionary(pair => pair.Key, pair => pair.Value);
        if (DeclaredPhysics.Of(part).Presentation.Sizing is { } sizing)
            foreach (var binding in sizing.Parameters)
                values[new(binding.Parameter)] = binding.Axis switch
                {
                    CuriousContraptions.Abstractions.PresentationAxes.X => size.X,
                    CuriousContraptions.Abstractions.PresentationAxes.Y => size.Y,
                    CuriousContraptions.Abstractions.PresentationAxes.Z => size.Z,
                    _ => throw new ArgumentException("Invalid declared resize axis.")
                };
        var result = new InstanceParameterCollection(values);
        result.Validate(part);
        return result;
    }

    public IWorkshopInstance CaptureInstance(PartId id, GpuBodyId bodyId, Vector3 position, Quaternion rotation, Vector3? dimensions = null)
    {
        var q = rotation.Normalized();
        return WorkshopInput.Generic(Bundle, id, bodyId, position.X, position.Y, position.Z, q.X, q.Y, q.Z, q.W,
            CaptureParameters(id, bodyId, dimensions));
    }

    public async Task<WorkshopCompletion> ReplaceConstruction(WorkshopConstruction proposed)
    {
        if (_workshopPending || WorkshopPhase != WorkshopPhase.Building)
            return new(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Busy), false);
        if (ConstructionRevisionRefusal(Construction.Revision, _workshopRemoved) is { } refusal) return refusal;
        // The session keeps its cadence; the level brings its own Run length.
        var next = proposed with
        {
            Revision = new(Construction.Revision.Value + 1),
            Settings = Construction.Settings with { RunLength = proposed.Settings.RunLength },
        };
        next.Validate(Core.Supply, Bundle);
        try
        {
            var delivery = await ExecuteWorkshop(WorkshopCommandKind.Construct, next);
            return new(delivery.Response.Result, delivery.Applicable);
        }
        catch (WorkshopConstructionPreparationRefusal)
        {
            return new(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.InvalidConstruction), !_workshopRemoved);
        }
    }

    internal static WorkshopCompletion? ConstructionRevisionRefusal(ConstructionRevision revision, bool retired) =>
        revision.Value == ulong.MaxValue
            ? new(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.IdentityExhausted), !retired)
            : null;

    public async Task<WorkshopCompletion> AcknowledgeConstructionSave()
    {
        var delivery = await ExecuteWorkshop(WorkshopCommandKind.Save);
        return new(delivery.Response.Result, delivery.Applicable);
    }

    /// <summary>The installed span that a rope connection laid, and whether the span runs from the connection's source: the one between
    /// the bodies and body-local anchors its two sockets name. A socket may lie on any body of its part and two parts may share several
    /// ropes, so neither a part nor a pair of bodies names a rope.</summary>
    public (RopeSpanId Span, bool FromSource) RopeOf(WorkshopConnection connection)
    {
        var source = RopeAnchor(connection.Source, connection.Output);
        var target = RopeAnchor(connection.Target, connection.Input);
        foreach (var span in _installedPhysics.TensileSpans)
        {
            var (a, b) = ((span.BodyA, span.LocalA), (span.BodyB, span.LocalB));
            if (a == source && b == target) return (span.Id, true);
            if (a == target && b == source) return (span.Id, false);
        }
        throw new InvalidOperationException("The installed scene has no span for this rope connection.");
    }

    private (GpuBodyId Body, System.Numerics.Vector3 Local) RopeAnchor(GpuBodyId owner, CuriousContraptions.Abstractions.PortId socket)
    {
        var instance = (WorkshopGenericInstance)Construction.Instances.Single(part => part.Id == owner);
        var body = Registry.Ports.Of(instance.PartId).ToArray().Single(port => port.Id == socket).Body;
        return (Construction.Instances.Identities.Body(owner, body), Registry.Ports.LocalPosition(instance, socket));
    }

    public async Task<WorkshopCompletion> CutRope(RopeSpanId span)
    {
        var delivery = await ExecuteWorkshop(WorkshopCommandKind.CutRope, cut: span);
        return new(delivery.Response.Result, delivery.Applicable);
    }

    /// <summary>The installed compiled scene's run-control table; empty before an installation.</summary>
    public System.Collections.Immutable.ImmutableArray<RunControlRow> RunControls => _workshopClient?.RunControls ?? [];

    public async Task<WorkshopCompletion> ConfigureRunControl(WorkshopRunControl control)
    {
        var delivery = await ExecuteWorkshop(WorkshopCommandKind.ConfigureRunControl, runControl: control);
        return new(delivery.Response.Result, delivery.Applicable);
    }

    public async Task<WorkshopCompletion> PlaybackWorkshop(WorkshopCommandKind kind)
    {
        if (kind is not (WorkshopCommandKind.Pause or WorkshopCommandKind.Resume or WorkshopCommandKind.Step))
            throw new ArgumentException("Unsupported playback command.");
        var delivery = await ExecuteWorkshop(kind);
        return new(delivery.Response.Result, delivery.Applicable);
    }
    public async Task<WorkshopCompletion> RunWorkshop()
    {
        var delivery = await ExecuteWorkshop(WorkshopCommandKind.Run);
        return new(delivery.Response.Result, delivery.Applicable);
    }
    public async Task<WorkshopCompletion> ResetWorkshop()
    {
        var delivery = await ExecuteWorkshop(WorkshopCommandKind.Reset);
        var response = delivery.Response;
        if (delivery.Applicable && response.Result.Outcome == WorkshopCommandOutcome.Applied)
        {
            RestoreConstructionPresentation();
            ApplyFirstCommittedSamples();
        }
        return new(response.Result, delivery.Applicable);
    }

    private async Task<WorkshopDelivery> ExecuteWorkshop(WorkshopCommandKind kind, WorkshopConstruction? next = null, WorkshopRunControl? runControl = null, RopeSpanId? cut = null)
    {
        var client = _workshopClient ?? throw new InvalidOperationException("GPU worker is not ready.");
        if (_workshopPending) throw new InvalidOperationException("A Workshop command is pending.");
        _workshopPending = true;
        var operation = ++_workshopOperation;
        var previous = WorkshopPhase;
        var preparation = next is { } proposed ? new ConstructionPreparation(this, proposed) : null;

        WorkshopPhase = kind switch
        {
            WorkshopCommandKind.Construct => WorkshopPhase.Admitting,
            WorkshopCommandKind.Run => WorkshopPhase.Starting,
            WorkshopCommandKind.Reset => WorkshopPhase.Resetting,
            WorkshopCommandKind.Pause or WorkshopCommandKind.Resume or WorkshopCommandKind.Step or WorkshopCommandKind.Save or WorkshopCommandKind.ConfigureRunControl or WorkshopCommandKind.CutRope => previous,
            _ => throw new ArgumentException("Unsupported scene command.")
        };
        try
        {
            var delivery = await client.Execute(kind, next, runControl: runControl, cut: cut,
                beforeConstruct: preparation is null ? null : preparation.Stage);
            var response = delivery.Response;
            if (_workshopRemoved || operation != _workshopOperation) return new(response, false);
            if (!delivery.Applicable) return new(response, false);
            if (response.Result.Outcome == WorkshopCommandOutcome.Applied)
                ApplyAcceptedWorkshop(response, preparation, client.Settings);
            else ApplyWorkshopRefusal(kind, previous, response);
            return delivery;
        }
        // A declared edit refusal from compiling the candidate (an initial overlap, for example) sent nothing and changed nothing: the
        // Workshop keeps its phase and the caller shows the refusal (WorkshopUiFailure.IsRejection).
        catch (Exception refused) when (refused is WorkshopConstructionPreparationRefusal or WorkshopEditRejectedException)
        {
            if (!_workshopRemoved) WorkshopPhase = previous;
            throw;
        }
        catch (Exception error)
        {
            if (!_workshopRemoved)
            {
                WorkshopPhase = WorkshopPhase.Faulted;
                WorkshopFault = error.Message;
                Running = false;
            }
            throw;
        }
        finally
        {
            preparation?.DisposeDetached();
            if (operation == _workshopOperation) _workshopPending = false;
        }
    }

    private void ApplyAcceptedWorkshop(WorkshopResponse response, ConstructionPreparation? preparation, WorkshopCadenceSettings settings)
    {
        var physics = preparation?.Physics ?? _installedPhysics;
        ValidateWorkshopRead(response.Read, preparation?.Source ?? Construction, physics);
        WorkshopPhase = response.Phase;
        if (preparation is not null)
        {
            InstallConstructionPresentation(preparation);
            _installedPhysics = physics;
            Construction = preparation.Source;
            ApplyFirstCommittedSamples();
        }
        Construction = Construction with { Settings = settings };
        WorkshopFault = null;
        AuthorityFault = WorkshopRejection.None;
        ApplyWorkshopRead(response.Read);
    }

    private void ApplyWorkshopRefusal(WorkshopCommandKind kind, WorkshopPhase previous, WorkshopResponse response)
    {
        var order = WorkshopAcknowledgementOrder.ForReceipt(kind, response, previous);
        if (order.EntersFault) EnterAuthorityFault(response.Result.Reason);
        else if (WorkshopPhase != WorkshopPhase.Faulted)
            WorkshopPhase = response.Result.Outcome == WorkshopCommandOutcome.Rejected ? previous : response.Phase;
    }

    private void EnterAuthorityFault(WorkshopRejection reason)
    {
        WorkshopPhase = WorkshopPhase.Faulted;
        Running = false;
        AuthorityFault = reason;
        var recovery = reason == WorkshopRejection.IdentityExhausted ? "Reload to continue." : "Reset to retry.";
        WorkshopFault = $"The GPU simulation stopped: {reason}. {recovery}";
    }

    /// <summary>The presentation telemetry's body: the puzzle's declared interaction body when it names one (Sensors §3, Capture
    /// Target Selection); otherwise the lowest-identity body that a compiled residence sensor or planar guide admits; no body (zero)
    /// while there is none. A class no selector names gives a body no part in it, and collision geometry never decides it.</summary>
    internal static GpuBodyId TelemetryBody(WorkshopPuzzle puzzle, IPhysicsSceneDeclaration physics)
    {
        ArgumentNullException.ThrowIfNull(physics);
        if (puzzle.InteractionTarget != default) return puzzle.InteractionTarget;
        var tracked = default(GpuBodyId);
        foreach (var body in physics.Bodies)
            if ((tracked == default || body.Id.Value < tracked.Value) && SelectedByCapture(physics, body)) tracked = body.Id;
        return tracked;
    }

    private static bool SelectedByCapture(IPhysicsSceneDeclaration physics, in RigidBodyDeclaration body)
    {
        if (body.Motion != RigidMotionKind.Dynamic) return false;
        foreach (var sensor in physics.Sensors)
            if (sensor.Targets.Contains(body.Id, body.Classes)) return true;
        foreach (var guide in physics.Guides)
            if (guide.Targets.Contains(body.Id, body.Classes)) return true;
        return false;
    }

    private void PresentWorkshopRead()
    {
        if (_workshopClient is null || _workshopRemoved) return;
        var editing = _workshopPending && WorkshopPhase == WorkshopPhase.Admitting;
        // The edit reports the retirement of its own transport.
        if (editing && TransportRetired) return;
        try
        {
            // An edit's wait holds the read, the poses and the belts with them, not the display frame: the hint still fades.
            if (editing)
            {
                if (_workshopClient.TryPresent(Engine.GetProcessFrames(), out var early)) _editPresentation = early;
                return;
            }
            if (_workshopClient.TryRead(out var response))
            {
                if (response.Read.Epoch != _workshopClient.Epoch || response.Read.Epoch.Value < WorkshopRead.Epoch.Value ||
                    (response.Read.Epoch == WorkshopRead.Epoch && (response.Read.Tick.Value < WorkshopRead.Tick.Value ||
                        response.Read.PhysicalRevision.Value < WorkshopRead.PhysicalRevision.Value)))
                    throw new ArgumentException("Presentation read regressed its admitted generation.");
                ApplyPublishedWorkshopRead(response);
            }
            foreach (var part in _parts) _workshopClient.SetDeclaredVisible(part.AuthoredId, part.IsVisibleInTree());
            var selected = _workshopClient.TryPresent(Engine.GetProcessFrames(), out var presentation);
            if (!selected && _editPresentation is { } held && held.Evidence.WorldEpoch == _workshopClient.Epoch)
                (selected, presentation) = (true, held);
            _editPresentation = null;
            if (selected)
            {
                var writes = _physicalPresentation.Apply(_parts, GlobalTransform, presentation.Bodies);
                _workshopPresentation = presentation;
                DisplaySimulationTime = presentation.SimulationTime.Time;
                MechanicalFrames = _workshopClient.MechanicalFrames(presentation);
                var writeFrame = Engine.GetProcessFrames();
                if (writeFrame != _workshopWriteFrame) { _workshopWriteFrame = writeFrame; _workshopPositionWrites = 0; }
                _workshopPositionWrites = checked(_workshopPositionWrites + writes);
            }
            var frame = Engine.GetProcessFrames();
            foreach (var part in _parts)
                if (_workshopClient.TryDeclaredFrame(_workshopPresentation, part.AuthoredId, out var declared))
                    foreach (var property in declared) part.ApplyDeclaredProperty(property.Binding, property.Value);
            RecordTelemetry(_workshopClient, presentation, selected, frame);
        }
        catch (Exception error)
        {
            WorkshopPhase = WorkshopPhase.Faulted; WorkshopFault = error.Message; Running = false;
            // A retired transport already reported its fault; the presentation stopping with it is not a second one.
            if (TransportRetired) Diagnostics.AfterRetirement(FaultSite.Presentation, error);
            else Diagnostics.Fault(FaultSite.Presentation, error);
        }
    }

    /// <summary>Telemetry follows the puzzle's interaction body, else the lowest-identity body a capture selector admits.</summary>
    private void RecordTelemetry(IWorkshopClient client, WorkshopPresentationSample presentation, bool selected, ulong frame)
    {
        var tracked = TelemetryBody(Construction.Puzzle, _installedPhysics);
        var followed = _parts.FirstOrDefault(part => part.AuthoredId == tracked);
        var position = followed?.Position ?? Vector3.Zero;
        var rotation = followed?.Quaternion ?? Quaternion.Identity;
        client.RecordPresentation(presentation, selected, new(frame,
            frame == _workshopWriteFrame ? _workshopPositionWrites : 0u, checked((uint)_parts.Count), DisplaySimulationTime,
            position.X, position.Y, position.Z, rotation.X, rotation.Y, rotation.Z, rotation.W));
    }

    private void ApplyPublishedWorkshopRead(WorkshopResponse response)
    {
        ValidateWorkshopRead(response.Read, Construction, _installedPhysics);
        if (response.Kind == WorkshopResponseKind.Read &&
            !WorkshopCommandResultRules.ClassifyPhysicalPublication(response.Result, response.Phase) &&
            response.Phase == WorkshopPhase.Faulted)
            EnterAuthorityFault(response.Result.Reason);
        else WorkshopPhase = response.Phase;
        ApplyWorkshopRead(response.Read);
    }

    private void ApplyWorkshopRead(WorkshopRead read)
    {
        WorkshopRead = read;
        Ticks = checked((int)read.Tick.Value);
        Running = WorkshopPhase == WorkshopPhase.Running;
    }

    private void ValidateWorkshopRead(WorkshopRead read, WorkshopConstruction construction, IPhysicsSceneDeclaration physics)
    {
        if (read.Epoch != _workshopClient!.Epoch || read.Revision != _workshopClient.Revision ||
            read.Tick.Value > construction.Settings.RunTickLimit)
            throw new ArgumentException("Read does not own the admitted construction.");
        Core.Presentation.ValidateBodies(read.Bodies, physics, read.Epoch, read.Tick, read.PhysicalRevision);
    }

    private sealed class NativeConstructionRefusal(ArgumentException cause)
        : WorkshopConstructionPreparationRefusal(cause.Message, cause);
    private sealed record PreparedPart(MachinePart Part, bool Locked, Action Install);

    private sealed class ConstructionPreparation(MachineWorld world, WorkshopConstruction source)
    {
        private IPhysicsSceneDeclaration? _physics;
        private readonly HashSet<MachinePart> _detached = [];
        public WorkshopConstruction Source => source;
        public IPhysicsSceneDeclaration Physics => _physics ??
            throw new InvalidOperationException("The applied construction has no prepared native presentation.");
        public List<PreparedPart> Parts { get; private set; } = [];

        public void Stage(ICompiledScene scene)
        {
            Parts = world.PrepareConstructionPresentation(source, scene.Physics, _detached);
            _physics = scene.Physics;
        }

        public bool OwnsDetached(MachinePart part) => _detached.Contains(part);

        public void TransferAttached(MachinePart part)
        {
            if (part.GetParent() != world) throw new InvalidOperationException("Prepared native part did not attach to the Workshop.");
            _detached.Remove(part);
        }

        public void DisposeDetached()
        {
            foreach (var part in _detached) part.Free();
            _detached.Clear();
        }
    }

    private List<PreparedPart> PrepareConstructionPresentation(WorkshopConstruction construction,
        IPhysicsSceneDeclaration scene, HashSet<MachinePart> detached)
    {
        var proposed = new List<PreparedPart>(construction.Instances.Count);
        try
        {
            var compiled = WorkshopPhysicalPresentation.IndexInitialBodies(scene);
            var worldFrame = WorkshopPhysicalPresentation.ProspectiveFrame(this, null);
            foreach (var instance in construction.Instances)
            {
                var part = _parts.FirstOrDefault(candidate => candidate.AuthoredId == instance.Id && candidate.PartId == instance.PartId);
                if (part is null)
                {
                    part = Registry.Create(instance.PartId);
                    detached.Add(part);
                    part.AuthoredId = instance.Id;
                }
                var install = part.StageInstalledPresentation(instance, construction.Instances.Identities, compiled, worldFrame);
                proposed.Add(new(part, instance.Locked, install));
            }
            return proposed;
        }
        catch (ArgumentException refusal)
        {
            throw new NativeConstructionRefusal(refusal);
        }
    }

    private void InstallConstructionPresentation(ConstructionPreparation preparation)
    {
        foreach (var part in _parts.ToArray())
        {
            if (preparation.Parts.Exists(candidate => candidate.Part == part)) continue;
            _parts.Remove(part);
            _bodies.Remove(part);
            RemoveChild(part);
            part.Free();
        }

        foreach (var candidate in preparation.Parts)
        {
            var part = candidate.Part;
            candidate.Install();
            part.Locked = candidate.Locked;
            if (!preparation.OwnsDetached(part)) continue;
            AddChild(part);
            preparation.TransferAttached(part);
            _parts.Add(part);
            _bodies.Add(part);
        }
    }

    public void RestoreConstructionPresentation()
    {
        foreach (var part in _parts) part.ResetPhysicalVisuals();
    }

    /// <summary>An authored installation (Construct or Reset) draws every installed part's first committed samples and its belts in the
    /// continuation that installs it, before the next drawn frame, so no part shows the zero-input projection
    /// (ENGINE-ONE-WAY-INSTALL D8).</summary>
    private void ApplyFirstCommittedSamples()
    {
        var client = _workshopClient ?? throw new InvalidOperationException("GPU worker is not ready.");
        foreach (var part in _parts)
            foreach (var sample in client.FirstCommittedSamples(part.AuthoredId))
                part.ApplyDeclaredProperty(sample.Binding, sample.Value);
        MechanicalFrames = client.MechanicalFrames(_workshopPresentation);
    }


    private async Task DisposeWorkshop()
    {
        _workshopRemoved = true;
        _workshopOperation++;
        WorkshopPhase = WorkshopPhase.Disposed;
        if (_workshopClient is { } client)
        {
            _workshopClient = null;
            try { await client.DisposeAsync(); }
            catch (Exception error)
            {
                // Disposing a retired transport reports its indeterminate operations: the fault the transport already reported.
                if (error is WorkshopTransportException { State: WorkshopTransportState.Indeterminate or WorkshopTransportState.RecoveryBlocked })
                    Diagnostics.AfterRetirement(FaultSite.Disposal, error);
                else Diagnostics.Fault(FaultSite.Disposal, error);
            }
        }
    }
}
