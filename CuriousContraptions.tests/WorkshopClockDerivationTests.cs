using CuriousContraptions.Gpu;
using System.Collections.Immutable;

namespace CuriousContraptions.Tests;

/// <summary>
/// Story 9.4b P10 and Murdoch-2 H2/M1: the Simulation never trusts the clock master's derived domain once. How long the
/// device takes to answer is measured and carried with every reply, never required to be short; only an exchange longer than an
/// asker waits is no evidence. A running session slews a small measured drift under the same epoch
/// (requester mappings keep their calibration) and re-derives a large one under a new epoch (every requester mapping
/// recalibrates as counted, typed telemetry). Unanswered and inconclusive checks are counted, never fatal. Every other
/// loss of a mapping's calibration is a counted recalibration too.
/// </summary>
public sealed class WorkshopClockDerivationTests
{
    private const long Bound = WorkshopClockDerivation.BoundNanoseconds;
    private const long Step = WorkshopClockDerivation.SlewStepNanoseconds;
    private static readonly ClockDerivationEpoch Initial = new(0);

    private static (WorkshopDiagnostic[] Output, T Result) Capture<T>(IWorkshopDiagnostics journal, Func<T> action)
    {
        var before = journal.Snapshot().Length;
        var result = action();
        var records = journal.Snapshot()[before..];
        var role = records.Any(record => record is ClockDerivationDiagnostic or ClockWideOffsetDiagnostic)
            ? WorkshopRuntimeRole.Simulation : WorkshopRuntimeRole.Browser;
        var encoded = WorkshopWireFlatBuffers.EncodeObservations(new(Peer.Session, role, records.ToImmutableArray()));
        return (WorkshopWireFlatBuffers.DecodeObservations(encoded).Records.ToArray(), result);
    }

    private static WorkshopClockDerivation Qualified()
    {
        var derivation = new WorkshopClockDerivation();
        Capture(derivation.Diagnostics, () =>
        {
            // Integral offsets (7812 and 15624 ns), so the derived offset of a master at the bracket midpoint is exactly 0.
            for (var i = 0; i < WorkshopClockDerivation.StartupExchanges; i++)
                derivation.Qualify(new(100000000 + i, 100000000 + i + 7812, 100000000 + i + 15624, Initial));
            return 0;
        });
        Assert.True(derivation.IsQualified);
        Assert.Equal(0, derivation.StartupCorrection); // the master reads at the bracket midpoints: no offset
        derivation.Adopt(Initial);
        return derivation;
    }

    [Fact]
    public void StartupCountsEveryExchangeWithinTheWaitAndRetriesLongerOrMissingOnes()
    {
        var derivation = new WorkshopClockDerivation();
        Assert.Equal(ClockDerivationOutcome.Consistent, derivation.Qualify(new(100000000, 100000000 - Bound, 100010000, Initial))); // lower edge
        Assert.Equal(ClockDerivationOutcome.Consistent, derivation.Qualify(new(100000000, 100010000 + Bound, 100010000, Initial))); // upper edge
        // Longer than an asker waits: no evidence, even with the master inside it; it is retried.
        Assert.Equal(ClockDerivationOutcome.Inconclusive, derivation.Qualify(new(100000000, 100500000, 102000001, Initial)));
        Assert.Equal(ClockDerivationOutcome.Consistent,
            derivation.Qualify(new(0, 10000, WorkshopClockDerivation.MaximumBracketNanoseconds, Initial))); // the longest that is evidence
        derivation.QualificationMissed();
        Assert.Equal((3, 4, 1, 1), (derivation.Qualified, derivation.StartupAttempts, derivation.StartupInconclusive, derivation.StartupUnanswered));
        // Blind hunter 9: a narrow exchange admitting no correction in common with the others (scheduling jitter) is an
        // outlier, set aside within a bounded allowance instead of refusing the session.
        Assert.Equal(ClockDerivationOutcome.Consistent, derivation.Qualify(new(100000000, 100000000 - Bound - 1, 100010000, Initial)));
        Assert.Equal(4, derivation.Qualified);
        Assert.False(derivation.IsQualified);
        var (output, _) = Capture(derivation.Diagnostics, () =>
        {
            for (var i = 4; i < WorkshopClockDerivation.StartupExchanges; i++) derivation.Qualify(new(100000000, 100005000, 100010000, Initial));
            return 0;
        });
        Assert.True(derivation.IsQualified);
        Assert.Equal(1, derivation.StartupOutliers);
        Assert.Contains(output, record => record is ClockDerivationDiagnostic { Report: ClockDerivationReport.Startup }); // the startup counters are typed telemetry
        Assert.Equal(1, Assert.IsType<ClockDerivationDiagnostic>(Assert.Single(output)).StartupInconclusive);
        Assert.Throws<InvalidOperationException>(() => derivation.Qualify(new(100000000, 100005000, 100010000, Initial)));
    }

    // D14 amended (coordinator, 19 Oct 2026; Murdoch-2 R2-F3): each worker's time origin carries its own host-clock
    // reference, so a host clock step can put a legitimate session's offset beyond the declared 0.1 ms uncertainty. The
    // offset is measured and corrected either way: a wide one is accepted, recorded once as typed counted telemetry, and
    // the correction is applied. (Formerly reviewer mutation M-C8 required this 1 ms offset to refuse the session.)
    [Fact]
    public void AStartupOffsetBeyondTheDeclaredUncertaintyIsAcceptedRecordedOnceAndApplied()
    {
        var ahead = new WorkshopClockDerivation();
        var (output, _) = Capture(ahead.Diagnostics, () =>
        {
            for (var i = 0; i < WorkshopClockDerivation.StartupExchanges; i++) ahead.Qualify(new(200000000 + i, 201005000 + i, 200010000 + i, Initial));
            return 0;
        });
        Assert.True(ahead.IsQualified);
        var wide = Assert.Single(output.OfType<ClockWideOffsetDiagnostic>());
        var offset = wide.Offset;
        Assert.InRange(offset, -1_000_000L - Bound, -1_000_000L + Bound);
        Assert.True(wide.AdmittedLower <= offset && offset <= wide.AdmittedUpper);
        Assert.Equal(WorkshopClockDerivation.WideStartupOffsetNanoseconds, wide.DeclaredUncertainty);
        Assert.Equal(1UL, wide.Count);
        Assert.Equal(1UL, ahead.WideStartupOffsets);
        // Applied: the master installs the derived correction, and its corrected readings are consistent.
        Assert.Equal(offset, ahead.StartupCorrection);
        ahead.Adopt(Initial);
        Assert.Equal(offset, ahead.Correction);
        Assert.Equal(ClockDerivationOutcome.Consistent, ahead.Check(new(400000000, 400005000, 400010000, Initial), out var correction));
        Assert.Equal(offset, correction);
        Assert.Equal(1UL, ahead.WideStartupOffsets); // recorded once, at startup
        // Control: an offset within the declared uncertainty qualifies with its Startup record and no wide record.
        var narrow = new WorkshopClockDerivation();
        var (narrowOutput, _) = Capture(narrow.Diagnostics, () =>
        {
            for (var i = 0; i < WorkshopClockDerivation.StartupExchanges; i++) narrow.Qualify(new(100000000 + i, 100000000 + i + 7812, 100000000 + i + 15624, Initial));
            return 0;
        });
        Assert.Contains(narrowOutput, record => record is ClockDerivationDiagnostic { Report: ClockDerivationReport.Startup });
        Assert.DoesNotContain(narrowOutput, record => record is ClockWideOffsetDiagnostic);
        Assert.Equal(0UL, narrow.WideStartupOffsets);
    }

    // The Chrome start that the old rule refused (candidate/e2e-cumulative-run1.log): the master read 27.5 us before the
    // Simulation bracket [79.795, 79.800] ms. A constant offset between the contexts' time origins is derived, installed
    // under the initial epoch before any check, and later exchanges stamped with it are consistent.
    [Fact]
    public void AConstantOffsetBetweenTheContextsTimeOriginsIsDerivedAtStartupNotRefused()
    {
        var derivation = new WorkshopClockDerivation();
        var (startup, _) = Capture(derivation.Diagnostics, () =>
        {
            for (var i = 0; i < WorkshopClockDerivation.StartupExchanges; i++)
                derivation.Qualify(new(79795000 + i, 79770020 + i, 79800000 + i, Initial));
            return 0;
        });
        var correction = derivation.StartupCorrection;
        Assert.InRange(correction, 27000L, 28000L);
        // Typed per-session telemetry of the derived offset and how tightly the exchanges pinned it.
        var startupRecord = Assert.IsType<ClockDerivationDiagnostic>(Assert.Single(startup));
        Assert.Equal(correction, startupRecord.PendingCorrection);
        Assert.Equal(5000L + 2 * Bound, startupRecord.AdmittedUpper - startupRecord.AdmittedLower);
        Assert.Throws<InvalidOperationException>(() => derivation.Check(new(500000000, 500004000, 500008000, Initial), out _));
        derivation.Adopt(Initial);
        Assert.Equal((Initial, correction), (derivation.Epoch, derivation.Correction));
        var stamped = 500004000L - 27500 + correction;
        Assert.Equal(ClockDerivationOutcome.Consistent, derivation.Check(new(500000000, stamped, 500008000, Initial), out _));
        Assert.Throws<InvalidOperationException>(() => derivation.StartupCorrection);
    }

