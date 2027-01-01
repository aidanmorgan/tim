using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace CuriousContraptions.E2eRunner.Tests;

/// <summary>The typed timing declaration against the real tree (AC2 (a)-(f)), plus the audit table the reviewer checks.</summary>
public sealed partial class TimingDeclarationTests(ITestOutputHelper output)
{
    private static readonly Dictionary<SuiteId, IReadOnlyList<TimingHit>> Hits = SuiteCatalogue.All.ToDictionary(
        declaration => declaration.Id, declaration => TimingDetector.ScanSuite(TestRepository.Root, SuiteCatalogue.RelativePath(declaration.Id)));

    private static void AssertNone(IEnumerable<string> violations)
    {
        var all = violations.ToArray();
        if (all.Length > 0) Assert.Fail($"{all.Length} timing declaration violation(s):\n" + string.Join('\n', all));
    }

    [Fact]
    public async Task CatalogueAndSuiteFilesAreABijection()
    {
        var files = (await TestRepository.ListFilesAsync("tools/e2e")).Where(SuiteCatalogue.IsSuitePath).ToArray();
        var declared = SuiteCatalogue.All.Select(declaration => SuiteCatalogue.RelativePath(declaration.Id)).ToArray();
        AssertNone(files.Except(declared).Select(file => $"{file}: undeclared suite (add a SuiteId and a catalogue entry)")
            .Concat(declared.Except(files).Select(file => $"{file}: declared but missing"))
            .Concat(Enum.GetValues<SuiteId>().Where(id => SuiteCatalogue.All.Count(declaration => declaration.Id == id) != 1)
                .Select(id => $"{id}: declared {SuiteCatalogue.All.Count(declaration => declaration.Id == id)} times")));
    }

    [Fact]
    public void ParallelSuitesHaveNoTimingDetectorHit() =>
        AssertNone(SuiteCatalogue.All.Where(declaration => declaration.Timing == SuiteTiming.Parallel)
            .SelectMany(declaration => Hits[declaration.Id].Where(hit => TimingDetector.ReasonFor(hit.Rule) is not null)
                .Select(hit => $"{SuiteCatalogue.FileName(declaration.Id)} is Parallel but {hit}")));

    [Fact]
    public void NoSuiteUsesUnscannableCode() =>
        AssertNone(Hits.SelectMany(entry => entry.Value.Where(hit => hit.Rule == TimingRule.UnscannableCode)
            .Select(hit => $"{SuiteCatalogue.FileName(entry.Key)}: {hit}")));

    [Theory]
    [InlineData("tools/e2e/cat-017.test.ts")]
    [InlineData("tools/e2e/cat-023b.test.ts")]
    public void OwnerNamedSuitesAreSerialAlone(string path)
    {
        var declaration = SuiteCatalogue.Get(SuiteCatalogue.TryParsePath(path)!.Value);
        Assert.Equal(SuiteTiming.SerialAlone, declaration.Timing);
        Assert.Contains(declaration.Reasons, reason => reason.Reason == TimingReason.OwnerNamed);
    }

    [Fact]
    public void EverySerialAloneSuiteIsJustified()
    {
        var violations = new List<string>();
        foreach (var declaration in SuiteCatalogue.All)
        {
            var name = SuiteCatalogue.FileName(declaration.Id);
            var lines = TestRepository.Read(SuiteCatalogue.RelativePath(declaration.Id)).Split('\n').Length;
            var detected = Hits[declaration.Id].Select(hit => TimingDetector.ReasonFor(hit.Rule)).OfType<TimingReason>().ToHashSet();
            var declared = declaration.Reasons.Select(reason => reason.Reason).ToHashSet();
            if (declaration.Timing == SuiteTiming.Parallel)
            {
                if (declaration.Reasons.Count > 0) violations.Add($"{name}: Parallel with timing reasons");
                continue;
            }
            // SerialAlone is the default (a suite runs alone unless the catalogue marks it Parallel), so a reason is optional; a declared
            // reason must be justified, cite a line in the file, and (for the mechanical rules) be backed by a detector hit.
            foreach (var reason in declaration.Reasons)
            {
                if (string.IsNullOrWhiteSpace(reason.Justification)) violations.Add($"{name}: {reason.Reason} has no justification");
                if (reason.Line < 1 || reason.Line > lines) violations.Add($"{name}: {reason.Reason} cites line {reason.Line} outside the file");
            }
            violations.AddRange(declared.Where(reason => reason is not (TimingReason.AssertsWallClockRate or TimingReason.OwnerNamed))
                .Except(detected).Select(reason => $"{name}: declares {reason} but the detector finds no such rule hit"));
        }
        AssertNone(violations);
    }

