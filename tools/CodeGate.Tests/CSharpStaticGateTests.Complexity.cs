using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace CuriousContraptions.Tests;

/// <summary>
/// The limits of complexity (owner rule, 5 November 2026; rule family E9 of _bmad/custom/project-engineering-contract.md). The .NET SDK's
/// code-metrics analyzer scores every type and member, and SonarAnalyzer the cognitive complexity of every member, from the compiler runs in
/// the gate's logs: nothing is built for it. The limits and the shrinking list are in <see cref="ComplexityList"/>. Left out are the test
/// projects (owner rule, 6 November 2026), the vendored FlatBuffers runtime, and files marked &lt;auto-generated&gt;.
/// </summary>
public sealed partial class CSharpStaticGateTests
{
    // CodeGate.Tests.csproj downloads this version; no project compiles with it.
    private const string CognitiveAnalyzer = "sonaranalyzer.csharp/10.38.0.16364/analyzers/SonarAnalyzer.CSharp.dll";
    private const string CognitiveAnalyzerSha256 = "eb341842f0f2b76d4bd51888feabd63b30137640577b394c787e0b4a494ff68a";
    private const string MetricsAnalyzer = "Microsoft.CodeAnalysis.NetAnalyzers.dll";
    private const string TopLevel = "top-level statements";
    // Each compile is itself analysed in parallel, so more of them at once only cost memory.
    private const int ScoredAtOnce = 4;

    private static readonly Dictionary<string, Metric> ComplexityRules = new(StringComparer.Ordinal)
    {
        ["CA1505"] = Metric.MaintainabilityIndex,
        ["CA1502"] = Metric.CyclomaticComplexity,
        ["S3776"] = Metric.CognitiveComplexity,
    };

    private static readonly Regex ComplexityMessage = new(
        @"^(?:'(?<name>[^']+)' has a (?:maintainability index|cyclomatic complexity) of '|Refactor this (?<name>.+?) to reduce its Cognitive Complexity from )(?<score>\d+)",
        RegexOptions.CultureInvariant);