    // Coordinator condition (D14 revision): after startup the running checks measure against the derived offset, so an
    // offset that keeps drifting is still followed: slower than the 50 ppm slew it is slewed under the same epoch and every
    // check stays within the bound; faster, the error grows past 0.1 ms and is re-derived under the next epoch.
    [Theory]
    [InlineData(2000L, false)] // 20 ppm: within the slew rate
    [InlineData(12000L, true)]  // 120 ppm: outruns the slew, re-derived
    public void ADriftingTimeOriginOffsetIsFollowedAfterTheDerivedStartupOffset(long driftPerCheck, bool rederives)
    {
        const long origin = 27500; // the master reads this much early at startup (the observed Chrome case)
        const long half = 7812; // half the integral 15624 ns bracket
        var derivation = new WorkshopClockDerivation();
        Capture(derivation.Diagnostics, () =>
        {
            for (var i = 0; i < WorkshopClockDerivation.StartupExchanges; i++)
                derivation.Qualify(new(100000000 + i, 100000000 + i + half - origin, 100000000 + i + 2 * half, Initial));
            return 0;
        });
        Assert.InRange(derivation.StartupCorrection, origin, origin);
        derivation.Adopt(Initial);
        var outcomes = new List<ClockDerivationOutcome>();
        var worst = 0L;
        Capture(derivation.Diagnostics, () =>
        {
            for (var check = 1; check <= 60; check++)
            {
                var before = 200_000_000L + check * 1_000_000L;
                var offset = origin + driftPerCheck * check; // the master's true lag behind the Simulation now
                var stamped = before + half - offset + derivation.Correction;
                var outcome = derivation.Check(new(before, stamped, before + 2 * half, derivation.Epoch), out _);
                outcomes.Add(outcome);
                worst = Math.Max(worst, Math.Abs(before + half - stamped));
                if (outcome == ClockDerivationOutcome.Slewed) derivation.Adopt(derivation.Epoch);
                if (outcome == ClockDerivationOutcome.Rederived) derivation.Adopt(new(derivation.Epoch.Value + 1));
            }
            return 0;
        });
        Assert.Contains(ClockDerivationOutcome.Slewed, outcomes);
        Assert.Equal(rederives, outcomes.Contains(ClockDerivationOutcome.Rederived));
        var final = origin + driftPerCheck * 60;
        var lag = half + derivation.Uncertainty; // a check corrects only once its reading leaves the bracket by more than the uncertainty
        if (!rederives)
        {
            Assert.Equal(Initial, derivation.Epoch);
            Assert.InRange(derivation.Correction, final - lag - Step - driftPerCheck, final + Bound);
            Assert.True(worst <= lag + driftPerCheck, $"worst error {worst} ms");
        }
        else
        {
            Assert.True(derivation.Epoch.Value >= 1);
            Assert.InRange(derivation.Correction, final - WorkshopClockDerivation.RederiveThresholdNanoseconds - driftPerCheck - lag, final + Bound);
        }
    }

    [Fact]
    public void AStartWhoseExchangesDoNotAgreeAsksAgainUntilTheyDo()
    {
        // failure: a clock that is set while the game starts ends the start. Two masters 1 ms apart in turn: too few exchanges agree.
        var derivation = new WorkshopClockDerivation();
        for (var i = 0; i < WorkshopClockDerivation.StartupExchanges; i++)
            derivation.Qualify(new(100000000 + i, 100000000 + i + 5000 + (i % 2) * 1_000_000, 100000000 + i + 10000, Initial));
        Assert.False(derivation.IsQualified);
        Assert.Throws<InvalidOperationException>(() => derivation.StartupCorrection);
        // From now on the master stays an hour behind, before the session's first moment, and only what is asked from now on counts.
        const long hour = 3_600_000_000_000;
        for (var i = 0; i < WorkshopClockDerivation.StartupExchanges; i++)
            derivation.Qualify(new(200000000 + i, 200005000 + i - hour, 200010000 + i, Initial));
        Assert.True(derivation.IsQualified);
        Assert.Equal(hour, derivation.StartupCorrection);
        Assert.Equal(0, derivation.StartupOutliers);
    }

    /// <summary>The master may read a time before the session's first moment. failure: its answer is refused as a foreign one, which ends
    /// the session.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(-5_000_000)]
    public void AnAnswerFromBeforeTheSessionBeganIsPassedOverAndTheNextOneCounts(long reading)
    {
        var map = Ready(Initial);
        Assert.Equal(ClockProbeOutcome.Reversed, Answer(320_000_000, reading));
        Assert.True(map.IsQualified);
        Assert.Equal(ClockProbeOutcome.Accepted, Answer(570_000_000, 620_000_000));

        ClockProbeOutcome? Answer(long asked, long read)
        {
            var probe = map.BeginProbe(new(asked))!.Value;
            var reply = WorkshopClockWire.EncodeReply(WorkshopClockWire.EncodeProbe(probe, Peer), Peer, new(read), new(read), Initial, 0);
            return map.ReceiveEncoded(reply, new(asked))?.Outcome;
        }
    }

    [Fact]
    public void OneJitteredExchangeAmongTheStartupExchangesIsSetAsideAndTheOffsetComesFromTheRest()
    {
        var derivation = new WorkshopClockDerivation();
        Capture(derivation.Diagnostics, () =>
        {
            derivation.Qualify(new(99000000, 99500000, 99010000, Initial)); // 0.49 ms late: no correction in common with the others
            for (var i = 1; i < WorkshopClockDerivation.StartupExchanges; i++)
                derivation.Qualify(new(100000000 + i, 100000000 + i + 7812, 100000000 + i + 15624, Initial));
            return 0;
        });
        Assert.True(derivation.IsQualified);
        Assert.Equal(1, derivation.StartupOutliers);
        Assert.Equal(0, derivation.StartupCorrection);
    }

    // Defect: a slow device, whose clock context answers late or slowly, is refused because time has passed.
    [Fact]
    public void AStartWhoseMasterAnswersLateAndSlowlyStillQualifies()
    {
        var derivation = new WorkshopClockDerivation();
        for (var i = 0; i < 30_000; i++) // a minute of 2 ms waits, with a slow answer after each
        {
            derivation.QualificationMissed();
            Assert.Equal(ClockDerivationOutcome.Inconclusive, derivation.Qualify(new(100000000, 100500000, 102000001, Initial)));
        }
        Assert.False(derivation.IsQualified);
        for (var i = 0; i < WorkshopClockDerivation.StartupExchanges; i++)
            derivation.Qualify(new(100000000 + i, 100000000 + i + 7812, 100000000 + i + 15624, Initial));
        Assert.True(derivation.IsQualified);
    }

    // Defect: a phone that needs 100 to 600 us to wake a waiting worker is refused, although it answers steadily.
    [Theory]
    [InlineData(40_000L)]
    [InlineData(100_000L)]
    [InlineData(300_000L)]
    [InlineData(600_000L)]
    public void ADeviceThatIsNeverFastStartsAndItsClockCarriesHowFarItMayBeOff(long roundTrip)
    {
        var derivation = new WorkshopClockDerivation();
        for (var i = 0; i < WorkshopClockDerivation.StartupExchanges; i++)
            derivation.Qualify(new(100_000_000 + i, 100_000_000 + i + roundTrip / 2, 100_000_000 + i + roundTrip, Initial));
        Assert.True(derivation.IsQualified);
        // The master may have read its clock at any moment of the round trip.
        Assert.InRange(derivation.Uncertainty, roundTrip / 2, roundTrip / 2 + Bound);
    }

    // Defect: slow answers around a fast one make the clock of the whole session as uncertain as they are.
    [Fact]
    public void OneFastAnswerAmongManySlowOnesDecidesHowFarTheClockMayBeOff()
    {
        var derivation = new WorkshopClockDerivation();
        for (var i = 0; i < WorkshopClockDerivation.StartupExchanges; i++)
        {
            var roundTrip = i == 40 ? 10_000L : 1_500_000L;
            derivation.Qualify(new(100_000_000 + i, 100_000_000 + i + roundTrip / 2, 100_000_000 + i + roundTrip, Initial));
        }
        Assert.InRange(derivation.Uncertainty, 5_000, 5_000 + Bound);
    }

    /// <summary>A device seen from outside: <c>time</c> is the simulation's clock, which the master's stamps must follow. Its clock
    /// context reads 27.5 us early and drifts 20 ppm; the requester's clock has its own origin and drifts 100 ppm. An exchange takes
    /// <paramref name="usual"/>, every <paramref name="every"/>th one <paramref name="other"/>, and the wake that costs the time falls in turn
    /// before the answer, after it and on both sides. Clocks are read in steps of <paramref name="tick"/>.</summary>
    private sealed class AnsweringDevice(long usual, long other, int every, long tick)
    {
        private const long WaitNanoseconds = WorkshopClockDerivation.ExchangeTimeoutMilliseconds * 1_000_000L;
        private int _checks, _probes;
        public WorkshopClockDerivation Derivation { get; } = new();
        public WorkshopClockMapping Mapping { get; } = new(Peer);

