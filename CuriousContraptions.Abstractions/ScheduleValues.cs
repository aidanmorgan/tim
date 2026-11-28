using System;
using System.Buffers.Binary;

namespace CuriousContraptions.Gpu;

public enum ScheduleControlKind : uint { Prepare = 1, Prepared = 2, Commit = 3, Applied = 4, Abort = 5, Presented = 6 }
public enum ScheduleTransition : uint { Configure = 1, Run = 2, Pause = 3, Resume = 4, Step = 5, Completed = 6, Reset = 7 }

public readonly record struct WorkshopSchedule(
    WorkshopCadenceSettings Settings, CadenceRevision Revision, ClockGeneration MasterGeneration,
    MonotonicNanoseconds MasterNativeOrigin, MasterTimeNanoseconds InstalledAt,
    PulseOrdinal FirstAnimation, PulseOrdinal FirstPresentation,
    MasterTimeNanoseconds PriorAnimationApplied, MasterTimeNanoseconds PriorPresentationApplied,
    WorkshopWorldProjection World)
{
    public bool Owns(WorkshopResponse response) => response.Cadence == Revision &&
        response.Projection == World.Epoch && response.MasterGeneration == MasterGeneration &&
        response.Read.Epoch == World.WorldGeneration;

    public static WorkshopSimulationPhase StepEndpointPhase(SimulationTick tick, ulong limit) =>
        tick.Value == limit ? WorkshopSimulationPhase.Completed : WorkshopSimulationPhase.Paused;

    public static bool OwnsAuthoredScene(RuntimeSessionId session, CommandSequence command, ICompiledScene? scene) =>
        command.Value != 0 && scene is { } compiled && compiled.Identity.Value == command.Value &&
        compiled.Physics.Document == new PhysicsDocumentId(session.Low, session.High);

    public static bool IsAuthored(ScheduleTransition transition) =>
        transition is ScheduleTransition.Configure or ScheduleTransition.Reset;

    public static bool RequiresPresentation(ScheduleTransition transition) =>
        transition is ScheduleTransition.Step or ScheduleTransition.Completed or ScheduleTransition.Reset;

    public static (WorkshopResponse Endpoint, ScheduleTransition Transition) PrepareEndpoint(WorkshopCommandIdentity? command,
        ScheduleTransition? routed, WorkshopSimulationPhase phase, WorkshopRead read, ICompiledScene scene,
        RuntimeSessionId session, CadenceRevision cadence, ClockGeneration generation, ProjectionEpoch projection)
    {
        var transition = command is not null
            ? routed ?? throw new InvalidOperationException("Schedule requires its routed transition.")
            : phase == WorkshopSimulationPhase.Completed ? ScheduleTransition.Completed
            : throw new InvalidOperationException("Only autonomous completion can prepare without a command.");
        var kind = command is null ? WorkshopResponseKind.AutonomousEndpoint : WorkshopResponseKind.Acknowledgement;
        return (new(command?.Sequence ?? default, kind, new(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
            phase, read, session, Cadence: cadence, MasterGeneration: generation,
            Projection: projection, SourcePulse: new(read.Tick.Value), Scene: scene), transition);
    }

    public static ScheduleTransition? TransitionFor(WorkshopCommandKind kind) => kind switch
    {
        WorkshopCommandKind.Initialize or WorkshopCommandKind.Construct or WorkshopCommandKind.ConfigureCadence => ScheduleTransition.Configure,
        WorkshopCommandKind.Run => ScheduleTransition.Run,
        WorkshopCommandKind.Pause => ScheduleTransition.Pause,
        WorkshopCommandKind.Resume => ScheduleTransition.Resume,
        WorkshopCommandKind.Step => ScheduleTransition.Step,
        WorkshopCommandKind.Reset => ScheduleTransition.Reset,
        _ => null
    };
}

/// <summary>Ordered proposals admitted by one session's schedule recipient.</summary>
public readonly record struct WorkshopProposalAdmission(ProjectionEpoch Projection, CommandSequence Command, CadenceRevision Cadence)
{
    public WorkshopProposalAdmission Stage(WorkshopSchedule? installed, WorkshopSimulationPhase incumbent,
        ScheduleControlHeader header, WorkshopResponse endpoint, ScheduleTransition transition)
    {
        var commandOwned = transition != ScheduleTransition.Completed;
        if (header.Projection.Value <= Projection.Value || commandOwned && endpoint.Sequence.Value <= Command.Value)
            throw new ArgumentException("Schedule proposal repeats an admitted owner.");
        if (transition == ScheduleTransition.Configure && installed is { } schedule &&
            (schedule.World.Playback != WorldPlayback.Building || incumbent != WorkshopSimulationPhase.Building))
            throw new ArgumentException("Configure requires an installed Building predecessor.");
        var cadence = ValidateInstallation(installed, header, endpoint, transition);
        if (transition == ScheduleTransition.Configure && !WorkshopSchedule.OwnsAuthoredScene(endpoint.Session, endpoint.Sequence, endpoint.Scene))
            throw new ArgumentException("Authored scene identity does not belong to its schedule command.");
        return new(header.Projection, commandOwned ? endpoint.Sequence : Command, cadence);
    }

    private CadenceRevision ValidateInstallation(WorkshopSchedule? installed, ScheduleControlHeader header,
        WorkshopResponse endpoint, ScheduleTransition transition)
    {
        var epoch = endpoint.Read.Epoch;
        if (installed is not { } current)
        {
            if (Cadence.Value != 0 || transition != ScheduleTransition.Configure || header.Revision.Value != 1 || epoch.Value != 1)
                throw new ArgumentException("Invalid initial schedule proposal.");
            return header.Revision;
        }

        var incumbent = current.World.WorldGeneration;
        if (header.Revision == current.Revision && endpoint.Scene?.Settings != current.Settings)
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
}

public readonly record struct ScheduleControlHeader(
    ScheduleControlKind Kind, RuntimeSessionId Session, ClockGeneration MasterGeneration,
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
            _ => WorkshopSimulationPhase.Building
        };
        if (endpoint.Session != Session || endpoint.Cadence != Revision ||
            endpoint.Projection != Projection || endpoint.MasterGeneration != MasterGeneration ||
            endpoint.Read.Epoch.Value != BinaryPrimitives.ReadUInt64LittleEndian(data[56..]) ||
            endpoint.Read.Tick.Value != BinaryPrimitives.ReadUInt64LittleEndian(data[64..]) ||
            endpoint.Publication.Value != BinaryPrimitives.ReadUInt64LittleEndian(data[72..]) ||
            endpoint.Kind != (transition == ScheduleTransition.Completed
                ? WorkshopResponseKind.AutonomousEndpoint : WorkshopResponseKind.Acknowledgement) ||
            endpoint.Result != new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None) ||
            (endpoint.Phase != phase && !(transition == ScheduleTransition.Step && endpoint.Phase == WorkshopSimulationPhase.Completed)) ||
            endpoint.Memory is not null)
            throw new ArgumentException("Prepared endpoint identity mismatch.");
    }

    public MasterTimeNanoseconds ValidateReceipt(WorkshopRuntimeRole source, ReadOnlySpan<byte> bytes,
        MasterTimeNanoseconds now)
    {
        if (Sender != source || Recipient != WorkshopRuntimeRole.Simulation ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[72..]) != (uint)WorkshopCommandOutcome.Applied ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[76..]) != (uint)WorkshopRejection.None)
            throw new ArgumentException("Foreign or stale schedule receipt.");
        var applied = new MasterTimeNanoseconds(BinaryPrimitives.ReadInt64LittleEndian(bytes[64..]));
        applied.Validate();
        if (applied.Value > now.Value) throw new ArgumentException("Future applied timestamp.");
        return applied;
    }

    public void Validate()
    {
        Session.Validate(); Revision.Validate(); Projection.Validate();
        if (MasterGeneration.Value == 0 || !Enum.IsDefined(Kind) || !Enum.IsDefined(Sender) || !Enum.IsDefined(Recipient))
            throw new ArgumentException("Invalid schedule-control identity.");
        var downstream = Kind is ScheduleControlKind.Prepare or ScheduleControlKind.Commit or ScheduleControlKind.Abort;
        var validRoute = downstream
            ? Sender == WorkshopRuntimeRole.Simulation && Recipient is WorkshopRuntimeRole.Browser or WorkshopRuntimeRole.Animation
            : Recipient == WorkshopRuntimeRole.Simulation && Sender is WorkshopRuntimeRole.Browser or WorkshopRuntimeRole.Animation;
        if (!validRoute || (Kind == ScheduleControlKind.Presented && Sender != WorkshopRuntimeRole.Browser))
            throw new ArgumentException("Unsupported schedule-control route.");
    }

}
