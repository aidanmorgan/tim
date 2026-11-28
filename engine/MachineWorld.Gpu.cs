using WorkshopPhase = CuriousContraptions.Gpu.WorkshopSimulationPhase;
using Godot;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace CuriousContraptions;

/// <summary>Current admitted game path. Scene nodes are render/input adapters; the worker owns physics.</summary>
public partial class MachineWorld
{
    public IWorkshopDiagnostics Diagnostics { get; init; } = null!;
    private readonly WorkshopPhysicalPresentation _physicalPresentation = new();
    private IWorkshopClient? _workshopClient;
    private bool _workshopPending;
    private bool _workshopRemoved;
    private ulong _workshopOperation;
    private ulong _workshopWriteFrame;
    private uint _workshopPositionWrites;
    private WorkshopPresentationSample _workshopPresentation;
    public WorkshopPhase WorkshopPhase { get; private set; } = WorkshopPhase.Uninitialized;
    public WorkshopConstruction Construction { get; private set; } = new(new(1), WorkshopCadenceSettings.Default(), WorkshopInstances.Empty);
    public WorkshopRead WorkshopRead { get; private set; }
    public string? WorkshopFault { get; private set; }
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
        WorkshopGoalEvaluator.Evaluate(Construction.Puzzle.Goal, WorkshopRead, _workshopClient.Epoch, Construction.Instances.Identities);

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
            _workshopClient.TryUiFrame(Engine.GetProcessFrames(), _workshopPresentation, target, out opacity);
    }
    public System.Collections.Generic.IReadOnlyList<CuriousContraptions.Abstractions.MechanicalLinkGeometry> MechanicalFrames() =>
        _workshopClient is not null && !TransportRetired
            ? _workshopClient.MechanicalFrames(Engine.GetProcessFrames(), _workshopPresentation) : [];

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
        if (Construction.Revision.Value == ulong.MaxValue)
            return new(new(WorkshopCommandOutcome.Rejected, WorkshopRejection.IdentityExhausted), false);
        var next = proposed with { Revision = new(Construction.Revision.Value + 1), Settings = Construction.Settings };
        next.Validate(Core.Supply, Bundle);
        var delivery = await ExecuteWorkshop(WorkshopCommandKind.Construct, next);
        var response = delivery.Response;
        return new(response.Result, delivery.Applicable);
    }

    public async Task<WorkshopCompletion> AcknowledgeConstructionSave()
    {
        var delivery = await ExecuteWorkshop(WorkshopCommandKind.Save);
        return new(delivery.Response.Result, delivery.Applicable);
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
        if (delivery.Applicable && response.Result.Outcome == WorkshopCommandOutcome.Applied) RestoreConstructionPresentation();
        return new(response.Result, delivery.Applicable);
    }

    private async Task<WorkshopDelivery> ExecuteWorkshop(WorkshopCommandKind kind, WorkshopConstruction? next = null, WorkshopRunControl? runControl = null, RopeSpanId? cut = null)
    {
        var client = _workshopClient ?? throw new InvalidOperationException("GPU worker is not ready.");
        if (_workshopPending) throw new InvalidOperationException("A Workshop command is pending.");
        _workshopPending = true;
        var operation = ++_workshopOperation;
        var previous = WorkshopPhase;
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
            var delivery = await client.Execute(kind, next, runControl: runControl, cut: cut);
            var response = delivery.Response;
            if (_workshopRemoved || operation != _workshopOperation) return new(response, false);
            if (!delivery.Applicable) return new(response, false);
            if (response.Result.Outcome == WorkshopCommandOutcome.Applied)
                ValidateWorkshopRead(response.Read, next ?? Construction);
            WorkshopPhase = response.Phase;
            if (response.Result.Outcome == WorkshopCommandOutcome.Applied)
            {
                if (next is { } admitted) Construction = admitted;
                Construction = Construction with { Settings = client.Settings };
                if (next.HasValue) RestoreConstructionPresentation();
                WorkshopFault = null;
                ApplyWorkshopRead(response.Read);
            }
            else if (response.Phase == WorkshopPhase.Faulted) Running = false;
            else if (response.Result.Outcome == WorkshopCommandOutcome.Rejected) WorkshopPhase = previous;
            return delivery;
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
        finally { if (operation == _workshopOperation) _workshopPending = false; }
    }

    /// <summary>The presentation telemetry's body: the lowest-identity payload, or no body (zero) while there is none.</summary>
    internal static GpuBodyId TelemetryBody(WorkshopInstances instances) =>
        instances.Where(instance => DeclaredPhysics.IsPayload(instance.PartId)).Select(instance => instance.Id)
            .OrderBy(id => id.Value).FirstOrDefault();

    private void PresentWorkshopRead()
    {
        if (_workshopClient is null || _workshopRemoved ||
            (_workshopPending && WorkshopPhase == WorkshopPhase.Admitting)) return;
        try
        {
            if (_workshopClient.TryRead(out var response))
            {
                if (response.Read.Epoch != _workshopClient.Epoch || response.Read.Epoch.Value < WorkshopRead.Epoch.Value ||
                    (response.Read.Epoch == WorkshopRead.Epoch && (response.Read.Tick.Value < WorkshopRead.Tick.Value ||
                        response.Read.PhysicalRevision.Value < WorkshopRead.PhysicalRevision.Value)))
                    throw new ArgumentException("Presentation read regressed its admitted generation.");
                ValidateWorkshopRead(response.Read, Construction);
                WorkshopPhase = response.Phase;
                ApplyWorkshopRead(response.Read);
            }
            foreach (var part in _parts) _workshopClient.SetDeclaredVisible(part.AuthoredId, part.IsVisibleInTree());
            var selected = _workshopClient.TryPresent(Engine.GetProcessFrames(), out var presentation);
            if (selected)
            {
                var writes = _physicalPresentation.Apply(_parts, GlobalTransform, presentation.Bodies);
                _workshopPresentation = presentation;
                DisplaySimulationTime = presentation.SimulationTime.Time;
                var writeFrame = Engine.GetProcessFrames();
                if (writeFrame != _workshopWriteFrame) { _workshopWriteFrame = writeFrame; _workshopPositionWrites = 0; }
                _workshopPositionWrites = checked(_workshopPositionWrites + writes);
            }
            var frame = Engine.GetProcessFrames();
            foreach (var part in _parts)
                if (_workshopClient.TryDeclaredFrame(frame, _workshopPresentation, part.AuthoredId, out var declared))
                    foreach (var property in declared) part.ApplyDeclaredProperty(property.Binding, property.Value);
            // Telemetry follows the lowest-identity payload; zero only while the construction has no payload.
            var tracked = TelemetryBody(Construction.Instances);
            var followed = _parts.FirstOrDefault(part => part.AuthoredId == tracked);
            var position = followed?.Position ?? Vector3.Zero;
            var rotation = followed?.Quaternion ?? Quaternion.Identity;
            _workshopClient.RecordPresentation(presentation, selected, new(frame,
                frame == _workshopWriteFrame ? _workshopPositionWrites : 0u, checked((uint)_parts.Count), DisplaySimulationTime,
                position.X, position.Y, position.Z, rotation.X, rotation.Y, rotation.Z, rotation.W));
        }
        catch (Exception error)
        {
            WorkshopPhase = WorkshopPhase.Faulted; WorkshopFault = error.Message; Running = false;
            // A retired transport already reported its fault; the presentation stopping with it is not a second one.
            if (TransportRetired) Diagnostics.AfterRetirement(FaultSite.Presentation, error);
            else Diagnostics.Fault(FaultSite.Presentation, error);
        }
    }

    private void ApplyWorkshopRead(WorkshopRead read)
    {
        ValidateWorkshopRead(read, Construction);
        WorkshopRead = read;
        Ticks = checked((int)read.Tick.Value);
        Running = WorkshopPhase == WorkshopPhase.Running;
    }

    private void ValidateWorkshopRead(WorkshopRead read, WorkshopConstruction construction)
    {
        if (read.Epoch != _workshopClient!.Epoch || read.Revision != _workshopClient.Revision ||
            read.Tick.Value > construction.Settings.RunTickLimit)
            throw new ArgumentException("Read does not own the admitted construction.");
        var scene = WorkshopPhysicsCompiler.Compile(Core, Bundle, construction, new(1, 1));
        Core.Presentation.ValidateBodies(read.Bodies, scene, read.Epoch, read.Tick, read.PhysicalRevision);
    }

    public void RestoreConstructionPresentation()
    {
        foreach (var part in _parts.ToArray())
            if (!Construction.Instances.Any(instance => instance.Id == part.AuthoredId && instance.PartId == part.Definition.PartId))
            { _parts.Remove(part); _bodies.Remove(part); RemoveChild(part); part.Free(); }
        foreach (var instance in Construction.Instances)
        {
            var part = _parts.FirstOrDefault(candidate => candidate.AuthoredId == instance.Id);
            if (part is null)
            {
                part = Registry.Create(instance.PartId); part.AuthoredId = instance.Id;
                part.EnsureConstructed(); AddChild(part); _parts.Add(part); _bodies.Add(part);
            }
            if (part.Definition.PartId != instance.PartId) throw new ArgumentException("Authored identity changed part kind.");
            var parameters = DeclaredPhysics.Parameters(instance);
            part.ApplyPresentationParameters(parameters);
            // Every declared child presents its own compiled identity and starting compression.
            var sliders = DeclaredPhysics.Of(instance.PartId).Mechanical?.Sliders ?? [];
            for (var index = 0; index < sliders.Count; index++)
                part.InstallSliderPresentation(new(index + 1), Construction.Instances.Identities[instance.Id].Sliders[index].Body,
                    sliders[index].Compression.Evaluate(parameters), Construction.Instances.Identities);
            var hinges = DeclaredPhysics.Of(instance.PartId).Mechanical?.Hinges ?? [];
            for (var index = 0; index < hinges.Count; index++)
                part.InstallHingePresentation(new(index + 1 + sliders.Count), Construction.Instances.Identities[instance.Id].Hinges[index].Body,
                    hinges[index].InitialAngle.Evaluate(parameters), Construction.Instances.Identities);
            part.Locked = instance.Locked;
            part.Position = RenderPosition(instance.Cell, instance.Local);
            var q = instance.Rotation;
            part.Quaternion = new((float)q.X, (float)q.Y, (float)q.Z, (float)q.W);
            part.ResetPhysicalVisuals();
        }
    }

    private static Vector3 RenderPosition(CellOrigin cell, LocalPosition local) =>
        new((cell.X + (float)local.X) / 16, (cell.Y + (float)local.Y) / 16, (cell.Z + (float)local.Z) / 16);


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
