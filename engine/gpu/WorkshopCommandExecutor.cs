using System;
using System.Threading.Tasks;

namespace CuriousContraptions.Gpu;

/// <summary>Shared worker/native command admission, execution and acknowledgement ownership.</summary>
public sealed class WorkshopCommandExecutor(IWorkshopGpuDevice device, IWorkshopCommandHost host,
    IWorkshopDiagnostics? diagnostics = null, CommandSequence initialOperation = default) : IWorkshopCommandExecutor
{
    private WorkshopSimulation? _simulation;
    private ulong _nextCadence = 1;
    public IWorkshopSimulation Simulation => _simulation ?? throw new InvalidOperationException("Workshop has not initialized.");
    public WorkshopCommandIdentity? Pending { get; private set; }
    public ValueTask DisposeAsync() => _simulation?.DisposeAsync() ?? ValueTask.CompletedTask;

    public async Task<byte[]> Execute(WorkshopCommand command)
    {
        if (!command.Matches(_simulation?.Epoch ?? new(1), _simulation?.Revision ?? default,
            host.Session, host.Schedule?.Revision ?? default, host.Schedule?.World.Epoch ?? default))
            return Reply(command, new(WorkshopCommandOutcome.Rejected, WorkshopRejection.StaleGeneration));
        var identity = new WorkshopCommandIdentity(command.Sequence, command.Epoch, command.Revision, command.Cadence, command.Projection);
        if (command.Kind == WorkshopCommandKind.Cancel)
            return Reply(command, command.Target == Pending && Pending is not null
                ? Simulation.CancelPending()
                : new(WorkshopCommandOutcome.Rejected, WorkshopRejection.AlreadyCommitted));
        if ((Pending is not null || host.InstallationPending) && command.Kind != WorkshopCommandKind.Dispose)
            return Reply(command, new(WorkshopCommandOutcome.Rejected, WorkshopRejection.Busy));
        if (WorkshopSchedule.TransitionFor(command.Kind) == ScheduleTransition.Configure &&
            !WorkshopSchedule.OwnsAuthoredScene(command.Session, command.Sequence, command.Scene))
            return Reply(command, new(WorkshopCommandOutcome.Rejected, WorkshopRejection.InvalidConstruction));
        if (command.Kind == WorkshopCommandKind.ObserveMemory)
        {
            var admitted = WorkshopMemoryQuery.Admit(Simulation.Phase, Simulation.HasPendingGpuOperation, host.ReadsIdle);
            return Terminal(command, new(admitted), admitted.Outcome == WorkshopCommandOutcome.Applied ? host.CaptureMemory() : null);
        }
        Pending = identity;
        try
        {
            await host.Before(command.Kind, _simulation);
            if (command.Kind is WorkshopCommandKind.ConfigureRunControl or WorkshopCommandKind.CutRope)
                while (Simulation.HasPendingGpuOperation) await Task.Delay(1);
            var terminal = await ApplyCommand(command);
            await host.After(command.Kind, terminal.Result, Simulation);
            return Terminal(command, terminal);
        }
        finally { if (Pending == identity) Pending = null; }
    }

    private async Task<WorkshopCommandTerminal> ApplyCommand(WorkshopCommand command)
    {
        WorkshopCommandResult result;
        switch (command.Kind)
        {
            case WorkshopCommandKind.Initialize:
                if (_simulation is not null) throw new InvalidOperationException("Already initialized.");
                _simulation = new(device, host.Clock, command.Scene!, new(1), host.Installation, GpuDeviceOwnership.Owned, diagnostics, initialOperation);
                result = await Simulation.Initialize(); break;
            case WorkshopCommandKind.ConfigureCadence:
                result = await Simulation.Configure(command.Scene!, new(checked(++_nextCadence))); break;
            case WorkshopCommandKind.Pause: return await Simulation.Pause();
            case WorkshopCommandKind.Resume: return await Simulation.ResumeRun();
            case WorkshopCommandKind.Step: result = await Simulation.StepOnce(); break;
            case WorkshopCommandKind.ConfigureRunControl: result = Simulation.ConfigureRunControl(command.RunControl!.Value); break;
            case WorkshopCommandKind.CutRope: result = Simulation.CutRope(command.Cut!.Value); break;
            case WorkshopCommandKind.Save: return Simulation.Save();
            case WorkshopCommandKind.Construct: result = await Simulation.Construct(command.Scene!); break;
            case WorkshopCommandKind.Run: return await Simulation.Run();
            case WorkshopCommandKind.Reset: result = await Simulation.Reset(); break;
            case WorkshopCommandKind.Dispose:
                await Simulation.DisposeAsync();
                result = new(WorkshopCommandOutcome.Applied, WorkshopRejection.None); break;
            default: throw new WireFaultException(WireFaultReason.UnknownCommand, $"Command kind {(uint)command.Kind} has no executor.");
        }
        return new(result);
    }

    private byte[] Reply(WorkshopCommand command, WorkshopCommandResult result) => Terminal(command, new(result));

    private byte[] Terminal(WorkshopCommand command, WorkshopCommandTerminal terminal, WorkshopMemoryMeasurement? memory = null)
    {
        var phase = _simulation?.Phase ?? WorkshopSimulationPhase.Uninitialized;
        var endpoint = Populate(new(command.Sequence, WorkshopResponseKind.Acknowledgement, terminal.Result,
            phase, _simulation?.Committed ?? default, Memory: memory));
        return ReserveTerminal(command.Kind, terminal, endpoint, host.ReserveAcknowledgement);
    }

    internal static byte[] ReserveTerminal(WorkshopCommandKind kind, WorkshopCommandTerminal terminal, WorkshopResponse endpoint,
        Action<CommandSequence, WorkshopSimulationPhase, byte[], WorkshopAcknowledgementOrder> reserve)
    {
        var bytes = WorkshopWireFlatBuffers.EncodeResponse(endpoint with { Result = terminal.Result });
        reserve(endpoint.Sequence, endpoint.Phase, bytes, WorkshopAcknowledgementOrder.ForTerminal(kind, terminal));
        return bytes;
    }


    public WorkshopResponse Populate(WorkshopResponse response) => response with
    {
        Session = host.Session, Cadence = host.Schedule?.Revision ?? default,
        MasterGeneration = host.Schedule is null ? default : host.Generation,
        Projection = host.Schedule?.World.Epoch ?? default, SourcePulse = new(response.Read.Tick.Value),
        Lost = host.Lost
    };
}

