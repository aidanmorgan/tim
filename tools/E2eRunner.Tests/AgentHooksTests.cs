using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace CuriousContraptions.E2eRunner.Tests;

/// <summary>The agents' hooks that refuse a tool call: a shell command which would skip the Git hooks, and an edit in a lane that is behind
/// main. Everything else is let through.</summary>
public sealed class AgentHooksTests
{
    [Theory]
    [InlineData("git commit --no-verify -m x")]
    [InlineData("git commit -m x --no-verify")]
    [InlineData("git commit --no-verif -m x")]
    [InlineData("git commit '--no-verify' -m x")]
    [InlineData("git commit --no-\"verify\" -m x")]
    [InlineData("git commit \\\n  --no-verify -m x")]
    [InlineData("git commit -n -m x")]
    [InlineData("git commit -nm x")]
    [InlineData("git commit -anm x")]
    [InlineData("git commit -qF message.txt -n")]
    [InlineData("git commit -m \"$(cat <<'EOF'\nIt's a (long) message\nEOF\n)\" --no-verify")]
    [InlineData("git commit -m x > log.txt 2>&1 --no-verify")]
    [InlineData("git add . && git commit -nm x")]
    [InlineData("(cd lane; git commit -n)")]
    [InlineData("result=$(git commit -n -m x)")]
    [InlineData("if true; then git commit -n; fi")]
    [InlineData("nice -n 10 git commit --no-verify")]
    [InlineData("GIT_EDITOR=true git -C /tmp/lane commit -n")]
    [InlineData("/usr/bin/git commit -n")]
    [InlineData("git merge --squash --no-verify main")]
    [InlineData("git pull --no-verify")]
    [InlineData("git push --no-verify origin main")]
    [InlineData("git -c core.hooksPath=/dev/null commit -m x")]
    [InlineData("git -C lane -c CORE.HOOKSPATH= merge main")]
    [InlineData("git --config-env=core.hooksPath=EMPTY commit")]
    [InlineData("git config core.hooksPath /dev/null")]
    [InlineData("git config --local core.hookspath none")]
    [InlineData("git config set core.hooksPath none")]
    [InlineData("git config --unset core.hooksPath")]
    [InlineData("ANVIL_SKIP_HOOKS=1 git commit -m x")]
    [InlineData("export ANVIL_SKIP_HOOKS=1; git commit -m x")]
    [InlineData("env ANVIL_SKIP_HOOKS=1 git commit -m x")]
    [InlineData("CSHARP_GATE_STAGED_HOOK=1 git commit -m x")]
    [InlineData("env -u X git commit -n -m x")]
    [InlineData("sudo -u me git push --no-verify")]
    [InlineData("xargs -I {} git commit -n -m {}")]
    [InlineData("rtk git commit --no-verify -m x")]
    [InlineData("\\git commit -n -m x")]
    [InlineData("\"git\" commit -n -m x")]
    [InlineData("git log git commit -n")]
    [InlineData("size=$((1<<2))\ngit commit -n -m x")]
    [InlineData("((size = 1 << 2)); echo $size\ngit commit -n -m x")]
    [InlineData("cat <<EOF\ntext\n  EOF\nEOF\ngit commit -n -m x")]
    [InlineData("cat <<-EOF\n\ttext\n\tEOF\ngit commit -n -m x")]
    [InlineData("git commit -m $'It\\'s new' -n")]
    // No program runs here, but nothing tells echo from a program that starts git.
    [InlineData("echo git commit --no-verify")]
    public async Task ACommandThatSkipsTheHooksIsRefused(string command)
    {
        ReasonOfRefusal(await AskAboutCommandAsync(command));
    }

