using Xunit;

namespace CuriousContraptions.E2eRunner.Tests;

/// <summary>The real Git hooks in a scratch repository, installed as tools/anvil/README.md says, with stand-in tools. oxlint has a finding
/// where a tree holds bad.ts.</summary>
public sealed class CommitHooksTests : IDisposable
{
    private const string Finding = "\"at\":\"bad.ts:7\"";
    private readonly CheckScene scene = new();
    private readonly string repository;
    private readonly string remote;

    public CommitHooksTests()
    {
        repository = scene.Repository;
        remote = Directory.CreateDirectory(Path.Combine(scene.Answers, "remote.git")).FullName;
        scene.Answer("oxlint", $"if [ -f bad.ts ]; then {CheckScene.OxlintFinding}\nelse echo \"$clean\"; fi");
    }

    [Fact]
    public async Task ACommitIsCheckedAsItIsStaged()
    {
        await CreateRepositoryAsync();
        var head = await GitAsync("rev-parse", "HEAD");
        await StageBadFileAsync();
        // The working tree is clean again; the index is not.
        File.Delete(Path.Combine(repository, "bad.ts"));
        var refused = await scene.RunAsync(repository, "git", "commit", "-m", "bad");
        Assert.NotEqual(0, refused.ExitCode);
        Assert.Contains(Finding, refused.Output + refused.Error, StringComparison.Ordinal);
        Assert.Equal(head, await GitAsync("rev-parse", "HEAD"));
        Assert.DoesNotContain(scene.Started, start => start.Contains("|anvil ", StringComparison.Ordinal));
    }

