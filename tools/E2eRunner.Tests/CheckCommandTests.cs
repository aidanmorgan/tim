using System.Text.Json;
using Xunit;

namespace CuriousContraptions.E2eRunner.Tests;

/// <summary>The one code check (tools/lint/check.ts) with stand-in tools: what it says, and that it never calls a tree clean that a tool did
/// not check. CSharpStaticGateTests holds which commands it starts.</summary>
public sealed class CheckCommandTests : IDisposable
{
    private const int QuickTools = 10;
    private readonly CheckScene scene = new();

    [Fact]
    public async Task ACleanTreeGivesOneShortLineThatNamesWhatDidNotRunAndLeavesNoFile()
    {
        var (exitCode, report) = await scene.CheckAsync();
        Assert.Equal(0, exitCode);
        Assert.Equal("""{"ok":true,"notRun":"C# builds and gate tests: only a commit runs them; tsc-shipped, tsc-e2e, oxlint-typed: they need the builds, so only a commit and GitHub run them"}""", report.GetRawText());
        Assert.Empty(Directory.GetFileSystemEntries(scene.Temporary));
    }

    /// <summary>Each answer is what the real tool of today writes for such a fault.</summary>
    [Theory]
    [InlineData("no-suppressions.sh", "echo 'ui/Part.cs:12:// off'; exit 1", "suppressions", "no-suppressions", "ui/Part.cs:12")]
    [InlineData("ast-grep-tests", "echo 'FAIL no-goto  NM'; echo 'Error: test failed.' >&2; exit 4", "ast-grep-tests", "no-goto", "")]
    [InlineData("ast-grep", """echo '[{"ruleId":"no-goto","message":"No goto.","file":"ui/Part.cs","range":{"start":{"line":4,"column":1}}}]'; exit 1""", "ast-grep", "no-goto", "ui/Part.cs:5")]
    [InlineData("lint-canary.sh", "echo 'error: the canary passed' >&2; exit 1", "lint-canary", "lint-canary", "")]
    [InlineData("oxlint", CheckScene.OxlintFinding, "oxlint", "typescript(no-explicit-any)", "bad.ts:7")]
    [InlineData("oxlint", """echo '{"diagnostics":[{"message":"Unexpected token","severity":"error","filename":"ui/two words.ts","labels":[{"span":{"offset":6,"length":1,"line":1,"column":7}}]}],"number_of_files":1}'; exit 1""", "oxlint", "parse-error", "ui/two words.ts:1")]
    [InlineData("strict-types", "echo 'ui/two words.ts: no project holds this file.' >&2; echo 'Strict types: 3 projects, 1 findings.'; exit 1", "strict-types", "strict-types", "ui/two words.ts")]
    [InlineData("tsc", "echo \"tools/lint/check.ts(3,5): error TS2304: Cannot find name 'x'.\"; exit 2", "tsc", "TS2304", "tools/lint/check.ts:3")]
    [InlineData("strict-types", "echo 'loose.ts: no project holds this file.' >&2; echo 'Strict types: 3 projects, 1 findings.'; exit 1", "strict-types", "strict-types", "loose.ts")]
    [InlineData("maintainability", "echo 'long.ts:8: index 12.' >&2; echo 'Maintainability of 9 TypeScript files: 1 under the limit of 25.'; exit 1", "maintainability", "maintainability-index", "long.ts:8")]
    [InlineData("depcruise", """echo '{"summary":{"violations":[{"from":"a.ts","to":"b.ts","rule":{"name":"no-circular"}}],"totalCruised":2}}'""", "dependency-cruiser", "no-circular", "a.ts")]
    [InlineData("unused-code", """echo '{"issues":[{"file":"ui/two words.ts","files":[],"exports":[{"name":"left","line":3,"col":14,"pos":40}]}]}'; exit 1""", "knip", "exports", "ui/two words.ts:3")]
    [InlineData("unused-code", """echo '{"issues":[{"file":"package.json","devDependencies":[{"name":"left"}],"types":[]}]}'; exit 1""", "knip", "devDependencies", "package.json")]
    public async Task AFindingIsReportedWithItsToolRulePlaceAndRawOutputAndTheOtherToolsStillRun(string tool, string answer, string name, string rule, string at)
    {
        scene.Answer(tool, answer);
        var (exitCode, report) = await scene.CheckAsync();
        Assert.Equal(1, exitCode);
        Assert.False(report.GetProperty("ok").GetBoolean());
        var issue = Assert.Single(report.GetProperty("issues").EnumerateArray());
        Assert.Equal(name, issue.GetProperty("tool").GetString());
        var finding = Assert.Single(issue.GetProperty("findings").EnumerateArray());
        Assert.Equal((rule, at), (finding.GetProperty("rule").GetString(), finding.GetProperty("at").GetString()));
        Assert.NotEqual("", finding.GetProperty("message").GetString());
        AssertRawOutput(issue);
        Assert.Equal(QuickTools, scene.Started.Length);
    }

