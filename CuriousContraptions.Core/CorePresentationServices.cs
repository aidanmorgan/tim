using System;
using System.Collections.Generic;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Runtime;

public sealed class CorePresentationServices : IPresentationServices
{
    public bool IsBlocked(ActuatorDriveRead drive) => drive.IsBlocked();
    public void ValidateBodies(PhysicsBodyReadSet bodies, IPhysicsSceneDeclaration scene, SimulationEpoch epoch, SimulationTick tick, PhysicalCommitRevision revision) => bodies.ValidateScene(scene, epoch, tick, revision);
    public void ValidateSceneRead(WorkshopRead read, ICompiledScene scene)
    {
        ValidateBodies(read.Bodies, scene.Physics, read.Epoch, read.Tick, read.PhysicalRevision);
        read.ContactWorks.ValidateScene(scene.Physics);
        WorkshopMessages.ValidateElectricalAndDriveOwners(read, scene.Physics);
        WorkshopMessages.ValidatePresentationOwners(read, scene);
    }
    public void ValidateInstalledRead(RuntimeSessionId session, WorkshopSchedule schedule, ICompiledScene scene,
        WorkshopRead seed, WorkshopRead latest, WorkshopResponse response)
    {
        if (response.Session != session || !schedule.Owns(response) ||
            response.Scene is { } supplied && !WorkshopWireFlatBuffers.MatchesScene(scene, supplied))
            throw new ArgumentException("Response belongs to another installed read owner.");
        var read = response.Read;
        if (read.Tick.Value < schedule.World.AnchorTick.Value || read.Tick.Value > schedule.Settings.RunTickLimit ||
            (schedule.World.Playback != WorldPlayback.Running && read.Tick != schedule.World.AnchorTick))
            throw new ArgumentException("Read tick is outside its installed playback.");
        ValidateSceneRead(read, scene);
        ValidateMotionCadence(schedule.Settings, read);
        ValidateReadProgress(schedule, seed, latest, read);
    }

    private static void ValidateReadProgress(WorkshopSchedule schedule, WorkshopRead seed, WorkshopRead latest, WorkshopRead read)
    {
        var seedTicks = read.Tick.Value - seed.Tick.Value;
        if (read.PhysicalRevision.Value < seed.PhysicalRevision.Value ||
            read.PhysicalRevision.Value - seed.PhysicalRevision.Value != seedTicks)
            throw new ArgumentException("Response revisions contradict admitted schedule progress.");
        var baseline = read.Tick.Value < latest.Tick.Value ? seed : latest;
        if (read.Tick == baseline.Tick)
        {
            if (!WorkshopPoseHistory.SameTimedEndpoint(read, baseline))
                throw new ArgumentException("Response changed an assigned physical endpoint.");
            return;
        }
        if (!CaptureFollows(read, baseline) || WorkshopProjection.DueTick(schedule.World, schedule.Settings,
                WorkshopPulse.FromNative(read.Capture!.Value.Time, schedule.MasterNativeOrigin)).Value < read.Tick.Value)
            throw new ArgumentException("Response precedes its admitted Run tick deadline.");
    }

    private static bool CaptureFollows(WorkshopRead read, WorkshopRead predecessor) =>
        read.Capture is { } capture && predecessor.Capture is { } previous &&
        capture.Domain == previous.Domain && capture.Generation == previous.Generation && capture.Time.Value >= previous.Time.Value;

    public void ValidateMotionCadence(WorkshopCadenceSettings settings, WorkshopRead read)
    {
        if (read.Tick.Value != 0 && read.Motion?.Substeps != settings.PhysicalStepsPerCommit)
            throw new ArgumentException("Response motion contradicts the authored steps per tick.");
    }

