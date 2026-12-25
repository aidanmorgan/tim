using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using CuriousContraptions.Presentation;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>Transport boundary; the browser client is the sole production implementation.</summary>
internal interface IWorkshopClient : IAsyncDisposable
{
    WorkshopCadenceSettings Settings { get; }
    IPhysicsSceneDeclaration InstalledPhysics { get; }
    /// <summary>Queue one player control for a Control-fed UI target; it is sent when the single animation lease is free.</summary>
    void ControlUi(WorkshopUiTarget target, AnimationControlKind kind, bool visible);
    /// <summary>The opacity of a declared UI target, or nothing while it is not shown.</summary>
    bool TryUiFrame(WorkshopPresentationSample physical, WorkshopUiTarget target, out AnimationOpacity opacity);
    void SetDeclaredVisible(GpuBodyId owner, bool visible);
    /// <summary>One part's animation channels at the moment that <paramref name="physical"/> draws, valid until the next call.</summary>
    bool TryDeclaredFrame(WorkshopPresentationSample physical, GpuBodyId owner, out IReadOnlyList<DeclaredPresentationSample> samples);
    /// <summary>The owner's first committed samples at the current authored installation (Configure or Reset; ENGINE-ONE-WAY-INSTALL D8).</summary>
    IReadOnlyList<DeclaredPresentationSample> FirstCommittedSamples(GpuBodyId owner);
    /// <summary>The installed mechanical links' geometry at the moment that <paramref name="physical"/> draws. The world takes it when it
    /// places or poses the parts the links join.</summary>
    IReadOnlyList<MechanicalLinkGeometry> MechanicalFrames(WorkshopPresentationSample physical);
    SimulationEpoch Epoch { get; }
    AuthorityRevision Revision { get; }
    WorkshopCommandIdentity? Pending { get; }
    WorkshopTransportState TransportState { get; }
    /// <summary>The installed compiled scene's run-control table; empty before an installation.</summary>
    System.Collections.Immutable.ImmutableArray<RunControlRow> RunControls { get; }
    Task<WorkshopDelivery> Execute(WorkshopCommandKind kind, WorkshopConstruction? construction = null,
        WorkshopCommandIdentity? target = null, WorkshopCadenceSettings? settings = null, WorkshopRunControl? runControl = null, RopeSpanId? cut = null, Action<ICompiledScene>? beforeConstruct = null);
    Task<WorkshopDelivery> CancelPending();
    bool TryRead(out WorkshopResponse response);
    /// <summary>Begins the display frame: the only call that admits one and observes the presentation clock. The world makes it at most
    /// once in each frame, also while an edit waits for its answer, and before any other node draws. The other presentation reads answer
    /// for the last admitted frame, never observe the clock, and may run between frames.</summary>
    bool TryPresent(ulong frame, out WorkshopPresentationSample sample);
}

/// <summary>Native artwork preparation is local to an actual prepared Construct.</summary>
internal static class WorkshopNativePreparation
{
    public static void Validate(WorkshopCommandKind kind, WorkshopConstruction? construction, Action<ICompiledScene>? preparation)
    {
        if (kind == WorkshopCommandKind.Construct && construction is null)
            throw new ArgumentException("A Construct requires authored construction.", nameof(construction));
        if (preparation is not null && kind != WorkshopCommandKind.Construct)
            throw new ArgumentException("Native preparation requires a compiled Construct scene.", nameof(preparation));
    }

    public static void Stage(ICompiledScene? scene, Action<ICompiledScene>? preparation) =>
        preparation?.Invoke(scene ?? throw new ArgumentException("Native preparation requires a compiled Construct scene.", nameof(scene)));
}

/// <summary>The browser clock and worker-message boundary; production delegates to the JavaScript module.</summary>
internal interface IWorkshopBrowserTransport
{
    bool AnimationReady(int client);
    int[] DisplayRate(int client);
    void SendAnimationControl(int client, byte[] bytes);
    MonotonicNanoseconds NativeNow();
    void SendProbe(int client, byte[] probe);
    Task<int> CreateClient(byte[] bootstrap, int[] clockAbi, int captureMode, bool admitDisplay,
        Action clockReply,
        Action physicalRead,
        Action scheduleControl,
        Action animationOutput,
        Action animationBatch,
        Action service, Action observation, Action<string> observationUnavailable, Action<string> retired,
        Action<string> animationRetired);
    byte[] MasterBootstrap(int client);
    void ActivateClient(int client);
    byte[] EventBytes(int client);
    /// <summary>The number of the world's newest tick whose earlier messages were all delivered, or -1.</summary>
    int NewestTick(int client, SimulationEpoch world);
    /// <summary>A copy of one committed tick, or nothing when the ring no longer holds it.</summary>
    byte[]? ReadTick(int client, SimulationEpoch world, SimulationTick tick);
    MonotonicNanoseconds EventTime(int client);
    int Status(int client);
    Task Send(int client, byte[] command, byte[] sequence, Action arrived);
    byte[] Acknowledgement(int client, byte[] sequence);
    void CompleteAcknowledgement(int client, byte[] sequence);
    void DisposeClient(int client);
    byte[] ReadEvents(int client, string epoch);
    int OpenObservationEvents(int client);
    byte[] ReadObservationEvents(int client, int cursor, string epoch);
    void CloseObservationEvents(int client, int cursor);
}
