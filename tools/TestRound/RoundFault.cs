namespace CuriousContraptions.TestRound;

/// <summary>Everything that makes a round fail.</summary>
internal enum FaultKind
{
    BuildFailed = 1, ListingFailed, NothingToRun, ListedTwice, NotListed, DeferredNotFound, DeferredTwice,
    NoResult, RowsLost, ResultTwice, TwoProcesses, NotAskedFor, NotPassed, NotFinished,
    UnreadableLine, ErrorReported, ProcessFailed, Idle, TooLong,
}

/// <summary>One fault: what it concerns (a test by its name, or a test program) and what is wrong with it.</summary>
internal sealed record RoundFault(FaultKind Kind, string Subject, string Detail)
{
    public override string ToString() => $"{Kind}: {Subject}: {Detail}";
}
