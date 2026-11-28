using System;
using System.Threading.Tasks;

namespace CuriousContraptions.Gpu;

public interface ISchedulingServices
{
    IWorkshopScheduleInstallation CreateInstallation(MonotonicNanoseconds origin, Func<MasterTimeNanoseconds> now,
        Action<byte[], WorkshopRuntimeRole> send);
    void Validate(WorkshopSchedule schedule);
    void ValidateDisplay(WorkshopSchedule schedule, PulseRate admittedDisplayRate);
    WorkshopSchedule Create(WorkshopCadenceSettings settings, CadenceRevision revision,
        ClockGeneration masterGeneration, MonotonicNanoseconds masterNativeOrigin, MasterTimeNanoseconds installedAt,
        MasterTimeNanoseconds priorAnimationApplied, MasterTimeNanoseconds priorPresentationApplied,
        WorkshopWorldProjection world);
    bool ExceedsPhysicalDebt(WorkshopSchedule schedule, SimulationTick committedTick, MasterTimeNanoseconds masterNow);
    void Match(ScheduleControlHeader header, WorkshopSchedule schedule);
    PulseOrdinal Due(PulseRate rate, MasterTimeNanoseconds elapsed);
    MasterTimeNanoseconds Deadline(PulseRate rate, PulseOrdinal ordinal);
    PulseOrdinal FirstAfter(PulseRate rate, MasterTimeNanoseconds installedAt,
        MasterTimeNanoseconds priorAppliedUpper);
    MasterTimeNanoseconds FromNative(MonotonicNanoseconds native,
        MonotonicNanoseconds masterOrigin);
    SimulationTick DueTick(WorkshopWorldProjection projection, WorkshopCadenceSettings settings, MasterTimeNanoseconds now);
}

public interface IWorkshopScheduleInstallation
{
    WorkshopSchedule? Installed { get; }
    bool Pending { get; }
    ValueTask Prepare(CommandSequence owner, WorkshopResponse endpoint, ScheduleTransition transition);
    Task Commit(WorkshopGpuProfile profile, IWorkshopTrace? trace, Func<byte[]> sample, Action<WorkshopResponse> install);
    void Receive(byte[] bytes, WorkshopRuntimeRole source);
    void Abort(CommandSequence owner);
    void Retire();
}
