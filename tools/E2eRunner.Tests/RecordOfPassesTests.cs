using System.Collections;
using System.Text.RegularExpressions;
using CuriousContraptions.TestRound;
using Xunit;

namespace CuriousContraptions.E2eRunner.Tests;

/// <summary>A class that passed runs again unless nothing that a test can read has changed since. Every test works in a real Git repository
/// with one test project, whose program passes on to tools/TestRound.StandIn and notes which classes it was asked for.</summary>
public sealed partial class RecordOfPassesTests : IAsyncLifetime
{
    private const string Project = "Sample";
    private const string SliceRecord = "_bmad-output/implementation-artifacts/spec-one.md";
    private const string RunLogs = "_bmad-output/implementation-artifacts/run-logs";

    /// <summary>What makes First fail while it runs; see tools/TestRound.StandIn.</summary>
    private const string Failing = "touch \"$TMPDIR/stand-in\"";
    private static readonly string[] First = ["First"];
    private static readonly string[] Both = ["First", "Second"];
    private static readonly Deferral Nothing = new(Project, []);
    private static readonly RunSetup Usual = new("10.0.1", "v26.0.0", new Dictionary<OutsideSetting, string> { [OutsideSetting.CompilerLogs] = "/logs/one" });

    /// <summary>A pass made with it is not usable with the usual setup, but a failure counts whatever the setup.</summary>
    private static readonly RunSetup OtherNode = Usual with { Node = "v26.0.1" };

    private static readonly Dictionary<string, RunSetup> OtherSetups = new(StringComparer.Ordinal)
    {
        [".NET SDK (10.0.1)"] = Usual with { DotNet = "10.0.2" },
        ["Node (v26.0.0)"] = OtherNode,
        ["CSHARP_STATIC_GATE_BINLOGS"] = Usual with { Settings = new Dictionary<OutsideSetting, string> { [OutsideSetting.CompilerLogs] = "/logs/two" } },
        ["DefineConstants"] = Usual with { Settings = new Dictionary<OutsideSetting, string>(Usual.Settings) { [OutsideSetting.DefineConstants] = "FAST" } },
    };

    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("record-of-passes-");
    private readonly string repository;
    private readonly string program;
    private int rounds;

    public static TheoryData<string> OtherSetupNames => [.. OtherSetups.Keys];

    private string Runs => Path.Combine(repository, ".git", "tim-rounds", "runs");

    /// <summary>What the test program does before it runs its tests; a shell script.</summary>
    private string During => Path.Combine(folder.FullName, "during.sh");

    public RecordOfPassesTests()
    {
        repository = folder.CreateSubdirectory("repository").FullName;
        program = Path.Combine(folder.CreateSubdirectory("program").FullName, Project);
    }

    public async ValueTask InitializeAsync()
    {
        await File.WriteAllTextAsync(program, $"#!/bin/sh\ncase \"$*\" in *-method*) . '{During}' ;; esac\nexec '{TestRoundTests.StandInPath}' \"$@\"\n", TestContext.Current.CancellationToken);
        Assert.Equal(0, (await Processes.RunAsync("chmod", ["+x", program])).ExitCode);
        File.CreateSymbolicLink($"{program}.dll", $"{TestRoundTests.StandInPath}.dll");
        await DuringAsync("");
        await Processes.GitAsync(repository, "init", "-q", "-b", "main");
        await Processes.GitAsync(repository, "config", "user.name", "Tester");
        await Processes.GitAsync(repository, "config", "user.email", "tester@example.invalid");
        WriteProject("");
        Write("docs/guide.md", "a guide that a test may read");
        Write(SliceRecord, "a slice record");
        await CommitAsync();
    }