    /// <summary>The answers are what the real search writes. The two need different repairs.</summary>
    [Theory]
    [InlineData("part.ts:1: @beta ", "@beta hides an unused export")]
    [InlineData("part.ts:1:oxlint" + "-disable", "must not switch a lint rule off")]
    public async Task ATagAndASwitchedOffRuleAreReportedWithTheirOwnReason(string answer, string reason)
    {
        scene.Answer("no-suppressions.sh", $"echo '{answer}'; exit 1");
        var issue = Assert.Single((await scene.CheckAsync()).Report.GetProperty("issues").EnumerateArray());
        var finding = Assert.Single(issue.GetProperty("findings").EnumerateArray());
        Assert.Equal("part.ts:1", finding.GetProperty("at").GetString());
        Assert.Contains(reason, finding.GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TwoToolsWithFindingsAreBothReported()
    {
        scene.Answer("oxlint", CheckScene.OxlintFinding);
        scene.Answer("no-suppressions.sh", "echo 'part.ts:1:// off'; exit 1");
        var (exitCode, report) = await scene.CheckAsync();
        Assert.Equal(1, exitCode);
        Assert.Equal(["suppressions", "oxlint"], report.GetProperty("issues").EnumerateArray().Select(issue => issue.GetProperty("tool").GetString()));
    }

    /// <summary>The findings beyond the tenth are counted, and the raw file has them.</summary>
    [Fact]
    public async Task ManyFindingsAreCutToTenAndTheRestIsCounted()
    {
        scene.Answer("no-suppressions.sh", "for line in 1 2 3 4 5 6 7 8 9 10 11 12 13; do echo \"part.ts:$line:// off\"; done; exit 1");
        var issue = Assert.Single((await scene.CheckAsync()).Report.GetProperty("issues").EnumerateArray());
        Assert.Equal((10, 3), (issue.GetProperty("findings").GetArrayLength(), issue.GetProperty("more").GetInt32()));
        Assert.Contains("part.ts:13:", AssertRawOutput(issue), StringComparison.Ordinal);
    }

    /// <summary>A crash, output of another form, a count that does not agree and a run over no file: none of them may pass as clean.</summary>
    [Theory]
    [InlineData("oxlint", "echo 'Segmentation fault'; exit 0", "oxlint")]
    [InlineData("oxlint", """echo '{"diagnostics":[],"number_of_files":0}'""", "oxlint")]
    [InlineData("oxlint", """echo '{"number_of_files":4}'""", "oxlint")]
    [InlineData("ast-grep", "exit 0", "ast-grep")]
    [InlineData("ast-grep-tests", "echo 'no such folder' >&2; exit 2", "ast-grep-tests")]
    [InlineData("tsc", "kill -9 $$", "tsc")]
    [InlineData("strict-types", "exit 0", "strict-types")]
    [InlineData("maintainability", "echo 'long.ts:8: index 12.' >&2; echo 'Maintainability of 9 TypeScript files: 2 under the limit of 25.'; exit 1", "maintainability")]
    [InlineData("depcruise", """echo '{"summary":{"violations":[],"totalCruised":0}}'""", "dependency-cruiser")]
    [InlineData("unused-code", "echo 'Error: No TypeScript file was found.' >&2; exit 1", "knip")]
    [InlineData("unused-code", """echo '{"issues":[]}'; exit 2""", "knip")]
    public async Task AToolThatDidNotRunProperlyIsAFaultAndNeverClean(string tool, string answer, string name)
    {
        scene.Answer(tool, answer);
        AssertFault(await scene.CheckAsync(), name);
    }

    [Fact]
    public async Task AMissingToolIsAFaultAndTheOtherToolsStillRun()
    {
        File.Delete(Path.Combine(scene.Tree, "node_modules", ".bin", "depcruise"));
        AssertFault(await scene.CheckAsync(), "dependency-cruiser");
        Assert.Equal(QuickTools - 1, scene.Started.Length);
    }

    /// <summary>The caller cannot choose the tools.</summary>
    [Theory]
    [InlineData("--only=oxlint")]
    [InlineData("--skip-csharp")]
    [InlineData("oxlint")]
    [InlineData("--commit")]
    public async Task AnUnknownArgumentIsRefusedBeforeAnyToolStarts(string argument)
    {
        AssertFault(await scene.CheckAsync(argument), "check");
        Assert.Empty(scene.Started);
    }

    [Fact]
    public async Task ATemporaryFolderThatCannotBeUsedIsAFault()
    {
        Directory.Delete(scene.Temporary);
        AssertFault(await scene.CheckAsync(), "check");
        Assert.Empty(scene.Started);
    }

    /// <summary>The stand-in tool interrupts the check that started it and then waits for five minutes in a program of its own. The quick one
    /// also has a temporary file, as the real strict-types.ts has.</summary>
    [Theory]
    [InlineData("oxlint", "INT")]
    [InlineData("oxlint", "HUP")]
    [InlineData("dotnet", "TERM")]
    public async Task AnInterruptedCheckEndsItsToolsAndLeavesNoFile(string tool, string signal)
    {
        scene.Answer(tool, $"[ $name = dotnet ] || touch \"$TMPDIR/left\"; sleep 300 & echo $! > \"$STAND_IN/sleeper\"; kill -{signal} $PPID; wait");
        var result = await scene.CheckAsync("--commit", scene.Repository);
        AssertFault(result, "check");
        Assert.Contains($"SIG{signal}", result.Report.GetRawText(), StringComparison.Ordinal);
        Assert.Empty(Directory.GetFileSystemEntries(scene.Temporary));
        var sleeper = await scene.RunAsync(scene.Tree, "ps", "-o", "stat=", "-p", (await File.ReadAllTextAsync(Path.Combine(scene.Answers, "sleeper"), TestContext.Current.CancellationToken)).Trim());
        // Nothing, or Z for a process that has ended and is not cleared away yet.
        Assert.True(sleeper.Output.Trim() is "" or ['Z', ..], sleeper.Output);
    }

    /// <summary>Both runs check the same tree. Each waits inside tsc until the other is there, so they overlap. When the other one does not
    /// come, the wait ends without a finding, and the test fails.</summary>
    [Fact]
    public async Task TwoRunsAtOnceKeepTheirRawOutputApart()
    {
        string[] names = ["first", "second"];
        var folders = names.Select(name => Directory.CreateDirectory(Path.Combine(scene.Answers, name)).FullName).ToArray();
        for (var run = 0; run < names.Length; run++)
        {
            await File.WriteAllTextAsync(Path.Combine(folders[run], "tsc"), $"""
                touch "{folders[run]}/here"
                left=1200
                until [ -f "{folders[1 - run]}/here" ]; do left=$((left - 1)); [ $left -gt 0 ] || exit 1; sleep 0.05; done
                echo '{names[run]}.ts(1,1): error TS1: {names[run]}'
                exit 1
                """, TestContext.Current.CancellationToken);
        }
        var reports = await Task.WhenAll(folders.Select(folder => scene.CheckAsync(folder, [])));
        for (var run = 0; run < names.Length; run++)
        {
            var issue = Assert.Single(reports[run].Report.GetProperty("issues").EnumerateArray());
            var raw = AssertRawOutput(issue);
            Assert.Contains($"{names[run]}.ts", raw, StringComparison.Ordinal);
            Assert.DoesNotContain($"{names[1 - run]}.ts", raw, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("oxlint", CheckScene.OxlintFinding, 1)]
    [InlineData("oxlint", "exit 1", 2)]
    public async Task ACommitWithAQuickFindingOrFaultReportsEverythingAfterTheQuickToolsAsNotRun(string tool, string answer, int expected)
    {
        scene.Answer(tool, answer);
        var (exitCode, report) = await scene.CheckAsync("--commit", scene.Repository);
        Assert.Equal(expected, exitCode);
        Assert.Equal("C# builds and gate tests, tsc-shipped, tsc-e2e, oxlint-typed: the tools before them did not pass", report.GetProperty("notRun").GetString());
        Assert.DoesNotContain(scene.Started, start => start.Contains("|dotnet ", StringComparison.Ordinal));
        Assert.Equal(QuickTools, scene.Started.Length);
    }

    [Fact]
    public async Task ACleanCommitRunsEverythingAndLeavesNoBinaryLog()
    {
        var (exitCode, report) = await scene.CheckAsync("--commit", scene.Repository);
        Assert.Equal((0, """{"ok":true}"""), (exitCode, report.GetRawText()));
        Assert.Empty(Directory.GetFileSystemEntries(scene.Temporary));
    }

    /// <summary>The first case is the second build of the solution: MSBuild gives the full path, and says each error twice.</summary>
    [Theory]
    [InlineData("dotnet", """case "$*" in *playtest.binlog) for i in 1 2; do echo "  $(dirname "$2")/ui/Part.cs(9,3): error CA1822: Mark it static. [$2]"; done; exit 1 ;; esac""", "csharp-playtest", "CA1822", "ui/Part.cs:9", "csharp-web-restore")]
    [InlineData("staged-tests", "printf 'Not staged:\\n  ui/New.cs\\nEnd of the list.\\n' >&2; exit 1", "staged-tests", "staged-source", "ui/New.cs", "csharp-gate-tests")]
    [InlineData("staged-tests", """printf 'Anvil snapshot 0.ts: tests/Part.cs\n"title": "Test skipping is forbidden",\n "message": "Found at line 4",\n "file": "0.ts",\n "line": 4,\n'; exit 1""", "staged-tests", "TEST-001", "tests/Part.cs:4", "csharp-gate-tests")]
    [InlineData("gate-tests", "printf '  Failed Gate.NoCatchAll(file: \"a\") [2 ms]\\n  Error Message:\\n   ui/Part.cs: a catch-all\\n  Stack Trace:\\n     at Gate\\n'; exit 1", "csharp-gate-tests", "Gate.NoCatchAll(file: \"a\")", "", "tsc-shipped")]
    [InlineData("typed-lint", CheckScene.OxlintFinding, "oxlint-typed", "typescript(no-explicit-any)", "bad.ts:7", null)]
    public async Task ACSharpFindingIsReportedOnceAndTheStepsAfterItAreNamedAsNotRun(string tool, string answer, string name, string rule, string at, string? next)
    {
        scene.Answer(tool, answer);
        var (exitCode, report) = await scene.CheckAsync("--commit", scene.Repository);
        Assert.Equal(1, exitCode);
        var issue = Assert.Single(report.GetProperty("issues").EnumerateArray());
        var finding = Assert.Single(issue.GetProperty("findings").EnumerateArray());
        Assert.Equal((name, rule, at), (issue.GetProperty("tool").GetString(), finding.GetProperty("rule").GetString(), finding.GetProperty("at").GetString()));
        AssertRawOutput(issue);
        Assert.Equal(next, report.TryGetProperty("notRun", out var left) ? left.GetString()?.Split(',', ':')[0] : null);
    }

    /// <summary>GitHub's run after its builds. It says that the rest is not run, so that nobody takes it for the whole check.</summary>
    [Fact]
    public async Task TheRunOnBuiltSourcesStartsOnlyTheTypedStepsAndNamesTheRestAsNotRun()
    {
        var (exitCode, report) = await scene.CheckAsync("--built");
        Assert.Equal((0, """{"ok":true,"notRun":"quick tools, C# builds and gate tests: --built leaves them out"}"""), (exitCode, report.GetRawText()));
        Assert.Equal(["snapshot||tsc -p tsconfig.shipped.json --pretty false", "snapshot||tsc -p tools/e2e --pretty false",
            "snapshot||oxlint --type-aware -c .oxlintrc.typed.json -f json"], scene.Started);
        Assert.Empty(Directory.GetFileSystemEntries(scene.Temporary));
    }

    /// <summary>The first two answers are errors of the compiler, which end the stage before the steps after them.</summary>
    [Theory]
    [InlineData("shipped-types", "echo \"ui/page.ts(3,5): error TS2322: Type 'undefined' is not assignable to type 'string'.\"; exit 2", "tsc-shipped", "TS2322", "ui/page.ts:3", 1)]
    [InlineData("browser-types", "echo \"tools/e2e/playtest.ts(8,2): error TS2339: Property 'gone' does not exist on type 'Page'.\"; exit 2", "tsc-e2e", "TS2339", "tools/e2e/playtest.ts:8", 2)]
    [InlineData("typed-lint", CheckScene.OxlintFinding, "oxlint-typed", "typescript(no-explicit-any)", "bad.ts:7", 3)]
    public async Task AFindingInTheBuiltSourcesIsReported(string tool, string answer, string name, string rule, string at, int started)
    {
        scene.Answer(tool, answer);
        var (exitCode, report) = await scene.CheckAsync("--built");
        Assert.Equal(1, exitCode);
        var issue = Assert.Single(report.GetProperty("issues").EnumerateArray());
        var finding = Assert.Single(issue.GetProperty("findings").EnumerateArray());
        Assert.Equal((name, rule, at), (issue.GetProperty("tool").GetString(), finding.GetProperty("rule").GetString(), finding.GetProperty("at").GetString()));
        AssertRawOutput(issue);
        Assert.Equal(started, scene.Started.Length);
    }

    /// <summary>Without the TypeScript that the builds write, half of the types are unknown. That is no finding in the code, and never a pass.
    /// The last case is oxlint without its typed part.</summary>
    [Theory]
    [InlineData("shipped-types", "echo \"ui/page.ts(4,1): error TS2307: Cannot find module '../../tools/e2e/.wire/curious-contraptions/wire.js' or its corresponding type declarations.\"; exit 2", "tsc-shipped")]
    [InlineData("shipped-types", "echo \"ui/page.ts(4,1): error TS2307: Cannot find module '../../tools/e2e/.enums/mirrored.js' or its corresponding type declarations.\"; exit 2", "tsc-shipped")]
    [InlineData("browser-types", "echo \"tools/e2e/capacity.ts(4,1): error TS2307: Cannot find module './.wire/curious-contraptions/wire.ts' or its corresponding type declarations.\"; exit 2", "tsc-e2e")]
    [InlineData("typed-lint", "echo 'Failed to find tsgolint executable' >&2; exit 1", "oxlint-typed")]
    public async Task ATypedStepThatCannotReadTheTypesIsAFault(string tool, string answer, string name)
    {
        scene.Answer(tool, answer);
        AssertFault(await scene.CheckAsync("--built"), name);
    }

    [Fact]
    public async Task ACommitCannotBeReducedToTheTypedSteps()
    {
        AssertFault(await scene.CheckAsync("--commit", scene.Repository, "--built"), "check");
        Assert.Empty(scene.Started);
    }

    /// <summary>TreatNoTestsAsError ends an empty test run with a failure that names no test.</summary>
    [Fact]
    public async Task AnEmptyRunOfTheGateTestsIsAFault()
    {
        scene.Answer("gate-tests", "echo 'No test matches the given testcase filter.'; exit 1");
        AssertFault(await scene.CheckAsync("--commit", scene.Repository), "csharp-gate-tests");
    }

    public void Dispose() => scene.Dispose();

    private static void AssertFault((int ExitCode, JsonElement Report) result, string tool)
    {
        Assert.Equal(2, result.ExitCode);
        Assert.False(result.Report.GetProperty("ok").GetBoolean());
        var fault = Assert.Single(result.Report.GetProperty("faults").EnumerateArray());
        Assert.Equal(tool, fault.GetProperty("tool").GetString());
        Assert.NotEqual("", fault.GetProperty("reason").GetString());
    }

    /// <summary>The raw file has an absolute path and holds JSON.</summary>
    private static string AssertRawOutput(JsonElement issue)
    {
        var path = issue.GetProperty("raw").GetString()!;
        Assert.True(Path.IsPathRooted(path), path);
        var raw = File.ReadAllText(path);
        using var content = JsonDocument.Parse(raw);
        return raw;
    }
}