    /// <summary>The C# steps build the snapshot and run in the repository, and Anvil's own hook comes last.</summary>
    [Fact]
    public async Task ACleanCommitRunsTheCSharpStepsAndThenAnvil()
    {
        await CreateRepositoryAsync();
        await File.WriteAllTextAsync(Path.Combine(repository, "good.ts"), "", TestContext.Current.CancellationToken);
        await GitAsync("add", "good.ts");
        await GitAsync("commit", "-m", "good");
        Assert.Equal(9, scene.Started.Count(start => start.StartsWith("repository|", StringComparison.Ordinal) && start.Contains("|dotnet ", StringComparison.Ordinal)));
        Assert.Equal("repository||anvil hook pre-commit", scene.Started[^1]);
        Assert.DoesNotContain(Directory.GetFileSystemEntries(scene.Temporary), left => left.Contains("csharp-gate", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AMergeWithoutConflictsIsChecked()
    {
        await CreateRepositoryAsync();
        await CommitBadFileOnABranchAsync();
        await GitAsync("commit", "--no-verify", "--allow-empty", "-m", "main goes on");
        var head = await GitAsync("rev-parse", "HEAD");
        var refused = await scene.RunAsync(repository, "git", "merge", "--no-edit", "bad-branch");
        Assert.NotEqual(0, refused.ExitCode);
        Assert.Contains(Finding, refused.Output + refused.Error, StringComparison.Ordinal);
        Assert.Equal(head, await GitAsync("rev-parse", "HEAD"));
    }

    /// <summary>Git runs no hook for a cherry-pick, so the push is where it is caught. The working tree does not matter, nor the branch.</summary>
    [Theory]
    [InlineData("main")]
    [InlineData("lane")]
    public async Task ACherryPickThatNoHookSawIsRefusedAtThePush(string branch)
    {
        await CreateRepositoryAsync();
        await CommitBadFileOnABranchAsync();
        await GitAsync("push", "origin", $"HEAD:refs/heads/{branch}");
        var published = await GitAsync("ls-remote", "origin", branch);
        await GitAsync("cherry-pick", "bad-branch");
        File.Delete(Path.Combine(repository, "bad.ts"));
        var refused = await scene.RunAsync(repository, "git", "push", "origin", $"HEAD:refs/heads/{branch}");
        Assert.NotEqual(0, refused.ExitCode);
        Assert.Contains(Finding, refused.Output + refused.Error, StringComparison.Ordinal);
        Assert.Equal(published, await GitAsync("ls-remote", "origin", branch));
    }

    /// <summary>Every ref of one push is checked: here the second is the bad one. A push that deletes a branch has nothing to check.</summary>
    [Fact]
    public async Task EveryPushedRefIsCheckedAndADeletionIsNot()
    {
        await CreateRepositoryAsync();
        await CommitBadFileOnABranchAsync();
        await GitAsync("push", "origin", "HEAD:refs/heads/lane");
        await GitAsync("push", "origin", ":refs/heads/lane");
        var refused = await scene.RunAsync(repository, "git", "push", "origin", "main:refs/heads/first", "bad-branch:refs/heads/second");
        Assert.NotEqual(0, refused.ExitCode);
        Assert.Contains(Finding, refused.Output + refused.Error, StringComparison.Ordinal);
        Assert.Equal("", await GitAsync("ls-remote", "origin"));
    }

    /// <summary>Two refs of one push may name the same commit. It is checked once, and both arrive.</summary>
    [Theory]
    [InlineData("main:refs/heads/second")]
    [InlineData("light")]
    [InlineData("annotated")]
    public async Task ACommitPushedUnderTwoNamesIsCheckedOnce(string second)
    {
        await CreateRepositoryAsync();
        await GitAsync("tag", "light");
        await GitAsync("tag", "-a", "annotated", "-m", "a tag with a message");
        await GitAsync("push", "origin", "main:refs/heads/first", second);
        Assert.Single(scene.Started, start => start.Contains("|oxlint ", StringComparison.Ordinal));
        var arrived = await GitAsync("ls-remote", "origin");
        Assert.Contains("refs/heads/first", arrived, StringComparison.Ordinal);
        Assert.Contains($"/{second.Split('/')[^1]}\n", arrived, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APushedCommitWithoutTheCheckIsRefusedWithTheWayOut()
    {
        await CreateRepositoryAsync();
        await GitAsync("rm", "-q", "tools/lint/check.ts");
        await GitAsync("commit", "--no-verify", "-m", "an older tree");
        var commit = (await GitAsync("rev-parse", "HEAD")).Trim();
        var refused = await scene.RunAsync(repository, "git", "push", "origin", "main");
        Assert.NotEqual(0, refused.ExitCode);
        Assert.Contains($"commit {commit} has no code check; merge origin/main first", refused.Error, StringComparison.Ordinal);
        Assert.Equal("", await GitAsync("ls-remote", "origin"));
    }

    /// <summary>Git leaves both merges to a commit by hand, and that commit is checked.</summary>
    [Theory]
    [InlineData("bad.ts", "--no-ff", 1)]
    [InlineData("other.ts", "--squash", 0)]
    public async Task AMergeThatEndsWithACommitByHandIsChecked(string changedOnMain, string kind, int mergeEnd)
    {
        await CreateRepositoryAsync();
        await CommitBadFileOnABranchAsync();
        await File.WriteAllTextAsync(Path.Combine(repository, changedOnMain), "// main", TestContext.Current.CancellationToken);
        await GitAsync("add", "-A");
        await GitAsync("commit", "--no-verify", "-m", "main goes on");
        var head = await GitAsync("rev-parse", "HEAD");
        Assert.Equal(mergeEnd, (await scene.RunAsync(repository, "git", "merge", kind, "bad-branch")).ExitCode);
        await GitAsync("add", "-A");
        var refused = await scene.RunAsync(repository, "git", "commit", "-m", "merged");
        Assert.NotEqual(0, refused.ExitCode);
        Assert.Contains(Finding, refused.Output + refused.Error, StringComparison.Ordinal);
        Assert.Equal(head, await GitAsync("rev-parse", "HEAD"));
    }

    /// <summary>Git runs no check for the commits of a rebase, so the forced push is where they are caught.</summary>
    [Fact]
    public async Task ARebasedBranchIsRefusedAtTheForcedPush()
    {
        await CreateRepositoryAsync();
        await CommitBadFileOnABranchAsync();
        await GitAsync("commit", "--no-verify", "--allow-empty", "-m", "main goes on");
        await GitAsync("commit", "--no-verify", "--allow-empty", "-m", "a commit that the lane loses");
        await GitAsync("push", "origin", "main:refs/heads/lane");
        var published = await GitAsync("ls-remote", "origin", "lane");
        await GitAsync("switch", "-q", "bad-branch");
        await GitAsync("rebase", "main~1");
        var refused = await scene.RunAsync(repository, "git", "push", "--force", "origin", "HEAD:refs/heads/lane");
        Assert.NotEqual(0, refused.ExitCode);
        Assert.Contains(Finding, refused.Output + refused.Error, StringComparison.Ordinal);
        Assert.Equal(published, await GitAsync("ls-remote", "origin", "lane"));
    }

    /// <summary>With core.hooksPath set, Git would not run what is installed.</summary>
    [Fact]
    public async Task TheInstallationStopsAtAnotherHooksFolderAndSaysHowToRemoveTheSetting()
    {
        await CreateRepositoryAsync();
        var hook = Path.Combine(repository, ".git", "hooks", "pre-push");
        File.Delete(hook);
        await GitAsync("config", "core.hooksPath", "elsewhere");
        var stopped = await InstallAsync();
        Assert.Equal(1, stopped.ExitCode);
        Assert.Contains("elsewhere", stopped.Error, StringComparison.Ordinal);
        Assert.Contains("git config --local --unset-all core.hooksPath", stopped.Error, StringComparison.Ordinal);
        Assert.False(File.Exists(hook));
    }

    /// <summary>The installed hooks belong to every worktree. In one that has not merged them yet they say that nothing was checked, and why,
    /// and let Git go on.</summary>
    [Fact]
    public async Task ABranchWithoutTheHooksIsToldThatNothingWasChecked()
    {
        await CreateRepositoryAsync();
        await GitAsync("rm", "-q", ".githooks/pre-push", ".githooks/pre-merge-commit");
        await GitAsync("commit", "--no-verify", "-m", "an older tree");
        await GitAsync("branch", "side", "HEAD");
        await GitAsync("commit", "--no-verify", "--allow-empty", "-m", "goes on");
        await GitAsync("switch", "-q", "side");
        await GitAsync("commit", "--no-verify", "--allow-empty", "-m", "side goes on");

        var merged = await scene.RunAsync(repository, "git", "merge", "--no-edit", "main");
        Assert.Equal(0, merged.ExitCode);
        Assert.Contains("the code checks did NOT run", merged.Error, StringComparison.Ordinal);
        var pushed = await scene.RunAsync(repository, "git", "push", "origin", "HEAD:refs/heads/lane");
        Assert.Equal(0, pushed.ExitCode);
        Assert.Contains("the code checks did NOT run", pushed.Error, StringComparison.Ordinal);
    }

    /// <summary>Another hook of the same name stays as it is, and none of ours is installed beside it.</summary>
    [Fact]
    public async Task TheInstallationNamesAnExistingHookAndOverwritesNothing()
    {
        await CreateRepositoryAsync();
        var hooks = Path.Combine(repository, ".git", "hooks");
        var existing = Path.Combine(hooks, "pre-push");
        await File.WriteAllTextAsync(existing, "#!/bin/sh\n", TestContext.Current.CancellationToken);
        File.Delete(Path.Combine(hooks, "pre-commit"));
        var stopped = await InstallAsync();
        Assert.Equal(1, stopped.ExitCode);
        Assert.Contains("repository/.git/hooks/pre-push", stopped.Error, StringComparison.Ordinal);
        Assert.Equal("#!/bin/sh\n", await File.ReadAllTextAsync(existing, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(Path.Combine(hooks, "pre-commit")));
    }

    public void Dispose() => scene.Dispose();

    /// <summary>One commit on main with the hooks, the check and its stand-in tools, and an empty remote.</summary>
    private async Task CreateRepositoryAsync()
    {
        CheckScene.PlantTools(repository);
        foreach (var file in new[] { ".githooks/pre-commit", ".githooks/pre-merge-commit", ".githooks/pre-push", "tools/lint/check.ts", "tools/lint/start.ts", "tools/lint/check-tools.ts" })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(repository, file))!);
            File.Copy(Path.Combine(TestRepository.Root, file), Path.Combine(repository, file));
        }
        await GitAsync("init", "-q", "--bare", remote);
        await GitAsync("init", "-q", "-b", "main");
        await GitAsync("remote", "add", "origin", remote);
        await GitAsync("add", "-A");
        await GitAsync("commit", "-q", "-m", "start");
        // Twice, because a second worktree may do it again.
        Assert.Equal(0, (await InstallAsync()).ExitCode);
        Assert.Equal(0, (await InstallAsync()).ExitCode);
    }

    private Task<ProcessResult> InstallAsync() => scene.RunAsync(repository, "sh", Path.Combine(TestRepository.Root, "tools", "anvil", "install-hooks.sh"));

    private async Task StageBadFileAsync()
    {
        await File.WriteAllTextAsync(Path.Combine(repository, "bad.ts"), "", TestContext.Current.CancellationToken);
        await GitAsync("add", "bad.ts");
    }

    /// <summary>As if the commit came from a computer without the hooks. Ends on main.</summary>
    private async Task CommitBadFileOnABranchAsync()
    {
        await GitAsync("switch", "-q", "-c", "bad-branch");
        await StageBadFileAsync();
        await GitAsync("commit", "--no-verify", "-m", "bad");
        await GitAsync("switch", "-q", "main");
    }

    private async Task<string> GitAsync(params string[] arguments)
    {
        var result = await scene.RunAsync(repository, "git", arguments);
        Assert.True(result.ExitCode == 0, $"git {string.Join(' ', arguments)}: {result.Output}{result.Error}");
        return result.Output;
    }
}