    public ValueTask DisposeAsync()
    {
        folder.Delete(true);
        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData("_bmad-output/implementation-artifacts/spec-one.md", true)]
    [InlineData("_bmad-output/implementation-artifacts/run-logs/spec-one-log.md", true)]
    [InlineData("_bmad-output/implementation-artifacts/evidence/notes.md", false)]
    [InlineData("_bmad-output/implementation-artifacts/sprint-status.yaml", false)]
    [InlineData("_bmad-output/implementation-artifacts/Pile.cs", false)]
    [InlineData("docs/guide.md", false)]
    [InlineData("unknown", false)]
    public async Task APassIsReusedOnlyWhenNothingButSliceRecordsChanged(string path, bool reused)
    {
        var (source, passed) = (await HeadAsync(), await RunAsync(Both));
        Write(path, "changed");
        await CommitAsync();

        var next = await RunAsync(Both);
        Assert.True(next.Passed, next.Said);
        Assert.Equal(reused ? [] : Both, next.Ran);
        Assert.Contains(reused
            ? $"{Project}: Failed: 0, Passed: 0, Skipped: 0, Not run: 0, Total: 0 (0 cases in 0 classes); reused: 6 cases in 2 classes"
            : $"{Project}: Failed: 0, Passed: 10, Skipped: 0, Not run: 0, Total: 10 (6 cases in 2 classes)\n", next.Said, StringComparison.Ordinal);
        Assert.Equal(reused, next.Said.Contains(
            $"6 cases in 2 classes taken from run {passed.Run} (scoped run of {source}, logs {passed.Logs}); changed since then: {path}", StringComparison.Ordinal));
    }

    /// <summary>A rename is a removal in one place and an addition in the other, and each place counts.</summary>
    [Theory]
    [InlineData(SliceRecord, "docs/moved.md")]
    [InlineData("docs/guide.md", "_bmad-output/implementation-artifacts/guide.md")]
    public async Task ARenameAcrossTheEdgeOfTheSliceRecordsRunsTheClassAgain(string from, string to)
    {
        await RunAsync(First);
        await Processes.GitAsync(repository, "mv", from, to);
        await CommitAsync();
        Assert.Equal(First, (await RunAsync(First)).Ran);
    }

