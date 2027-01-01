using System.Diagnostics;
using System.Text.Json;

namespace CuriousContraptions.TestRound.StandIn;

/// <summary>The listed test classes. Each has the methods M1, M2 and M3. First and Second are healthy; every other one shows its
/// behaviour at M2.</summary>
internal enum StandInClass
{
    First = 1, Second, Slow,
    NeverRun, RunsAnotherClass, ResultTwice, Skipped, NotRun, Failed, FailedButEndsWithZero, Killed, LeavesHalfway,
    BrokenLine, UnknownLine, CleanupFailure, ErrorMessage, UnfinishedTheory, RowLost, Unlisted, EndsWithOne, Hangs, Loops,
    NeverFinishes, FinishesTwice, FinishesWithAnotherTotal,
}

internal sealed record StandInCase(StandInClass Class, int Method)
{
    public string TypeName => $"StandIn.{Class}";
    public string Name => $"{TypeName}.M{Method}";
}

internal static class Program
{
    private const int Faulty = 2;
    private const int TheoryRows = 3;
    private static readonly TimeSpan SlowTest = TimeSpan.FromSeconds(6);
    private static readonly string[] Failure = ["something outside a test failed"];
    private static readonly StandInCase[] Listed = [.. Enum.GetValues<StandInClass>().SelectMany(type => Enumerable.Range(1, 3).Select(method => new StandInCase(type, method)))];

    private static int exitCode;
    private static int results;
    private static int finishes = 1;
    private static int resultsNotSent;
    private static bool leaves;

    public static async Task<int> Main(string[] args)
    {
        if (args.Contains("-list"))
        {
            Console.Write(JsonSerializer.Serialize(Listed.Select(test => new { Assembly = "StandIn", DisplayName = test.Name, ID = test.Name, Class = test.TypeName, Method = $"M{test.Method}" })));
            return 0;
        }
        var healthyPlace = OwnsItsPlace();
        var asked = args.Zip(args.Skip(1)).Where(pair => pair.First == "-method").Select(pair => pair.Second).ToHashSet(StringComparer.Ordinal);
        foreach (var test in Listed.Where(test => asked.Contains(test.Name) || asked.Contains($"{test.TypeName}.*")))
        {
            if (!healthyPlace) Run(test.Name, "test-failed", 1);
            else if (test.Method == Faulty && test.Class is not (StandInClass.First or StandInClass.Second)) await RunFaulty(test).ConfigureAwait(false);
            else if (test.Method > Faulty) Run(test.Name, "test-passed", TheoryRows);
            else Run(test.Name, "test-passed", 1);
            if (leaves) return 0;
        }
        for (var finish = 1; finish <= finishes; finish++) Write("test-assembly-finished", ("TestsTotal", results + resultsNotSent));
        return exitCode;
    }

