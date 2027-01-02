using System.Diagnostics;
using System.Text.RegularExpressions;
using Xunit;

namespace CuriousContraptions.E2eRunner.Tests;

/// <summary>The real Git hooks in a scratch repository, installed as tools/anvil/README.md says, with stand-in tools. oxlint has a finding
/// where a tree holds bad.ts.</summary>
public sealed partial class CommitHooksTests : IDisposable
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

    /// <summary>Git commits what is staged when the hook ends. Anvil's hook is its last program, so a file staged then was seen by no check.</summary>
    [Fact]
    public async Task ACommitWhoseStagedFilesChangeDuringItsCheckIsRefused()
    {
        await CreateRepositoryAsync();
        var head = await GitAsync("rev-parse", "HEAD");
        scene.Answer("anvil", "touch late.ts; git add late.ts");
        var refused = await scene.RunAsync(repository, "git", "commit", "--allow-empty", "-m", "good");
        Assert.NotEqual(0, refused.ExitCode);
        Assert.Contains("the staged files changed while this commit was checked", refused.Error, StringComparison.Ordinal);
        Assert.Equal(head, await GitAsync("rev-parse", "HEAD"));
    }

    /// <summary>Git gives the hook another index file for these two, which holds what this commit takes.</summary>
    [Theory]
    [InlineData("-a")]
    [InlineData("package.ts")]
    public async Task ACommitThatStagesItsFilesItselfIsMade(string files)
    {
        await CreateRepositoryAsync();
        var file = Path.Combine(repository, "package.ts");
        await File.WriteAllTextAsync(file, "", TestContext.Current.CancellationToken);
        await GitAsync("add", "package.ts");
        await GitAsync("commit", "--no-verify", "-m", "a file");
        await File.WriteAllTextAsync(file, "// changed", TestContext.Current.CancellationToken);
        await GitAsync("commit", "-m", "good", files);
        Assert.Equal("// changed", await GitAsync("show", "HEAD:package.ts"));
    }

    /// <summary>A name from an ended check, or the short try of another waiting one, once named a process that had nothing to do with the wait,
    /// and the rules say to end the named process when a check hangs. Saying each time that the holder is not known yet filled the output.
    /// Here the holder writes its name only when the commit already waits for it: nothing else may be said before, and the name only once.</summary>
    [Fact]
    public async Task ACommitThatWaitsSaysNothingUntilItsHolderHasWrittenItsNameAndThenNamesItOnce()
    {
        await CreateRepositoryAsync();
        var file = Path.Combine(repository, ".git", "commit-check.lock");
        var ended = (await scene.RunAsync(repository, "sh", "-c", "echo $$")).Output.Trim();
        await File.WriteAllTextAsync(file, $"/old (process {ended}, since 01:02:03)\n", TestContext.Current.CancellationToken);
        Assert.Equal(0, (await scene.RunAsync(scene.Answers, "mkfifo", "reached", "release")).ExitCode);
        using var holder = scene.Start(repository, "lockf", "-k", file, "sh", "-c", "echo > \"$STAND_IN/reached\"; read -r _ < \"$STAND_IN/release\"");
        Assert.Equal(0, (await scene.RunAsync(repository, "cat", Path.Combine(scene.Answers, "reached"))).ExitCode);
        using var commit = StartCommit("repository");
        try
        {
            // The commit sleeps in this program while it waits.
            while ((await scene.RunAsync(repository, "pgrep", "-f", $"{file} /usr/bin/true")).ExitCode != 0) Assert.False(commit.HasExited);
            // .NET refuses to write to a file that another process has locked.
            Assert.Equal(0, (await scene.RunAsync(repository, "sh", "-c", "echo \"$1\" > \"$2\"", "sh", $"/other (process {holder.Id}, since 04:05:06)", file)).ExitCode);
            Assert.Equal($"This commit check is number 1 in the line. Checked now: /other (process {holder.Id}, since 04:05:06).", await ReadWaitAsync(commit));
            await ReleaseAsync();
            await AssertCommittedAsync(commit);
        }
        finally { EndAll(holder, commit); }
    }

    /// <summary>Four checks at once took the computer to a load of 72. When the second commit has said that it waits, the check of the first
    /// goes on for two more seconds and then has steps left. A check that did not wait would start its tools in that time. Two arrive at once:
    /// they get different numbers, which decide who goes first. The file must stay, without a name: a later check would otherwise lock a new
    /// file of the same name.</summary>
    [Fact]
    public async Task ACommitStartsNoToolBeforeTheCheckOfAnotherWorktreeHasEnded()
    {
        using var first = await StartCommitThatStopsInItsCheckAsync();
        await GitAsync("worktree", "add", "-q", Path.Combine(scene.Answers, "other-lane"));
        using var second = StartCommit("lane");
        using var third = StartCommit("other-lane");
        string[] said;
        try
        {
            said = [await ReadWaitAsync(second), await ReadWaitAsync(third)];
            Assert.All(said, line => Assert.Matches(@"^This commit check is number [12] in the line\. Checked now: \S*/repository \(process \d+, since \d\d:\d\d:\d\d\)\.", line));
            await ReleaseAsync();
            await AssertCommittedAsync(first);
            // Nobody reads the same line twice, however long the wait.
            Assert.DoesNotContain(said[0], await AssertCommittedAsync(second), StringComparison.Ordinal);
            Assert.DoesNotContain(said[1], await AssertCommittedAsync(third), StringComparison.Ordinal);
        }
        finally { EndAll(first, second, third); }
        // npm and Anvil's hook run outside the lock, before and after the check.
        var folders = scene.Started.Where(start => !start.Contains("|npm ", StringComparison.Ordinal) && !start.Contains("|anvil ", StringComparison.Ordinal))
            .Select(start => start.Split('|')[0]).ToArray();
        // A check works in its own snapshot, then in its worktree, then in its snapshot again. With two at a time these would mix.
        var turns = folders.Where((folder, index) => index == 0 || folder != folders[index - 1]).ToArray();
        Assert.True(turns.Length == 9, string.Join('\n', turns));
        Assert.Equal("repository", turns[1]);
        Assert.Equal(said[0].Contains("number 1 ", StringComparison.Ordinal) ? ["lane", "other-lane"] : ["other-lane", "lane"], new[] { turns[4], turns[7] });
        Assert.Single(said, line => line.Contains("number 1 ", StringComparison.Ordinal));
        Assert.Equal(3, new[] { turns[0], turns[3], turns[6] }.Distinct().Count());
        Assert.Equal([turns[0], turns[3], turns[6]], [turns[2], turns[5], turns[8]]);
        Assert.Equal("", await File.ReadAllTextAsync(Path.Combine(repository, ".git", "commit-check.lock"), TestContext.Current.CancellationToken));
    }

    /// <summary>On 2 January 2027 a commit that waited was overtaken for 31 minutes. Here three wait, each of them already in the line when the
    /// next one comes. The first of them is suspended while the lock becomes free: a check that waits only for the lock, whatever number it
    /// says, would go on in its place at once. In the second case the one in the middle is killed, and nobody waits for it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CommitsThatWaitAreCheckedInTheOrderInWhichTheyCame(bool theMiddleOneIsKilled)
    {
        using var first = await StartCommitThatStopsInItsCheckAsync();
        foreach (var name in new[] { "b", "c" }) await GitAsync("worktree", "add", "-q", Path.Combine(scene.Answers, name));
        using var second = StartCommit("lane");
        await ReadWaitAsync(second);
        using var third = StartCommit("b");
        await ReadWaitAsync(third);
        using var fourth = StartCommit("c");
        var suspended = await FindCheckAsync("lane");
        try
        {
            await ReadWaitAsync(fourth);
            string[] behind = [await FindCheckAsync("b"), await FindCheckAsync("c")];
            await SignalAsync("-STOP", suspended);
            if (theMiddleOneIsKilled)
            {
                await SignalAsync("-KILL", behind[0]);
                behind = behind[1..];
            }
            await ReleaseAsync();
            await AssertCommittedAsync(first);
            // The lock is free now. Whoever is behind either waits for a place, or starts its tools: then the order is broken.
            foreach (var check in behind)
            {
                while (CheckedSnapshots() == 1 && !await WaitsForAPlaceAsync(check)) Assert.False(fourth.HasExited);
            }
            Assert.True(CheckedSnapshots() == 1, "A commit behind the suspended one was checked before it.");
            await SignalAsync("-CONT", suspended);
            await AssertCommittedAsync(second);
            if (!theMiddleOneIsKilled) await AssertCommittedAsync(third);
            await AssertCommittedAsync(fourth);
        }
        finally
        {
            try { await scene.RunAsync(repository, "kill", "-CONT", suspended); }
            finally { EndAll(first, second, third, fourth); }
        }
        Assert.Equal(theMiddleOneIsKilled ? ["repository", "lane", "c"] : ["repository", "lane", "b", "c"], LanesInTheOrderOfTheirChecks());
        Assert.Empty(Directory.GetFiles(Path.Combine(repository, ".git", "commit-check-line")));
    }

    [Fact]
    public async Task ACommitThatWaitsSaysItsNumberAndWhoIsAheadAndSaysItAgainWhenThatChanges()
    {
        using var first = await StartCommitThatStopsInItsCheckAsync();
        foreach (var name in new[] { "b", "c" }) await GitAsync("worktree", "add", "-q", Path.Combine(scene.Answers, name));
        using var second = StartCommit("lane");
        var behindOne = await ReadWaitAsync(second);
        using var third = StartCommit("b");
        var behindTwo = await ReadWaitAsync(third);
        using var fourth = StartCommit("c");
        try
        {
            var behindThree = await ReadWaitAsync(fourth);
            Assert.Matches(@"number 1 in the line\. Checked now: \S*/repository \([^)]+\)\.$", behindOne);
            Assert.Matches(@"number 2 in the line\. Checked now: \S*/repository \([^)]+\)\. Ahead of it: \S*/lane \([^)]+\)\.$", behindTwo);
            Assert.Matches(@"number 3 in the line\. Checked now: \S*/repository \([^)]+\)\. Ahead of it: \S*/lane \([^)]+\); \S*/b \([^)]+\)\.$", behindThree);
            await SignalAsync("-KILL", NamedProcess().Matches(behindThree)[^1].Value);
            Assert.Equal(behindTwo, await fourth.StandardError.ReadLineAsync(TestContext.Current.CancellationToken));
            await ReleaseAsync();
            await AssertCommittedAsync(first);
            await AssertCommittedAsync(second);
            await AssertCommittedAsync(fourth);
        }
        finally { EndAll(first, second, third, fourth); }
    }

    /// <summary>After a restart the files of the line are still there, and the number of an ended process can belong to another one: here to
    /// this test. Such a place is not announced as ahead, keeps nobody waiting, and goes away.</summary>
    [Fact]
    public async Task APlaceThatItsCommitLeftBehindKeepsNobodyWaiting()
    {
        using var first = await StartCommitThatStopsInItsCheckAsync();
        var line = Directory.CreateDirectory(Path.Combine(repository, ".git", "commit-check-line")).FullName;
        await File.WriteAllTextAsync(Path.Combine(line, "7"), $"/old (process {Environment.ProcessId}, since 01:02:03)\n", TestContext.Current.CancellationToken);
        using var second = StartCommit("lane");
        try
        {
            Assert.DoesNotContain("/old", await ReadWaitAsync(second), StringComparison.Ordinal);
            await ReleaseAsync();
            await AssertCommittedAsync(first);
            await AssertCommittedAsync(second);
        }
        finally { EndAll(first, second); }
        Assert.Empty(Directory.GetFiles(line));
    }

    /// <summary>The message names a process that is safe to end: its tools end with it. They also end when the commit itself is ended.
    /// A process that is killed outright can end nothing and tidy nothing, and the next commit goes on all the same.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task ACommitGoesOnWhenTheCheckThatItWaitsForIsEnded(bool byTheNamedProcess, bool outright)
    {
        using var first = await StartCommitThatStopsInItsCheckAsync();
        using var second = StartCommit("lane");
        try
        {
            var named = NamedProcess().Match(await ReadWaitAsync(second)).Value;
            Assert.Equal(0, (await scene.RunAsync(repository, "kill", outright ? "-KILL" : "-TERM", byTheNamedProcess ? named : $"{first.Id}")).ExitCode);
            await first.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.NotEqual(0, first.ExitCode);
            await AssertCommittedAsync(second);
            if (outright) await scene.RunAsync(repository, "sh", "-c", "kill -KILL \"$(cat \"$STAND_IN/stopped\")\"");
            await scene.AssertEndedAsync("stopped");
        }
        finally { EndAll(first, second); }
    }

    /// <summary>The output of the ended commit closes when the last process of its hook has ended, and the other check still runs then.</summary>
    [Fact]
    public async Task ACommitThatIsEndedWhileItWaitsIsNeverChecked()
    {
        using var first = await StartCommitThatStopsInItsCheckAsync();
        using var second = StartCommit("lane");
        try
        {
            await ReadWaitAsync(second);
            second.Kill();
            Assert.Contains($"The commit, process {second.Id}, has ended.", await second.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
            await ReleaseAsync();
            await AssertCommittedAsync(first);
        }
        finally { EndAll(first, second); }
        Assert.DoesNotContain(scene.Started, start => start.StartsWith("lane|", StringComparison.Ordinal));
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

    /// <summary>The merge hook does not look for late files, because Git has written the merge's files down before it runs the hook. The late
    /// file stays staged, so the next commit checks it.</summary>
    [Fact]
    public async Task AFileStagedWhileAMergeIsCheckedIsNotInTheMerge()
    {
        await CreateRepositoryAsync();
        await GitAsync("switch", "-q", "-c", "good-branch");
        await File.WriteAllTextAsync(Path.Combine(repository, "good.ts"), "", TestContext.Current.CancellationToken);
        await GitAsync("add", "good.ts");
        await GitAsync("commit", "--no-verify", "-m", "good");
        await GitAsync("switch", "-q", "main");
        await GitAsync("commit", "--no-verify", "--allow-empty", "-m", "main goes on");
        scene.Answer("oxlint", $"cd '{repository}'; touch late.ts; git add late.ts; echo \"$clean\"");
        await GitAsync("merge", "--no-edit", "good-branch");
        Assert.Equal("good.ts\n", await GitAsync("ls-tree", "--name-only", "HEAD", "good.ts", "late.ts"));
        Assert.Equal("late.ts\n", await GitAsync("diff", "--cached", "--name-only"));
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

    /// <summary>Creates a second worktree and starts a commit in the first. Its check stops in a C# step until <see cref="ReleaseAsync"/>.</summary>
    private async Task<Process> StartCommitThatStopsInItsCheckAsync()
    {
        await CreateRepositoryAsync();
        await GitAsync("worktree", "add", "-q", Path.Combine(scene.Answers, "lane"));
        // A process that opens a fifo waits until another one opens its other end.
        Assert.Equal(0, (await scene.RunAsync(scene.Answers, "mkfifo", "reached", "release")).ExitCode);
        scene.Answer("staged-tests", """
            if [ "$(basename "$PWD")" = repository ]; then
                echo $$ > "$STAND_IN/stopped"
                echo > "$STAND_IN/reached"
                read -r _ < "$STAND_IN/release"
                sleep 2
            fi
            """);
        var commit = StartCommit("repository");
        Assert.Equal(0, (await scene.RunAsync(repository, "cat", Path.Combine(scene.Answers, "reached"))).ExitCode);
        return commit;
    }

    private Process StartCommit(string worktree) =>
        scene.Start(worktree == "repository" ? repository : Path.Combine(scene.Answers, worktree), "git", "commit", "--allow-empty", "-m", "good");

    /// <summary>A check runs its C# steps in its worktree, and everything else in a snapshot or outside its turn.</summary>
    private string[] LanesInTheOrderOfTheirChecks() =>
        [.. scene.Started.Where(start => start.Contains("|dotnet ", StringComparison.Ordinal)).Select(start => start.Split('|')[0]).Distinct()];

    /// <summary>The process of the check of a worktree's commit. The path is this scene's own, so no other check on the computer matches.</summary>
    private async Task<string> FindCheckAsync(string lane)
    {
        var found = (await scene.RunAsync(repository, "pgrep", "-f", "--", $"--commit .*{Path.Combine(scene.Answers, lane)} --for ")).Output.Trim();
        Assert.Matches(@"^\d+$", found);
        return found;
    }

    /// <summary>A waiting check sleeps in lockf, which names the file that it waits for.</summary>
    private async Task<bool> WaitsForAPlaceAsync(string check) =>
        (await scene.RunAsync(repository, "pgrep", "-P", check, "-f", "/commit-check-line/[0-9]+ /usr/bin/true")).ExitCode == 0;

    /// <summary>How many commits had a tool of their check started: each has its own snapshot. npm runs there before the commit has the turn.</summary>
    private int CheckedSnapshots() =>
        scene.Started.Where(start => start.StartsWith("csharp-gate.", StringComparison.Ordinal) && !start.Contains("|npm ", StringComparison.Ordinal))
            .Select(start => start.Split('|')[0]).Distinct().Count();

    private async Task SignalAsync(string signal, string process) =>
        Assert.Equal(0, (await scene.RunAsync(repository, "kill", signal, process)).ExitCode);

    private async Task ReleaseAsync() =>
        Assert.Equal(0, (await scene.RunAsync(repository, "sh", "-c", "echo > \"$STAND_IN/release\"")).ExitCode);

    /// <summary>The stand-in of npm writes an empty line before.</summary>
    private static async Task<string> ReadWaitAsync(Process commit)
    {
        Assert.Equal("", await commit.StandardError.ReadLineAsync(TestContext.Current.CancellationToken));
        return await commit.StandardError.ReadLineAsync(TestContext.Current.CancellationToken) ?? throw new InvalidOperationException("The commit ended without a word.");
    }

    /// <summary>Returns what the commit still said.</summary>
    private static async Task<string> AssertCommittedAsync(Process commit)
    {
        var error = await commit.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await commit.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.True(commit.ExitCode == 0, error);
        return error;
    }

    private static void EndAll(params Process[] commits)
    {
        foreach (var commit in commits.Where(commit => !commit.HasExited)) commit.Kill(entireProcessTree: true);
    }

    [GeneratedRegex(@"(?<=\(process )\d+")]
    private static partial Regex NamedProcess();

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
