namespace CuriousContraptions.TestRound;

/// <summary>How long a test process may go without finishing a test: <paramref name="Idle"/> while it uses under 1 % of a processor
/// core, <paramref name="Longest"/> however busy it is.</summary>
internal sealed record Limits(TimeSpan Idle, TimeSpan Longest)
{
    public static readonly Limits Usual = new(TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(60));
}

/// <summary>Decides from regular readings whether a test process hangs.</summary>
internal sealed class Watchdog(Limits limits)
{
    private int finished;
    private TimeSpan finishedAt;
    private TimeSpan busyAt;
    private TimeSpan processor;

    /// <summary>The limit that is exceeded, or none. All readings count from the start of the process.</summary>
    public FaultKind? Check(TimeSpan now, int testsFinished, TimeSpan processorUsed)
    {
        if (testsFinished != finished) (finished, finishedAt, busyAt, processor) = (testsFinished, now, now, processorUsed);
        // The sum also falls when a child process ends, which is activity too.
        else if ((processorUsed - processor).Duration() >= limits.Idle / 100) (busyAt, processor) = (now, processorUsed);
        if (now - finishedAt >= limits.Longest) return FaultKind.TooLong;
        return now - busyAt >= limits.Idle ? FaultKind.Idle : null;
    }
}
