using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>
/// The Simulation run loop's real scheduling policy (WorkshopTickLoop, which the worker links) driven in virtual time.
/// The fake worker answers DropLateTime and CaughtUp through the production WorkshopWorldProjection rules; each tick, turn boundary and timer wake advances the virtual master clock by its modelled cost.
/// </summary>
public sealed class WorkshopTickLoopTests
{
    private const long Millisecond = 1_000_000;
    // docs/design/worker-transport-and-lifecycle.md §Master Clock & Scheduling: at most four whole ticks per scheduler turn.
    private const int ContractTicksPerTurn = 4;
    // The same section: a turn also ends after about 8 ms. Four ticks of this length fit in it.
    private const long ContractTurn = 8 * Millisecond;
    private const long QuickTick = 1_900_000;
    private static readonly WorkshopCadenceSettings Settings = WorkshopCadenceSettings.Default();

    // cat-023b domino_effect on the production bundle, unloaded (evidence-9-4b/diagnosis/tick-cost): mean 4.3 ms, p95 6.4 ms.
    // A twenty-sample cycle with exactly that mean and p95, and a 12.4 ms outlier.
    private static readonly long[] Cat023bTickCost =
        [.. Enumerable.Repeat(3_400_000L, 16), 6_400_000, 6_400_000, 6_400_000, 12_400_000];

    private sealed class VirtualWorker(Func<ulong, long> tickCost, long competingWorkPerTurn = 0, long timerWake = 4 * Millisecond)
        : ITickLoopHost
    {
        private readonly WorkshopSchedule _schedule = WorkshopScheduleRules.Create(Settings, new(1), new(1), new(0), new(0),
            new(new(1), new(1), new(0), new(0), WorldPlayback.Running));
        private int _turnTicks;
        private long _turnBegan, _beat;
        /// <summary>The longest time for which a command had to wait, because a turn went on.</summary>
        public long LongestTurn { get; private set; }
        /// <summary>The longest time that the page heard nothing of the loop.</summary>
        public long LongestSilence { get; private set; }
        public long Now { get; set; }
        MonotonicNanoseconds ITickLoopHost.Now => new(Now);
        public void Beat() { LongestSilence = Math.Max(LongestSilence, Now - _beat); _beat = Now; }
        public ulong Committed { get; private set; }
        public List<int> Turns { get; } = [];
        public int Completions { get; private set; }
        public LostTime Lost { get; private set; }
        public long MaximumLateness { get; private set; }
        public Queue<TickAttempt> Scripted { get; } = new();

        public bool Owns => Completions == 0;
        /// <summary>The committed tick at which a command or installation owns the world once (the loop waits for it).</summary>
        public ulong? BlockAt { get; set; }
        public bool Blocked
        {
            get
            {
                if (BlockAt != Committed) return false;
                BlockAt = null; return true;
            }
        }
        public void DropLateTime()
        {
            Lost = _schedule.World.LostAfter(Settings, new(Committed), new(Now), Lost);
            MaximumLateness = Math.Max(MaximumLateness, Now - Lost.Nanoseconds - WorkshopPulse.Deadline(Settings.SimulationRate, new(Committed)).Value);
        }
        public bool AtRunLimit => Committed == Settings.RunTickLimit;
        public bool CaughtUp => Committed >= _schedule.World.DueTick(Settings, _schedule.World.Counted(new(Now), Lost)).Value;

        public ValueTask<TickAttempt> Advance()
        {
            if (Scripted.TryDequeue(out var scripted) && scripted != TickAttempt.Committed)
                return ValueTask.FromResult(scripted);
            Now += tickCost(Committed);
            Committed++;
            _turnTicks++;
            return ValueTask.FromResult(TickAttempt.Committed);
        }
        public ValueTask CompleteRun() { Completions++; return ValueTask.CompletedTask; }
        // A MessageChannel macrotask: the turn ends, queued competing work runs, then the loop resumes with no timer clamp.
        public ValueTask YieldTurn() { EndTurn(competingWorkPerTurn); return ValueTask.CompletedTask; }
        // Task.Delay(1) at the nested-timer clamp, behind the same competing work.
        public ValueTask AwaitWork() { EndTurn(competingWorkPerTurn + timerWake); return ValueTask.CompletedTask; }
        private void EndTurn(long until)
        {
            Turns.Add(_turnTicks); _turnTicks = 0;
            LongestTurn = Math.Max(LongestTurn, Now - _turnBegan);
            _turnBegan = Now += until;
        }
    }

    private static long Cycle(long[] costs, ulong tick) => costs[(int)(tick % (ulong)costs.Length)];

