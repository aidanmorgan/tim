using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using EnumMirror;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-CAPABILITY-INSTANCES row Q1 (D2). A closed C# set that TypeScript reads reaches it only through a generator:
/// flatc for a schema enum (a set that crosses a worker or thread boundary) and tools/EnumMirror for a set marked
/// [MirroredToTypeScript]; tools/EnumMirror also writes each schema enum's name and value tables for code that must name or list
/// members. The shipped JavaScript is read by running Node on the compiled modules, so a member missing, renamed or renumbered on
/// either side (the drift that left IntegritySource out of the hand copies) fails here; WireEnumMirrorTests ties each generated C#
/// schema enum to its C# owner. No TypeScript source may declare such a set by hand, as an enum or as a table of its members'
/// numbers, and no shipped module may import a generated or tool module at run time. The generator refuses what it cannot mirror
/// exactly instead of guessing.</summary>
public sealed class EnumMirrorTests
{
    private const string MirroredModule = ".runtime-build/tools/e2e/.enums/mirrored.js";
    private const string SchemaTableModule = ".runtime-build/tools/e2e/.enums/schema-tables.js";
    private const string WireModule = ".runtime-build/tools/e2e/.wire/curious-contraptions/wire.js";

    // The attribute is internal to Abstractions, so only reflection names it here.
    private static readonly Type MirrorAttribute = typeof(CuriousContraptions.Gpu.WorkshopRuntimeRole).Assembly
        .GetType("CuriousContraptions.Abstractions.MirroredToTypeScriptAttribute", throwOnError: true)!;

    [Fact]
    public void EachSchemaEnumInTheShippedJavaScriptHasExactlyItsGeneratedCSharpMembers()
    {
        var generated = SchemaEnums();
        var shipped = EnumObjects(WireModule);
        Assert.Equal(generated.Keys.Order(StringComparer.Ordinal), shipped.Keys.Order(StringComparer.Ordinal));
        foreach (var (name, type) in generated)
            Assert.Equal(Members(type), shipped[name].OrderBy(member => member.Key, StringComparer.Ordinal));
        // The members the hand copies had lost are in what ships (failure: a mirror missing IntegritySource).
        Assert.Contains("IntegritySource", shipped["ActivationNodeKind"].Keys);
        Assert.Contains("Integrity", shipped["ActivationOccurrenceKind"].Keys);
        Assert.Contains("IntegrityBroken", shipped["WorkshopGoalKind"].Keys);
    }

    [Fact]
    public void EachSchemaEnumsGeneratedTablesNameAndListExactlyItsMembers()
    {
        var generated = SchemaEnums();
        using var tables = JsonDocument.Parse(ModuleJson(SchemaTableModule));
        // Exactly two tables per schema enum and nothing else (failure: a set left without tables, or a stray export).
        Assert.Equal(generated.Keys.SelectMany(name => new[] { name + "Names", name + "Values" }).Order(StringComparer.Ordinal),
            tables.RootElement.EnumerateObject().Select(export => export.Name).Order(StringComparer.Ordinal));
        foreach (var (name, type) in generated)
        {
            var names = tables.RootElement.GetProperty(name + "Names").EnumerateObject()
                .Select(entry => KeyValuePair.Create(entry.Value.GetString()!, long.Parse(entry.Name, CultureInfo.InvariantCulture)))
                .OrderBy(member => member.Key, StringComparer.Ordinal);
            Assert.Equal(Members(type), names);
            var values = tables.RootElement.GetProperty(name + "Values").EnumerateArray().Select(value => value.GetInt64()).Order();
            Assert.Equal(Members(type).Select(member => member.Value).Order(), values);
        }
    }