    [GeneratedRegex(@"\b(selectTool|stackUnderLiftedBall|selectLevel)\s*\(")]
    private static partial Regex PlacingCall();
    [GeneratedRegex(@"['""`]([^'""`]*)['""`]")]
    private static partial Regex StringLiteral();
    [GeneratedRegex(@"\b(ToolKind|WorkshopLevel)\.(\w+)\b")]
    private static partial Regex DriverMember();
    [GeneratedRegex(@"\b(ToolKind|WorkshopLevel)\s+as\s+\w+")]
    private static partial Regex RenamedEnum();
    [GeneratedRegex(@"export enum (\w+) \{([^}]*)\}")]
    private static partial Regex ExportedEnum();
    [GeneratedRegex(@"(\w+)\s*=\s*'([^']*)'")]
    private static partial Regex EnumMember();
    [GeneratedRegex(@"\.\s*([A-Za-z]\w*)\s*\(")]
    private static partial Regex MethodCall();

    /// <summary>The members of one enum of the driver, as its source declares them, with their texts.</summary>
    private static Dictionary<string, string> DriverEnum(string name)
    {
        var declaration = ExportedEnum().Matches(TestRepository.Read("tools/e2e/workshop-driver.ts")).SingleOrDefault(found => found.Groups[1].Value == name);
        Assert.True(declaration is not null, $"workshop-driver.ts declares no enum {name}");
        return EnumMember().Matches(declaration.Groups[2].Value).ToDictionary(member => member.Groups[1].Value, member => member.Groups[2].Value);
    }

    /// <summary>The comparison below finds the driver's enums by their names, so a suite that gives one another name would go uncompared.</summary>
    private static IEnumerable<string> RenamedEnums(string name, ScannedSource source) => RenamedEnum().Matches(source.Code)
        .Select(renamed => $"{name}:{source.LineOf(renamed.Index)} renames {renamed.Groups[1].Value}; import it by its own name");

    [Theory]
    [InlineData("import { ToolKind as Kind } from './workshop-driver.ts';", "suite:1 renames ToolKind; import it by its own name")]
    [InlineData("import {\n    WorkshopDriver,\n    WorkshopLevel\n        as Level,\n} from './workshop-driver.ts';", "suite:3 renames WorkshopLevel; import it by its own name")]
    [InlineData("import { ToolKind, WorkshopDriver as Driver } from './workshop-driver.ts'; // ToolKind as Kind", null)]
    public void ASuiteMustNotRenameAnEnumOfTheDriver(string text, string? violation) =>
        Assert.Equal(violation is null ? [] : [violation], RenamedEnums("suite", new ScannedSource(text)));

