using System.Text.Json;
using Xunit;

namespace CuriousContraptions.E2eRunner.Tests;

/// <summary>The check for unused code (tools/lint/unused-code.ts) with the real knip and the project's own configuration, on a small project
/// that is no Git repository, as the commit hook's copy of the tree is none.</summary>
public sealed class UnusedCodeTests : IDisposable
{
    private const string Configuration = "tools/lint/knip.jsonc";
    private const string Used = "export function used(): void {}\n";
    private const string Unused = Used + "export const left = 1;\n";
    private const string Start = "import 'flatbuffers';\nimport { used } from './helper.js';\nimport './.wire/generated.ts';\nused();\n";

    // Two keys on one line, so that a rewritten copy of the file has other line numbers.
    private const string Packages = """
        {
            "private": true, "type": "module",
            "devDependencies": {
                "flatbuffers": "25.2.10",
                "oxlint": "1.100.0",
                "playwright": "1.64.0"
            }
        }
        """;

    private readonly CheckScene scene = new();

    /// <summary>The sound project has a file for every line of the configuration. It also holds what must not count: a built .js beside its
    /// source, an import of a generated file that is not there, and a package that only the code check starts.</summary>
    public UnusedCodeTests()
    {
        Directory.CreateSymbolicLink(Path.Combine(scene.Repository, "node_modules"), Path.Combine(TestRepository.Root, "node_modules"));
        Write(Configuration, File.ReadAllText(Path.Combine(TestRepository.Root, Configuration)));
        Write(".gitignore", "node_modules\n.wire/\nhelper.js\n");
        Write("package.json", Packages);
        Write("tools/runtime/helper.ts", Used);
        Write("tools/runtime/helper.js", "export function used() {}\n");
        Write("tools/runtime/start.test.ts", Start);
        foreach (var file in new[]
        {
            "CuriousContraptions.web/wwwroot/worker.ts", "CuriousContraptions.web/wwwroot/workshop-start.ts", "CuriousContraptions.web/wwwroot/workshop-client.ts",
            "tools/runtime/event-roundtrip.ts", "tools/lint/check.ts", "tools/lint/types.d.ts",
        }) Write(file, "");
        Write("tools/e2e/playtest.ts", "import 'playwright';\nimport './_framework/dotnet.js';\nimport './does-not-exist.ts';\n");
    }

    [Theory]
    [InlineData("tools/runtime/helper.ts", Used, null)]
    [InlineData("tools/runtime/helper.ts", Unused, "exports tools/runtime/helper.ts:2 left")]
    [InlineData("tools/runtime/helper.ts", Used + "export interface Left { a: 1 }\n", "types tools/runtime/helper.ts:2 Left")]
    [InlineData("tools/runtime/left.ts", Used, "files tools/runtime/left.ts tools/runtime/left.ts")]
    [InlineData("tools/runtime/left.mts", Used, "files tools/runtime/left.mts tools/runtime/left.mts")]
    [InlineData("package.json", "{\n\"private\": true, \"type\": \"module\",\n\"devDependencies\": {\n\"flatbuffers\": \"25.2.10\",\n\"jscpd\": \"5.5.0\",\n\"oxlint\": \"1.100.0\", \"playwright\": \"1.64.0\" } }\n", "devDependencies package.json:5 jscpd")]
    [InlineData("package.json", """{ "devDependencies": { "oxlint": "1.100.0", "playwright": "1.64.0" } }""", "unlisted tools/runtime/start.test.ts:1 flatbuffers")]
    [InlineData("package.json", """{ "devDependencies": { "flatbuffers": "25.2.10", "oxlint": "1.100.0" } }""", "unlisted tools/e2e/playtest.ts:1 playwright")]
    [InlineData("tools/runtime/start.test.ts", Start + "import './gone.ts';\n", "unresolved tools/runtime/start.test.ts:5 ./gone.ts")]
    public async Task OnlyWhatIsUnusedOrMissingIsReportedWithItsLine(string file, string content, string? expected)
    {
        Write(file, content);
        await AssertReportsAsync(expected);
    }