    [Fact]
    public async Task NoSchedulerTurnExecutesMoreThanFourCommittedTicks()
    {
        // An 80 ms stall leaves a backlog that quick ticks clear only through full batches.
        var worker = new VirtualWorker(tick => tick == 10 ? 80 * Millisecond : QuickTick);
        await WorkshopTickLoop.Run(worker);
        Assert.Equal(1, worker.Completions);
        Assert.All(worker.Turns, ticks => Assert.InRange(ticks, 0, ContractTicksPerTurn));
        Assert.Contains(ContractTicksPerTurn, worker.Turns);
    }

    /// <summary>However slow the ticks are, Pause, Reset and an edit wait for one of them at most, and the page hears of the loop before
    /// each. Defects excluded: four slow ticks in one turn, and a loop that is silent for as long as several ticks take.</summary>
    [Theory]
    [InlineData(5)]
    [InlineData(20)]
    [InlineData(400)]
    public async Task ACommandWaitsForOneSlowTickAtMostAndThePageHearsOfEach(int tickMilliseconds)
    {
        var tick = tickMilliseconds * Millisecond;
        var worker = new VirtualWorker(_ => tick);
        await WorkshopTickLoop.Run(worker);
        Assert.Equal(1, worker.Completions);
        Assert.InRange(worker.LongestTurn, tick, tick + ContractTurn);
        // Between two ticks the loop may wait for the next one to fall due, a tick period and a timer.
        Assert.InRange(worker.LongestSilence, tick, tick + 13 * Millisecond);
    }

    [Fact]
    public async Task AWaitForWorkEndsTheTurnSoTheNextTurnRunsAFullBatch()
    {
        // Behind from the start; after two ticks a command owns the world, so the loop waits.
        // (Story 9A.23 deleted the reliable-read reservation that was the other wait: every read is now the latest.)
        var worker = new VirtualWorker(_ => QuickTick) { Now = 80 * Millisecond, BlockAt = 2 };
        await WorkshopTickLoop.Run(worker);
        Assert.Equal(2, worker.Turns[0]);
        Assert.Equal(ContractTicksPerTurn, worker.Turns[1]);
    }

    [Fact]
    public async Task SupersededAttemptsCountTowardTheBatchSoARunOfThemStillYields()
    {
        // Murdoch-2 M2 (Story 9.4b): a superseded attempt costs a whole tick of work, so a run of supersedes must still
        // end the turn every four attempts, or it would starve controls and the derivation/heartbeat timer.
        var worker = new VirtualWorker(_ => QuickTick) { Now = 80 * Millisecond };
        worker.Scripted.Enqueue(TickAttempt.Committed);
        for (var i = 0; i < 39; i++) worker.Scripted.Enqueue(TickAttempt.Superseded);
        await WorkshopTickLoop.Run(worker);
        Assert.Equal([1, 0, 0, 0, 0, 0, 0, 0, 0, 0], worker.Turns.Take(10));
        Assert.Equal(ContractTicksPerTurn, worker.Turns[10]);
    }

    [Fact]
    public async Task AnEightyMillisecondStallIsMadeGoodAtTheCat023bTickCost()
    {
        const ulong stallTick = 240;
        var stallStarted = 0L;
        var recoveredAt = 0L;
        var worker = new VirtualWorker(tick => tick == stallTick ? 80 * Millisecond : Cycle(Cat023bTickCost, tick));
        await WorkshopTickLoop.Run(new Observed(worker, before: () =>
        {
            if (worker.Committed == stallTick) stallStarted = worker.Now;
        }, after: () =>
        {
            if (recoveredAt == 0 && worker.Committed > stallTick + 1 && worker.CaughtUp) recoveredAt = worker.Now;
        }));
        Assert.Equal(1, worker.Completions);
        Assert.Equal(default, worker.Lost);
        Assert.True(recoveredAt > 0 && recoveredAt - stallStarted < 400 * Millisecond,
            $"caught up {(recoveredAt - stallStarted) / 1e6:F1} ms after the stall began");
    }

    [Theory]
    [InlineData(1_000_000L)]
    [InlineData(2_600_000L)]
    public async Task UnderTheTwentyMillisecondInjectionASceneBelowTheTurnBoundKeepsUp(long tickCost)
    {
        // Twenty milliseconds of competing work at every turn boundary (tools/e2e/clock-master.test.ts): four ticks cover
        // 33.3 ms of master time and fit in one turn while three of them take less than 8 ms, that is c < 2.67 ms.
        var worker = new VirtualWorker(_ => tickCost, 20 * Millisecond);
        await WorkshopTickLoop.Run(worker);
        Assert.Equal(1, worker.Completions);
        Assert.Equal(default, worker.Lost);
    }