    [Fact]
    public void LiteralPlacementsAndLevelsAreDeclared()
    {
        var tools = DriverEnum(DriverVocabulary.ToolEnum);
        var levels = DriverEnum(DriverVocabulary.LevelEnum);
        int placements = 0, selections = 0;
        var violations = new List<string>();
        foreach (var declaration in SuiteCatalogue.All)
        {
            var name = SuiteCatalogue.FileName(declaration.Id);
            var source = new ScannedSource(TestRepository.Read(SuiteCatalogue.RelativePath(declaration.Id)));
            violations.AddRange(RenamedEnums(name, source));
            foreach (Match call in PlacingCall().Matches(source.Code))
            {
                var open = call.Index + call.Length - 1;
                var close = open;
                for (var depth = 0; close < source.Code.Length; close++)
                    if (source.Code[close] == '(') depth++;
                    else if (source.Code[close] == ')' && --depth == 0) break;
                var at = $"{name}:{source.LineOf(call.Index)}";
                var choosesLevel = call.Groups[1].Value == DriverVocabulary.LevelMethod;
                // A text would pass by the comparison below, and no check in the build refuses it in a suite.
                violations.AddRange(StringLiteral().Matches(source.Original[open..close]).Where(literal => source.IsCode(open + literal.Index))
                    .Select(literal => $"{at} passes the text {literal.Value} to {call.Groups[1].Value}; use the driver's enum"));
                foreach (Match member in DriverMember().Matches(source.Code[open..close]))
                {
                    var wanted = choosesLevel ? DriverVocabulary.LevelEnum : DriverVocabulary.ToolEnum;
                    if (member.Groups[1].Value != wanted || !(choosesLevel ? levels : tools).TryGetValue(member.Groups[2].Value, out var value))
                        violations.Add($"{at} passes {member.Value}, which is no member of {wanted}");
                    else if (choosesLevel)
                    {
                        selections++;
                        if (new LevelId(value) != LevelId.FreeWorkshop && !declaration.Levels.Contains(new LevelId(value)))
                            violations.Add($"{at} selects level {value}, not declared in Levels");
                    }
                    else
                    {
                        placements++;
                        if (!DriverVocabulary.ToolKinds.TryGetValue(value, out var part)) violations.Add($"{at} selects unknown tool kind '{value}'");
                        else if (declaration.Scope != PlacementScope.EveryPalettePart && !declaration.Places.Contains(part))
                            violations.Add($"{at} places {part}, not declared in Places");
                    }
                }
            }
            foreach (Match call in MethodCall().Matches(source.Code))
                if (DriverVocabulary.MethodAreas.TryGetValue(call.Groups[1].Value, out var area) && !declaration.Areas.Contains(area))
                    violations.Add($"{name}:{source.LineOf(call.Index)} calls {call.Groups[1].Value} ({area}), not declared in Areas");
        }
        AssertNone(violations.Distinct());
        // Without these two, a new way to write the calls would leave nothing to compare, and the test would pass.
        Assert.True(placements > 0, "no suite names a part in a placing call: the patterns above no longer fit the suites");
        Assert.True(selections > 0, "no suite names a level in selectLevel: the patterns above no longer fit the suites");
    }

    [Fact]
    public void DeclaredLevelsExist()
    {
        using var document = JsonDocument.Parse(TestRepository.Read("content/puzzles.json"));
        var levels = document.RootElement.EnumerateArray().Select(level => new LevelId(level.GetProperty("id").GetString()!)).Append(LevelId.FreeWorkshop).ToHashSet();
        AssertNone(SuiteCatalogue.All.SelectMany(declaration => declaration.Levels.Where(level => !levels.Contains(level))
            .Select(level => $"{SuiteCatalogue.FileName(declaration.Id)} declares unknown level {level}")));
    }

    [Fact]
    public void ElementPackagesMatchDirectoriesAndBundle()
    {
        var directories = Directory.EnumerateDirectories(Path.Combine(TestRepository.Root, "elements")).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal);
        var context = new ImpactContext(TestRepository.Root, _ => Task.FromResult<string?>(null));
        Assert.NotNull(context.Packages);
        Assert.Equal(directories, context.Packages.Keys.Order(StringComparer.Ordinal));
        var bundle = ImpactContext.BundleElements(TestRepository.Read(ImpactContext.BundlePath));
        Assert.NotNull(bundle);
        Assert.Equal(bundle.Select(element => element.Part).Order(), context.Packages.Values.Order());
    }

    [Fact]
    public void AuditTableCoversEverySuite()
    {
        var rows = SuiteCatalogue.All.Select(declaration =>
            $"| {SuiteCatalogue.FileName(declaration.Id)} | {declaration.Timing} | " +
            $"{string.Join("<br>", Hits[declaration.Id].Select(hit => $"{hit.Rule} {hit.File}:{hit.Line}"))} | " +
            $"{string.Join("<br>", declaration.Reasons.Select(reason => $"{reason.Reason} :{reason.Line}"))} | " +
            $"{declaration.Primary?.Value ?? "-"} | {(declaration.Scope == PlacementScope.EveryPalettePart ? "every palette part" : string.Join(",", declaration.Places.Order()))} | " +
            $"{string.Join(",", declaration.Levels.Select(level => level.Value).Order(StringComparer.Ordinal))} | {string.Join(",", declaration.Wires.Order())} | " +
            $"{string.Join(",", declaration.Areas.Order())} |").ToArray();
        output.WriteLine("| Suite | Timing | Rule hits (file:line) | Declared reasons (:line) | Primary | Places | Levels | Wires | Areas |");
        output.WriteLine("|---|---|---|---|---|---|---|---|---|");
        foreach (var row in rows) output.WriteLine(row);
        Assert.Equal(Enum.GetValues<SuiteId>().Length, rows.Length);
    }
}
