using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace CuriousContraptions.E2eRunner.Tests;

/// <summary>The agents' hook that refuses a shell command which would skip the Git hooks, and lets every other command through.</summary>
public sealed class HookBypassTests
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
        using var answer = JsonDocument.Parse(await AskAsync(command));
        var decision = answer.RootElement.GetProperty("hookSpecificOutput");
        Assert.Equal(("PreToolUse", "deny"), (decision.GetProperty("hookEventName").GetString(), decision.GetProperty("permissionDecision").GetString()));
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
    public async Task AnyOtherCommandIsLetThrough(string command) => Assert.Equal("", await AskAsync(command));

    private static async Task<string> AskAsync(string command)
    {
        var start = new ProcessStartInfo("sh", [Path.Combine(TestRepository.Root, ".claude", "hooks", "no-hook-bypass.sh")])
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        using var hook = Process.Start(start)!;
        await hook.StandardInput.WriteAsync(JsonSerializer.Serialize(new { tool_name = "Bash", tool_input = new { command } }));
        hook.StandardInput.Close();
        var said = await Task.WhenAll(hook.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken), hook.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken));
        await hook.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.Equal((0, ""), (hook.ExitCode, said[1]));
        return said[0];
    }
}
