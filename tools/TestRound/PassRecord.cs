using CuriousContraptions.E2eRunner;

namespace CuriousContraptions.TestRound;

/// <summary>The asked cases, divided by class into those that must run and those that have a usable pass.</summary>
internal sealed record Reuse(IReadOnlyList<TestCase> ToRun, IReadOnlyDictionary<ClassKey, StoredRun> Sources, IReadOnlyList<TestCase> Reused)
{
    public static Reuse Of(IReadOnlyList<TestCase> asked, IReadOnlyDictionary<ClassKey, StoredRun> sources)
    {
        var parts = asked.ToLookup(test => sources.ContainsKey(ClassKey.Of(test)));
        return new([.. parts[false]], sources, [.. parts[true]]);
    }

    public static Reuse None(IReadOnlyList<TestCase> asked) => Of(asked, new Dictionary<ClassKey, StoredRun>());
}

/// <summary>Which classes already passed on code that gives the same result, and what this run adds to the record.
/// The rules are in docs/delivery-workflow.md#reused-passes.</summary>
internal sealed class PassRecord
{
    private readonly DateTimeOffset started = DateTimeOffset.UtcNow;
    private readonly CodeState start;
    private readonly RunSetup setup;
    private readonly RoundOptions options;
    private readonly TextWriter output;
    private readonly CodeComparison code;

    private PassRecord(CodeState start, RunSetup setup, RoundOptions options, TextWriter output)
    {
        (this.start, this.setup, this.options, this.output) = (start, setup, options, output);
        code = new(start, output);
    }

    /// <summary>Notes the code before it is built. None when there is no commit to compare with; that is printed, and everything runs.</summary>
    public static PassRecord? Open(RoundOptions options, Func<string, RunSetup> readSetup, TextWriter output)
    {
        try
        {
            var states = options.Projects.Select(CodeState.Read).Distinct().ToArray();
            if (states.Length != 1) throw new RunnerException(RunnerError.GitFailed, "the projects are not in one unchanging worktree");
            if (options.FullRound is { } commit && commit != states[0].Commit)
                throw new RoundRefusedException(RefusalReason.CommitMoved, $"the full round built {commit}, but the worktree is now at {states[0].Commit}");
            return new(states[0], readSetup(options.Projects[0]), options, output);
        }
        catch (RunnerException error)
        {
            output.WriteLine($"no pass is reused or recorded: {error.Message}");
            return null;
        }
    }

    /// <summary>Whether this very commit has passed a full round of these projects that still counts.</summary>
    public bool AlreadyPassed()
    {
        if (!start.Clean) return false;
        var failed = new HashSet<ClassKey>();
        foreach (var run in RecordedRuns.Read(RecordedRuns.Folder(start), output))
        {
            if (run.Content is not { } content) return false;
            if (IsWholePass(run, content) && !failed.Overlaps(run.Classes.Keys))
            {
                output.WriteLine($"{start.Commit} already passed: {Describe(run, content)}");
                foreach (var program in content.Classes.GroupBy(entry => entry.Program, StringComparer.Ordinal))
                    output.WriteLine($"{program.Key}: {Count(program.Where(entry => entry.Outcome == ClassOutcome.Passed))} passed; reused: {Count(program.Where(entry => entry.Outcome == ClassOutcome.Reused))}");
                return true;
            }
            var failures = content.Classes.Where(entry => entry.Outcome == ClassOutcome.Failed).Select(entry => entry.Key).ToArray();
            if (failures.Length > 0 && code.With(content.Commit) != CodeRelation.Other) failed.UnionWith(failures);
        }
        return false;
    }

    /// <summary>Finds the classes that need not run again.</summary>
    public Reuse Plan(IReadOnlyList<TestCase> asked)
    {
        if (options.Again is { } reason) output.WriteLine($"no pass is reused, because: {reason}");
        else if (!start.Clean) output.WriteLine("no pass is reused: the worktree has changed or untracked files");
        else return Reuse.Of(asked, Sources(asked));
        return Reuse.None(asked);
    }

    /// <summary>One line for each run that passes were taken from.</summary>
    public void Print(Reuse reuse)
    {
        var cases = reuse.Reused.CountBy(ClassKey.Of).ToDictionary();
        foreach (var source in reuse.Sources.GroupBy(pair => pair.Value.Name, StringComparer.Ordinal))
        {
            var content = source.First().Value.Content!;
            var changed = code.Changed(content.Commit)!;
            output.WriteLine($"{source.Sum(pair => cases[pair.Key])} cases in {source.Count()} classes taken from {Describe(source.First().Value, content)}" +
                (changed.Count == 0 ? "" : $"; changed since then: {string.Join(", ", changed)}"));
        }
    }