    /// <summary>knip would obey the first file by itself, and the second if it were not told which configuration to read.</summary>
    [Theory]
    [InlineData(".knip-suppressions.json", """{ "version": 1, "suppressions": { "tools/runtime/helper.ts": { "exports": { "left": {} } } } }""")]
    [InlineData("knip.json", """{ "entry": ["**/*.ts"], "ignore": ["**"] }""")]
    public async Task AnotherFileInTheTreeDoesNotSwitchTheCheckOff(string file, string content)
    {
        Write("tools/runtime/helper.ts", Unused);
        Write(file, content);
        await AssertReportsAsync("exports tools/runtime/helper.ts:2 left");
    }

    /// <summary>Each of these keys changes what knip reports: its own configuration, more entry files, and packages that it never calls unused.</summary>
    [Theory]
    [InlineData("knip", """{ "ignore": ["**"] }""")]
    [InlineData("main", "\"tools/runtime/helper.ts\"")]
    [InlineData("peerDependencies", """{ "jscpd": "5.5.0" }""")]
    public async Task AKeyOfPackageJsonThatHidesCodeIsRefusedByItsName(string key, string value)
    {
        Write("package.json", Packages.Replace("\"private\": true", $"\"{key}\": {value}, \"private\": true", StringComparison.Ordinal));
        await AssertFaultAsync($"'{key}'");
    }

    /// <summary>Such a pattern is left over from moved files, whose code is then no longer checked.</summary>
    [Theory]
    [InlineData("entry")]
    [InlineData("project")]
    public async Task APatternOfTheConfigurationThatMatchesNoFileIsAFault(string option)
    {
        var configuration = await File.ReadAllTextAsync(Path.Combine(scene.Repository, Configuration), TestContext.Current.CancellationToken);
        Write(Configuration, configuration.Replace($"\"{option}\": [", $"\"{option}\": [\"moved/away/*.ts\", ", StringComparison.Ordinal));
        await AssertFaultAsync("moved/away/*.ts");
    }

    /// <summary>knip alone calls an empty folder clean.</summary>
    [Fact]
    public async Task AFolderWithoutTypeScriptIsAFault()
    {
        Directory.Delete(Path.Combine(scene.Repository, "tools"), recursive: true);
        Directory.Delete(Path.Combine(scene.Repository, "CuriousContraptions.web"), recursive: true);
        await AssertFaultAsync("No TypeScript file was found.");
    }

    public void Dispose() => scene.Dispose();

    private async Task AssertReportsAsync(string? expected)
    {
        var (exitCode, output, error) = await RunAsync();
        Assert.True(output.StartsWith('{'), output + error);
        using var report = JsonDocument.Parse(output);
        var issues = from row in report.RootElement.GetProperty("issues").EnumerateArray()
                     from kind in row.EnumerateObject()
                     where kind.Value.ValueKind == JsonValueKind.Array
                     from issue in kind.Value.EnumerateArray()
                     let line = issue.TryGetProperty("line", out var number) ? $":{number.GetInt32()}" : ""
                     select $"{kind.Name} {row.GetProperty("file").GetString()}{line} {issue.GetProperty("name").GetString()}";
        Assert.Equal(expected is null ? [] : [expected], issues);
        Assert.True(exitCode == (expected is null ? 0 : 1), $"{exitCode}: {error}");
        Assert.Empty(Directory.GetFileSystemEntries(scene.Temporary));
    }

    /// <summary>The check calls a tool that fails without a finding a fault, and shows what the tool said.</summary>
    private async Task AssertFaultAsync(string reason)
    {
        var (exitCode, output, error) = await RunAsync();
        Assert.NotEqual(0, exitCode);
        Assert.True(output is "" || output.StartsWith("""{"issues":[],""", StringComparison.Ordinal), output);
        // The check shows the first 240 characters.
        Assert.Contains(reason, error[..Math.Min(error.Length, 200)], StringComparison.Ordinal);
        Assert.Empty(Directory.GetFileSystemEntries(scene.Temporary));
    }

    private Task<ProcessResult> RunAsync() =>
        scene.RunAsync(scene.Repository, "node", Path.Combine(TestRepository.Root, "tools", "lint", "unused-code.ts"), "oxlint");

    private void Write(string file, string content)
    {
        var path = Path.Combine(scene.Repository, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }
}
