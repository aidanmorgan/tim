using System.Text.Json;
using Xunit;

namespace CuriousContraptions.E2eRunner.Tests;

public sealed class TypeCheckBoundaryTests
{
    [Fact]
    public async Task TheE2eFlatBuffersRuntimeMustBeThePinnedVersionInstalledAtTheRoot()
    {
        using var copy = new WireAdmissionCopy();
        var root = copy.PathOf("package.json");
        var pinned = await TextAsync(root);
        using var manifest = JsonDocument.Parse(pinned);
        var pin = manifest.RootElement.GetProperty("devDependencies").GetProperty("flatbuffers").GetString()!;
        File.Delete(root);
        Assert.Contains("package.json", await RefusalAsync(copy), StringComparison.Ordinal);
        await PutAsync(root, """{"devDependencies":{""");
        Assert.Contains("package.json", await RefusalAsync(copy), StringComparison.Ordinal);
        string[] invalid = ["[]", """{"devDependencies":"x"}""", """{"devDependencies":{}}"""];
        foreach (var text in invalid)
        {
            await PutAsync(root, text);
            Assert.Contains("must equal the declared pin", await RefusalAsync(copy), StringComparison.Ordinal);
        }
        string[] inexact = ["25", "\"^1.2.3\"", "\"25.2.10\\n\"", "\"1.2.3+build\"", "\"1.2.3-beta\"", "\"1.2.٣\""];
        foreach (var value in inexact)
        {
            await PutAsync(root, pinned.Replace("\"" + pin + "\"", value, StringComparison.Ordinal));
            Assert.Contains("must equal the declared pin", await RefusalAsync(copy), StringComparison.Ordinal);
        }
        await PutAsync(root, pinned);

        var installed = copy.PathOf("node_modules/flatbuffers");
        var saved = copy.PathOf("node_modules/flatbuffers-displaced");
        Directory.Move(installed, saved);
        Assert.Contains("root FlatBuffers installation is missing", await RefusalAsync(copy), StringComparison.Ordinal);
        await CheckShadowAsync(copy, "tools/e2e");
        var foreignEntry = Path.Combine(saved, "js", "flatbuffers.js");
        File.Move(foreignEntry, foreignEntry + ".saved");
        Directory.CreateSymbolicLink(installed, saved);
        Assert.Contains("FlatBuffers installation resolves outside its canonical root path", await RefusalAsync(copy), StringComparison.Ordinal);
        Directory.Delete(installed);
        File.Move(foreignEntry + ".saved", foreignEntry);
        Directory.Move(saved, installed);

        var package = Path.Combine(installed, "package.json");
        var packageText = await TextAsync(package);
        File.Delete(package);
        File.CreateSymbolicLink(package, copy.PathOf("no-such-manifest.json"));
        Assert.Contains("installed FlatBuffers manifest is missing or unreadable", await RefusalAsync(copy), StringComparison.Ordinal);
        File.Delete(package);
        var foreignManifest = copy.PathOf("foreign-package.json");
        await PutAsync(foreignManifest, "invalid JSON");
        File.CreateSymbolicLink(package, foreignManifest);
        Assert.Contains("installed FlatBuffers manifest resolves outside its canonical root path", await RefusalAsync(copy), StringComparison.Ordinal);
        File.Delete(package);
        foreach (var value in new[] { "[]", """{"version":5}""" })
        {
            await PutAsync(package, value);
            Assert.Contains("must equal the declared pin", await RefusalAsync(copy), StringComparison.Ordinal);
        }

        const string wrong = "0.0.0";
        await PutAsync(package, packageText.Replace(pin, wrong, StringComparison.Ordinal));
        Assert.Contains(wrong, await RefusalAsync(copy), StringComparison.Ordinal);
        var lockPath = copy.PathOf("package-lock.json");
        var lockText = await TextAsync(lockPath);
        await PutAsync(lockPath, lockText.Replace(pin, wrong, StringComparison.Ordinal));
        await PutAsync(root, pinned.Replace(pin, wrong, StringComparison.Ordinal));
        Assert.Contains($"[\"{wrong}\",\"{wrong}\",\"{wrong}\",\"{wrong}\"] must equal the declared pin for flatc {pin}",
            await RefusalAsync(copy), StringComparison.Ordinal);
        await PutAsync(lockPath, lockText);
        await PutAsync(root, pinned);
        await PutAsync(package, packageText);
        await PutAsync(lockPath, lockText.Replace(pin, wrong, StringComparison.Ordinal));
        Assert.Contains("must equal the declared pin", await RefusalAsync(copy), StringComparison.Ordinal);
        await PutAsync(lockPath, lockText);

        var runtime = Path.Combine(installed, "js", "flatbuffers.js");
        File.Move(runtime, runtime + ".saved");
        Assert.Contains("could not be loaded from the root installation", await RefusalAsync(copy), StringComparison.Ordinal);
        Assert.False(File.Exists(runtime));
        var foreignRuntime = copy.PathOf("foreign-flatbuffers.js");
        File.Move(runtime + ".saved", foreignRuntime);
        File.CreateSymbolicLink(runtime, foreignRuntime);
        Assert.Contains("links are refused", await RefusalAsync(copy), StringComparison.Ordinal);
        File.Delete(runtime);
        File.Move(foreignRuntime, runtime);

        var compiler = copy.PathOf("node_modules/typescript/bin/tsc");
        File.Move(compiler, compiler + ".saved");
        File.CreateSymbolicLink(compiler, compiler + ".saved");
        Assert.Contains("local TypeScript compiler node_modules/typescript/bin/tsc resolves outside its canonical root path",
            await RefusalAsync(copy), StringComparison.Ordinal);
        File.Delete(compiler);
        File.Move(compiler + ".saved", compiler);
        await RefuseLinkedPackageMemberAsync(copy, "node_modules/flatbuffers/js/builder.js");
        await RefuseLinkedPackageMemberAsync(copy, "node_modules/typescript/lib/_tsc.js");
        await copy.GenerateAsync();

        string[] importers = ["tools/runtime", "tools/e2e", "tools/e2e/.wire/curious-contraptions/wire",
            ".runtime-build/tools/runtime", ".runtime-build/tools/e2e/.wire/curious-contraptions/wire"];
        foreach (var importer in importers)
            await CheckShadowAsync(copy, importer);
        AssertCompleteGeneratedSet(copy, await Toolchain.AdmitRuntimeTypeScriptArtifactsAsync(copy.Root));
    }