    /// <summary>Records a run that passed as a whole with its passes, and any other with its failed classes only.</summary>
    /// <param name="failed">The classes that did not pass; empty when the run passed.</param>
    public void Save(Reuse reuse, IReadOnlySet<ClassKey> failed, IReadOnlyDictionary<ClassKey, int> results)
    {
        if (!IsUnchanged())
        {
            output.WriteLine("nothing is recorded: the worktree was not clean at one commit from before the build to after the tests");
            return;
        }
        var folder = RecordedRuns.Folder(start);
        if (failed.Count > 0) NameEarlierPasses(RecordedRuns.Read(folder, output), failed);
        var ran = reuse.ToRun.CountBy(ClassKey.Of).Where(entry => failed.Count == 0 || failed.Contains(entry.Key)).Select(entry => new RecordedClass(entry.Key.Program,
            entry.Key.Class, failed.Count == 0 ? ClassOutcome.Passed : ClassOutcome.Failed, entry.Value, results.GetValueOrDefault(entry.Key), null));
        var taken = failed.Count > 0 ? [] : reuse.Reused.CountBy(ClassKey.Of).Select(entry =>
            new RecordedClass(entry.Key.Program, entry.Key.Class, ClassOutcome.Reused, entry.Value, 0, reuse.Sources[entry.Key].Name));
        var name = RecordedRuns.Save(folder, new(failed.Count == 0 ? started : DateTimeOffset.UtcNow, options.Kind, start.Commit, setup, options.Logs, [.. ran, .. taken]));
        output.WriteLine($"recorded as run {name}");
    }

    private bool IsUnchanged()
    {
        try { return start.Clean && CodeState.Read(start.Top) == start; }
        catch (RunnerException error)
        {
            output.WriteLine(error.Message);
            return false;
        }
    }

    private Dictionary<ClassKey, StoredRun> Sources(IReadOnlyList<TestCase> asked)
    {
        var runs = RecordedRuns.Read(RecordedRuns.Folder(start), output);
        var unusable = runs.Where(run => run.Content is not null).ToDictionary(run => run.Name, run => new Lazy<string?>(() => WhyUnusable(run.Content!)), StringComparer.Ordinal);
        var sources = new Dictionary<ClassKey, StoredRun>();
        var flaky = new List<(ClassKey Class, StoredRun Pass, StoredRun Failure)>();
        foreach (var (key, count) in asked.CountBy(ClassKey.Of))
        {
            StoredRun? failure = null;
            foreach (var run in runs)
            {
                if (run.Content is not { } content) break;
                if (!run.Classes.TryGetValue(key, out var entry)) continue;
                if (entry.Outcome == ClassOutcome.Failed && code.With(content.Commit) != CodeRelation.Other) failure ??= run;
                if (entry.Outcome != ClassOutcome.Passed || code.With(content.Commit) != CodeRelation.Same || unusable[run.Name].Value is not null) continue;
                if (failure is not null) flaky.Add((key, run, failure));
                else if (entry.Cases == count) sources[key] = run;
                break;
            }
        }
        foreach (var pair in flaky.GroupBy(found => (Pass: found.Pass.Name, Failure: found.Failure.Name)))
            output.WriteLine($"{string.Join(", ", pair.Select(found => found.Class.Class))} passed in run {pair.Key.Pass} and failed after that in run {pair.Key.Failure} on the same code: flaky, so it runs again");
        foreach (var reason in unusable.Values.Where(reason => reason.IsValueCreated).Select(reason => reason.Value).OfType<string>().Distinct())
            output.WriteLine($"some passes on the same code are not used: {reason}");
        return sources;
    }

    /// <summary>Tells of a class that fails now although it passed before on the same code.</summary>
    private void NameEarlierPasses(IReadOnlyList<StoredRun> runs, IReadOnlySet<ClassKey> failed)
    {
        foreach (var key in failed)
            if (runs.FirstOrDefault(run => run.Classes.GetValueOrDefault(key)?.Outcome == ClassOutcome.Passed && code.With(run.Content!.Commit) == CodeRelation.Same) is { } earlier)
                output.WriteLine($"{key.Class} failed now but passed on the same code: {Describe(earlier, earlier.Content!)}");
    }

    private bool IsWholePass(StoredRun run, RecordedRun content) =>
        content.Kind == RunKind.FullRound && content.Commit == start.Commit && WhyUnusable(content) is null &&
        content.Classes.All(entry => entry.Outcome != ClassOutcome.Failed) &&
        options.Projects.All(project => run.Classes.Keys.Any(key => key.Program == Path.GetFileName(project)));

    /// <summary>A test may pass alone and fail beside others, so a full round takes nothing from a scoped run.</summary>
    private string? WhyUnusable(RecordedRun run)
    {
        if (options.Kind == RunKind.FullRound && run.Kind == RunKind.Scoped) return "a full round takes no pass of a scoped run";
        var differences = setup.Differences(run.Setup, options.Kind == RunKind.FullRound || run.Kind == RunKind.FullRound).ToArray();
        if (differences.Length > 0) return $"they were made with another {string.Join(", ", differences)}";
        return Directory.Exists(run.Logs) ? null : $"the logs {run.Logs} are gone";
    }

    private static string Count(IEnumerable<RecordedClass> entries)
    {
        var all = entries.ToArray();
        return $"{all.Sum(entry => entry.Cases)} cases in {all.Length} classes";
    }

    private static string Describe(StoredRun run, RecordedRun content) =>
        $"run {run.Name} ({(content.Kind == RunKind.FullRound ? "full round" : "scoped run")} of {content.Commit}, logs {content.Logs})";
}