    /// <summary>docs/design/worker-transport-and-lifecycle.md §Master Clock &amp; Scheduling: a run is never stopped for being slow. Defects
    /// excluded: a stop, a lost tick, a lateness that grows without a bound, and a worker that waits although it is late.</summary>
    [Theory]
    [InlineData(3_500_000L)]
    [InlineData(4_300_000L)]
    [InlineData(80_000_000L)]
    public async Task ASceneThatNeedsMoreTimeThanThereIsRunsSlowerToItsEnd(long tickCost)
    {
        var worker = new VirtualWorker(_ => tickCost, 20 * Millisecond);
        await WorkshopTickLoop.Run(worker);
        Assert.Equal(1, worker.Completions);
        Assert.Equal(Settings.RunTickLimit, worker.Committed);
        Assert.InRange(worker.MaximumLateness, 0, 100 * Millisecond);
        var ticksPerTurn = Math.Min(ContractTicksPerTurn, (ContractTurn + tickCost - 1) / tickCost);
        var work = (long)worker.Committed * (tickCost + 20 * Millisecond / ticksPerTurn);
        Assert.InRange(worker.Now - work, -100 * Millisecond, 100 * Millisecond);
    }

    /// <summary>Defects excluded: a run that ends at one long pause, and one that rushes through the ticks of the pause afterwards.</summary>
    [Fact]
    public async Task OneLongPauseIsLostAndTheRunGoesOnAtItsOwnSpeed()
    {
        const ulong paused = 240;
        var (from, to) = (0L, 0L);
        var worker = new VirtualWorker(tick => tick == paused ? 1_000 * Millisecond : Millisecond);
        await WorkshopTickLoop.Run(new Observed(worker, before: () => { }, after: () =>
        {
            if (worker.Committed == paused + 1) from = worker.Now;
            if (worker.Committed == paused + 121) to = worker.Now;
        }));
        Assert.Equal(1, worker.Completions);
        Assert.Equal(Settings.RunTickLimit, worker.Committed);
        // A second of the world takes a second, but for the lateness that may be made good.
        Assert.InRange(to - from, 900 * Millisecond, 1_020 * Millisecond);
    }

    [Fact]
    public async Task ShortPausesAgainAndAgainAreMadeGood()
    {
        var worker = new VirtualWorker(tick => tick % 60 == 30 ? 60 * Millisecond : Millisecond);
        await WorkshopTickLoop.Run(worker);
        Assert.Equal(1, worker.Completions);
        Assert.Equal(default, worker.Lost);
    }

    [Fact]
    public async Task AStoppedAttemptEndsTheLoopWithoutAnotherTick()
    {
        var worker = new VirtualWorker(_ => Millisecond) { Now = 50 * Millisecond };
        worker.Scripted.Enqueue(TickAttempt.Committed);
        worker.Scripted.Enqueue(TickAttempt.Stopped);
        await WorkshopTickLoop.Run(worker);
        Assert.Equal(1UL, worker.Committed);
        Assert.Equal(0, worker.Completions);
    }

    [Fact]
    public async Task AnUndefinedAttemptRejects()
    {
        var worker = new VirtualWorker(_ => Millisecond) { Now = 50 * Millisecond };
        worker.Scripted.Enqueue((TickAttempt)99);
        await Assert.ThrowsAsync<InvalidOperationException>(() => WorkshopTickLoop.Run(worker));
    }

    // Edge-case E2 (Story 9.4b final round): turn identities wrap instead of overflowing, and skip any still outstanding.
    [Fact]
    public void SchedulerTurnIdentitiesWrapPastIntMaxValueAndSkipOutstandingTurns()
    {
        var turns = new WorkshopTurnRegistry(int.MaxValue - 1);
        var (last, lastResumed) = turns.Begin();
        var (wrapped, wrappedResumed) = turns.Begin();
        Assert.Equal((int.MaxValue, 1), (last, wrapped));
        turns.ResumeTurn(last);
        Assert.True(lastResumed.IsCompletedSuccessfully);
        Assert.False(wrappedResumed.IsCompleted);
        var skipping = new WorkshopTurnRegistry(int.MaxValue);
        Assert.Equal(1, skipping.Begin().Turn);
        for (var i = 2; i < 5; i++) Assert.Equal(i, skipping.Begin().Turn);
        Assert.Throws<InvalidOperationException>(() => turns.ResumeTurn(last)); // already resumed
        Assert.Throws<InvalidOperationException>(() => turns.ResumeTurn(42)); // never requested
        Assert.Equal(1, turns.Outstanding);
    }