    private static async Task CheckShadowAsync(WireAdmissionCopy copy, string importer)
    {
        var shadow = copy.PathOf(importer + "/node_modules/flatbuffers");
        Directory.CreateDirectory(shadow);
        var error = await Assert.ThrowsAsync<RunnerException>(() => Toolchain.ResolveAsync(copy.Home, copy.Root));
        Assert.Equal(RunnerError.ToolchainMissing, error.Error);
        Assert.Contains($"{shadow} shadows the pinned root package", error.Message, StringComparison.Ordinal);
        Assert.True(Directory.Exists(shadow));
        Directory.Delete(shadow);
    }

    [Fact]
    public async Task TheGeneratedWireEntryModuleMustExistBeforeSuitesRun()
    {
        using var copy = new WireAdmissionCopy();
        var entry = copy.PathOf(WireAdmissionCopy.Entry);
        Assert.Contains("wire.ts is missing", await RefusalAsync(copy), StringComparison.Ordinal);
        Assert.False(File.Exists(entry));
        Assert.False(File.Exists(copy.PathOf("node_modules/.package-lock.json")));
        await copy.GenerateAsync();

        var entryTime = File.GetLastWriteTimeUtc(entry);
        foreach (var path in WireAdmissionCopy.GenerationInputs)
        {
            var input = copy.PathOf(path);
            var current = File.GetLastWriteTimeUtc(input);
            File.SetLastWriteTimeUtc(input, entryTime.AddMinutes(1));
            Assert.Contains("is older than its generation inputs", await RefusalAsync(copy), StringComparison.Ordinal);
            Assert.Equal(entryTime, File.GetLastWriteTimeUtc(entry));
            File.SetLastWriteTimeUtc(input, current);
            File.Move(input, input + ".saved");
            Assert.Contains(Path.GetFileName(input), await RefusalAsync(copy), StringComparison.Ordinal);
            Assert.False(File.Exists(input));
            File.Move(input + ".saved", input);
        }

        var schema = copy.PathOf("schemas/workshop_wire.fbs");
        File.Move(schema, schema + ".saved");
        var extra = copy.PathOf("schemas/unrelated.fbs");
        await PutAsync(extra, "table Unrelated {}\n");
        Assert.Contains("Only the canonical wire schema", await RefusalAsync(copy), StringComparison.Ordinal);
        File.Move(schema + ".saved", schema);
        Assert.Contains("unrelated.fbs", await RefusalAsync(copy), StringComparison.Ordinal);
        Assert.Equal(entryTime, File.GetLastWriteTimeUtc(entry));
        File.Delete(extra);
        await CheckLeavesAsync(copy, entry);
        await CheckRetiredArtifactsAsync(copy, entry);
        Assert.False(File.Exists(copy.PathOf("node_modules/.package-lock.json")));
    }