    [Fact]
    public void NoTypeScriptSourceHandDeclaresAnEnumOrAMemberTableOfACSharpOrSchemaEnum()
    {
        var sets = CSharpEnumSets();
        var reserved = sets.Select(set => set.Name).Union(SchemaEnumNames()).ToHashSet(StringComparer.Ordinal);
        Assert.Contains("ClockProbeOutcome", reserved);   // a generator set, reflected
        Assert.Contains("CrossingKind", reserved);        // a C#-only set in CuriousContraptions.Core, reflected
        Assert.Contains("CommandKind", reserved);         // a schema set, parsed
        var sources = TrackedTypeScript();
        // The scan reaches the shipped sources and the node and e2e tools alike.
        Assert.Contains(sources, path => path.StartsWith("CuriousContraptions.web/wwwroot/", StringComparison.Ordinal));
        Assert.Contains(sources, path => path.StartsWith("tools/runtime/", StringComparison.Ordinal));
        Assert.Contains(sources, path => path.StartsWith("tools/e2e/", StringComparison.Ordinal));
        var hits = sources.SelectMany(path =>
        {
            var text = File.ReadAllText(Path.Combine(twodog.Engine.ResolveProjectDir(), path));
            return HandMirrors(text, reserved).Select(name => $"{path}: enum {name}")
                .Concat(HandTables(text, sets).Select(name => $"{path}: a table of {name} members"));
        }).ToArray();
        Assert.True(hits.Length == 0, string.Join(Environment.NewLine, hits));

        // Controls: the old hand copy (no IntegritySource) is refused in each declaration form; a TypeScript-only set stays legal.
        Assert.Equal(["ActivationNodeKind", "ClockProbeOutcome", "PortRole"], HandMirrors(
            "export enum ActivationNodeKind { ContactSource = 1, PhysicalRequest = 11 }\n  export const enum ClockProbeOutcome { Accepted }\n" +
            "declare enum PortRole { Tie = 9 }\nenum Phase { waiting }\n// enum WorkshopRejection { None }\n", reserved));
        // Controls: the e2e socket table and the clock-ring role table this guard replaced are refused as numeric tables of two or
        // more members of one set; one member, lower-case keys and non-numeric values are not such a table.
        Assert.Contains("PortRole", HandTables("const Socket = { Supply: 7, PowerIn: 8 } as const;", sets));
        Assert.Contains("WorkshopRuntimeRole", HandTables("export const ClockRole = Object.freeze({ Browser: 1, Simulation: 2, Animation: 3 });", sets));
        Assert.Empty(HandTables("const one = { Supply: 7 }; const states = { ready: 1, backpressure: 2 }; const flags = { Supply: true, PowerIn: false };", sets));
    }

    private static readonly Regex EnumDeclaration = new(@"^[ \t]*(?:export[ \t]+)?(?:declare[ \t]+)?(?:const[ \t]+)?enum[ \t]+(\w+)", RegexOptions.Multiline);
    private static readonly Regex SchemaEnum = new(@"^[ \t]*enum[ \t]+(\w+)", RegexOptions.Multiline);
    // An object literal with no nested braces, and each `Key: number` entry in it.
    private static readonly Regex FlatObject = new(@"\{([^{}]*)\}");
    private static readonly Regex NumericEntry = new(@"(?<![\w.\]])(\w+)[ \t]*:[ \t]*-?(?:0x[0-9A-Fa-f]+|[0-9]+)\b");

    private static string[] HandMirrors(string source, IReadOnlySet<string> reserved) =>
        [.. EnumDeclaration.Matches(source).Select(match => match.Groups[1].Value).Where(reserved.Contains).Order(StringComparer.Ordinal)];

    // The sets two or more of whose members key numbers in one object literal: a hand copy of the set's values.
    private static string[] HandTables(string source, IReadOnlyList<(string Name, HashSet<string> Members)> sets) =>
        [.. FlatObject.Matches(source).SelectMany(literal =>
        {
            var keys = NumericEntry.Matches(literal.Groups[1].Value).Select(entry => entry.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
            return sets.Where(set => set.Members.Count(keys.Contains) >= 2).Select(set => set.Name);
        }).Distinct().Order(StringComparer.Ordinal)];

    // Every enum in the built game assemblies beside this test (CuriousContraptions.dll and CuriousContraptions.*.dll, the generated
    // schema enums included): the output directory, not the compiler's emitted references, which omit a referenced project whose
    // types no test names.
    private static List<(string Name, HashSet<string> Members)> CSharpEnumSets() =>
        [.. Directory.EnumerateFiles(AppContext.BaseDirectory, "CuriousContraptions*.dll")
            .Where(path => !string.Equals(path, typeof(EnumMirrorTests).Assembly.Location, StringComparison.Ordinal))
            .Select(path => Assembly.Load(AssemblyName.GetAssemblyName(path)))
            .SelectMany(LoadableTypes).Where(type => type.IsEnum)
            .Select(type => (type.Name, Enum.GetNames(type).ToHashSet(StringComparer.Ordinal)))];

    private static IEnumerable<Type> LoadableTypes(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException partial) { return partial.Types.OfType<Type>(); }
    }

    private static IEnumerable<string> SchemaEnumNames() =>
        Directory.EnumerateFiles(Path.Combine(twodog.Engine.ResolveProjectDir(), "schemas"), "*.fbs")
            .SelectMany(path => SchemaEnum.Matches(File.ReadAllText(path)).Select(match => match.Groups[1].Value));