        private long Read(long time) => time / tick * tick;
        private long Master(long time) => Read(time - 27_500 + time / 50_000) + Derivation.Correction;
        public MonotonicNanoseconds Requester(long time) => new(Read(7_000_000 + time + time / 10_000));
        private (long Out, long RoundTrip) Next(ref int count)
        {
            var roundTrip = ++count % every == 0 ? other : usual;
            return (roundTrip * (count % 3) / 2, roundTrip);
        }
        private ClockDerivationExchange? Exchange(long time, out long taken)
        {
            var (outward, roundTrip) = Next(ref _checks);
            taken = Math.Min(roundTrip, WaitNanoseconds);
            return roundTrip > WaitNanoseconds ? null : new(Read(time), Master(time + outward), Read(time + roundTrip), Derivation.Epoch);
        }
        public long Start(long time)
        {
            while (!Derivation.IsQualified)
            {
                if (Exchange(time, out var taken) is { } exchange) Derivation.Qualify(exchange); else Derivation.QualificationMissed();
                time += taken;
            }
            _ = Derivation.StartupCorrection;
            Derivation.Adopt(Initial);
            return time;
        }
        /// <summary>The simulation's periodic check: up to four exchanges in one wait, of which the narrowest counts.</summary>
        public void Check(long time)
        {
            ClockDerivationExchange? best = null;
            var spent = 0L;
            for (var i = 0; i < WorkshopClockDerivation.CheckExchangeLimit && spent < WaitNanoseconds; i++)
            {
                var exchange = Exchange(time + spent, out var taken);
                spent += taken;
                if (exchange is not { } answered || spent > WaitNanoseconds) break;
                if (best is not { } kept || answered.After - answered.Before < kept.After - kept.Before) best = answered;
                if (Derivation.IsNarrow(answered)) break;
            }
            if (best is not { } used) { Derivation.Missed(); return; }
            var outcome = Derivation.Check(used, out _);
            if (outcome == ClockDerivationOutcome.Slewed) Derivation.Adopt(Derivation.Epoch);
            if (outcome == ClockDerivationOutcome.Rederived) Derivation.Adopt(new(Derivation.Epoch.Value + 1));
        }
        public void Probe(long time)
        {
            if (Mapping.BeginProbe(Requester(time)) is not { } probe) return;
            var (outward, roundTrip) = Next(ref _probes);
            var master = new MonotonicNanoseconds(Master(time + outward));
            Mapping.Receive(new(probe, master, master, Requester(time + roundTrip), Derivation.Epoch) { DerivationUncertainty = checked((uint)Derivation.Uncertainty) });
        }
    }

    // The owner's phone. Defects: the start is refused; the game starts but matches its clocks again and again (the picture
    // stops each time); a change from one slow exchange to another moves the picture back or holds it.
    [Theory]
    [InlineData(40_000L, 40_000L, 1, 1L)]
    [InlineData(100_000L, 100_000L, 1, 1L)]
    [InlineData(300_000L, 300_000L, 1, 1L)]
    [InlineData(600_000L, 600_000L, 1, 1L)]
    [InlineData(100_000L, 2_000_000L, 5, 1L)] // now and then the device answers in 2 to 5 ms
    [InlineData(100_000L, 5_000_000L, 7, 1L)]
    [InlineData(600_000L, 5_000_000L, 4, 1L)]
    [InlineData(1_000_000L, 5_000_000L, 2, 1L)] // and every second time
    [InlineData(600_000L, 40_000L, 16, 1L)]
    [InlineData(100_000L, 100_000L, 1, 20_000L)] // a browser whose clock moves in steps of 20 us
    [InlineData(600_000L, 5_000_000L, 4, 20_000L)]
    public void ASlowDeviceStartsAndItsPictureMovesForwardInEveryFrame(long usual, long other, int every, long tick)
    {
        foreach (var frame in new[] { 16_666_667L, 8_333_333L })
        {
            var device = new AnsweringDevice(usual, other, every, tick);
            var time = device.Start(100_000_000);
            var nextCheck = time;
            long? shown = null;
            for (var end = time + 20_000_000_000; time < end; time += frame)
            {
                if (time >= nextCheck) { device.Check(time); nextCheck += WorkshopClockDerivation.CheckIntervalMilliseconds * 1_000_000L; }
                var matched = device.Mapping.TryMasterNow(device.Requester(time), out var now);
                Assert.True(matched || shown is null, $"The picture stopped at {time}: {device.Mapping.State}.");
                if (matched)
                {
                    Assert.True(now.Lower <= time && time <= now.Upper, $"At {time} the clock was taken for [{now.Lower}, {now.Upper}].");
                    Assert.True(shown is null || now.Lower > shown, $"The picture did not move forward at {time}.");
                    shown = (long)now.Lower;
                }
                device.Probe(time);
            }
            Assert.NotNull(shown);
            Assert.Equal((0UL, 0UL), (device.Mapping.Recalibrations, device.Derivation.Rederivations));
        }
    }

    [Theory]
    [InlineData(-1, -1, 0)]
    [InlineData(2, 1, 1)] // reversed bracket
    public void AMalformedExchangeRejects(long before, long master, long after)
    {
        Assert.Throws<ArgumentException>(() => new WorkshopClockDerivation().Qualify(new(before, master, after, Initial)));
        Assert.Throws<ArgumentException>(() => Qualified().Check(new(before, master, after, Initial), out _));
    }

    [Fact]
    public void AConsistentCheckChangesNothingAndReportsNothing()
    {
        var derivation = Qualified();
        var (output, outcome) = Capture(derivation.Diagnostics, () => derivation.Check(new(500000000, 500004000, 500008000, Initial), out var correction)
            == ClockDerivationOutcome.Consistent && correction == 0);
        Assert.True(outcome);
        Assert.Empty(output);
        Assert.Equal((1UL, 0UL, 0UL, Initial), (derivation.Checks, derivation.Slews, derivation.Rederivations, derivation.Epoch));
    }

    [Fact]
    public void AnExchangeLongerThanTheWaitIsInconclusiveEvenWithTheMasterInside()
    {
        var derivation = Qualified();
        Assert.Equal(ClockDerivationOutcome.Inconclusive, derivation.Check(new(500000000, 500500000, 502000001, Initial), out var correction));
        Assert.Equal((0L, 1UL), (correction, derivation.Inconclusive));
    }

    // Murdoch-2 M1: a small drift is slewed by at most one step per check under the same epoch, so no requester mapping
    // recalibrates; it converges until the reading is consistent.
    [Fact]
    public void ASmallDriftSlewsUnderTheSameEpochByAtMostOneStepPerCheckUntilConsistent()
    {
        var derivation = Qualified();
        const long drift = 50000; // the master reads 50 us late: more than its uncertainty hides, within the re-derivation threshold
        var outcomes = new List<ClockDerivationOutcome>();
        for (var check = 0; check < 10; check++)
        {
            var before = 500_000_000L + check * 1_000_000L;
            var master = before + 4000 + drift + derivation.Correction;
            var outcome = derivation.Check(new(before, master, before + 8000, derivation.Epoch), out var correction);
            outcomes.Add(outcome);
            if (outcome == ClockDerivationOutcome.Slewed)
            {
                Assert.InRange(derivation.Correction - correction, 1, Step);
                derivation.Adopt(derivation.Epoch);
            }
        }
        Assert.Equal(Initial, derivation.Epoch);
        Assert.Equal(ClockDerivationOutcome.Slewed, outcomes[0]);
        Assert.Equal(ClockDerivationOutcome.Consistent, outcomes[^1]);
        Assert.InRange(derivation.Correction, -drift, -drift + 4000 + derivation.Uncertainty);
        Assert.Equal(0UL, derivation.Rederivations);
        Assert.Throws<InvalidOperationException>(() => derivation.Adopt(new(1)));
    }

    [Fact]
    public void ALargeDriftRederivesToTheBracketMidpointUnderTheNextEpoch()
    {
        var derivation = Qualified();
        var (output, result) = Capture(derivation.Diagnostics, () => (derivation.Check(new(500000000, 501004000, 500008000, Initial), out var correction), correction));
        Assert.Equal(ClockDerivationOutcome.Rederived, result.Item1);
        Assert.Equal(-1_000_000L, result.Item2);
        var record = Assert.IsType<ClockDerivationDiagnostic>(Assert.Single(output));
        Assert.Equal(ClockDerivationOutcome.Rederived, record.Outcome);
        Assert.Equal(1UL, record.Rederivations);
        Assert.Equal(result.Item2, record.PendingCorrection);
        // The correction takes effect only when the ring installed it under the next epoch.
        Assert.Throws<InvalidOperationException>(() => derivation.Check(new(600000000, 600004000, 600008000, Initial), out _));
        Assert.Throws<InvalidOperationException>(() => derivation.Adopt(Initial));
        derivation.Adopt(new(1));
        Assert.Equal((new ClockDerivationEpoch(1), result.Item2), (derivation.Epoch, derivation.Correction));
        // The new correction is as uncertain as the one exchange it rests on.
        Assert.InRange(derivation.Uncertainty, 4000, 4000 + Bound);
        // An exchange still stamped under the old epoch is a protocol violation, not a drift.
        Assert.Throws<InvalidOperationException>(() => derivation.Check(new(600000000, 600004000, 600008000, Initial), out _));
        Assert.Equal(ClockDerivationOutcome.Consistent, derivation.Check(new(600000000, 600004000, 600008000, new(1)), out _));
        Assert.Throws<InvalidOperationException>(() => derivation.Adopt(new(2)));
    }

