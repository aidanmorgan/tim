using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using CuriousContraptions.TestRound;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;
using Xunit.Sdk;
using ErrorMessage = Xunit.v3.ErrorMessage;

namespace CuriousContraptions.E2eRunner.Tests;

/// <summary>A round passes only when every test ran once and passed. The rounds here run tools/TestRound.StandIn, a small program that
/// answers like a built test program: its classes First and Second are healthy, and each other class shows one fault at its method M2.
/// First and Second also fail when a process has no dotnet to start or shares its temporary folder.</summary>
public sealed partial class TestRoundTests : IDisposable
{
    /// <summary>The exit code with which the tool says that a commit has not passed.</summary>
    private const int NotPassed = 3;
    private const string StandIn = "TestRound.StandIn";
    private const string LeavesAMark = "#!/bin/sh\ntouch \"$0.started\"\n";
    private static readonly string StandInProject = Path.Combine(TestRepository.Root, "tools", StandIn);
    internal static readonly string StandInPath = Path.Combine(StandInProject,
        Path.GetRelativePath(Path.Combine(TestRepository.Root, "tools", "E2eRunner.Tests"), AppContext.BaseDirectory), StandIn);
    private static readonly string[] SpreadPrograms = ["P", "Q"];
    private static readonly string[] SpreadTypes = ["Big", "Small", "Partly", "Other"];
    private static readonly string[] SpreadMethods = ["M1", "M2"];
    private static readonly string[] RoundCommands = ["git", "dotnet", "node", "npm"];
    private static readonly Deferral Nothing = new(StandIn, []);
    private static readonly RunSetup Setup = new("10.0.1", "v26.0.0", new Dictionary<OutsideSetting, string>());