    public WorkshopPhysicalPublicationCursor StagePhysicalPublication(WorkshopSchedule schedule, WorkshopSimulationPhase incumbent,
        WorkshopRead latest, WorkshopPhysicalPublicationCursor cursor, WorkshopResponse response)
    {
        if (response.Kind != WorkshopResponseKind.Read || response.Publication.Value <= cursor.Publication.Value)
            throw new ArgumentException("Physical publication identity must advance within the session.");
        var committed = WorkshopCommandResultRules.ClassifyPhysicalPublication(response.Result, response.Phase);
        var fault = response.Result.Outcome == WorkshopCommandOutcome.Faulted;
        if (incumbent == WorkshopSimulationPhase.Faulted ||
            !(fault ? schedule.World.Playback == WorldPlayback.Running : MatchesPlayback(response.Phase, schedule.World.Playback)))
            throw new ArgumentException("Physical publication contradicts installed playback.");

        var read = response.Read;
        var advanced = cursor with { Publication = response.Publication };
        if (!committed)
        {
            if (read.Tick != latest.Tick || !MatchesTimedEndpoint(read, cursor.Endpoint))
                throw new ArgumentException("An unsuccessful publication must retain its committed physical endpoint.");
            return advanced;
        }
        if (response.Phase == WorkshopSimulationPhase.Completed)
        {
            // A coalescing consumer lags several publications, so the completed read need only follow the last adopted one
            // (checked above) and match the unconsumed autonomous Commit (ENGINE-ONE-WAY-INSTALL D12).
            if (!cursor.AwaitingCompletion || read.Revision != cursor.Endpoint.Revision ||
                !MatchesTimedEndpoint(read, cursor.Endpoint))
                throw new ArgumentException("Physical completion must match its unconsumed autonomous Commit.");
            return advanced with { AwaitingCompletion = false };
        }
        if (read.Tick.Value <= cursor.Endpoint.Tick.Value)
            throw new ArgumentException("Successful Running publication must advance its previous physical tick.");
        return advanced with { Endpoint = read };
    }

    public void ValidateStepEndpoint(WorkshopSchedule? schedule, WorkshopSimulationPhase phase, WorkshopRead predecessor,
        WorkshopResponse endpoint)
    {
        var read = endpoint.Read;
        if (schedule is not { World.Playback: WorldPlayback.Paused } paused || phase != WorkshopSimulationPhase.Paused ||
            read.Epoch != predecessor.Epoch || !predecessor.PhysicalRevision.TryAdvance(out var physical) ||
            read.PhysicalRevision != physical || !CaptureFollows(read, predecessor) ||
            read.Tick.Value != paused.World.AnchorTick.Value + 1 || read.Tick.Value > paused.Settings.RunTickLimit ||
            endpoint.Phase != WorkshopSchedule.StepEndpointPhase(read.Tick, paused.Settings.RunTickLimit))
            throw new ArgumentException("Step must install the next committed read of its paused owner.");
    }

    public void ValidateAuthoredRead(WorkshopRead read, ICompiledScene scene, SimulationEpoch epoch) =>
        WorkshopSimulation.ValidateInitialRead(read, scene, epoch);
    public ulong TargetBase => AnimationTargets.DeclaredBase;
    public IWorkshopDeclaredPresentation Create(IAnimationServices animation, ICompiledScene construction, WorkshopResponse endpoint) => new WorkshopDeclaredPresentation(animation, construction, endpoint);
    public IReadOnlyList<(AnimationTargetId Target, GpuBodyId Owner, int Binding)> Targets(ICompiledScene construction) => WorkshopDeclaredPresentation.Targets(construction);
    public IReadOnlyList<DeclaredPresentationSample> CommittedSamples(ICompiledScene construction, WorkshopRead read) =>
        WorkshopDeclaredPresentation.CommittedSamples(construction, read);
    public IReadOnlyList<MechanicalLinkGeometry> CommittedLinks(ICompiledScene construction, WorkshopRead read)
    {
        var links = new List<MechanicalLinkGeometry>();
        foreach (var link in construction.MechanicalLinks)
            links.Add(MechanicalLinkPresentation.Evaluate(link, read, construction.Physics));
        return links;
    }
    public PhysicalTime EventTime(SimulationEventRecord record) => WorkshopDeclaredPresentation.EventTime(record);
    public AnimationProperty PropertyFor(PresentationProperty channel) => WorkshopDeclaredPresentation.Property(channel);
    public AnimationValue ValueFor(PresentationProperty channel, float value) => WorkshopDeclaredPresentation.Value(channel, value);
    public bool MatchesPlayback(WorkshopSimulationPhase phase, WorldPlayback playback) => WorkshopPoseHistory.MatchesPlayback(phase, playback);
    public bool MatchesTimedEndpoint(WorkshopRead read, WorkshopRead endpoint) => WorkshopPoseHistory.SameTimedEndpoint(read, endpoint);

    public bool FollowsRunningEndpoint(WorkshopRead endpoint, WorkshopRead adopted) =>
        endpoint.Epoch == adopted.Epoch && (endpoint.Tick == adopted.Tick
            ? MatchesTimedEndpoint(endpoint, adopted)
            : endpoint.Tick.Value > adopted.Tick.Value && CaptureFollows(endpoint, adopted));
}
