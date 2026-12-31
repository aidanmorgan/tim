using System.Diagnostics;

namespace CuriousContraptions.TestRound;

/// <summary>Builds the test projects, always, and then runs the round on what was built. A program from before the last edit would pass
/// with the old code.</summary>
internal static class BuiltRound
{
    public static async Task<RoundResult> RunAsync(RoundOptions options, Deferral deferral, Limits limits, TextWriter output)
    {
        var clock = Stopwatch.StartNew();
        Directory.CreateDirectory(options.Logs);
        foreach (var project in options.Projects)
        {
            var name = Path.GetFileName(project);
            var (exitCode, text) = await BuildAsync(project).ConfigureAwait(false);
            var log = Path.Combine(options.Logs, $"{name}.build.log");
            await File.WriteAllTextAsync(log, text).ConfigureAwait(false);
            if (exitCode == 0) continue;
            var fault = new RoundFault(FaultKind.BuildFailed, name, $"its build ended with code {exitCode}; see {log}");
            await output.WriteLineAsync($"{text.Trim()}\n{fault}\nFAILED: no test was started").ConfigureAwait(false);
            return new([fault]);
        }
        await output.WriteLineAsync($"build: {clock.Elapsed:hh\\:mm\\:ss}").ConfigureAwait(false);
        return await new Round(options, [.. options.Projects.Select(Program)], deferral, limits, output).RunAsync().ConfigureAwait(false);
    }

    private static string Program(string project) => Path.Combine(project, "bin", "Debug", "net10.0", Path.GetFileName(project));

    private static async Task<(int ExitCode, string Text)> BuildAsync(string project)
    {
        var start = new ProcessStartInfo(TestProcess.Dotnet, ["build", project, "-c", "Debug", "--nologo", "-v", "quiet", "-noAutoResponse"])
        {
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        using var build = Process.Start(start) ?? throw new InvalidOperationException("dotnet build did not start.");
        var text = await Task.WhenAll(build.StandardOutput.ReadToEndAsync(), build.StandardError.ReadToEndAsync()).ConfigureAwait(false);
        await build.WaitForExitAsync().ConfigureAwait(false);
        return (build.ExitCode, string.Concat(text));
    }
}
