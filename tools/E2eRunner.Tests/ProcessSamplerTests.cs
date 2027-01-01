using Xunit;

namespace CuriousContraptions.E2eRunner.Tests;

/// <summary>L10: the process table read with its one limit and typed refusals, the sampler that skips a refused read, and the
/// survivor kill of a pid already gone.</summary>
public sealed class ProcessSamplerTests
{
    // A sample whose table read is refused is skipped and counted, the first reason kept, nothing thrown (its timer has no caller).
    // Control: the accepted sample before it is counted in the peak memory.
    [Fact]
    public async Task ARefusedSampleIsSkippedCountedAndItsFirstReasonKept()
    {
        var table = new FakeTable([], [new ProcessRow(100, 1, 10, "node suite")]) { RefuseFromRead = 2 };
        await using var sampler = new ProcessSampler(table, Timeout.InfiniteTimeSpan);
        await sampler.RegisterAsync(100);
        await sampler.SampleAsync();
        await sampler.SampleAsync();
        Assert.Equal(2, sampler.SkippedSamples);
        Assert.Equal("ProcessTableUnreadable: ps refused read 2", sampler.FirstSkipReason);
        Assert.Equal(10 * 1024, sampler.PeakRssBytes);
    }

    // The real table lists this test process.
    [Fact]
    public async Task TheRealSnapshotListsThisProcess()
    {
        var rows = await new ProcessTable(ChildProcess.Start, ProcessTable.SnapshotLimit).SnapshotAsync();
        Assert.Contains(rows, row => row.Pid == Environment.ProcessId);
    }

    // A ps that never exits is stopped at the table's one limit (it ends at the kill) and refused as ProcessTimedOut naming 10 s.
    [Fact]
    public async Task AProcessTableReadThatNeverEndsIsRefusedAtItsLimit()
    {
        using var ps = new FakeChild([RootAnswer.AtLimit, RootAnswer.Exited]);
        var refusal = await Assert.ThrowsAsync<RunnerException>(() => new ProcessTable(new FakeLauncher(ps).Launch, ProcessTable.SnapshotLimit).SnapshotAsync());
        Assert.Equal(RunnerError.ProcessTimedOut, refusal.Error);
        Assert.Contains("ran past its 10 s limit", refusal.Message, StringComparison.Ordinal);
        Assert.Equal([TimeSpan.FromSeconds(10), ProcessLifecycle.Grace], ps.RootWaits);
    }

    // A ps that exits non-zero, or prints a row that does not parse, is a typed ProcessTableUnreadable refusal.
    [Theory]
    [InlineData(1, "", "ps: cannot list processes\n")]
    [InlineData(0, "  12     1    40 /bin/zsh -l\nnot a row\n", "")]
    public async Task AProcessTableThatCannotBeReadIsATypedRefusal(int exitCode, string output, string error)
    {
        using var ps = new FakeChild([RootAnswer.Exited], [OutputAnswer.Ended]) { ExitCode = exitCode };
        var launcher = new FakeLauncher(ps, receiver => Deliver(receiver, output, error));
        var refusal = await Assert.ThrowsAsync<RunnerException>(() => new ProcessTable(launcher.Launch, ProcessTable.SnapshotLimit).SnapshotAsync());
        Assert.Equal(RunnerError.ProcessTableUnreadable, refusal.Error);
    }

    // Control: readable rows parse, including a row without a command.
    [Fact]
    public async Task AReadableProcessTableReturnsItsRows()
    {
        using var ps = new FakeChild([RootAnswer.Exited], [OutputAnswer.Ended]);
        var launcher = new FakeLauncher(ps, receiver => Deliver(receiver, "  12     1    40 /bin/zsh -l\n   13    12     0\n", ""));
        var rows = await new ProcessTable(launcher.Launch, ProcessTable.SnapshotLimit).SnapshotAsync();
        Assert.Equal([new ProcessRow(12, 1, 40, "/bin/zsh -l"), new ProcessRow(13, 12, 0, "")], rows);
    }

