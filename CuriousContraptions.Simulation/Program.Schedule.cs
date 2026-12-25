using System.Runtime.InteropServices.JavaScript;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation;

public static partial class Program
{
    private static IWorkshopScheduleInstallation? _scheduleInstallation;
    private static IWorkshopScheduleInstallation ScheduleInstallation =>
        _scheduleInstallation ?? throw new InvalidOperationException("Worker scheduling is not installed.");
    private static WorkshopSchedule? _schedule => ScheduleInstallation.Installed;
    private static ulong _nextProjection;
    [JSImport("reserveTicks", "workshopGpu")] private static partial int ReserveTicks(int payloadBytes, int depth);
    private static ScheduleTransition? _commandTransition;
    [JSImport("scheduleControl", "workshopGpu")] private static partial void SendScheduleControl(byte[] bytes, int recipient);

    private static MasterTimeNanoseconds MasterNow() => Core.Scheduling.FromNative(
        Core.Clocks.FromMilliseconds(NativeMilliseconds()), Peer.MasterOrigin);

    [JSExport]
    public static byte[] AnimationPeer() => Core.Codecs.Clocks.EncodePeer(Peer with { RequesterRole = WorkshopRuntimeRole.Animation });

    // The Simulation's continuous check of the clock master context's derived domain (worker.js startClockMaster).
    private static IClockDerivation? _clockDerivation;
    private static IClockDerivation ClockDerivation => _clockDerivation ?? throw new InvalidOperationException("Clock derivation is not installed.");

    [JSExport]
    public static int[] ClockDerivationProfile() =>
        [Core.Clocks.ExchangeTimeoutMilliseconds, Core.Clocks.CheckIntervalMilliseconds,
            Core.Clocks.CheckExchangeLimit];

    [JSExport] public static bool ClockDerivationQualified() => ClockDerivation.IsQualified;

    /// <summary>Takes one startup exchange; false when it was too wide to be evidence.</summary>
    [JSExport]
    public static bool QualifyClockDerivation(byte[] exchange) =>
        ClockDerivation.Qualify(Core.Codecs.Clocks.DecodeExchange(exchange)) == ClockDerivationOutcome.Consistent;

    [JSExport] public static void ClockDerivationQualificationMissed() => ClockDerivation.QualificationMissed();
    /// <summary>The derived startup correction and its uncertainty, which the ring installs under the initial epoch before the session is admitted.</summary>
    [JSExport] public static byte[] ClockDerivationStartupCorrection() =>
        Core.Codecs.Clocks.EncodeCorrection(ClockDerivation.StartupCorrection, ClockDerivation.Uncertainty, ClockDerivationOutcome.Consistent);

    /// <summary>An integral correction envelope, or no installation when the current mapping stands.</summary>
    [JSExport]
    public static byte[] CheckClockDerivation(byte[] exchange)
    {
        var outcome = ClockDerivation.Check(Core.Codecs.Clocks.DecodeExchange(exchange), out var correction);
        return outcome switch
        {
            ClockDerivationOutcome.Rederived or ClockDerivationOutcome.Slewed => Core.Codecs.Clocks.EncodeCorrection(correction, ClockDerivation.Uncertainty, outcome),
            ClockDerivationOutcome.Consistent or ClockDerivationOutcome.Inconclusive => [],
            _ => throw new InvalidOperationException("Unexpected clock derivation check outcome."),
        };
    }

    [JSExport] public static void AdoptClockDerivation(int epoch) => ClockDerivation.Adopt(DerivationEpoch(epoch));
    [JSExport] public static void ClockDerivationMissed() => ClockDerivation.Missed();
    /// <summary>Whether a running check's exchange is as narrow as the installed uncertainty; a wider one is retried within the check.</summary>
    [JSExport]
    public static bool ClockDerivationExchangeNarrow(byte[] exchange) =>
        ClockDerivation.IsNarrow(Core.Codecs.Clocks.DecodeExchange(exchange));
    [JSExport] public static void ClockDerivationRetried() => ClockDerivation.Retried();

    private static ClockDerivationEpoch DerivationEpoch(int epoch) => epoch >= 0 ? new((uint)epoch)
        : throw new ArgumentOutOfRangeException(nameof(epoch), epoch, "A clock derivation epoch is nonnegative.");

    private sealed class Installation : IWorkshopInstallation
    {
        public void Abort(CommandSequence owner) => ScheduleInstallation.Abort(owner);

        public void Retire() => ScheduleInstallation.Retire();

        public ValueTask Prepare(CommandSequence owner, WorkshopRead read, ICompiledScene construction, WorkshopGpuProfile profile, WorkshopSimulationPhase phase)
        {
            if (owner.Value == 0 || ScheduleInstallation.Pending)
                throw new InvalidOperationException("A schedule candidate is already owned.");
            var (endpoint, transition) = WorkshopSchedule.PrepareEndpoint(Executor.Pending, _commandTransition, phase,
                read, construction, Peer.Session, profile.Revision, Peer.Generation, new(checked(++_nextProjection)));
            try
            {
                if (WorkshopSchedule.IsAuthored(transition)) ReserveTicks(endpoint);
                ScheduleInstallation.Prepare(owner, endpoint, transition);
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
    /// one stays. A tick leaves out the compiled scene, which only an installation carries.</summary>
    private static void ReserveTicks(WorkshopResponse endpoint)
    {
        var room = (TickRingPreparation)ReserveTicks(Core.Codecs.Commands.EncodeResponse(endpoint with { Scene = null }).Length,
            WorkshopTickRing.Depth(endpoint.Scene!.Settings.SimulationRate));
        if (!ClosedSet.IsDefined(room)) throw new ArgumentException("Undefined tick ring preparation result.");
        if (room == TickRingPreparation.StorageUnavailable) throw new WorkshopInstallationException(WorkshopRejection.Capacity);
    }

    private static void CommitInstallation() =>
        ScheduleInstallation.Commit(Simulation.Profile, Trace, TraceSample, static _ => { });

    private static byte[] TraceSample()
    {
#if PLAYTEST
        return Device.DiagnosticCommitted;
#else
        return [];
#endif
    }
}