    // A stand-in that does not hang ends within seconds; these only stop a test of the round itself from waiting for ever.
    internal static readonly Limits Generous = new(TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5));
    private static readonly Limits ShortIdle = Generous with { Idle = TimeSpan.FromSeconds(3) };
    private static readonly Limits ShortLongest = Generous with { Longest = TimeSpan.FromSeconds(3) };

    /// <summary>The stand-in class, the fault that must end the round, and the test (or, where no test can be blamed, the program) it names.</summary>
    private static readonly Dictionary<string, (FaultKind Kind, string Subject, Limits Limits)> Faults = new(StringComparer.Ordinal)
    {
        ["NeverRun"] = (FaultKind.NoResult, "StandIn.NeverRun.M2", Generous),
        ["Killed"] = (FaultKind.NoResult, "StandIn.Killed.M2", Generous),
        ["LeavesHalfway"] = (FaultKind.NoResult, "StandIn.LeavesHalfway.M2", Generous),
        ["RunsAnotherClass"] = (FaultKind.TwoProcesses, "StandIn.First.M", Generous),
        ["ResultTwice"] = (FaultKind.ResultTwice, "StandIn.ResultTwice.M2", Generous),
        ["UnfinishedTheory"] = (FaultKind.RowsLost, "StandIn.UnfinishedTheory.M2", Generous),
        ["RowLost"] = (FaultKind.RowsLost, "StandIn.RowLost.M2", Generous),
        ["Unlisted"] = (FaultKind.NotAskedFor, "StandIn.Unlisted.Extra", Generous),
        ["Skipped"] = (FaultKind.NotPassed, "StandIn.Skipped.M2", Generous),
        ["NotRun"] = (FaultKind.NotPassed, "StandIn.NotRun.M2", Generous),
        ["Failed"] = (FaultKind.NotPassed, "StandIn.Failed.M2", Generous),
        ["FailedButEndsWithZero"] = (FaultKind.NotPassed, "StandIn.FailedButEndsWithZero.M2", Generous),
        ["EndsWithOne"] = (FaultKind.ProcessFailed, StandIn, Generous),
        ["NeverFinishes"] = (FaultKind.NotFinished, StandIn, Generous),
        ["FinishesTwice"] = (FaultKind.NotFinished, StandIn, Generous),
        ["FinishesWithAnotherTotal"] = (FaultKind.NotFinished, StandIn, Generous),
        ["BrokenLine"] = (FaultKind.UnreadableLine, "StandIn.BrokenLine.M2", Generous),
        ["UnknownLine"] = (FaultKind.UnreadableLine, "StandIn.UnknownLine.M2", Generous),
        ["CleanupFailure"] = (FaultKind.ErrorReported, "StandIn.CleanupFailure.M2", Generous),
        ["ErrorMessage"] = (FaultKind.ErrorReported, "StandIn.ErrorMessage.M2", Generous),
        ["Hangs"] = (FaultKind.Idle, "StandIn.Hangs.M2", ShortIdle),
        ["Loops"] = (FaultKind.TooLong, "StandIn.Loops.M2", ShortLongest),
    };

    private static readonly Dictionary<string, RefusalReason> Refusals = new(StringComparer.Ordinal)
    {
        [""] = RefusalReason.Usage,
        ["PROGRAM --fast"] = RefusalReason.Usage,
        ["PROGRAM --logs"] = RefusalReason.Usage,
        ["PROGRAM --processes 0"] = RefusalReason.Usage,
        ["PROGRAM --processes 2 --processes 3"] = RefusalReason.Usage,
        ["PROGRAM --again"] = RefusalReason.Usage,
        ["PROGRAM --passed"] = RefusalReason.Usage,
        ["PROGRAM --full-round COMMIT --class First"] = RefusalReason.Usage,
        ["no/such/project"] = RefusalReason.ProjectMissing,
        ["PROGRAM PROGRAM"] = RefusalReason.ProjectNamedTwice,
        ["PROGRAM --class Firs"] = RefusalReason.UnknownClass,
        ["PROGRAM --class First --class StandIn.First"] = RefusalReason.ClassNamedTwice,
        ["PROGRAM TWIN --class First"] = RefusalReason.AmbiguousClass,
        ["PROGRAM --times DAMAGED"] = RefusalReason.UnreadableTimes,
    };

    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("test-round-tests-");
    private readonly StringWriter output = new();

    public static TheoryData<string> FaultyClasses => [.. Faults.Keys];
    public static TheoryData<string> RefusedLines => [.. Refusals.Keys];

    private string Times => Path.Combine(folder.FullName, "times.json");

    public void Dispose()
    {
        output.Dispose();
        folder.Delete(true);
    }

    [Theory]
    [MemberData(nameof(FaultyClasses))]
    public async Task AFaultFailsTheRoundAndNamesTheTest(string faulty)
    {
        var (kind, subject, limits) = Faults[faulty];
        var result = await RunAsync(["--processes", "2", "--class", "First", "--class", faulty], Nothing, limits);
        Assert.False(result.Passed);
        Assert.Contains(result.Faults, fault => fault.Kind == kind && fault.Subject.StartsWith(subject, StringComparison.Ordinal));
        Assert.Contains("FAILED", output.ToString(), StringComparison.Ordinal);
        Assert.Contains($"{kind}: {subject}", output.ToString(), StringComparison.Ordinal);
        Assert.False(File.Exists(Times), "a failed round saved its times");
    }

    /// <summary>The stand-in repeats names that we wrote. Here the library writes the line itself, for an error that belongs to no test.</summary>
    [Fact]
    public void AnErrorOutsideEveryTestIsReportedWithItsText()
    {
        var error = new ErrorMessage { ExceptionParentIndices = [-1], ExceptionTypes = ["System.IO.IOException"], Messages = ["the disk is full"], StackTraces = [null] };
        var report = new ProcessReport("Program");
        report.Read(error.ToJson() ?? throw new InvalidOperationException("The library writes no line for an error."));
        Assert.Equal(["ErrorReported: Program: error: the disk is full"], report.Faults.Select(fault => fault.ToString()));
    }

    /// <summary>An event under a name that the round does not know ends it as an unreadable line, which hides what the event said.</summary>
    [Fact]
    public void TheRoundKnowsEveryEventThatTheLibraryCanWrite()
    {
        var names = typeof(Xunit.v3.MessageSinkMessage).Assembly.GetTypes().Where(type => type.IsAssignableTo(typeof(IMessageSinkMessage)))
            .Select(type => type.GetCustomAttribute<JsonTypeIDAttribute>()?.ID).OfType<string>().ToArray();
        Assert.Contains("test-passed", names);
        var report = new ProcessReport("Program");
        foreach (var name in names) report.Read($$"""{"$type":"{{name}}"}""");
        Assert.DoesNotContain(report.Faults, fault => fault.Detail.Contains("Unknown report line", StringComparison.Ordinal));
    }

    /// <summary>Slow is busy for six seconds, twice the idle limit. Each class has two tests with one row and one with three; each row reports 0.25 s.</summary>
    [Fact]
    public async Task AHealthyRoundWithASlowButBusyTestPassesAndAddsItsTimes()
    {
        await File.WriteAllTextAsync(Times, """{"Another.Class.Method":7,"StandIn.First.M3":99}""", TestContext.Current.CancellationToken);
        var result = await RunAsync(["--processes", "3", "--class", "First", "--class", "Second", "--class", "Slow"], Nothing, ShortIdle);
        Assert.True(result.Passed, output.ToString());
        Assert.Contains($"{StandIn}: Failed: 0, Passed: 15, Skipped: 0, Not run: 0, Total: 15 (9 cases in 3 classes)\n", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("PASSED", output.ToString(), StringComparison.Ordinal);
        Assert.Contains($"{StandIn}: built {File.GetLastWriteTime($"{StandInPath}.dll"):yyyy-MM-dd HH:mm:ss}", output.ToString(), StringComparison.Ordinal);
        var times = JsonSerializer.Deserialize<Dictionary<string, double>>(await File.ReadAllTextAsync(Times, TestContext.Current.CancellationToken))!;
        Assert.Equal((7, 0.75, 0.25, 10), (times["Another.Class.Method"], times["StandIn.First.M3"], times["StandIn.Slow.M2"], times.Count));
    }

    [Theory]
    [MemberData(nameof(RefusedLines))]
    public async Task AWrongRequestIsRefusedWithItsReason(string line)
    {
        var twin = folder.CreateSubdirectory("Twin").FullName;
        await File.WriteAllTextAsync(Path.Combine(twin, "Twin.csproj"), "<Project />", TestContext.Current.CancellationToken);
        var twinProgram = Path.Combine(folder.FullName, "bin", "Twin");
        Directory.CreateDirectory(Path.GetDirectoryName(twinProgram)!);
        File.CreateSymbolicLink(twinProgram, StandInPath);
        File.CreateSymbolicLink($"{twinProgram}.dll", $"{StandInPath}.dll");
        var damaged = Path.Combine(folder.FullName, "damaged.json");
        await File.WriteAllTextAsync(damaged, """{"StandIn.First.M1":""", TestContext.Current.CancellationToken);
        string[] arguments = [.. line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(word => word switch
        {
            "PROGRAM" => StandInProject, "TWIN" => twin, "DAMAGED" => damaged, _ => word,
        })];
        var refusal = await Assert.ThrowsAsync<RoundRefusedException>(() =>
        {
            var options = RoundOptions.Parse(arguments);
            return new Round(options, [.. options.Projects.Select(project => project == twin ? twinProgram : StandInPath)], Nothing, Generous, output).RunAsync();
        });
        Assert.Equal(Refusals[line], refusal.Reason);
    }

    [Fact]
    public async Task ADeferredTestIsLeftOutByItsExactNameAndCounted()
    {
        var result = await RunAsync(["--processes", "1", "--class", "First", "--class", "Second", "--class", "Failed"], new(StandIn, ["StandIn.Failed.M2"]), Generous);
        Assert.True(result.Passed, output.ToString());
        Assert.Contains("deferred browser tests left out: 1", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("(8 cases in 3 classes)", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADeferredNameThatIsNotListedFailsTheRound()
    {
        var result = await RunAsync(["--class", "First"], new(StandIn, ["StandIn.Failed.M2", "StandIn.Failed.Renamed"]), Generous);
        var fault = Assert.Single(result.Faults);
        Assert.Equal((FaultKind.DeferredNotFound, "StandIn.Failed.Renamed"), (fault.Kind, fault.Subject));
    }

    /// <summary>Two methods of one name are two tests. The list names one, so the other would be left out without a word.</summary>
    [Fact]
    public void ADeferredNameOfTwoTestsIsAFault()
    {
        TestCase[] cases = [new(new("P", "1"), "N.C", "M", "N.C.M(int)"), new(new("P", "2"), "N.C", "M", "N.C.M(string)"), new(new("P", "3"), "N.C", "Other", "N.C.Other")];
        var fault = Assert.Single(new Deferral("P", ["N.C.M", "N.C.Other"]).Check(cases));
        Assert.Equal((FaultKind.DeferredTwice, "N.C.M"), (fault.Kind, fault.Subject));
    }

    [Fact]
    public async Task ARoundWithoutTestsFails()
    {
        var result = await RunAsync(["--class", "Failed"], new(StandIn, ["StandIn.Failed.M1", "StandIn.Failed.M2", "StandIn.Failed.M3"]), Generous);
        Assert.Equal(FaultKind.NothingToRun, Assert.Single(result.Faults).Kind);
    }

    [Fact]
    public void AListThatIsEmptyUnreadableOrAmbiguousIsAFault()
    {
        const string one = """{"Assembly":"A","DisplayName":"N.C.M","ID":"1","Class":"N.C","Method":"M"}""";
        Assert.Empty(TestListing.Read("P", $"[{one}]").Faults);
        Assert.Equal(FaultKind.NothingToRun, Assert.Single(TestListing.Read("P", "[]").Faults).Kind);
        Assert.Equal(FaultKind.ListingFailed, Assert.Single(TestListing.Read("P", $"[{one}").Faults).Kind);
        Assert.Equal(FaultKind.ListingFailed, Assert.Single(TestListing.Read("P", """[{"ID":"1","Class":"N.C","Method":"M"}]""").Faults).Kind);
        Assert.Equal(FaultKind.ListedTwice, Assert.Single(TestListing.Read("P", $"[{one},{one}]").Faults).Kind);
    }

    /// <summary>Two programs with tests of the same names. Big is most of the work when its times are known, so its methods are divided;
    /// Partly holds a deferred test. Each case must be asked for by exactly one start of its own program, and the deferred one by none.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheSpreadGivesEveryCaseToExactlyOneProcess(bool recorded)
    {
        TestCase[] cases = [.. from program in SpreadPrograms from type in SpreadTypes from method in SpreadMethods
            select new TestCase(new(program, $"{type}.{method}"), $"N.{type}", method, $"N.{type}.{method}")];
        var times = recorded ? new Dictionary<string, double> { ["N.Big.M1"] = 100, ["N.Big.M2"] = 90, ["N.Small.M1"] = 1 } : [];
        var selection = CaseSelection.Of(cases, [], new("P", ["N.Partly.M2"]));
        var slots = Spread.Over(3, selection, times);

        Assert.InRange(slots.Count, 1, 3);
        var starts = slots.SelectMany(slot => slot).ToArray();
        Assert.All(cases, test => Assert.Equal(test.Key == new CaseKey("P", "Partly.M2") ? 0 : 1, starts.Where(start => start.Program == test.Key.Program)
            .Sum(start => start.Filters.Count(filter => filter == $"{test.Class}.*" || filter == $"{test.Class}.{test.Method}"))));
        Assert.Equal(selection.Asked.Select(test => test.Key).Order(ByName), starts.SelectMany(start => start.Cases).Select(test => test.Key).Order(ByName));
        if (recorded) Assert.All(slots, slot => Assert.Contains(slot, start => start.Filters.Any(filter => filter.StartsWith("N.Big.", StringComparison.Ordinal))));
    }

    /// <summary>A program left over from an earlier build is there, but the project no longer builds: nothing may be started.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFailedBuildFailsTheRoundBeforeAnyTestStarts(bool builds)
    {
        var step = builds ? "" : """<Error Text="the sample does not build" />""";
        var program = await WriteProjectAsync("Sample", SampleProject("bin/Debug/net10.0/Sample.dll", step), LeavesAMark);
        var result = await BuiltRound.RunAsync(Options([Path.Combine(folder.FullName, "Sample")]), _ => Task.FromResult(Setup), Nothing, Generous, output);
        var saved = await File.ReadAllTextAsync(Path.Combine(folder.FullName, "logs", "faults.txt"), TestContext.Current.CancellationToken);
        Assert.Equal(!builds, saved.Contains("BuildFailed: Sample", StringComparison.Ordinal));

        Assert.Equal((builds, builds), (File.Exists($"{program}.started"), result.Faults.All(fault => fault.Kind != FaultKind.BuildFailed)));
        Assert.Equal(!builds, output.ToString().Contains("the sample does not build", StringComparison.Ordinal));
        Assert.Contains("FAILED", output.ToString(), StringComparison.Ordinal);
    }

    /// <summary>The project now builds somewhere else, and a program of an earlier build still lies in the usual place: that one must not
    /// run. When the project names no program, or one that is not there, the build counts as failed.</summary>
    [Theory]
    [InlineData("elsewhere/Renamed.dll", true)]
    [InlineData("elsewhere/Missing.dll", false)]
    [InlineData(null, false)]
    public async Task ARoundRunsTheProgramThatTheProjectBuilds(string? target, bool there)
    {
        var old = await WriteProjectAsync("Sample", SampleProject(target, ""), LeavesAMark);
        var current = await WriteProgramAsync(Path.Combine(folder.FullName, "Sample", "elsewhere", "Renamed"), LeavesAMark);
        var result = await BuiltRound.RunAsync(Options([Path.Combine(folder.FullName, "Sample")]), _ => Task.FromResult(Setup), Nothing, Generous, output);

        Assert.Equal((false, there), (File.Exists($"{old}.started"), File.Exists($"{current}.started")));
        Assert.Equal(!there, result.Faults.Any(fault => fault is { Kind: FaultKind.BuildFailed, Subject: "Sample" }));
    }

    /// <summary>A real xunit program. When the constructor of a test attribute throws, xunit lists and runs the other tests and says nothing
    /// about this one, so the round must learn from the built assembly that it exists. The listing gives two methods of one name
    /// the same ID, so a lost one would hide behind the other: such a name is a fault, lost or not.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task ATestThatXunitCannotDiscoverFailsTheRound(bool throws, bool overloaded)
    {
        var constructor = throws ? """throw new System.InvalidOperationException("no attribute");""" : "";
        var overload = overloaded ? "[Theory, InlineData(1)] public void Lost(int a) { }" : "";
        var program = await WriteProjectAsync("Sample", "<Project />", "#!/bin/sh\nexec \"$DOTNET_HOST_PATH\" \"$0.dll\" \"$@\"\n");
        Compile($"{program}.dll", $$"""
            using System.Threading.Tasks;
            using Xunit;
            [assembly: Xunit.Runner.Common.RegisterRunnerReporter(typeof(Xunit.Runner.Common.JsonReporter))]
            namespace N;
            public sealed class OwnFactAttribute : FactAttribute { public OwnFactAttribute() { {{constructor}} } }
            public class Healthy { [Fact] public void Runs() { } }
            public class Outer { public class Inner { [OwnFact] public void Lost() { } {{overload}} [Theory, InlineData(1), InlineData(2)] public void Rows(int a) { } } }
            public static class Start { public static Task<int> Main(string[] a) => Xunit.Runner.InProc.SystemConsole.ConsoleRunner.Run(a); }
            """);
        var result = await new Round(Options([Path.Combine(folder.FullName, "Sample")]), [program], Nothing, Generous, output).RunAsync();

        if (!throws && !overloaded) Assert.True(result.Passed, output + await File.ReadAllTextAsync(Path.Combine(folder.FullName, "logs", "Sample.list.log"), TestContext.Current.CancellationToken));
        else Assert.Equal((!overloaded ? FaultKind.NotListed : throws ? FaultKind.NamedTwice : FaultKind.ListedTwice, "N.Outer+Inner.Lost"), (Assert.Single(result.Faults).Kind, result.Faults[0].Subject));
    }

    /// <summary>A round compares the listing with the public test methods only, so every test method must be public. No xunit analyzer asks
    /// for that: xUnit1000 is about test classes.</summary>
    [Fact]
    public async Task EveryTestMethodOfTheTestProjectsIsPublic()
    {
        var sources = (await TestRepository.ListFilesAsync(TestProjects())).Where(path => path.EndsWith(".cs", StringComparison.Ordinal)).ToArray();
        Assert.Contains("tools/E2eRunner.Tests/TestRoundTests.cs", sources);
        Assert.Empty(sources.SelectMany(path => HiddenTests(TestRepository.Read(path)).Select(method => $"{path}: {method}")));
    }

    [Theory]
    [InlineData("[Fact] public void M() { }", false)]
    [InlineData("[Fact] void M() { }", true)]
    [InlineData("[Trait(\"a\", \"b\"), Xunit.Theory] private void M(int a) { }", true)]
    [InlineData("[OwnFactAttribute(1)] internal static void M() { }", true)]
    [InlineData("[Obsolete] private void M() { }", false)]
    public void ATestMethodThatIsNotPublicIsFound(string member, bool found) => Assert.Equal(found, HiddenTests($"class C {{ {member} }}").Any());

    private static IEnumerable<string> HiddenTests(string source) =>
        CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(method => !method.Modifiers.Any(SyntaxKind.PublicKeyword))
            .Where(method => method.AttributeLists.SelectMany(list => list.Attributes).Any(attribute => TestAttribute().IsMatch(attribute.Name.ToString())))
            .Select(method => method.Identifier.Text);

    private static string[] TestProjects() =>
        [.. ProjectPath().Matches(TestRepository.Read("CuriousContraptions.slnx")).Select(match => match.Groups[1].Value)
            .Where(path => TestRepository.Read(path).Contains("Include=\"xunit.v3\"", StringComparison.Ordinal))
            .Select(path => Path.GetDirectoryName(path)!)];

    private static void Compile(string path, string source)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(file => MetadataReference.CreateFromFile(file));
        var compiled = CSharpCompilation.Create(Path.GetFileNameWithoutExtension(path), [CSharpSyntaxTree.ParseText(source)], references,
            new CSharpCompilationOptions(OutputKind.ConsoleApplication)).Emit(path);
        Assert.True(compiled.Success, string.Join('\n', compiled.Diagnostics));
        foreach (var library in Directory.GetFiles(AppContext.BaseDirectory, "*.dll"))
            File.CreateSymbolicLink(Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileName(library)), library);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "E2eRunner.Tests.runtimeconfig.json"), Path.ChangeExtension(path, ".runtimeconfig.json"));
    }

    /// <summary>`dotnet test` found the test projects by itself. The round names them, so a new one must not be forgotten.</summary>
    [Fact]
    public void TheFullRoundRunsEveryTestProjectOfTheSolution()
    {
        var named = TestProject().Matches(TestRepository.Read(".claude/skills/full-round/full-round.sh")).Select(match => match.Value);
        Assert.Equal(TestProjects().Order(StringComparer.Ordinal), named.Order(StringComparer.Ordinal));
    }

    /// <summary>The full-round script asks git six things: the top folder, the changes, the commit and the shared folder at the start, the commit
    /// and the changes again at the end. With one of them unanswered it must not say that the commit passed; with all answered (0) it does.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public async Task AFullRoundWithAFailingGitCommandDoesNotPass(int failing)
    {
        var (exitCode, said) = await RunScriptAsync(failing, NotPassed);
        Assert.Equal((failing == 0, failing == 0), (exitCode == 0, said.Contains("PASSED: candidate", StringComparison.Ordinal)));
        Assert.Equal(failing != 0, said.Contains("FAILED: git ", StringComparison.Ordinal));
    }

    /// <summary>The script asks the tool before it builds, and builds only when the answer is no. A commit that already passed costs no
    /// build, and a tool that cannot say ends the round.</summary>
    [Theory]
    [InlineData(0, true, false)]
    [InlineData(NotPassed, true, true)]
    [InlineData(1, false, false)]
    public async Task AFullRoundBuildsOnlyWhenTheToolSaysThatTheCommitHasNotPassed(int answer, bool passes, bool builds)
    {
        Assert.Equal(passes, (await RunScriptAsync(0, answer)).ExitCode == 0);
        var steps = await File.ReadAllLinesAsync(Path.Combine(folder.FullName, "steps"), TestContext.Current.CancellationToken);
        Assert.StartsWith("asked ", steps[0], StringComparison.Ordinal);
        Assert.Equal(builds, steps.Contains("built"));
        Assert.All(steps, step => Assert.DoesNotContain("--again", step, StringComparison.Ordinal));
    }

    /// <summary>With --again the tool gets the reason twice: before the first build, so that no earlier pass counts from then on, and with
    /// the tests.</summary>
    [Fact]
    public async Task ARepeatedFullRoundTellsTheToolBeforeItBuilds()
    {
        await RunScriptAsync(0, NotPassed, "--again", "a new machine");
        var steps = await File.ReadAllLinesAsync(Path.Combine(folder.FullName, "steps"), TestContext.Current.CancellationToken);
        Assert.StartsWith("asked ", steps[0], StringComparison.Ordinal);
        Assert.StartsWith("ran ", steps[^1], StringComparison.Ordinal);
        Assert.Contains("built", steps);
        Assert.All([steps[0], steps[^1]], step => Assert.Contains(" --full-round candidate --again a new machine ", step, StringComparison.Ordinal));
    }

    /// <summary>A round that the code check stops says what the check found, and builds nothing.</summary>
    [Fact]
    public async Task AFullRoundShowsWhatTheCodeCheckFound()
    {
        const string finding = """{"ok":false,"issues":[{"tool":"suppressions","findings":[{"rule":"no-suppressions","at":"ui/Part.cs:12","message":"Fix the code."}]}]}""";
        await File.WriteAllTextAsync(Path.Combine(folder.FullName, "finding"), finding + "\n", TestContext.Current.CancellationToken);
        var (exitCode, said) = await RunScriptAsync(0, NotPassed);
        Assert.NotEqual(0, exitCode);
        Assert.Contains(finding, said, StringComparison.Ordinal);
        Assert.DoesNotContain("built", await File.ReadAllLinesAsync(Path.Combine(folder.FullName, "steps"), TestContext.Current.CancellationToken));
    }

    /// <param name="failing">The number of the git call that fails, or 0.</param>
    /// <param name="answer">The exit code of the tool when it is asked whether the commit already passed.</param>
    private async Task<(int ExitCode, string Said)> RunScriptAsync(int failing, int answer, params string[] arguments)
    {
        var commands = folder.CreateSubdirectory("commands").FullName;
        foreach (var command in RoundCommands)
            File.CreateSymbolicLink(Path.Combine(commands, command), Path.Combine(TestRepository.Root, "tools", "E2eRunner.Tests", "Fixtures", "full-round-command.sh"));
        var start = new ProcessStartInfo("/bin/sh", [Path.Combine(TestRepository.Root, ".claude", "skills", "full-round", "full-round.sh"), .. arguments])
        {
            WorkingDirectory = folder.FullName, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var (name, value) in new[] { ("PATH", $"{commands}:/usr/bin:/bin"), ("HOME", folder.FullName), ("TMPDIR", folder.FullName), ("STAND_IN", folder.FullName) })
            start.Environment[name] = value;
        // The shell of the caller wants the opposite, so only the script itself can keep its builds apart.
        start.Environment["UseSharedCompilation"] = "true";
        start.Environment["MSBUILDDISABLENODEREUSE"] = "0";
        start.Environment["FAILING_GIT_CALL"] = $"{failing}";
        start.Environment["ALREADY_PASSED"] = $"{answer}";
        using var script = Process.Start(start)!;
        var said = await Task.WhenAll(script.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken), script.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken));
        await script.WaitForExitAsync(TestContext.Current.CancellationToken);
        return (script.ExitCode, string.Concat(said));
    }

    private static readonly Comparer<CaseKey> ByName = Comparer<CaseKey>.Create((left, right) => string.CompareOrdinal(left.ToString(), right.ToString()));

    [GeneratedRegex("(Fact|Theory)(Attribute)?$")]
    private static partial Regex TestAttribute();

    [GeneratedRegex("<Project Path=\"([^\"]+)\"")]
    private static partial Regex ProjectPath();

    [GeneratedRegex(@"(?<=^    )[\w./]+\.[Tt]ests\b", RegexOptions.Multiline)]
    private static partial Regex TestProject();

    private Task<RoundResult> RunAsync(string[] arguments, Deferral deferral, Limits limits) =>
        new Round(Options([StandInProject, .. arguments]), [StandInPath], deferral, limits, output).RunAsync();

    private RoundOptions Options(string[] arguments) =>
        RoundOptions.Parse(["--logs", Path.Combine(folder.FullName, "logs"), "--times", Times, .. arguments]);

    /// <summary>A project folder that holds this project file and, as its built program, a shell script.</summary>
    private async Task<string> WriteProjectAsync(string name, string project, string script)
    {
        var root = folder.CreateSubdirectory(name).FullName;
        await File.WriteAllTextAsync(Path.Combine(root, $"{name}.csproj"), project, TestContext.Current.CancellationToken);
        return await WriteProgramAsync(Path.Combine(root, "bin", "Debug", "net10.0", name), script);
    }

    /// <summary>A project whose build does this step and names this file, if any, as what it built.</summary>
    private static string SampleProject(string? target, string step) =>
        $"""
        <Project DefaultTargets="Build">
          <PropertyGroup>{(target is null ? "" : $"<TargetPath>$(MSBuildProjectDirectory)/{target}</TargetPath>")}</PropertyGroup>
          <Target Name="Restore" />
          <Target Name="Build">
            {step}
          </Target>
        </Project>
        """;

    private static async Task<string> WriteProgramAsync(string program, string script)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(program)!);
        await File.WriteAllTextAsync(program, script, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync($"{program}.dll", "", TestContext.Current.CancellationToken);
        Assert.Equal(0, (await Processes.RunAsync("chmod", ["+x", program])).ExitCode);
        return program;
    }
}