    /// <summary>CA1505 reports an index below its value; CA1502 and S3776 report a complexity above theirs.</summary>
    private static readonly ImmutableArray<AdditionalText> LimitFiles =
    [
        new ReplayedAnalysis.AdditionalFile("CodeMetricsConfig.txt",
            $"CA1505: {ComplexityList.Limit(Metric.MaintainabilityIndex)}\nCA1502: {ComplexityList.Limit(Metric.CyclomaticComplexity)}\n"),
        new ReplayedAnalysis.AdditionalFile("SonarLint.xml", $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <AnalysisInput><Rules><Rule><Key>S3776</Key><Parameters>
              <Parameter><Key>threshold</Key><Value>{ComplexityList.Limit(Metric.CognitiveComplexity)}</Value></Parameter>
              <Parameter><Key>propertyThreshold</Key><Value>{ComplexityList.Limit(Metric.CognitiveComplexity)}</Value></Parameter>
            </Parameters></Rule></Rules></AnalysisInput>
            """),
    ];

    private static readonly Lazy<ImmutableArray<DiagnosticAnalyzer>> ComplexityAnalyzers = new(LoadComplexityAnalyzers);

    private static ImmutableArray<DiagnosticAnalyzer> LoadComplexityAnalyzers()
    {
        var cognitive = Path.Combine(NuGetRoot, CognitiveAnalyzer);
        Assert.Equal(CognitiveAnalyzerSha256, PackageFileIdentity(cognitive));
        var metrics = CscRuns.Value.SelectMany(run => run.Values("analyzer").Select(run.Resolve)).First(path => Path.GetFileName(path) == MetricsAnalyzer);
        ImmutableArray<DiagnosticAnalyzer> analyzers = [.. new[] { metrics, cognitive }.SelectMany(path => ReplayedAnalysis.Analyzer(path).GetAnalyzers(LanguageNames.CSharp))
            .Where(analyzer => analyzer.SupportedDiagnostics.Any(rule => ComplexityRules.ContainsKey(rule.Id)))];
        Assert.Equal(ComplexityRules.Keys.Order(StringComparer.Ordinal), analyzers.SelectMany(analyzer => analyzer.SupportedDiagnostics)
            .Select(rule => rule.Id).Where(ComplexityRules.ContainsKey).Distinct().Order(StringComparer.Ordinal));
        return analyzers;
    }

    [Fact]
    public async Task EveryMemberMeetsTheComplexityLimitsOrItsEntryOnTheShrinkingList()
    {
        // A project that calls itself a test project is not scored, so its name must say the same.
        Assert.All(CscRuns.Value.Where(run => run.IsTest), run => Assert.EndsWith("Tests", run.ProjectName, StringComparison.OrdinalIgnoreCase));
        var scores = await ScoredMembersAsync();
        var list = ComplexityList.Load(Root);
        var published = await ComplexityList.PublishedAsync(HistoryFolder());
        var faults = ComplexityList.Judge(scores, list, published);
        if (faults.Length == 0) return;
        // What the list may become without an addition: lowered entries, and none that is no longer needed.
        var shrunk = Path.Combine(BinlogDirectory, Path.GetFileName(ComplexityList.FilePath));
        await File.WriteAllTextAsync(shrunk, ComplexityList.Write(ComplexityList.Shrink(scores, published)), TestContext.Current.CancellationToken);
        AssertNone([.. faults.Select(ComplexityList.Describe), $"The list with every entry that may go or be lowered: {shrunk}"]);
    }

    /// <summary>The list may only shrink against main's, which needs the repository. The copy that the commit check builds is none, so the
    /// check names it.</summary>
    private static string HistoryFolder() => Path.Exists(Path.Combine(Root, ".git")) ? Root
        : Environment.GetEnvironmentVariable("CSHARP_STATIC_GATE_REPOSITORY") is { Length: > 0 } repository ? repository
        : throw new InvalidOperationException("CSHARP_STATIC_GATE_REPOSITORY must name the repository that this copy was made from.");

    /// <summary>Every member over a limit, once, with its worst score: conditional code can score differently in each build.</summary>
    private static async Task<MemberScore[]> ScoredMembersAsync()
    {
        var found = new ConcurrentBag<MemberScore>();
        // The web build compiles its references as the solution build did. The same inputs have the same scores.
        var runs = CscRuns.Value.Where(run => !run.IsTest && ProjectOf(run) != VendoredProject)
            .DistinctBy(run => string.Join('\n', [run.Project, .. run.Arguments, .. run.Sources]));
        await Parallel.ForEachAsync(runs, new ParallelOptions { MaxDegreeOfParallelism = ScoredAtOnce, CancellationToken = TestContext.Current.CancellationToken },
            async (run, _) =>
            {
                var compile = Replay(run);
                foreach (var score in await ScoreAsync(ReplayedAnalysis.WithGenerators(compile), ReplayedAnalysis.Options(compile))) found.Add(score);
            });
        return [.. found.GroupBy(score => (score.Metric, score.File, score.Line, score.Member))
            .Select(group => group.OrderByDescending(ComplexityList.Excess).First() with { SharesName = group.Any(score => score.SharesName) })
            .OrderBy(score => score.Metric).ThenByDescending(ComplexityList.Excess)
            .ThenBy(score => score.File, StringComparer.Ordinal).ThenBy(score => score.Line)];
    }

    /// <summary>The members over a limit. Code that does not compile, or an analyzer that breaks off, would leave members unscored.</summary>
    private static async Task<MemberScore[]> ScoreAsync(CSharpCompilation compilation, AnalyzerConfigOptionsProvider options)
    {
        var scored = compilation.WithOptions(compilation.Options.WithGeneralDiagnosticOption(ReportDiagnostic.Default)
            .WithSpecificDiagnosticOptions(ComplexityRules.Keys.Select(rule => KeyValuePair.Create(rule, ReportDiagnostic.Warn))));
        var broken = new ConcurrentQueue<string>(scored.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(diagnostic => diagnostic.ToString()));
        var analysis = scored.WithAnalyzers(ComplexityAnalyzers.Value, new CompilationWithAnalyzersOptions(new AnalyzerOptions(LimitFiles, options),
            (error, analyzer, _) => broken.Enqueue($"{analyzer} ended with {error.GetType().Name}: {error.Message}"), concurrentAnalysis: true, logAnalyzerExecutionTime: false));
        var reports = await analysis.GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        AssertNone(broken.Select(fault => $"{scored.AssemblyName}: not scored: {fault}"));
        return [.. reports.Where(report => ComplexityRules.ContainsKey(report.Id)).Select(ReadScore)];
    }

    private static MemberScore ReadScore(Diagnostic report)
    {
        var message = report.GetMessage(CultureInfo.InvariantCulture);
        var read = ComplexityMessage.Match(message);
        Assert.True(read.Success, $"{report.Id} has a message that the gate cannot read: {message}");
        var topLevel = read.Groups["name"].Value is "<Main>$" or "top-level file";
        var word = WordAt(report.Location);
        return new(ComplexityRules[report.Id], Relative(report.Location.SourceTree!.FilePath), report.Location.GetLineSpan().StartLinePosition.Line + 1,
            topLevel ? TopLevel : MemberAt(word), int.Parse(read.Groups["score"].Value, CultureInfo.InvariantCulture), SharesName: !topLevel && SharesName(word));
    }

    private static SyntaxToken WordAt(Location location) => location.SourceTree!.GetRoot().FindToken(location.SourceSpan.Start);

    /// <summary>S3776 reports a position and no name, so every member is named by the word at its position, after the types that hold it.</summary>
    private static string MemberAt(SyntaxToken word)
    {
        var types = word.Parent!.AncestorsAndSelf().OfType<BaseTypeDeclarationSyntax>().Select(type => type.Identifier)
            .Where(type => type != word && type.Text.Length > 0).Select(type => type.Text).Reverse();
        return string.Join('.', types.Append(word.Text));
    }

    /// <summary>Whether this file has more than one member with code under the name that <see cref="MemberAt"/> gives this one.</summary>
    private static bool SharesName(SyntaxToken word) => word.SyntaxTree!.GetRoot().DescendantNodes().Select(NameOfCode)
        .Count(name => name.Text == word.Text && MemberAt(name) == MemberAt(word)) > 1;

    /// <summary>The word that names a declaration with code of its own, or no word.</summary>
    private static SyntaxToken NameOfCode(SyntaxNode node) => node switch
    {
        MethodDeclarationSyntax { Body: not null } or MethodDeclarationSyntax { ExpressionBody: not null } => ((MethodDeclarationSyntax)node).Identifier,
        ConstructorDeclarationSyntax constructor => constructor.Identifier,
        LocalFunctionStatementSyntax local => local.Identifier,
        OperatorDeclarationSyntax { OperatorToken: var sign } => sign,
        ConversionOperatorDeclarationSyntax { Type: var type } => type.GetFirstToken(),
        IndexerDeclarationSyntax indexer => indexer.ThisKeyword,
        AccessorDeclarationSyntax { Body: not null } or AccessorDeclarationSyntax { ExpressionBody: not null } => ((AccessorDeclarationSyntax)node).Keyword,
        _ => default
    };

    // One `if` counts as one path in each complexity. The cyclomatic complexity of a member without any is 1, and its cognitive one is 0. An
    // analyzer that does not run, a limit that does not reach it or a name that is misread gives another list.
    [Theory]
    [InlineData(19, new string[0])]
    [InlineData(20, new[] { "CyclomaticComplexity Outer.Inner.Score 21" })]
    [InlineData(25, new[] { "CyclomaticComplexity Outer.Inner.Score 26" })]
    [InlineData(26, new[] { "CognitiveComplexity Outer.Inner.Score 26", "CyclomaticComplexity Outer.Inner.Score 27" })]
    public async Task AMemberIsReportedWithItsScoreWhenItPassesALimitAndNotBefore(int branches, string[] expected)
    {
        var scores = await ScoreSourceAsync($"class Outer {{ static class Inner {{ static int Score(int x) {{ var y = 0;\n{Branches(branches)}return y; }} }} }}");
        Assert.Equal(expected, scores.Select(score => $"{score.Metric} {score.Member} {score.Score}").Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task TopLevelStatementsAreScoredForEveryMetricLikeAMember()
    {
        var scores = await ScoreSourceAsync($"var x = args.Length;\nvar y = 0;\n{Branches(120)}System.Console.WriteLine(y);\n");
        Assert.Equal(Enum.GetValues<Metric>(), scores.Where(score => score.Member == TopLevel).Select(score => score.Metric).Order());
    }

    // An entry of the list names a member without its parameters, so the gate has to know when a name stands for several members. The
    // scored member is Outer.Score.
    [Theory]
    [InlineData("static int Score(string text) => 1;", true)]
    [InlineData("static int Else() { return Score(); static int Score() => 1; }", true)]
    [InlineData("static int Else(string text) => 1;", false)]
    [InlineData("static class Inner { static int Score(int x) => x; }", false)]
    public async Task AScoredMemberSaysWhetherAnotherMemberOfItsTypeHasItsName(string other, bool shares)
    {
        var scores = await ScoreSourceAsync($"partial class Outer {{ {other} static int Score(int x) {{ var y = 0;\n{Branches(20)}return y; }} }}");
        Assert.Equal(shares, Assert.Single(scores).SharesName);
    }

    // The index falls as a member gets longer. The first case is the shortest member of this kind under the limit, and the second is one
    // statement shorter, which takes it to 25. The analyzer's own limit is 10, so without ours it would report neither.
    [Theory]
    [InlineData(157, new[] { "Outer.Score 24" })]
    [InlineData(156, new string[0])]
    public async Task AMemberIsReportedWhenItsMaintainabilityIndexIsUnderTheLimitAndNotBefore(int statements, string[] expected)
    {
        var body = string.Concat(Enumerable.Range(1, statements).Select(i => $"y += {i} * x % 7;\n"));
        var scores = await ScoreSourceAsync($"class Outer {{ static int Score(int x) {{ var y = 0;\n{body}return y; }} }}");
        Assert.Equal(expected, scores.Where(score => score.Metric == Metric.MaintainabilityIndex && score.Member == "Outer.Score")
            .Select(score => $"{score.Member} {score.Score}"));
    }

    private static string Branches(int count) => string.Concat(Enumerable.Range(1, count).Select(i => $"if (x == {i}) y += {i} * x % 7;\n"));

    /// <summary>Scores this source in place of those of a small recorded program, with its references and options.</summary>
    private static Task<MemberScore[]> ScoreSourceAsync(string source)
    {
        var compile = Replay(CscRuns.Value.First(run => ProjectOf(run) == "tools/anvil/CheckStagedTests.cs.csproj"));
        var tree = CSharpSyntaxTree.ParseText("using System;\n" + source, compile.Arguments.ParseOptions, Path.Combine(Root, "Scored.cs"), cancellationToken: TestContext.Current.CancellationToken);
        var kind = tree.GetCompilationUnitRoot(TestContext.Current.CancellationToken).Members.Any(SyntaxKind.GlobalStatement) ? OutputKind.ConsoleApplication : OutputKind.DynamicallyLinkedLibrary;
        var compilation = compile.Compilation.RemoveAllSyntaxTrees().AddSyntaxTrees(tree);
        return ScoreAsync(compilation.WithOptions(compilation.Options.WithOutputKind(kind)), ReplayedAnalysis.Options(compile));
    }

    private static MemberScore Scored(int score, Metric metric = Metric.CognitiveComplexity, int line = 1, string file = "A.cs", bool shared = false) => new(metric, file, line, "Run", score, shared);
    private static ListedMember Listed(int score, Metric metric = Metric.CognitiveComplexity, string member = "Run") => new("A.cs", member, metric, score);

    /// <summary>The scores, the list and main's list, and what the gate must refuse. Limits: index 25, cyclomatic 20, cognitive 25; the
    /// ceilings that no entry lifts: index 20, cyclomatic 25.</summary>
    private static readonly Dictionary<string, (MemberScore[] Scores, ListedMember[] List, ListedMember[] Published, ListFault[] Expected)> ListCases = new(StringComparer.Ordinal)
    {
        ["nothing over a limit"] = ([], [], [], []),
        ["a listed member at its score"] = ([Scored(30)], [Listed(30)], [Listed(30)], []),
        ["an unlisted member"] = ([Scored(30)], [], [], [ListFault.OverLimit]),
        ["another metric of a listed member"] = ([Scored(22, Metric.CyclomaticComplexity)], [Listed(30)], [Listed(30)], [ListFault.OverLimit, ListFault.NotNeeded]),
        ["a listed member of a file that no log holds"] = ([Scored(30, file: "B.cs")], [Listed(30)], [Listed(30)], [ListFault.OverLimit, ListFault.NotNeeded]),
        ["a worse complexity"] = ([Scored(31)], [Listed(30)], [Listed(30)], [ListFault.Worse]),
        ["a worse index"] = ([Scored(22, Metric.MaintainabilityIndex)], [Listed(23, Metric.MaintainabilityIndex)], [Listed(23, Metric.MaintainabilityIndex)], [ListFault.Worse]),
        ["an improvement not recorded"] = ([Scored(28)], [Listed(30)], [Listed(30)], [ListFault.Improved]),
        ["an improvement recorded"] = ([Scored(28)], [Listed(28)], [Listed(30)], []),
        ["a better index recorded"] = ([Scored(24, Metric.MaintainabilityIndex)], [Listed(24, Metric.MaintainabilityIndex)], [Listed(23, Metric.MaintainabilityIndex)], []),
        ["an entry no longer needed"] = ([], [Listed(30)], [Listed(30)], [ListFault.NotNeeded]),
        ["a renamed member"] = ([Scored(30)], [Listed(30, member: "Old")], [Listed(30, member: "Old")], [ListFault.OverLimit, ListFault.NotNeeded]),
        ["an added entry"] = ([Scored(30)], [Listed(30)], [], [ListFault.Added]),
        ["a raised entry"] = ([Scored(31)], [Listed(31)], [Listed(30)], [ListFault.Raised]),
        ["a repeated entry"] = ([Scored(30)], [Listed(30), Listed(30)], [Listed(30)], [ListFault.Repeated]),
        // The listed overload fell to the limit and another rose to the listed score, so only the name still fits the entry.
        ["an overload that took the place of the listed one"] = ([Scored(30, line: 9, shared: true)], [Listed(30)], [Listed(30)], [ListFault.SharedName]),
        ["two overloads over the limit"] = ([Scored(30, shared: true), Scored(27, line: 9, shared: true)], [Listed(30)], [Listed(30)], [ListFault.SharedName, ListFault.OverLimit]),
        ["an unlisted overload"] = ([Scored(30, shared: true)], [], [], [ListFault.OverLimit]),
        ["a listed member over the ceiling"] = ([Scored(26, Metric.CyclomaticComplexity)], [Listed(26, Metric.CyclomaticComplexity)], [Listed(26, Metric.CyclomaticComplexity)], [ListFault.OverCeiling]),
        ["a listed member at the ceiling"] = ([Scored(25, Metric.CyclomaticComplexity)], [Listed(25, Metric.CyclomaticComplexity)], [Listed(25, Metric.CyclomaticComplexity)], []),
    };

    public static TheoryData<string> ListCaseNames => [.. ListCases.Keys];

    [Theory]
    [MemberData(nameof(ListCaseNames))]
    public void TheShrinkingListRefusesEverythingButTheSameOrABetterScore(string name)
    {
        var (scores, list, published, expected) = ListCases[name];
        Assert.Equal(expected, ComplexityList.Judge(scores, list, published).Select(fault => fault.Kind));
    }

    [Fact]
    public void ARefusedMemberIsNamedWithItsFileScoreAndLimit()
    {
        var fault = Assert.Single(ComplexityList.Judge([Scored(31, line: 7)], [Listed(30)], [Listed(30)]));
        Assert.StartsWith("A.cs:7 Run: cognitive complexity 31, limit 25, listed 30.", ComplexityList.Describe(fault), StringComparison.Ordinal);
    }

    /// <summary>The list that the gate offers takes no new entry and raises none, also where a member is now over a ceiling. It drops an
    /// entry whose name several members share.</summary>
    [Theory]
    [InlineData(30, false, null, null)]
    [InlineData(28, false, 30, 28)]
    [InlineData(31, false, 30, 30)]
    [InlineData(30, true, 30, null)]
    public void TheListThatIsOfferedOnlyRemovesEntriesAndLowersScores(int score, bool shared, int? published, int? expected)
    {
        ListedMember[] before = published is { } value ? [Listed(value)] : [];
        var offered = ComplexityList.Parse(ComplexityList.Write(ComplexityList.Shrink([Scored(score, shared: shared)], before)));
        Assert.Equal(expected is { } kept ? [Listed(kept)] : [], offered);
    }

    [Theory]
    [InlineData("""[{"file":"A.cs","member":"Run","metric":"LOC","score":30}]""")]
    [InlineData("""[{"file":"A.cs","member":"Run","metric":"COG","score":"30"}]""")]
    [InlineData("""[{"file":"A.cs","member":"Run","metric":"COG","score":30,"reason":"later"}]""")]
    [InlineData("""[{"file":"A.cs","name":"Run","metric":"COG","score":30}]""")]
    [InlineData("{}")]
    [InlineData("")]
    public void AListInAnotherFormIsRefused(string json) => Assert.Throws<InvalidOperationException>(() => ComplexityList.Parse(json));

    // Each name appears once in the source, so it gives the position that an analyzer would report.
    [Theory]
    [InlineData("Inside", "Outer.Edge.Inside")]
    [InlineData("Beside", "Outer.Beside")]
    [InlineData("Local", "Outer.Local")]
    [InlineData("After", "Outer.After")]
    [InlineData("Other", "Second.Other")]
    [InlineData("Edge", "Outer.Edge")]
    public void AMemberIsNamedAfterTheTypesThatHoldIt(string name, string expected)
    {
        const string source = """
            sealed class Outer<T> where T : struct
            {
                readonly record struct Edge(int A)
                {
                    public int Inside() => A;
                }
                int Beside()
                {
                    static int Local() => 1;
                }
                int After => 2;
            }
            static class Second
            {
                static int Other;
            }
            """;
        var tree = CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(expected, MemberAt(WordAt(Location.Create(tree, new(source.IndexOf(name, StringComparison.Ordinal), name.Length)))));
    }
}
