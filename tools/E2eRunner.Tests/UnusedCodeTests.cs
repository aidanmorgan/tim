using System.Text.Json;
using Xunit;

namespace CuriousContraptions.E2eRunner.Tests;

/// <summary>The check for unused code (tools/lint/unused-code.ts) with the real knip and the project's own configuration, on a small project
/// that is no Git repository, as the commit hook's copy of the tree is none.</summary>
public sealed class UnusedCodeTests : IDisposable
{
    private const string Used = "export function used(): void {}\n";
    private const string Start = "import 'flatbuffers';\nimport { used } from './helper.js';\nimport './.wire/generated.ts';\nused();\n";
    private const string Packages = """{ "private": true, "type": "module", "devDependencies": { "flatbuffers": "25.2.10", "oxlint": "1.100.0" } }""";
    private readonly CheckScene scene = new();

    /// <summary>The sound project holds what must not count: a built .js beside its source, an import of a generated file that is not there,
    /// and a package that only the code check starts.</summary>
    public UnusedCodeTests()
    {
        Directory.CreateSymbolicLink(Path.Combine(scene.Repository, "node_modules"), Path.Combine(TestRepository.Root, "node_modules"));
        Write(".gitignore", "node_modules\n.wire/\nhelper.js\n");
        Write("package.json", Packages);
        Write("tools/runtime/helper.ts", Used);
        Write("tools/runtime/helper.js", "export function used() {}\n");
        Write("tools/runtime/start.test.ts", Start);
    }

    [Theory]
    [InlineData("tools/runtime/helper.ts", Used, null)]
    [InlineData("tools/runtime/helper.ts", Used + "export const left = 1;\n", "exports tools/runtime/helper.ts left")]
    [InlineData("tools/runtime/helper.ts", Used + "export interface Left { a: 1 }\n", "types tools/runtime/helper.ts Left")]
    [InlineData("tools/runtime/left.ts", Used, "files tools/runtime/left.ts tools/runtime/left.ts")]
    [InlineData("package.json", """{ "devDependencies": { "flatbuffers": "25.2.10", "oxlint": "1.100.0", "jscpd": "5.5.0" } }""", "devDependencies package.json jscpd")]
    [InlineData("package.json", """{ "devDependencies": { "oxlint": "1.100.0" } }""", "unlisted tools/runtime/start.test.ts flatbuffers")]
    [InlineData("tools/runtime/start.test.ts", Start + "import './gone.ts';\n", "unresolved tools/runtime/start.test.ts ./gone.ts")]
    public async Task OnlyWhatIsUnusedOrMissingIsReported(string file, string content, string? expected)
    {
        Write(file, content);
        var (exitCode, output, error) = await RunAsync();
        Assert.True(output.StartsWith('{'), output + error);
        using var report = JsonDocument.Parse(output);
        var issues = from row in report.RootElement.GetProperty("issues").EnumerateArray()
                     from kind in row.EnumerateObject()
                     where kind.Value.ValueKind == JsonValueKind.Array
                     from issue in kind.Value.EnumerateArray()
                     select $"{kind.Name} {row.GetProperty("file").GetString()} {issue.GetProperty("name").GetString()}";
        Assert.Equal(expected is null ? [] : [expected], issues);
        Assert.Equal(expected is null ? 0 : 1, exitCode);
        Assert.Empty(Directory.GetFileSystemEntries(scene.Temporary));
    }

    /// <summary>knip alone calls an empty folder clean.</summary>
    [Fact]
    public async Task AFolderWithoutTypeScriptIsAFault()
    {
        Directory.Delete(Path.Combine(scene.Repository, "tools"), recursive: true);
        var (exitCode, output, error) = await RunAsync();
        Assert.NotEqual(0, exitCode);
        Assert.Equal("", output);
        Assert.Contains("No TypeScript file was found.", error, StringComparison.Ordinal);
    }

    public void Dispose() => scene.Dispose();

    private Task<ProcessResult> RunAsync() =>
        scene.RunAsync(scene.Repository, "node", Path.Combine(TestRepository.Root, "tools", "lint", "unused-code.ts"), "oxlint");

    private void Write(string file, string content)
    {
        var path = Path.Combine(scene.Repository, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }
}