    /// <summary>A test process needs a dotnet to start and a temporary folder that no other process uses.</summary>
    private static bool OwnsItsPlace()
    {
        var mark = Path.Combine(Path.GetTempPath(), "stand-in");
        if (File.Exists(mark) || !File.Exists(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH"))) return false;
        File.WriteAllText(mark, "");
        return true;
    }

    private static async Task RunFaulty(StandInCase test)
    {
        var name = test.Name;
        switch (test.Class)
        {
            case StandInClass.NeverRun: break;
            case StandInClass.RunsAnotherClass:
                foreach (var other in Listed.Where(other => other.Class == StandInClass.First)) Run(other.Name, "test-passed", 1);
                Run(name, "test-passed", 1);
                break;
            case StandInClass.ResultTwice:
                Run(name, "test-passed", 1);
                Run(name, "test-passed", 1);
                break;
            case StandInClass.Skipped: Run(name, "test-skipped", 1); break;
            case StandInClass.NotRun: Run(name, "test-not-run", 1); break;
            case StandInClass.Failed:
                exitCode = 1;
                Run(name, "test-failed", 1);
                break;
            case StandInClass.FailedButEndsWithZero: Run(name, "test-failed", 1); break;
            case StandInClass.UnfinishedTheory: Rows(name, "test-passed", 2); break;
            case StandInClass.RowLost:
                Rows(name, "test-passed", 2);
                CaseFinished(name, TheoryRows);
                break;
            case StandInClass.Unlisted:
                Run(name, "test-passed", 1);
                Run($"{test.TypeName}.Extra", "test-passed", 1);
                break;
            case StandInClass.EndsWithOne:
                exitCode = 1;
                Run(name, "test-passed", 1);
                break;
            case StandInClass.NeverFinishes:
                finishes = 0;
                Run(name, "test-passed", 1);
                break;
            case StandInClass.FinishesTwice:
                finishes = 2;
                Run(name, "test-passed", 1);
                break;
            case StandInClass.FinishesWithAnotherTotal:
                resultsNotSent = 1;
                Run(name, "test-passed", 1);
                break;
            case StandInClass.Slow:
            case StandInClass.Killed:
            case StandInClass.LeavesHalfway:
            case StandInClass.BrokenLine:
            case StandInClass.UnknownLine:
            case StandInClass.CleanupFailure:
            case StandInClass.ErrorMessage:
            case StandInClass.Hangs:
            case StandInClass.Loops:
                await Interrupt(test).ConfigureAwait(false);
                break;
            case StandInClass.First:
            case StandInClass.Second:
            default: throw new InvalidOperationException($"{test.Class} is healthy.");
        }
    }

    /// <summary>The behaviours that show between the start of a test and its result.</summary>
    private static async Task Interrupt(StandInCase test)
    {
        Starting(test.Name, 1);
        switch (test.Class)
        {
            case StandInClass.Killed:
                using (var self = Process.GetCurrentProcess()) self.Kill();
                break;
            case StandInClass.LeavesHalfway:
                leaves = true;
                return;
            case StandInClass.Hangs: await Task.Delay(Timeout.Infinite).ConfigureAwait(false); break;
            case StandInClass.Loops: Burn(Timeout.InfiniteTimeSpan); break;
            case StandInClass.Slow: Burn(SlowTest); break;
            case StandInClass.BrokenLine: Console.WriteLine("{\"$type\":\"test-pas"); break;
            case StandInClass.UnknownLine: Console.WriteLine("{\"$type\":\"test-forgotten\"}"); break;
            case StandInClass.CleanupFailure: Write("test-class-cleanup-failure", ("Messages", Failure)); break;
            case StandInClass.ErrorMessage: Write("error-message", ("Messages", Failure)); break;
            case StandInClass.First:
            case StandInClass.Second:
            case StandInClass.NeverRun:
            case StandInClass.RunsAnotherClass:
            case StandInClass.ResultTwice:
            case StandInClass.Skipped:
            case StandInClass.NotRun:
            case StandInClass.Failed:
            case StandInClass.FailedButEndsWithZero:
            case StandInClass.UnfinishedTheory:
            case StandInClass.RowLost:
            case StandInClass.Unlisted:
            case StandInClass.EndsWithOne:
            case StandInClass.NeverFinishes:
            case StandInClass.FinishesTwice:
            case StandInClass.FinishesWithAnotherTotal:
            default: throw new InvalidOperationException($"{test.Class} does not interrupt a test.");
        }
        Finished(test.Name, "test-passed", 1);
        CaseFinished(test.Name, 1);
    }

    private static void Burn(TimeSpan time)
    {
        var clock = Stopwatch.StartNew();
        while (time == Timeout.InfiniteTimeSpan || clock.Elapsed < time) Thread.SpinWait(1000);
    }

    private static void Run(string name, string result, int rows)
    {
        Rows(name, result, rows);
        CaseFinished(name, rows);
    }

    private static void Rows(string name, string result, int rows)
    {
        for (var row = 1; row <= rows; row++)
        {
            Starting(name, row);
            // Text of a test, without a line end, stands before the report on the same line.
            Console.Write("text of a test ");
            Finished(name, result, row);
        }
    }

    private static void Starting(string name, int row) =>
        Write("test-starting", ("TestCaseUniqueID", name), ("TestUniqueID", $"{name}#{row}"), ("TestDisplayName", name));

    private static void Finished(string name, string result, int row)
    {
        results++;
        Write(result, ("TestCaseUniqueID", name), ("TestUniqueID", $"{name}#{row}"), ("ExecutionTime", 0.25));
    }

    private static void CaseFinished(string name, int total) => Write("test-case-finished", ("TestCaseUniqueID", name), ("TestsTotal", total));

    private static void Write(string type, params (string Name, object Value)[] values)
    {
        var line = new Dictionary<string, object> { ["$type"] = type };
        foreach (var (name, value) in values) line[name] = value;
        Console.WriteLine(JsonSerializer.Serialize(line));
    }
}
