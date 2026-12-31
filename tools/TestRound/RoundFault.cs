namespace CuriousContraptions.TestRound;

/// <summary>Everything that makes a round fail.</summary>
internal enum FaultKind
{
    BuildFailed = 1, ListingFailed, NothingToRun, ListedTwice, NotListed, NamedTwice, DeferredNotFound, DeferredTwice,
    NoResult, RowsLost, ResultTwice, TwoProcesses, NotAskedFor, NotPassed, NotFinished,
    UnreadableLine, ErrorReported, ProcessFailed, Idle, TooLong, PassVoided,
}

/// <summary>One fault: what it concerns (a test by its name, or a test program) and what is wrong with it.</summary>
internal sealed record RoundFault(FaultKind Kind, string Subject, string Detail)
{
    public override string ToString() => $"{Kind}: {Subject}: {Detail}";

    /// <summary>Writes the whole list of a failed round beside its logs.</summary>
    public static Task SaveAsync(string logs, IReadOnlyList<RoundFault> faults) =>
        File.WriteAllLinesAsync(Path.Combine(logs, "faults.txt"), faults.Select(fault => fault.ToString()));
}
