using System.Diagnostics;
using CuriousContraptions.TestRound;
using Xunit;

namespace CuriousContraptions.E2eRunner.Tests;

/// <summary>These tests change the environment of their own process, so no other test runs beside them.</summary>
[CollectionDefinition(DisableParallelization = true)]
public sealed class ChangesTheEnvironment;

/// <summary>A broken compiler server that a test had started once served the builds of every worktree.</summary>
[Collection<ChangesTheEnvironment>]
public sealed class RoundBuildSettingsTests : IDisposable
{
    private static readonly string[] Settings = ["UseSharedCompilation", "MSBUILDDISABLENODEREUSE"];
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("round-settings-");

    /// <summary>The project's build and its test program write down what they get. The round starts with the opposite, because the round that
    /// runs this test hands its own right settings down.</summary>
    [Fact]
    public async Task ARoundKeepsItsBuildAndItsTestsApartFromOtherBuilds()
    {
        var project = folder.CreateSubdirectory("Sample").FullName;
        var program = Path.Combine(project, "Sample");
        await File.WriteAllTextAsync(Path.Combine(project, "Sample.csproj"), """
            <Project DefaultTargets="Build">
              <PropertyGroup><TargetPath>$(MSBuildProjectDirectory)/Sample.dll</TargetPath></PropertyGroup>
              <Target Name="Restore" />
              <Target Name="Build">
                <WriteLinesToFile File="$(MSBuildProjectDirectory)/build.txt" Lines="$(UseSharedCompilation) $(MSBUILDDISABLENODEREUSE)" />
              </Target>
            </Project>
            """, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync($"{program}.dll", "", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(program, "#!/bin/sh\necho \"$UseSharedCompilation $MSBUILDDISABLENODEREUSE\" > \"$0.txt\"\n", TestContext.Current.CancellationToken);
        Assert.Equal(0, (await Processes.RunAsync("chmod", ["+x", program])).ExitCode);

        var before = Settings.Select(Environment.GetEnvironmentVariable).ToArray();
        try
        {
            Environment.SetEnvironmentVariable(Settings[0], "true");
            Environment.SetEnvironmentVariable(Settings[1], "0");
            await BuiltRound.RunAsync(RoundOptions.Parse(["--logs", Path.Combine(folder.FullName, "logs"), "--times", Path.Combine(folder.FullName, "times.json"), project]),
                _ => Task.FromResult(new RunSetup("10.0.1", "v26.0.0", new Dictionary<OutsideSetting, string>())), new("Sample", []), TestRoundTests.Generous, TextWriter.Null);
        }
        finally
        {
            foreach (var (name, value) in Settings.Zip(before)) Environment.SetEnvironmentVariable(name, value);
        }
        foreach (var said in new[] { "build.txt", "Sample.txt" })
            Assert.Equal("false 1", (await File.ReadAllTextAsync(Path.Combine(project, said), TestContext.Current.CancellationToken)).Trim());
    }

    /// <summary>An ordinary project, one with another SDK, and one below a Directory.Build.props of its own. A build that names a server of its
    /// own, as the commit check does, may have it.</summary>
    [Theory]
    [InlineData("CuriousContraptions.tests")]
    [InlineData("CuriousContraptions.web")]
    [InlineData("CuriousContraptions.FlatBuffers")]
    public async Task NoProjectUsesTheCompilerServerThatAllBuildsShare(string project)
    {
        Assert.Equal("false", await ReadSharedCompilationAsync(project, null));
        Assert.NotEqual("false", await ReadSharedCompilationAsync(project, "own"));
    }

    private static async Task<string> ReadSharedCompilationAsync(string project, string? server)
    {
        var start = new ProcessStartInfo(TestRepository.Dotnet, ["msbuild", Path.Combine(TestRepository.Root, project, $"{project}.csproj"), "-getProperty:UseSharedCompilation", "-nologo", "-noAutoResponse"])
        {
            RedirectStandardOutput = true,
        };
        // A round hands its own settings down; here the project alone must decide.
        start.Environment.Remove("UseSharedCompilation");
        start.Environment.Remove("SharedCompilationId");
        if (server is not null) start.Environment["SharedCompilationId"] = server;
        using var query = Process.Start(start)!;
        var said = await query.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await query.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.True(query.ExitCode == 0, said);
        return said.Trim();
    }

    public void Dispose() => folder.Delete(recursive: true);
}
