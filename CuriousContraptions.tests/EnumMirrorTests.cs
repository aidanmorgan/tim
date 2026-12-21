using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using CuriousContraptions.Abstractions;
using EnumMirror;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-CAPABILITY-INSTANCES row Q1 (D2). A closed C# set that TypeScript reads reaches it only through a generator:
/// flatc for a schema enum (a set that crosses a worker or thread boundary) and tools/EnumMirror for a set marked
/// [MirroredToTypeScript]. The shipped JavaScript is read by running Node on the compiled modules, so a member missing, renamed or
/// renumbered on either side (the drift that left IntegritySource out of the hand copies) fails here; WireEnumMirrorTests ties
/// each generated C# schema enum to its C# owner. No TypeScript source may declare such a set by hand. The generator refuses
/// what it cannot mirror exactly instead of guessing.</summary>
public sealed class EnumMirrorTests
{
    private const string MirroredModule = ".runtime-build/tools/e2e/.enums/mirrored.js";
    private const string WireModule = ".runtime-build/tools/e2e/.wire/curious-contraptions/wire.js";

    [Fact]
    public void EachSchemaEnumInTheShippedJavaScriptHasExactlyItsGeneratedCSharpMembers()
    {
        var generated = typeof(Wire.CommandKind).Assembly.GetTypes()
            .Where(type => type.IsEnum && type.Namespace == typeof(Wire.CommandKind).Namespace)
            .ToDictionary(type => type.Name, StringComparer.Ordinal);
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
    public void NoTypeScriptSourceHandDeclaresAnEnumNamedLikeACSharpOrSchemaEnum()
    {
        var reserved = CSharpEnumNames().Union(SchemaEnumNames()).ToHashSet(StringComparer.Ordinal);
        Assert.Contains("ClockProbeOutcome", reserved);   // a generator set, reflected
        Assert.Contains("CrossingKind", reserved);        // a C#-only set in CuriousContraptions.Core, reflected
        Assert.Contains("CommandKind", reserved);         // a schema set, parsed
        var hits = TrackedTypeScript().SelectMany(path => HandMirrors(File.ReadAllText(Path.Combine(twodog.Engine.ResolveProjectDir(), path)), reserved)
            .Select(name => $"{path}: {name}")).ToArray();
        Assert.Empty(hits);

        // Controls: the old hand copy (no IntegritySource) is refused in each declaration form; a TypeScript-only set stays legal.
        Assert.Equal(["ActivationNodeKind", "ClockProbeOutcome", "PortRole"], HandMirrors(
            "export enum ActivationNodeKind { ContactSource = 1, PhysicalRequest = 11 }\n  export const enum ClockProbeOutcome { Accepted }\n" +
            "declare enum PortRole { Tie = 9 }\nenum Phase { waiting }\n// enum WorkshopRejection { None }\n", reserved));
    }

    private static readonly Regex EnumDeclaration = new(@"^[ \t]*(?:export[ \t]+)?(?:declare[ \t]+)?(?:const[ \t]+)?enum[ \t]+(\w+)", RegexOptions.Multiline);
    private static readonly Regex SchemaEnum = new(@"^[ \t]*enum[ \t]+(\w+)", RegexOptions.Multiline);

    private static string[] HandMirrors(string source, IReadOnlySet<string> reserved) =>
        [.. EnumDeclaration.Matches(source).Select(match => match.Groups[1].Value).Where(reserved.Contains).Order(StringComparer.Ordinal)];

    // Every enum in the built game assemblies beside this test (CuriousContraptions.dll and CuriousContraptions.*.dll): the
    // output directory, not the compiler's emitted references, which omit a referenced project whose types no test names.
    private static IEnumerable<string> CSharpEnumNames() =>
        Directory.EnumerateFiles(AppContext.BaseDirectory, "CuriousContraptions*.dll")
            .Where(path => !string.Equals(path, typeof(EnumMirrorTests).Assembly.Location, StringComparison.Ordinal))
            .Select(path => Assembly.Load(AssemblyName.GetAssemblyName(path)))
            .SelectMany(LoadableTypes).Where(type => type.IsEnum).Select(type => type.Name);

    private static IEnumerable<Type> LoadableTypes(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException partial) { return partial.Types.OfType<Type>(); }
    }

