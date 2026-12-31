namespace CuriousContraptions.TestRound;

/// <summary>One start of a test program with what it reported and what was wrong with the process itself.</summary>
internal sealed record InvocationRun(Invocation Invocation, ProcessReport Report, IReadOnlyList<RoundFault> Faults);

/// <summary>Decides which classes a failed round blames. A fault that no test can be blamed for counts against every class it may
/// come from: a class too many only runs once more.</summary>
internal static class FailedClasses
{
    public static IReadOnlySet<ClassKey> Of(IReadOnlyList<TestCase> asked, IReadOnlyList<InvocationRun> runs)
    {
        var notPassed = Completeness.NotPassed(asked, [.. runs.Select(run => run.Report)]).Select(ClassKey.Of).ToHashSet();
        var failed = notPassed.ToHashSet();
        foreach (var run in runs)
        {
            var classes = run.Invocation.Cases.Select(ClassKey.Of).ToHashSet();
            var strays = run.Report.Results.Select(row => row.Case).Except(run.Invocation.Cases.Select(test => test.Key)).Any();
            var endedBadly = run.Faults.Count > 0 || Completeness.CheckEnd(run.Report).Any();
            if (strays || run.Report.Faults.Count > 0 || (endedBadly && !classes.Overlaps(notPassed))) failed.UnionWith(classes);
        }
        return failed.Count > 0 ? failed : asked.Select(ClassKey.Of).ToHashSet();
    }
}
