using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Tests;

/// <summary>Native scene transport over the owned harness. Display polling never advances physical or animation time.</summary>
internal sealed class WorkshopIntegrationClient(WorkshopIntegrationHarness harness) : IWorkshopClient
{
    private readonly WorkshopClientCursor _cursor = new(new(101, 206));
    private ulong _delivered;
    private ProjectionEpoch _installedProjection;
    public WorkshopCadenceSettings Settings => harness.Construction.Settings;
    public SimulationEpoch Epoch => harness.Committed.Epoch;
    public IPhysicsSceneDeclaration InstalledPhysics => harness.Simulation.Scene.Physics;
    public AuthorityRevision Revision => harness.Committed.Revision;
    public WorkshopCommandIdentity? Pending => harness.Executor.Pending;
    public WorkshopTransportState TransportState => WorkshopTransportState.Ready;
    public System.Collections.Immutable.ImmutableArray<RunControlRow> RunControls => harness.Simulation.Scene.RunControls;

    public async Task<WorkshopDelivery> Execute(WorkshopCommandKind kind, WorkshopConstruction? construction = null,
        WorkshopCommandIdentity? target = null, WorkshopCadenceSettings? settings = null, WorkshopRunControl? runControl = null, RopeSpanId? cut = null, Action<ICompiledScene>? beforeConstruct = null)
    {
        SynchronizeInstallation();
        var order = _cursor.ReadOrder;
        // Before the command is built, as a Cut from the browser names no revision that the running machine could pass meanwhile.
        if (kind == WorkshopCommandKind.CutRope && harness.CutOnItsWay is { } sending) await sending();
        var command = harness.Command(kind, construction, target, settings, runControl, cut, beforeConstruct);
        var response = await harness.Dispatch(command);
        if (kind == WorkshopCommandKind.CutRope && harness.CutAnswerOnItsWay is { } answering) await answering();
        SynchronizeInstallation();
        var prepared = _cursor.PrepareAcknowledgement(command, response, order, false);
        _cursor.Commit(prepared);
        return new(response, prepared.Applicable);
    }
    public Task<WorkshopDelivery> CancelPending() => Execute(WorkshopCommandKind.Cancel, target: Pending);
    private void SynchronizeInstallation()
    {
        if (harness.InstalledEndpoint is not { } endpoint || endpoint.Projection == _installedProjection) return;
        _cursor.Commit(_cursor.PrepareInstallation(endpoint));
        _installedProjection = endpoint.Projection;
    }

    public bool TryRead(out WorkshopResponse response)
    {
        SynchronizeInstallation();
        response = harness.Latest;
        if (response.Kind != WorkshopResponseKind.Read || response.Publication.Value <= _delivered) return false;
        var prepared = _cursor.PrepareRead(response); _cursor.Commit(prepared);
        _delivered = response.Publication.Value;
        return prepared.Applicable;
    }
    public bool TryPresent(ulong frame, out WorkshopPresentationSample sample)
    {
        var read = harness.Committed;
        var poses = Enumerable.Range(0, read.Bodies.Count).Select(i => read.Bodies[i])
            .Select(body => new PresentedBody(body.Body.Id, body.Body.Cell, body.Body.Local, body.Rotation)).ToArray();
        sample = new(new(poses), new(harness.Time.Nanoseconds),
            new(new(read.Tick.Value * Settings.PhysicalStepsPerCommit)), PresentationQuality.Terminal,
            Captures: read.Captures, Activations: read.Activations, Timers: read.Timers);
        return true;
    }
    public IReadOnlyList<CuriousContraptions.Abstractions.MechanicalLinkGeometry> MechanicalFrames(WorkshopPresentationSample physical)
    {
        harness.Presentation!.Advance(harness.Schedule, new((ulong)harness.Time.Nanoseconds * 480 / 1_000_000_000));
        return harness.Presentation.MechanicalGeometry;
    }
    public void SetDeclaredVisible(GpuBodyId owner, bool visible)
    {
        foreach (var target in WorkshopDeclaredPresentation.Targets(harness.Simulation.Scene))
            if (target.Owner == owner)
            {
                var part = harness.Construction.Instances.Single(instance => instance.Id == owner);
                var binding = DeclaredPhysics.Of(part.PartId).Presentation.Bindings[target.Binding];
                harness.Presentation?.SetVisible(target.Target, WorkshopDeclaredPresentation.Property(binding.Property), visible);
            }
    }
    public bool TryDeclaredFrame(WorkshopPresentationSample physical, GpuBodyId owner,
        out IReadOnlyList<DeclaredPresentationSample> samples)
    {
        samples = harness.Presentation?.Advance(harness.Schedule, new((ulong)harness.Time.Nanoseconds * 480 / 1_000_000_000))
            .Where(sample => sample.Owner == owner).ToArray() ?? [];
        return samples.Count > 0;
    }
    /// <summary>The production first-sample mapping at the harness's installed endpoint, which after a Construct or Reset is that
    /// authored installation (ENGINE-ONE-WAY-INSTALL D8).</summary>
    public IReadOnlyList<DeclaredPresentationSample> FirstCommittedSamples(GpuBodyId owner) =>
        harness.InstalledEndpoint is { } endpoint
            ? WorkshopDeclaredPresentation.CommittedSamples(harness.Simulation.Scene, endpoint.Read).Where(sample => sample.Owner == owner).ToArray()
            : [];
    // The native harness owns no display-paced UI animation worker. These transport observations carry no claimed UI frame.
    public void ControlUi(WorkshopUiTarget target, AnimationControlKind kind, bool visible) { }
    public bool TryUiFrame(WorkshopPresentationSample physical, WorkshopUiTarget target, out AnimationOpacity opacity)
    { opacity = default; return false; }
    public ValueTask DisposeAsync() => harness.DisposeAsync();
}
