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
    [InlineData("--commit=.")]
    [InlineData("--for=1")]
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
        var result = await scene.CheckCommitAsync();
        AssertFault(result, "check");
        Assert.Contains($"SIG{signal}", result.Report.GetRawText(), StringComparison.Ordinal);
        Assert.Empty(Directory.GetFileSystemEntries(scene.Temporary));
        await scene.AssertEndedAsync("sleeper");
    }

    /// <summary>The first C# step leaves a stand-in compiler server running, which is in no process group of the steps after it. The second
    /// step passes, fails, or interrupts the check.</summary>
    [Theory]
    [InlineData("", 0)]
    [InlineData("exit 1", 2)]
    [InlineData("kill -TERM $PPID; sleep 300", 2)]
    public async Task TheCompilerServerOfACheckEndsWithIt(string second, int expected)
    {
        scene.Answer("dotnet", $$"""
            if [ -f "$STAND_IN/server" ]; then {{(second.Length == 0 ? ":" : second)}}
            else
                touch "$STAND_IN/$SharedCompilationId" "/tmp/$SharedCompilationId"
                tail -f "$STAND_IN/$SharedCompilationId" &
                echo "/tmp/$SharedCompilationId" > "$STAND_IN/socket"
                echo $! > "$STAND_IN/server"
            fi
            """);
        var (exitCode, report) = await scene.CheckCommitAsync();
        Assert.True(exitCode == expected, report.GetRawText());
        await scene.AssertEndedAsync("server");
        Assert.False(File.Exists((await File.ReadAllTextAsync(Path.Combine(scene.Answers, "socket"), TestContext.Current.CancellationToken)).Trim()));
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
        var (exitCode, report) = await scene.CheckCommitAsync();
        Assert.Equal(expected, exitCode);
        Assert.Equal("C# builds and gate tests, tsc-shipped, tsc-e2e, oxlint-typed: the tools before them did not pass", report.GetProperty("notRun").GetString());
        Assert.DoesNotContain(scene.Started, start => start.Contains("|dotnet ", StringComparison.Ordinal));
        Assert.Equal(QuickTools, scene.Started.Length);
    }

    [Fact]
    public async Task ACleanCommitRunsEverythingAndLeavesNoBinaryLog()
    {
        var (exitCode, report) = await scene.CheckCommitAsync();
        Assert.Equal((0, """{"ok":true}"""), (exitCode, report.GetRawText()));
        Assert.Empty(Directory.GetFileSystemEntries(scene.Temporary));
    }

    /// <summary>An MSBuild process that outlives its build keeps its memory for hours, and no later check uses it. The usual compiler server
    /// is shared by all worktrees, so a broken one would spoil every check: each check names a server of its own.</summary>
    [Fact]
    public async Task NoCSharpStepSharesItsBuildProcessesWithAnotherCheck()
    {
        const string own = """
            echo "$SharedCompilationId" >> "$STAND_IN/servers"
            [ "${MSBUILDDISABLENODEREUSE:-} ${UseSharedCompilation:-}" = "1 true" ] || { echo "error X1: $* shares its processes"; exit 1; }
            echo "$clean"
            """;
        foreach (var tool in new[] { "dotnet", "staged-tests", "gate-tests" }) scene.Answer(tool, own);
        for (var run = 0; run < 2; run++)
        {
            var (exitCode, report) = await scene.CheckCommitAsync();
            Assert.Equal((0, """{"ok":true}"""), (exitCode, report.GetRawText()));
        }
        var servers = (await File.ReadAllLinesAsync(Path.Combine(scene.Answers, "servers"), TestContext.Current.CancellationToken)).Distinct().ToArray();
        Assert.Equal(2, servers.Length);
        Assert.DoesNotContain("", servers);
    }

    /// <summary>The build of 1 January 2027: a program that it had just compiled could not start, and every type that the program should have
    /// written was missing. MSBuild's output has only the exit code; the reason is in its binary log, which is a gzip file.</summary>
    [Theory]
    [InlineData("TypeLoadException: Could not load type 'Program' from assembly 'Maker' because the format is invalid.", 2)]
    [InlineData("InvalidOperationException: The package has no name.", 1)]
    public async Task AProgramThatTheCompilerBrokeIsAFaultAndNoListOfMissingTypes(string reason, int expected)
    {
        scene.Answer("dotnet", $$"""
            case "$*" in *solution.binlog)
                for argument; do :; done
                echo "Unhandled exception. System.{{reason}}" | gzip > "${argument#-bl:}"
                echo "ui/Part.cs(9,3): error CS0246: The type 'Made' could not be found [$2]"
                echo "ui/Maker.csproj(33,5): error MSB3073: The command \"Maker.dll\" exited with code 134. [$2]"
                exit 1 ;;
            esac
            """);
        var (exitCode, report) = await scene.CheckCommitAsync();
        Assert.Equal(expected, exitCode);
        Assert.Equal(expected == 2, report.GetRawText().Contains("The compiler wrote a broken program", StringComparison.Ordinal));
        Assert.Equal(expected == 1, report.TryGetProperty("issues", out _));
        Assert.Single(Directory.GetFiles(scene.Temporary, "solution.binlog", SearchOption.AllDirectories));
    }

    /// <summary>The program of the gate tests breaks down after its last test has passed and its result is written. On macOS .NET ends such a
    /// program with the signal ABRT, as on 2 January 2027. The report names the exception, which comes after much other text, and the raw file
    /// has both outputs whole.</summary>
    [Theory]
    [InlineData("kill -ABRT $$", "It was ended by SIGABRT. Unhandled exception. System.IO.IOException: late")]
    [InlineData("exit 3", "It failed without a finding. Exit code 3. Unhandled exception. System.IO.IOException: late")]
    public async Task ATestProgramThatBreaksDownAfterItsLastTestIsAFaultThatNamesTheExceptionAndKeepsTheWholeOutput(string end, string reason)
    {
        scene.Answer("gate-tests", $$"""
            echo "$clean"
            { echo 'first words'; head -c 20000 /dev/zero | tr '\0' x; echo; echo 'Unhandled exception. System.IO.IOException: late'; } >&2
            {{end}}
            """);
        var (exitCode, report) = await scene.CheckCommitAsync();
        Assert.Equal(2, exitCode);
        var fault = Assert.Single(report.GetProperty("faults").EnumerateArray());
        Assert.Contains(reason, fault.GetProperty("reason").GetString(), StringComparison.Ordinal);
        using var raw = JsonDocument.Parse(AssertRawOutput(fault));
        Assert.Equal($"first words\n{new string('x', 20000)}\nUnhandled exception. System.IO.IOException: late\n", raw.RootElement.GetProperty("stderr").GetString());
        Assert.Contains("\"TestsTotal\":2}", raw.RootElement.GetProperty("stdout").GetString(), StringComparison.Ordinal);
    }

    /// <summary>The exit code alone does not say that the gate tests ran: xUnit ends with 0 when it finds no test, when a test is skipped or
    /// not run, and when exactly 256 fail. Each answer is a clean report with one thing changed.</summary>
    [Theory]
    [InlineData("", "It did not finish its tests.")]
    [InlineData("""echo "$clean" | sed '$d'""", "It did not finish its tests.")]
    [InlineData("""echo "$clean" | sed -e '/test-passed/d' -e 's/"TestsTotal":2/"TestsTotal":0/'""", "It ran no test.")]
    [InlineData("""echo "$clean" | sed '/WorkshopUiFailureTests/d'""", "It ran no test of CuriousContraptions.Tests.WorkshopUiFailureTests.")]
    [InlineData("""echo "$clean" | sed 's/"TestsSkipped":0/"TestsSkipped":1/'""", "It skipped 1 of its tests, and did not run 0.")]
    [InlineData("""echo "$clean" | sed 's/"TestsNotRun":0/"TestsNotRun":1/'""", "It skipped 0 of its tests, and did not run 1.")]
    [InlineData("""echo "$clean" | sed 's/"TestsTotal":2/"TestsTotal":3/'""", "It counted 3 tests with 0 failed, and reported 2 with 0 failed.")]
    [InlineData("""echo "$clean" | sed 's/"TestsFailed":0/"TestsFailed":1/'""", "It counted 2 tests with 1 failed, and reported 2 with 0 failed.")]
    public async Task ARunOfTheGateTestsWithoutACompleteResultIsAFaultAlthoughItEndsWithZero(string answer, string reason)
    {
        scene.Answer("gate-tests", answer);
        var (exitCode, report) = await scene.CheckCommitAsync();
        Assert.Equal(2, exitCode);
        var fault = Assert.Single(report.GetProperty("faults").EnumerateArray());
        Assert.Equal("csharp-gate-tests", fault.GetProperty("tool").GetString());
        Assert.Contains(reason, fault.GetProperty("reason").GetString(), StringComparison.Ordinal);
    }

    /// <summary>The first case is the PLAYTEST build: MSBuild gives the full path, and says each error twice. A failed gate test refuses the
    /// commit whatever the exit code says.</summary>
    [Theory]
    [InlineData("dotnet", """case "$*" in *playtest.binlog) for i in 1 2; do echo "  $(dirname "$2")/ui/Part.cs(9,3): error CA1822: Mark it static. [$2]"; done; exit 1 ;; esac""", "csharp-playtest", "CA1822", "ui/Part.cs:9", "csharp-web-restore")]
    [InlineData("staged-tests", "printf 'Not staged:\\n  ui/New.cs\\nEnd of the list.\\n' >&2; exit 1", "staged-tests", "staged-source", "ui/New.cs", "csharp-gate-tests")]
    [InlineData("staged-tests", """printf 'Anvil snapshot 0.ts: tests/Part.cs\n"title": "Test skipping is forbidden",\n "message": "Found at line 4",\n "file": "0.ts",\n "line": 4,\n'; exit 1""", "staged-tests", "TEST-001", "tests/Part.cs:4", "csharp-gate-tests")]
    [InlineData("gate-tests", CheckScene.FailedGateTest + "exit 1", "csharp-gate-tests", "Gate.Second", "", "tsc-shipped")]
    [InlineData("gate-tests", CheckScene.FailedGateTest + "exit 0", "csharp-gate-tests", "Gate.Second", "", "tsc-shipped")]
    [InlineData("gate-tests", """echo "$clean"; echo '{"$type":"test-class-cleanup-failure","Messages":["late"]}'; exit 1""", "csharp-gate-tests", "test-class-cleanup-failure", "", "tsc-shipped")]
    [InlineData("gate-tests", """echo "$clean"; echo '{"$type":"error","Messages":["late"]}'""", "csharp-gate-tests", "error", "", "tsc-shipped")]
    [InlineData("typed-lint", CheckScene.OxlintFinding, "oxlint-typed", "typescript(no-explicit-any)", "bad.ts:7", null)]
    public async Task ACSharpFindingIsReportedOnceAndTheStepsAfterItAreNamedAsNotRun(string tool, string answer, string name, string rule, string at, string? next)
    {
        scene.Answer(tool, answer);
        var (exitCode, report) = await scene.CheckCommitAsync();
        Assert.Equal(1, exitCode);
        var issue = Assert.Single(report.GetProperty("issues").EnumerateArray());
        var finding = Assert.Single(issue.GetProperty("findings").EnumerateArray());
        Assert.Equal((name, rule, at), (issue.GetProperty("tool").GetString(), finding.GetProperty("rule").GetString(), finding.GetProperty("at").GetString()));
        AssertRawOutput(issue);
        Assert.Equal(next, report.TryGetProperty("notRun", out var left) ? left.GetString()?.Split(',', ':')[0] : null);
    }

    /// <summary>A gate test lists everything it refuses in one message. As one finding, all but the first would be cut off.</summary>
    [Fact]
    public async Task EachViolationOfAGateTestIsAFindingWithItsPlaceAndItsWholeReason()
    {
        scene.Answer("gate-tests", """
            cat <<'END'
            {"$type":"test-class-starting","TestClassName":"CuriousContraptions.Tests.CSharpStaticGateTests"}
            {"$type":"test-class-starting","TestClassName":"CuriousContraptions.Tests.WorkshopUiFailureTests"}
            {"$type":"test-starting","TestUniqueID":"1","TestDisplayName":"Gate.EveryMemberMeetsTheLimits"}
            {"$type":"test-failed","TestUniqueID":"1","Messages":["3 C# static gate violation(s):\nengine/gpu/WorkshopDeclaredPresentation.cs:373 WorkshopDeclaredPresentation.Query: cyclomatic complexity 22, limit 20, not listed. Simplify it; the list takes no new entries.\nui/Part.cs: compiled by no project (add it to one, or delete it)\nThe list with every entry that may go or be lowered: /logs/complexity-list.json"],"StackTraces":["   at Gate"]}
            {"$type":"test-assembly-finished","TestsFailed":1,"TestsNotRun":0,"TestsSkipped":0,"TestsTotal":1}
            END
            exit 1
            """);
        var (_, report) = await scene.CheckCommitAsync();
        var findings = Assert.Single(report.GetProperty("issues").EnumerateArray()).GetProperty("findings").EnumerateArray()
            .Select(finding => (finding.GetProperty("rule").GetString(), finding.GetProperty("at").GetString(), finding.GetProperty("message").GetString()));
        Assert.Equal(
        [
            ("Gate.EveryMemberMeetsTheLimits", "engine/gpu/WorkshopDeclaredPresentation.cs:373",
                "WorkshopDeclaredPresentation.Query: cyclomatic complexity 22, limit 20, not listed. Simplify it; the list takes no new entries."),
            ("Gate.EveryMemberMeetsTheLimits", "ui/Part.cs", "compiled by no project (add it to one, or delete it)"),
            ("Gate.EveryMemberMeetsTheLimits", "", "The list with every entry that may go or be lowered: /logs/complexity-list.json"),
        ], findings);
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
        AssertFault(await scene.CheckCommitAsync("--built"), "check");
        Assert.Empty(scene.Started);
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
        var path = issue.GetProperty("raw").GetString();
        Assert.True(Path.IsPathRooted(path), path);
        var raw = File.ReadAllText(path);
        using var content = JsonDocument.Parse(raw);
        return raw;
    }
}
