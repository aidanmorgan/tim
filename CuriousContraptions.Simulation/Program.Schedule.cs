using System.Runtime.InteropServices.JavaScript;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation;

public static partial class Program
{
    private static IWorkshopScheduleInstallation? _scheduleInstallation;
    private static IWorkshopScheduleInstallation ScheduleInstallation =>
        _scheduleInstallation ?? throw new InvalidOperationException("Worker scheduling is not installed.");
    private static WorkshopSchedule? InstalledSchedule => ScheduleInstallation.Installed;
    private static ulong _nextProjection;
    [JSImport("reserveTicks", "workshopGpu")] private static partial int ReserveTicks(int payloadBytes, int depth);
    private static ScheduleTransition? _commandTransition;
    [JSImport("scheduleControl", "workshopGpu")] private static partial void SendScheduleControl(byte[] bytes, int recipient);

    private sealed class Installation : IWorkshopInstallation
    {
        public void Abort(CommandSequence owner) => ScheduleInstallation.Abort(owner);

        public void Retire() => ScheduleInstallation.Retire();

        public ValueTask Prepare(CommandSequence owner, WorkshopRead read, ICompiledScene construction, WorkshopGpuProfile profile, WorkshopSimulationPhase phase)
        {
            if (owner.Value == 0 || ScheduleInstallation.Pending)
                throw new InvalidOperationException("A schedule candidate is already owned.");
            var (endpoint, transition) = WorkshopSchedule.PrepareEndpoint(Executor.Pending, _commandTransition, phase,
                read, construction, Session, profile.Revision,new(checked(++_nextProjection)));
            try
            {
                if (WorkshopSchedule.IsAuthored(transition)) ReserveTicks(endpoint, construction.Settings);
                ScheduleInstallation.Prepare(owner, endpoint, construction, transition);
                return ValueTask.CompletedTask;
            }
            catch (Exception error)
            {
                Abort(owner);
                if (error is WorkshopInstallationException or WorkshopStorageException or OutOfMemoryException) throw;
                throw new WorkshopInstallationException(error);
            }
        }
    }

    /// <summary>Makes room for this machine's ticks before its first one, so a machine that is too large is refused here and the present
    /// one stays. A tick leaves out the compiled scene and its name, which only an installation has.</summary>
    private static void ReserveTicks(WorkshopResponse endpoint, WorkshopCadenceSettings settings)
    {
        var room = (TickRingPreparation)ReserveTicks(Core.Codecs.Commands.TickRoom(endpoint, settings),
            WorkshopTickRing.Depth(settings.SimulationRate));
        if (!ClosedSet.IsDefined(room)) throw new ArgumentException("Undefined tick ring preparation result.");
        if (room == TickRingPreparation.StorageUnavailable) throw new WorkshopInstallationException(WorkshopRejection.Capacity);
    }

    private static void CommitInstallation() =>
        ScheduleInstallation.Commit(Simulation.Profile, Trace, TraceSample);

    private static byte[] TraceSample()
    {
#if PLAYTEST
        return Device.DiagnosticCommitted;
#else
        return [];
#endif
    }
}