    // A pid that cannot exist (macOS pids stay far below int.MaxValue) is Gone, not a failure.
    [Fact]
    public void KillingAPidThatCannotExistIsGone()
    {
        var kill = new ProcessTable(ChildProcess.Start, ProcessTable.SnapshotLimit).Kill(int.MaxValue);
        Assert.Equal(SurvivorKillResult.Gone, kill.Result);
    }

    /// <summary>A generous stall guard for the tick test, not a timing assertion.</summary>
    private static readonly TimeSpan StallGuard = TimeSpan.FromSeconds(30);

    // A timer tick that finds the previous tick's sample still reading the table returns without reading; once that sample ends the
    // next tick reads again.
    [Fact]
    public async Task ATimerTickDuringASampleIsSkipped()
    {
        var release = new TaskCompletionSource();
        var table = new FakeTable([], [new ProcessRow(100, 1, 10, "node suite")])
        {
            DuringRead = read => read == 1 ? release.Task.WaitAsync(StallGuard) : Task.CompletedTask,
        };
        await using var sampler = new ProcessSampler(table, Timeout.InfiniteTimeSpan);
        sampler.SampleOnTick();
        sampler.SampleOnTick();
        Assert.Equal(1, table.Reads);
        release.SetResult();
        await sampler.TickSample;
        sampler.SampleOnTick();
        Assert.Equal(2, table.Reads);
    }

    // VG4-1: a sample after Sweep(root) no longer walks that root: a process that reused the root's pid, with a child and a large
    // resident memory, neither raises the peak nor gives a second sweep anything to kill. Control: the first sweep kills the child seen
    // while the root ran (101).
    [Fact]
    public async Task ASampleAfterTheSweepNoLongerWalksTheTree()
    {
        var table = new FakeTable([], [new ProcessRow(100, 1, 10, "node suite"), new ProcessRow(101, 100, 10, "chrome first")])
        {
            LaterFromRead = 4, // reads: register, sample, the sweep's own read; then the timer's sample and the second sweep
            LaterRows = [new ProcessRow(100, 1, 999_999, "another program"), new ProcessRow(103, 100, 999_999, "its child")],
        };
        await using var sampler = new ProcessSampler(table, Timeout.InfiniteTimeSpan);
        await sampler.RegisterAsync(100);
        await sampler.SampleAsync();
        Assert.Equal([101], (await sampler.SweepAsync(100)).Killed.Select(row => row.Pid));
        var peak = sampler.PeakRssBytes;
        sampler.SampleOnTick();
        await sampler.TickSample;
        Assert.Equal(peak, sampler.PeakRssBytes);
        Assert.Empty((await sampler.SweepAsync(100)).Killed);
        Assert.Equal([101], table.Killed);
    }

    // The run header's `sampler` line reports the skipped samples with the first reason, or that none was skipped.
    [Theory]
    [InlineData(false, "no sample skipped")]
    [InlineData(true, "2 sample(s) skipped; first: ProcessTableUnreadable: ps refused read 1")]
    public async Task TheRunHeaderReportsSkippedSamples(bool refused, string expected)
    {
        var table = new FakeTable([], [new ProcessRow(100, 1, 10, "node suite")]) { RefuseFromRead = refused ? 1 : int.MaxValue };
        await using var sampler = new ProcessSampler(table, Timeout.InfiniteTimeSpan);
        await sampler.SampleAsync();
        await sampler.SampleAsync();
        Assert.Equal(expected, RunEngine.SamplerHeader(sampler));
    }

    // Disposal waits for a sample that still reads the table, so the memory it finds counts. Control: disposal ends once the read ends.
    [Fact]
    public async Task DisposalWaitsForTheSampleThatStillRuns()
    {
        var release = new TaskCompletionSource();
        var table = new FakeTable([], [new ProcessRow(100, 1, 10, "node suite")])
        {
            LaterFromRead = 2, // the first read is the registration's
            LaterRows = [new ProcessRow(100, 1, 30, "node suite")],
            DuringRead = read => read == 2 ? release.Task.WaitAsync(StallGuard) : Task.CompletedTask,
        };
        var sampler = new ProcessSampler(table, Timeout.InfiniteTimeSpan);
        await sampler.RegisterAsync(100);
        sampler.SampleOnTick();
        var disposal = sampler.DisposeAsync().AsTask();
        Assert.False(disposal.IsCompleted);
        release.SetResult();
        await disposal;
        Assert.Equal(30 * 1024, sampler.PeakRssBytes);
    }

