using CuriousContraptions.Gpu;

namespace CuriousContraptions.Runtime;

public sealed class CoreSchedulingServices : ISchedulingServices
{
    public IWorkshopScheduleInstallation CreateInstallation(Func<MonotonicNanoseconds> now,
        Action<byte[], WorkshopRuntimeRole> send) => new WorkshopScheduleInstallation(now, send);
    public void ValidateDisplay(WorkshopSchedule schedule, PulseRate admittedDisplayRate) => WorkshopScheduleRules.ValidateDisplay(schedule, admittedDisplayRate);
    public PulseOrdinal Due(PulseRate rate, ElapsedNanoseconds elapsed) => WorkshopPulse.Due(rate, elapsed);
}
