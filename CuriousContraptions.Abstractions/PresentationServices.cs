using System;
using System.Collections.Generic;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Gpu;

public readonly record struct AnimationControlApplication(float Value, bool Started);
public readonly record struct DeclaredPresentationSample(
    AnimationTargetId Target, GpuBodyId Owner, int Binding, AnimationValue Value);

public interface IAnimationControlDeferral
{
    IWorkshopDiagnostics Diagnostics { get; }
    ulong Deferrals { get; }
    void Hold(byte[] control, AnimationDeferralCause cause);
    byte[]? Release();
}

public interface IWorkshopAnimationTracks
{
    int Capacity { get; }
    void Validate(WorkshopAnimationControl control);
    AnimationControlApplication Apply(WorkshopAnimationControl control, PhysicalTime now);
    void Advance(ulong sequence, PhysicalTime presentationTime);
    bool TryRead(int slot, out WorkshopAnimationControl control, out float value);
    void RetireWorld(SimulationEpoch current);
}

public interface IWorkshopDeclaredPresentation
{
    ulong Lapped { get; }
    void AcceptEvents(EventRingDelivery delivery, WorkshopWorldProjection world);
    WorkshopResponse Endpoint { get; }
    void Accept(WorkshopResponse response);
    bool CanRetain(ICompiledScene construction, WorkshopResponse endpoint);
    void ValidateRebind(ICompiledScene construction, WorkshopResponse endpoint);
    void Rebind(ICompiledScene construction, WorkshopResponse endpoint);
    IReadOnlyList<DeclaredPresentationSample> Advance(PhysicalTime worldTime);
    void SetVisible(AnimationTargetId target, AnimationProperty channel, bool visible);
}

/// <summary>The last physical publication taken, and the last committed read that this consumer knows of.</summary>
public readonly record struct WorkshopPhysicalPublicationCursor(PublicationSequence Publication, WorkshopRead Endpoint);

public interface IPresentationServices
{
    bool IsBlocked(ActuatorDriveRead drive);
    void ValidateBodies(PhysicsBodyReadSet bodies, IPhysicsSceneDeclaration scene, SimulationEpoch epoch, SimulationTick tick, PhysicalCommitRevision revision);
    void ValidateSceneRead(WorkshopRead read, ICompiledScene scene);
    /// <summary>A read that moves a consumer's place in the Run: <see cref="ValidateDrawnTick"/>, and its rows are those of the scene.</summary>
    void ValidateInstalledRead(RuntimeSessionId session, WorkshopSchedule schedule, ICompiledScene scene,
        WorkshopRead seed, WorkshopRead latest, WorkshopResponse response);
    /// <summary>A tick that the Run's place has passed. It is drawn, and it can become the read that the page shows and that its Cut buttons
    /// go by. Its session, schedule, tick and revision are those of the installed Run. Its rows (ropes, drives, lamps, transmissions,
    /// contact works) are not compared with the scene: the Simulation did that before it stored the tick, and the ring gives out only a copy
    /// that nobody wrote to meanwhile. The page checks the bodies when it takes the read.</summary>
    void ValidateDrawnTick(RuntimeSessionId session, WorkshopSchedule schedule, ICompiledScene scene,
        WorkshopRead seed, WorkshopRead latest, WorkshopResponse response);
    WorkshopPhysicalPublicationCursor StagePhysicalPublication(WorkshopSchedule schedule, WorkshopSimulationPhase incumbent,
        WorkshopRead latest, WorkshopPhysicalPublicationCursor cursor, WorkshopResponse response);
    void ValidateMotionCadence(WorkshopCadenceSettings settings, WorkshopRead read);
    void ValidateStepEndpoint(WorkshopSchedule? schedule, WorkshopSimulationPhase phase, WorkshopRead predecessor,
        WorkshopResponse endpoint);
    void ValidateAuthoredRead(WorkshopRead read, ICompiledScene scene, SimulationEpoch epoch);
    ulong TargetBase { get; }
    IWorkshopDeclaredPresentation Create(IAnimationServices animation, ICompiledScene construction, WorkshopResponse endpoint);
    /// <summary>Each committed-state binding's value at an installed endpoint, from the same mapping the Animation worker applies to
    /// every committed read (ENGINE-ONE-WAY-INSTALL D8); bindings without a first committed sample
    /// (<see cref="PresentationDriverRules.HasCommittedSample"/>) are absent.</summary>
    IReadOnlyList<DeclaredPresentationSample> CommittedSamples(ICompiledScene construction, WorkshopRead read);
    /// <summary>Each mechanical link's geometry at one committed read.</summary>
    IReadOnlyList<MechanicalLinkGeometry> CommittedLinks(ICompiledScene construction, WorkshopRead read);
    /// <summary>Each mechanical link's geometry at the moment, and from the bodies, that a frame draws.</summary>
    IReadOnlyList<MechanicalLinkGeometry> Links(ICompiledScene construction, WorkshopPresentationSample drawn);
    PhysicalTime EventTime(SimulationEventRecord record);
    AnimationProperty PropertyFor(PresentationProperty channel);
    AnimationValue ValueFor(PresentationProperty channel, float value);
    bool MatchesPlayback(WorkshopSimulationPhase phase, WorldPlayback playback);
    bool MatchesTimedEndpoint(WorkshopRead read, WorkshopRead endpoint);
    /// <summary>A Prepare out of Running carries the newest committed endpoint, and a latest-only consumer may have adopted an earlier
    /// read of the same world (ENGINE-ONE-WAY-INSTALL D5): the endpoint is the adopted read itself, or a later tick whose capture follows.</summary>
    bool FollowsRunningEndpoint(WorkshopRead endpoint, WorkshopRead adopted);
}