    // A tick's failure that is no refused read ends the sampling. The header says so, because the peak may then be too low.
    [Fact]
    public async Task TheRunHeaderReportsAFailureThatEndedTheSampling()
    {
        await using var sampler = new ProcessSampler(FailingTable(), Timeout.InfiniteTimeSpan);
        sampler.SampleOnTick();
        await sampler.DisposeAsync(); // as the run does before it writes the header
        Assert.Equal("no sample skipped; process sampling ended early (InvalidOperationException: ps broke), so peakRssBytes may be too low",
            RunEngine.SamplerHeader(sampler));
    }

    // The error of a failing run survives the sampler's own failure, which the error output names.
    [Fact]
    public async Task AFailedSampleDoesNotReplaceTheErrorInFlight()
    {
        var inFlight = new RunnerException(RunnerError.ProcessNotStopped, "the suite still runs");
        await using var sampler = new ProcessSampler(FailingTable(), Timeout.InfiniteTimeSpan);
        var thrown = await Assert.ThrowsAsync<RunnerException>(async () =>
        {
            await using var sampling = sampler;
            sampler.SampleOnTick();
            throw inFlight;
        });
        Assert.Same(inFlight, thrown);
        await using var errors = new StringWriter();
        await RunEngine.ReportSamplingFailureAsync(sampler, errors);
        Assert.Equal("process sampling ended early (InvalidOperationException: ps broke)", errors.ToString().Trim());
    }

    private static FakeTable FailingTable() => new([], []) { DuringRead = _ => Task.FromException(new InvalidOperationException("ps broke")) };

    public enum SystemQuery { LoadAverage, MachineMemory }

    // A system query (sysctl) that exits non-zero (even with output that would parse) or prints what does not parse is a typed
    // SystemQueryFailed refusal.
    [Theory]
    [InlineData(SystemQuery.LoadAverage, 1, "")]
    [InlineData(SystemQuery.LoadAverage, 1, "{ 1.50 1.20 1.00 }\n")]
    [InlineData(SystemQuery.LoadAverage, 0, "{ high }\n")]
    [InlineData(SystemQuery.MachineMemory, 1, "")]
    [InlineData(SystemQuery.MachineMemory, 1, "68719476736\n")]
    [InlineData(SystemQuery.MachineMemory, 0, "lots\n")]
    public async Task ASystemQueryThatFailsIsATypedRefusal(SystemQuery query, int exitCode, string output)
    {
        using var sysctl = new FakeChild([RootAnswer.Exited], [OutputAnswer.Ended]) { ExitCode = exitCode };
        LaunchChild launch = new FakeLauncher(sysctl, receiver => Deliver(receiver, output, "")).Launch;
        var refusal = await Assert.ThrowsAsync<RunnerException>(() => QueryAsync(query, launch));
        Assert.Equal(RunnerError.SystemQueryFailed, refusal.Error);
    }

    // Control: readable answers parse.
    [Theory]
    [InlineData(SystemQuery.LoadAverage, "{ 1.50 1.20 1.00 }\n", 1.5)]
    [InlineData(SystemQuery.MachineMemory, "68719476736\n", 68719476736d)]
    public async Task AReadableSystemQueryReturnsItsValue(SystemQuery query, string output, double expected)
    {
        using var sysctl = new FakeChild([RootAnswer.Exited], [OutputAnswer.Ended]);
        LaunchChild launch = new FakeLauncher(sysctl, receiver => Deliver(receiver, output, "")).Launch;
        Assert.Equal(expected, await QueryAsync(query, launch));
    }

    private static async Task<double> QueryAsync(SystemQuery query, LaunchChild launch) =>
        query == SystemQuery.LoadAverage ? await ProcessTable.LoadAverageAsync(launch) : await MeasuredWorkers.MachineMemoryAsync(launch);

    private static void Deliver(IOutputReceiver receiver, string output, string error)
    {
        receiver.Write(OutputStream.Standard, output);
        receiver.Write(OutputStream.Error, error);
        receiver.End(OutputStream.Standard);
        receiver.End(OutputStream.Error);
    }
}
