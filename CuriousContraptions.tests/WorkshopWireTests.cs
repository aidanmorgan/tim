using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using Google.FlatBuffers;
using System.Buffers.Binary;
using CuriousContraptions.Gpu;
using Wire = CuriousContraptions.Wire;

namespace CuriousContraptions.Tests;

public sealed class WorkshopWireTests
{
    // The installed master derivation epoch of every reply below that does not exercise a re-derivation.
    private static readonly ClockDerivationEpoch Derived = new(0);
    public enum FaultTrigger { ProbeLimitReply, ElapsedReply, ElapsedService }

    // Story 9.4b (game-grade envelope): a recovery episode that cannot re-qualify recalibrates and continues. It never
    // throws or terminates the session; the lapse is a counted, typed ClockRecalibrated occurrence in the single
    // production build, and fresh calibration re-qualifies the mapping.
    [Theory]
    [InlineData(WorkshopRuntimeRole.Browser, FaultTrigger.ProbeLimitReply)]
    [InlineData(WorkshopRuntimeRole.Animation, FaultTrigger.ProbeLimitReply)]
    [InlineData(WorkshopRuntimeRole.Browser, FaultTrigger.ElapsedReply)]
    [InlineData(WorkshopRuntimeRole.Animation, FaultTrigger.ElapsedReply)]
    [InlineData(WorkshopRuntimeRole.Browser, FaultTrigger.ElapsedService)]
    [InlineData(WorkshopRuntimeRole.Animation, FaultTrigger.ElapsedService)]
    public void RecoveryLapseRecalibratesContinuesAndReportsExactContext(WorkshopRuntimeRole role, FaultTrigger trigger)
    {
        var (clock, lapse, now) = RecoveryFaultScenario(role, trigger);
        Assert.Equal(0UL, clock.Recalibrations);
        lapse();
        Assert.Equal(ClockMappingState.Expired, clock.State);
        Assert.False(clock.IsQualified);
        // A reply that settles the lapsed episode is still a genuine accepted interval: it seeds fresh calibration.
        Assert.Equal(trigger == FaultTrigger.ElapsedReply ? 1 : 0, clock.ValidProbeCount);
        Assert.Equal(2UL, clock.DisplayEpoch);
        Assert.Equal(1UL, clock.Recalibrations);
        var cause = trigger == FaultTrigger.ProbeLimitReply ? ClockRecalibrationCause.ProbeLimit : ClockRecalibrationCause.Elapsed;
        Assert.Equal(new ClockRecalibration(role, cause, 1, 2, new(now)), clock.LastRecalibration);
        var records = clock.Diagnostics.Snapshot();
        clock.Observe(new(now));
        Assert.Single(clock.Diagnostics.Snapshot());
        Assert.Equal(1UL, clock.Recalibrations);

        // Startup calibration re-qualifies the mapping in the same session (after any expired probe's lifetime).
        var restart = now + WorkshopClockMapping.ProbeLifetime + 1;
        var probes = 0;
        for (; clock.State != ClockMappingState.Ready; probes++)
        {
            Assert.True(probes < WorkshopClockMapping.ProbeCapacity, "requalifies within one full calibration");
            var sent = restart + probes * WorkshopClockMapping.StartupSpacing;
            var probe = clock.BeginProbe(new(sent))!.Value;
            Assert.Equal(ClockProbeOutcome.Accepted, clock.Receive(new(probe,
                new(sent + 50_000_000), new(sent + 50_000_000), new(sent + 100_000), Derived)).Outcome);
        }
        Assert.True(clock.TryMasterNow(new(restart + probes * WorkshopClockMapping.StartupSpacing), out _));
        Assert.Equal(1UL, clock.Recalibrations);

        var record = Assert.IsType<ClockRecalibrationDiagnostic>(Assert.Single(records));
        Assert.Equal(role, record.Peer.RequesterRole);
        Assert.Equal(cause, record.Cause);
        Assert.Equal(1UL, record.Count);
        Assert.Equal(ClockMappingState.Recovering, record.StateBefore);
        Assert.Equal(ulong.MaxValue, record.Peer.Session.Low);
        Assert.Equal(9007199254740993UL, record.Peer.Session.High);
        Assert.Equal(9007199254740995UL, record.Peer.Generation.Value);
        Assert.Equal(9007199254740997UL, record.Peer.RequesterGeneration.Value);
        Assert.Equal(now, record.At.Value);
        Assert.Equal(1UL, record.DisplayEpoch);
        Assert.Equal(8, record.Slots.Length);
        Assert.Equal(trigger == FaultTrigger.ElapsedService, record.Reply is null);
        Assert.Equal(trigger == FaultTrigger.ProbeLimitReply, record.Pending is null);
        const long origin = 9_007_199_254_740_993;
        Assert.Equal(origin + 320_000_000 + TooWideToRefresh, record.RecoveryStarted.Value);
        Assert.Equal(trigger == FaultTrigger.ProbeLimitReply ? 8 : 1, record.RecoverySends);
        var slot = Assert.Single(record.Slots, value => value.Sequence.Value == (trigger == FaultTrigger.ProbeLimitReply ? 17UL : 9UL));
        Assert.Equal(origin + (trigger == FaultTrigger.ProbeLimitReply ? 400_000_000 : 320_000_000) + TooWideToRefresh, slot.Receipt.Value);
        Assert.Equal(new ClockInterval(42_505_000, 50_200_000), slot.Interval);
        if (trigger != FaultTrigger.ElapsedService)
        {
            var reply = record.Reply!.Value;
            Assert.Equal(now, reply.RequesterReceived.Value);
            var master = origin + (trigger == FaultTrigger.ProbeLimitReply ? 450_000_000 : 380_000_000);
            Assert.Equal(master, reply.MasterReceived.Value);
            Assert.Equal(master, reply.MasterSent.Value);
            Assert.Equal(trigger == FaultTrigger.ProbeLimitReply ? 17UL : 10UL, reply.Probe.Sequence.Value);
            Assert.Equal(origin + (trigger == FaultTrigger.ProbeLimitReply ? 400_000_000 : 330_000_000), reply.Probe.RequesterSent.Value);
        }
        if (trigger != FaultTrigger.ProbeLimitReply)
        {
            Assert.Equal(10UL, record.Pending!.Value.Sequence.Value);
            Assert.Equal(origin + 330_000_000, record.Pending.Value.RequesterSent.Value);
        }
    }

    // Diagnostic delivery failure is visible in the journal and cannot interrupt recalibration.
    [Theory]
    [InlineData(WorkshopRuntimeRole.Browser)]
    [InlineData(WorkshopRuntimeRole.Animation)]
    public void RecalibrationDiagnosticDeliveryFailureLeavesTheMappingRecalibrated(WorkshopRuntimeRole role)
    {
        var diagnostics = new WorkshopDiagnostics(_ => throw new System.IO.IOException("Controlled diagnostic delivery failure."));
        var (clock, lapse, _) = RecoveryFaultScenario(role, FaultTrigger.ElapsedService, diagnostics);
        lapse();
        Assert.Equal(ClockMappingState.Expired, clock.State);
        Assert.Equal(1UL, clock.Recalibrations);
        Assert.Contains("Controlled diagnostic delivery failure.", diagnostics.Incomplete);
        Assert.IsType<ClockRecalibrationDiagnostic>(Assert.Single(diagnostics.Snapshot()));
    }

    /// <summary>A round trip that the mapping admits, but that would grow past its widest mapping before the next refresh.</summary>
    private const long TooWideToRefresh = 7_295_000;

    private static (WorkshopClockMapping Clock, Action Lapse, long Now) RecoveryFaultScenario(
        WorkshopRuntimeRole role, FaultTrigger trigger, WorkshopDiagnostics? diagnostics = null)
    {
        const long origin = 9_007_199_254_740_993;
        var clock = new WorkshopClockMapping(new(new(ulong.MaxValue, (ulong)origin),
            new((ulong)origin + 2), new(0), new((ulong)origin + 4), new(100_000), role), diagnostics);
        void Probe(long offset, long roundtrip = 0)
        {
            var sent = origin + offset;
            var probe = clock.BeginProbe(new(sent))!.Value;
            Assert.Equal(ClockProbeOutcome.Accepted, clock.Receive(new(probe,
                new(sent + 50_000_000), new(sent + 50_000_000), new(sent + roundtrip), Derived)).Outcome);
        }
        for (var i = 0; i < 8; i++) Probe(i * 10_000_000);
        Probe(320_000_000, TooWideToRefresh);
        Assert.Equal(ClockMappingState.Recovering, clock.State);
        if (trigger == FaultTrigger.ProbeLimitReply)
        {
            for (var i = 0; i < 7; i++) Probe(330_000_000 + i * 10_000_000, TooWideToRefresh);
            var probe = clock.BeginProbe(new(origin + 400_000_000))!.Value;
            var now = origin + 400_000_000 + TooWideToRefresh;
            return (clock, () => clock.Receive(new(probe, new(origin + 450_000_000),
                new(origin + 450_000_000), new(now), Derived)), now);
        }
        var pending = clock.BeginProbe(new(origin + 330_000_000))!.Value;
        var expired = origin + 320_000_000 + TooWideToRefresh + WorkshopClockMapping.RecoveryLifetime + 1;
        return (clock, trigger == FaultTrigger.ElapsedService
            ? () => clock.Observe(new(expired))
            : () => clock.Receive(new(pending, new(origin + 380_000_000),
                new(origin + 380_000_000), new(expired), Derived)), expired);
    }

