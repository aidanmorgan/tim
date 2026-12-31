using System.Diagnostics;
using System.Globalization;

namespace CuriousContraptions.TestRound;

/// <summary>A finished round. It passed only when nothing at all is wrong.</summary>
internal sealed record RoundResult(IReadOnlyList<RoundFault> Faults)
{
    public bool Passed => Faults.Count == 0;
}

/// <summary>One round: list the tests, spread them over processes, run them, prove that each ran once and passed.</summary>
/// <param name="programs">The built test programs, one for each project of the options.</param>
internal sealed class Round(RoundOptions options, IReadOnlyList<string> programs, Deferral deferral, Limits limits, TextWriter output)
{
    private const int MostFaultsShown = 40;

    private readonly Dictionary<string, string> paths = programs.ToDictionary(path => Path.GetFileName(path), StringComparer.Ordinal);

    public async Task<RoundResult> RunAsync()
    {
        var clock = Stopwatch.StartNew();
        Directory.CreateDirectory(options.Logs);
        var times = options.Times is null ? new Dictionary<string, double>() : RecordedTimes.Read(options.Times);
        foreach (var (program, path) in paths)
            await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{program}: built {File.GetLastWriteTime($"{path}.dll"):yyyy-MM-dd HH:mm:ss}")).ConfigureAwait(false);
        var (discovered, faults) = await DiscoverAsync().ConfigureAwait(false);
        if (faults.Count > 0) return await FinishAsync(faults, clock).ConfigureAwait(false);

        var selection = CaseSelection.Of(discovered, options.Classes, deferral);
        if (selection.LeftOut.Count > 0) await output.WriteLineAsync($"deferred browser tests left out: {selection.LeftOut.Count}").ConfigureAwait(false);
        if (selection.Asked.Count == 0)
            return await FinishAsync([new(FaultKind.NothingToRun, string.Join(", ", options.Classes), "every test asked for is deferred")], clock).ConfigureAwait(false);

        var slots = Spread.Over(options.Processes, selection, times);
        var runs = (await Task.WhenAll(slots.Select(RunSlotAsync)).ConfigureAwait(false)).SelectMany(slot => slot).ToArray();
        ProcessReport[] reports = [.. runs.Select(run => run.Report)];
        await PrintTotalsAsync(selection, reports).ConfigureAwait(false);
        faults = [.. runs.SelectMany(run => run.Faults), .. Completeness.Check(selection.Asked, reports)];
        if (faults.Count == 0 && options.Times is not null) RecordedTimes.Save(options.Times, NewTimes(selection.Asked, reports));
        return await FinishAsync(faults, clock).ConfigureAwait(false);
    }

    private async Task<(IReadOnlyList<TestCase> Cases, IReadOnlyList<RoundFault> Faults)> DiscoverAsync()
    {
        var cases = new List<TestCase>();
        var faults = new List<RoundFault>();
        foreach (var (program, path) in paths)
        {
            var text = new List<string>();
            var end = await TestProcess.RunAsync(path, TestListing.Arguments, Path.Combine(options.Logs, $"{program}.list.log"), limits, text.Add, () => 0).ConfigureAwait(false);
            if (end.Stopped is not null || end.ExitCode != 0)
            {
                faults.Add(new(FaultKind.ListingFailed, program, $"listing its tests ended with {Describe(end)}"));
                continue;
            }
            var listing = TestListing.Read(program, string.Join('\n', text));
            cases.AddRange(listing.Cases);
            faults.AddRange(listing.Faults);
            if (listing.Faults.Count == 0) faults.AddRange(WrittenTests.NotIn(listing.Cases, program, path));
        }
        if (faults.Count == 0 && paths.ContainsKey(deferral.Program)) faults.AddRange(deferral.Check(cases));
        return (cases, faults);
    }

    private async Task<IReadOnlyList<(ProcessReport Report, IReadOnlyList<RoundFault> Faults)>> RunSlotAsync(IReadOnlyList<Invocation> invocations, int slot)
    {
        var runs = new List<(ProcessReport, IReadOnlyList<RoundFault>)>();
        foreach (var invocation in invocations)
        {
            var report = new ProcessReport(invocation.Program);
            var log = Path.Combine(options.Logs, $"{slot + 1}.{invocation.Program}.log");
            string[] arguments = ["-reporter", "json", "-noColor", "-parallel", "none", .. invocation.Filters.SelectMany(filter => new[] { "-method", filter })];
            var end = await TestProcess.RunAsync(paths[invocation.Program], arguments, log, limits, report.Read, () => report.Finished).ConfigureAwait(false);
            runs.Add((report, [.. report.Faults, .. EndFaults(report, end, log)]));
        }
        return runs;
    }

    private static IEnumerable<RoundFault> EndFaults(ProcessReport report, ProcessEnd end, string log)
    {
        if (end.Stopped is { } limit) yield return new(limit, report.Running, $"its process was stopped; see {log}");
        else if (end.ExitCode != 0) yield return new(FaultKind.ProcessFailed, report.Running, $"its process ended with {Describe(end)}; see {log}");
    }

    private static string Describe(ProcessEnd end) => end.Stopped is { } limit ? $"the limit {limit}" : $"code {end.ExitCode}";

    private static IEnumerable<KeyValuePair<string, double>> NewTimes(IReadOnlyList<TestCase> asked, IReadOnlyList<ProcessReport> reports)
    {
        var seconds = reports.SelectMany(report => report.Results).ToLookup(row => row.Case, row => row.Seconds);
        return asked.GroupBy(test => test.FullMethod, StringComparer.Ordinal)
            .Select(method => KeyValuePair.Create(method.Key, Math.Round(method.Sum(test => seconds[test.Key].Sum()), 4)));
    }

    private async Task PrintTotalsAsync(CaseSelection selection, IReadOnlyList<ProcessReport> reports)
    {
        foreach (var program in selection.Asked.GroupBy(test => test.Key.Program, StringComparer.Ordinal))
        {
            var rows = reports.Where(report => report.Program == program.Key).SelectMany(report => report.Results).CountBy(row => row.Outcome).ToDictionary();
            await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{program.Key}: Failed: {rows.GetValueOrDefault(RowOutcome.Failed)}, Passed: {rows.GetValueOrDefault(RowOutcome.Passed)}, Skipped: {rows.GetValueOrDefault(RowOutcome.Skipped)}, Not run: {rows.GetValueOrDefault(RowOutcome.NotRun)}, Total: {rows.Values.Sum()} ({program.Count()} cases)")).ConfigureAwait(false);
        }
    }

    private async Task<RoundResult> FinishAsync(IReadOnlyList<RoundFault> faults, Stopwatch clock)
    {
        if (faults.Count > 0) await File.WriteAllLinesAsync(Path.Combine(options.Logs, "faults.txt"), faults.Select(fault => fault.ToString())).ConfigureAwait(false);
        foreach (var fault in faults.Take(MostFaultsShown)) await output.WriteLineAsync(fault.ToString()).ConfigureAwait(false);
        if (faults.Count > MostFaultsShown) await output.WriteLineAsync($"and {faults.Count - MostFaultsShown} more in faults.txt").ConfigureAwait(false);
        await output.WriteLineAsync($"logs: {options.Logs}").ConfigureAwait(false);
        await output.WriteLineAsync($"{(faults.Count == 0 ? "PASSED" : "FAILED")} in {clock.Elapsed:hh\\:mm\\:ss}").ConfigureAwait(false);
        return new(faults);
    }
}