    /// <summary>OW-5 (ENGINE-ONE-WAY-INSTALL D3). Main-thread read receipts are withheld for 600 ms of master time while the run
    /// advances on schedule. Defect excluded: a renderer hitch ending a puzzle run (before this story an unreceipted read older than
    /// 500 ms stopped the run with ReliableStalled). The host publishes every committed tick to the production ledger. Counts are exact by contract.</summary>
    [Fact]
    public async Task WithheldReadReceiptsLeaveTheRunAdvancing()
    {
        const long withheld = 600 * Millisecond;
        var worker = new VirtualWorker(_ => Millisecond);
        var host = new ReceiptLedgerHost(worker, withheld);
        await WorkshopTickLoop.Run(host);
        Assert.Equal(1, worker.Completions);
        Assert.Equal(Settings.RunTickLimit, worker.Committed);
        Assert.True(host.WithheldUntil >= withheld, "precondition: receipts were withheld for the whole 600 ms");
        Assert.True(host.CaughtUpWhenReleased, "every tick due by the release committed while receipts were withheld");
        Assert.False(host.IdleWhenReleased, "precondition: the ledger held unreceipted reads when the receipt was released");
        Assert.True(host.IdleAfterRelease, "the released receipt retires every withheld read");
    }

    /// <summary>Publishes every committed tick to the production reliable-read ledger and withholds its receipts until
    /// <c>withheld</c> nanoseconds of master time, then receipts each publication as it commits.</summary>
    private sealed class ReceiptLedgerHost(VirtualWorker inner, long withheld) : ITickLoopHost
    {
        private static readonly RuntimeSessionId Session = new(7, 11);
        private readonly WorkshopReliableReadLedger _ledger = new(Session);
        public long WithheldUntil { get; private set; }
        public bool Released { get; private set; }
        public bool CaughtUpWhenReleased { get; private set; }
        public bool IdleWhenReleased { get; private set; }
        public bool IdleAfterRelease { get; private set; }
        public bool Owns => inner.Owns;
        public bool Blocked => inner.Blocked;
        public void DropLateTime() => inner.DropLateTime();
        public bool AtRunLimit => inner.AtRunLimit;
        public bool CaughtUp => inner.CaughtUp;
        public MonotonicNanoseconds Now => new(inner.Now);
        public void Beat() => inner.Beat();
        public async ValueTask<TickAttempt> Advance()
        {
            var attempt = await inner.Advance();
            if (attempt != TickAttempt.Committed) return attempt;
            _ledger.Publish(new(inner.Committed));
            if (inner.Now < withheld) { WithheldUntil = inner.Now; return attempt; }
            if (!Released)
            {
                (Released, CaughtUpWhenReleased, IdleWhenReleased, WithheldUntil) = (true, inner.CaughtUp, _ledger.Idle, inner.Now);
            }
            _ledger.Receipt(Receipt(inner.Committed));
            if (!IdleAfterRelease) IdleAfterRelease = _ledger.Idle;
            return attempt;
        }
        public ValueTask CompleteRun() => inner.CompleteRun();
        public ValueTask YieldTurn() => inner.YieldTurn();
        public ValueTask AwaitWork() => inner.AwaitWork();

        private static byte[] Receipt(ulong publication)
        {
            var bytes = new byte[WorkshopClockWire.ReceiptBytes];
            Session.WriteTo(bytes.AsSpan(0, RuntimeSessionId.ByteLength));
            System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(RuntimeSessionId.ByteLength), publication);
            return bytes;
        }
    }

    /// <summary>Calls back around every tick attempt, for stall and recovery timing.</summary>
    private sealed class Observed(VirtualWorker inner, Action before, Action after) : ITickLoopHost
    {
        public bool Owns => inner.Owns;
        public bool Blocked => inner.Blocked;
        public void DropLateTime() => inner.DropLateTime();
        public bool AtRunLimit => inner.AtRunLimit;
        public bool CaughtUp => inner.CaughtUp;
        public MonotonicNanoseconds Now => new(inner.Now);
        public void Beat() => inner.Beat();
        public async ValueTask<TickAttempt> Advance() { before(); var attempt = await inner.Advance(); after(); return attempt; }
        public ValueTask CompleteRun() => inner.CompleteRun();
        public ValueTask YieldTurn() => inner.YieldTurn();
        public ValueTask AwaitWork() => inner.AwaitWork();
    }
}
