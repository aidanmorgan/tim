namespace CuriousContraptions.TestRound;

/// <summary>The proof that no test was missed: compares what was asked for with what the processes reported.</summary>
internal static class Completeness
{
    private sealed record Reported(int Process, RowResult Row, int? Total);

    public static IEnumerable<RoundFault> Check(IReadOnlyList<TestCase> asked, IReadOnlyList<ProcessReport> reports)
    {
        var byCase = ByCase(reports);
        var names = asked.ToDictionary(test => test.Key, test => test.Name);
        return asked.SelectMany(test => CheckCase(test.Name, [.. byCase[test.Key]]))
            .Concat(reports.SelectMany(CheckEnd))
            .Concat(byCase.Where(rows => !names.ContainsKey(rows.Key))
                .Select(rows => new RoundFault(FaultKind.NotAskedFor, rows.First().Row.Name, $"{rows.Key.Program} ran it, but it is not one of the tests this round asked for")))
            .Concat(byCase.SelectMany(rows => rows).Where(reported => reported.Row.Outcome != RowOutcome.Passed)
                .Select(reported => new RoundFault(FaultKind.NotPassed, reported.Row.Name, $"{reported.Row.Outcome} {reported.Row.Message}")));
    }

    /// <summary>The cases without one complete pass.</summary>
    public static IEnumerable<TestCase> NotPassed(IReadOnlyList<TestCase> asked, IReadOnlyList<ProcessReport> reports)
    {
        var byCase = ByCase(reports);
        return asked.Where(test => CheckCase(test.Name, [.. byCase[test.Key]]).Any() || byCase[test.Key].Any(reported => reported.Row.Outcome != RowOutcome.Passed));
    }

    private static ILookup<CaseKey, Reported> ByCase(IReadOnlyList<ProcessReport> reports) =>
        reports.SelectMany((report, process) => report.Results.Select(row =>
            new Reported(process, row, report.Totals.TryGetValue(row.Case, out var total) ? total : null))).ToLookup(reported => reported.Row.Case);

    /// <summary>A process that ends with code 0 before its cleanup has not proved anything about that cleanup.</summary>
    public static IEnumerable<RoundFault> CheckEnd(ProcessReport report)
    {
        var (totals, seen) = (report.AssemblyTotals, report.Results.Count);
        if (totals.Count != 1) yield return new(FaultKind.NotFinished, report.Program, $"one of its processes reported its end {totals.Count} times, not once");
        else if (totals[0] != seen) yield return new(FaultKind.NotFinished, report.Program, $"one of its processes reports {totals[0]} results in all, but {seen} arrived");
    }

    private static IEnumerable<RoundFault> CheckCase(string name, IReadOnlyList<Reported> rows)
    {
        if (rows.Count == 0) yield return new(FaultKind.NoResult, name, "it has no result");
        var processes = rows.GroupBy(reported => reported.Process).ToArray();
        if (processes.Length > 1) yield return new(FaultKind.TwoProcesses, name, $"it ran in {processes.Length} processes");
        foreach (var process in processes)
        {
            foreach (var twice in process.GroupBy(reported => reported.Row.Test, StringComparer.Ordinal).Where(same => same.Count() > 1))
                yield return new(FaultKind.ResultTwice, twice.First().Row.Name, $"it has {twice.Count()} results");
            var (seen, total) = (process.Count(), process.First().Total);
            if (total is null) yield return new(FaultKind.RowsLost, name, $"it did not finish: {seen} results arrived");
            else if (total != seen) yield return new(FaultKind.RowsLost, name, $"it reports {total} results, but {seen} arrived");
        }
    }
}
