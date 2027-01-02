using System.Text.RegularExpressions;
using Xunit;

namespace CuriousContraptions.E2eRunner.Tests;

/// <summary>Runs the publish's own AssemblePublishedSite target, with the shipped page and its start script, over a small bundle.</summary>
public sealed partial class PublishedSiteTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("published-site-").FullName;
    private string Site => Path.Combine(_directory, "site");

    public PublishedSiteTests()
    {
        foreach (var file in new[] { "index.html", "404.html", "workshop-isolation-worker.js", "godot.wasm", "_framework/dotnet.js", "simulation/worker.js" })
        {
            var full = Path.Combine(_directory, "bundle", file);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, "the bundle's " + file);
        }
        File.WriteAllText(Path.Combine(_directory, "site.proj"), $"""
            <Project>
              <PropertyGroup><WasmAppDir>{_directory}/bundle</WasmAppDir><PublishedSite>{Site}</PublishedSite></PropertyGroup>
              <Target Name="Clean" />
              <Import Project="{TestRepository.Root}/CuriousContraptions.web/PublishedSite.targets" />
            </Project>
            """);
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private async Task RunTargetAsync(string target)
    {
        var run = await Processes.RunAsync("dotnet", ["msbuild", Path.Combine(_directory, "site.proj"), "-t:" + target, "-nologo", "-nodeReuse:false"]);
        Assert.True(run.ExitCode == 0, run.Output + run.Error);
    }

    /// <summary>Publishes and returns the site's files, with the build's own folder named "build".</summary>
    private async Task<string[]> PublishAsync()
    {
        await RunTargetAsync("AssemblePublishedSite");
        return [.. Directory.EnumerateFiles(Site, "*", SearchOption.AllDirectories)
            .Select(file => BuildFolder().Replace(Path.GetRelativePath(Site, file).Replace('\\', '/'), "build/")).Order(StringComparer.Ordinal)];
    }

    [GeneratedRegex("^build-[0-9]+/")]
    private static partial Regex BuildFolder();

    [Fact]
    public async Task ThePageLiesBesideTheOneFolderThatItNames()
    {
        Assert.Equal(["404.html", "build/_framework/dotnet.js", "build/godot.wasm", "build/simulation/worker.js", "index.html", "workshop-isolation-worker.js"], await PublishAsync());

        var build = Path.GetFileName(Assert.Single(Directory.GetDirectories(Site)));
        var page = await File.ReadAllTextAsync(Path.Combine(Site, "index.html"), TestContext.Current.CancellationToken);
        Assert.Contains($"<base href=\"{build}/\">", page, StringComparison.Ordinal);
        Assert.Contains($"<meta name=\"build\" content=\"{build["build-".Length..]}\">", page, StringComparison.Ordinal);
        Assert.Equal("the bundle's godot.wasm", await File.ReadAllTextAsync(Path.Combine(Site, build, "godot.wasm"), TestContext.Current.CancellationToken));
    }

    // Defect: the page asks for its start script in a folder that a deployment has removed, so nothing starts it again.
    [Fact]
    public async Task ThePageCarriesItsStartScriptUnchanged()
    {
        await PublishAsync();

        var page = await File.ReadAllTextAsync(Path.Combine(Site, "index.html"), TestContext.Current.CancellationToken);
        Assert.Contains($"<script>{TestRepository.Read("CuriousContraptions.web/wwwroot/workshop-start.js")}</script>", page, StringComparison.Ordinal);
        Assert.DoesNotContain("workshop-start.js\"", page, StringComparison.Ordinal);
    }

    // Defect: a second publish on the same machine leaves the first build's folder in the site, or a file that is gone from the bundle.
    [Fact]
    public async Task ARepeatedPublishLeavesOnlyTheNewBuild()
    {
        await PublishAsync();
        var first = Assert.Single(Directory.GetDirectories(Site));
        File.Delete(Path.Combine(_directory, "bundle", "simulation", "worker.js"));

        Assert.Equal(["404.html", "build/_framework/dotnet.js", "build/godot.wasm", "index.html", "workshop-isolation-worker.js"], await PublishAsync());
        Assert.NotEqual(first, Assert.Single(Directory.GetDirectories(Site)));
    }

    // Defect: a check that compiles the web project from scratch (--no-incremental cleans first) deletes the site that is being played.
    [Fact]
    public async Task ACleanKeepsThePublishedSiteAndRemovesTheBundleItWasMadeFrom()
    {
        await PublishAsync();

        await RunTargetAsync("Clean");

        Assert.True(File.Exists(Path.Combine(Site, "index.html")), "The published site is gone.");
        Assert.False(Directory.Exists(Path.Combine(_directory, "bundle")), "The bundle is still there.");
    }
}
