using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace CuriousContraptions.TestRound;

/// <summary>How a test process ended: by itself with a code, or stopped for exceeding a limit.</summary>
internal sealed record ProcessEnd(int ExitCode, FaultKind? Stopped);

/// <summary>Runs one built test program to its end, with its own temporary folder, and keeps all of its output in a log file.</summary>
internal static class TestProcess
{
    /// <summary>How long to wait for output after the process ended. A child process that lives on may hold the output open for ever.</summary>
    private static readonly TimeSpan LastOutput = TimeSpan.FromSeconds(10);

    /// <summary>The dotnet folder that runs this tool: [root]/shared/Microsoft.NETCore.App/[version]/.</summary>
    private static readonly string DotnetRoot = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));

    public static readonly string Dotnet = Path.Combine(DotnetRoot, "dotnet");

    private sealed class Log(string path) : IDisposable
    {
        private readonly Lock gate = new();
        private readonly StreamWriter writer = new(path);
        private bool closed;

        public void Write(string line)
        {
            lock (gate)
                if (!closed) writer.WriteLine(line);
        }

        public void Dispose()
        {
            lock (gate)
            {
                closed = true;
                writer.Dispose();
            }
        }
    }

    /// <param name="onLine">Receives each line of the standard output.</param>
    /// <param name="finished">The number of tests finished so far.</param>
    public static async Task<ProcessEnd> RunAsync(string path, IEnumerable<string> arguments, string logPath, Limits limits, Action<string> onLine, Func<int> finished)
    {
        var temporary = Directory.CreateTempSubdirectory("round-");
        try
        {
            var start = new ProcessStartInfo(path, arguments) { RedirectStandardOutput = true, RedirectStandardError = true };
            start.Environment["TMPDIR"] = temporary.FullName;
            // Tests that start dotnet must find the one that built them, not whichever is first on the machine.
            start.Environment["DOTNET_ROOT"] = DotnetRoot;
            start.Environment["DOTNET_HOST_PATH"] = Dotnet;
            KeepBuildsApart(start);
            using var log = new Log(logPath);
            using var process = Process.Start(start) ?? throw new InvalidOperationException($"{path} did not start.");
            var output = Task.WhenAll(
                PumpAsync(process.StandardOutput, line => { log.Write(line); onLine(line); }),
                PumpAsync(process.StandardError, log.Write));
            var stopped = await WatchAsync(process, limits, finished).ConfigureAwait(false);
            // Output that is still open now is left: a result that was lost with it shows as a missing one.
            await Task.WhenAny(output, Task.Delay(LastOutput)).ConfigureAwait(false);
            if (output.IsCompleted) await output.ConfigureAwait(false);
            return new(process.ExitCode, stopped);
        }
        finally { Remove(temporary); }
    }

    /// <summary>Lets the builds of a process share no compiler server and no MSBuild process with other builds, and leave none behind. On
    /// 1 January 2027 a compiler server that a test had started served every worktree after its temporary folder was deleted.</summary>
    public static void KeepBuildsApart(ProcessStartInfo start)
    {
        start.Environment["UseSharedCompilation"] = "false";
        start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
    }

    private static async Task PumpAsync(StreamReader reader, Action<string> take)
    {
        while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line) take(line);
    }

    private static async Task<FaultKind?> WatchAsync(Process process, Limits limits, Func<int> finished)
    {
        var watchdog = new Watchdog(limits);
        var clock = Stopwatch.StartNew();
        var ended = process.WaitForExitAsync();
        var interval = (limits.Idle < limits.Longest ? limits.Idle : limits.Longest) / 20;
        try
        {
            while (await Task.WhenAny(ended, Task.Delay(interval)).ConfigureAwait(false) != ended)
                if (watchdog.Check(clock.Elapsed, finished(), await ProcessorTimeAsync(process.Id).ConfigureAwait(false)) is { } exceeded)
                    return exceeded;
            return null;
        }
        finally
        {
            // Nothing outlives the round, also when a reading above failed.
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await ended.ConfigureAwait(false);
        }
    }

    /// <summary>The processor time used by a process and everything it started.</summary>
    private static async Task<TimeSpan> ProcessorTimeAsync(int root)
    {
        using var ps = Process.Start(new ProcessStartInfo("/bin/ps", ["-axo", "pid=,ppid=,time="]) { RedirectStandardOutput = true })
            ?? throw new InvalidOperationException("ps did not start.");
        var text = await ps.StandardOutput.ReadToEndAsync().ConfigureAwait(false);
        await ps.WaitForExitAsync().ConfigureAwait(false);
        var rows = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToArray();
        var children = rows.ToLookup(row => Number(row[1]), row => Number(row[0]));
        var used = rows.ToDictionary(row => Number(row[0]), row => Duration(row[2]));
        var total = TimeSpan.Zero;
        var open = new Queue<int>([root]);
        while (open.TryDequeue(out var id))
        {
            total += used.GetValueOrDefault(id);
            foreach (var child in children[id]) open.Enqueue(child);
        }
        return total;
    }

    private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    /// <summary>ps prints [[days-]hours:]minutes:seconds, where the seconds may have a fraction.</summary>
    private static TimeSpan Duration(string text)
    {
        var days = text.Split('-');
        var seconds = days[^1].Split(':').Aggregate(0.0, (sum, part) => sum * 60 + double.Parse(part, CultureInfo.InvariantCulture));
        return TimeSpan.FromSeconds(seconds) + TimeSpan.FromDays(days.Length > 1 ? Number(days[0]) : 0);
    }

    private static void Remove(DirectoryInfo temporary)
    {
        try { temporary.Delete(recursive: true); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"The temporary folder {temporary.FullName} stays: {error.Message}");
        }
    }
}