    [Fact]
    public void InconclusiveAndUnansweredChecksAreCountedReportingTheFirstOfEachRunAndASummaryEveryHundredChecks()
    {
        var derivation = Qualified();
        var (output, outcomes) = Capture(derivation.Diagnostics, () => new[]
        {
            derivation.Check(new(500000000, 503000000, 502000001, Initial), out _),
            derivation.Check(new(510000000, 513000000, 512000001, Initial), out _),
        });
        Assert.Equal(new[] { ClockDerivationOutcome.Inconclusive, ClockDerivationOutcome.Inconclusive }, outcomes);
        Assert.Single(output);
        Assert.Equal((2UL, 0UL, 0L), (derivation.Inconclusive, derivation.Rederivations, derivation.Correction));
        var (missed, _) = Capture(derivation.Diagnostics, () => { derivation.Missed(); derivation.Missed(); return 0; });
        Assert.Equal(2UL, derivation.Unanswered);
        Assert.Single(missed); // the first unanswered check of the run
        derivation.Retried(); // a wide exchange retried within a check is counted, not a check of its own
        Assert.Equal((1UL, 4UL), (derivation.CheckRetries, derivation.Checks));
        var (summary, _) = Capture(derivation.Diagnostics, () =>
        {
            while (derivation.Checks < WorkshopClockDerivation.SummaryInterval) derivation.Check(new(520000000, 520004000, 520008000, Initial), out _);
            return 0;
        });
        Assert.Contains(summary, record => record is ClockDerivationDiagnostic { Report: ClockDerivationReport.Summary });
        Assert.Equal(100UL, Assert.IsType<ClockDerivationDiagnostic>(Assert.Single(summary)).Checks);
        Assert.Equal(1UL, Assert.IsType<ClockDerivationDiagnostic>(Assert.Single(summary)).CheckRetries);
        Assert.Equal(Initial, derivation.Epoch);
    }

    [Fact]
    public void ChecksRequireAQualifiedDerivation()
    {
        var derivation = new WorkshopClockDerivation();
        Assert.Throws<InvalidOperationException>(() => derivation.Check(new(1000000, 1000000, 1000000, Initial), out _));
        Assert.Throws<InvalidOperationException>(() => derivation.Missed());
        Assert.Throws<InvalidOperationException>(() => derivation.Retried());
    }

    [Fact]
    public void OverflowingDerivationCandidatesLeaveCountersAndPendingCorrectionUntouched()
    {
        var startup = new WorkshopClockDerivation();
        Assert.Throws<OverflowException>(() => startup.Qualify(new(long.MaxValue, 0, long.MaxValue, Initial)));
        Assert.Equal((0, 0, false), (startup.StartupAttempts, startup.Qualified, startup.IsQualified));
        var running = new WorkshopClockDerivation();
        Capture(running.Diagnostics, () => {
            for (var i = 0; i < WorkshopClockDerivation.StartupExchanges; i++)
                running.Qualify(new(1_000_000, long.MaxValue - 1_000_000, 1_000_000, Initial));
            return 0;
        });
        running.Adopt(Initial);
        var correction = running.Correction;
        Assert.Throws<OverflowException>(() => running.Check(new(0, 10_000_000, 0, Initial), out _));
        Assert.Equal((0ul, 0ul, correction, Initial), (running.Checks, running.Rederivations, running.Correction, running.Epoch));
        // No hidden pending installation was retained by the rejected candidate.
        Assert.Equal(ClockDerivationOutcome.Consistent, running.Check(new(0, 0, 0, Initial), out _));
    }

