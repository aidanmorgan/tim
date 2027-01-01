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

    /// <summary>Notes the code before it is built. With --again no earlier pass of the classes asked for counts from here on, so a repeat that
    /// breaks off leaves none behind. None when there is no commit to compare with; that is printed, and everything runs.</summary>
    public static async Task<PassRecord?> OpenAsync(RoundOptions options, Func<string, Task<RunSetup>> readSetup, TextWriter output)
    {
        try
        {
            var states = new List<CodeState>();
            foreach (var project in options.Projects)
                if (await CodeState.ReadAsync(project).ConfigureAwait(false) is var state && !states.Contains(state)) states.Add(state);
            if (states.Count != 1) throw new RunnerException(RunnerError.GitFailed, "the projects are not in one unchanging worktree");
            if (options.FullRound is { } commit && commit != states[0].Commit)
                throw new RoundRefusedException(RefusalReason.CommitMoved, $"the full round built {commit}, but the worktree is now at {states[0].Commit}");
            var setup = await readSetup(options.Projects[0]).ConfigureAwait(false);
            if (options.Again is not null && states[0].CodeClean) await SaveRepeatAsync(states[0], setup, options, output).ConfigureAwait(false);
            return new(states[0], setup, options, output);
        }
        catch (RunnerException error)
        {
            await output.WriteLineAsync($"no pass is reused or recorded: {error.Message}").ConfigureAwait(false);
            return null;
        }
    }

    /// <summary>Whether this very commit has passed a full round of these projects that still counts.</summary>
    public async Task<bool> AlreadyPassedAsync()
    {
        if (!start.Clean) return false;
        var later = new List<StoredRun>();
        foreach (var run in RecordedRuns.Read(RecordedRuns.Folder(start), output))
        {
            if (run.Content is not { } content) return false;
            if (IsWholePass(run, content) && !run.Classes.Keys.Any(key => later.Any(other => other.Voiding(key) is not null)))
            {
                await output.WriteLineAsync($"{start.Commit} already passed: {Describe(run, content)}").ConfigureAwait(false);
                foreach (var program in content.Classes.GroupBy(entry => entry.Program, StringComparer.Ordinal))
                    await output.WriteLineAsync($"{program.Key}: {Count(program.Where(entry => entry.Outcome == ClassOutcome.Passed))} passed; reused: {Count(program.Where(entry => entry.Outcome == ClassOutcome.Reused))}").ConfigureAwait(false);
                return true;
            }
            if (await code.WithAsync(content.Commit).ConfigureAwait(false) != CodeRelation.Other) later.Add(run);
        }
        return false;
    }

    /// <summary>Finds the classes that need not run again.</summary>
    public async Task<Reuse> PlanAsync(IReadOnlyList<TestCase> asked)
    {
        if (options.Again is { } reason) await output.WriteLineAsync($"no pass is reused, because: {reason}").ConfigureAwait(false);
        else if (!start.Clean) await output.WriteLineAsync("no pass is reused: the worktree has changed or untracked files").ConfigureAwait(false);
        else return Reuse.Of(asked, await SourcesAsync(asked).ConfigureAwait(false));
        return Reuse.None(asked);
    }

    /// <summary>One line for each run that passes were taken from.</summary>
    public async Task PrintAsync(Reuse reuse)
    {
        var cases = reuse.Reused.CountBy(ClassKey.Of).ToDictionary();
        foreach (var source in reuse.Sources.GroupBy(pair => pair.Value.Name, StringComparer.Ordinal))
        {
            var content = source.First().Value.Content!;
            var changed = (await code.ChangedAsync(content.Commit).ConfigureAwait(false))!;
            await output.WriteLineAsync($"{source.Sum(pair => cases[pair.Key])} cases in {source.Count()} classes taken from {Describe(source.First().Value, content)}" +
                (changed.Count == 0 ? "" : $"; changed since then: {string.Join(", ", changed)}")).ConfigureAwait(false);
        }
    }

    /// <summary>The reused classes whose pass no longer counts, because another run has failed or repeated them while this one ran.</summary>
    public async Task<IReadOnlyList<RoundFault>> VoidedSinceAsync(Reuse reuse)
    {
        if (reuse.Reused.Count == 0) return [];
        var sources = await SourcesAsync(reuse.Reused).ConfigureAwait(false);
        return [.. reuse.Sources.Where(pair => !sources.ContainsKey(pair.Key)).Select(pair =>
            new RoundFault(FaultKind.PassVoided, pair.Key.Class, $"its pass in run {pair.Value.Name} no longer counts, by what was recorded since this run began"))];
    }

    /// <summary>Records a run that passed as a whole. The code must still be what was built.</summary>
    public async Task SavePassesAsync(Reuse reuse)
    {
        if (await IsUnchangedAsync().ConfigureAwait(false))
            await SaveAsync(started, [.. Entries(reuse.ToRun, ClassOutcome.Passed), .. Entries(reuse.Reused, ClassOutcome.Reused)]).ConfigureAwait(false);
        else await output.WriteLineAsync("nothing is recorded: the worktree was not clean at one commit from before the build to after the tests").ConfigureAwait(false);
    }

    /// <summary>Records the failed classes of a run that did not pass. They count against the commit it started from, also when the worktree
    /// has changed since.</summary>
    public async Task SaveFailuresAsync(Reuse reuse, IReadOnlySet<ClassKey> failed)
    {
        if (!start.CodeClean)
        {
            await output.WriteLineAsync("nothing is recorded: the worktree was not clean before the build, and not only slice records had changed").ConfigureAwait(false);
            return;
        }
        await NameEarlierPassesAsync(RecordedRuns.Read(RecordedRuns.Folder(start), output), failed).ConfigureAwait(false);
        await SaveAsync(DateTimeOffset.UtcNow, [.. Entries(reuse.ToRun, ClassOutcome.Failed).Where(entry => failed.Contains(entry.Key))]).ConfigureAwait(false);
    }

    private static async Task SaveRepeatAsync(CodeState start, RunSetup setup, RoundOptions options, TextWriter output)
    {
        string[] names = options.Classes.Count == 0 ? [RecordedClass.Every] : [.. options.Classes.Distinct(StringComparer.Ordinal)];
        var asked = options.Projects.SelectMany(project => names.Select(name => new RecordedClass(Path.GetFileName(project), name, ClassOutcome.AskedAgain, 0)));
        var name = RecordedRuns.Save(RecordedRuns.Folder(start), new(DateTimeOffset.UtcNow, options.Kind, start.Commit, start.Top, setup, options.Logs, [.. asked]));
        await output.WriteLineAsync($"no earlier pass of what is asked for counts any more on this code: repeat {name}").ConfigureAwait(false);
    }

    private async Task SaveAsync(DateTimeOffset time, IReadOnlyList<RecordedClass> classes)
    {
        var name = RecordedRuns.Save(RecordedRuns.Folder(start), new(time, options.Kind, start.Commit, start.Top, setup, options.Logs, classes));
        await output.WriteLineAsync($"recorded as run {name}").ConfigureAwait(false);
    }

    private static IEnumerable<RecordedClass> Entries(IReadOnlyList<TestCase> cases, ClassOutcome outcome) =>
        cases.CountBy(ClassKey.Of).Select(entry => new RecordedClass(entry.Key.Program, entry.Key.Class, outcome, entry.Value));

    private async Task<bool> IsUnchangedAsync()
    {
        try { return start.Clean && await CodeState.ReadAsync(start.Top).ConfigureAwait(false) == start; }
        catch (RunnerException error)
        {
            await output.WriteLineAsync(error.Message).ConfigureAwait(false);
            return false;
        }
    }

    private async Task<Dictionary<ClassKey, StoredRun>> SourcesAsync(IReadOnlyList<TestCase> asked)
    {
        var runs = RecordedRuns.Read(RecordedRuns.Folder(start), output);
        var unusable = runs.Where(run => run.Content is not null).ToDictionary(run => run.Name, run => new Lazy<string?>(() => WhyUnusable(run.Content!)), StringComparer.Ordinal);
        var sources = new Dictionary<ClassKey, StoredRun>();
        var lost = new List<(ClassKey Class, StoredRun Pass, string Reason)>();
        foreach (var (key, count) in asked.CountBy(ClassKey.Of))
        {
            string? voided = null;
            foreach (var run in runs)
            {
                if (run.Content is not { } content) break;
                if (voided is null && run.Voiding(key) is { } entry && await code.WithAsync(content.Commit).ConfigureAwait(false) != CodeRelation.Other) voided = WhyVoid(run, entry);
                if (run.Classes.GetValueOrDefault(key) is not { Outcome: ClassOutcome.Passed } pass) continue;
                if (await code.WithAsync(content.Commit).ConfigureAwait(false) != CodeRelation.Same ||unusable[run.Name].Value is not null) continue;
                if (voided is not null) lost.Add((key, run, voided));
                else if (pass.Cases == count) sources[key] = run;
                break;
            }
        }
        foreach (var pair in lost.GroupBy(found => (Pass: found.Pass.Name, found.Reason)))
            await output.WriteLineAsync($"{string.Join(", ", pair.Select(found => found.Class.Class))} passed in run {pair.Key.Pass} {pair.Key.Reason}, so that pass is not used").ConfigureAwait(false);
        foreach (var reason in unusable.Values.Where(reason => reason.IsValueCreated).Select(reason => reason.Value).OfType<string>().Distinct())
            await output.WriteLineAsync($"some passes on the same code are not used: {reason}").ConfigureAwait(false);
        return sources;
    }

    private static string WhyVoid(StoredRun run, RecordedClass entry) => entry.Outcome == ClassOutcome.Failed
        ? $"and failed after that in run {run.Name} on the same code: flaky"
        : $"but was asked for again after that in run {run.Name}, and has not passed since";

    /// <summary>Tells of a class that fails now although it passed before on the same code.</summary>
    private async Task NameEarlierPassesAsync(IReadOnlyList<StoredRun> runs, IReadOnlySet<ClassKey> failed)
    {
        foreach (var key in failed)
            foreach (var run in runs.Where(run => run.Classes.GetValueOrDefault(key)?.Outcome == ClassOutcome.Passed))
            {
                if (await code.WithAsync(run.Content!.Commit).ConfigureAwait(false) != CodeRelation.Same) continue;
                await output.WriteLineAsync($"{key.Class} failed now but passed on the same code: {Describe(run, run.Content!)}").ConfigureAwait(false);
                break;
            }
    }

    private bool IsWholePass(StoredRun run, RecordedRun content) =>
        content.Kind == RunKind.FullRound && content.Commit == start.Commit && WhyUnusable(content) is null &&
        content.Classes.All(entry => entry.Outcome is ClassOutcome.Passed or ClassOutcome.Reused) &&
        options.Projects.All(project => run.Classes.Keys.Any(key => key.Program == Path.GetFileName(project)));

    /// <summary>A test may pass alone and fail beside others, so a full round takes nothing from a scoped run. A scoped run builds only what
    /// looks changed, so its pass may be of older code than its commit; it counts only where the same files would be built again.</summary>
    private string? WhyUnusable(RecordedRun run)
    {
        if (options.Kind == RunKind.FullRound && run.Kind == RunKind.Scoped) return "a full round takes no pass of a scoped run";
        if (run.Kind == RunKind.Scoped && run.Worktree != start.Top) return $"they are of a scoped run in another worktree ({run.Worktree})";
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