    [Fact]
    public void PresentationDiagnosticBindsCadencePulseAndFullWidthTimeWithoutARecordCap()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var client = transport.Client;
        var sample = new WorkshopPresentationSample(default, null, new(default), PresentationQuality.AwaitingHistory,
            new(new(100), 1, 1, new(2), null, null, null));
        var scene = new PresentationScene(3, 70_000, 300, new(18_014_398_509_481_985, 1024), 0, 0, 0, 0, 0, 0, 1);
        for (var index = 0; index < 70; index++) client.RecordPresentation(sample, false, scene with { Frame = (ulong)index });
        var records = client.Observation.Diagnostics(client.Observation.Session, default).Value!
            .Select(receipt => receipt.Record).OfType<WorkshopPresentationDiagnostic>().ToArray();
        Assert.Equal(70, records.Length);
        Assert.Equal(0UL, records[0].Scene.Frame);
        Assert.Equal(69UL, records[^1].Scene.Frame);
        Assert.Equal(18_014_398_509_481_985UL, records[^1].Scene.SimulationTime.Ordinal);
        Assert.Equal(1024f, records[^1].Scene.SimulationTime.Phase);
        Assert.Equal(70_000u, records[^1].Scene.PositionWrites);
        Assert.Equal(300u, records[^1].Scene.PartCount);
        Assert.Equal(transport.Schedule.Revision, records[^1].Cadence);
        Assert.False(records[^1].Selected);
        Assert.Equal(PresentationQuality.AwaitingHistory, records[^1].Sample.Quality);
    }

    [Fact]
    public void MasterClockProjectionKeepsBothBoundsAndDoesNotAuthorizeAnEarlyPulse()
    {
        var peer = new WorkshopClockPeer(Session, new(1), new(25_000_000), new(1), new(100_000), WorkshopRuntimeRole.Browser);
        var clock = new WorkshopClockMapping(peer);
        for (var i = 0; i < 8; i++)
        {
            var sent = i * 10_000_000L;
            var probe = clock.BeginProbe(new(sent))!.Value;
            Assert.Equal(ClockProbeOutcome.Accepted,
                clock.Receive(new(probe, new(sent + 50_000_000), new(sent + 50_000_000), new(sent + 500_000), Derived)).Outcome);
        }
        Assert.True(clock.TryMasterNow(new(74_800_000), out var master));
        Assert.Equal((Int128)98_997_850, master.Lower);
        Assert.Equal((Int128)100_102_150, master.Upper);
        Assert.Equal(new PulseOrdinal(5), WorkshopPulse.Due(new(60, 1), new(checked((long)master.Lower))));
        Assert.Equal(new PulseOrdinal(6), WorkshopPulse.Due(new(60, 1), new(checked((long)master.Upper))));
        clock.Retire();
        Assert.Throws<InvalidOperationException>(() => clock.TryMasterNow(new(74_800_001), out _));
    }

    [Fact]
    public void MasterPeerAndProbeBindEveryRequesterAndAuthorityIdentity()
    {
        var peer = new WorkshopClockPeer(Session, new(9), new(50_000_000), new(7), new(100_000), WorkshopRuntimeRole.Animation);
        var probe = new ClockProbe(Session, peer.Generation, peer.RequesterGeneration, peer.RequesterRole, new(1), new(100_000_000));
        var bytes = WorkshopClockWire.EncodeProbe(probe, peer);
        Assert.Equal(80, bytes.Length);
        Assert.Equal(probe, WorkshopClockWire.DecodeProbe(bytes, peer));
        foreach (var offset in new[] { 8, 24, 32, 40, 56, 60 })
        {
            var corrupt = (byte[])bytes.Clone(); corrupt[offset] ^= 1;
            Assert.ThrowsAny<ArgumentException>(() => WorkshopClockWire.DecodeProbe(corrupt, peer));
        }
        var reply = WorkshopClockWire.EncodeReply(bytes, peer, new(150_000_000), new(150_000_000), new(7), 315_800);
        Assert.Throws<ArgumentException>(() => WorkshopClockWire.EncodeReply(bytes, peer, new(49_999_999), new(50_000_000), new(7), 0));
        var preOrigin = (byte[])reply.Clone();
        BinaryPrimitives.WriteInt64LittleEndian(preOrigin.AsSpan(80), 49_999_999);
        Assert.Throws<ArgumentException>(() => WorkshopClockWire.DecodeReply(preOrigin, peer, new(100_000_000)));
        var mapping = new WorkshopClockMapping(peer);
        Assert.Equal(probe, mapping.BeginProbe(new(100_000_000))!.Value);
        Assert.Throws<ArgumentException>(() => WorkshopClockWire.DecodeReply(preOrigin, peer, new(100_000_000)));
        Assert.Equal(probe, mapping.Pending!.Value);
        Assert.Equal(0, mapping.ValidProbeCount);
        Assert.Equal(ClockProbeOutcome.Accepted,
            mapping.Receive(WorkshopClockWire.DecodeReply(reply, peer, new(100_000_000))).Outcome);
        Assert.Equal(1, mapping.ValidProbeCount);
        Assert.Equal(104, reply.Length);
        Assert.Equal(new ClockReply(probe, new(150_000_000), new(150_000_000), new(100_000_000), new(7)) { DerivationUncertainty = 315_800 },
            WorkshopClockWire.DecodeReply(reply, peer, new(100_000_000)));
        Assert.Throws<ArgumentException>(() => WorkshopClockWire.DecodePeer(new byte[40]));
        var oldVersion = WorkshopClockWire.EncodePeer(peer);
        BinaryPrimitives.WriteUInt32LittleEndian(oldVersion, 2);
        Assert.Throws<ArgumentException>(() => WorkshopClockWire.DecodePeer(oldVersion));
    }

    private static WorkshopSchedule SharedSchedule() => WorkshopScheduleRules.Create(
        WorkshopCadenceSettings.Default(), new(2), new(1), new(1000), new(50_000_000),
        new(new(1), new(3), new(0), new(50_000_000), WorldPlayback.Running));

    [Fact]
    public void SharedScheduleCommitBindsIdentitiesRoutesAndReservedFields()
    {
        var schedule = SharedSchedule();
        var header = new ScheduleControlHeader(ScheduleControlKind.Commit, Session, new(1), new(2), new(3),
            WorkshopRuntimeRole.Simulation, WorkshopRuntimeRole.Browser);
        var bytes = new byte[WorkshopScheduleWire.HeaderBytes + WorkshopScheduleWire.ScheduleBytes];
        WorkshopScheduleWire.WriteCommit(header, schedule, bytes);
        Assert.Equal(schedule, WorkshopScheduleWire.ReadCommit(bytes, out var decoded));
        Assert.Equal(header, decoded);
        Assert.Equal(0u, BinaryPrimitives.ReadUInt32LittleEndian(bytes)); // Story 9A.1 (F.10): the former version word is zero padding
        foreach (var offset in new[] { 0, 60, 64 + 108, 64 + 120 })
        {
            var malformed = (byte[])bytes.Clone(); malformed[offset] = 1;
            Assert.Throws<ArgumentException>(() => WorkshopScheduleWire.ReadCommit(malformed, out _));
        }
        foreach (var offset in new[] { 24, 32, 40 })
        {
            var wrongIdentity = (byte[])bytes.Clone();
            BinaryPrimitives.WriteUInt64LittleEndian(wrongIdentity.AsSpan(offset), 99);
            Assert.Throws<ArgumentException>(() => WorkshopScheduleWire.ReadCommit(wrongIdentity, out _));
        }
        var wrongRoute = (byte[])bytes.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(wrongRoute.AsSpan(48), (uint)WorkshopRuntimeRole.Animation);
        Assert.Throws<ArgumentException>(() => WorkshopScheduleWire.ReadCommit(wrongRoute, out _));
        Assert.Throws<ArgumentException>(() => WorkshopScheduleWire.ReadCommit(bytes.AsSpan(0, bytes.Length - 1), out _));
        Assert.Throws<ArgumentException>(() => WorkshopScheduleWire.ReadCommit(new byte[bytes.Length + 1], out _));
        Assert.Throws<ArgumentException>(() => WorkshopScheduleWire.WriteCommit(header with { Revision = new(3) }, schedule, bytes));
        Assert.Equal(schedule, WorkshopScheduleWire.ReadCommit(bytes, out var retainedHeader));
        Assert.Equal(header, retainedHeader);
    }

    // One-way installation: no control flows from a consumer to the Simulation, and the former receipt kinds 2, 4 and 6 are
    // undefined controls, refused at the typed boundary.
    [Theory]
    [InlineData(2u, WorkshopRuntimeRole.Simulation, WorkshopRuntimeRole.Browser)]
    [InlineData(4u, WorkshopRuntimeRole.Simulation, WorkshopRuntimeRole.Animation)]
    [InlineData(6u, WorkshopRuntimeRole.Simulation, WorkshopRuntimeRole.Browser)]
    [InlineData(5u, WorkshopRuntimeRole.Browser, WorkshopRuntimeRole.Simulation)]
    [InlineData(5u, WorkshopRuntimeRole.Animation, WorkshopRuntimeRole.Simulation)]
    public void ScheduleControlsAreOnlySimulationToConsumer(uint kind, WorkshopRuntimeRole sender, WorkshopRuntimeRole recipient)
    {
        var abort = new ScheduleControlHeader(ScheduleControlKind.Abort, Session, new(1), new(2), new(3),
            WorkshopRuntimeRole.Simulation, WorkshopRuntimeRole.Browser);
        var bytes = new byte[WorkshopScheduleWire.HeaderBytes + WorkshopScheduleWire.AbortBytes];
        WorkshopScheduleWire.WriteHeader(abort, bytes.AsSpan(0, WorkshopScheduleWire.HeaderBytes));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(WorkshopScheduleWire.HeaderBytes), (uint)WorkshopRejection.Transport);
        Assert.Equal(abort, WorkshopScheduleWire.ReadHeader(bytes));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), kind);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(48), (uint)sender);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(52), (uint)recipient);
        Assert.Throws<ArgumentException>(() => WorkshopScheduleWire.ReadHeader(bytes));
        if (Enum.IsDefined((ScheduleControlKind)kind))
            Assert.Throws<ArgumentException>(() => (abort with { Sender = sender, Recipient = recipient }).Validate());
    }

    [Fact]
    public void ScheduleAdmissionRejectsUnreachableNextPulseAndUnadmittedDisplay()
    {
        var basis = SharedSchedule();
        var schedule = basis with { Settings = basis.Settings with { Presentation = PresentationCadence.AdmittedDisplay } };
        schedule.ValidateDisplay(new(60, 1));
        Assert.Throws<ArgumentException>(() => schedule.ValidateDisplay(new(60000, 1001)));
        var late = new MasterTimeNanoseconds(long.MaxValue);
        Assert.Throws<OverflowException>(() => WorkshopScheduleRules.Create(schedule.Settings, new(3), new(1), new(0),
            late, schedule.World));
        Assert.Throws<OverflowException>(() => WorkshopScheduleRules.Create(schedule.Settings, new(3), new(1), new(5_000_000),
            new(long.MaxValue - 10_000_000), schedule.World));
        var bytes = new byte[WorkshopScheduleWire.ScheduleBytes];
        WorkshopScheduleWire.WriteSchedule(basis, bytes);
        Assert.Throws<ArgumentException>(() => WorkshopScheduleWire.WriteSchedule(
            schedule with { FirstPresentation = new(1) }, bytes));
        Assert.Equal(basis, WorkshopScheduleWire.ReadSchedule(bytes));
    }

    [Fact]
    public void PhysicalDebtUsesUnclampedMasterElapsedAndStrictHundredMillisecondBoundary()
    {
        var schedule = SharedSchedule();
        Assert.False(schedule.ExceedsPhysicalDebt(new(0), new(150_000_000)));
        Assert.True(schedule.ExceedsPhysicalDebt(new(0), new(150_000_001)));
        Assert.Equal(new SimulationTick(3600), schedule.World.DueTick(schedule.Settings, new(31_050_000_000)));
        Assert.True(schedule.ExceedsPhysicalDebt(new(3599), new(31_050_000_000)));
        Assert.False((schedule with { World = schedule.World with { Playback = WorldPlayback.Paused } })
            .ExceedsPhysicalDebt(new(0), new(31_050_000_000)));
    }

    [Theory]
    [InlineData(90U, 11_111_111L, 11_111_112L, 0L)]
    [InlineData(144U, 6_944_444L, 6_944_445L, 0L)]
    [InlineData(90U, 11_111_111L, 11_111_112L, 3600L)]
    [InlineData(144U, 6_944_444L, 6_944_445L, 3600L)]
    public void SharedPulseUsesAbsoluteRationalDeadlines(uint frequency, long before, long first, long originSeconds)
    {
        var rate = new PulseRate(frequency, 1);
        var origin = originSeconds * 1_000_000_000;
        var pulse = (ulong)originSeconds * frequency;
        Assert.Equal(new PulseOrdinal(pulse), WorkshopPulse.Due(rate, new(origin + before)));
        Assert.Equal(new PulseOrdinal(pulse + 1), WorkshopPulse.Due(rate, new(origin + first)));
        Assert.Equal(new MasterTimeNanoseconds(origin + first), WorkshopPulse.Deadline(rate, new(pulse + 1)));
        Assert.Equal(new PulseOrdinal(frequency), WorkshopPulse.Due(rate, new(1_000_000_000)));
        Assert.Equal(new MasterTimeNanoseconds(1_000_000_000), WorkshopPulse.Deadline(rate, new(frequency)));
        Assert.NotEqual(first * frequency, WorkshopPulse.Deadline(rate, new(frequency)).Value);
    }

    [Fact]
    public void SharedPulseRejectsUnrepresentableDeadlinesAndStartsAfterTheInstall()
    {
        // 30 Hz pulses fall at 33.3 ms, 66.7 ms and 100 ms: the first pulse is the one after the installation instant.
        Assert.Equal(new PulseOrdinal(2), WorkshopPulse.FirstAfter(new(30, 1), new(50_000_000)));
        Assert.Equal(new PulseOrdinal(4), WorkshopPulse.FirstAfter(new(30, 1), new(100_000_000)));
        Assert.Equal(new MasterTimeNanoseconds(66_666_667), WorkshopPulse.Deadline(new(30, 1), new(2)));
        Assert.Throws<OverflowException>(() => WorkshopPulse.Deadline(new(30, 1), new(ulong.MaxValue)));
        Assert.Equal(new PulseOrdinal(2_213_609_288_845), WorkshopPulse.Due(new(240, 1), new(long.MaxValue)));
        Assert.Throws<ArgumentOutOfRangeException>(() => WorkshopPulse.Due(new(60, 1), new(-1)));
        Assert.Throws<ArgumentException>(() => WorkshopPulse.FromNative(new(99), new(100)));
        Assert.Equal(new MasterTimeNanoseconds(1), WorkshopPulse.FromNative(new(101), new(100)));
    }

    [Theory]
    [InlineData(SimulationCadence.Hz60, 8U, 1800UL)]
    [InlineData(SimulationCadence.Hz120, 4U, 3600UL)]
    [InlineData(SimulationCadence.Hz240, 2U, 7200UL)]
    public void ConfiguredCommitsCoverTheSamePhysicalRun(SimulationCadence cadence, uint substeps, ulong ticks)
    {
        var settings = WorkshopCadenceSettings.Default() with { Simulation = cadence };
        settings.Validate();
        Assert.Equal(substeps, settings.PhysicalStepsPerCommit);
        Assert.Equal(ticks, settings.RunTickLimit);
        Assert.Equal(14_400UL, ticks * substeps); // 30 s of 480 Hz physical steps at every cadence
        Assert.Equal(new MasterTimeNanoseconds(30_000_000_000),
            WorkshopPulse.Deadline(settings.SimulationRate, new(ticks)));
    }

    [Fact]
    public void WorldPauseLeavesAutonomousMasterPulsesAdvancingAndResumeWaitsAWholePeriod()
    {
        var settings = WorkshopCadenceSettings.Default();
        var projection = new WorkshopWorldProjection(new(1), new(1), new(0), new(100_000_000), WorldPlayback.Running);
        Assert.Equal(new SimulationTick(0), projection.DueTick(settings, new(108_333_333)));
        Assert.Equal(new SimulationTick(1), projection.DueTick(settings, new(108_333_334)));
        var paused = new WorkshopWorldProjection(new(1), new(2), new(7), new(200_000_000), WorldPlayback.Paused);
        Assert.Equal(new SimulationTick(7), paused.DueTick(settings, new(10_000_000_000)));
        Assert.Equal(new PulseOrdinal(600), WorkshopPulse.Due(settings.AnimationRate, new(10_000_000_000)));
        var resumed = paused with { Epoch = new(3), AnchorMaster = new(10_000_000_000), Playback = WorldPlayback.Running };
        Assert.Equal(new SimulationTick(7), resumed.DueTick(settings, new(10_008_333_333)));
        Assert.Equal(new SimulationTick(8), resumed.DueTick(settings, new(10_008_333_334)));
        Assert.Equal(new SimulationTick(3600), resumed.DueTick(settings, new(long.MaxValue)));
        Assert.Throws<ArgumentException>(() => resumed.DueTick(settings, new(9_999_999_999)));
        Assert.Throws<ArgumentException>(() => (paused with { Playback = WorldPlayback.Completed }).Validate(settings));
    }

    [Fact]
    public void PauseSurvivesACommittedTickButNeverAChangedGenerationOrProjection()
    {
        var command = new WorkshopCommand(new(7), WorkshopCommandKind.Pause, new(3), default, null,
            RevisionKind: ExpectedRevisionKind.Any, Session: Session, Cadence: new(2), Projection: new(4));
        var decoded = WorkshopWireFlatBuffers.DecodeCommand(WorkshopWireFlatBuffers.EncodeCommand(command));
        Assert.True(decoded.Matches(new(3), new(42), Session, new(2), new(4)));
        Assert.False(decoded.Matches(new(4), new(42), Session, new(2), new(4)));
        Assert.False(decoded.Matches(new(3), new(42), new(99, 100), new(2), new(4)));
        Assert.False(decoded.Matches(new(3), new(42), Session, new(3), new(4)));
        Assert.False(decoded.Matches(new(3), new(42), Session, new(2), new(5)));
        var exact = decoded with { RevisionKind = ExpectedRevisionKind.Exact, Revision = new(41) };
        Assert.False(exact.Matches(new(3), new(42), Session, new(2), new(4)));
    }

    [Fact]
    public void ActiveDefaultsUse120SimulationAnd60AnimationPresentationWithoutDisplayRateAuthority()
    {
        var settings = WorkshopCadenceSettings.Default();
        Assert.Equal(SimulationCadence.Hz120, settings.Simulation);
        Assert.Equal(AnimationCadence.Hz60, settings.Animation);
        Assert.Equal(PresentationCadence.Hz60, settings.Presentation);
        Assert.Equal(new PulseRate(60, 1), settings.PresentationRate);
        var schedule = WorkshopScheduleRules.Create(settings, new(1), new(1), new(0), new(0),
            new(new(1), new(1), new(0), new(0), WorldPlayback.Building));
        schedule.ValidateDisplay(new(144, 1));
        Assert.Equal(new MasterTimeNanoseconds(16_666_667), WorkshopPulse.Deadline(settings.PresentationRate, schedule.FirstPresentation));
        // Future internal configuration remains typed; it does not mutate the active default.
        (settings with { Animation = AnimationCadence.Hz90 }).Validate();
        Assert.Equal(settings, WorkshopCadenceSettings.Default());
    }

    [Fact]
    public void SettingsBoundaryRejectsNoncanonicalRatiosUnknownEnumsAndPadding()
    {
        var settings = WorkshopCadenceSettings.Default() with { Presentation = PresentationCadence.AdmittedDisplay, PresentationRate = new(60000, 1001) };
        var bytes = new byte[WorkshopCadenceWire.ByteLength];
        WorkshopCadenceWire.Write(settings, bytes);
        Assert.Equal(settings, WorkshopCadenceWire.Read(bytes));
        Assert.Equal((uint)settings.Simulation, BinaryPrimitives.ReadUInt32LittleEndian(bytes));
        Assert.Throws<ArgumentException>(() => new PulseRate(120, 2).Validate());
        Assert.Throws<ArgumentException>(() => new PulseRate(29, 1).Validate());
        Assert.Throws<ArgumentException>(() => new PulseRate(241, 1).Validate());
        Assert.Throws<ArgumentException>(() => new PulseRate(0, 0).Validate());
        Assert.Throws<ArgumentException>(() => (settings with { Presentation = PresentationCadence.Hz60 }).Validate());
        Assert.Throws<ArgumentException>(() => (settings with { Simulation = (SimulationCadence)99 }).Validate());
        Assert.Throws<ArgumentException>(() => (settings with { Physical = (PhysicalStepProfile)0 }).Validate());
        Assert.Throws<ArgumentException>(() => (settings with { Animation = (AnimationCadence)99 }).Validate());
        Assert.Throws<ArgumentException>(() => (settings with { Presentation = (PresentationCadence)99 }).Validate());
        foreach (var offset in new[] { 0, 28 }) // an unknown simulation cadence, then the padding word
        {
            var malformed = (byte[])bytes.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(malformed.AsSpan(offset), 99);
            Assert.Throws<ArgumentException>(() => WorkshopCadenceWire.Read(malformed));
        }
        Assert.Throws<ArgumentException>(() => WorkshopCadenceWire.Read(new byte[31]));
        Assert.Throws<ArgumentException>(() => WorkshopCadenceWire.Read(new byte[33]));
        Assert.Throws<ArgumentException>(() =>
            WorkshopCadenceWire.Write(settings with { Simulation = (SimulationCadence)99 }, bytes));
        Assert.Equal(settings, WorkshopCadenceWire.Read(bytes));
    }

    private static readonly WorkshopCadenceSettings Settings = WorkshopCadenceSettings.Default();
    private static readonly WorkshopGpuProfile Profile = new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1));
    private static readonly RuntimeSessionId Session = new(0x20000000000001, ulong.MaxValue);
    // Typed protocol fixture, not a numerical solver: one declared constant-motion interval.
    private static WorkshopRead Described(WorkshopRead read)
    {
        var bytes = new byte[PhysicsMotionRead.ByteLength(read.Bodies.Count)];
        if (read.Tick.Value != 0)
        {
            var last = checked((uint)(read.Tick.Value * Profile.Substeps)); var first = last - Profile.Substeps;
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(PhysicsMotionRead.CountOffset), checked((uint)read.Bodies.Count * Profile.Substeps));
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(PhysicsMotionRead.SubstepsOffset), Profile.Substeps);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(PhysicsMotionRead.FirstOrdinalOffset), first);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(PhysicsMotionRead.LastOrdinalOffset), last);
            for (var bodyIndex = 0; bodyIndex < read.Bodies.Count; bodyIndex++)
            for (uint step = 0; step < Profile.Substeps; step++)
            {
                var value = read.Bodies[bodyIndex]; var body = value.Body;
                var pieceIndex = checked(bodyIndex * (int)Profile.Substeps + (int)step);
                var piece = bytes.AsSpan(PhysicsMotionRead.HeaderBytes + pieceIndex * PhysicsMotionRead.PieceBytes, PhysicsMotionRead.PieceBytes);
                BinaryPrimitives.WriteUInt32LittleEndian(piece[PhysicsMotionRead.StartOrdinalOffset..], first + step);
                BinaryPrimitives.WriteUInt32LittleEndian(piece[PhysicsMotionRead.EndOrdinalOffset..], first + step + 1);
                BinaryPrimitives.WriteUInt64LittleEndian(piece[PhysicsMotionRead.OwnerOffset..], body.Id.Value);
                BinaryPrimitives.WriteInt32LittleEndian(piece[PhysicsMotionRead.CellOffset..], body.Cell.X);
                BinaryPrimitives.WriteInt32LittleEndian(piece[(PhysicsMotionRead.CellOffset + 4)..], body.Cell.Y);
                BinaryPrimitives.WriteInt32LittleEndian(piece[(PhysicsMotionRead.CellOffset + 8)..], body.Cell.Z);
                const int c = PhysicsMotionRead.CentreRemainderOffset, r = PhysicsMotionRead.RotationOffset;
                F(piece,c,body.Local.X); F(piece,c+4,body.Local.Y); F(piece,c+8,body.Local.Z);
                var q = value.Rotation;
                F(piece,r,q.X); F(piece,r+PhysicsGpuAbi.RotationYOffset,q.Y); F(piece,r+PhysicsGpuAbi.RotationZOffset,q.Z);
                F(piece,r+PhysicsGpuAbi.RotationWOffset,q.W);
                static void F(Span<byte> target, int offset, float number) => BinaryPrimitives.WriteSingleLittleEndian(target[offset..], number);
                const int v = PhysicsMotionRead.VelocityOffset, w = PhysicsMotionRead.AngularVelocityOffset;
                F(piece,v,body.Velocity.X); F(piece,v+4,body.Velocity.Y); F(piece,v+8,body.Velocity.Z);
                F(piece,w,value.AngularVelocity.X); F(piece,w+4,value.AngularVelocity.Y); F(piece,w+8,value.AngularVelocity.Z);
            }
        }
        return read with { Motion = PhysicsMotionRead.Decode(bytes, read.Bodies, read.Tick) };
    }

    [Fact]
    public void MotionPiecesAdmitTheWorkerAngularClampAndRejectBeyondIt()
    {
        // The worker clamps |omega| below 128 rad/s; the piece decode must admit 100 rad/s and reject (100,100,0) ≈ 141 rad/s.
        var body = new CanonicalBody(new(1), 1, 1, new(0, 9, 0), default, default);
        var read = new WorkshopRead(new(1), new(1), new(1), new(new[] { new PhysicsBodyRead(body, CanonicalRotation.Identity, new(100f, 0f, 0f), default, BodySleepPhase.Awake) }));
        var described = Described(read);
        Assert.Equal((int)Profile.Substeps, described.Motion!.Count);
        var bytes = described.Motion.Bytes.ToArray();
        for (var i = 0; i < Profile.Substeps; i++)
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(PhysicsMotionRead.HeaderBytes + i * PhysicsMotionRead.PieceBytes +
                PhysicsMotionRead.AngularVelocityOffset + 4), 100f);
        Assert.Throws<ArgumentException>(() => PhysicsMotionRead.Decode(bytes, read.Bodies, read.Tick));
    }

    [Theory]
    [InlineData(PhysicsMotionRead.VelocityOffset, 64f, true)]
    [InlineData(PhysicsMotionRead.VelocityOffset, 64.0001f, false)]
    [InlineData(PhysicsMotionRead.VelocityOffset, float.NaN, false)]
    [InlineData(PhysicsMotionRead.AngularVelocityOffset, 128f, true)]
    [InlineData(PhysicsMotionRead.AngularVelocityOffset, float.PositiveInfinity, false)]
    public void MotionPieceVelocityIsF32AtItsEnvelope(int offset, float value, bool accepted)
    {
        var body = new CanonicalBody(new(1), 1, 1, new(0, 9, 0), default, default);
        var read = new WorkshopRead(new(1), new(1), new(1), new(new[] { new PhysicsBodyRead(body, CanonicalRotation.Identity, default, default, BodySleepPhase.Awake) }));
        var bytes = Described(read).Motion!.Bytes.ToArray();
        for (var i = 0; i < Profile.Substeps; i++)
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(PhysicsMotionRead.HeaderBytes + i * PhysicsMotionRead.PieceBytes + offset), value);
        if (accepted) PhysicsMotionRead.Decode(bytes, read.Bodies, read.Tick);
        else Assert.Throws<ArgumentException>(() => PhysicsMotionRead.Decode(bytes, read.Bodies, read.Tick));
    }


    [Fact]
    public void OpaquePresentationPreparationsRejectForeignOwnersImplementationsAndStaleCommitsAtomically()
    {
        var core = RuntimeTestServices.Core;
        var response = new WorkshopResponse(new(1), WorkshopResponseKind.Acknowledgement,
            new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), WorkshopSimulationPhase.Building,
            Stamped(new(new(1), default, new(0), default, new(1))), Session, default, new(1), new(1), new(1));
        var cursor = core.CreateClientCursor(Session);
        var otherCursor = core.CreateClientCursor(Session);
        var prepared = cursor.PrepareInstallation(response);
        var stale = cursor.PrepareInstallation(response);
        Assert.Throws<InvalidOperationException>(() => otherCursor.Commit(prepared));
        Assert.Throws<InvalidOperationException>(() => cursor.Commit(new ForeignCursorPreparation(response)));
        Assert.Equal(0UL, cursor.Revision.Value);
        Assert.Equal(0UL, otherCursor.Revision.Value);
        cursor.Commit(prepared);
        Assert.Equal(response.Read.Revision, cursor.Revision);
        Assert.Throws<InvalidOperationException>(() => cursor.Commit(stale));
        Assert.Equal(response.Read.Revision, cursor.Revision);

        var schedule = core.Scheduling.Create(Settings, new(1), new(1), default, new(100_000_000),
            new(new(1), new(1), default, new(100_000_000), WorldPlayback.Building));
        var history = core.CreatePoseHistory();
        var otherHistory = core.CreatePoseHistory();
        var install = history.PrepareInstall(schedule, response, null, 1);
        var oldInstall = history.PrepareInstall(schedule, response, null, 1);
        Assert.Throws<InvalidOperationException>(() => otherHistory.Commit(install));
        Assert.Throws<InvalidOperationException>(() => history.Commit(new ForeignHistoryPreparation()));
        Assert.Equal(0, history.Count);
        Assert.Equal(0, otherHistory.Count);
        history.Commit(install);
        Assert.Equal(1, history.Count);
        Assert.Equal(response, history.Latest);
        Assert.Throws<InvalidOperationException>(() => history.Commit(oldInstall));
        Assert.Equal(response, history.Latest);
        var retired = otherHistory.PrepareInstall(schedule, response, null, 1);
        otherHistory.Retire();
        Assert.Throws<InvalidOperationException>(() => otherHistory.Commit(retired));
        Assert.Equal(0, otherHistory.Count);
        Assert.Equal(PresentationQuality.Retired, otherHistory.Quality);
    }

    private sealed record ForeignCursorPreparation(WorkshopResponse Response) : ICursorPreparation
    {
        public bool Applicable => true;
    }
    private sealed class ForeignHistoryPreparation : IPoseHistoryPreparation;

    private static PhysicsBodyReadSet Bodies(CanonicalBody body) =>
        new(new[] { new PhysicsBodyRead(body, CanonicalRotation.Identity, default, default, BodySleepPhase.Awake) });
    private static WorkshopGenericInstance OnlyBall(WorkshopConstruction construction) =>
        construction.Instances.OfType<WorkshopGenericInstance>().Single(instance => !construction.Instances.Identities.BodyClasses(instance.Id).IsEmpty);
    private static PhysicsBodyRead NamedBody(byte[] bytes, GpuBodyId id)
    {
        Assert.True(PhysicsGpuAbi.ReadDynamicBodies(bytes).TryGet(id, out var body));
        return body;
    }

    private static WorkshopRead Stamped(WorkshopRead read) => Described(read with { Capture = new(WorkshopClockDomain.SimulationMonotonic,
        new(1), new(100_000_000), new(100_000)) });
    private static bool AdmitRead(WorkshopClientCursor cursor, WorkshopResponse response)
    {
        var candidate = cursor.PrepareRead(response); cursor.Commit(candidate); return candidate.Applicable;
    }
    private static WorkshopDelivery AdmitAcknowledgement(WorkshopClientCursor cursor, WorkshopCommand command,
        WorkshopResponse response, ulong order, bool disposed)
    {
        var candidate = cursor.PrepareAcknowledgement(command, response, order, disposed);
        cursor.Commit(candidate); return new(response, candidate.Applicable);
    }
    private static WorkshopConstruction Construction => new(new(2), Settings, new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(0x20000000000001), 0, 4, 0, 0, 0, 0, 1)));


    [Fact]
    public void IsolatedNativeProfileRoundTripsAndRejectsOldOrUnprovenDeclarations()
    {
        var peer = new WorkshopClockPeer(Session, new(ulong.MaxValue), new(0), new(1), new(100_000), WorkshopRuntimeRole.Browser);
        var bytes = WorkshopClockWire.EncodePeer(peer);
        Assert.Equal(peer, WorkshopClockWire.DecodePeer(bytes));
        // Story 9A.1 (F.10): the leading word is zero padding, and any other value (the retired 1, 3 or 4 included) rejects.
        Assert.Equal(0U, BinaryPrimitives.ReadUInt32LittleEndian(bytes));
        Assert.Equal(NativeClockProfile.IsolatedWitnessedPerformanceNow,
            (NativeClockProfile)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)));
        foreach (var leading in new uint[] { 1, 3, 4 })
        {
            var padded = (byte[])bytes.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(padded, leading);
            Assert.Throws<ArgumentException>(() => WorkshopClockWire.DecodePeer(padded));
        }
        var oldProfile = (byte[])bytes.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(oldProfile.AsSpan(4), 1);
        Assert.Throws<ArgumentException>(() => WorkshopClockWire.DecodePeer(oldProfile));
        var unknown = (byte[])bytes.Clone();
        BinaryPrimitives.WriteUInt64LittleEndian(unknown.AsSpan(48), 100_001);
        Assert.Throws<ArgumentOutOfRangeException>(() => WorkshopClockWire.DecodePeer(unknown));
        Assert.Throws<ArgumentException>(() => WorkshopClockWire.EncodePeer(peer with { Uncertainty = new(99_999) }));
    }

    [Fact]
    public void RecoveryKeepsUsableCommittedHistoryAndAdvancesTheDisplay()
    {
        var peer = new WorkshopClockPeer(Session, new(1), new(0), new(1), new(100_000), WorkshopRuntimeRole.Browser);
        var clock = new WorkshopClockMapping(peer);
        void Probe(long sent, long roundtrip = 0)
        {
            var probe = clock.BeginProbe(new(sent))!.Value;
            Assert.Equal(ClockProbeOutcome.Accepted,
                clock.Receive(new(probe, new(sent + 50_000_000), new(sent + 50_000_000), new(sent + roundtrip), Derived)).Outcome);
        }
        for (var i = 0; i < 8; i++) Probe(i * 10_000_000);
        var history = new WorkshopPoseHistory();
        void Admit(ulong tick, long browserTime, PresentationBoundary boundary)
        {
            var capture = new WorkshopClockStamp(WorkshopClockDomain.SimulationMonotonic, peer.Generation,
                new(browserTime + 50_000_000), new(100_000));
            Assert.True(clock.TryMap(capture, new(browserTime), out var mapped));
            var response = new WorkshopResponse(new(0), WorkshopResponseKind.Read,
                new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), WorkshopSimulationPhase.Running,
                Described(new(new(1), new(tick), new(tick), Bodies(new CanonicalBody(new(1), 1, tick, new(0, 10 - (int)tick, 0), default, default)),
                    new(tick + 1), capture)), peer.Session, new(tick + 1), new(1), new(1), new(1));
            if (boundary == PresentationBoundary.Run)
            {
                var schedule = WorkshopScheduleRules.Create(Settings, new(1), peer.Generation, peer.MasterOrigin,
                    new(browserTime + 50_000_000),
                    new(new(1), new(1), new(tick), new(browserTime + 50_000_000), WorldPlayback.Running));
                history.Commit(history.PrepareInstall(schedule, response, mapped, clock.DisplayEpoch));
            }
            else history.Commit(history.Prepare(response, mapped, clock.DisplayEpoch));
        }
        Admit(0, 319_000_000, PresentationBoundary.Run);
        Assert.True(history.TryPresent(new(319_000_000), new(369_000_000), clock, out _));
        var epoch = clock.DisplayEpoch;
        Probe(320_000_000, TooWideToRefresh);
        Assert.Equal(ClockMappingState.Recovering, clock.State);
        Admit(1, 328_000_000, PresentationBoundary.Continuous);
        Admit(2, 336_000_000, PresentationBoundary.Continuous);
        Assert.True(history.TryPresent(new(351_000_000), new(401_000_000), clock, out var presented));
        Assert.Equal(PresentationQuality.Interpolated, presented.Quality);
        Assert.Equal(1UL, presented.Evidence.Before!.Value.Tick.Value);
        Assert.Equal(2UL, presented.Evidence.After!.Value.Tick.Value);
        Assert.Equal(epoch, clock.DisplayEpoch);
        Assert.Equal(ClockMappingState.Recovering, clock.State);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void InstalledRunKeepsPhysicalCaptureAndProjectsNewAnchorRegardlessOfAckOrder(bool ackFirst, bool faultBeforeTick)
    {
        var peer = new WorkshopClockPeer(new(11, 23), new(1), new(0), new(1), new(0), WorkshopRuntimeRole.Browser);
        var clock = new WorkshopClockMapping(peer);
        for (var i = 0; i < 8; i++)
        {
            var time = new MonotonicNanoseconds(i * 10_000_000);
            var probe = clock.BeginProbe(time)!.Value;
            clock.Receive(new(probe, time, time, time, Derived));
        }
        var history = new WorkshopPoseHistory();
        var cursor = new WorkshopClientCursor(peer.Session);
        WorkshopResponse Response(ulong sequence, WorkshopResponseKind kind, ulong tick, ulong revision,
            long captured, WorkshopSimulationPhase phase, ulong publication = 0) =>
            new(new(sequence), kind, new(phase == WorkshopSimulationPhase.Faulted ? WorkshopCommandOutcome.Faulted : WorkshopCommandOutcome.Applied,
                phase == WorkshopSimulationPhase.Faulted ? WorkshopRejection.Capacity : WorkshopRejection.None), phase,
                Described(new(new(1), new(tick), new(tick), Bodies(new CanonicalBody(new(1), 1, tick, new(0, 10 - (int)tick, 0), default, default)),
                    new(revision), new(WorkshopClockDomain.SimulationMonotonic, new(1), new(captured), new(0)))),
                peer.Session, new(publication), new(1), new(1), new(phase == WorkshopSimulationPhase.Building ? 1UL : 2UL));
        void Admit(WorkshopResponse response, PresentationBoundary boundary)
        {
            var stamp = response.Read.Capture!.Value.Time;
            var mapped = new MappedCapture(new(stamp.Value, stamp.Value), stamp, new(8));
            if (boundary is PresentationBoundary.Seed or PresentationBoundary.Run)
            {
                var playback = boundary == PresentationBoundary.Seed ? WorldPlayback.Building : WorldPlayback.Running;
                var at = boundary == PresentationBoundary.Seed ? 100_000_000L : 300_000_000L;
                var schedule = WorkshopScheduleRules.Create(Settings, new(1), peer.Generation, peer.MasterOrigin,
                    new(at), new(new(1), response.Projection, response.Read.Tick, new(at), playback));
                history.Commit(history.PrepareInstall(schedule, response, mapped, 1));
            }
            else history.Commit(history.Prepare(response, mapped, 1));
        }
        var building = Response(1, WorkshopResponseKind.Acknowledgement, 0, 1, 100_000_000, WorkshopSimulationPhase.Building);
        var initialized = new WorkshopCommand(new(1), WorkshopCommandKind.Initialize, new(1), default, CompiledSceneFixture.Compile(new(new(1), Settings, WorkshopInstances.Empty)), Session: peer.Session);
        cursor.Commit(cursor.PrepareAcknowledgement(initialized, building, 0, false));
        Admit(building, PresentationBoundary.Seed);
        Assert.True(history.TryPresent(new(100_000_000), new(100_000_000), clock, out _));
        var command = new WorkshopCommand(new(2), WorkshopCommandKind.Run, cursor.Epoch, cursor.Revision, null, Session: peer.Session, Cadence: new(1), Projection: new(1));
        var order = cursor.ReadOrder;
        var run = Response(2, WorkshopResponseKind.Acknowledgement, 0, 2, 100_000_000, WorkshopSimulationPhase.Running);
        Admit(run, PresentationBoundary.Run); // Schedule commit precedes S publication and the command ACK.
        if (ackFirst)
        {
            var prepared = cursor.PrepareAcknowledgement(command, run, order, false);
            Assert.True(prepared.Applicable); cursor.Commit(prepared);
            Assert.True(history.TryPresent(new(300_000_000), new(300_000_000), clock, out var seed));
            Assert.Equal(100_000_000, seed.Evidence.Before!.Value.Capture.Time.Value);
        }
        var first = faultBeforeTick
            ? Response(0, WorkshopResponseKind.Read, 0, 3, 100_000_000, WorkshopSimulationPhase.Faulted, 1)
            : Response(0, WorkshopResponseKind.Read, 1, 3, 308_000_000, WorkshopSimulationPhase.Running, 1);
        cursor.Commit(cursor.PrepareRead(first)); Admit(first, PresentationBoundary.Continuous);
        if (!ackFirst)
        {
            var oldAck = cursor.PrepareAcknowledgement(command, run, order, false);
            Assert.False(oldAck.Applicable);
            Assert.Equal(faultBeforeTick ? 1 : 2, history.Count);
        }
        var selected = history.TryPresent(new(316_000_000), new(316_000_000), clock, out var held);
        Assert.Equal(!ackFirst && !faultBeforeTick, selected);
        if (selected)
        {
            // The schedule is installed independently of command ACK order. This branch
            // has not yet consumed its Run seed; the old physical capture is retained.
            Assert.Equal(PresentationQuality.Terminal, held.Quality);
            Assert.Equal(0UL, held.Evidence.Before!.Value.Tick.Value);
            Assert.Equal(100_000_000, held.Evidence.Before.Value.Capture.Time.Value);
            Assert.Equal(default, held.SimulationTime.Time);
            Assert.False(history.TryPresent(new(316_000_000), new(316_000_000), clock, out _));
        }
        if (faultBeforeTick)
        {
            Assert.Equal(PresentationQuality.Faulted, held.Quality);
            Assert.Equal(0, held.Bodies.Count); Assert.Null(held.Evidence.Before); Assert.Null(held.Evidence.After);
            Assert.Equal(100_000_000, held.Evidence.Latest!.Value.Capture.Time.Value);
            return;
        }
        var second = Response(0, WorkshopResponseKind.Read, 2, 4, 316_000_000, WorkshopSimulationPhase.Running, 2);
        cursor.Commit(cursor.PrepareRead(second)); Admit(second, PresentationBoundary.Continuous);
        Assert.True(history.TryPresent(new(329_000_000), new(329_000_000), clock, out var presented));
        Assert.Equal(1UL, presented.Evidence.Before!.Value.Tick.Value);
        Assert.Equal(2UL, presented.Evidence.After!.Value.Tick.Value);
        Assert.True(presented.Evidence.Before.Value.Capture.Time.Value >= 300_000_000);
    }

    [Fact]
    public void RejectedConstructionReadValidatesAgainstCurrentAdmittedPose()
    {
        // This is an admitted-world check; the shared codec fixture deliberately uses a wider ID domain.
        var current = Construction with { Instances = new(OnlyBall(Construction) with { Id = new(1) }) };
        var ball = OnlyBall(current);
        var read = Stamped(new(new(1), new(0), new(0), Bodies(new CanonicalBody(ball.Id, 1, 0, ball.Cell, ball.Local, default))));
        var proposed = current.WithInstance(RuntimeTestServices.Bundle, ball with { Cell = new(32, 64, 0) }) with { Revision = new(3) };
        var currentScene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, current, new(Session.Low, Session.High));
        var proposedScene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, proposed, new(Session.Low, Session.High));
        read.Bodies.ValidateScene(currentScene, read.Epoch, read.Tick, read.PhysicalRevision);
        Assert.Throws<ArgumentException>(() => read.Bodies.ValidateScene(proposedScene, read.Epoch, read.Tick, read.PhysicalRevision));
        Assert.Equal(ball.Cell, read.Bodies[0].Body.Cell);
    }

    // Story 9.4b deleted the device-loss path: its retired wire value 6 is undefined and rejects in both response
    // decoders, while the faults that remain decode (positive control).
    [Theory]
    [InlineData((byte)6, false)]
    [InlineData((byte)WorkshopRejection.Capacity, true)]
    [InlineData((byte)WorkshopRejection.Transport, true)]
    public void TheRetiredDeviceLossRejectionIsUndefinedOnTheWire(byte reason, bool admitted)
    {
        // Built through the schema: the encoder never writes an undefined reason, so the decoder is probed directly.
        var builder = new Google.FlatBuffers.FlatBufferBuilder(128);
        var sessionBytes = new byte[RuntimeSessionId.ByteLength]; Session.WriteTo(sessionBytes);
        var session = CuriousContraptions.Wire.WorkshopResponse.CreateSessionVectorBlock(builder, sessionBytes);
        CuriousContraptions.Wire.WorkshopResponse.StartWorkshopResponse(builder);
        CuriousContraptions.Wire.WorkshopResponse.AddSequence(builder, 1);
        CuriousContraptions.Wire.WorkshopResponse.AddKind(builder, CuriousContraptions.Wire.ResponseKind.Acknowledgement);
        CuriousContraptions.Wire.WorkshopResponse.AddOutcome(builder, CuriousContraptions.Wire.CommandOutcome.Faulted);
        CuriousContraptions.Wire.WorkshopResponse.AddReason(builder, reason);
        CuriousContraptions.Wire.WorkshopResponse.AddPhase(builder, CuriousContraptions.Wire.SimulationPhase.Faulted);
        CuriousContraptions.Wire.WorkshopResponse.AddSession(builder, session);
        CuriousContraptions.Wire.WorkshopResponse.AddPhysicalCommit(builder,
            CuriousContraptions.Wire.PhysicalCommitRevisionRecord.CreatePhysicalCommitRevisionRecord(builder, 0));
        builder.FinishSizePrefixed(CuriousContraptions.Wire.WorkshopResponse.EndWorkshopResponse(builder).Value, WorkshopWireFlatBuffers.FileIdentifier(CuriousContraptions.Wire.WireRootIdentifier.WorkshopResponse));
        var binary = builder.SizedByteArray();
        Assert.Equal(admitted, Record.Exception(() => WorkshopWireFlatBuffers.DecodeResponse(binary)) is null);
        if (!admitted) Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(binary));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UndefinedResponseKindWithZeroIdentitiesRefusesBeforeReadAdmission(bool missingMotion)
    {
        var tick = new SimulationTick(missingMotion ? 1UL : 0UL);
        var canonical = ResponseHeaderProbe(Wire.ResponseKind.Acknowledgement, new(1), tick);
        if (missingMotion)
        {
            var fault = Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(canonical));
            Assert.Equal(WireFaultReason.MissingField, fault.Reason);
        }
        else
        {
            var response = WorkshopWireFlatBuffers.DecodeResponse(canonical);
            Assert.Equal(WorkshopResponseKind.Acknowledgement, response.Kind);
            Assert.Equal(new CommandSequence(1), response.Sequence);
            Assert.Equal(default(PublicationSequence), response.Publication);
            Assert.Equal(Session, response.Session);
            Assert.Equal(new(WorkshopCommandOutcome.Faulted, WorkshopRejection.InvalidRead), response.Result);
            Assert.Equal(new SimulationEpoch(1), response.Read.Epoch);
            Assert.Equal(tick, response.Read.Tick);
            Assert.True(response.Read.PhysicalRevision.IsAdmission);
        }

        // Both identities are zero, so only the undefined discriminant makes this header invalid.
        var undefined = ResponseHeaderProbe((Wire.ResponseKind)byte.MaxValue, default, tick);
        var refusal = Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(undefined));
        Assert.Equal(WireFaultReason.OutOfRange, refusal.Reason);
    }

    [Fact]
    public void CanonicalAcknowledgementRefusesInvalidReadyTimerProvenance()
    {
        var frame = ResponseHeaderProbe(Wire.ResponseKind.Acknowledgement, new(1), default, invalidTimer: true);
        var refusal = Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(frame));
        Assert.Equal(WireFaultReason.OutOfRange, refusal.Reason);
    }

    [Fact]
    public void ACommittedReadWithoutMotionIsRefusedOnDecode()
    {
        var admission = ResponseHeaderProbe(Wire.ResponseKind.Read, default, default);
        var decoded = WorkshopWireFlatBuffers.DecodeResponse(admission);
        Assert.Equal(WorkshopResponseKind.Read, decoded.Kind);
        Assert.Null(decoded.Read.Motion);

        var committed = ResponseHeaderProbe(Wire.ResponseKind.Read, default, new(1));
        var fault = Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(committed));
        Assert.Equal(WireFaultReason.MissingField, fault.Reason);
        Assert.Equal("The committed read at tick 1 has no motion.", fault.Message);

        var invalidTimer = ResponseHeaderProbe(Wire.ResponseKind.Read, default, new(1), invalidTimer: true);
        var timerFault = Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(invalidTimer));
        Assert.Equal(WireFaultReason.OutOfRange, timerFault.Reason);
        Assert.Equal("Ready timer retained provenance.", timerFault.Message);
    }

    [Fact]
    public void EarlyReadWrapperRefusesBeforeLateFamily()
    {
        var admitted = ReadFamilyProbe(duplicateCapture: false, RetentionMode.Retained);
        var decoded = WorkshopWireFlatBuffers.DecodeResponse(admitted).Read;
        Assert.Equal(2, decoded.Captures.Count);
        Assert.Equal(new GpuSensorId(9), decoded.Captures[0].Sensor);
        Assert.Equal(new GpuSensorId(10), decoded.Captures[1].Sensor);
        Assert.Equal(new PrismaticRetentionId(7), Assert.Single(decoded.Presentation.Retentions.ToArray()).Id);
        Assert.Equal(2, decoded.EnergyStores.Count);
        Assert.Equal(new EnergyStoreId(11), decoded.EnergyStores[0].Id);
        Assert.Equal(new EnergyStoreId(12), decoded.EnergyStores[1].Id);
        Assert.Equal(1, decoded.ChamberRegions.Count);
        Assert.Equal(new ChamberRegionRead(new(13), new(1), ChamberPhase.Empty, 0, default, default), decoded.ChamberRegions[0]);

        var undefined = (RetentionMode)byte.MaxValue;
        AssertReadWrapperRefusal(ReadFamilyProbe(duplicateCapture: false, undefined), "Undefined observation discriminant.");
        AssertReadWrapperRefusal(ReadFamilyProbe(duplicateCapture: true, RetentionMode.Retained), "Capture identities must be unique and ordered.");
        AssertReadWrapperRefusal(ReadFamilyProbe(duplicateCapture: true, undefined), "Capture identities must be unique and ordered.");

        var undefinedChamber = (ChamberPhase)byte.MaxValue;
        AssertReadWrapperRefusal(ReadFamilyProbe(duplicateCapture: false, RetentionMode.Retained, chamberPhase: undefinedChamber),
            "Undefined observation discriminant.");
        AssertReadWrapperRefusal(ReadFamilyProbe(duplicateCapture: false, RetentionMode.Retained, duplicateEnergyStore: true),
            "Energy store identities must be unique and ordered.");
        AssertReadWrapperRefusal(ReadFamilyProbe(duplicateCapture: false, undefined, duplicateEnergyStore: true),
            "Undefined observation discriminant.");
        AssertReadWrapperRefusal(ReadFamilyProbe(duplicateCapture: false, RetentionMode.Retained,
            chamberPhase: undefinedChamber, duplicateEnergyStore: true), "Energy store identities must be unique and ordered.");
    }

    /// <summary>A finite-work actuator's last request result crosses the committed read as its own enum value beside an explicit
    /// presence flag (blind F1). Failure: the old shifted encoding, which wrote a result as its value plus one and read 0 as no
    /// result, so an <c>Empty</c> result (value 0) read back as none and every other result read back as the next member. The raw
    /// byte each row writes is the generated wire member, so the decoded domain member must be the one of the same name.</summary>
    [Theory]
    [InlineData(false, (byte)0, null)]
    [InlineData(true, (byte)Wire.FiniteWorkRequestResult.Empty, FiniteWorkRequestResult.Empty)]
    [InlineData(true, (byte)Wire.FiniteWorkRequestResult.Fired, FiniteWorkRequestResult.Fired)]
    public void AFiniteWorkResultDecodesFromItsOwnWireValueAndPresence(bool present, byte raw, FiniteWorkRequestResult? expected)
    {
        var response = WorkshopWireFlatBuffers.DecodeResponse(ReadFamilyProbe(duplicateCapture: false, RetentionMode.Retained,
            finiteWork: (present, raw)));
        Assert.Equal(1, response.Read.FiniteWorkActuators.Count);
        Assert.Equal(expected, response.Read.FiniteWorkActuators[0].LastResult);
        // The production encoder writes the same presence and raw byte back (failure: an encoder that shifts the result again).
        var bytes = WorkshopWireFlatBuffers.EncodeResponse(response);
        var record = Wire.WorkshopResponse.GetRootAsWorkshopResponse(
            new Google.FlatBuffers.ByteBuffer(bytes, Google.FlatBuffers.FlatBufferConstants.SizePrefixLength)).FiniteWorkActuators(0)!.Value;
        Assert.Equal((present, raw), (record.HasResult, record.Result));
    }

    [Fact]
    public void AFiniteWorkResultWithAnUndefinedValueOrAValueWithoutPresenceIsRefused()
    {
        // Boundary: one past the last member, present.
        AssertReadWrapperRefusal(ReadFamilyProbe(duplicateCapture: false, RetentionMode.Retained,
            finiteWork: (true, (byte)(Wire.FiniteWorkRequestResult.Fired + 1))), "Undefined observation discriminant.");
        // A result value with presence unset: the record contradicts itself.
        AssertReadWrapperRefusal(ReadFamilyProbe(duplicateCapture: false, RetentionMode.Retained,
            finiteWork: (false, (byte)Wire.FiniteWorkRequestResult.Fired)), "A finite-work record with no result carries a result value.");
    }

    private static void AssertReadWrapperRefusal(byte[] frame, string cause)
    {
        var fault = Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(frame));
        Assert.Equal(WireFaultReason.OutOfRange, fault.Reason);
        Assert.Equal("Invalid committed response fields.", fault.Message);
        Assert.Equal(cause, Assert.IsType<ArgumentException>(fault.InnerException).Message);
    }

    private static byte[] ReadFamilyProbe(bool duplicateCapture, RetentionMode mode,
        ChamberPhase chamberPhase = ChamberPhase.Empty, bool duplicateEnergyStore = false, (bool Present, byte Result)? finiteWork = null)
    {
        var builder = new FlatBufferBuilder(256);
        var sessionBytes = new byte[RuntimeSessionId.ByteLength];
        Session.WriteTo(sessionBytes);
        var session = Wire.WorkshopResponse.CreateSessionVectorBlock(builder, sessionBytes);
        Wire.WorkshopResponse.StartBodiesVector(builder, 1);
        Wire.BodyRead.CreateBodyRead(builder, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, (uint)BodySleepPhase.Awake);
        var bodies = builder.EndVector();
        Wire.WorkshopResponse.StartCapturesVector(builder, 2);
        Wire.CaptureLatchRead.CreateCaptureLatchRead(builder, duplicateCapture ? 9UL : 10UL, 1, (uint)CaptureLatchPhase.Clear, 0, 0);
        Wire.CaptureLatchRead.CreateCaptureLatchRead(builder, 9, 1, (uint)CaptureLatchPhase.Clear, 0, 0);
        var captures = builder.EndVector();
        var retention = Wire.PrismaticRetentionReadRecord.CreatePrismaticRetentionReadRecord(builder, 7, 1, 2, (byte)mode,
            (byte)RetentionPhase.Idle, 0, 0, 0, 0, 0, 0, 0, 0, null);
        var retentions = Wire.WorkshopResponse.CreateRetentionsVector(builder, [retention]);
        Wire.WorkshopResponse.StartEnergyStoresVector(builder, 2);
        Wire.EnergyStoreReadRecord.CreateEnergyStoreReadRecord(builder, duplicateEnergyStore ? 11UL : 12UL, 1, 8f, 0, 0, 0, 0, 0, 0);
        Wire.EnergyStoreReadRecord.CreateEnergyStoreReadRecord(builder, 11, 1, 4f, 0, 0, 0, 0, 0, 0);
        var stores = builder.EndVector();
        Wire.WorkshopResponse.StartChamberRegionsVector(builder, 1);
        Wire.ChamberRegionReadRecord.CreateChamberRegionReadRecord(builder, 13, 1, (byte)chamberPhase, 0, 0, 0);
        var chambers = builder.EndVector();
        VectorOffset? finiteWorks = null;
        if (finiteWork is { } work)
        {
            // One actuator on store 11 and region 13; a fired request names a payload, and a request with no result has no occurrence.
            var fired = work.Present && work.Result == (byte)Wire.FiniteWorkRequestResult.Fired;
            Wire.WorkshopResponse.StartFiniteWorkActuatorsVector(builder, 1);
            Wire.FiniteWorkActuatorReadRecord.CreateFiniteWorkActuatorReadRecord(builder, 15, 11, 13, work.Present ? 1u : 0u, work.Present,
                work.Result, fired ? 1UL : 0UL, 0, (byte)FiniteWorkClearance.Clear);
            finiteWorks = builder.EndVector();
        }

        Wire.WorkshopResponse.StartWorkshopResponse(builder);
        Wire.WorkshopResponse.AddKind(builder, Wire.ResponseKind.Read);
        Wire.WorkshopResponse.AddPhase(builder, Wire.SimulationPhase.Running);
        Wire.WorkshopResponse.AddEpoch(builder, 1);
        Wire.WorkshopResponse.AddPublication(builder, 1);
        Wire.WorkshopResponse.AddCadence(builder, 1);
        Wire.WorkshopResponse.AddProjection(builder, 1);
        Wire.WorkshopResponse.AddMasterGeneration(builder, 1);
        Wire.WorkshopResponse.AddSession(builder, session);
        Wire.WorkshopResponse.AddBodies(builder, bodies);
        Wire.WorkshopResponse.AddCaptures(builder, captures);
        Wire.WorkshopResponse.AddRetentions(builder, retentions);
        Wire.WorkshopResponse.AddEnergyStores(builder, stores);
        Wire.WorkshopResponse.AddChamberRegions(builder, chambers);
        if (finiteWorks is { } finiteWorkVector) Wire.WorkshopResponse.AddFiniteWorkActuators(builder, finiteWorkVector);
        Wire.WorkshopResponse.AddCapture(builder,
            Wire.ClockStamp.CreateClockStamp(builder, 100_000_000, 0, (byte)WorkshopClockDomain.SimulationMonotonic));
        Wire.WorkshopResponse.AddPhysicalCommit(builder, Wire.PhysicalCommitRevisionRecord.CreatePhysicalCommitRevisionRecord(builder, 0));
        builder.FinishSizePrefixed(Wire.WorkshopResponse.EndWorkshopResponse(builder).Value,
            WorkshopWireFlatBuffers.FileIdentifier(Wire.WireRootIdentifier.WorkshopResponse));
        return builder.SizedByteArray();
    }

    private static byte[] ResponseHeaderProbe(Wire.ResponseKind kind, CommandSequence sequence, SimulationTick tick,
        bool invalidTimer = false)
    {
        var builder = new Google.FlatBuffers.FlatBufferBuilder(128);
        var sessionBytes = new byte[RuntimeSessionId.ByteLength];
        Session.WriteTo(sessionBytes);
        var session = Wire.WorkshopResponse.CreateSessionVectorBlock(builder, sessionBytes);
        Google.FlatBuffers.VectorOffset? timers = null;
        if (invalidTimer)
        {
            Wire.WorkshopResponse.StartTimersVector(builder, 1);
            // A Ready timer carrying an input ordinal is structurally valid and semantically impossible.
            Wire.TimerRecord.CreateTimerRecord(builder, 1, (uint)ActivationTimerPhase.Ready, 0, 0, 0,
                1, 0, 0, 0, 0, 0, 0, 0, 0, 0);
            timers = builder.EndVector();
        }
        Wire.WorkshopResponse.StartWorkshopResponse(builder);
        Wire.WorkshopResponse.AddSequence(builder, sequence.Value);
        Wire.WorkshopResponse.AddPublication(builder, kind == Wire.ResponseKind.Read ? 1UL : 0UL);
        Wire.WorkshopResponse.AddKind(builder, kind);
        if (kind == Wire.ResponseKind.Read)
        {
            Wire.WorkshopResponse.AddPhase(builder, Wire.SimulationPhase.Running);
        }
        else
        {
            Wire.WorkshopResponse.AddOutcome(builder, Wire.CommandOutcome.Faulted);
            Wire.WorkshopResponse.AddReason(builder, (byte)WorkshopRejection.InvalidRead);
            Wire.WorkshopResponse.AddPhase(builder, Wire.SimulationPhase.Faulted);
        }
        Wire.WorkshopResponse.AddSession(builder, session);
        // Tick one requires a motion payload semantically. The schema permits the vector to be absent.
        Wire.WorkshopResponse.AddEpoch(builder, 1);
        Wire.WorkshopResponse.AddTick(builder, tick.Value);
        Wire.WorkshopResponse.AddCadence(builder, 1);
        Wire.WorkshopResponse.AddProjection(builder, 1);
        Wire.WorkshopResponse.AddMasterGeneration(builder, 1);
        Wire.WorkshopResponse.AddCapture(builder,
            Wire.ClockStamp.CreateClockStamp(builder, 100_000_000, 0, (byte)WorkshopClockDomain.SimulationMonotonic));
        if (timers is { } invalid) Wire.WorkshopResponse.AddTimers(builder, invalid);
        Wire.WorkshopResponse.AddPhysicalCommit(builder, Wire.PhysicalCommitRevisionRecord.CreatePhysicalCommitRevisionRecord(builder, tick.Value));
        builder.FinishSizePrefixed(Wire.WorkshopResponse.EndWorkshopResponse(builder).Value,
            WorkshopWireFlatBuffers.FileIdentifier(Wire.WireRootIdentifier.WorkshopResponse));
        return builder.SizedByteArray();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OriginalAckRemainsExactAfterNewerReadOrSameRevisionFault(bool sameRevisionFault)
    {
        var cursor = new WorkshopClientCursor(Session);
        var command = new WorkshopCommand(new(1), WorkshopCommandKind.Run, new(1), default, null, Session: Session, Cadence: new(1), Projection: new(1));
        var dispatched = cursor.ReadOrder;
        var ack = new WorkshopResponse(new(1), WorkshopResponseKind.Acknowledgement,
            new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), WorkshopSimulationPhase.Running, Stamped(new(new(1), new(0), new(0), default, new(1))), Session, Cadence: new(1), MasterGeneration: new(1), Projection: new(1));
        var later = new WorkshopResponse(default, WorkshopResponseKind.Read,
            new(sameRevisionFault ? WorkshopCommandOutcome.Faulted : WorkshopCommandOutcome.Applied,
                sameRevisionFault ? WorkshopRejection.Capacity : WorkshopRejection.None),
            sameRevisionFault ? WorkshopSimulationPhase.Faulted : WorkshopSimulationPhase.Running, Stamped(new(new(1), new(sameRevisionFault ? 0UL : 1UL), new(sameRevisionFault ? 0UL : 1UL), default, new(sameRevisionFault ? 1UL : 2UL))), Session, new(1), new(1), new(1), new(1));
        Assert.True(AdmitRead(cursor, later));
        var delivery = AdmitAcknowledgement(cursor, command, ack, dispatched, false);
        Assert.False(delivery.Applicable);
        Assert.Equal(ack, delivery.Response);
        Assert.Equal(later.Read.Revision, cursor.Revision);
    }

    [Fact]
    public void FutureReadAndAcknowledgementCannotInstallEpoch()
    {
        var cursor = new WorkshopClientCursor(Session);
        var future = new WorkshopResponse(default, WorkshopResponseKind.Read,
            new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), WorkshopSimulationPhase.Building, Stamped(new(new(2), default, new(0), default, new(1))), Session, new(1), new(1), new(1), new(1));
        Assert.Throws<ArgumentException>(() => AdmitRead(cursor, future));
        Assert.Equal(new SimulationEpoch(1), cursor.Epoch);
        Assert.Equal(default, cursor.Revision);
        var command = new WorkshopCommand(new(1), WorkshopCommandKind.Reset, new(1), default, null,
            RevisionKind: ExpectedRevisionKind.Any, Session: Session, Cadence: new(1), Projection: new(1));
        var ack = future with { Sequence = new(1), Kind = WorkshopResponseKind.Acknowledgement, Publication = default };
        Assert.Throws<ArgumentException>(() => AdmitAcknowledgement(cursor, command, ack, 0, false));
        Assert.Equal(new SimulationEpoch(1), cursor.Epoch);
        cursor.Commit(cursor.PrepareInstallation(ack));
        Assert.True(AdmitAcknowledgement(cursor, command, ack, 0, false).Applicable);
        Assert.Equal(new SimulationEpoch(2), cursor.Epoch);
        Assert.Throws<ArgumentException>(() => AdmitAcknowledgement(cursor, command with { Epoch = new(2) },
            ack with { Read = ack.Read with { Epoch = new(3), Revision = new(2) } }, 0, true));
        Assert.False(AdmitAcknowledgement(cursor, command, ack, 0, true).Applicable);
        Assert.Equal(new SimulationEpoch(2), cursor.Epoch);
        var old = AdmitAcknowledgement(cursor, command, ack with { Read = ack.Read with { Epoch = new(1) } }, 0, false);
        Assert.False(old.Applicable);
        Assert.Equal(new SimulationEpoch(1), old.Response.Read.Epoch);
        Assert.Equal(WorkshopCommandOutcome.Applied, old.Response.Result.Outcome);
    }

    [Fact]
    public void SameEpochAckCannotMoveTickBackwardsEvenWithNewerRevision()
    {
        var cursor = new WorkshopClientCursor(Session);
        var read = new WorkshopResponse(default, WorkshopResponseKind.Read,
            new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), WorkshopSimulationPhase.Running, Stamped(new(new(1), new(7), new(7), default, new(8))), Session, new(1), new(1), new(1), new(1));
        Assert.True(AdmitRead(cursor, read));
        var command = new WorkshopCommand(new(2), WorkshopCommandKind.Run, new(1), new(8), null, Session: Session, Cadence: new(1), Projection: new(1));
        var ack = read with { Sequence = new(2), Kind = WorkshopResponseKind.Acknowledgement, Publication = default,
            Read = read.Read with { Tick = new(6), Revision = new(9) } };
        Assert.False(AdmitAcknowledgement(cursor, command, ack, cursor.ReadOrder, false).Applicable);
        Assert.Equal(new AuthorityRevision(8), cursor.Revision);
        Assert.False(AdmitRead(cursor, read with { Read = read.Read with { Tick = new(6), Revision = new(9) } }));
    }

    [Fact]
    public void SameTickPhysicalCommitCannotRollBackThroughAnyCursorEntry()
    {
        var cursor = new WorkshopClientCursor(Session);
        var current = new WorkshopResponse(default, WorkshopResponseKind.Read,
            new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), WorkshopSimulationPhase.Running,
            Stamped(new(new(1), new(0), new(2), default, new(3))), Session, new(1), new(1), new(1), new(1));
        current = WorkshopWireFlatBuffers.DecodeResponse(WorkshopWireFlatBuffers.EncodeResponse(current));
        Assert.Equal(new PhysicalCommitRevision(2), current.Read.PhysicalRevision);
        Assert.True(AdmitRead(cursor, current));
        var stale = current with { Publication = new(2), Read = current.Read with { PhysicalRevision = new(1), Revision = new(4) } };
        Assert.False(AdmitRead(cursor, stale));
        var command = new WorkshopCommand(new(2), WorkshopCommandKind.Run, new(1), new(3), null,
            Session: Session, Cadence: new(1), Projection: new(1));
        var acknowledgement = stale with { Sequence = new(2), Kind = WorkshopResponseKind.Acknowledgement, Publication = default };
        Assert.False(AdmitAcknowledgement(cursor, command, acknowledgement, cursor.ReadOrder, false).Applicable);
        Assert.Throws<ArgumentException>(() => cursor.PrepareInstallation(stale));
        Assert.Equal(new AuthorityRevision(3), cursor.Revision);
        var newer = current with { Publication = new(3), Read = current.Read with { PhysicalRevision = new(3), Revision = new(4) } };
        Assert.True(AdmitRead(cursor, newer));
        cursor.Commit(cursor.PrepareInstallation(newer with { Read = newer.Read with { Epoch = new(2), PhysicalRevision = new(0), Revision = new(5) } }));
        Assert.Equal(new SimulationEpoch(2), cursor.Epoch);
    }

    [Fact]
    public void AuthorityRevisionIsSeparateAndAnyControlSurvivesLaterTicks()
    {
        var exact = new WorkshopCommand(new(1), WorkshopCommandKind.Construct, new(3), new(9), CompiledSceneFixture.Compile(Construction), Session: Session, Cadence: new(1), Projection: new(1));
        Assert.True(exact.Matches(new(3), new(9), Session, new(1), new(1)));
        Assert.False(exact.Matches(new(3), new(10), Session, new(1), new(1)));
        var reset = new WorkshopCommand(new(2), WorkshopCommandKind.Reset, new(3), default, null,
            RevisionKind: ExpectedRevisionKind.Any, Session: Session, Cadence: new(1), Projection: new(1));
        Assert.True(WorkshopWireFlatBuffers.DecodeCommand(WorkshopWireFlatBuffers.EncodeCommand(reset)).Matches(new(3), new(1234), Session, new(1), new(1)));
        Assert.False(reset.Matches(new(4), new(1234), Session, new(1), new(1)));
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeCommand(reset with { Revision = new(1) }));
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeCommand(exact with { Revision = default, RevisionKind = ExpectedRevisionKind.Any }));
        var response = new WorkshopResponse(new(1), WorkshopResponseKind.Acknowledgement,
            new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), WorkshopSimulationPhase.Building, Stamped(new(new(3), new(0), new(0), default, new(ulong.MaxValue))), Session, Cadence: new(1), MasterGeneration: new(1), Projection: new(1));
        var bytes = WorkshopWireFlatBuffers.EncodeResponse(response);
        var sourceResponse = response with { Read = response.Read with { Electrical = new PhysicsElectricalRead([new(new(10), new(1), new(3600.0002f, 0f), new(0f), ElectricalEnable.Enabled, 0, new(14400f), ElectricalSourcePayment.Store)]) } };
        var sourceBytes = WorkshopWireFlatBuffers.EncodeResponse(sourceResponse);
        var sourceRoundTrip = WorkshopWireFlatBuffers.DecodeResponse(sourceBytes);
        Assert.Equal(sourceResponse.Read.Electrical.Count, sourceRoundTrip.Read.Electrical.Count);
        for (var i = 0; i < sourceResponse.Read.Electrical.Count; i++) Assert.Equal(sourceResponse.Read.Electrical[i], sourceRoundTrip.Read.Electrical[i]);
        Assert.Equal(response, WorkshopWireFlatBuffers.DecodeResponse(bytes));
    }

    public enum BodyWireLane { Linear, Angular }

    [Theory]
    [InlineData(BodyWireLane.Linear)]
    [InlineData(BodyWireLane.Angular)]
    public void BodyWireAdmitsEachVelocityBoundAndRejectsTheNextF32Above(BodyWireLane lane)
    {
        var offset = lane == BodyWireLane.Linear ? PhysicsBodyWire.VelocityOffset : PhysicsBodyWire.AngularVelocityOffset;
        var bound = (float)(lane == BodyWireLane.Linear ? LinearVelocity.MaximumSpeed : AngularVelocity.MaximumSpeed);
        var bytes = new byte[PhysicsBodyWire.ByteLength];
        PhysicsBodyWire.Write(new(new CanonicalBody(new(1), 3, 8, default, default, default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake), bytes);
        float Lane(PhysicsBodyRead read, int axis) => lane == BodyWireLane.Linear
            ? axis switch { 0 => read.Body.Velocity.X, 4 => read.Body.Velocity.Y, _ => read.Body.Velocity.Z }
            : axis switch { 0 => read.AngularVelocity.X, 4 => read.AngularVelocity.Y, _ => read.AngularVelocity.Z };
        foreach (var axis in new[] { 0, 4, 8 })
        {
            var edge = (byte[])bytes.Clone();
            WriteSingle(edge, offset + axis, -bound);
            Assert.Equal(-bound, Lane(PhysicsBodyWire.Read(edge, new(3), new(8)), axis));
            WriteSingle(edge, offset + axis, -MathF.BitIncrement(bound));
            Assert.Throws<ArgumentException>(() => PhysicsBodyWire.Read(edge, new(3), new(8)));
        }
        // The bound is on the vector: the largest equal pair of components inside it reads, the next f32 pair above it rejects.
        var component = MathF.BitDecrement(MathF.BitDecrement((float)(bound / Math.Sqrt(2))));
        Assert.True(2.0 * component * component <= (double)bound * bound);
        while (2.0 * component * component <= (double)bound * bound) component = MathF.BitIncrement(component);
        var inside = (byte[])bytes.Clone();
        WriteSingle(inside, offset, MathF.BitDecrement(component)); WriteSingle(inside, offset + 4, MathF.BitDecrement(component));
        Assert.Equal(MathF.BitDecrement(component), Lane(PhysicsBodyWire.Read(inside, new(3), new(8)), 4));
        var outside = (byte[])bytes.Clone();
        WriteSingle(outside, offset, component); WriteSingle(outside, offset + 4, component);
        Assert.Throws<ArgumentException>(() => PhysicsBodyWire.Read(outside, new(3), new(8)));
    }

    // D13: each committed sleep phase survives the body wire, and an undefined lane is refused. Failures excluded: the lane dropped
    // or zeroed (an asleep body would read awake, or every body would be refused), or an unknown discriminant read as a phase.
    [Theory]
    [InlineData(BodySleepPhase.Awake)]
    [InlineData(BodySleepPhase.Asleep)]
    public void BodyWireCarriesTheCommittedSleepPhaseAndRefusesAnUndefinedOne(BodySleepPhase phase)
    {
        var bytes = new byte[PhysicsBodyWire.ByteLength];
        PhysicsBodyWire.Write(new(new CanonicalBody(new(1), 3, 8, default, default, default), CanonicalRotation.Identity, default, default, phase), bytes);
        Assert.Equal(phase, PhysicsBodyWire.Read(bytes, new(3), new(8)).Sleep);
        foreach (var undefined in new uint[] { 0, 3 })
        {
            var refused = (byte[])bytes.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(refused.AsSpan(PhysicsBodyWire.SleepOffset), undefined);
            Assert.Throws<ArgumentException>(() => PhysicsBodyWire.Read(refused, new(3), new(8)));
        }
    }

    [Fact]
    public void CancelWireRetainsExactOriginalIdentityAndRejectsMissingTarget()
    {
        var identity = new WorkshopCommandIdentity(new(0x20000000000001), new(19), new(23), new(1), new(1));
        var command = new WorkshopCommand(new(8), WorkshopCommandKind.Cancel, new(19), new(23), null, identity, Session: Session, Cadence: new(1), Projection: new(1));
        Assert.Equal(command, WorkshopWireFlatBuffers.DecodeCommand(WorkshopWireFlatBuffers.EncodeCommand(command)));
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeCommand(command with { Target = null }));
        var bytes = WorkshopWireFlatBuffers.EncodeCommand(command);
        var buffer = new Google.FlatBuffers.ByteBuffer(bytes);
        var root = new Google.FlatBuffers.Table(4 + buffer.GetInt(4), buffer);
        var targetField = WireSchemaLayout.VtableOffset<Wire.WorkshopCommand>("target");
        Assert.NotEqual(0, root.__offset(targetField));
        var vtable = root.bb_pos - buffer.GetInt(root.bb_pos);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(vtable + targetField), 0);
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.DecodeCommand(bytes));
    }

    [Fact]
    public void InvalidQuaternionAndOutOfDeckDescriptorReject()
    {
        Assert.Throws<ArgumentException>(() => new CanonicalRotation(1f, 1f, 1f, 1f).Validate());
        Assert.Throws<ArgumentException>(() => new CanonicalRotation(.001f, 0f, 0f, 0f).Validate());
        var bytes = GenericAdmission();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(DynamicOffset(bytes) + 16), 2048);
        Assert.ThrowsAny<ArgumentException>(() => PhysicsGpuAbi.ReadDynamicBodies(bytes));
    }

    [Fact]
    public void CanonicalConstructionWireRetainsEveryBitAndWideIdentity()
    {
        var ball = OnlyBall(Construction) with
        {
            Local = new(BitConverter.UInt32BitsToSingle(0x80000000), 0.25f, 0f),
            Rotation = new(BitConverter.UInt32BitsToSingle(0x80000000), 0f, 0f, 1f)
        };
        var command = new WorkshopCommand(new(0x20000000000001), WorkshopCommandKind.Construct,
            new(0x30000000000001), new(1), CompiledSceneFixture.Compile(Construction.WithoutInstance(OnlyBall(Construction).Id).WithInstance(RuntimeTestServices.Bundle, ball)), Session: Session, Cadence: new(1), Projection: new(1));
        var bytes = WorkshopWireFlatBuffers.EncodeCommand(command);
        var decoded = WorkshopWireFlatBuffers.DecodeCommand(bytes);
        Assert.Equal(command with { Scene = null }, decoded with { Scene = null });
        Assert.Equal(command.Scene!.Identity, decoded.Scene!.Identity);
        Assert.Equal(command.Scene.Physics.Bodies.ToArray(), decoded.Scene.Physics.Bodies.ToArray());
    }



    private static IPhysicsSceneDeclaration GenericScene => WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
        Construction.WithoutInstance(OnlyBall(Construction).Id).WithInstance(RuntimeTestServices.Bundle, OnlyBall(Construction) with { Id = new(1) }), new(101, 206));
    [Fact]
    public void AuthoredCompilerAndWirePreserveRepresentableWideBodyIdentity()
    {
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Construction, new(101, 206));
        var admitted = PhysicsGpuAbi.Admission(scene, new(1), Profile);
        Assert.True(PhysicsGpuAbi.ReadDynamicBodies(admitted).TryGet(OnlyBall(Construction).Id, out var body));
        Assert.Equal(OnlyBall(Construction).Cell, body.Body.Cell);
        Assert.Equal(OnlyBall(Construction).Local, body.Body.Local);
        var physical = Stamped(new(new(1), new(0), new(0), PhysicsGpuAbi.ReadDynamicBodies(admitted)));
        var response = new WorkshopResponse(new(1), WorkshopResponseKind.Acknowledgement,
            new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), WorkshopSimulationPhase.Building,
            physical, Session, default, new(1), new(1), new(1));
        var decoded = WorkshopWireFlatBuffers.DecodeResponse(WorkshopWireFlatBuffers.EncodeResponse(response)).Read;
        Assert.True(decoded.Bodies.TryGet(body.Body.Id, out var received));
        Assert.Equal(body, received);
        var owned = scene.Colliders.ToArray().Where(collider => collider.Body == received.Body.Id).ToArray();
        Assert.Single(owned); // the Basketball's sphere, its only collider (its seam is printed)
        Assert.All(owned, collider => Assert.Equal(OnlyBall(Construction).Id, collider.Body));
        var command = new WorkshopCommand(new(1), WorkshopCommandKind.Construct, new(1), new(1),
            CompiledSceneFixture.Compile(Construction), Session: Session, Cadence: new(1), Projection: new(1));
        Assert.Equal(OnlyBall(Construction).Id, Assert.Single(WorkshopWireFlatBuffers.DecodeCommand(WorkshopWireFlatBuffers.EncodeCommand(command)).Scene!.Owners));
    }

    private static byte[] GenericAdmission() => PhysicsGpuAbi.Admission(GenericScene, new(2), Profile);
    private static int DynamicOffset(byte[] bytes)
    {
        var count = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderBodyCountOffset));
        for (var i = 0; i < count; i++)
        {
            var offset = PhysicsWorldLayout.BodiesOffset + checked((int)i) * PhysicsGpuAbi.BodyBytes;
            if (BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(offset + PhysicsGpuAbi.RecordIdentityOffset)) == 1) return offset;
        }
        throw new InvalidOperationException("Fixture dynamic body identity is missing.");
    }
    private static int StaticOffset(byte[] bytes, PhysicsWorldLayout layout)
    {
        for (var i = 0; i < layout.Bodies; i++)
            if ((RigidMotionKind)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(layout.BodyOffset(i) + PhysicsGpuAbi.BodyMotionOffset)) ==
                RigidMotionKind.Static) return layout.BodyOffset(i);
        throw new InvalidOperationException("Fixture static body is missing.");
    }
    private static void WriteSingle(byte[] bytes, int offset, float value) =>
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(offset), value);

    [Fact]
    public void CurrentGenericDescriptorPreservesConstructionAndRejectsRetiredShapes()
    {
        var bytes = GenericAdmission();
        PhysicsGpuAbi.ValidateCandidate(bytes, bytes, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        var body = NamedBody(bytes, new(1));
        Assert.Equal(OnlyBall(Construction).Cell, body.Body.Cell);
        Assert.Equal(OnlyBall(Construction).Rotation, body.Rotation);
        Assert.Equal(Profile, PhysicsGpuAbi.ReadProfile(bytes));
        Assert.Equal(PhysicsFailure.None, PhysicsGpuAbi.ReadFailure(bytes));
        var layout = PhysicsGpuAbi.Layout(bytes);
        Assert.Equal(0, PhysicsMotionRead.Decode(bytes.AsSpan(layout.MotionOffset, layout.MotionBytes), new(new[] { body }), new(0)).Count);
        var empty = default(PhysicsWorldLayout).ByteLength; // a world with no rows: the header and an empty motion payload
        foreach (var length in new[] { 80, 128, 144, 8832, empty - 1, empty + 1, bytes.Length - 1, bytes.Length + 1 })
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadDynamicBodies(new byte[length]));
        var reset = PhysicsGpuAbi.Admission(GenericScene, new(3), Profile);
        Assert.Equal(3UL, NamedBody(reset, new(1)).Body.Epoch);
        Assert.Equal(body.Rotation, NamedBody(reset, new(1)).Rotation);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(.45)]
    [InlineData(1)]
    public void GuideDeclarationPreservesAuthoredKnotsAndRejectsCandidateMutation(double precision)
    {
        var construction = PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("first_principles"), new(1), WorkshopCadenceSettings.Default(), new(1), new((float)precision));
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        Assert.Equal(1, scene.Guides.Length);
        var guide = scene.Guides[0];
        var knot = construction.Puzzle.TargetAssistance.Evaluate(construction.Puzzle.Precision);
        Assert.True(guide.Targets.Contains(construction.Puzzle.Goal.Body, scene.Bodies.ToArray().Single(body => body.Id == construction.Puzzle.Goal.Body).Classes));
        Assert.Equal(construction.Puzzle.Goal.Target, guide.Frame);
        Assert.Equal(knot.GuideAcceleration, guide.MaximumAcceleration);
        Assert.Equal(knot.CaptureMargin, guide.SupportMargin);
        Assert.Equal(new MetreVector(-1.1f, .5f, -1.1f), guide.Minimum);
        Assert.Equal(new MetreVector(1.1f, 1.5f, 1.1f), guide.Maximum);
        var bytes = PhysicsGpuAbi.Admission(scene, new(2), Profile);
        PhysicsGpuAbi.ValidateCandidate(bytes, bytes, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        // The current header reserves zero; unsupported nonzero fields are refused structurally.
        Assert.Equal(0u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderReservedOffset)));
        var versioned = (byte[])bytes.Clone(); BinaryPrimitives.WriteUInt32LittleEndian(versioned.AsSpan(PhysicsGpuAbi.HeaderReservedOffset), 13);
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(versioned, versioned, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        Assert.Equal(1u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderGuideCountOffset)));
        var layout = PhysicsGpuAbi.Layout(bytes);
        for (var offset = layout.GuidesOffset; offset < layout.MotionOffset; offset++)
        {
            var changed = (byte[])bytes.Clone(); changed[offset] ^= 1;
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(changed, bytes, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        }
    }

    [Fact]
    public void GuideAdmissionRejectsUnsupportedOrAmbiguousForceOwnership()
    {
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("first_principles"), new(1), WorkshopCadenceSettings.Default(), new(1), new(0f)), new(1, 2));
        var guide = scene.Guides[0];
        PhysicsSceneDeclaration Replace(params PlanarGuideDeclaration[] values) => new(scene.Document, scene.NextIdentity,
            scene.Bodies, scene.Colliders, scene.Materials, scene.Sensors, values, targetClassCount: scene.TargetClassCount);
        Assert.Throws<ArgumentException>(() => Replace(guide with { MaximumAcceleration = new(13f) }));
        Assert.Throws<ArgumentException>(() => Replace(guide with { SupportMargin = new(float.NaN) }));
        // ENGINE-SENSOR-VOLUMES D11: a guide may sit on a dynamic frame body.
        var dynamicFrame = scene.Bodies.ToArray().Single(body => body.Motion == RigidMotionKind.Dynamic).Id;
        Assert.Equal(dynamicFrame, Replace(guide with { Frame = dynamicFrame }).Guides[0].Frame);
        Assert.Throws<ArgumentException>(() => Replace(guide with { Targets = new(BodyTargetKind.NamedBody, guide.Frame) }));
        Assert.Throws<ArgumentException>(() => Replace(guide with { Targets = new(BodyTargetKind.NamedBody, new(99)) }));
        Assert.Throws<ArgumentException>(() => Replace(guide, guide with { Id = new(guide.Id.Value + 1) }));
        var input = new[] { guide }; var copied = Replace(input); input[0] = default;
        Assert.Equal(guide, copied.Guides[0]);
        Assert.Empty(GenericScene.Guides.ToArray());
        var bytes = PhysicsGpuAbi.Admission(scene, new(2), Profile);
        foreach (var (offset, value) in new[] { (0, 3u), (0, 6u) })
        {
            var changed = (byte[])bytes.Clone(); BinaryPrimitives.WriteUInt32LittleEndian(changed.AsSpan(offset), value);
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadDynamicBodies(changed));
        }
        // Story 9R.5b: no table has a capacity; a header that claims one more row than the world holds no longer fits its length.
        foreach (var offset in new[] { PhysicsGpuAbi.HeaderGuideCountOffset, PhysicsGpuAbi.HeaderTriggerCountOffset,
            PhysicsGpuAbi.HeaderContactWorkCountOffset, PhysicsGpuAbi.HeaderPrismaticCountOffset,
            PhysicsGpuAbi.HeaderOrientationSensorCountOffset, PhysicsGpuAbi.HeaderElectricalSourceCountOffset,
            PhysicsGpuAbi.HeaderElectricalBindingCountOffset, PhysicsGpuAbi.HeaderContactLoadCountOffset })
        {
            var changed = (byte[])bytes.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(changed.AsSpan(offset), BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset)) + 1);
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadDynamicBodies(changed));
        }
        // Sparse actual state cannot claim an undeclared work policy even when its value is structurally valid.
        var unowned = new PhysicsInteractionSnapshot(PhysicsInteractionSnapshot.Empty.Captures,
            PhysicsInteractionSnapshot.Empty.Works.Add(new(new(99), new(1)),
                new(new(0), new(0), new(1), 1, 1, 0, new(1), new(0), ContactWorkEffect.Passive)),
            PhysicsInteractionSnapshot.Empty.Integrity, PhysicsInteractionSnapshot.Empty.Touches, PhysicsPassageState.Empty);
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadContactWorks(bytes, unowned));
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(bytes, bytes, new(0), unowned, PhysicsInteractionSnapshot.Empty));
    }

    [Theory]
    [InlineData(0, 13u)] // nonzero reserved header field
    [InlineData(0, 2u)]
    [InlineData(4, 1u)]
    [InlineData(8, uint.MaxValue)]
    [InlineData(32, 3u)]
    [InlineData(48, uint.MaxValue)]
    [InlineData(56, 2u)]
    [InlineData(96, 1u)]
    [InlineData(PhysicsGpuAbi.HeaderCompliantSurfaceCountOffset, 1u)]
    [InlineData(PhysicsGpuAbi.HeaderMechanicalTransmissionCountOffset, 1u)]
    [InlineData(PhysicsGpuAbi.HeaderPaddingOffset, 1u)]
    public void GenericCandidateRejectsChangedHeaderIdentityOrPadding(int offset, uint value)
    {
        var source = GenericAdmission(); var candidate = (byte[])source.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(candidate.AsSpan(offset), value);
        Assert.ThrowsAny<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(candidate, source, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        PhysicsGpuAbi.ValidateCandidate(source, source, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
    }

    [Theory]
    [InlineData(12)]
    [InlineData(28)]
    [InlineData(PhysicsGpuAbi.HeaderColliderCountOffset)]
    public void UnrepresentablePopulationHasTypedStorageRefusalAndValidRetry(int offset)
    {
        var source = GenericAdmission(); var candidate = (byte[])source.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(candidate.AsSpan(offset), uint.MaxValue);
        Assert.Throws<WorkshopStorageException>(() => PhysicsGpuAbi.ValidateCandidate(candidate, source, new(0),
            PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        var valid = PhysicsGpuAbi.ValidateCandidate(source, source, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        Assert.Equal(GenericScene.World.Dynamic, valid.Bodies.Count);
    }

    // Story 9R.2 / 9R.5b: the world is exactly as long as its own header's population counts say, the collider table is followed
    // only by the passage table (none here) and the target class region (D13: one mask per body and per class set, sized by the
    // header's class count), and the header's tail is reserved zero.
    [Fact]
    public void GenericWorldLengthIsDerivedFromItsOwnColliderCount()
    {
        var source = GenericAdmission();
        var colliders = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(source.AsSpan(PhysicsGpuAbi.HeaderColliderCountOffset)));
        Assert.Equal(GenericScene.Colliders.Length, colliders);
        var layout = PhysicsGpuAbi.Layout(source);
        // The scene interns one class (its Ball's), so each mask is one 32-bit word.
        Assert.Equal(1, GenericScene.TargetClassCount);
        const int classWords = 1;
        var classRegion = (GenericScene.Bodies.Length + GenericScene.TargetClassSets.Length) * classWords * sizeof(uint);
        Assert.Equal(layout.CollidersOffset + colliders * PhysicsGpuAbi.ColliderBytes + classRegion, source.Length);
        Assert.Equal(source.Length, GenericScene.World.ByteLength);
        Assert.Equal(source.Length, PhysicsGpuAbi.ByteLength(source));
        Assert.All(source.AsSpan(PhysicsGpuAbi.HeaderPaddingOffset, PhysicsGpuAbi.HeaderBytes - PhysicsGpuAbi.HeaderPaddingOffset).ToArray(),
            value => Assert.Equal((byte)0, value));
        PhysicsGpuAbi.ValidateCandidate(source, source, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        // One collider record more or less, one byte more or less, or a header that claims another count: rejected.
        foreach (var length in new[] { source.Length - PhysicsGpuAbi.ColliderBytes, source.Length - 1, source.Length + 1, source.Length + PhysicsGpuAbi.ColliderBytes })
        {
            var resized = new byte[length]; source.AsSpan(0, Math.Min(length, source.Length)).CopyTo(resized);
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadFailure(resized));
        }
        foreach (var count in new[] { (uint)colliders - 1, (uint)colliders + 1 })
        {
            var claimed = (byte[])source.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(claimed.AsSpan(PhysicsGpuAbi.HeaderColliderCountOffset), count);
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadFailure(claimed));
        }
        foreach (var offset in new[] { PhysicsGpuAbi.HeaderPaddingOffset, PhysicsGpuAbi.HeaderBytes - 1 })
        {
            var reserved = (byte[])source.Clone(); reserved[offset] = 1;
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadFailure(reserved));
        }
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ByteLength(new byte[PhysicsGpuAbi.HeaderBytes - 1]));
        // A candidate world one collider longer than its source never validates against it.
        var longer = PhysicsGpuAbi.Admission(WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Construction.WithoutInstance(OnlyBall(Construction).Id)
            .WithInstance(RuntimeTestServices.Bundle, OnlyBall(Construction) with { Id = new(1) }).WithInstance(RuntimeTestServices.Bundle, WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), new(2), 4, 2, 0, 0, 0, 0, 1, WallFixture.Default)),
            new(101, 206)), new(2), Profile);
        // Story 9R.5b: the Wall also adds a body and a material row, so the exact length follows the longer world's own layout.
        Assert.Equal(colliders + 1, PhysicsGpuAbi.Layout(longer).Colliders);
        Assert.Equal(PhysicsGpuAbi.Layout(longer).ByteLength, longer.Length);
        Assert.True(longer.Length > source.Length);
        Assert.ThrowsAny<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(longer, source, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
    }

    // Story 9R.2: the collider tail is immutable during a Run; every byte of every collider record is bound to its source.
    [Fact]
    public void GenericCandidateRejectsAChangeAnywhereInTheColliderTail()
    {
        var source = GenericAdmission();
        for (var offset = PhysicsGpuAbi.Layout(source).CollidersOffset; offset < source.Length; offset++)
        {
            var changed = (byte[])source.Clone(); changed[offset] ^= 1;
            Assert.ThrowsAny<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(changed, source, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        }
    }

    [Fact]
    public void GenericCandidateBindsImmutableDeclarationsAndVectorDomain()
    {
        var source = GenericAdmission();
        foreach (var offset in new[] { DynamicOffset(source), DynamicOffset(source) + PhysicsGpuAbi.BodyMassOffset,
            DynamicOffset(source) + PhysicsGpuAbi.BodyDragOffset, DynamicOffset(source) + PhysicsGpuAbi.BodyGravityOffset,
            DynamicOffset(source) + PhysicsGpuAbi.BodyCentreOfMassOffset + 5, DynamicOffset(source) + 28, DynamicOffset(source) + 44,
            PhysicsGpuAbi.Layout(source).CollidersOffset + 40, PhysicsGpuAbi.Layout(source).MaterialsOffset + 8 })
        {
            var changed = (byte[])source.Clone(); changed[offset] ^= 1;
            Assert.ThrowsAny<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(changed, source, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        }
        // Committed velocity is f32 m/s: inside the envelope it commits, beyond 64 m/s (vector), 128 rad/s or non-finite it is rejected.
        var vOffset = DynamicOffset(source) + PhysicsGpuAbi.BodyVelocityOffset; var wOffset = DynamicOffset(source) + PhysicsGpuAbi.BodyAngularVelocityOffset;
        var admitted = (byte[])source.Clone();
        WriteSingle(admitted, vOffset, 45f); WriteSingle(admitted, vOffset + 4, 45f); WriteSingle(admitted, wOffset + 8, -128f);
        var admittedBody = NamedBody(admitted, new(1));
        Assert.Equal(new LinearVelocity(45f, 45f, 0f), admittedBody.Body.Velocity);
        Assert.Equal(new AngularVelocity(0f, 0f, -128f), admittedBody.AngularVelocity);
        // The commit path itself accepts in-envelope f32 velocity and binds the exact committed bits, up to the bounds themselves.
        Assert.True(PhysicsGpuAbi.ValidateCandidate(admitted, source, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty).Bodies.TryGet(new(1), out var committed));
        Assert.True(committed.Body.Velocity.HasSameBits(new(45f, 45f, 0f)) && committed.AngularVelocity.HasSameBits(new(0f, 0f, -128f)));
        var edge = (byte[])source.Clone();
        WriteSingle(edge, vOffset + 8, -64f); WriteSingle(edge, wOffset, 128f);
        Assert.True(PhysicsGpuAbi.ValidateCandidate(edge, source, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty).Bodies.TryGet(new(1), out var bound));
        Assert.True(bound.Body.Velocity.HasSameBits(new(0f, 0f, -64f)) && bound.AngularVelocity.HasSameBits(new(128f, 0f, 0f)));
        foreach (var (offset, value) in new[] { (vOffset, 50f), (vOffset + 8, float.NaN), (wOffset, 128.0001f), (wOffset + 4, float.NegativeInfinity) })
        {
            var velocity = (byte[])source.Clone();
            if (offset == vOffset) WriteSingle(velocity, vOffset + 4, 50f);
            WriteSingle(velocity, offset, value);
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(velocity, source, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        }
        var segment = (byte[])source.Clone();
        WriteSingle(segment, DynamicOffset(source) + PhysicsGpuAbi.BodyPrincipalFrameOffset, 2f);
        WriteSingle(segment, DynamicOffset(source) + PhysicsGpuAbi.BodyPrincipalFrameOffset + 4, 2f);
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(segment, source, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
    }

    private static byte[] GenericEndpoint(ulong tick)
    {
        var bytes = GenericAdmission();
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderTickOffset), tick);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderPhysicalRevisionOffset), tick);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderSourceOrdinalOffset), checked((uint)(tick * Profile.Substeps)));
        var body = NamedBody(bytes, new(1));
        var read = Described(new(new(2), new(tick), new(tick), new(new[] { body })));
        var motion = PhysicsGpuAbi.Layout(bytes).MotionOffset;
        read.Motion!.Bytes.CopyTo(bytes.AsSpan(motion));
        return bytes;
    }

    [Fact]
    public void GenericMotionMustMatchWorldProfileAndCoverItsWholeCommit()
    {
        var source = GenericAdmission(); var candidate = GenericEndpoint(1);
        PhysicsGpuAbi.ValidateCandidate(candidate, source, new(1), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        var motion = PhysicsGpuAbi.Layout(candidate).MotionOffset;
        // Internally valid two-substep motion cannot describe this four-substep world.
        var wrongProfile = (byte[])candidate.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(wrongProfile.AsSpan(motion + 4), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(wrongProfile.AsSpan(motion + 12), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(wrongProfile.AsSpan(motion + PhysicsMotionRead.HeaderBytes + PhysicsMotionRead.EndOrdinalOffset), 2);
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(wrongProfile, source, new(1), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        foreach (var offset in new[] { motion + PhysicsMotionRead.HeaderBytes + PhysicsMotionRead.StartOrdinalOffset, // missing beginning
            motion + PhysicsMotionRead.HeaderBytes + PhysicsMotionRead.OwnerOffset, // wrong body
            motion + PhysicsMotionRead.HeaderBytes + checked((int)Profile.Substeps) * PhysicsMotionRead.PieceBytes }) // unused tail
        {
            var changed = (byte[])candidate.Clone(); changed[offset] ^= 1;
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(changed, source, new(1), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        }
    }

    [Fact]
    public void IntegratedMotionSamplesLinearCentreAndWorldQuaternionAndBoundsVelocities()
    {
        var state = GenericEndpoint(1);
        var body = NamedBody(state, new(1)).Body;
        var layout = PhysicsGpuAbi.Layout(state);
        var bytes = state.AsSpan(layout.MotionOffset, layout.MotionBytes).ToArray();
        for (var index = 0; index < 4; index++)
        {
            var offset = PhysicsMotionRead.HeaderBytes + index * PhysicsMotionRead.PieceBytes;
            WriteSingle(bytes, offset + PhysicsMotionRead.VelocityOffset, 32f);
            WriteSingle(bytes, offset + PhysicsMotionRead.AngularVelocityOffset + 4, 64f);
        }
        var motion = PhysicsMotionRead.Decode(bytes, Bodies(body), new(1));
        Assert.True(motion.TrySample(body.Id, new(1, -2048), out var pose));
        // The record describes the actual integrated velocity, not an acceleration to integrate again.
        var expected = 16 * 32 * .5 / 480;
        Assert.InRange(pose.Cell.X + pose.Local.X - expected, -1e-6, 1e-6);
        Assert.InRange(pose.Rotation.Y - Math.Sin(64 * .5 / 480 / 2), -1e-6, 1e-6);
        Assert.InRange(pose.Rotation.W - Math.Cos(64 * .5 / 480 / 2), -1e-6, 1e-6);
        foreach (var (lane, value) in new[] {
            (PhysicsMotionRead.VelocityOffset, 65f), (PhysicsMotionRead.AngularVelocityOffset, 129f),
            (PhysicsMotionRead.VelocityOffset, float.NaN) })
        {
            var invalid = (byte[])bytes.Clone();
            WriteSingle(invalid, PhysicsMotionRead.HeaderBytes + lane, value);
            Assert.Throws<ArgumentException>(() => PhysicsMotionRead.Decode(invalid, Bodies(body), new(1)));
        }
        Assert.False(motion.TrySample(body.Id, new(4), out _));
    }

    [Fact]
    public void NormalizedF32QuaternionUsesOneCanonicalNormGate()
    {
        var rotation = new CanonicalRotation(.57861328125f, -.57275390625f,
            .55712890625f, (float).1676025390625);
        Assert.Throws<ArgumentException>(() => rotation.ValidateCommitted());
        var computed = System.Numerics.Quaternion.Normalize(
            new(rotation.X, rotation.Y, rotation.Z, rotation.W));
        rotation = new(computed.X, computed.Y, computed.Z, computed.W);
        rotation.ValidateCommitted();
        rotation.Validate();
        var state = GenericEndpoint(1);
        var values = new[] { rotation.X, rotation.Y, rotation.Z, rotation.W };
        for (var i = 0; i < 4; i++) BinaryPrimitives.WriteSingleLittleEndian(state.AsSpan(DynamicOffset(state) + 48 + i * 4), values[i]);
        Assert.Equal(rotation, NamedBody(state, new(1)).Rotation);
        Assert.Throws<ArgumentException>(() => (rotation with { X = float.NaN }).ValidateCommitted());
        Assert.Throws<ArgumentException>(() => default(CanonicalRotation).ValidateCommitted());
    }

    // Story 9R.5b: tables are exactly their populations, so the former unused body and sensor rows no longer exist; the motion
    // payload keeps its unused pieces (room for every admitted substep count). A body record has no tail padding: its sleep lanes
    // fill it (ENGINE-ISLANDS-SLEEP), and DynamicSleepLanesRefuseValuesL5CannotWrite reads them.
    public enum CanonicalPaddingRegion { UnusedMotion }

    [Theory]
    [InlineData(CanonicalPaddingRegion.UnusedMotion)]
    public void GenericCandidateRejectsEveryBoundaryOfZeroRegions(CanonicalPaddingRegion region)
    {
        var source = GenericAdmission();
        var candidate = GenericEndpoint(1);
        var layout = PhysicsGpuAbi.Layout(candidate);
        var motionTail = layout.MotionOffset + PhysicsMotionRead.HeaderBytes +
            checked((int)BinaryPrimitives.ReadUInt32LittleEndian(candidate.AsSpan(layout.MotionOffset))) * PhysicsMotionRead.PieceBytes;
        var (start, length) = region switch
        {
            CanonicalPaddingRegion.UnusedMotion => (motionTail, layout.ElectricalSourcesOffset - motionTail),
            _ => throw new ArgumentOutOfRangeException(nameof(region))
        };
        Assert.True(length > 0);
        var originalMotion = PhysicsGpuAbi.ValidateCandidate(candidate, source, new(1), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        foreach (var offset in new[] { start, start + length / 2, start + length - 1 })
        foreach (var value in new byte[] { 1, 0x80, 0xff })
        {
            var changed = (byte[])candidate.Clone();
            changed[offset] = value; // 0x80 also exercises a negative-zero sign bit in raw-zero storage.
            Assert.ThrowsAny<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(changed, source, new(1), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        }
        var repeated = PhysicsGpuAbi.ValidateCandidate(candidate, source, new(1), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        Assert.Equal(originalMotion.Motion.Count, repeated.Motion.Count);
        Assert.Equal(originalMotion.Motion.FirstOrdinal, repeated.Motion.FirstOrdinal);
        Assert.Equal(originalMotion.Motion.LastOrdinal, repeated.Motion.LastOrdinal);
        for (var ordinal = 0; ordinal < 4; ordinal++)
        {
            Assert.True(originalMotion.Motion.TrySample(new(1), new((ulong)ordinal), out var expected));
            Assert.True(repeated.Motion.TrySample(new(1), new((ulong)ordinal), out var actual));
            Assert.Equal(expected, actual);
        }
    }

    // Story 9A.44: every fixed row's zero padding (a body's motion gap, a static body's sleep lanes, a collider's shape gap and tail, a
    // material's tail) is checked in the world itself, at admission (tick 0) and on every tick. The same nonzero byte in the source and
    // the candidate passes the unchanged-row comparison, so only the padding rule can refuse it.
    public enum FixedRowPadding { BodyMotionGap, StaticSleepLanes, UnownedColliderSensingRegion, ColliderTail, MaterialTail }

    [Theory]
    [InlineData(FixedRowPadding.BodyMotionGap)]
    [InlineData(FixedRowPadding.StaticSleepLanes)]
    [InlineData(FixedRowPadding.UnownedColliderSensingRegion)]
    [InlineData(FixedRowPadding.ColliderTail)]
    [InlineData(FixedRowPadding.MaterialTail)]
    public void FixedRowPaddingMustBeZeroAtAdmissionAndWhenUnchanged(FixedRowPadding region)
    {
        var source = GenericAdmission();
        var candidate = GenericEndpoint(1);
        PhysicsGpuAbi.ValidateCandidate(source, source, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty); // controls: the zero tails admit and commit
        PhysicsGpuAbi.ValidateCandidate(candidate, source, new(1), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        var layout = PhysicsGpuAbi.Layout(candidate);
        var (start, length) = region switch
        {
            FixedRowPadding.BodyMotionGap => (layout.BodyOffset(0) + PhysicsGpuAbi.BodyMotionPaddingOffset,
                PhysicsGpuAbi.BodyCellOffset - PhysicsGpuAbi.BodyMotionPaddingOffset),
            FixedRowPadding.StaticSleepLanes => (StaticOffset(candidate, layout) + PhysicsGpuAbi.BodySleepPhaseOffset,
                PhysicsGpuAbi.BodyBytes - PhysicsGpuAbi.BodySleepPhaseOffset),
            FixedRowPadding.UnownedColliderSensingRegion => (layout.ColliderOffset(0) + PhysicsGpuAbi.ColliderContactLoadOffset,
                PhysicsGpuAbi.ColliderPoseOffset - PhysicsGpuAbi.ColliderContactLoadOffset),
            FixedRowPadding.ColliderTail => (layout.ColliderOffset(0) + PhysicsGpuAbi.ColliderPaddingOffset, PhysicsGpuAbi.ColliderBytes - PhysicsGpuAbi.ColliderPaddingOffset),
            FixedRowPadding.MaterialTail => (layout.MaterialOffset(0) + PhysicsGpuAbi.MaterialPaddingOffset, PhysicsGpuAbi.MaterialBytes - PhysicsGpuAbi.MaterialPaddingOffset),
            _ => throw new ArgumentOutOfRangeException(nameof(region))
        };
        foreach (var offset in new[] { start, start + length - 1 })
        {
            var (paddedSource, paddedCandidate) = ((byte[])source.Clone(), (byte[])candidate.Clone());
            paddedSource[offset] = paddedCandidate[offset] = 1;
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(paddedSource, paddedSource, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(paddedCandidate, paddedSource, new(1), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        }
    }

    // ENGINE-ISLANDS-SLEEP: a dynamic body's sleep lanes hold only what L5 writes (a defined phase; an asleep substep lane of 0 or 1;
    // finite recorded loads; finite, non-negative magnitudes: the awake midpoint speed and spin and the asleep delivered impulse and
    // moment; zero tail padding), so a world holding anything else is refused (failure excluded: a corrupt or hand-edited world resuming
    // with an undefined phase, or a negative recorded magnitude that would pass any growth or delivery comparison). Controls: an asleep
    // body with its reference recorded, and one holding a delivered-load record, commit.
    public enum SleepLaneEdit { None, AsleepRecorded, AsleepWithLoadRecord, UndefinedPhase, AsleepSubstepsTwo, NonFiniteLoad, NegativeMidSpeed,
        NegativeDeliveredImpulse, NonzeroPadding }

    [Theory]
    [InlineData(SleepLaneEdit.None, true)]
    [InlineData(SleepLaneEdit.AsleepRecorded, true)]
    [InlineData(SleepLaneEdit.AsleepWithLoadRecord, true)]
    [InlineData(SleepLaneEdit.UndefinedPhase, false)]
    [InlineData(SleepLaneEdit.AsleepSubstepsTwo, false)]
    [InlineData(SleepLaneEdit.NonFiniteLoad, false)]
    [InlineData(SleepLaneEdit.NegativeMidSpeed, false)]
    [InlineData(SleepLaneEdit.NegativeDeliveredImpulse, false)]
    [InlineData(SleepLaneEdit.NonzeroPadding, false)]
    public void DynamicSleepLanesRefuseValuesL5CannotWrite(SleepLaneEdit edit, bool commits)
    {
        var source = GenericAdmission();
        var candidate = GenericEndpoint(1);
        var body = DynamicOffset(candidate);
        Span<byte> Lane(int offset) => candidate.AsSpan(body + offset);
        void Phase(BodySleepPhase phase, uint substeps)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(Lane(PhysicsGpuAbi.BodySleepPhaseOffset), (uint)phase);
            BinaryPrimitives.WriteUInt32LittleEndian(Lane(PhysicsGpuAbi.BodySleepSubstepsOffset), substeps);
            BinaryPrimitives.WriteSingleLittleEndian(Lane(PhysicsGpuAbi.BodySleepMidSpeedOffset), 0f);
            BinaryPrimitives.WriteSingleLittleEndian(Lane(PhysicsGpuAbi.BodySleepMidSpinOffset), 0f);
            BinaryPrimitives.WriteSingleLittleEndian(Lane(PhysicsGpuAbi.BodySleepDeliveredImpulseOffset), 0f);
            BinaryPrimitives.WriteSingleLittleEndian(Lane(PhysicsGpuAbi.BodySleepDeliveredMomentOffset), 0f);
        }
        switch (edit)
        {
            case SleepLaneEdit.AsleepRecorded: Phase(BodySleepPhase.Asleep, 1); break;
            case SleepLaneEdit.UndefinedPhase: Phase((BodySleepPhase)3, 0); break;
            case SleepLaneEdit.AsleepSubstepsTwo: Phase(BodySleepPhase.Asleep, 2); break;
            case SleepLaneEdit.NonFiniteLoad: BinaryPrimitives.WriteSingleLittleEndian(Lane(PhysicsGpuAbi.BodySleepForceOffset), float.NaN); break;
            case SleepLaneEdit.NegativeMidSpeed: BinaryPrimitives.WriteSingleLittleEndian(Lane(PhysicsGpuAbi.BodySleepMidSpeedOffset), -.001f); break;
            case SleepLaneEdit.NegativeDeliveredImpulse:
                BinaryPrimitives.WriteSingleLittleEndian(Lane(PhysicsGpuAbi.BodySleepDeliveredImpulseOffset), -.001f); break;
            case SleepLaneEdit.NonzeroPadding: BinaryPrimitives.WriteUInt32LittleEndian(Lane(PhysicsGpuAbi.BodySleepPaddingOffset), 1u); break;
            case SleepLaneEdit.AsleepWithLoadRecord:
                Phase(BodySleepPhase.Asleep, 1);
                BinaryPrimitives.WriteUInt32LittleEndian(Lane(PhysicsGpuAbi.BodySleepDeliveriesOffset), 1u);
                BinaryPrimitives.WriteSingleLittleEndian(Lane(PhysicsGpuAbi.BodySleepDeliveredImpulseOffset), .001f);
                break;
        }
        void Commit() => PhysicsGpuAbi.ValidateCandidate(candidate, source, new(1), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        if (commits) Commit();
        else Assert.Throws<ArgumentException>(Commit);
    }

    [Theory]
    [InlineData(0x100u)]
    [InlineData(0x101u)]
    public void UnknownFullWidthCaptureDiscriminantRejects(uint phase)
    {
        const ulong sensor = 0x0123456789ABCDEFUL; // a distinctive identity to find the capture row on the wire
        var read = Stamped(new(new(2), new(0), new(0), Bodies(new(new(1), 2, 0, default, default, default)), Captures: new([CaptureLatch.Clear(new(sensor), new(1))])));
        var response = new WorkshopResponse(new(1), WorkshopResponseKind.Acknowledgement,
            new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), WorkshopSimulationPhase.Building,
            read, Session, default, new(1), new(1), new(1));
        var bytes = WorkshopWireFlatBuffers.EncodeResponse(response);
        var row = bytes.AsSpan().IndexOf(BitConverter.GetBytes(sensor));
        Assert.True(row > 0, "the capture row");
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(row + 16), phase);
        Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(bytes));
    }

    [Fact]
    public void ResponseEncoderRejectsAnInvalidBody()
    {
        var body = new CanonicalBody(new(1), 2, 0, default, default, default);
        var read = Stamped(new(new(2), new(0), new(0), Bodies(body)));
        var response = new WorkshopResponse(new(1), WorkshopResponseKind.Acknowledgement,
            new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), WorkshopSimulationPhase.Building,
            read, Session, default, new(1), new(1), new(1));
        Assert.Equal(response, WorkshopWireFlatBuffers.DecodeResponse(WorkshopWireFlatBuffers.EncodeResponse(response))); // control
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeResponse(response with { Read = read with { Bodies = Bodies(body with { Epoch = 3 }) } }));
    }

    [Fact]
    public async Task ActualRouterReplaysOnlyExactPendingAndCompletedCommand()
    {
        var held = new TaskCompletionSource<byte[]>();
        var applied = new List<WorkshopCommand>();
        var router = new WorkshopCommandRouter(command => { applied.Add(command); return held.Task; });
        var command = new WorkshopCommand(new(1), WorkshopCommandKind.Construct, new(1), new(1), CompiledSceneFixture.Compile(Construction), Session: Session, Cadence: new(1), Projection: new(1));
        var bytes = WorkshopWireFlatBuffers.EncodeCommand(command);
        var first = router.Dispatch(bytes);
        var duplicate = router.Dispatch((byte[])bytes.Clone());
        Assert.Equal(WorkshopCommandRoute.Original, first.Route);
        Assert.Equal(WorkshopCommandRoute.Retained, duplicate.Route);
        var originalReady = first.AwaitOriginalReservation();
        var retainedReady = duplicate.AwaitOriginalReservation();
        Assert.False(originalReady.IsCompleted);
        Assert.False(retainedReady.IsCompleted);
        Assert.Same(first.Response, duplicate.Response);
        Assert.Equal(command.Sequence, duplicate.Sequence);
        Assert.Throws<ArgumentException>(() => router.Dispatch(WorkshopWireFlatBuffers.EncodeCommand(command with { Kind = WorkshopCommandKind.Run, Scene = null })));
        Assert.Throws<ArgumentException>(() => router.Dispatch(WorkshopWireFlatBuffers.EncodeCommand(command with { Epoch = new(2) })));
        var different = command with { Scene = CompiledSceneFixture.Compile(Construction.WithoutInstance(OnlyBall(Construction).Id)) };
        Assert.Throws<ArgumentException>(() => router.Dispatch(WorkshopWireFlatBuffers.EncodeCommand(different)));
        held.SetResult([1, 2, 3]);
        Assert.Equal(new byte[] { 1, 2, 3 }, await first.Response);
        Assert.Equal("1", await originalReady);
        Assert.Empty(await retainedReady);
        var replay = router.Dispatch(WorkshopWireFlatBuffers.EncodeCommand(command));
        Assert.Equal(WorkshopCommandRoute.Retained, replay.Route);
        Assert.Empty(await replay.AwaitOriginalReservation());
        Assert.Same(first.Response, replay.Response);
        Assert.Single(applied);
    }

    [Theory]
    [InlineData(9007199254740991UL, "9007199254740991")]
    [InlineData(9007199254740992UL, "9007199254740992")]
    [InlineData(9007199254740993UL, "9007199254740993")]
    public async Task ManagedReservationReadinessPreservesAdjacentWideIdentities(ulong sequence, string key)
    {
        // The real router starts at 1. Exercise its routed result conversion at the wide ABI boundary.
        var reply = new TaskCompletionSource<byte[]>();
        var original = new WorkshopRoutedCommand(new(sequence), reply.Task, WorkshopCommandRoute.Original);
        var retained = original with { Route = WorkshopCommandRoute.Retained };
        var originalReady = original.AwaitOriginalReservation();
        var retainedReady = retained.AwaitOriginalReservation();
        Assert.False(originalReady.IsCompleted);
        Assert.False(retainedReady.IsCompleted);
        reply.SetResult([]);
        Assert.Equal(key, await originalReady);
        Assert.Empty(await retainedReady);
    }

    [Fact]
    public async Task DisposalRetirementHasNoReservationAndGenuineDispatchFaultEscapes()
    {
        var sequence = new CommandSequence(7);
        var retired = new WorkshopRoutedCommand(sequence, Task.FromException<byte[]>(new WorkshopDispatchRetiredException()),
            WorkshopCommandRoute.Original);
        Assert.Empty(await retired.AwaitOriginalReservation());
        var failed = new WorkshopRoutedCommand(sequence, Task.FromException<byte[]>(new InvalidOperationException("Worker fault.")),
            WorkshopCommandRoute.Original);
        Assert.Equal("Worker fault.", (await Assert.ThrowsAsync<InvalidOperationException>(failed.AwaitOriginalReservation)).Message);
    }

    [Fact]
    public void ScheduleAbortAttemptsBothRecipientsAndPreservesTheirFailures()
    {
        using var browser = new WorkshopActivationAnimationTests.NativeClient();
        var endpoint = browser.Client.Observation.Query(browser.Client.Observation.Session, WorkshopObservationQuery.Committed).Value
            with { Scene = browser.InstalledScene };
        var browserFailure = new InvalidOperationException("Browser Abort send failed.");
        var animationFailure = new InvalidOperationException("Animation Abort send failed.");
        var attempts = new List<WorkshopRuntimeRole>();
        var coordinator = RuntimeTestServices.Core.Scheduling.CreateInstallation(default, () => new(0), (bytes, recipient) =>
        {
            if (WorkshopScheduleWire.ReadHeader(bytes).Kind != ScheduleControlKind.Abort) return;
            attempts.Add(recipient);
            throw recipient == WorkshopRuntimeRole.Browser ? browserFailure : animationFailure;
        });
        var owner = new CommandSequence(1);
        coordinator.Prepare(owner, endpoint, ScheduleTransition.Configure);
        Assert.True(coordinator.Pending);
        var failures = Assert.Throws<AggregateException>(() => coordinator.Abort(owner));
        Assert.Equal(new[] { WorkshopRuntimeRole.Browser, WorkshopRuntimeRole.Animation }, attempts);
        Assert.Collection(failures.InnerExceptions, error => Assert.Same(browserFailure, error), error => Assert.Same(animationFailure, error));
        Assert.False(coordinator.Pending);
        Assert.Null(coordinator.Installed);
    }

    // One-way installation: retirement aborts an uncommitted candidate at each recipient its Prepare reached and never retires a
    // committed installation; a newer candidate is prepared at once, with no earlier stage left to drain.
    [Fact]
    public void RetirementAbortsOnlyAnUncommittedCandidateAndNeverDelaysTheNext()
    {
        using var browser = new WorkshopActivationAnimationTests.NativeClient();
        var endpoint = browser.Client.Observation.Query(browser.Client.Observation.Session, WorkshopObservationQuery.Committed).Value
            with { Scene = browser.InstalledScene };
        var controls = new List<ScheduleControlHeader>();
        var coordinator = RuntimeTestServices.Core.Scheduling.CreateInstallation(default, () => new(0),
            (bytes, _) => controls.Add(WorkshopScheduleWire.ReadHeader(bytes)));
        (ScheduleControlKind, WorkshopRuntimeRole)[] Sent() => [.. controls.Select(control => (control.Kind, control.Recipient))];
        coordinator.Prepare(endpoint.Sequence, endpoint, ScheduleTransition.Configure);
        coordinator.Retire();
        Assert.Equal([(ScheduleControlKind.Prepare, WorkshopRuntimeRole.Browser), (ScheduleControlKind.Prepare, WorkshopRuntimeRole.Animation),
            (ScheduleControlKind.Abort, WorkshopRuntimeRole.Browser), (ScheduleControlKind.Abort, WorkshopRuntimeRole.Animation)], Sent());
        Assert.False(coordinator.Pending);

        controls.Clear();
        var newer = endpoint with { Sequence = new(endpoint.Sequence.Value + 1), Projection = new(endpoint.Projection.Value + 1) };
        coordinator.Prepare(newer.Sequence, newer, ScheduleTransition.Configure);
        var settings = newer.Scene!.Settings;
        coordinator.Commit(new(settings.Simulation, settings.Physical, newer.Cadence), null, () => [], _ => { });
        Assert.Equal([(ScheduleControlKind.Prepare, WorkshopRuntimeRole.Browser), (ScheduleControlKind.Prepare, WorkshopRuntimeRole.Animation),
            (ScheduleControlKind.Commit, WorkshopRuntimeRole.Browser), (ScheduleControlKind.Commit, WorkshopRuntimeRole.Animation)], Sent());
        Assert.All(controls, control => Assert.Equal(newer.Projection, control.Projection));
        Assert.False(coordinator.Pending);

        controls.Clear();
        coordinator.Retire();
        Assert.Empty(controls);
        Assert.Equal(newer.Projection, coordinator.Installed!.Value.World.Epoch);
    }

    [Fact]
    public void ScheduleCommitRequiresAndRunsInstallationBeforePublishing()
    {
        using var browser = new WorkshopActivationAnimationTests.NativeClient();
        var endpoint = browser.Client.Observation.Query(browser.Client.Observation.Session, WorkshopObservationQuery.Committed).Value
            with { Scene = browser.InstalledScene };
        var installed = false;
        var commits = 0;
        var coordinator = RuntimeTestServices.Core.Scheduling.CreateInstallation(default, () => new(0), (bytes, _) =>
        {
            if (WorkshopScheduleWire.ReadHeader(bytes).Kind != ScheduleControlKind.Commit) return;
            Assert.True(installed);
            commits++;
        });
        var profile = new WorkshopGpuProfile(endpoint.Scene!.Settings.Simulation, endpoint.Scene.Settings.Physical, endpoint.Cadence);
        Assert.Throws<InvalidOperationException>(() => coordinator.Commit(profile, null, () => [], _ => installed = true));
        Assert.False(installed);
        coordinator.Prepare(new(1), endpoint, ScheduleTransition.Configure);
        Assert.Throws<ArgumentNullException>(() => coordinator.Commit(profile, null, () => [], null!));
        Assert.Equal(0, commits);
        Assert.Null(coordinator.Installed);
        coordinator.Commit(profile, null, () => [], received =>
        {
            Assert.Equal(endpoint.Sequence, received.Sequence);
            installed = true;
        });
        Assert.Equal(2, commits);
        Assert.Equal(endpoint.Projection, coordinator.Installed!.Value.World.Epoch);
    }

    [Fact]
    public async Task MalformedAndOutOfOrderInputsDoNotConsumeNextReliableIdentity()
    {
        var seen = new List<CommandSequence>();
        var router = new WorkshopCommandRouter(command => { seen.Add(command.Sequence); return Task.FromResult(Array.Empty<byte>()); });
        var next = new WorkshopCommand(new(1), WorkshopCommandKind.Run, new(1), new(1), null, Session: Session, Cadence: new(1), Projection: new(1));
        var encoded = WorkshopWireFlatBuffers.EncodeCommand(next);
        Assert.Equal(WireFaultReason.Truncated, Assert.Throws<WireFaultException>(() => router.Dispatch(encoded[..^1])).Reason);
        Assert.Equal(WireFaultReason.TrailingBytes, Assert.Throws<WireFaultException>(() => router.Dispatch([.. encoded, 0])).Reason);
        Assert.Throws<ArgumentException>(() => router.Dispatch(WorkshopWireFlatBuffers.EncodeCommand(next with { Sequence = new(2) })));
        await router.Dispatch(encoded).Response;
        Assert.Equal(new[] { new CommandSequence(1) }, seen);
    }

    [Fact]
    public async Task ActualRouterDispatchesEachCommandOnceAndReturnsItsSequence()
    {
        var applied = new List<WorkshopCommand>();
        var router = new WorkshopCommandRouter(command => { applied.Add(command); return Task.FromResult(new byte[] { 42 }); });
        var command = new WorkshopCommand(new(1), WorkshopCommandKind.Run, new(1), new(1), null, Session: Session, Cadence: new(1), Projection: new(1));
        var routed = router.Dispatch(WorkshopWireFlatBuffers.EncodeCommand(command));
        Assert.Equal(new CommandSequence(1), routed.Sequence);
        Assert.Equal(new byte[] { 42 }, await routed.Response);
        Assert.Equal(new CommandSequence(1), Assert.Single(applied).Sequence);
        Assert.Equal(new CommandSequence(2), router.Dispatch(WorkshopWireFlatBuffers.EncodeCommand(command with { Sequence = new(2) })).Sequence);
        Assert.Equal(2, applied.Count);
    }

    // Story 9A.3: the fixed 64/128-byte memory wire is deleted. Memory observation is the typed ObserveMemory command, answered by its
    // acknowledgement's measurement on the one codec (TypedTransportCommandTests).
}