    [Fact]
    public void IntegralInteropCarriesAdjacentLargeStampsAndRefusesMalformedEnvelopes()
    {
        var bytes = new byte[ClockDerivationWire.ExchangeBytes];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(bytes, long.MaxValue - 2);
        System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(8), long.MaxValue - 1);
        System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(16), long.MaxValue);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(24), uint.MaxValue);
        Assert.Equal(new ClockDerivationExchange(long.MaxValue - 2, long.MaxValue - 1, long.MaxValue, new(uint.MaxValue)),
            ClockDerivationWire.DecodeExchange(bytes));
        Assert.Throws<ArgumentException>(() => ClockDerivationWire.DecodeExchange(bytes.AsSpan(1)));
        bytes[28] = 1;
        Assert.Throws<ArgumentException>(() => ClockDerivationWire.DecodeExchange(bytes));
        var correction = ClockDerivationWire.EncodeCorrection(long.MinValue, 23_612, ClockDerivationOutcome.Rederived);
        Assert.Equal(16, correction.Length);
        Assert.Equal(long.MinValue, System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(correction));
        Assert.Equal((uint)ClockDerivationOutcome.Rederived, System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(correction.AsSpan(8)));
        Assert.Equal(23_612u, System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(correction.AsSpan(12)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ClockDerivationWire.EncodeCorrection(0, 0, ClockDerivationOutcome.Inconclusive));
    }

    // ---- requester mappings ----

    private static readonly WorkshopClockPeer Peer = new(new(11, 23), new(7), new(0), new(1), new(100_000), WorkshopRuntimeRole.Browser);

    private static WorkshopClockMapping Ready(ClockDerivationEpoch derivation)
    {
        var map = new WorkshopClockMapping(Peer);
        for (var i = 0; i < WorkshopClockMapping.ProbeCapacity; i++) Accept(map, i * 10_000_000, derivation);
        Assert.Equal(ClockMappingState.Ready, map.State);
        return map;
    }

    private static ClockObservation Accept(WorkshopClockMapping map, long sent, ClockDerivationEpoch derivation, long offset = 50_000_000)
    {
        var probe = map.BeginProbe(new(sent))!.Value;
        return map.Receive(new(probe, new(sent + offset), new(sent + offset), new(sent), derivation));
    }

    /// <summary>What a requester receives tells it the least that master time can be, also before or without an answered exchange. A word
    /// that arrives late tells less and takes nothing back; an exchange that disproves the bound does. Defects excluded: a time that
    /// falls behind by the delay of the latest word, and one that stays ahead of a master that was set back.</summary>
    [Fact]
    public void WhatIsReceivedBoundsTheMasterTimeUntilAnExchangeDisprovesIt()
    {
        const long millisecond = 1_000_000;
        var map = new WorkshopClockMapping(Peer);
        Assert.Throws<InvalidOperationException>(() => map.Reached(new(0)));
        map.Prove(new MasterTimeNanoseconds(20 * millisecond), new(0));
        Assert.Equal(25 * millisecond, map.Reached(new(5 * millisecond)).Value);
        map.Prove(new MasterTimeNanoseconds(10 * millisecond), new(5 * millisecond));
        Assert.Equal(26 * millisecond, map.Reached(new(6 * millisecond)).Value);

        // One answered exchange does not qualify the mapping. It says 50 ms, less its uncertainty of a few tenths.
        Accept(map, 10 * millisecond, Initial);
        Assert.False(map.IsQualified);
        Assert.InRange(map.Reached(new(10 * millisecond)).Value, 59 * millisecond, 60 * millisecond);
        Accept(map, 20 * millisecond, new(1), 30 * millisecond);
        Assert.InRange(map.Reached(new(20 * millisecond)).Value, 49 * millisecond, 50 * millisecond);
    }

    [Fact]
    public void AReplyUnderANewDerivationEpochRecalibratesThenSeedsTheFreshCalibration()
    {
        var map = Ready(Initial);
        var epoch = map.DisplayEpoch;
        // The first refresh probe after qualification (refresh spacing 250 ms) is answered under epoch 1.
        var (output, observation) = Capture(map.Diagnostics, () => Accept(map, 320_000_000, new(1), 49_000_000));
        Assert.Equal(ClockProbeOutcome.Accepted, observation.Outcome);
        Assert.Equal((1UL, ClockRecalibrationCause.MasterRederived), (map.Recalibrations, map.LastRecalibration!.Value.Cause));
        Assert.Equal(epoch + 1, map.DisplayEpoch);
        Assert.Equal(1, map.ValidProbeCount);
        Assert.Equal(ClockRecalibrationCause.MasterRederived, Assert.IsType<ClockRecalibrationDiagnostic>(Assert.Single(output)).Cause);
        Assert.Equal(Initial, Assert.IsType<ClockRecalibrationDiagnostic>(Assert.Single(output)).Derivation);
        for (var i = 1; i < WorkshopClockMapping.ProbeCapacity; i++) Accept(map, 320_000_000 + i * 10_000_000, new(1), 49_000_000);
        Assert.Equal(ClockMappingState.Ready, map.State);
        Assert.Equal(1UL, map.Recalibrations);
        Assert.Throws<ArgumentException>(() => Accept(map, 700_000_000, Initial));
    }

    // Murdoch-2 M1, the other side: slewed replies keep the epoch, so the mapping keeps its calibration and its display
    // epoch; a 5 us slew is far inside every retained interval.
    [Fact]
    public void ASlewedMasterKeepsEveryRequesterMappingCalibrated()
    {
        var map = Ready(Initial);
        var epoch = map.DisplayEpoch;
        Assert.Equal(ClockProbeOutcome.Accepted, Accept(map, 320_000_000, Initial, 50_005_000).Outcome);
        Assert.Equal(ClockProbeOutcome.Accepted, Accept(map, 570_000_000, Initial, 50_010_000).Outcome);
        Assert.Equal((0UL, epoch, ClockMappingState.Ready), (map.Recalibrations, map.DisplayEpoch, map.State));
    }

    // R2-F1 decision (coordinator, 19 Oct 2026): a lapse is renewed and checked only when the requester itself did not run.
    // A lapse while a probe is outstanding (the master or the reply path failed) stays a counted recalibration.
    [Fact]
    public void ALapseWithAProbeOutstandingIsACountedRecalibration()
    {
        var map = Ready(Initial);
        Assert.NotNull(map.BeginProbe(new(320_000_000))); // the refresh is sent and never answered
        var (output, _) = Capture(map.Diagnostics, () => { map.Observe(new(70_000_000 + WorkshopClockMapping.MappingLifetime + 1)); return 0; });
        Assert.Equal(ClockMappingState.Expired, map.State);
        Assert.Equal((1UL, ClockRecalibrationCause.MappingLifetime), (map.Recalibrations, map.LastRecalibration!.Value.Cause));
        Assert.Equal(ClockRecalibrationCause.MappingLifetime, Assert.IsType<ClockRecalibrationDiagnostic>(Assert.Single(output)).Cause);
        Assert.Equal(0UL, map.LateRenewals);
    }

    // A requester that kept running but had no probe outstanding at the instant of the lapse (its refresh was answered
    // unusably and the next one falls due only as the mapping lapses) is not one whose own event loop stopped.
    [Fact]
    public void ALapseOfARequesterThatKeptRunningIsACountedRecalibration()
    {
        var map = Ready(Initial);
        var refresh = map.BeginProbe(new(320_000_000))!.Value;
        // Reversed master stamps: classified and dropped, the probe is no longer outstanding.
        Assert.Equal(ClockProbeOutcome.Reversed, map.Receive(new(refresh, new(370_000_000), new(369_999_999), new(321_000_000), Initial)).Outcome);
        Assert.Null(map.Pending);
        map.Observe(new(560_000_000)); // the requester runs; its next refresh is due at 570 ms, when the mapping lapses
        var (output, _) = Capture(map.Diagnostics, () => { map.Observe(new(570_000_001)); return 0; });
        Assert.Equal((1UL, ClockRecalibrationCause.MappingLifetime, 0UL), (map.Recalibrations, map.LastRecalibration!.Value.Cause, map.LateRenewals));
        Assert.DoesNotContain(output, record => record is ClockLateRenewalDiagnostic);
    }

    /// <summary>Ready (eight slots, offset +50 ms, the last answered at 70 ms), then the requester's own event loop does
    /// not run until <paramref name="resumed"/>: the mapping lapses with no probe outstanding and is renewing.</summary>
    private static WorkshopClockMapping Stalled(long resumed)
    {
        var map = Ready(Initial);
        var (output, _) = Capture(map.Diagnostics, () => { map.Observe(new(resumed)); return 0; });
        Assert.Empty(output);
        Assert.Equal((ClockMappingState.Renewing, false, 0UL), (map.State, map.IsQualified, map.Recalibrations));
        // Consumers hold, as they do for any mapping without a current calibration.
        Assert.False(map.TryMasterNow(new(resumed), out _));
        return map;
    }

    [Fact]
    public void AStalledRequestersLapseConsistentWithTheOldMappingIsRenewedLateWithoutARecalibration()
    {
        const long resumed = 770_000_000; // a 700 ms stall after the last refresh
        var map = Stalled(resumed);
        var epoch = map.DisplayEpoch;
        var probe = map.BeginProbe(new(resumed)); // the fresh exchange is taken at once
        Assert.NotNull(probe);
        var (output, observation) = Capture(map.Diagnostics, () => map.Receive(new(probe!.Value, new(resumed + 50_000_000), new(resumed + 50_000_000), new(resumed), Initial)));
        Assert.Equal(ClockProbeOutcome.Accepted, observation.Outcome);
        Assert.Equal((ClockMappingState.Ready, 0UL, epoch, 1UL), (map.State, map.Recalibrations, map.DisplayEpoch, map.LateRenewals));
        Assert.True(map.TryMasterNow(new(resumed), out _));
        var record = Assert.IsType<ClockLateRenewalDiagnostic>(Assert.Single(output));
        Assert.Equal(WorkshopRuntimeRole.Browser, record.Role);
        Assert.Equal(1UL, record.Count);
        Assert.Equal(resumed - 70_000_000, record.LapseAge);
        Assert.Equal(Initial, record.Derivation);
        Assert.Equal(epoch, record.DisplayEpoch);
        Assert.Equal(WorkshopClockMapping.Offset(new(probe.Value, new(resumed + 50_000_000), new(resumed + 50_000_000), new(resumed), Initial), Peer.Uncertainty),
            record.Fresh);
        Assert.True(record.Retained.Overlaps(record.Fresh));
    }

    [Fact]
    public void AStalledRequestersLapseThatDisagreesWithTheOldMappingIsACountedRecalibration()
    {
        const long resumed = 770_000_000;
        var map = Stalled(resumed);
        var epoch = map.DisplayEpoch;
        var probe = map.BeginProbe(new(resumed))!.Value;
        // The offset moved by 10 ms during the stall, far beyond the old mapping's drift-widened interval.
        var (output, observation) = Capture(map.Diagnostics, () => map.Receive(new(probe, new(resumed + 60_000_000), new(resumed + 60_000_000), new(resumed), Initial)));
        Assert.Equal(ClockProbeOutcome.Accepted, observation.Outcome); // it seeds the fresh calibration
        Assert.Equal((1UL, ClockRecalibrationCause.MappingLifetime, epoch + 1, 0UL),
            (map.Recalibrations, map.LastRecalibration!.Value.Cause, map.DisplayEpoch, map.LateRenewals));
        Assert.Equal((ClockMappingState.Expired, 1), (map.State, map.ValidProbeCount));
        Assert.IsType<ClockRecalibrationDiagnostic>(Assert.Single(output));
        Assert.DoesNotContain(output, record => record is ClockLateRenewalDiagnostic);
    }

    // ---- R3-F1 (Murdoch-2 round 3; D23 amended by the coordinator): only an exchange narrow enough to qualify the
    // mapping (the refresh-horizon width bound that ends ordinary recovery) concludes a renewal; a wider one is
    // inconclusive, within ordinary recovery's budget (RecoveryProbeLimit sends within RecoveryLifetime of the lapse). ----

    /// <summary>One renewing exchange answered at <paramref name="sent"/> + <paramref name="roundTrip"/>, its master read
    /// at the round trip's midpoint under <paramref name="offset"/>.</summary>
    private static (WorkshopDiagnostic[] Output, ClockObservation Observation) Renew(WorkshopClockMapping map, long sent, long roundTrip, long offset)
    {
        var probe = map.BeginProbe(new(sent)) ?? throw new InvalidOperationException($"No renewing probe could be sent at {sent}.");
        var master = sent + roundTrip / 2 + offset;
        return Capture(map.Diagnostics, () => map.Receive(new(probe, new(master), new(master), new(sent + roundTrip), Initial)));
    }

    // Murdoch's probe (review-r3/probes/MurdochR3RenewalTests.cs.txt), inverted: a 200 ms renewing exchange while the
    // true offset moved 60 ms overlaps the old mapping only because it is wide. It must not renew; the next narrow
    // exchange shows the move and recalibrates.
    [Fact]
    public void AWideRenewingExchangeCannotConfirmAMovedClock()
    {
        const long resumed = 770_000_000, moved = 110_000_000;
        var map = Stalled(resumed);
        var epoch = map.DisplayEpoch;
        var (output, wide) = Renew(map, resumed, 200_000_000, moved);
        Assert.Equal(ClockProbeOutcome.Inconclusive, wide.Outcome);
        Assert.Equal((ClockMappingState.Renewing, 0UL, 0UL, epoch), (map.State, map.LateRenewals, map.Recalibrations, map.DisplayEpoch));
        Assert.False(map.TryMasterNow(new(resumed + 200_000_000), out _)); // consumers keep holding
        Assert.Empty(output);
        var (recalibration, narrow) = Renew(map, resumed + 200_000_000, 1_000_000, moved);
        Assert.Equal(ClockProbeOutcome.Accepted, narrow.Outcome); // it seeds the fresh calibration
        Assert.Equal((1UL, ClockRecalibrationCause.MappingLifetime, 0UL, epoch + 1),
            (map.Recalibrations, map.LastRecalibration!.Value.Cause, map.LateRenewals, map.DisplayEpoch));
        Assert.Equal(ClockMappingState.Renewing, Assert.IsType<ClockRecalibrationDiagnostic>(Assert.Single(recalibration)).StateBefore);
        Assert.DoesNotContain(recalibration, record => record is ClockLateRenewalDiagnostic);
    }

    // A narrow consistent exchange after wide ones renews exactly once, when the renewal concludes, and resumes Ready
    // (never Recovering: the concluding exchange alone covers the refresh horizon). Each next renewing probe is taken at
    // once after the previous answer (R3-F3).
    [Theory]
    [InlineData(1)]
    [InlineData(WorkshopClockMapping.RecoveryProbeLimit - 1)]
    public void ANarrowConsistentExchangeAfterWideOnesRenewsExactlyOnce(int wide)
    {
        const long resumed = 770_000_000, roundTrip = 7_200_000;
        var map = Stalled(resumed);
        var epoch = map.DisplayEpoch;
        var now = resumed;
        var output = new List<WorkshopDiagnostic>();
        for (var i = 0; i < wide; i++, now += roundTrip)
        {
            var (text, observation) = Renew(map, now, roundTrip, 50_000_000);
            Assert.Equal(ClockProbeOutcome.Inconclusive, observation.Outcome);
            output.AddRange(text);
        }
        Assert.Equal((ClockMappingState.Renewing, 0UL, 0UL), (map.State, map.LateRenewals, map.Recalibrations));
        var (renewal, narrow) = Renew(map, now, 0, 50_000_000);
        Assert.Equal(ClockProbeOutcome.Accepted, narrow.Outcome);
        Assert.Equal((ClockMappingState.Ready, 1UL, 0UL, epoch), (map.State, map.LateRenewals, map.Recalibrations, map.DisplayEpoch));
        Assert.True(map.TryMasterNow(new(now), out _));
        Assert.Empty(output);
        Assert.Equal(wide + 1, Assert.IsType<ClockLateRenewalDiagnostic>(Assert.Single(renewal)).Exchanges);
    }

    // The budget boundary: the RecoveryProbeLimit-th renewing exchange inconclusive too exhausts it (ProbeLimit).
    [Fact]
    public void ARenewalWhoseEveryExchangeIsTooWideExhaustsItsBudgetAsARecalibration()
    {
        const long resumed = 770_000_000, roundTrip = 7_200_000;
        var map = Stalled(resumed);
        var now = resumed;
        for (var i = 0; i < WorkshopClockMapping.RecoveryProbeLimit - 1; i++, now += roundTrip)
            Assert.Equal(ClockProbeOutcome.Inconclusive, Renew(map, now, roundTrip, 50_000_000).Observation.Outcome);
        Assert.Equal((ClockMappingState.Renewing, 0UL), (map.State, map.Recalibrations));
        var (output, last) = Renew(map, now, roundTrip, 50_000_000);
        Assert.Equal(ClockProbeOutcome.Inconclusive, last.Outcome);
        Assert.Equal((ClockMappingState.Expired, 1UL, ClockRecalibrationCause.ProbeLimit, 0UL),
            (map.State, map.Recalibrations, map.LastRecalibration!.Value.Cause, map.LateRenewals));
        Assert.Equal(ClockMappingState.Renewing, Assert.IsType<ClockRecalibrationDiagnostic>(Assert.Single(output)).StateBefore);
    }

    // The time bound: a renewal not concluded within RecoveryLifetime of the lapse is a recalibration (Elapsed); at the
    // exact endpoint it still continues.
    [Theory]
    [InlineData(0L, false)]
    [InlineData(1L, true)]
    public void ARenewalNotConcludedWithinTheRecoveryLifetimeIsARecalibration(long beyond, bool elapsed)
    {
        const long resumed = 770_000_000;
        var map = Stalled(resumed);
        Assert.Equal(ClockProbeOutcome.Inconclusive, Renew(map, resumed, 7_200_000, 50_000_000).Observation.Outcome);
        Capture(map.Diagnostics, () => { map.Observe(new(resumed + WorkshopClockMapping.RecoveryLifetime + beyond)); return 0; });
        Assert.Equal(elapsed ? (ClockMappingState.Expired, 1UL) : (ClockMappingState.Renewing, 0UL), (map.State, map.Recalibrations));
        if (elapsed) Assert.Equal(ClockRecalibrationCause.Elapsed, map.LastRecalibration!.Value.Cause);
    }

    // The width boundary: a concluding exchange qualifies the mapping exactly when its interval, drift-widened over the
    // refresh horizon, plus twice the maximum sample uncertainty fits the mapped width (the bound that ends recovery).
    [Theory]
    [InlineData(0L, true)]
    [InlineData(1L, false)]
    public void TheRenewalWidthBoundIsTheRefreshHorizonQualification(long wider, bool renews)
    {
        const long resumed = 770_000_000, u = 100_000;
        // A round trip r admits [X - r/2 - 2u, X + r/2 + 2u] (r even); the bound is r + 4u + 2 * 125 us + 2u <= 8 ms.
        var roundTrip = WorkshopClockMapping.MaximumMappedWidth - 2 * (long)TimestampUncertainty.Maximum
            - 2 * 125_000 - 4 * u + 2 * wider;
        var map = Stalled(resumed);
        var (_, observation) = Renew(map, resumed, roundTrip, 50_000_000);
        Assert.Equal(7_550_000 + 2 * wider, observation.Offset.Width);
        Assert.Equal(renews ? ClockProbeOutcome.Accepted : ClockProbeOutcome.Inconclusive, observation.Outcome);
        Assert.Equal((renews ? 1UL : 0UL, 0UL), (map.LateRenewals, map.Recalibrations));
    }

    // R3-F2: a lapse with a probe outstanding stays a recalibration where that clause decides it, in Recovering (10 ms
    // spacing): the requester ran (it sent the probe), so its lapse is not a stall.
    [Fact]
    public void ALapseInRecoveryWithAProbeOutstandingIsACountedRecalibration()
    {
        var map = Ready(Initial); // the newest slot answered at 70 ms
        map.Observe(new(321_000_000)); // the refresh horizon is lost: Recovering
        Assert.Equal(ClockMappingState.Recovering, map.State);
        Assert.NotNull(map.BeginProbe(new(321_000_000))); // sent and never answered
        var (output, _) = Capture(map.Diagnostics, () => { map.Observe(new(70_000_000 + WorkshopClockMapping.MappingLifetime + 1)); return 0; });
        Assert.Equal((ClockMappingState.Expired, 1UL, ClockRecalibrationCause.MappingLifetime, 0UL),
            (map.State, map.Recalibrations, map.LastRecalibration!.Value.Cause, map.LateRenewals));
        Assert.Equal(ClockMappingState.Recovering, Assert.IsType<ClockRecalibrationDiagnostic>(Assert.Single(output)).StateBefore);
    }

    // R3-F3: the renewing probe is taken the moment the lapse is detected, even 249 ms after the last send.
    [Fact]
    public void TheRenewingProbeIsSentAtOnceOnLapseDetection()
    {
        var map = Ready(Initial);
        map.Observe(new(321_000_000));
        var probe = map.BeginProbe(new(321_000_000))!.Value;
        // Answered unusably (reversed master stamps): dropped, no longer outstanding, and the requester then stalls.
        Assert.Equal(ClockProbeOutcome.Reversed, map.Receive(new(probe, new(372_000_000), new(371_999_999), new(322_000_000), Initial)).Outcome);
        const long lapse = 70_000_000 + WorkshopClockMapping.MappingLifetime + 1;
        map.Observe(new(lapse));
        Assert.Equal((ClockMappingState.Renewing, 0UL), (map.State, map.Recalibrations));
        Assert.NotNull(map.BeginProbe(new(lapse)));
    }

    // ---- R4-F1 (Murdoch-2 round 4; D23 amended again by the coordinator): the old mapping's side of the overlap is
    // bounded too. Its narrowest retained interval, drift-widened to the concluding exchange, must itself fit the mapped
    // width (plus twice the maximum sample uncertainty), or the lapse is a recalibration: a long stall widens the old
    // interval until it would swallow a real move. ----

    // Murdoch's probe (review-r4/probes/MurdochR4RenewalTests.cs.txt R4_3), inverted, plus small and zero moves after a
    // stall past the bound: never a renewal. Its cause is the stall itself (StallPastMappedWidth), not MappingLifetime,
    // which a renewal keeps for a genuine disagreement (TheRenewalBoundaryIsExactlyTheDriftWidenedOverlap).
    [Theory]
    [InlineData(10_070_000_000L, 4_000_000L)]    // 10 s stall, a 4 ms move
    [InlineData(120_070_000_000L, 50_000_000L)]  // 2 min stall, a 50 ms move
    [InlineData(7_570_000_000L, 1_000_000L)]     // 7.5 s stall, a 1 ms move
    [InlineData(7_570_000_000L, 0L)]             // 7.5 s stall, no move: the old mapping can no longer vouch for it
    public void AfterAStallPastTheBoundAConcludingExchangeRecalibratesNeverRenews(long resumed, long move)
    {
        var map = Stalled(resumed);
        var epoch = map.DisplayEpoch;
        var (output, observation) = Renew(map, resumed, 0, 50_000_000 + move);
        Assert.Equal(ClockProbeOutcome.Accepted, observation.Outcome); // it seeds the fresh calibration
        Assert.Equal((1UL, ClockRecalibrationCause.StallPastMappedWidth, 0UL, epoch + 1),
            (map.Recalibrations, map.LastRecalibration!.Value.Cause, map.LateRenewals, map.DisplayEpoch));
        Assert.Equal(ClockMappingState.Renewing, Assert.IsType<ClockRecalibrationDiagnostic>(Assert.Single(output)).StateBefore);
        Assert.Equal(ClockRecalibrationCause.StallPastMappedWidth, Assert.IsType<ClockRecalibrationDiagnostic>(Assert.Single(output)).Cause);
        Assert.DoesNotContain(output, record => record is ClockLateRenewalDiagnostic);
    }

    // The boundary: Ready's newest slot is 400,000 ns wide (answered at 70 ms); drift-widened by 500 ppm of its age
    // plus 200,000 ns it fits 8,000,000 ns exactly at an age of 7.4 s; one nanosecond later it does not.
    [Theory]
    [InlineData(0L, true)]
    [InlineData(1L, false)]
    public void TheOldMappingWidthBoundIsExactlyTheMappedWidth(long beyond, bool renews)
    {
        var resumed = 70_000_000 + 7_400_000_000 + beyond;
        var map = Stalled(resumed);
        Renew(map, resumed, 0, 50_000_000);
        Assert.Equal((renews ? 1UL : 0UL, renews ? 0UL : 1UL), (map.LateRenewals, map.Recalibrations));
        if (!renews) Assert.Equal(ClockRecalibrationCause.StallPastMappedWidth, map.LastRecalibration!.Value.Cause);
    }

    // R5-02: the ceilinged drift widens both sides together, so an even-width slot steps 2 ns at a time and cannot tell
    // the bound from one 1 ns looser. An odd-width slot can: the newest slot's round trip is 1 ns (400,001 ns wide), so
    // at an age of 7.4 s it widens to exactly 8,000,001 ns with the sample allowance, one over the bound, and the lapse
    // recalibrates; 2,000 ns younger (drift 3,699,999 ns a side) it is 7,999,999 ns and renews.
    [Theory]
    [InlineData(7_400_000_000L, false)]
    [InlineData(7_399_998_000L, true)]
    public void AnOddWidthOldMappingIsBoundToTheNanosecond(long age, bool renews)
    {
        var map = new WorkshopClockMapping(Peer);
        for (var i = 0; i < WorkshopClockMapping.ProbeCapacity - 1; i++) Accept(map, i * 10_000_000, Initial);
        var newest = map.BeginProbe(new(70_000_000))!.Value;
        var answered = map.Receive(new(newest, new(120_000_000), new(120_000_000), new(70_000_001), Initial));
        Assert.Equal((ClockProbeOutcome.Accepted, 400_001L), (answered.Outcome, (long)answered.Offset.Width));
        Assert.Equal(ClockMappingState.Ready, map.State);
        var resumed = 70_000_001 + age;
        Capture(map.Diagnostics, () => { map.Observe(new(resumed)); return 0; });
        Assert.Equal(ClockMappingState.Renewing, map.State);
        Renew(map, resumed, 0, 50_000_000);
        Assert.Equal((renews ? 1UL : 0UL, renews ? 0UL : 1UL), (map.LateRenewals, map.Recalibrations));
        if (!renews) Assert.Equal(ClockRecalibrationCause.StallPastMappedWidth, map.LastRecalibration!.Value.Cause);
    }

    // R4-F4: a renewal that begins in Recovering starts its own budget; it does not inherit recovery's sends.
    [Fact]
    public void ARenewalAfterRecoveryStartsAFreshBudget()
    {
        var map = Ready(Initial);
        map.Observe(new(321_000_000));
        var probe = map.BeginProbe(new(321_000_000))!.Value; // one recovery send
        map.Receive(new(probe, new(372_000_000), new(371_999_999), new(322_000_000), Initial)); // dropped (reversed)
        long now = 70_000_000 + WorkshopClockMapping.MappingLifetime + 1;
        map.Observe(new(now));
        Assert.Equal(ClockMappingState.Renewing, map.State);
        for (var i = 0; i < WorkshopClockMapping.RecoveryProbeLimit - 1; i++, now += 7_200_000)
            Assert.Equal(ClockProbeOutcome.Inconclusive, Renew(map, now, 7_200_000, 50_000_000).Observation.Outcome);
        var (renewal, last) = Renew(map, now, 0, 50_000_000);
        Assert.Equal(ClockProbeOutcome.Accepted, last.Outcome);
        Assert.Equal((ClockMappingState.Ready, 1UL, 0UL), (map.State, map.LateRenewals, map.Recalibrations));
        Assert.Equal(WorkshopClockMapping.RecoveryProbeLimit, Assert.IsType<ClockLateRenewalDiagnostic>(Assert.Single(renewal)).Exchanges);
    }

    [Fact]
    public void AFreshExchangeThatIsNotAcceptedOrNeverAnsweredEndsTheRenewalAsARecalibration()
    {
        const long resumed = 770_000_000;
        var unanswered = Stalled(resumed);
        Assert.NotNull(unanswered.BeginProbe(new(resumed)));
        // Unanswered: the renewal's time bound (ordinary recovery's lifetime, from the lapse) ends it.
        Capture(unanswered.Diagnostics, () => { unanswered.Observe(new(resumed + WorkshopClockMapping.RecoveryLifetime + 1)); return 0; });
        Assert.Equal((1UL, ClockRecalibrationCause.Elapsed, 0UL), (unanswered.Recalibrations, unanswered.LastRecalibration!.Value.Cause, unanswered.LateRenewals));
        var reversed = Stalled(resumed);
        var probe = reversed.BeginProbe(new(resumed))!.Value;
        Capture(reversed.Diagnostics, () => reversed.Receive(new(probe, new(resumed + 50_000_000), new(resumed + 49_999_999), new(resumed), Initial)));
        Assert.Equal((1UL, ClockRecalibrationCause.MappingLifetime, 0UL), (reversed.Recalibrations, reversed.LastRecalibration!.Value.Cause, reversed.LateRenewals));
    }

    // The consistency boundary: the fresh interval touching the old one, drift-widened for its age, renews; one
    // nanosecond further disagrees.
    [Theory]
    [InlineData(0L, true)]
    [InlineData(1L, false)]
    public void TheRenewalBoundaryIsExactlyTheDriftWidenedOverlap(long beyond, bool renewed)
    {
        const long resumed = 770_000_000, u = 100_000;
        var map = Stalled(resumed);
        // The newest old slot (answered at 70 ms) is the narrowest after widening: [50 ms - 2u, 50 ms + 2u] at age 700 ms.
        var old = WorkshopClockMapping.Expand(new(50_000_000 - 2 * u, 50_000_000 + 2 * u), resumed - 70_000_000);
        // A zero-round-trip exchange reading master = resumed + X admits [X - 2u, X + 2u]; its lower edge meets old.Upper.
        var offset = checked((long)(old.Upper + 2 * u)) + beyond;
        var probe = map.BeginProbe(new(resumed))!.Value;
        Capture(map.Diagnostics, () => map.Receive(new(probe, new(resumed + offset), new(resumed + offset), new(resumed), Initial)));
        Assert.Equal((renewed ? 1UL : 0UL, renewed ? 0UL : 1UL), (map.LateRenewals, map.Recalibrations));
        // A 700 ms stall is within the bound: this is a genuine disagreement, not a stall past the mapped width.
        if (!renewed) Assert.Equal(ClockRecalibrationCause.MappingLifetime, map.LastRecalibration!.Value.Cause);
    }

    [Fact]
    public void ADisjointIntervalIsACountedRecalibration()
    {
        var map = Ready(Initial);
        var (output, observation) = Capture(map.Diagnostics, () => Accept(map, 320_000_000, Initial, 60_000_000));
        Assert.Equal(ClockProbeOutcome.Disjoint, observation.Outcome);
        Assert.Equal(ClockMappingState.Suspect, map.State);
        Assert.Equal((1UL, ClockRecalibrationCause.Disjoint), (map.Recalibrations, map.LastRecalibration!.Value.Cause));
        Assert.Equal(ClockRecalibrationCause.Disjoint, Assert.IsType<ClockRecalibrationDiagnostic>(Assert.Single(output)).Cause);
    }

    // ---- Story 9.4b final-round review (blind hunter 8, edge-case E3, verification gaps V2/V3) ----

    private static ClockObservation Reply(WorkshopClockMapping map, long sent, long received, long master, ClockDerivationEpoch derivation)
    {
        var probe = map.BeginProbe(new(sent)) ?? throw new InvalidOperationException($"No probe could be sent at {sent}.");
        return map.Receive(new(probe, new(master), new(master), new(received), derivation));
    }

    // Blind hunter 8: a reply that is not the pending probe's answer is classified before anything else, so neither a newer
    // nor a reversed derivation epoch on it can recalibrate the mapping, move its installed epoch or fault the session.
    [Fact]
    public void AStaleReplyCannotMoveTheDerivationEpochRecalibrateOrFault()
    {
        var map = Ready(Initial);
        var probe = map.BeginProbe(new(320_000_000))!.Value;
        var stale = probe with { Sequence = new(probe.Sequence.Value - 1) };
        var (output, newer) = Capture(map.Diagnostics, () => map.Receive(new(stale, new(370_000_000), new(370_000_000), new(320_000_000), new(1))));
        Assert.Equal(ClockProbeOutcome.WrongIdentity, newer.Outcome);
        Assert.Equal((0UL, ClockMappingState.Ready), (map.Recalibrations, map.State));
        Assert.Empty(output);
        // The installed epoch is still 0: the owned answer under epoch 0 is accepted, not a reversal.
        Assert.Equal(ClockProbeOutcome.Accepted,
            map.Receive(new(probe, new(370_000_000), new(370_000_000), new(320_000_000), Initial)).Outcome);
    }

    // Edge-case E3: an epoch change after a recalibration already discarded every slot discards nothing more, so it is
    // not a second recalibration.
    [Fact]
    public void AnEpochChangeWithNoRetainedSlotsIsNotASecondRecalibration()
    {
        var map = Ready(Initial);
        Assert.NotNull(map.BeginProbe(new(320_000_000))); // a probe outstanding: the lapse recalibrates
        Capture(map.Diagnostics, () => { map.Observe(new(70_000_000 + WorkshopClockMapping.MappingLifetime + 1)); return 0; });
        Assert.Equal(1UL, map.Recalibrations);
        var (output, first) = Capture(map.Diagnostics, () => Accept(map, 600_000_000, new(1)));
        Assert.Equal(ClockProbeOutcome.Accepted, first.Outcome);
        Assert.Equal(1UL, map.Recalibrations);
        Assert.Empty(output);
    }

    // Verification gap V2: the ProfileRange cause. Each accepted interval overlaps the best current one, but slots retained
    // from before two half-second walks of the offset span more than MaximumOffsetSpan.
    [Fact]
    public void ARetainedSpanBeyondTheOffsetProfileIsACountedProfileRangeRecalibration()
    {
        const long ms = 1_000_000;
        var map = Ready(Initial); // eight narrow slots at +50 ms, receipts 0..70 ms
        Assert.Equal(ClockProbeOutcome.Accepted, Reply(map, 320 * ms, 569 * ms, 370 * ms, Initial).Outcome);    // [-199, +50]
        Assert.Equal(ClockProbeOutcome.Accepted, Reply(map, 580 * ms, 580 * ms, 381 * ms, Initial).Outcome);    // narrow -199
        Assert.Equal(ClockProbeOutcome.Accepted, Reply(map, 830 * ms, 1079 * ms, 631 * ms, Initial).Outcome);   // [-448, -199]
        Assert.Equal(ClockProbeOutcome.Accepted, Reply(map, 1081 * ms, 1081 * ms, 633 * ms, Initial).Outcome);  // narrow -448
        var (output, observation) = Capture(map.Diagnostics, () => Reply(map, 1331 * ms, 1580 * ms, 883 * ms, Initial));         // [-697, -448]
        Assert.Equal(ClockProbeOutcome.ProfileRange, observation.Outcome);
        Assert.Equal((1UL, ClockRecalibrationCause.ProfileRange), (map.Recalibrations, map.LastRecalibration!.Value.Cause));
        Assert.Equal(ClockRecalibrationCause.ProfileRange, Assert.IsType<ClockRecalibrationDiagnostic>(Assert.Single(output)).Cause);
    }

    // Defect: a reply without the uncertainty of its derivation, or with a damaged one, is mapped as if its stamps were exact or useless.
    [Fact]
    public void AReplyCarriesHowFarItsDerivationMayBeOffAndRefusesMoreThanAnyExchangeAllows()
    {
        const uint largest = (uint)WorkshopClockDerivation.MaximumUncertaintyNanoseconds;
        var map = Ready(Initial);
        var probe = map.BeginProbe(new(320_000_000))!.Value;
        var reply = WorkshopClockWire.EncodeReply(WorkshopClockWire.EncodeProbe(probe, Peer), Peer, new(370_000_000), new(370_000_000), new(uint.MaxValue), largest);
        var decoded = WorkshopClockWire.DecodeReply(reply, Peer, new(320_000_000));
        Assert.Equal((new ClockDerivationEpoch(uint.MaxValue), largest), (decoded.Derivation, decoded.DerivationUncertainty)); // control
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(reply.AsSpan(100), largest + 1);
        Assert.Contains("out of range", Assert.Throws<ArgumentException>(() => WorkshopClockWire.DecodeReply(reply, Peer, new(320_000_000))).Message);
    }

    // Murdoch-2 Low: a reply the wire decoder rejects was silently dropped by the Browser requester (and was fatal in the
    // Animation requester). Both now take the mapping's one reply path (ReceiveEncoded), and verification gap V4: each
    // malformed reply is exactly one counted, typed Malformed rejection that leaves the probe to expire.
    [Theory]
    [InlineData("reversed stamps")]
    [InlineData("truncated")]
    [InlineData("uncertainty out of range")]
    [InlineData("foreign session")]
    public void EachMalformedReplyIsExactlyOneCountedTypedRejectionThatLeavesThePendingProbeToExpire(string corruption)
    {
        var map = Ready(Initial);
        var probe = map.BeginProbe(new(320_000_000))!.Value;
        var reply = WorkshopClockWire.EncodeReply(WorkshopClockWire.EncodeProbe(probe, Peer), Peer, new(370_000_000), new(370_000_000), Initial, 0);
        // Corruptions the master's checks would never send (clock-ring.js encodeReply refuses them).
        var corrupted = corruption switch
        {
            "reversed stamps" => Patch(reply, 88, 369_999_999),
            "truncated" => reply[..(WorkshopClockWire.ReplyBytes - 8)],
            "uncertainty out of range" => Patch(reply, 96, (WorkshopClockDerivation.MaximumUncertaintyNanoseconds + 1) << 32),
            "foreign session" => Patch(reply, 8, 99),
            _ => throw new ArgumentOutOfRangeException(nameof(corruption)),
        };
        var error = Assert.ThrowsAny<ArgumentException>(() => WorkshopClockWire.DecodeReply(corrupted, Peer, new(320_000_000)));
        var (output, observation) = Capture(map.Diagnostics, () => map.ReceiveEncoded(corrupted, new(320_000_000)));
        Assert.Null(observation);
        Assert.Equal((1UL, (ClockProbe?)probe, 0UL, ClockMappingState.Ready), (map.MalformedReplies, map.Pending, map.Recalibrations, map.State));
        var record = Assert.IsType<ClockReplyRejectedDiagnostic>(Assert.Single(output));
        Assert.Equal(1UL, record.Count);
        Assert.Equal(corrupted.Length, record.Length);
        Assert.Equal(error.Message, record.Detail);
        // Control: the well-formed answer to the same probe takes the same path, is accepted and emits nothing.
        var (accepted, good) = Capture(map.Diagnostics, () => map.ReceiveEncoded(reply, new(320_000_000)));
        Assert.Empty(accepted);
        Assert.Equal(ClockProbeOutcome.Accepted, good!.Value.Outcome);
        Assert.Equal(1UL, map.MalformedReplies);
    }

    private static byte[] Patch(byte[] reply, int at, long value)
    {
        var copy = (byte[])reply.Clone();
        System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(copy.AsSpan(at), value);
        return copy;
    }

    // V4, the call sites: the Browser and Animation requesters decode replies only through ReceiveEncoded, so each
    // malformed reply they receive is the one rejection proved above (no second report, no silent drop).
    [Theory]
    [InlineData("engine/gpu/BrowserWorkshopClient.cs")]
    [InlineData("CuriousContraptions.Animation.Worker/Program.cs")]
    public void EveryRequesterReceivesRepliesOnlyThroughTheMappingsOneReplyPath(string requester)
    {
        var source = File.ReadAllText(Path.Combine(twodog.Engine.ResolveProjectDir(), requester));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(source, @"\.ReceiveEncoded\("));
        Assert.DoesNotContain("DecodeReply(", source);
        Assert.DoesNotContain("RejectMalformedReply(", source);
    }

    [Fact]
    public void ManagedClockObservationsRetainTheAdmittedReplyAndExactInterval()
    {
        using var transport = new WorkshopActivationAnimationTests.NativeClient();
        var port = transport.Client.Observation;
        var samples = port.Diagnostics(port.Session, default).Value!.Select(receipt => receipt.Record)
            .OfType<WorkshopClockSampleDiagnostic>().ToArray();
        Assert.Equal(8, samples.Length);
        for (var index = 0; index < samples.Length; index++)
        {
            var record = samples[index];
            Assert.Equal((ulong)index + 1, record.Probe.Sequence.Value);
            Assert.Equal(port.Session, record.Probe.Session);
            Assert.Equal(ClockProbeOutcome.Accepted, record.Outcome);
            var reply = record.Reply!.Value;
            Assert.Equal(record.Probe, reply.Probe);
            Assert.Equal(new ClockDerivationEpoch(0), reply.Derivation);
            Assert.Equal(reply.RequesterReceived, record.Received);
            Assert.Equal(new ClockInterval(-200_000, 200_000), record.Offset);
        }
    }
}
