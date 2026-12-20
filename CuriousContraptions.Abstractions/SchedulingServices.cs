using System;

namespace CuriousContraptions.Gpu;

public interface ISchedulingServices
{
    IWorkshopScheduleInstallation CreateInstallation(MonotonicNanoseconds origin, Func<MasterTimeNanoseconds> now,
        Action<byte[], WorkshopRuntimeRole> send);
    void Validate(WorkshopSchedule schedule);
    void ValidateDisplay(WorkshopSchedule schedule, PulseRate admittedDisplayRate);
    WorkshopSchedule Create(WorkshopCadenceSettings settings, CadenceRevision revision,
        ClockGeneration masterGeneration, MonotonicNanoseconds masterNativeOrigin, MasterTimeNanoseconds installedAt,
        WorkshopWorldProjection world);
    bool ExceedsPhysicalDebt(WorkshopSchedule schedule, SimulationTick committedTick, MasterTimeNanoseconds masterNow);
    void Match(ScheduleControlHeader header, WorkshopSchedule schedule);
    PulseOrdinal Due(PulseRate rate, MasterTimeNanoseconds elapsed);
    MasterTimeNanoseconds Deadline(PulseRate rate, PulseOrdinal ordinal);
    PulseOrdinal FirstAfter(PulseRate rate, MasterTimeNanoseconds installedAt);
    PulseOrdinal InstalledFloor(PulseRate rate, MasterTimeNanoseconds installedAt, PulseRate appliedRate, PulseOrdinal applied);
    MasterTimeNanoseconds FromNative(MonotonicNanoseconds native,
        MonotonicNanoseconds masterOrigin);
    SimulationTick DueTick(WorkshopWorldProjection projection, WorkshopCadenceSettings settings, MasterTimeNanoseconds now);
}

/// <summary>The Simulation's one-way schedule installation: Prepare, Commit and Abort are sent to every consumer and nothing is
/// awaited from one. A consumer's failure is its own and never delays, aborts or retires a physical transition.</summary>
public interface IWorkshopScheduleInstallation
{
    WorkshopSchedule? Installed { get; }
    bool Pending { get; }
    void Prepare(CommandSequence owner, WorkshopResponse endpoint, ScheduleTransition transition);
    void Commit(WorkshopGpuProfile profile, IWorkshopTrace? trace, Func<byte[]> sample, Action<WorkshopResponse> install);
    void Abort(CommandSequence owner);
    void Retire();
}
