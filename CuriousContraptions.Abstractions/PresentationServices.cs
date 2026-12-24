using System;
using System.Collections.Generic;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Gpu;

public enum AnimationServiceTurn { Wait, ApplyDeferred, Evaluate }
public readonly record struct AnimationControlApplication(float Value, bool Started);
public readonly record struct DeclaredPresentationSample(
    AnimationTargetId Target, GpuBodyId Owner, int Binding, AnimationValue Value);

public interface IAnimationControlDeferral
{
    IWorkshopDiagnostics Diagnostics { get; }
    bool IsHolding { get; }
    ulong Deferrals { get; }
    void Hold(byte[] control, AnimationDeferralCause cause);
    AnimationServiceTurn Turn(bool installed, bool preparing, bool masterTimeAvailable);
    byte[]? Release();
}

public interface IWorkshopAnimationTracks
{
    int Capacity { get; }
    void Validate(WorkshopAnimationControl control);
    AnimationControlApplication Apply(WorkshopAnimationControl control, PhysicalTime masterTime);
    void Advance(ulong sequence, PhysicalTime presentationTime);
    bool TryRead(int slot, out WorkshopAnimationControl control, out float value);
    void RetireWorld(SimulationEpoch current);
}

public interface IWorkshopDeclaredPresentation
{
    ulong Lapped { get; }
    IReadOnlyList<MechanicalLinkGeometry> MechanicalGeometry { get; }
    IReadOnlyList<MechanicalLinkSample> MechanicalSamples(WorkshopSchedule schedule, PulseOrdinal pulse, MasterTimeNanoseconds observedAt);
    void AcceptEvents(EventRingDelivery delivery, WorkshopWorldProjection world);
    WorkshopResponse Endpoint { get; }
    void Accept(WorkshopResponse response);
    bool CanRetain(ICompiledScene construction, WorkshopResponse endpoint);
    void ValidateRebind(ICompiledScene construction, WorkshopResponse endpoint);
    void Rebind(ICompiledScene construction, WorkshopResponse endpoint);
    IReadOnlyList<DeclaredPresentationSample> Advance(WorkshopSchedule schedule, PhysicalTime master);
    IReadOnlyList<DeclaredPresentationSample> Advance(PhysicalTime worldTime);
    void SetVisible(AnimationTargetId target, AnimationProperty channel, bool visible);
}

/// <summary>A latest-only consumer's verdict on one offered committed read (ENGINE-ONE-WAY-INSTALL D5). Superseded: its install
/// was replaced, or a newer read was already adopted; discarded. Held: its install's Commit has not reached the consumer yet, or a
/// Prepare is pending; re-offered after the next control. Adopted: validated and accepted. Its value reaches TypeScript through a
/// managed export, not an encoded record, so its TypeScript form is generated (ENGINE-CAPABILITY-INSTANCES D2).</summary>
[MirroredToTypeScript]
public enum CommittedReadAdmission { Adopted = 1, Held = 2, Superseded = 3 }

public readonly record struct WorkshopPhysicalPublicationCursor(PublicationSequence Publication, WorkshopRead Endpoint, bool AwaitingCompletion = false)
{
    public WorkshopPhysicalPublicationCursor Install(WorkshopRead endpoint, ScheduleTransition transition) =>
        new(Publication, endpoint, transition == ScheduleTransition.Completed);
}

public interface IPresentationServices
{
    bool IsBlocked(ActuatorDriveRead drive);
    void ValidateBodies(PhysicsBodyReadSet bodies, IPhysicsSceneDeclaration scene, SimulationEpoch epoch, SimulationTick tick, PhysicalCommitRevision revision);
    void ValidateSceneRead(WorkshopRead read, ICompiledScene scene);
    void ValidateInstalledRead(RuntimeSessionId session, WorkshopSchedule schedule, ICompiledScene scene,
        WorkshopRead seed, WorkshopRead latest, WorkshopResponse response);
    WorkshopPhysicalPublicationCursor StagePhysicalPublication(WorkshopSchedule schedule, WorkshopSimulationPhase incumbent,
        WorkshopRead latest, WorkshopPhysicalPublicationCursor cursor, WorkshopResponse response);
    void ValidateMotionCadence(WorkshopCadenceSettings settings, WorkshopRead read);
    void ValidateStepEndpoint(WorkshopSchedule? schedule, WorkshopSimulationPhase phase, WorkshopRead predecessor,
        WorkshopResponse endpoint);
    void ValidateAuthoredRead(WorkshopRead read, ICompiledScene scene, SimulationEpoch epoch);
    ulong TargetBase { get; }
    IWorkshopDeclaredPresentation Create(IAnimationServices animation, ICompiledScene construction, WorkshopResponse endpoint);
    IReadOnlyList<(AnimationTargetId Target, GpuBodyId Owner, int Binding)> Targets(ICompiledScene construction);
    /// <summary>Each committed-state binding's value at an installed endpoint, from the same mapping the Animation worker applies to
    /// every committed read (ENGINE-ONE-WAY-INSTALL D8); bindings without a first committed sample
    /// (<see cref="PresentationDriverRules.HasCommittedSample"/>) are absent.</summary>
    IReadOnlyList<DeclaredPresentationSample> CommittedSamples(ICompiledScene construction, WorkshopRead read);
    /// <summary>Each mechanical link's geometry at one committed read, from the same rule the Animation worker applies to every read.</summary>
    IReadOnlyList<MechanicalLinkGeometry> CommittedLinks(ICompiledScene construction, WorkshopRead read);
    PhysicalTime EventTime(SimulationEventRecord record);
    AnimationProperty PropertyFor(PresentationProperty channel);
    AnimationValue ValueFor(PresentationProperty channel, float value);
    bool MatchesPlayback(WorkshopSimulationPhase phase, WorldPlayback playback);
    bool MatchesTimedEndpoint(WorkshopRead read, WorkshopRead endpoint);
    /// <summary>A Prepare out of Running carries the newest committed endpoint, and a latest-only consumer may have adopted an earlier
    /// read of the same world (ENGINE-ONE-WAY-INSTALL D5): the endpoint is the adopted read itself, or a later tick whose capture follows.</summary>
    bool FollowsRunningEndpoint(WorkshopRead endpoint, WorkshopRead adopted);
}
