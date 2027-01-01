using System.Diagnostics;

namespace CuriousContraptions.TestRound;

/// <summary>Builds the test projects, always, and then runs the round on what was built. A program from before the last edit would pass
/// with the old code.</summary>
internal static class BuiltRound
{
    /// <param name="readSetup">Gives the setup for a project folder.</param>
    public static async Task<RoundResult> RunAsync(RoundOptions options, Func<string, Task<RunSetup>> readSetup, Deferral deferral, Limits limits, TextWriter output)
    {
        var clock = Stopwatch.StartNew();
        Directory.CreateDirectory(options.Logs);
        var passes = await PassRecord.OpenAsync(options, readSetup, output).ConfigureAwait(false);
        var programs = new List<string>();
        foreach (var project in options.Projects)
        {
            var name = Path.GetFileName(project);
            var target = Path.Combine(options.Logs, $"{name}.target.txt");
            File.Delete(target);
            var (exitCode, text) = await BuildAsync(project, target).ConfigureAwait(false);
            var log = Path.Combine(options.Logs, $"{name}.build.log");
            await File.WriteAllTextAsync(log, text).ConfigureAwait(false);
            var library = File.Exists(target) ? (await File.ReadAllTextAsync(target).ConfigureAwait(false)).Trim() : "";
            var program = Path.ChangeExtension(library, null);
            if (exitCode == 0 && File.Exists(library) && File.Exists(program))
            {
                programs.Add(program);
                continue;
            }
            var reason = exitCode != 0 ? $"its build ended with code {exitCode}" : $"its build names '{library}' as its result, and no test program is there";
            var fault = new RoundFault(FaultKind.BuildFailed, name, $"{reason}; see {log}");
            await RoundFault.SaveAsync(options.Logs, [fault]).ConfigureAwait(false);
            await output.WriteLineAsync($"{text.Trim()}\n{fault}\nFAILED: no test was started").ConfigureAwait(false);
            return new([fault]);
        }
        await output.WriteLineAsync($"build: {clock.Elapsed:hh\\:mm\\:ss}").ConfigureAwait(false);
        return await new Round(options, programs, deferral, limits, output, passes).RunAsync().ConfigureAwait(false);
    }

    /// <summary>Builds the project and has MSBuild write the path of what it built to a file. The target must be named: asked only for a
    /// property, MSBuild builds nothing and still ends with 0.</summary>
    private static async Task<(int ExitCode, string Text)> BuildAsync(string project, string target)
    {
        var start = new ProcessStartInfo(TestProcess.Dotnet, ["build", project, "-t:Build", "-c", "Debug", "--nologo", "-v", "quiet", "-noAutoResponse",
            "-getProperty:TargetPath", $"-getResultOutputFile:{target}"])
        {
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        TestProcess.KeepBuildsApart(start);
        using var build = Process.Start(start) ?? throw new InvalidOperationException("dotnet build did not start.");
        var text = await Task.WhenAll(build.StandardOutput.ReadToEndAsync(), build.StandardError.ReadToEndAsync()).ConfigureAwait(false);
        await build.WaitForExitAsync().ConfigureAwait(false);
        return (build.ExitCode, string.Concat(text));
    }
}