    private static IEnumerable<string> SchemaEnumNames() =>
        Directory.EnumerateFiles(Path.Combine(twodog.Engine.ResolveProjectDir(), "schemas"), "*.fbs")
            .SelectMany(path => SchemaEnum.Matches(File.ReadAllText(path)).Select(match => match.Groups[1].Value));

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
    public void EachGeneratedEnumInTheShippedJavaScriptHasExactlyItsCSharpOwnersMembers()
    {
        var owners = typeof(MirroredToTypeScriptAttribute).Assembly.GetTypes()
            .Where(type => type.IsEnum && type.IsDefined(typeof(MirroredToTypeScriptAttribute), false))
            .ToDictionary(type => type.Name, StringComparer.Ordinal);
        // E8 classifies two generator sets, and the merge with main added CommittedReadAdmission (run log E14); a marked set lost from
        // the source would leave TypeScript without it.
        Assert.Equal(["ClockProbeOutcome", "CommittedReadAdmission", "PresentationQuality"], owners.Keys.Order(StringComparer.Ordinal));
        var shipped = EnumObjects(MirroredModule);
        Assert.Equal(owners.Keys.Order(StringComparer.Ordinal), shipped.Keys.Order(StringComparer.Ordinal));
        foreach (var (name, type) in owners)
            Assert.Equal(Members(type), shipped[name].OrderBy(member => member.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void TheGeneratorWritesEveryMemberValueOfEachMarkedEnumAndSkipsUnmarkedOnes()
    {
        var text = MirroredEnumGenerator.Generate([new("a.cs", """
            namespace N;
            [MirroredToTypeScript] public enum Implicit { First, Second, Third }
            [CuriousContraptions.Abstractions.MirroredToTypeScriptAttribute] public enum Explicit { Low = 2, Next, Flag = 1 << 4, Below = -3 }
            public enum Unmarked { Hidden }
            """)]);
        Assert.Contains("export const enum Implicit {\n    First = 0,\n    Second = 1,\n    Third = 2,\n}\n", text, StringComparison.Ordinal);
        Assert.Contains("export const enum Explicit {\n    Low = 2,\n    Next = 3,\n    Flag = 16,\n    Below = -3,\n}\n", text, StringComparison.Ordinal);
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

    [Fact]
    public void TheGeneratorRefusesASetMarkedTwiceAndAnInputWithNoMarkedSet()
    {
        static MirrorSource Marked(string path) => new(path, "[MirroredToTypeScript] public enum Twice { One }");
        var twice = Assert.Throws<MirrorRefusedException>(() => MirroredEnumGenerator.Generate([Marked("a.cs"), Marked("b.cs")]));
        Assert.Contains("Twice is marked in both a.cs and b.cs", twice.Message, StringComparison.Ordinal);
        Assert.Throws<MirrorRefusedException>(() => MirroredEnumGenerator.Generate([new("c.cs", "public enum Plain { One }")]));
    }

    internal static IEnumerable<KeyValuePair<string, long>> Members(Type type) =>
        Enum.GetNames(type).Select(name => KeyValuePair.Create(name, Convert.ToInt64(Enum.Parse(type, name), CultureInfo.InvariantCulture)))
            .OrderBy(member => member.Key, StringComparer.Ordinal);

    /// <summary>Every exported enum object of a compiled module, as name to member to value, read by Node.</summary>
    internal static Dictionary<string, Dictionary<string, long>> EnumObjects(string relativeModule)
    {
        var path = Path.Combine(twodog.Engine.ResolveProjectDir(), relativeModule);
        Assert.True(File.Exists(path), $"{relativeModule} is missing; the solution build compiles it.");
        var start = new ProcessStartInfo("node") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in new[] { "--input-type=module", "-e", EnumObjectScript, new Uri(path).AbsoluteUri }) start.ArgumentList.Add(argument);
        using var node = Process.Start(start) ?? throw new InvalidOperationException("Node could not be started; reading the shipped enums needs it.");
        var stdout = node.StandardOutput.ReadToEndAsync();
        var stderr = node.StandardError.ReadToEndAsync();
        Assert.True(node.WaitForExit(30_000), $"Node did not read {relativeModule} within 30 s.");
        Assert.True(node.ExitCode == 0, $"Node could not read {relativeModule} ({node.ExitCode}): {stderr.Result}");
        return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, long>>>(stdout.Result)
            ?? throw new InvalidOperationException($"Node returned no enums for {relativeModule}.");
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
}
