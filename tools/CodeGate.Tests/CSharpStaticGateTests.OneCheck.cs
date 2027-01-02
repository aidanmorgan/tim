using System.Diagnostics;
using System.IO.Enumeration;
using System.Text.RegularExpressions;

namespace CuriousContraptions.Tests;

/// <summary>Every code check runs through one command, tools/lint/check.ts. A tool that leaves it, or a caller that no longer calls it, fails
/// here at the next commit.</summary>
public sealed partial class CSharpStaticGateTests
{
    // In any order, because they run at once.
    private static readonly string[] QuickTools =
    [
        "ast-grep scan --json=compact --globs !**/node_modules/**",
        "ast-grep test --skip-snapshot-tests",
        "depcruise --config tools/lint/dependency-cruiser.json -T json .",
        "lint-canary.sh ",
        "no-suppressions.sh ",
        "node tools/lint/maintainability.ts",
        "node tools/lint/strict-types.ts",
        "node tools/lint/unused-code.ts tools/lint/no-suppressions.sh ast-grep tools/lint/lint-canary.sh oxlint tsc node depcruise jscpd tsgolint",
        // Without -c, a settings file in a subfolder takes over there.
        "oxlint -c .oxlintrc.json -f json",
        "tsc -p tools/lint --pretty false",
    ];

    // The gate's protections, each closing a bypass a review proved: a sequential restore, no response files, from-scratch builds of every
    // configuration including the web host's sources and the file-based apps, each with its binary log, the staged-test check on the
    // repository's own index, and this class reading those logs (failing if it matches no test).
    private static readonly string[] CSharpSteps =
    [
        "restore SNAPSHOT/CuriousContraptions.slnx -nologo -v q --disable-parallel -noAutoResponse",
        // Defect: without the property the build also starts Godot's import, which has crashed a sound commit's check. No test here needs its files.
        "build SNAPSHOT/CuriousContraptions.slnx -p:TwoDogAutoImport=false -nologo -v q --no-restore --no-incremental -noAutoResponse -bl:LOGS/solution.binlog",
        "build SNAPSHOT/CuriousContraptions.Playtest.slnf --no-dependencies -p:PlaytestDiagnostics=true -nologo -v q --no-restore --no-incremental -noAutoResponse -bl:LOGS/playtest.binlog",
        "restore SNAPSHOT/CuriousContraptions.web/CuriousContraptions.web.csproj -nologo -v q --disable-parallel -noAutoResponse",
        "build SNAPSHOT/CuriousContraptions.web/CuriousContraptions.web.csproj -p:WasmBuildOnlyAfterPublish=true -p:TwoDogAutoImport=false -p:TwoDogExportPack=false -nologo -v q --no-restore --no-incremental -noAutoResponse -bl:LOGS/web.binlog",
        "build SNAPSHOT/tools/anvil/CheckStagedTests.cs -nologo -v q -bl:LOGS/check-staged-tests.binlog",
        "build SNAPSHOT/tools/anvil/VerifyPolicy.cs -nologo -v q -bl:LOGS/verify-policy.binlog",
        "run --file SNAPSHOT/tools/anvil/CheckStagedTests.cs",
    ];

    // Defect: `dotnet test` puts a host of its own around the program, and that host aborted after every test had passed.
    private const string GateTestStep = "SNAPSHOT/tools/CodeGate.Tests/bin/Debug/net10.0/CodeGate.Tests.dll -reporter json -noColor -class CuriousContraptions.Tests.CSharpStaticGateTests -class CuriousContraptions.Tests.WorkshopUiFailureTests";

    // After the builds, because these read TypeScript that the builds write.
    private static readonly string[] TypedSteps =
    [
        "tsc -p tsconfig.shipped.json --pretty false",
        "tsc -p tools/e2e --pretty false",
        "oxlint --type-aware -c .oxlintrc.typed.json -f json",
    ];

