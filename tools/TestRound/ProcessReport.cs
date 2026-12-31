using System.Text.Json;

namespace CuriousContraptions.TestRound;

/// <summary>How one test row ended.</summary>
internal enum RowOutcome { Passed = 1, Failed, Skipped, NotRun }

/// <summary>One result: a fact, or one row of a theory.</summary>
internal sealed record RowResult(CaseKey Case, string Test, string Name, RowOutcome Outcome, double Seconds, string Message);

/// <summary>What one test process reported on its output, one JSON object per line. Other output is not part of the report.</summary>
internal sealed class ProcessReport(string program)
{
    private enum LineKind { Progress = 1, TestStarting, TestResult, CaseFinished, AssemblyFinished, Error }

    private const string Start = "{\"$type\":\"";

    private static readonly Dictionary<string, RowOutcome> Outcomes = new(StringComparer.Ordinal)
    {
        ["test-passed"] = RowOutcome.Passed, ["test-failed"] = RowOutcome.Failed,
        ["test-skipped"] = RowOutcome.Skipped, ["test-not-run"] = RowOutcome.NotRun,
    };

    /// <summary>Every line xunit 3.2.2 writes. A kind that is not here may mean anything, so it is a fault.</summary>
    private static readonly Dictionary<string, LineKind> Kinds = new(StringComparer.Ordinal)
    {
        ["test-starting"] = LineKind.TestStarting,
        ["test-passed"] = LineKind.TestResult, ["test-failed"] = LineKind.TestResult,
        ["test-skipped"] = LineKind.TestResult, ["test-not-run"] = LineKind.TestResult,
        ["test-case-finished"] = LineKind.CaseFinished,
        ["test-assembly-finished"] = LineKind.AssemblyFinished,
        ["error-message"] = LineKind.Error,
        ["test-assembly-cleanup-failure"] = LineKind.Error, ["test-collection-cleanup-failure"] = LineKind.Error,
        ["test-class-cleanup-failure"] = LineKind.Error, ["test-method-cleanup-failure"] = LineKind.Error,
        ["test-case-cleanup-failure"] = LineKind.Error, ["test-cleanup-failure"] = LineKind.Error,
        ["diagnostic"] = LineKind.Progress, ["internal-diagnostic"] = LineKind.Progress,
        ["discovery-starting"] = LineKind.Progress, ["discovery-complete"] = LineKind.Progress,
        ["test-assembly-starting"] = LineKind.Progress,
        ["test-collection-starting"] = LineKind.Progress, ["test-collection-finished"] = LineKind.Progress,
        ["test-class-starting"] = LineKind.Progress, ["test-class-finished"] = LineKind.Progress,
        ["test-class-construction-starting"] = LineKind.Progress, ["test-class-construction-finished"] = LineKind.Progress,
        ["test-class-dispose-starting"] = LineKind.Progress, ["test-class-dispose-finished"] = LineKind.Progress,
        ["test-method-starting"] = LineKind.Progress, ["test-method-finished"] = LineKind.Progress,
        ["test-case-discovered"] = LineKind.Progress, ["test-case-starting"] = LineKind.Progress,
        ["before-test-starting"] = LineKind.Progress, ["before-test-finished"] = LineKind.Progress,
        ["after-test-starting"] = LineKind.Progress, ["after-test-finished"] = LineKind.Progress,
        ["test-output"] = LineKind.Progress, ["test-finished"] = LineKind.Progress,
    };

    private readonly Lock gate = new();
    private readonly Dictionary<string, string> running = new(StringComparer.Ordinal);
    private readonly List<RowResult> results = [];
    private readonly Dictionary<CaseKey, int> totals = [];
    private readonly List<int> assemblyTotals = [];
    private readonly List<RoundFault> faults = [];

    public string Program => program;

    public IReadOnlyList<RowResult> Results { get { lock (gate) return [.. results]; } }

    /// <summary>The number of rows each finished case says it had.</summary>
    public IReadOnlyDictionary<CaseKey, int> Totals { get { lock (gate) return new Dictionary<CaseKey, int>(totals); } }

    /// <summary>The number of rows the whole process says it had, from the line it writes last, after its cleanup. A complete report has one.</summary>
    public IReadOnlyList<int> AssemblyTotals { get { lock (gate) return [.. assemblyTotals]; } }

    public IReadOnlyList<RoundFault> Faults { get { lock (gate) return [.. faults]; } }

    /// <summary>The tests that started and have no result yet, or the program when there is none.</summary>
    public string Running { get { lock (gate) return RunningNow(); } }

    public int Finished { get { lock (gate) return results.Count; } }

    /// <summary>Reads one output line. A test may have written text before the report on the same line.</summary>
    public void Read(string line)
    {
        var start = line.IndexOf(Start, StringComparison.Ordinal);
        if (start < 0) return;
        lock (gate)
        {
            try
            {
                using var document = JsonDocument.Parse(line.AsMemory(start));
                Take(document.RootElement);
            }
            catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
            {
                faults.Add(new(FaultKind.UnreadableLine, RunningNow(), $"{error.Message} in: {line[start..Math.Min(line.Length, start + 200)]}"));
            }
        }
    }

    private string RunningNow() => running.Count == 0 ? program : string.Join(", ", running.Values);

    private void Take(JsonElement line)
    {
        var type = Text(line, "$type");
        if (!Kinds.TryGetValue(type, out var kind)) throw new FormatException($"Unknown report line {type}");
        switch (kind)
        {
            case LineKind.TestStarting:
                running[Text(line, "TestUniqueID")] = Text(line, "TestDisplayName");
                break;
            case LineKind.TestResult:
                var test = Text(line, "TestUniqueID");
                var id = Text(line, "TestCaseUniqueID");
                results.Add(new(new(program, id), test, running.Remove(test, out var name) ? name : id, Outcomes[type],
                    line.GetProperty("ExecutionTime").GetDouble(), Messages(line)));
                break;
            case LineKind.CaseFinished:
                var key = new CaseKey(program, Text(line, "TestCaseUniqueID"));
                totals[key] = totals.GetValueOrDefault(key) + line.GetProperty("TestsTotal").GetInt32();
                break;
            case LineKind.AssemblyFinished:
                assemblyTotals.Add(line.GetProperty("TestsTotal").GetInt32());
                break;
            case LineKind.Error:
                faults.Add(new(FaultKind.ErrorReported, RunningNow(), $"{type}: {Messages(line)}"));
                break;
            case LineKind.Progress:
                break;
            default:
                throw new InvalidOperationException($"No rule for {kind}.");
        }
    }

    private static string Text(JsonElement line, string name) =>
        line.GetProperty(name).GetString() ?? throw new FormatException($"{name} is null");

    private static string Messages(JsonElement line) => line.TryGetProperty("Messages", out var messages)
        ? string.Join(" / ", messages.EnumerateArray().Select(message => message.GetString())) : "";
}
