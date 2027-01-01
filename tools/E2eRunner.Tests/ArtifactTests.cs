using System.Text.Json;
using Xunit;

namespace CuriousContraptions.E2eRunner.Tests;

public sealed class ArtifactTests : IAsyncLifetime
{
    public enum IgnoreSource { RepositoryLocal, Global }
    public enum ReceiptFault { Missing, Malformed, UnknownCommit, Null }
    private readonly string _root = Path.Combine(TestRepository.Root, ".anvil", "artifact-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string _artifact = Path.Combine(TestRepository.Root, ".anvil", "published-tests-" + Guid.NewGuid().ToString("N"));
    private string _revision = "";

    public async ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(_root);
        await Processes.GitAsync(_root, "init", "-q");
        await Processes.GitAsync(_root, "config", "user.email", "fixture@example.invalid");
        await Processes.GitAsync(_root, "config", "user.name", "Fixture");
        Write("app.cs", "source");
        Write("Production/Production.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        Write("Production/obj/tracked.txt", "tracked");
        Write(".gitignore", ".anvil/\n");
        await Processes.GitAsync(_root, "add", ".");
        await Processes.GitAsync(_root, "commit", "-qm", "source");
        _revision = (await Processes.GitAsync(_root, "rev-parse", "HEAD")).Trim();
        foreach (var name in new[] { "404.html", "workshop-isolation-worker.js", "build-1/godot.wasm", "build-1/godot.pck", "build-1/_framework/dotnet.js", ".nojekyll" })
            Publish(name, name);
        Publish("index.html", "<base href=\"build-1/\">");
        await PublishedArtifact.RecordAsync(_root, _artifact, _revision, "123", "1");
    }

    private void Publish(string name, string text)
    {
        var full = Path.Combine(_artifact, "AppBundle", name);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private void Write(string path, string text)
    {
        var full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    [Fact]
    public async Task RepeatedAdmissionReusesTheCiArtifactAndAllowsHarnessChanges()
    {
        Write("tools/e2e/test.ts", "harness");
        Write("docs/testing.md", "documentation");
        await Processes.GitAsync(_root, "add", ".");
        await Processes.GitAsync(_root, "commit", "-qm", "harness");
        for (var run = 0; run < 2; run++)
        {
            var admitted = await PublishedArtifact.AdmitAsync(_root, _artifact);
            Assert.Equal(_revision, admitted.Receipt.SourceRevision);
            Assert.Equal("123", admitted.Receipt.CiRun);
            Assert.Equal("1", admitted.Receipt.CiAttempt);
            Assert.Equal(Path.Combine(_artifact, "AppBundle"), admitted.BundleDirectory);
        }
    }

    [Theory]
    [InlineData("app.cs")]
    [InlineData("CuriousContraptions.Simulation/Worker.cs")]
    [InlineData("Directory.Build.targets")]
    [InlineData("_bmad/.gdignore")]
    [InlineData("new-production.cs")]
    [InlineData("tools/runtime/new.ts")]
    public async Task ChangedOrNewProductionInputsRefuseBeforeLaunch(string path)
    {
        Write(path, "changed");
        Assert.Equal(RunnerError.InvalidArtifact, (await Assert.ThrowsAsync<RunnerException>(() => PublishedArtifact.AdmitAsync(_root, _artifact))).Error);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IndexAndCommittedProductionChangesRefuseEvenWhenWorktreeIsRestored(bool commit)
    {
        Write("app.cs", "changed");
        await Processes.GitAsync(_root, "add", ".");
        if (commit) await Processes.GitAsync(_root, "commit", "-qm", "production");
        Write("app.cs", "source");
        Assert.Equal(RunnerError.InvalidArtifact, (await Assert.ThrowsAsync<RunnerException>(() => PublishedArtifact.AdmitAsync(_root, _artifact))).Error);
    }

    [Fact]
    public async Task ProductionEditAfterAdmissionCannotPassEndVerification()
    {
        var admitted = await PublishedArtifact.AdmitAsync(_root, _artifact);
        Write("new-worker.cs", "changed during run");
        Assert.Equal(RunnerError.InvalidArtifact, (await Assert.ThrowsAsync<RunnerException>(() => admitted.VerifyAsync(_root))).Error);
    }

    [Fact]
    public async Task RunEngineReportsProductionEditAtItsEndBoundary()
    {
        var artifact = await PublishedArtifact.AdmitAsync(_root, _artifact);
        var checks = 0;
        var output = Path.Combine(_artifact, "run");
        Directory.CreateDirectory(output);
        var options = new RunOptions(_root, output, artifact.BundleDirectory, "source-boundary", [], 1, null, [],
            new Dictionary<string, string>());
        var dependencies = new RunDependencies
        {
            VerifyArtifact = () =>
            {
                if (++checks == 2) Write("new-worker.cs", "changed during run");
                return artifact.VerifyAsync(_root);
            },
            SuiteSources = () => Task.FromResult("fixed"),
            Watch = directory => new FileSystemBundleWatcher(directory),
            Ports = new FreePortSource(),
            TsxLoader = "",
            ParentEnvironment = Environment.GetEnvironmentVariables(),
            WallLimit = TimeSpan.FromSeconds(30),
            SuitePath = label => label,
        };
        var summary = await RunEngine.RunAsync(options, dependencies, TestContext.Current.CancellationToken);
        Assert.Equal(Verdict.IdentityChanged, summary.Verdict);
        Assert.Contains("new-worker.cs", summary.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ReceiptFault.Missing)]
    [InlineData(ReceiptFault.Malformed)]
    [InlineData(ReceiptFault.UnknownCommit)]
    [InlineData(ReceiptFault.Null)]
    public async Task InvalidReceiptRefuses(ReceiptFault kind)
    {
        var path = Path.Combine(_artifact, PublishedArtifact.ReceiptName);
        if (kind == ReceiptFault.Missing) File.Delete(path);
        else if (kind == ReceiptFault.UnknownCommit)
            await PutAsync(path, JsonSerializer.Serialize(new ArtifactReceipt(new string('a', 40), "123", "1", new string('b', 64))));
        else await PutAsync(path, kind == ReceiptFault.Null ? "null" : "{}");
        Assert.Equal(RunnerError.InvalidArtifact, (await Assert.ThrowsAsync<RunnerException>(() => PublishedArtifact.AdmitAsync(_root, _artifact))).Error);
    }

    /// <summary>failure: a site whose page names a folder that is not there, or that still holds the folder of an earlier build, is published.</summary>
    [Theory]
    [InlineData("index.html", "<base href=\"build-2/\">")]
    [InlineData("build-2/godot.pck", "another build")]
    public async Task ASiteThatIsNotOneBuildIsNotRecorded(string name, string text)
    {
        Publish(name, text);
        Assert.Equal(RunnerError.InvalidArtifact, (await Assert.ThrowsAsync<RunnerException>(() => PublishedArtifact.RecordAsync(_root, _artifact, _revision, "123", "1"))).Error);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingOrChangedBundleRefuses(bool missing)
    {
        var path = Path.Combine(_artifact, "AppBundle", "build-1", "godot.wasm");
        if (missing) File.Delete(path); else await PutAsync(path, "changed");
        Assert.Equal(RunnerError.InvalidArtifact, (await Assert.ThrowsAsync<RunnerException>(() => PublishedArtifact.AdmitAsync(_root, _artifact))).Error);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SourceAndBundleSymbolicLinksRefuse(bool source)
    {
        var link = source ? Path.Combine(_root, "tools/e2e/link.ts") : Path.Combine(_artifact, "AppBundle", "linked");
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        File.CreateSymbolicLink(link, Path.Combine(_root, "app.cs"));
        Assert.Equal(RunnerError.InvalidArtifact, (await Assert.ThrowsAsync<RunnerException>(() => PublishedArtifact.AdmitAsync(_root, _artifact))).Error);
    }


    [Theory]
    [InlineData(IgnoreSource.RepositoryLocal, "engine/gpu/hidden.cs")]
    [InlineData(IgnoreSource.Global, "engine/gpu/hidden.cs")]
    [InlineData(IgnoreSource.RepositoryLocal, "tools/runtime/hidden.ts")]
    [InlineData(IgnoreSource.Global, "tools/runtime/hidden.ts")]
    [InlineData(IgnoreSource.RepositoryLocal, "assets/hidden.tscn")]
    [InlineData(IgnoreSource.Global, "assets/hidden.tscn")]
    [InlineData(IgnoreSource.RepositoryLocal, "Directory.Build.targets")]
    [InlineData(IgnoreSource.Global, "Directory.Build.targets")]
    public async Task IgnoreRulesCannotHideProductionInputs(IgnoreSource source, string path)
    {
        if (source == IgnoreSource.RepositoryLocal) await PutAsync(Path.Combine(_root, ".git/info/exclude"), path + "\n");
        else
        {
            var ignoreFile = Path.Combine(_artifact, "global-ignore");
            await PutAsync(ignoreFile, path + "\n");
            await Processes.GitAsync(_root, "config", "core.excludesFile", ignoreFile);
        }
        Write(path, "ignored production input");
        Assert.Equal(path, (await Processes.GitAsync(_root, "check-ignore", path)).Trim());
        var refusal = await Assert.ThrowsAsync<RunnerException>(() => PublishedArtifact.AdmitAsync(_root, _artifact));
        Assert.Equal(RunnerError.InvalidArtifact, refusal.Error);
        Assert.Contains(path, refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AuditedGeneratedOutputsAndNpmInternalLinksDoNotInvalidateTheArtifact()
    {
        foreach (var path in new[]
        {
            "Production/bin/Debug/net10.0/Production.dll", "Production/obj/project.assets.json",
            ".godot/imported/resource", ".tools/sdk/tool", ".runtime-build/runtime.js", ".anvil/run/summary.json",
            "TestResults/result.trx", "CuriousContraptions.web/AppBundle/index.html",
            "elements/elements.bundle.json", "CuriousContraptions.web/wwwroot/workshop-client.js",
            "node_modules/typescript/bin/tsc",
        }) Write(path, "generated");
        Directory.CreateDirectory(Path.Combine(_root, "node_modules/.bin"));
        File.CreateSymbolicLink(Path.Combine(_root, "node_modules/.bin/tsc"), "../typescript/bin/tsc");
        Assert.Equal(_revision, (await PublishedArtifact.AdmitAsync(_root, _artifact)).Receipt.SourceRevision);
    }

    [Theory]
    [InlineData("engine/bin/hidden.cs")]
    [InlineData("tools/runtime/obj/hidden.ts")]
    [InlineData("unknown/AppBundle/index.html")]
    [InlineData("CuriousContraptions.web/wwwroot/unexpected.js")]
    [InlineData("unknown.tmp")]
    public async Task GeneratedLookingUnknownInputsStillRefuse(string path)
    {
        await PutAsync(Path.Combine(_root, ".git/info/exclude"), "*");
        Write(path, "unknown");
        Assert.Equal(RunnerError.InvalidArtifact, (await Assert.ThrowsAsync<RunnerException>(() => PublishedArtifact.AdmitAsync(_root, _artifact))).Error);
    }

    [Theory]
    [InlineData("node_modules")]
    [InlineData("engine/linked")]
    public async Task RedirectedGeneratedRootsAndUnknownSourceDirectoriesRefuse(string path)
    {
        var full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        Directory.CreateSymbolicLink(full, _artifact);
        Assert.Equal(RunnerError.InvalidArtifact, (await Assert.ThrowsAsync<RunnerException>(() => PublishedArtifact.AdmitAsync(_root, _artifact))).Error);
    }

    [Fact]
    public async Task ExactGeneratedFileLinksAndTrackedOutputChangesRefuse()
    {
        Write("Production/obj/tracked.txt", "changed tracked output");
        Assert.Equal(RunnerError.InvalidArtifact, (await Assert.ThrowsAsync<RunnerException>(() => PublishedArtifact.AdmitAsync(_root, _artifact))).Error);
        Write("Production/obj/tracked.txt", "tracked");
        Directory.CreateDirectory(Path.Combine(_root, "elements"));
        File.CreateSymbolicLink(Path.Combine(_root, "elements/elements.bundle.json"), Path.Combine(_root, "app.cs"));
        Assert.Equal(RunnerError.InvalidArtifact, (await Assert.ThrowsAsync<RunnerException>(() => PublishedArtifact.AdmitAsync(_root, _artifact))).Error);
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("-1", true)]
    [InlineData("not-a-number", true)]
    [InlineData("0", false)]
    [InlineData("-1", false)]
    [InlineData("not-a-number", false)]
    public async Task InvalidCiIdentityRefusesAtProducerAndConsumer(string value, bool runId)
    {
        var valid = (await PublishedArtifact.AdmitAsync(_root, _artifact)).Receipt;
        var run = runId ? value : valid.CiRun;
        var attempt = runId ? valid.CiAttempt : value;
        Assert.Equal(RunnerError.InvalidArtifact,
            (await Assert.ThrowsAsync<RunnerException>(() => PublishedArtifact.RecordAsync(_root, _artifact, _revision, run, attempt))).Error);
        await PutAsync(Path.Combine(_artifact, PublishedArtifact.ReceiptName),
            JsonSerializer.Serialize(valid with { CiRun = run, CiAttempt = attempt }));
        Assert.Equal(RunnerError.InvalidArtifact, (await Assert.ThrowsAsync<RunnerException>(() => PublishedArtifact.AdmitAsync(_root, _artifact))).Error);
    }

    private static Task PutAsync(string path, string text) => File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync()
    {
        Directory.Delete(_root, true);
        Directory.Delete(_artifact, true);
        return ValueTask.CompletedTask;
    }
}
