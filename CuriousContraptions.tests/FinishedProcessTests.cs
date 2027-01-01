namespace CuriousContraptions.Tests;

/// <summary>A test's child process never outlives the test's wait for it, and never blocks the test for good.</summary>
public sealed class FinishedProcessTests
{
    /// <summary>A generous stall guard, not a timing assertion: without it a fault here would hold the whole round.</summary>
    private static readonly TimeSpan StallGuard = TimeSpan.FromSeconds(30);

    /// <summary>More than any pipe holds (64 KiB on macOS and Linux), so a write waits for a reader.</summary>
    private static readonly string MoreThanAPipeHolds = new('x', 1_000_000);

    [Fact]
    public async Task ACancelledWaitStopsTheProgram()
    {
        using var process = FinishedProcess.Start(new("sleep", ["600"]), takesInput: false);
        using var cancelling = new CancellationTokenSource();
        var wait = FinishedProcess.FinishAsync(process, null, null, cancelling.Token);
        await cancelling.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait.WaitAsync(StallGuard, TestContext.Current.CancellationToken));
        Assert.True(process.HasExited);
    }

    [Fact]
    public async Task AProgramThatNeverReadsItsInputIsStoppedAtTheLimit()
    {
        using var process = FinishedProcess.Start(new("sleep", ["600"]), takesInput: true);
        var wait = FinishedProcess.FinishAsync(process, MoreThanAPipeHolds, TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        var failure = await Assert.ThrowsAsync<Xunit.Sdk.FailException>(() => wait.WaitAsync(StallGuard, TestContext.Current.CancellationToken));
        Assert.Contains("sleep 600 did not finish within 00:00:01", failure.Message, StringComparison.Ordinal);
        Assert.True(process.HasExited);
    }

    // The program closes its input and keeps running, so the write fails while nothing else would ever end the wait.
    [Fact]
    public async Task AProgramThatRefusesItsInputIsStopped()
    {
        using var process = FinishedProcess.Start(new("sh", ["-c", "exec sleep 600 <&-"]), takesInput: true);
        var wait = FinishedProcess.FinishAsync(process, MoreThanAPipeHolds, null, TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<IOException>(() => wait.WaitAsync(StallGuard, TestContext.Current.CancellationToken));
        Assert.True(process.HasExited);
    }

    // The program fills its output before it reads anything. With the reads started after the write, each side waits for the other.
    [Fact]
    public async Task AProgramThatWritesBeforeItReadsGetsItsInput()
    {
        using var process = FinishedProcess.Start(new("sh", ["-c", "head -c 1000000 /dev/zero; cat"]), takesInput: true);
        var finished = await FinishedProcess.FinishAsync(process, MoreThanAPipeHolds, StallGuard, TestContext.Current.CancellationToken)
            .WaitAsync(StallGuard + StallGuard, TestContext.Current.CancellationToken);
        Assert.Equal((0, 2_000_000), (finished.ExitCode, finished.Output.Length));
    }
}
