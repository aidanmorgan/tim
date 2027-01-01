using System.Diagnostics;
using Xunit;

namespace CuriousContraptions.E2eRunner.Tests;

/// <summary>Git gives the programs of a hook the repository that it works for. On 1 January 2027 a test in the hook of a commit made its own
/// repository, and by that changed the settings of the real one.</summary>
public sealed class OutsideGitHooksTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("outside-git-hooks-");

    [Fact]
    public async Task TestsThatRunInAHookLeaveItsRepositoryAlone()
    {
        var repository = folder.CreateSubdirectory("repository").FullName;
        await File.WriteAllTextAsync(Path.Combine(repository, "kept.txt"), "kept", TestContext.Current.CancellationToken);
        await Processes.GitAsync(repository, "init", "-q", "-b", "main");
        await Processes.GitAsync(repository, "add", "-A");
        await Processes.GitAsync(repository, "-c", "user.name=Tester", "-c", "user.email=tester@example.invalid", "commit", "-q", "-m", "start");
        var before = await ReadAsync(repository);

        // The class makes a repository of its own, sets its user, and commits in it.
        var start = new ProcessStartInfo(TestRepository.Dotnet, [typeof(OutsideGitHooksTests).Assembly.Location, "-noColor", "-class", typeof(ArtifactTests).FullName!])
        {
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        start.Environment["GIT_DIR"] = Path.Combine(repository, ".git");
        start.Environment["GIT_INDEX_FILE"] = Path.Combine(repository, ".git", "index");
        start.Environment["GIT_WORK_TREE"] = repository;
        using var tests = Process.Start(start)!;
        var said = await Task.WhenAll(tests.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken), tests.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken));
        await tests.WaitForExitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(before, await ReadAsync(repository));
        Assert.True(tests.ExitCode == 0, string.Concat(said));
    }

    /// <summary>The settings, where HEAD points, the files of the index, the branches and tags with their commits, and the changed files.</summary>
    private static async Task<string[]> ReadAsync(string repository) =>
    [
        await File.ReadAllTextAsync(Path.Combine(repository, ".git", "config"), TestContext.Current.CancellationToken),
        await File.ReadAllTextAsync(Path.Combine(repository, ".git", "HEAD"), TestContext.Current.CancellationToken),
        await Processes.GitAsync(repository, "ls-files", "--stage"),
        await Processes.GitAsync(repository, "for-each-ref"),
        await Processes.GitAsync(repository, "-c", "core.bare=false", "status", "--porcelain"),
    ];

    public void Dispose() => folder.Delete(recursive: true);
}