    private static async Task CheckLeavesAsync(WireAdmissionCopy copy, string entry)
    {
        const string expected = "tools/e2e/.wire/curious-contraptions/wire/puzzle-record.ts";
        var leaf = copy.PathOf(expected);
        var admitted = await Toolchain.AdmitRuntimeTypeScriptArtifactsAsync(copy.Root);
        AssertCompleteGeneratedSet(copy, admitted);

        var time = File.GetLastWriteTimeUtc(leaf);
        var stale = File.GetLastWriteTimeUtc(copy.PathOf("schemas/workshop_wire.fbs")).AddMinutes(-1);
        File.SetLastWriteTimeUtc(leaf, stale);
        Assert.Contains("puzzle-record.ts is older than its generation inputs", await RefusalAsync(copy), StringComparison.Ordinal);
        Assert.Equal(stale, File.GetLastWriteTimeUtc(leaf));
        File.SetLastWriteTimeUtc(leaf, time);
        var savedLeaf = copy.PathOf("saved-wire-leaf");
        File.Move(leaf, savedLeaf);
        Assert.Contains("Missing generated TypeScript wire module", await RefusalAsync(copy), StringComparison.Ordinal);
        Assert.False(File.Exists(leaf));
        File.CreateSymbolicLink(leaf, savedLeaf);
        Assert.Contains("Linked generated wire source", await RefusalAsync(copy), StringComparison.Ordinal);
        Assert.NotNull(new FileInfo(leaf).LinkTarget);
        Assert.True(File.Exists(savedLeaf));
        File.Delete(leaf);
        File.Move(savedLeaf, leaf);

        var leafText = await TextAsync(leaf);
        const string retired = "export class PuzzleRecord {\n}\n";
        await PutAsync(leaf, retired);
        Assert.Contains("puzzle-record.ts is missing its current object API", await RefusalAsync(copy), StringComparison.Ordinal);
        Assert.Equal(retired, await TextAsync(leaf));
        await PutAsync(leaf, leafText);
        var entryText = await TextAsync(entry);
        var token = TestContext.Current.CancellationToken;
        var lines = await File.ReadAllLinesAsync(entry, token);
        await File.WriteAllLinesAsync(entry, lines.Where(line => !line.Contains("wire/puzzle-record.js", StringComparison.Ordinal)), token);
        var entryTime = File.GetLastWriteTimeUtc(entry);
        Assert.Contains("exports do not match the canonical schema", await RefusalAsync(copy), StringComparison.Ordinal);
        Assert.Equal(entryTime, File.GetLastWriteTimeUtc(entry));
        await PutAsync(entry, entryText);

        var missing = Array.FindIndex(lines, line => line.Contains("wire/puzzle-record.js", StringComparison.Ordinal));
        lines[missing] = lines.Single(line => line.Contains("wire/simulation-phase.js", StringComparison.Ordinal));
        await File.WriteAllLinesAsync(entry, lines, token);
        Assert.Contains("missing its expected export for PuzzleRecord", await RefusalAsync(copy), StringComparison.Ordinal);
        await PutAsync(entry, entryText);

        await File.AppendAllTextAsync(entry, "\n  export { PuzzleRecord as Extra } from './wire/puzzle-record.js';\n", token);
        var aliasTime = File.GetLastWriteTimeUtc(entry);
        Assert.Contains("exports do not match the canonical schema", await RefusalAsync(copy), StringComparison.Ordinal);
        Assert.Equal(aliasTime, File.GetLastWriteTimeUtc(entry));
        await PutAsync(entry, entryText);

        var stray = Path.Combine(Path.GetDirectoryName(leaf)!, "unlisted.ts");
        File.Copy(leaf, stray);
        Assert.Contains("Unlisted generated TypeScript wire module", await RefusalAsync(copy), StringComparison.Ordinal);
        Assert.True(File.Exists(stray));
        File.Delete(stray);
        Assert.Equal(admitted, await Toolchain.AdmitRuntimeTypeScriptArtifactsAsync(copy.Root));

        await Processes.GitAsync(copy.Root, "init", "-q");
        await PutAsync(copy.PathOf(".gitignore"), "node_modules/\nhome/\ntools/e2e/.wire/\n");
        var suiteStart = await SourceIdentity.SuiteSourcesAsync(copy.Root, admitted);
        File.Move(leaf, leaf + ".saved");
        Assert.NotEqual(suiteStart, await SourceIdentity.SuiteSourcesAsync(copy.Root, admitted));
        File.Move(leaf + ".saved", leaf);
        Assert.Equal(suiteStart, await SourceIdentity.SuiteSourcesAsync(copy.Root, admitted));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"Identity":null}""")]
    [InlineData("""{"Identity":5}""")]
    [InlineData("""{"Identity":"../foreign.ts"}""")]
    [InlineData("""{"Identity":""}""")]
    public void MalformedWireAdmissionIdentityIsATypedRefusal(string item)
    {
        var output = WireAdmissionResult("\"Result\":\"Success\",", EntryItem + "," + LeafItem + "," + item);
        var error = Assert.Throws<RunnerException>(() => Toolchain.ReadAdmittedWireSources(output));
        Assert.Equal(RunnerError.ToolchainMissing, error.Error);
    }

    private const string EntryItem = """{"Identity":"tools/e2e/.wire/curious-contraptions/wire.ts"}""";
    private const string LeafItem = """{"Identity":"tools/e2e/.wire/curious-contraptions/wire/puzzle-record.ts"}""";

    [Theory]
    [InlineData("", EntryItem + "," + LeafItem, 2)]
    [InlineData("\"Result\":\"Failure\",", EntryItem + "," + LeafItem, 2)]
    [InlineData("\"Result\":null,", EntryItem + "," + LeafItem, 2)]
    [InlineData("\"Result\":\"Success\",", EntryItem, 1)]
    [InlineData("\"Result\":\"Success\",", EntryItem + "," + EntryItem + "," + LeafItem, 3)]
    [InlineData("\"Result\":\"Success\",", EntryItem + "," + LeafItem + "," + LeafItem, 3)]
    [InlineData("\"Result\":\"Success\",", EntryItem + "," + """{"Identity":"tools/runtime/other.ts"}""", 2)]
    [InlineData("\"Result\":\"Success\",", EntryItem + "," + """{"Identity":"tools/e2e/.wire/curious-contraptions/wire/nested/leaf.ts"}""", 2)]
    public void NoncanonicalWireAdmissionResultIsATypedRefusal(string status, string items, int count)
    {
        var error = Assert.Throws<RunnerException>(() => Toolchain.ReadAdmittedWireSources(WireAdmissionResult(status, items, $"\"{count}\"")));
        Assert.Equal(RunnerError.ToolchainMissing, error.Error);
    }

    [Fact]
    public void TwoCanonicalLeavesCannotStandInForTheGeneratedEntry()
    {
        const string secondLeaf = """{"Identity":"tools/e2e/.wire/curious-contraptions/wire/simulation-phase.ts"}""";
        var output = WireAdmissionResult("\"Result\":\"Success\",", LeafItem + "," + secondLeaf, "\"2\"");
        var error = Assert.Throws<RunnerException>(() => Toolchain.ReadAdmittedWireSources(output));
        Assert.Equal(RunnerError.ToolchainMissing, error.Error);
        Assert.Contains("requires the generated wire entry", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"AdmittedWireSourceCount\":\"3\"")]
    [InlineData("\"AdmittedWireSourceCount\":\"not-count\"")]
    [InlineData("\"AdmittedWireSourceCount\":null")]
    [InlineData("")]
    public void IncompleteWireAdmissionResultIsATypedRefusal(string properties)
    {
        var output = WireAdmissionResult("\"Result\":\"Success\",", EntryItem + "," + LeafItem, properties: properties);
        var error = Assert.Throws<RunnerException>(() => Toolchain.ReadAdmittedWireSources(output));
        Assert.Equal(RunnerError.ToolchainMissing, error.Error);
    }

    private static string WireAdmissionResult(string status, string items, string count = "\"3\"", string? properties = null) =>
        "{\"Properties\":{" + (properties ?? "\"AdmittedWireSourceCount\":" + count) +
        "},\"TargetResults\":{\"AdmitRuntimeTypeScriptArtifacts\":{" + status + "\"Items\":[" + items + "]}}}";

    private static void AssertCompleteGeneratedSet(WireAdmissionCopy copy, IReadOnlyList<string> admitted)
    {
        var wireDirectory = copy.PathOf("tools/e2e/.wire");
        var expected = Directory.EnumerateFiles(wireDirectory, "*.ts", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(copy.Root, path).Replace('\\', '/')).Order(StringComparer.Ordinal);
        Assert.Equal(expected, admitted.Order(StringComparer.Ordinal));
    }

    private static async Task RefuseLinkedPackageMemberAsync(WireAdmissionCopy copy, string relative)
    {
        var member = copy.PathOf(relative);
        var foreign = copy.PathOf("displaced-package-member");
        File.Move(member, foreign);
        File.CreateSymbolicLink(member, foreign);
        var refusal = await RefusalAsync(copy);
        Assert.Contains("links are refused", refusal, StringComparison.Ordinal);
        Assert.Contains(relative, refusal, StringComparison.Ordinal);
        Assert.True(File.Exists(foreign));
        File.Delete(member);
        File.Move(foreign, member);
    }

    private static async Task CheckRetiredArtifactsAsync(WireAdmissionCopy copy, string entry)
    {
        var entryTime = File.GetLastWriteTimeUtc(entry);
        string[] paths = ["tools/e2e/.wire/schemas.txt", "tools/e2e/package.json", "tools/e2e/package-lock.json"];
        foreach (var path in paths)
        {
            var retired = copy.PathOf(path);
            await PutAsync(retired, "obsolete");
            var retiredTime = File.GetLastWriteTimeUtc(retired);
            var refusal = await RefusalAsync(copy);
            Assert.Contains("Retired wire artifact", refusal, StringComparison.Ordinal);
            Assert.Contains(path + " is present", refusal, StringComparison.Ordinal);
            Assert.Equal(retiredTime, File.GetLastWriteTimeUtc(retired));
            Assert.Equal(entryTime, File.GetLastWriteTimeUtc(entry));
            File.Delete(retired);
        }
    }

    private static Task PutAsync(string path, string text) => File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);

    private static Task<string> TextAsync(string path) => File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

    private static async Task<string> RefusalAsync(WireAdmissionCopy copy)
    {
        var error = await Assert.ThrowsAsync<RunnerException>(() => Toolchain.AdmitRuntimeTypeScriptArtifactsAsync(copy.Root));
        Assert.Equal(RunnerError.ToolchainMissing, error.Error);
        return error.Message;
    }

    private sealed class WireAdmissionCopy : IDisposable
    {
        private const string Project = "CuriousContraptions.Abstractions/CuriousContraptions.Abstractions.csproj";
        public const string Entry = "tools/e2e/.wire/curious-contraptions/wire.ts";
        public static readonly string[] GenerationInputs =
            ["schemas/workshop_wire.fbs", "tools/runtime/RuntimeTypeScript.targets", "tools/runtime/FlatcCompiler.targets"];
        private static readonly string[] Shared =
            ["Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "nuget.config", "global.json", "package.json", "package-lock.json", Project];
        private readonly DirectoryInfo _copy = Directory.CreateTempSubdirectory("e2e-admission-");
        public string Root => _copy.FullName;
        public string Home => PathOf("home");

        public WireAdmissionCopy()
        {
            try
            {
                foreach (var path in Shared.Concat(GenerationInputs))
                    Copy(path);
                foreach (var tool in new[] { "node_modules/flatbuffers", "node_modules/typescript" })
                    foreach (var file in Directory.EnumerateFiles(Path.Combine(TestRepository.Root, tool), "*", SearchOption.AllDirectories))
                        Copy(Path.GetRelativePath(TestRepository.Root, file));
                var tsx = Path.Combine(Home, ".npm", "_npx", "fixture", "node_modules", "tsx");
                Directory.CreateDirectory(Path.Combine(tsx, "dist"));
                File.WriteAllText(Path.Combine(tsx, "package.json"), $$"""{ "name": "tsx", "version": "{{Toolchain.TsxVersionRequired}}" }""");
                File.WriteAllText(Path.Combine(tsx, "dist", "loader.mjs"), "export {};\n");
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public string PathOf(string relative) => Path.Combine(Root, relative);

        private void Copy(string relative)
        {
            var target = PathOf(relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(TestRepository.Root, relative), target);
        }

        public async Task GenerateAsync()
        {
            var result = await Processes.RunAsync("dotnet", ["msbuild", Project, "-t:GenerateWireTypeScript", "-nologo", "-noAutoResponse", "-v:q"], Root);
            Assert.True(result.ExitCode == 0, result.Output + result.Error);
        }

        public void Dispose() => _copy.Delete(recursive: true);
    }

    /// <summary>A path to a folder of this Mac would take the types from there, and GitHub has no such folder.</summary>
    [Fact]
    public void TheSuitesTakeTheirTypesFromTheInstalledPackagesAndEmitNothing()
    {
        var text = File.ReadAllText(Path.Combine(TestRepository.Root, "tools", "e2e", "tsconfig.json"));
        using var json = JsonDocument.Parse(text);
        var options = json.RootElement.GetProperty("compilerOptions");
        Assert.True(options.GetProperty("noEmit").GetBoolean());
        Assert.False(options.TryGetProperty("paths", out _));
    }

    /// <summary>The pinned compiler, with the options of the suites and the types of the pinned Playwright. Types that fell back to 'any'
    /// would let the second case pass. That the step tsc-e2e reports such an error is in CheckCommandTests.</summary>
    [Theory]
    [InlineData("url", null)]
    [InlineData("gone", "scene.ts(2,53): error TS2339: Property 'gone' does not exist on type 'Page'.")]
    public async Task TheCompilerRefusesAMemberThatPlaywrightDoesNotHave(string member, string? error)
    {
        var folder = Directory.CreateTempSubdirectory("e2e-types-");
        try
        {
            string InFolder(string name) => Path.Combine(folder.FullName, name);
            var modules = Path.Combine(TestRepository.Root, "node_modules");
            Directory.CreateSymbolicLink(InFolder("node_modules"), modules);
            var suites = JsonSerializer.Serialize(Path.Combine(TestRepository.Root, "tools", "e2e", "tsconfig.json"));
            await PutAsync(InFolder("tsconfig.json"), $$"""{ "extends": {{suites}}, "include": ["scene.ts"] }""");
            await PutAsync(InFolder("scene.ts"), $"import type {{ Page }} from 'playwright';\nexport const address = (page: Page): string => page.{member}();\n");
            var result = await Processes.RunAsync("node", [Path.Combine(modules, "typescript", "bin", "tsc"), "-p", ".", "--pretty", "false"], folder.FullName);
            Assert.Equal(error ?? "", result.Output.Trim());
            Assert.Equal(error is null, result.ExitCode == 0);
        }
        finally { folder.Delete(recursive: true); }
    }
}