    /// <summary>What the programs receive, from stand-ins that write down their folder, their CSHARP_STATIC_GATE_BINLOGS and
    /// CSHARP_STATIC_GATE_REPOSITORY, and their arguments.</summary>
    [Fact]
    public async Task TheCodeCheckOfACommitStartsEveryToolAndEveryStepOfTheCSharpGate()
    {
        var directory = Directory.CreateTempSubdirectory("one-check-");
        try
        {
            var snapshot = directory.CreateSubdirectory("snapshot").FullName;
            var repository = directory.CreateSubdirectory("repository").FullName;
            var commands = directory.CreateSubdirectory("commands").FullName;
            var programs = Directory.CreateDirectory(Path.Combine(snapshot, "node_modules", ".bin")).FullName;
            var scripts = Directory.CreateDirectory(Path.Combine(snapshot, "tools", "lint")).FullName;
            foreach (var link in new[]
            {
                Path.Combine(commands, "dotnet"), Path.Combine(scripts, "no-suppressions.sh"), Path.Combine(scripts, "lint-canary.sh"), Path.Combine(programs, "node"),
                Path.Combine(programs, "ast-grep"), Path.Combine(programs, "oxlint"), Path.Combine(programs, "tsc"), Path.Combine(programs, "depcruise"),
            }) File.CreateSymbolicLink(link, Path.Combine(Root, "tools/E2eRunner.Tests/Fixtures/check-tool.sh"));

            // This class runs in the hook of a commit. With the hook's GIT_DIR the next line would change the real repository, and the check
            // after it would wait for the lock of the commit that it is a part of.
            Assert.Empty(OutsideGitHooks.Inherited());
            Assert.Equal(0, (await FinishedProcess.RunAsync(new ProcessStartInfo("git", ["init", "-q", repository]))).ExitCode);
            var start = new ProcessStartInfo("node", [Path.Combine(Root, "tools/lint/check.ts"), "--commit", repository, "--for", $"{Environment.ProcessId}"]) { WorkingDirectory = snapshot };
            start.Environment["PATH"] = $"{commands}:{Environment.GetEnvironmentVariable("PATH")}";
            start.Environment["STAND_IN"] = directory.FullName;
            start.Environment.Remove("CSHARP_STATIC_GATE_BINLOGS");
            start.Environment.Remove("CSHARP_STATIC_GATE_REPOSITORY");
            var check = await FinishedProcess.RunAsync(start);
            Assert.True(check.ExitCode == 0, check.Errors);
            Assert.Equal("""{"ok":true}""", check.Output.Trim());

            var started = await File.ReadAllLinesAsync(Path.Combine(directory.FullName, "started"), TestContext.Current.CancellationToken);
            Assert.Equal(QuickTools.Select(tool => $"snapshot||{tool}"), started.Take(QuickTools.Length).Order(StringComparer.Ordinal));
            Assert.Equal([.. CSharpSteps.Select(step => $"repository||dotnet {step}"), $"repository|LOGS {repository}|dotnet {GateTestStep}", ..TypedSteps.Select(step => $"snapshot||{step}")],
                started.Skip(QuickTools.Length).Select(step => LogFolder().Replace(SnapshotFolder().Replace(step, "SNAPSHOT"), "LOGS")));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Whole lines, so a comment or a longer command with a way out does not count.</summary>
    [Theory]
    [InlineData("package.json", "\"lint:check\": \"node tools/lint/check.ts\"")]
    [InlineData(".githooks/pre-commit", "(cd \"$snapshot\" && node tools/lint/check.ts --commit \"$repository\" --for \"$1\")")]
    [InlineData(".githooks/pre-commit", "anvil hook pre-commit")]
    [InlineData(".githooks/pre-merge-commit", "node tools/lint/check.ts")]
    [InlineData(".githooks/pre-push", "(cd \"$snapshot\" && npm ci --ignore-scripts --no-audit --no-fund --loglevel=error >&2 && node tools/lint/check.ts) < /dev/null")]
    [InlineData(".claude/skills/full-round/full-round.sh", "npm run lint:check &&")]
    [InlineData(".github/workflows/pages.yml", "run: npm ci --ignore-scripts --no-audit --no-fund && npm run lint:check")]
    [InlineData(".github/workflows/pages.yml", "run: node tools/lint/check.ts --built")]
    [InlineData(".claude/settings.json", "\"command\": \"sh \\\"$CLAUDE_PROJECT_DIR/.claude/hooks/no-hook-bypass.sh\\\"\",")]
    public void EveryCallerStillRunsTheOneCheck(string file, string line) =>
        Assert.Single(Read(file).Split('\n'), candidate => candidate.Trim() == line);

    /// <summary>Defect: these builds want only the compiler, but without TwoDogAutoImport=false they also run Godot's importer, and without
    /// TwoDogExportPack=false its exporter. Either can crash, and then fails a sound full round or coupling gate. The commit check's own
    /// builds are in <see cref="CSharpSteps"/>. The solution build of the round imports on purpose: the tests of CuriousContraptions.tests
    /// start the Workshop, which loads imported icons.</summary>
    [Theory]
    [InlineData("tools/anvil/VerifyPolicy.cs", "yield return new(\"playtest\", [\"build\", \"CuriousContraptions.slnx\", \"-noAutoResponse\", \"-p:TwoDogAutoImport=false\", \"-p:PlaytestDiagnostics=true\",")]
    [InlineData("tools/anvil/VerifyPolicy.cs", "yield return new(\"solution\", [\"build\", \"CuriousContraptions.slnx\", \"-noAutoResponse\", \"-p:TwoDogAutoImport=false\", .. Isolated(work, \"solution\")]);")]
    [InlineData(".claude/skills/full-round/full-round.sh", "dotnet build CuriousContraptions.web/CuriousContraptions.web.csproj -c Debug --nologo --no-restore --no-incremental -p:WasmBuildOnlyAfterPublish=true -p:TwoDogAutoImport=false -p:TwoDogExportPack=false -noAutoResponse \"-bl:$logs/web.binlog\" &&")]
    [InlineData("tools/anvil/VerifyPolicy.cs", "\"-p:WasmBuildOnlyAfterPublish=true\", \"-p:TwoDogAutoImport=false\", \"-p:TwoDogExportPack=false\", .. Isolated(work, \"web\")]);")]
    public void TheBuildsThatWantOnlyTheCompilerRunNoGodot(string file, string line) =>
        Assert.Single(Read(file).Split('\n'), candidate => candidate.Trim() == line);

    /// <summary>GitHub checks the code before it spends a build on it, and before anything is published. The typed steps need the builds.</summary>
    [Fact]
    public void GitHubRunsTheOneCheckBeforeItBuildsAndPublishes()
    {
        var workflow = Read(".github/workflows/pages.yml");
        var check = workflow.IndexOf("npm run lint:check", StringComparison.Ordinal);
        Assert.InRange(check, 0, workflow.IndexOf("- name: C# static gate", StringComparison.Ordinal));
        Assert.InRange(workflow.IndexOf("check.ts --built", StringComparison.Ordinal),
            workflow.IndexOf("- name: C# static gate", StringComparison.Ordinal), workflow.IndexOf("dotnet publish", StringComparison.Ordinal));
        // Only the audit, which reports after the page is uploaded, may fail without stopping the run.
        Assert.DoesNotContain("continue-on-error", workflow[..workflow.IndexOf("- name: Look for known faults", StringComparison.Ordinal)], StringComparison.Ordinal);
        Assert.DoesNotContain("continue-on-error", workflow[workflow.IndexOf("\n  deploy:\n", StringComparison.Ordinal)..], StringComparison.Ordinal);
    }

    /// <summary>Defect: Godot exports every .json file as a resource, so a new settings file in the repository's own folder is packed with the
    /// game, and GitHub refuses the finished bundle. Correct: every preset leaves each of them out. Godot never packs a name that starts with a dot.</summary>
    [Fact]
    public void NoExportPacksTheSettingsFilesOfTheRepository()
    {
        var settings = Directory.GetFiles(Root, "*.json").Select(path => Path.GetFileName(path)).Where(file => file[0] != '.').ToArray();
        Assert.Contains("tsconfig.json", settings);
        var excludes = ExcludeFilter().Matches(Read("export_presets.cfg")).Select(match => match.Groups[1].Value).ToArray();
        Assert.NotEmpty(excludes);
        Assert.All(excludes, filter => Assert.Equal([], settings.Where(file =>
            !filter.Split(',').Any(pattern => FileSystemName.MatchesSimpleExpression(pattern, file)))));
    }

    [GeneratedRegex("^exclude_filter=\"([^\"]*)\"", RegexOptions.Multiline)]
    private static partial Regex ExcludeFilter();

    [GeneratedRegex("[^ :=]*/snapshot\\b")]
    private static partial Regex SnapshotFolder();

    [GeneratedRegex(@"[^ :=|]*/binlogs-\w+")]
    private static partial Regex LogFolder();
}