    private static Dictionary<string, Type> SchemaEnums() =>
        typeof(Wire.CommandKind).Assembly.GetTypes()
            .Where(type => type.IsEnum && type.Namespace == typeof(Wire.CommandKind).Namespace)
            .ToDictionary(type => type.Name, StringComparer.Ordinal);

    // Every tracked TypeScript source; generated trees (.wire, .enums) and node_modules are not tracked.
    private static string[] TrackedTypeScript()
    {
        var start = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            WorkingDirectory = twodog.Engine.ResolveProjectDir() };
        foreach (var argument in new[] { "ls-files", "-z", "--", "*.ts" }) start.ArgumentList.Add(argument);
        using var git = Process.Start(start) ?? throw new InvalidOperationException("git could not be started; listing TypeScript sources needs it.");
        var stdout = git.StandardOutput.ReadToEndAsync();
        var stderr = git.StandardError.ReadToEndAsync();
        Assert.True(git.WaitForExit(30_000), "git ls-files did not finish within 30 s.");
        Assert.True(git.ExitCode == 0, $"git ls-files failed ({git.ExitCode}): {stderr.Result}");
        var files = stdout.Result.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Where(path => !path.EndsWith(".d.ts", StringComparison.Ordinal) && !path.StartsWith("_bmad", StringComparison.Ordinal)).ToArray();
        Assert.Contains("CuriousContraptions.web/wwwroot/workshop-observation.ts", files);
        return files;
    }

    [Fact]
    public void NoShippedModuleImportsAGeneratedOrToolModuleAtRunTime()
    {
        var root = Path.Combine(twodog.Engine.ResolveProjectDir(), ".runtime-build");
        var shipped = Directory.EnumerateDirectories(root, "CuriousContraptions.*")
            .SelectMany(directory => Directory.EnumerateFiles(directory, "*.js", SearchOption.AllDirectories))
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/')).Order(StringComparer.Ordinal).ToArray();
        // The scan covers the main-thread client and both workers (failure: an empty or misplaced output passing vacuously).
        Assert.Contains("CuriousContraptions.web/wwwroot/workshop-client.js", shipped);
        Assert.Contains("CuriousContraptions.Simulation/wwwroot/worker.js", shipped);
        Assert.Contains("CuriousContraptions.Animation.Worker/wwwroot/worker.js", shipped);
        var hits = shipped.SelectMany(path => ToolImports(File.ReadAllText(Path.Combine(root, path))).Select(specifier => $"{path}: {specifier}")).ToArray();
        Assert.Empty(hits);

        // Controls: each import form naming a generated or tool module is found; a sibling shipped module is not.
        Assert.Equal(["../../tools/e2e/.enums/mirrored.js", "../../tools/e2e/.wire/curious-contraptions/wire.js", "../tools/runtime/x.js", "./.wire/y.js"],
            ToolImports("import { A } from '../../tools/e2e/.wire/curious-contraptions/wire.js';\nexport { B } from \"../../tools/e2e/.enums/mirrored.js\";\n" +
                "import '../tools/runtime/x.js';\nconst late = await import('./.wire/y.js');\nimport { PoseReader } from './pose-ring.js';\n").Order(StringComparer.Ordinal));
    }

    private static readonly Regex ImportSpecifier = new(@"(?:\bfrom|\bimport)\s*\(?\s*(['""])([^'""]+)\1");

    private static IEnumerable<string> ToolImports(string module) =>
        ImportSpecifier.Matches(module).Select(match => match.Groups[2].Value)
            .Where(specifier => specifier.Contains("tools/", StringComparison.Ordinal) || specifier.Contains(".wire/", StringComparison.Ordinal)
                || specifier.Contains(".enums/", StringComparison.Ordinal));

    [Fact]
    public void EachGeneratedEnumInTheShippedJavaScriptHasExactlyItsCSharpOwnersMembers()
    {
        var owners = MirrorAttribute.Assembly.GetTypes()
            .Where(type => type.IsEnum && type.IsDefined(MirrorAttribute, false))
            .ToDictionary(type => type.Name, StringComparer.Ordinal);
        // E8 classifies two generator sets, the merge with main added CommittedReadAdmission (run log E14), the B2a review repair
        // added WorkshopTransportState (run log E23) and its third round the three observation sets workshop-observation.ts used to
        // copy by hand (run log E24); a marked set lost from the source would leave TypeScript without it.
        Assert.Equal(["ClockProbeOutcome", "CommittedReadAdmission", "PresentationQuality", "WorkshopDiagnosticCategory",
                "WorkshopObservationQuery", "WorkshopObservationRefusal", "WorkshopTransportState"],
            owners.Keys.Order(StringComparer.Ordinal));
        var shipped = EnumObjects(MirroredModule);
        Assert.Equal(owners.Keys.Order(StringComparer.Ordinal), shipped.Keys.Order(StringComparer.Ordinal));
        foreach (var (name, type) in owners)
            Assert.Equal(Members(type), shipped[name].OrderBy(member => member.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void OnlyAbstractionsCanMarkASetForTheGenerator()
    {
        // The generator reads Abstractions source only, so the attribute is internal there and visible to no other assembly: an
        // enum marked in another project does not compile, instead of compiling and never reaching TypeScript.
        Assert.False(MirrorAttribute.IsPublic);
        Assert.Empty(MirrorAttribute.Assembly.GetCustomAttributes<InternalsVisibleToAttribute>());
    }

    [Fact]
    public void TheGeneratorWritesEveryMemberValueOfEachMarkedEnumAndSkipsUnmarkedOnes()
    {
        var text = MirroredEnumGenerator.Generate([new("a.cs", """
            namespace N;
            #region Sets
            [MirroredToTypeScript] public enum Implicit { First, Second, Third }
            [CuriousContraptions.Abstractions.MirroredToTypeScriptAttribute] public enum Explicit { Low = 2, Next, Flag = 1 << 4, Below = -3 }
            [MirroredToTypeScript] public enum Wide : uint { High = 1u << 31, Top = 4294967295 }
            [MirroredToTypeScript] public enum Large : System.UInt64 { Edge = 1UL << 52 }
            #endregion
            public enum Unmarked { Hidden }
            """)]);
        Assert.Contains("export const enum Implicit {\n    First = 0,\n    Second = 1,\n    Third = 2,\n}\n", text, StringComparison.Ordinal);
        Assert.Contains("export const enum Explicit {\n    Low = 2,\n    Next = 3,\n    Flag = 16,\n    Below = -3,\n}\n", text, StringComparison.Ordinal);
        // A uint shift into the top bit stays positive, as C# evaluates it; a directive outside the members is not refused.
        Assert.Contains("export const enum Wide {\n    High = 2147483648,\n    Top = 4294967295,\n}\n", text, StringComparison.Ordinal);
        Assert.Contains("export const enum Large {\n    Edge = 4503599627370496,\n}\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Unmarked", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("A = B")]              // another member
    [InlineData("A = 1 + 1")]          // arithmetic other than a shift
    [InlineData("A = (int)Other.X")]   // a cast of a foreign constant
    public void TheGeneratorRefusesAnInitializerItCannotEvaluateExactly(string member)
    {
        var refusal = Assert.Throws<MirrorRefusedException>(() =>
            MirroredEnumGenerator.Generate([new("bad.cs", $"[MirroredToTypeScript] public enum Bad {{ B = 1, {member} }}")]));
        Assert.Contains("Bad.A (bad.cs)", refusal.Message, StringComparison.Ordinal);
    }

    // Each value C# would wrap, sign-change or reject, or that a JavaScript number cannot hold, is refused, not written wrongly.
    [Theory]
    [InlineData("public enum Bad { A = 1 << 31 }", "which C#'s int cannot hold")]                      // an int shift into the sign bit
    [InlineData("public enum Bad : uint { A = 1 << 32 }", "outside 0 to 31")]                          // C# masks the count to 0
    [InlineData("public enum Bad : long { A = 1L << 64 }", "outside 0 to 63")]
    [InlineData("public enum Bad : byte { B = 255, A }", "256 is outside the underlying type byte")]    // implicit overflow
    [InlineData("public enum Bad : sbyte { A = 200 }", "200 is outside the underlying type sbyte")]
    [InlineData("public enum Bad : long { A = 1L << 60 }", "beyond 2^53 - 1")]
    public void TheGeneratorRefusesAValueItCannotMirrorExactly(string declaration, string reason)
    {
        var refusal = Assert.Throws<MirrorRefusedException>(() =>
            MirroredEnumGenerator.Generate([new("bad.cs", "[MirroredToTypeScript] " + declaration)]));
        Assert.Contains("Bad.A (bad.cs)", refusal.Message, StringComparison.Ordinal);
        Assert.Contains(reason, refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheGeneratorRefusesADirectiveAmongTheMembers()
    {
        var refusal = Assert.Throws<MirrorRefusedException>(() => MirroredEnumGenerator.Generate([new("bad.cs", """
            [MirroredToTypeScript] public enum Bad
            {
                A = 1,
            #if DEBUG
                B = 2,
            #endif
            }
            """)]));
        Assert.Contains("Bad (bad.cs) has a preprocessor directive among its members", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheGeneratorRefusesASetMarkedTwiceAndAnInputWithNoMarkedSet()
    {
        static MirrorSource Marked(string path) => new(path, "[MirroredToTypeScript] public enum Twice { One }");
        var twice = Assert.Throws<MirrorRefusedException>(() => MirroredEnumGenerator.Generate([Marked("a.cs"), Marked("b.cs")]));
        Assert.Contains("Twice is marked in both a.cs and b.cs", twice.Message, StringComparison.Ordinal);
        Assert.Throws<MirrorRefusedException>(() => MirroredEnumGenerator.Generate([new("c.cs", "public enum Plain { One }")]));
    }

    [Fact]
    public void TheSchemaTablesNameEveryFlatcMemberAndRefuseAnyOtherBody()
    {
        var text = SchemaEnumTables.Generate([
            new("wire/phase.ts", "// generated\n\nexport const enum Phase {\n  Ready = 0,\n  Done = 2\n}\n"),
            new("wire/record.ts", "export class Record { kind(): number { return 0; } }\n")], "../wire.js");
        Assert.Contains("import {\n    Phase,\n} from '../wire.js';\n", text, StringComparison.Ordinal);
        Assert.Contains("export const PhaseNames: Readonly<Record<Phase, string>> = {\n    [Phase.Ready]: 'Ready',\n    [Phase.Done]: 'Done',\n};\n", text, StringComparison.Ordinal);
        Assert.Contains("export const PhaseValues: readonly Phase[] = [\n    Phase.Ready,\n    Phase.Done,\n];\n", text, StringComparison.Ordinal);

        var shifted = Assert.Throws<MirrorRefusedException>(() => SchemaEnumTables.Generate(
            [new("wire/bad.ts", "export const enum Bad {\n  A = 1 << 2\n}\n")], "../wire.js"));
        Assert.Contains("Bad (wire/bad.ts): `A = 1 << 2` is not a flatc member line", shifted.Message, StringComparison.Ordinal);
        Assert.Throws<MirrorRefusedException>(() => SchemaEnumTables.Generate([new("wire/none.ts", "export class None {}\n")], "../wire.js"));
    }

    internal static IEnumerable<KeyValuePair<string, long>> Members(Type type) =>
        Enum.GetNames(type).Select(name => KeyValuePair.Create(name, Convert.ToInt64(Enum.Parse(type, name), CultureInfo.InvariantCulture)))
            .OrderBy(member => member.Key, StringComparer.Ordinal);

    /// <summary>Every exported enum object of a compiled module, as name to member to value, read by Node.</summary>
    internal static Dictionary<string, Dictionary<string, long>> EnumObjects(string relativeModule) =>
        JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, long>>>(RunNode(relativeModule, EnumObjectScript))
            ?? throw new InvalidOperationException($"Node returned no enums for {relativeModule}.");

    /// <summary>Every export of a compiled module as JSON, read by Node.</summary>
    private static string ModuleJson(string relativeModule) => RunNode(relativeModule, ModuleJsonScript);

    private static string RunNode(string relativeModule, string script)
    {
        var path = Path.Combine(twodog.Engine.ResolveProjectDir(), relativeModule);
        Assert.True(File.Exists(path), $"{relativeModule} is missing; the solution build compiles it.");
        var start = new ProcessStartInfo("node") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in new[] { "--input-type=module", "-e", script, new Uri(path).AbsoluteUri }) start.ArgumentList.Add(argument);
        using var node = Process.Start(start) ?? throw new InvalidOperationException("Node could not be started; reading the shipped enums needs it.");
        var stdout = node.StandardOutput.ReadToEndAsync();
        var stderr = node.StandardError.ReadToEndAsync();
        Assert.True(node.WaitForExit(30_000), $"Node did not read {relativeModule} within 30 s.");
        Assert.True(node.ExitCode == 0, $"Node could not read {relativeModule} ({node.ExitCode}): {stderr.Result}");
        return stdout.Result;
    }

    // TypeScript's numeric enum object also maps each value back to its name; only the name-to-value entries are members.
    private const string EnumObjectScript = """
        const module = await import(process.argv[1]);
        const enums = {};
        for (const [name, value] of Object.entries(module))
            if (typeof value === 'object' && value !== null)
                enums[name] = Object.fromEntries(Object.entries(value).filter(([, member]) => typeof member === 'number'));
        process.stdout.write(JSON.stringify(enums));
        """;

    private const string ModuleJsonScript = """
        const module = await import(process.argv[1]);
        process.stdout.write(JSON.stringify(Object.fromEntries(Object.entries(module))));
        """;
}