    /// <summary>A class without a pass runs beside one that has it, and a reused pass is not a source for the next run: that still
    /// names the run in which the class ran.</summary>
    [Fact]
    public async Task OnlyTheClassesWithoutAPassRunAndTheSourceStaysTheRunThatRanThem()
    {
        var first = await RunAsync(First);
        var second = await RunAsync(Both);
        var third = await RunAsync(Both);
        Assert.Equal("Second", Assert.Single(second.Ran));
        Assert.Empty(third.Ran);
        Assert.Contains($"3 cases in 1 classes taken from run {first.Run} ", third.Said, StringComparison.Ordinal);
        Assert.Contains($"3 cases in 1 classes taken from run {second.Run} ", third.Said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APassOfACommitThatGitNoLongerHasIsNamedAndNotUsed()
    {
        var kept = await HeadAsync();
        Write(SliceRecord, "changed");
        await CommitAsync();
        var lost = await HeadAsync();
        await RunAsync(First);
        await Processes.GitAsync(repository, "reset", "-q", "--hard", kept);
        await Processes.GitAsync(repository, "reflog", "expire", "--expire=now", "--all");
        await Processes.GitAsync(repository, "gc", "-q", "--prune=now");

        var next = await RunAsync(First);
        Assert.Equal(First, next.Ran);
        Assert.Contains($"commit {lost} cannot be compared", next.Said, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(OtherSetupNames))]
    public async Task APassMadeWithAnotherSetupIsNamedAndNotUsed(string difference)
    {
        await RunAsync(First);
        var next = await RunAsync(First, setup: OtherSetups[difference]);
        Assert.Equal(First, next.Ran);
        Assert.Contains($"they were made with another {difference}", next.Said, StringComparison.Ordinal);
    }

    /// <summary>MSBuild reads environment variables without regard to case, and one that is empty is the same as none.</summary>
    [Fact]
    public void TheSettingsAreTheVariablesThatTheBuildOrATestReads()
    {
        var found = RunSetup.SettingsIn(new Hashtable { ["defineconstants"] = "FAST", ["NUGET_PACKAGES"] = "", ["CSHARP_STATIC_GATE_BINLOGS"] = "/logs/one", ["EDITOR"] = "vi" });
        Assert.Equal([(OutsideSetting.DefineConstants, "FAST"), (OutsideSetting.CompilerLogs, "/logs/one")], found.Select(pair => (pair.Key, pair.Value)).Order());
    }

    /// <summary>The changes come before the run, or while its tests run. A failure belongs to the commit from which the run started, whatever
    /// changed after that, so it voids the pass that is already there. Uncommitted slice records leave the code that of the commit; a rename
    /// changes both of its paths.</summary>
    [Theory]
    [InlineData("touch untracked", false, false, false)]
    [InlineData("touch untracked", false, true, false)]
    [InlineData("touch untracked", true, false, false)]
    [InlineData("git commit -q --allow-empty -m moved", true, false, false)]
    [InlineData("touch untracked", true, true, true)]
    [InlineData("echo changed > docs/guide.md && git commit -q -a -m moved", true, true, true)]
    [InlineData($"echo changed > {SliceRecord}", false, false, false)]
    [InlineData($"echo changed > {SliceRecord}", false, true, true)]
    [InlineData($"mkdir {RunLogs} && touch {RunLogs}/spec-one-log.md", false, true, true)]
    [InlineData($"echo changed > {SliceRecord} && touch untracked", false, true, false)]
    [InlineData($"git mv {SliceRecord} docs/moved.md", false, true, false)]
    [InlineData($"git mv docs/guide.md {SliceRecord}.md", false, true, false)]
    public async Task APassIsRecordedOnlyFromACleanWorktreeAndAFailureOnlyFromTheCodeOfItsCommit(string change, bool during, bool fails, bool recorded)
    {
        var source = await HeadAsync();
        await RunAsync(First, setup: OtherNode);
        var command = $"(cd '{repository}' && {change})";
        if (!during) Assert.Equal(0, (await Processes.RunAsync("/bin/sh", ["-c", command])).ExitCode);
        await DuringAsync((during ? command + "\n" : "") + (fails ? Failing : ""));
        var changed = await RunAsync(First);
        Assert.Equal(fails, !changed.Passed);
        Assert.Equal(recorded, changed.Run.Length > 0);
        Assert.NotEqual(recorded, changed.Said.Contains("nothing is recorded: the worktree was not clean", StringComparison.Ordinal));

        await DuringAsync("");
        await Processes.GitAsync(repository, "reset", "-q", "--hard", source);
        await Processes.GitAsync(repository, "clean", "-q", "-f", "-d");
        Assert.Equal(recorded ? First : [], (await RunAsync(First, setup: OtherNode)).Ran);
    }

    [Fact]
    public async Task AnUntrackedFileKeepsAnEarlierPassFromBeingUsed()
    {
        await RunAsync(First);
        Write("untracked", "");
        var next = await RunAsync(First);
        Assert.Equal(First, next.Ran);
        Assert.Contains("no pass is reused: the worktree has changed or untracked files", next.Said, StringComparison.Ordinal);
    }

    /// <summary>The code is noted before the build, so a file that the build leaves behind counts as a change.</summary>
    [Theory]
    [InlineData("", true)]
    [InlineData("""<Touch Files="../left-by-the-build" AlwaysCreate="true" />""", false)]
    public async Task ABuildThatChangesTheWorktreeRecordsNothing(string step, bool recorded)
    {
        WriteProject(step);
        await CommitAsync();
        var (passed, said) = await BuildAndRunAsync();
        Assert.True(passed, said);
        Assert.Equal(recorded, Directory.Exists(Runs));
    }

    /// <summary>From the moment a class is asked for again only a new pass of it counts, also when no test starts because the build fails.
    /// A class that was not asked for keeps its pass. A repeat with other code than that of the commit says nothing about the commit.</summary>
    [Theory]
    [InlineData("", true)]
    [InlineData(SliceRecord, true)]
    [InlineData("docs/guide.md", false)]
    public async Task ARepeatThatFailsBeforeItsTestsVoidsTheEarlierPassesOfItsClasses(string uncommitted, bool voided)
    {
        var broken = Path.Combine(folder.FullName, "broken");
        WriteProject($"""<Error Condition="Exists('{broken}')" Text="the sample does not build" />""");
        await CommitAsync();
        var pass = await RunAsync(Both);
        await File.WriteAllTextAsync(broken, "", TestContext.Current.CancellationToken);
        if (uncommitted.Length > 0) Write(uncommitted, "changed");
        var (passed, said) = await BuildAndRunAsync("--again", "a new machine");
        Assert.False(passed);
        Assert.Contains("BuildFailed", said, StringComparison.Ordinal);

        await Processes.GitAsync(repository, "reset", "-q", "--hard");
        var next = await RunAsync(Both);
        Assert.Equal(voided ? First : [], next.Ran);
        Assert.Equal(voided, next.Said.Contains($"First passed in run {pass.Run} but was asked for again after that", StringComparison.Ordinal));
        Assert.Empty((await RunAsync(Both)).Ran);
    }

    /// <summary>The full-round script asks its question with --again before it builds. Whatever ends the round after that, no earlier pass
    /// counts, on this commit or on one with the same code, until a full round passes.</summary>
    [Fact]
    public async Task ARepeatedFullRoundThatBreaksOffVoidsTheEarlierPassesOnTheSameCode()
    {
        await RunFullRoundAsync();
        var passed = await HeadAsync();
        Write(SliceRecord, "changed");
        await CommitAsync();
        Assert.False(await AlreadyPassedAsync(Usual, "--again", "a new machine"));

        await Processes.GitAsync(repository, "reset", "-q", "--hard", passed);
        Assert.False(await AlreadyPassedAsync(Usual));
        Assert.Equal(Both, (await RunFullRoundAsync()).Ran);
        Assert.True(await AlreadyPassedAsync(Usual));
    }

    /// <summary>A class that passes and fails on the same code is flaky: its earlier pass is void until it passes again.</summary>
    [Fact]
    public async Task AFailureVoidsTheEarlierPassUntilTheClassPassesAgain()
    {
        var pass = await RunAsync(First);
        await DuringAsync(Failing);
        var failure = await RunAsync(First, "--again", "to see it fail");
        Assert.False(failure.Passed);
        Assert.Equal(First, failure.Ran);
        Assert.Contains("no pass is reused, because: to see it fail", failure.Said, StringComparison.Ordinal);
        Assert.Contains($"First failed now but passed on the same code: run {pass.Run} ", failure.Said, StringComparison.Ordinal);

        await DuringAsync("");
        var repeat = await RunAsync(First);
        Assert.True(repeat.Passed, repeat.Said);
        Assert.Equal(First, repeat.Ran);
        Assert.Contains($"First passed in run {pass.Run} and failed after that in run {failure.Run} on the same code: flaky", repeat.Said, StringComparison.Ordinal);
        Assert.Empty((await RunAsync(First)).Ran);
    }

    /// <summary>Second runs while the pass of First is reused. A failure of First that another run records meanwhile fails this run too.</summary>
    [Fact]
    public async Task AFailureThatAnotherRunRecordsMeanwhileFailsTheRunThatReusesThePass()
    {
        await RunAsync(First, setup: OtherNode);
        await DuringAsync(Failing);
        var failure = await RunAsync(First);
        var aside = Path.Combine(folder.FullName, "failure.json");
        File.Move(Path.Combine(Runs, $"{failure.Run}.json"), aside);
        await DuringAsync($"cp '{aside}' '{Runs}'");

        var next = await RunAsync(Both, setup: OtherNode);
        Assert.Equal("Second", Assert.Single(next.Ran));
        Assert.False(next.Passed, next.Said);
        Assert.Contains("PassVoided: StandIn.First", next.Said, StringComparison.Ordinal);
        Assert.Empty(next.Run);
    }

    /// <summary>An entry that becomes unreadable during the run may be a failure, so the run fails and says which file it is.</summary>
    [Fact]
    public async Task AnEntryThatIsDamagedMeanwhileFailsTheRunThatReusesAPassAndIsNamed()
    {
        await RunAsync(First, setup: OtherNode);
        var damaged = Path.Combine(Runs, "damaged.json");
        await DuringAsync($"echo '{{' > '{damaged}'");

        var next = await RunAsync(Both, setup: OtherNode);
        Assert.Equal("Second", Assert.Single(next.Ran));
        Assert.Contains("PassVoided: StandIn.First", next.Said, StringComparison.Ordinal);
        Assert.Contains($"{damaged} is damaged", next.Said, StringComparison.Ordinal);
    }

    /// <summary>First runs in the same process as a class with a fault. A failed test accounts for the fault, and then First keeps its pass,
    /// which was made with another setup so that First runs here. A fault that belongs to no test may be the work of either class.</summary>
    [Theory]
    [InlineData("Failed", true)]
    [InlineData("Killed", true)]
    [InlineData("EndsWithOne", false)]
    [InlineData("CleanupFailure", false)]
    [InlineData("Unlisted", false)]
    public async Task AFailedRunVoidsThePassesOfTheClassesThatMayBeToBlame(string faulty, bool kept)
    {
        await RunAsync(First, setup: OtherNode);
        var failure = await RunAsync(["First", faulty], "--processes", "1");
        Assert.False(failure.Passed, failure.Said);
        Assert.Contains("First", failure.Ran);
        Assert.Equal(kept ? [] : First, (await RunAsync(First, setup: OtherNode)).Ran);
    }

    /// <summary>A test may pass alone and fail beside others, so a full round takes nothing from a scoped run.</summary>
    [Fact]
    public async Task AFullRoundUsesOnlyPassesOfFullRoundsAndAScopedRunUsesBoth()
    {
        Assert.Contains("(3 cases in 1 classes)", (await RunAsync(First)).Said, StringComparison.Ordinal);
        Assert.False(await AlreadyPassedAsync(Usual));
        var full = await RunFullRoundAsync();
        Assert.True(full.Passed, full.Said);
        Assert.Equal(Both, full.Ran);
        Assert.Contains("a full round takes no pass of a scoped run", full.Said, StringComparison.Ordinal);
        Assert.Empty((await RunAsync(Both)).Ran);
        Assert.Empty((await RunFullRoundAsync()).Ran);
    }

    /// <summary>The full-round script asks this before it builds anything. Only this very commit counts, and a later failure of any class
    /// voids the answer, also one of a scoped run.</summary>
    [Fact]
    public async Task ACommitHasAlreadyPassedUntilTheSetupTheCommitOrAResultChanges()
    {
        await RunFullRoundAsync();
        Assert.True(await AlreadyPassedAsync(Usual));
        Assert.False(await AlreadyPassedAsync(OtherNode));
        var passed = await HeadAsync();
        Write(SliceRecord, "changed");
        await CommitAsync();
        Assert.False(await AlreadyPassedAsync(Usual));
        await Processes.GitAsync(repository, "reset", "-q", "--hard", passed);
        Assert.True(await AlreadyPassedAsync(Usual));

        await DuringAsync(Failing);
        await RunAsync(First, setup: OtherNode);
        Assert.False(await AlreadyPassedAsync(Usual));
    }

    /// <summary>The full-round script builds on the answer no only. A tool that cannot say must not look like one that says no.</summary>
    [Fact]
    public async Task TheAnswerThatACommitHasNotPassedIsNotAFault()
    {
        string[] question = ["--full-round", await HeadAsync(), "--passed", Path.Combine(repository, Project)];
        Assert.Equal(3, await TestRound.Program.Main(question));
        Directory.Move(Path.Combine(repository, ".git"), Path.Combine(repository, "gone"));
        Assert.Equal(1, await TestRound.Program.Main(question));
    }

    [Fact]
    public async Task AFullRoundOfAnotherCommitThanItsBuildIsRefused()
    {
        var options = RoundOptions.Parse(["--full-round", new string('0', 40), Path.Combine(repository, Project)]);
        var refusal = await Assert.ThrowsAsync<RoundRefusedException>(() => PassRecord.OpenAsync(options, _ => Task.FromResult(Usual), TextWriter.Null));
        Assert.Equal(RefusalReason.CommitMoved, refusal.Reason);
    }

    /// <summary>Two worktrees share one record. Each test program waits until the other has started, so the two runs overlap.</summary>
    [Fact]
    public async Task TwoRunsThatOverlapInDifferentWorktreesBothStayInTheRecord()
    {
        var other = await AddWorktreeAsync();
        var started = Path.Combine(folder.FullName, "started");
        await DuringAsync($"echo >> '{started}'; until [ \"$(grep -c '' '{started}')\" -ge 2 ]; do sleep 0.05; done");
        var both = await Task.WhenAll(RunAsync(First), RunAsync(["Second"], at: other));
        Assert.All(both, run => Assert.True(run.Passed, run.Said));

        Assert.Empty((await RunAsync(First)).Ran);
        Assert.Empty((await RunAsync(["Second"], at: other)).Ran);
    }

    /// <summary>A scoped run builds incrementally, so its pass may be of a file that its own worktree no longer has. Another worktree does not
    /// take it. A failure counts in all of them, and so does the pass of a full round, which compiles everything anew.</summary>
    [Fact]
    public async Task AScopedPassCountsInItsOwnWorktreeAndAFailureOrAFullRoundInAll()
    {
        var other = await AddWorktreeAsync();
        await RunAsync(First);
        var elsewhere = await RunAsync(First, at: other, setup: Usual);
        Assert.Equal(First, elsewhere.Ran);
        Assert.Matches($@"of a scoped run in another worktree \(.*{Regex.Escape(repository)}\)", elsewhere.Said);

        await DuringAsync(Failing);
        await RunAsync(First, at: other, setup: OtherNode);
        await DuringAsync("");
        Assert.Equal(First, (await RunAsync(First)).Ran);

        await RunFullRoundAsync();
        Assert.Empty((await RunAsync(Both, at: other)).Ran);
    }

    /// <summary>A damaged entry may be a failure that voids what came before it. A pass after it is usable.</summary>
    [Fact]
    public async Task ADamagedEntryIsNamedAndNothingBeforeItIsUsed()
    {
        await RunAsync(First);
        var damaged = Path.Combine(Runs, "damaged.json");
        await File.WriteAllTextAsync(damaged, """{"Kind":""", TestContext.Current.CancellationToken);
        var next = await RunAsync(First);
        Assert.Equal(First, next.Ran);
        Assert.Contains($"{damaged} is damaged", next.Said, StringComparison.Ordinal);
        Assert.Empty((await RunAsync(First)).Ran);
    }

    [Fact]
    public async Task AClassWithAnotherNumberOfCasesRunsAgain()
    {
        await RunAsync(First);
        var next = await RunAsync(First, deferral: new(Project, ["StandIn.First.M2"]));
        Assert.Equal(First, next.Ran);
        Assert.Contains("(2 cases in 1 classes)", next.Said, StringComparison.Ordinal);
    }

    /// <summary>Whoever reviews a reused pass must be able to read what it said.</summary>
    [Fact]
    public async Task APassWhoseLogsAreGoneIsNamedAndNotUsed()
    {
        var pass = await RunAsync(First);
        Directory.Delete(pass.Logs, true);
        var next = await RunAsync(First);
        Assert.Equal(First, next.Ran);
        Assert.Contains($"the logs {pass.Logs} are gone", next.Said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheRecordKeepsTheNewestRuns()
    {
        Directory.CreateDirectory(Runs);
        for (var entry = 0; entry < RecordedRuns.MostRuns; entry++)
            await File.WriteAllTextAsync(Path.Combine(Runs, $"0000{entry:0000}.json"), "", TestContext.Current.CancellationToken);
        var run = await RunAsync(First);
        var names = Directory.GetFiles(Runs).Select(Path.GetFileNameWithoutExtension).ToArray();
        Assert.Equal(RecordedRuns.MostRuns, names.Length);
        Assert.Contains(run.Run, names);
        Assert.DoesNotContain("00000000", names);
    }

    /// <summary>What a round said and did.</summary>
    /// <param name="Run">The name under which it is in the record, or none.</param>
    /// <param name="Ran">The classes that its test program reported results of.</param>
    private sealed record Told(bool Passed, string Said, string Run, string Logs, string[] Ran);

    private Task<Told> RunAsync(string[] classes, params string[] arguments) => RunAsync(classes, repository, Usual, Nothing, arguments);

    private Task<Told> RunAsync(string[] classes, string? at = null, RunSetup? setup = null, Deferral? deferral = null) =>
        RunAsync(classes, at ?? repository, setup ?? Usual, deferral ?? Nothing, []);

    /// <summary>The healthy classes are First and Second; a full round names no class, so the others are deferred.</summary>
    private async Task<Told> RunFullRoundAsync()
    {
        var listed = TestListing.Read(Project, (await Processes.RunAsync(TestRoundTests.StandInPath, ["-list"])).Output).Cases;
        var others = listed.Where(test => !Both.Contains(test.Class.Split('.')[1])).Select(test => test.FullMethod);
        return await RunAsync([], repository, Usual, new(Project, [.. others]), ["--full-round", await HeadAsync()]);
    }

    private async Task<Told> RunAsync(string[] classes, string at, RunSetup setup, Deferral deferral, string[] arguments)
    {
        using var output = new StringWriter();
        var logs = Path.Combine(folder.FullName, $"logs-{Interlocked.Increment(ref rounds)}");
        var options = RoundOptions.Parse(["--logs", logs, .. classes.SelectMany(name => new[] { "--class", name }), .. arguments, Path.Combine(at, Project)]);
        var passes = await PassRecord.OpenAsync(options, _ => Task.FromResult(setup), output);
        var result = await new Round(options, [program], deferral, TestRoundTests.Generous, output, passes).RunAsync();
        return new(result.Passed, output.ToString(), RunName().Match(output.ToString()).Groups[1].Value, logs, ClassesIn(logs));
    }

    private async Task<bool> AlreadyPassedAsync(RunSetup setup, params string[] arguments)
    {
        var options = RoundOptions.Parse(["--full-round", await HeadAsync(), "--passed", .. arguments, Path.Combine(repository, Project)]);
        var passes = await PassRecord.OpenAsync(options, _ => Task.FromResult(setup), TextWriter.Null);
        return await passes!.AlreadyPassedAsync();
    }

    /// <summary>A scoped run of First with the build before it.</summary>
    private async Task<(bool Passed, string Said)> BuildAndRunAsync(params string[] arguments)
    {
        using var output = new StringWriter();
        var options = RoundOptions.Parse(["--logs", Path.Combine(folder.FullName, "logs"), "--class", "First", .. arguments, Path.Combine(repository, Project)]);
        var result = await BuiltRound.RunAsync(options, _ => Task.FromResult(Usual), Nothing, TestRoundTests.Generous, output);
        return (result.Passed, output.ToString());
    }

    private Task DuringAsync(string script) => File.WriteAllTextAsync(During, script, TestContext.Current.CancellationToken);

    private async Task<string> AddWorktreeAsync()
    {
        var other = Path.Combine(folder.FullName, "other");
        await Processes.GitAsync(repository, "worktree", "add", "-q", "--detach", other);
        return other;
    }

    /// <summary>The classes that the test program reported, from the log of each of its processes in this round.</summary>
    private static string[] ClassesIn(string logs) =>
        [.. Directory.GetFiles(logs, $"?.{Project}.log").SelectMany(log => ReportedClass().Matches(File.ReadAllText(log))).Select(match => match.Groups[1].Value)
            .Distinct().Order(StringComparer.Ordinal)];

    private void Write(string path, string text)
    {
        var file = Path.Combine(repository, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    /// <summary>A project whose build does this step and names the test program as what it built.</summary>
    private void WriteProject(string step) => Write($"{Project}/{Project}.csproj",
        $"""<Project><PropertyGroup><TargetPath>{program}.dll</TargetPath></PropertyGroup><Target Name="Restore" /><Target Name="Build">{step}</Target></Project>""");

    private async Task CommitAsync()
    {
        await Processes.GitAsync(repository, "add", "-A");
        await Processes.GitAsync(repository, "commit", "-q", "--allow-empty", "-m", "change");
    }

    private async Task<string> HeadAsync() => (await Processes.GitAsync(repository, "rev-parse", "HEAD")).Trim();

    [GeneratedRegex(@"^recorded as run (\S+)$", RegexOptions.Multiline)]
    private static partial Regex RunName();

    [GeneratedRegex(@"StandIn\.(\w+)\.")]
    private static partial Regex ReportedClass();
}