    [Theory]
    [InlineData("ls")]
    [InlineData("git commit -m 'Explain why --no-verify is refused'")]
    [InlineData("git commit -m \"No -n and no core.hooksPath\"")]
    [InlineData("git commit -m --no-verify")]
    [InlineData("git commit -mn")]
    [InlineData("git commit -am new")]
    [InlineData("git commit -F - <<'EOF'\ngit commit --no-verify\nANVIL_SKIP_HOOKS=1 git push\nEOF")]
    [InlineData("git commit -m \"$(cat <<'EOF'\nDon't use git commit -n\nEOF\n)\"")]
    [InlineData("cat <<EOF > notes.md && git status\ngit push --no-verify\nEOF")]
    [InlineData("rg -n -- '--no-verify' .githooks && git status")]
    [InlineData("rg 'ANVIL_SKIP_HOOKS=1' tools")]
    [InlineData("echo 'git commit --no-verify'")]
    [InlineData("rg 'git' commit -n")]
    [InlineData("git commit -m $'Don\\'t use -n here'")]
    [InlineData("git commit -F - <<'EOF'\n  EOF\ngit commit -n\nEOF")]
    [InlineData("git commit -F - <<EOF\n\tEOF\ngit commit -n\nEOF")]
    [InlineData("git commit -F - <<-EOF\n\tgit commit -n\n\tEOF")]
    [InlineData("rtk git commit -m x")]
    [InlineData("git grep -n -e --no-verify")]
    [InlineData("git log -n 3 --grep=--no-verify")]
    [InlineData("git status # git commit -n")]
    [InlineData("git commit -m x -- -n")]
    [InlineData("nice -n 10 git commit -m x")]
    [InlineData("git push -n origin main")]
    [InlineData("git merge -n main")]
    [InlineData("git merge --no-verify-signatures main")]
    [InlineData("git config core.hooksPath")]
    [InlineData("git config core.hooksPath 2>/dev/null || true")]
    [InlineData("git config --get core.hooksPath")]
    [InlineData("git config get core.hooksPath")]
    [InlineData("git -c core.pager=cat log -n 1")]
    public async Task AnyOtherCommandIsLetThrough(string command) => Assert.Equal("", await AskAboutCommandAsync(command));

    /// <summary>The file, and even its folders, may not exist yet.</summary>
    [Theory]
    [InlineData("work.cs")]
    [InlineData("new/folder/new.cs")]
    public async Task AnEditInACleanLaneBehindMainIsRefusedAndTheChangedRuleFilesAreNamed(string file)
    {
        using var scene = new CheckScene();
        var lane = await CreateLaneBehindMainAsync(scene);

        var reason = ReasonOfRefusal(await AskAboutEditAsync(scene, Path.Combine(lane, file)));

        Assert.Contains("'git merge origin/main'", reason, StringComparison.Ordinal);
        Assert.Contains("read the changed rules again", reason, StringComparison.Ordinal);
        Assert.Contains(await GitAsync(scene, lane, "rev-parse", "--short", "origin/main"), reason, StringComparison.Ordinal);
        Assert.Contains("AGENTS.md", reason, StringComparison.Ordinal);
        // An old lane would get a list of many skills, in which the rules are lost.
        Assert.DoesNotContain(".claude/skills", reason, StringComparison.Ordinal);
        Assert.DoesNotContain("other.cs", reason, StringComparison.Ordinal);
        Assert.DoesNotContain(".claude/rules/same.md", reason, StringComparison.Ordinal);
    }

    /// <summary>The commit hook may need more edits before it takes the work, so the lane is stopped only after its commit. A new file that
    /// was never staged is work too.</summary>
    [Theory]
    [InlineData("work.cs")]
    [InlineData("new/new.cs")]
    public async Task ALaneFinishesItsUncommittedWorkAndIsStoppedFromItsCommitToItsMerge(string name)
    {
        using var scene = new CheckScene();
        var lane = await CreateLaneBehindMainAsync(scene);
        var file = Path.Combine(lane, name);
        await WriteAsync(file, "// half done");

        using (var answer = JsonDocument.Parse(await AskAboutEditAsync(scene, file)))
        {
            var output = answer.RootElement.GetProperty("hookSpecificOutput");
            Assert.False(output.TryGetProperty("permissionDecision", out _));
            Assert.Contains("merge origin/main", output.GetProperty("additionalContext").GetString(), StringComparison.Ordinal);
        }

        await GitAsync(scene, lane, "add", "-A");
        await GitAsync(scene, lane, "commit", "-qm", "done");
        ReasonOfRefusal(await AskAboutEditAsync(scene, file));

        await GitAsync(scene, lane, "merge", "-q", "--no-edit", "origin/main");
        Assert.Equal("", await AskAboutEditAsync(scene, file));
    }

