using System.Buffers.Binary;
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
    private static CommandSequence _poseOwner;
    private static byte[] _preparedPoseIdentity = [];
    [JSImport("preparePose", "workshopGpu")] private static partial int PreparePose(byte[] identity, int bodies, int capacity);
    [JSImport("commitPose", "workshopGpu")] private static partial void CommitPose(byte[] identity);
    [JSImport("discardPose", "workshopGpu")] private static partial void DiscardPose(byte[] identity);
    private static ScheduleTransition? _commandTransition;
    [JSImport("scheduleControl", "workshopGpu")] private static partial void SendScheduleControl(byte[] bytes, int recipient);

    [JSExport] public static int[] ScheduleRoles() => [(int)WorkshopRuntimeRole.Browser, (int)WorkshopRuntimeRole.Animation];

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

    [JSExport]
    public static void QualifyClockDerivation(byte[] exchange) =>
        ClockDerivation.Qualify(Core.Codecs.Clocks.DecodeExchange(exchange));

    [JSExport] public static void ClockDerivationQualificationMissed() => ClockDerivation.QualificationMissed();
    /// <summary>The derived startup correction the ring installs under the initial epoch before the session is admitted.</summary>
    [JSExport] public static byte[] ClockDerivationStartupCorrection() => Core.Codecs.Clocks.EncodeCorrection(ClockDerivation.StartupCorrection, ClockDerivationOutcome.Consistent);

    /// <summary>An integral correction envelope, or no installation when the current mapping stands.</summary>
    [JSExport]
    public static byte[] CheckClockDerivation(byte[] exchange)
    {
        var outcome = ClockDerivation.Check(Core.Codecs.Clocks.DecodeExchange(exchange), out var correction);
        return outcome switch
        {
            ClockDerivationOutcome.Rederived or ClockDerivationOutcome.Slewed => Core.Codecs.Clocks.EncodeCorrection(correction, outcome),
            ClockDerivationOutcome.Consistent or ClockDerivationOutcome.Inconclusive => [],
            _ => throw new InvalidOperationException("Unexpected clock derivation check outcome."),
        };
    }

    [JSExport] public static void AdoptClockDerivation(int epoch) => ClockDerivation.Adopt(DerivationEpoch(epoch));
    [JSExport] public static void ClockDerivationMissed() => ClockDerivation.Missed();
    /// <summary>Whether a running check's exchange is narrow enough to be evidence; a wide one is retried within the check.</summary>
    [JSExport]
    public static bool ClockDerivationExchangeNarrow(byte[] exchange) =>
        Core.Clocks.IsNarrow(Core.Codecs.Clocks.DecodeExchange(exchange));
    [JSExport] public static void ClockDerivationRetried() => ClockDerivation.Retried();

    private static ClockDerivationEpoch DerivationEpoch(int epoch) => epoch >= 0 ? new((uint)epoch)
        : throw new ArgumentOutOfRangeException(nameof(epoch), epoch, "A clock derivation epoch is nonnegative.");

    private sealed class Installation : IWorkshopInstallation
    {
        public void Abort(CommandSequence owner)
        {
            if (_poseOwner != owner) return;
            DiscardCandidatePose();
            ScheduleInstallation.Abort(owner);
        }

        public void Retire()
        {
            DiscardCandidatePose();
            ScheduleInstallation.Retire();
        }

        public async ValueTask Prepare(CommandSequence owner, WorkshopRead read, ICompiledScene construction, WorkshopGpuProfile profile, WorkshopSimulationPhase phase)
        {
            if (owner.Value == 0 || ScheduleInstallation.Pending || _poseOwner.Value != 0)
                throw new InvalidOperationException("A schedule candidate is already owned.");
            var (endpoint, transition) = WorkshopSchedule.PrepareEndpoint(Executor.Pending, _commandTransition, phase,
                read, construction, Peer.Session, profile.Revision, Peer.Generation, new(checked(++_nextProjection)));
            try
            {
                PrepareCandidatePose(owner, read);
                await ScheduleInstallation.Prepare(owner, endpoint, transition);
            }
            catch (Exception error)
            {
                Abort(owner);
                if (error is WorkshopInstallationException or WorkshopStorageException or OutOfMemoryException) throw;
                throw new WorkshopInstallationException(error);
            }
        }
    }

    private static void PrepareCandidatePose(CommandSequence owner, WorkshopRead read)
    {
        _preparedPoseIdentity = new byte[16];
        BinaryPrimitives.WriteUInt64LittleEndian(_preparedPoseIdentity, owner.Value);
        BinaryPrimitives.WriteUInt64LittleEndian(_preparedPoseIdentity.AsSpan(8), read.Epoch.Value);
        _poseOwner = owner;
        var pose = (PosePublicationPreparation)PreparePose(_preparedPoseIdentity, read.Bodies.Count, Core.Codecs.Poses.Capacity(read.Bodies.Count));
        if (!Enum.IsDefined(pose)) throw new ArgumentException("Undefined pose preparation result.");
        if (pose == PosePublicationPreparation.StorageUnavailable)
            throw new WorkshopInstallationException(WorkshopRejection.Capacity);
    }

    private static void DiscardCandidatePose()
    {
        if (_poseOwner.Value == 0) return;
        DiscardPose(_preparedPoseIdentity);
        ClearCandidatePose();
    }

    private static void ClearCandidatePose()
    {
        _poseOwner = default;
        _preparedPoseIdentity = [];
    }

    [JSExport]
    public static void ScheduleResult(byte[] bytes, int sourceRole) =>
        ScheduleInstallation.Receive(bytes, (WorkshopRuntimeRole)sourceRole);

    private static Task CommitInstallation() =>
        ScheduleInstallation.Commit(Simulation.Profile, Trace, TraceSample, _ =>
        {
            CommitPose(_preparedPoseIdentity);
            ClearCandidatePose();
        });

    private static byte[] TraceSample()
    {
#if PLAYTEST
        return Device.DiagnosticCommitted;
#else
        return [];
#endif
    }
}
