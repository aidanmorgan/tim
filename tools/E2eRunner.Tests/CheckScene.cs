using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace CuriousContraptions.E2eRunner.Tests;

/// <summary>A temporary folder where the real code check or the real Git hooks run, with stand-ins for every tool they start
/// (Fixtures/check-tool.sh).</summary>
internal sealed class CheckScene : IDisposable
{
    public const string OxlintFinding = """
        echo '{"diagnostics":[{"message":"Unexpected any.","code":"typescript(no-explicit-any)","severity":"error","filename":"bad.ts","labels":[{"span":{"offset":9,"length":3,"line":7,"column":2}}]}],"number_of_files":1}'
        exit 1
        """;

    /// <summary>The report of the gate tests in which the second of the two fails.</summary>
    public const string FailedGateTest = """
        echo "$clean" | sed -e 's/"test-passed","TestUniqueID":"2"/"test-failed","TestUniqueID":"2","Messages":["a catch-all"]/' -e 's/"TestsFailed":0/"TestsFailed":1/'

        """;

    private static readonly string StandIn = Path.Combine(TestRepository.Fixtures, "check-tool.sh");
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("check-scene-");
    private readonly string commands;

    public CheckScene()
    {
        Tree = folder.CreateSubdirectory("snapshot").FullName;
        Repository = folder.CreateSubdirectory("repository").FullName;
        Temporary = folder.CreateSubdirectory("temporary").FullName;
        Answers = folder.CreateSubdirectory("answers").FullName;
        commands = folder.CreateSubdirectory("commands").FullName;
        foreach (var command in new[] { "dotnet", "npm", "anvil" }) File.CreateSymbolicLink(Path.Combine(commands, command), StandIn);
        PlantTools(Tree);
    }

    /// <summary>The tree that is checked.</summary>
    public string Tree { get; }

    public string Repository { get; }

    /// <summary>The check's TMPDIR, so a test sees what it leaves behind.</summary>
    public string Temporary { get; }

    /// <summary>The default folder of the stand-ins' answers and of their list of starts.</summary>
    public string Answers { get; }

    public string[] Started => File.Exists(Path.Combine(Answers, "started")) ? File.ReadAllLines(Path.Combine(Answers, "started")) : [];

    /// <summary>Links the stand-ins to the places where the check looks for its tools, and TypeScript, which the check itself needs.</summary>
    public static void PlantTools(string tree)
    {
        var programs = Directory.CreateDirectory(Path.Combine(tree, "node_modules", ".bin")).FullName;
        foreach (var program in new[] { "ast-grep", "oxlint", "tsc", "depcruise", "node" }) File.CreateSymbolicLink(Path.Combine(programs, program), StandIn);
        var scripts = Directory.CreateDirectory(Path.Combine(tree, "tools", "lint")).FullName;
        foreach (var script in new[] { "no-suppressions.sh", "lint-canary.sh" }) File.CreateSymbolicLink(Path.Combine(scripts, script), StandIn);
        Directory.CreateSymbolicLink(Path.Combine(tree, "node_modules", "typescript"), Path.Combine(TestRepository.Root, "node_modules", "typescript"));
    }

    /// <summary>Lets the stand-in of a tool run these shell lines.</summary>
    public void Answer(string tool, string script) => File.WriteAllText(Path.Combine(Answers, tool), script + "\n");

    public Task<(int ExitCode, JsonElement Report)> CheckAsync(params string[] arguments) => CheckAsync(Answers, arguments);

    /// <summary>Runs the check as the hook does for a commit, which is this process.</summary>
    public async Task<(int ExitCode, JsonElement Report)> CheckCommitAsync(params string[] more)
    {
        Assert.Equal(0, (await RunAsync(Repository, "git", "init", "-q")).ExitCode);
        return await CheckAsync(["--commit", Repository, "--for", $"{Environment.ProcessId}", .. more]);
    }

    /// <summary>A stand-in wrote the number of the process to this file of the answers.</summary>
    public async Task AssertEndedAsync(string file)
    {
        var number = (await File.ReadAllTextAsync(Path.Combine(Answers, file), TestContext.Current.CancellationToken)).Trim();
        var state = await RunAsync(Tree, "ps", "-o", "stat=", "-p", number);
        // Nothing, or Z for a process that has ended and is not cleared away yet.
        Assert.True(state.Output.Trim() is "" or ['Z', ..], state.Output);
    }

    /// <summary>Runs the repository's check in the tree. Its output must be one line of JSON.</summary>
    public async Task<(int ExitCode, JsonElement Report)> CheckAsync(string answers, string[] arguments)
    {
        var (exitCode, output, error) = await RunAsync(Tree, answers, "node", [Path.Combine(TestRepository.Root, "tools", "lint", "check.ts"), .. arguments]);
        Assert.True(output.TrimEnd().Split('\n').Length == 1, output + error);
        using var report = JsonDocument.Parse(output);
        return (exitCode, report.RootElement.Clone());
    }

    public Task<ProcessResult> RunAsync(string directory, string program, params string[] arguments) => RunAsync(directory, Answers, program, arguments);

    private async Task<ProcessResult> RunAsync(string directory, string answers, string program, string[] arguments)
    {
        using var process = Start(directory, answers, program, arguments);
        var said = await Task.WhenAll(process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken), process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken));
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return new(process.ExitCode, said[0], said[1]);
    }

    /// <summary>Starts a program in the scene, for a test that acts while it runs.</summary>
    public Process Start(string directory, string program, params string[] arguments) => Start(directory, Answers, program, arguments);

    private Process Start(string directory, string answers, string program, string[] arguments)
    {
        var start = new ProcessStartInfo(program, arguments) { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        start.Environment.Remove("CSHARP_STATIC_GATE_BINLOGS");
        start.Environment.Remove("CSHARP_STATIC_GATE_REPOSITORY");
        start.Environment.Remove("CSHARP_GATE_STAGED_HOOK");
        // Nor may the project's real tools, which npm and some shells put on the path.
        var path = Environment.GetEnvironmentVariable("PATH")!.Split(':').Where(entry => !entry.EndsWith("node_modules/.bin", StringComparison.Ordinal));
        foreach (var (name, value) in new[]
        {
            ("PATH", string.Join(':', path.Prepend(commands))), ("TMPDIR", Temporary), ("STAND_IN", answers),
            ("GIT_CONFIG_NOSYSTEM", "1"), ("GIT_CONFIG_GLOBAL", "/dev/null"), ("GIT_AUTHOR_NAME", "scene"), ("GIT_AUTHOR_EMAIL", "scene@example.invalid"),
            ("GIT_COMMITTER_NAME", "scene"), ("GIT_COMMITTER_EMAIL", "scene@example.invalid"),
            // The shell of the caller wants the opposite of what the check needs, so only the check itself can set it right.
            ("UseSharedCompilation", "false"), ("SharedCompilationId", "shared"), ("MSBUILDDISABLENODEREUSE", "0"),
        }) start.Environment[name] = value;
        return Process.Start(start)!;
    }

    public void Dispose() => folder.Delete(recursive: true);
}