    [Fact]
    public async Task TheConflictsOfTheMergeCanBeEdited()
    {
        using var scene = new CheckScene();
        var lane = await CreateLaneBehindMainAsync(scene);
        await WriteAsync(Path.Combine(lane, "AGENTS.md"), "the lane's rules");
        await GitAsync(scene, lane, "commit", "-qam", "the lane's rules");
        Assert.Equal(1, (await scene.RunAsync(lane, "git", "merge", "origin/main")).ExitCode);

        Assert.Equal("", await AskAboutEditAsync(scene, Path.Combine(lane, "AGENTS.md")));
    }

    /// <summary>A detached worktree is a review or measuring copy.</summary>
    [Fact]
    public async Task AWorktreeWithoutABranchIsNoLane()
    {
        using var scene = new CheckScene();
        var lane = await CreateLaneBehindMainAsync(scene);
        await GitAsync(scene, lane, "switch", "-q", "--detach");

        Assert.Equal("", await AskAboutEditAsync(scene, Path.Combine(lane, "work.cs")));
    }

    /// <summary>Testers of the live game write their notes there while main moves. The folder may not exist yet.</summary>
    [Theory]
    [InlineData(".tools/playtest/notes.md")]
    [InlineData("scratch.log")]
    public async Task AFileThatGitIgnoresIsLetThroughInALaneBehindMain(string file)
    {
        using var scene = new CheckScene();
        var lane = await CreateLaneBehindMainAsync(scene);

        Assert.Equal("", await AskAboutEditAsync(scene, Path.Combine(lane, file)));
    }

    /// <summary>The primary checkout of the scene is behind main too.</summary>
    [Theory]
    [InlineData("work.cs")]
    [InlineData(".claude/worktrees/removed-lane/work.cs")]
    public async Task AFileOfThePrimaryCheckoutIsLetThrough(string file)
    {
        using var scene = new CheckScene();
        await CreateLaneBehindMainAsync(scene);

        Assert.Equal("", await AskAboutEditAsync(scene, Path.Combine(scene.Repository, file)));
    }

    /// <summary>Here the hook is this repository's own, and the lane belongs to the scene's.</summary>
    [Fact]
    public async Task ALaneOfAnotherRepositoryIsLetThrough()
    {
        using var scene = new CheckScene();
        var lane = await CreateLaneBehindMainAsync(scene);

        Assert.Equal("", await AskAsync(Path.Combine(TestRepository.Root, LaneHook), new { file_path = Path.Combine(lane, "work.cs") }));
    }

    /// <summary>Git fails in both: one folder is in no repository, and the other repository has no origin/main.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFolderThatOnlyLooksLikeALaneIsLetThroughWithoutAMessage(bool isRepository)
    {
        using var scene = new CheckScene();
        await CreateLaneBehindMainAsync(scene);
        var folder = Directory.CreateDirectory(Path.Combine(scene.Temporary, ".claude", "worktrees", "lane")).FullName;
        if (isRepository) await GitAsync(scene, folder, "init", "-q");

        Assert.Equal("", await AskAboutEditAsync(scene, Path.Combine(folder, "work.cs")));
    }

