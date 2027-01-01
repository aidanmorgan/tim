using System;
using System.Buffers.Binary;

namespace CuriousContraptions.Gpu;

/// <summary>The one-way schedule controls the Simulation sends to each consumer. Nothing flows back.</summary>
public enum ScheduleControlKind : uint { Prepare = 1, Commit = 3, Abort = 5 }
public enum ScheduleTransition : uint { Configure = 1, Run = 2, Pause = 3, Resume = 4, Step = 5, Completed = 6, Reset = 7 }

public readonly record struct WorkshopSchedule(
    WorkshopCadenceSettings Settings, CadenceRevision Revision, WorkshopWorldProjection World)
{
    public bool Owns(WorkshopResponse response) => response.Cadence == Revision &&
        response.Projection == World.Epoch && response.Read.Epoch == World.WorldGeneration;

    public static WorkshopSimulationPhase StepEndpointPhase(SimulationTick tick, ulong limit) =>
        tick.Value == limit ? WorkshopSimulationPhase.Completed : WorkshopSimulationPhase.Paused;

    public static bool OwnsAuthoredScene(RuntimeSessionId session, CommandSequence command, ICompiledScene? scene) =>
        command.Value != 0 && scene is { } compiled && compiled.Identity.Value == command.Value &&
        compiled.Physics.Document == new PhysicsDocumentId(session.Low, session.High);

    public static bool IsAuthored(ScheduleTransition transition) =>
        transition is ScheduleTransition.Configure or ScheduleTransition.Reset;

    public static (WorkshopResponse Endpoint, ScheduleTransition Transition) PrepareEndpoint(WorkshopCommandIdentity? command,
        ScheduleTransition? routed, WorkshopSimulationPhase phase, WorkshopRead read, ICompiledScene scene,
        RuntimeSessionId session, CadenceRevision cadence, ProjectionEpoch projection)
    {
        var transition = command is not null
            ? routed ?? throw new InvalidOperationException("Schedule requires its routed transition.")
            : phase == WorkshopSimulationPhase.Completed ? ScheduleTransition.Completed
            : throw new InvalidOperationException("Only autonomous completion can prepare without a command.");
        var kind = command is null ? WorkshopResponseKind.AutonomousEndpoint : WorkshopResponseKind.Acknowledgement;
        return (new(command?.Sequence ?? default, kind, new(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
            phase, read, session, Cadence: cadence,
            Projection: projection, SourcePulse: new(read.Tick.Value),
            Scene: transition == ScheduleTransition.Configure ? scene : null, InstalledScene: scene.Identity), transition);
    }

    /// <summary>The scene that a validated Prepare is for: the one it carries, or the installed one, which it must name.</summary>
    public static ICompiledScene PreparedScene(WorkshopResponse endpoint, ICompiledScene? installed) =>
        endpoint.Scene ?? (installed is { } scene && scene.Identity == endpoint.InstalledScene ? scene
            : throw new ArgumentException("Prepared endpoint names another scene than the installed one."));

    public static ScheduleTransition? TransitionFor(WorkshopCommandKind kind) => kind switch
    {
        WorkshopCommandKind.Initialize or WorkshopCommandKind.Construct or WorkshopCommandKind.ConfigureCadence => ScheduleTransition.Configure,
        WorkshopCommandKind.Run => ScheduleTransition.Run,
        WorkshopCommandKind.Pause => ScheduleTransition.Pause,
        WorkshopCommandKind.Resume => ScheduleTransition.Resume,
        WorkshopCommandKind.Step => ScheduleTransition.Step,
        WorkshopCommandKind.Reset => ScheduleTransition.Reset,
        WorkshopCommandKind.Dispose or WorkshopCommandKind.Cancel or WorkshopCommandKind.Save or WorkshopCommandKind.ObserveMemory or
            WorkshopCommandKind.CutRope or WorkshopCommandKind.ConfigureRunControl => null,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };
}

/// <summary>Ordered proposals admitted by one session's schedule recipient.</summary>
public readonly record struct WorkshopProposalAdmission(ProjectionEpoch Projection, CommandSequence Command, CadenceRevision Cadence)
{
    public WorkshopProposalAdmission Stage(WorkshopSchedule? installed, WorkshopSimulationPhase incumbent,
        ScheduleControlHeader header, WorkshopCadenceSettings settings, WorkshopResponse endpoint, ScheduleTransition transition)
    {
        var commandOwned = transition != ScheduleTransition.Completed;
        if (header.Projection.Value <= Projection.Value || commandOwned && endpoint.Sequence.Value <= Command.Value)
            throw new ArgumentException("Schedule proposal repeats an admitted owner.");
        if (transition == ScheduleTransition.Configure && installed is { } schedule &&
            (schedule.World.Playback != WorldPlayback.Building || incumbent != WorkshopSimulationPhase.Building))
            throw new ArgumentException("Configure requires an installed Building predecessor.");
        var cadence = ValidateInstallation(installed, header, settings, endpoint.Read.Epoch, transition);
        if (transition == ScheduleTransition.Configure && !WorkshopSchedule.OwnsAuthoredScene(endpoint.Session, endpoint.Sequence, endpoint.Scene))
            throw new ArgumentException("Authored scene identity does not belong to its schedule command.");
        return new(header.Projection, commandOwned ? endpoint.Sequence : Command, cadence);
    }

    private CadenceRevision ValidateInstallation(WorkshopSchedule? installed, ScheduleControlHeader header,
        WorkshopCadenceSettings settings, SimulationEpoch epoch, ScheduleTransition transition)
    {
        if (installed is not { } current)
        {
            if (Cadence.Value != 0 || transition != ScheduleTransition.Configure || header.Revision.Value != 1 || epoch.Value != 1)
                throw new ArgumentException("Invalid initial schedule proposal.");
            return header.Revision;
        }

        var incumbent = current.World.WorldGeneration;
        if (header.Revision == current.Revision && !KeepsCadence(current.Settings, settings, transition))
            throw new ArgumentException("Schedule proposal changes settings without changing cadence.");
        if (transition == ScheduleTransition.Configure && epoch == incumbent)
        {
            if (header.Revision.Value <= current.Revision.Value || header.Revision.Value <= Cadence.Value)
                throw new ArgumentException("Configure cadence repeats an admitted proposal.");
            return header.Revision;
        }

        var expected = WorkshopSchedule.IsAuthored(transition) ? checked(incumbent.Value + 1) : incumbent.Value;
        if (epoch.Value != expected || header.Revision != current.Revision)
            throw new ArgumentException("Schedule proposal differs from the installed route.");
        return Cadence;
    }

    /// <summary>At one cadence revision only an authored level install may change a setting, and only the level's own Run length.</summary>
    private static bool KeepsCadence(WorkshopCadenceSettings current, WorkshopCadenceSettings proposed, ScheduleTransition transition) =>
        transition == ScheduleTransition.Configure ? proposed.SameCadence(current) : proposed == current;
}

public readonly record struct ScheduleControlHeader(
    ScheduleControlKind Kind, RuntimeSessionId Session,
    CadenceRevision Revision, ProjectionEpoch Projection,
    WorkshopRuntimeRole Sender, WorkshopRuntimeRole Recipient)
{
    public void ValidatePreparedEndpoint(ReadOnlySpan<byte> data,
        WorkshopResponse endpoint, ScheduleTransition transition)
    {
        var phase = transition switch
        {
            ScheduleTransition.Run or ScheduleTransition.Resume => WorkshopSimulationPhase.Running,
            ScheduleTransition.Pause or ScheduleTransition.Step => WorkshopSimulationPhase.Paused,
            ScheduleTransition.Completed => WorkshopSimulationPhase.Completed,
            ScheduleTransition.Configure or ScheduleTransition.Reset => WorkshopSimulationPhase.Building,
            _ => throw new ArgumentOutOfRangeException(nameof(transition), transition, null)
        };
        if (endpoint.Session != Session || endpoint.Cadence != Revision ||
            endpoint.Projection != Projection ||
            endpoint.Read.Epoch.Value != BinaryPrimitives.ReadUInt64LittleEndian(data[56..]) ||
            endpoint.Read.Tick.Value != BinaryPrimitives.ReadUInt64LittleEndian(data[64..]) ||
            endpoint.Publication.Value != BinaryPrimitives.ReadUInt64LittleEndian(data[72..]) ||
            endpoint.Kind != (transition == ScheduleTransition.Completed
                ? WorkshopResponseKind.AutonomousEndpoint : WorkshopResponseKind.Acknowledgement) ||
            endpoint.Result != new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None) ||
            (endpoint.Phase != phase && !(transition == ScheduleTransition.Step && endpoint.Phase == WorkshopSimulationPhase.Completed)) ||
            endpoint.Memory is not null)
            throw new ArgumentException("Prepared endpoint identity mismatch.");
        if (endpoint.InstalledScene is not { } named)
            throw new ArgumentException("Prepared endpoint names no scene.");
        if ((transition == ScheduleTransition.Configure) != (endpoint.Scene is not null))
            throw new ArgumentException("Only the installation of a new scene carries it.");
        if (endpoint.Scene is { } carried && carried.Identity != named)
            throw new ArgumentException("Prepared endpoint carries another scene than it names.");
    }

    public void Validate()
    {
        Session.Validate(); Revision.Validate(); Projection.Validate();
        if (!ClosedSet.IsDefined(Kind) || !ClosedSet.IsDefined(Sender) || !ClosedSet.IsDefined(Recipient))
            throw new ArgumentException("Invalid schedule-control identity.");
        if (Sender != WorkshopRuntimeRole.Simulation || Recipient is not (WorkshopRuntimeRole.Browser or WorkshopRuntimeRole.Animation))
            throw new ArgumentException("Unsupported schedule-control route.");
    }

}
