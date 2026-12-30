using System;

namespace CuriousContraptions.Gpu;

public interface ISchedulingServices
{
    /// <param name="now">The Simulation's own clock, the only one that decides when a tick is due.</param>
    /// <param name="send">Takes one schedule control to its consumer.</param>
    IWorkshopScheduleInstallation CreateInstallation(Func<MonotonicNanoseconds> now, Action<byte[], WorkshopRuntimeRole> send);
    void ValidateDisplay(WorkshopSchedule schedule, PulseRate admittedDisplayRate);
    PulseOrdinal Due(PulseRate rate, ElapsedNanoseconds elapsed);
}

/// <summary>The Simulation's one-way schedule installation: Prepare, Commit and Abort are sent to every consumer and nothing is
/// awaited from one. A consumer's failure is its own and never delays, aborts or retires a physical transition.</summary>
public interface IWorkshopScheduleInstallation
{
    WorkshopSchedule? Installed { get; }
    bool Pending { get; }
    /// <summary>The committed tick has reached the tick that is due now. A machine that does not go on is always there.</summary>
    bool CaughtUp(SimulationTick committed);
    /// <summary>Gives up the lateness that a run cannot be expected to make good (<see cref="WorkshopRunClock"/>).</summary>
    void DropLateTime(SimulationTick committed);
    /// <param name="endpoint">What travels to the consumers.</param>
    /// <param name="scene">The scene that <paramref name="endpoint"/> names, also when it does not carry it.</param>
    void Prepare(CommandSequence owner, WorkshopResponse endpoint, ICompiledScene scene, ScheduleTransition transition);
    void Commit(WorkshopGpuProfile profile, IWorkshopTrace? trace, Func<byte[]> sample);
    void Abort(CommandSequence owner);
    void Retire();
}