    /// <summary>A hook that cannot read its input must not look like one that found nothing. Exit 1 is shown and refuses nothing; exit 2
    /// would refuse.</summary>
    [Theory]
    [InlineData("", true, "the input is empty")]
    [InlineData("not JSON", true, "parse error")]
    [InlineData("", false, "not found")]
    public async Task AnInputThatTheLaneHookCannotReadIsAVisibleHookError(string input, bool hasJq, string cause)
    {
        var result = await RunAsync(Path.Combine(TestRepository.Root, LaneHook), input, hasJq ? Environment.GetEnvironmentVariable("PATH")! : "/no-such-folder");

        Assert.Equal((1, ""), (result.ExitCode, result.Output));
        Assert.Contains(cause, Assert.Single(result.Error.TrimEnd().Split('\n')), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEditThatGitCannotJudgeIsLetThroughWithAMessage()
    {
        using var scene = new CheckScene();
        var lane = await CreateLaneBehindMainAsync(scene);
        await GitAsync(scene, lane, "update-ref", "-d", "refs/remotes/origin/main");

        using var answer = JsonDocument.Parse(await AskAboutEditAsync(scene, Path.Combine(lane, "work.cs")));
        Assert.Contains("could not", answer.RootElement.GetProperty("hookSpecificOutput").GetProperty("additionalContext").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public void EveryEditAndWriteAsksTheLaneHook()
    {
        using var settings = JsonDocument.Parse(TestRepository.Read(".claude/settings.json"));
        var commands = settings.RootElement.GetProperty("hooks").GetProperty("PreToolUse").EnumerateArray()
            .Where(entry => entry.GetProperty("matcher").GetString() == "Edit|Write")
            .SelectMany(entry => entry.GetProperty("hooks").EnumerateArray()).Select(hook => hook.GetProperty("command").GetString());
        Assert.Contains($"sh \"$CLAUDE_PROJECT_DIR/{LaneHook}\"", commands);
    }

    private const string LaneHook = ".claude/hooks/lane-current.sh";

    /// <summary>A repository with the real hook, and a clean lane on a branch. origin/main is one commit ahead of the lane and of the primary
    /// checkout.</summary>
    private static async Task<string> CreateLaneBehindMainAsync(CheckScene scene)
    {
        var repository = scene.Repository;
        await GitAsync(scene, repository, "init", "-q", "-b", "main");
        foreach (var file in new[] { "AGENTS.md", "work.cs", "other.cs", ".claude/skills/publish/SKILL.md", ".claude/rules/same.md" })
            await WriteAsync(Path.Combine(repository, file), "first");
        await WriteAsync(Path.Combine(repository, ".gitignore"), "*.log\n.tools/");
        Directory.CreateDirectory(Path.Combine(repository, ".claude", "hooks"));
        File.Copy(Path.Combine(TestRepository.Root, LaneHook), Path.Combine(repository, LaneHook));
        await GitAsync(scene, repository, "add", "-A");
        await GitAsync(scene, repository, "commit", "-qm", "start");
        var lane = Path.Combine(repository, ".claude", "worktrees", "lane");
        await GitAsync(scene, repository, "worktree", "add", "-q", "-b", "lane", lane);
        foreach (var file in new[] { "AGENTS.md", "other.cs", ".claude/skills/publish/SKILL.md" })
            await WriteAsync(Path.Combine(repository, file), "second");
        await GitAsync(scene, repository, "commit", "-qam", "main moves");
        await GitAsync(scene, repository, "update-ref", "refs/remotes/origin/main", "main");
        await GitAsync(scene, repository, "reset", "-q", "--hard", "main~1");
        return lane;
    }

    private static async Task WriteAsync(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, text + "\n", TestContext.Current.CancellationToken);
    }

    private static async Task<string> GitAsync(CheckScene scene, string directory, params string[] arguments)
    {
        var result = await scene.RunAsync(directory, "git", arguments);
        Assert.True(result.ExitCode == 0, $"git {string.Join(' ', arguments)}: {result.Output}{result.Error}");
        return result.Output.Trim();
    }

    private static string ReasonOfRefusal(string said)
    {
        using var answer = JsonDocument.Parse(said);
        var decision = answer.RootElement.GetProperty("hookSpecificOutput");
        Assert.Equal(("PreToolUse", "deny"), (decision.GetProperty("hookEventName").GetString(), decision.GetProperty("permissionDecision").GetString()));
        return decision.GetProperty("permissionDecisionReason").GetString()!;
    }

    private static Task<string> AskAboutCommandAsync(string command) =>
        AskAsync(Path.Combine(TestRepository.Root, ".claude", "hooks", "no-hook-bypass.sh"), new { command });

    private static Task<string> AskAboutEditAsync(CheckScene scene, string file) =>
        AskAsync(Path.Combine(scene.Repository, LaneHook), new { file_path = file });

    private static async Task<string> AskAsync(string script, object toolInput)
    {
        var result = await RunAsync(script, JsonSerializer.Serialize(new { tool_input = toolInput }), Environment.GetEnvironmentVariable("PATH")!);
        Assert.Equal((0, ""), (result.ExitCode, result.Error));
        return result.Output;
    }

    private static async Task<ProcessResult> RunAsync(string script, string input, string path)
    {
        var start = new ProcessStartInfo("sh", [script])
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        start.Environment["PATH"] = path;
        using var hook = Process.Start(start)!;
        await hook.StandardInput.WriteAsync(input);
        hook.StandardInput.Close();
        var said = await Task.WhenAll(hook.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken), hook.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken));
        await hook.WaitForExitAsync(TestContext.Current.CancellationToken);
        return new(hook.ExitCode, said[0], said[1]);
    }
}
