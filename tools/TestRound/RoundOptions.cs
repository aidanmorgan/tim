using System.Globalization;

namespace CuriousContraptions.TestRound;

/// <summary>Why a round was refused before any test ran.</summary>
internal enum RefusalReason { Usage = 1, ProjectMissing, ProjectNamedTwice, UnknownClass, AmbiguousClass, ClassNamedTwice, UnreadableTimes, CommitMoved }

/// <summary>A request the tool does not run, with its reason.</summary>
internal sealed class RoundRefusedException : Exception
{
    public RoundRefusedException(RefusalReason reason, string message) : base($"{reason}: {message}") => Reason = reason;
    public RoundRefusedException(RefusalReason reason, string message, Exception innerException) : base($"{reason}: {message}", innerException) => Reason = reason;
    public RoundRefusedException() : base(RoundOptions.Usage) => Reason = RefusalReason.Usage;
    public RoundRefusedException(string message) : base(message) => Reason = RefusalReason.Usage;
    public RoundRefusedException(string message, Exception innerException) : base(message, innerException) => Reason = RefusalReason.Usage;

    public RefusalReason Reason { get; }
}

/// <summary>A parsed command line. No classes means every test; no times file means that times are neither read nor saved.</summary>
internal sealed record RoundOptions(IReadOnlyList<string> Projects, int Processes, string Logs, string? Times, IReadOnlyList<string> Classes,
    string? Again, string? FullRound, bool AsksOnly)
{
    private enum Option { Processes = 1, Logs, Times, Class, Again, FullRound }

    private const string AskOnly = "--passed";

    private const int UsualProcesses = 4;
    private const int MostProcesses = 64;

    private static readonly Dictionary<string, Option> Names = new(StringComparer.Ordinal)
    {
        ["--processes"] = Option.Processes, ["--logs"] = Option.Logs, ["--times"] = Option.Times, ["--class"] = Option.Class,
        ["--again"] = Option.Again, ["--full-round"] = Option.FullRound,
    };

    public const string Usage = """
        Usage: dotnet run --project tools/TestRound -- [options] <folder of a test project>...
        Builds the test projects, then runs their tests.
          --processes N   test programs running at once (4 when not given)
          --logs DIR      where each process's output goes (a new temporary folder when not given)
          --times FILE    recorded times: read to spread the work, saved after a pass
          --class NAME    run only this class and the classes nested in it, by short or full name; repeat for more
          --again REASON  run every test asked for; from now on no earlier pass of them on the same code counts
          --full-round COMMIT
                          only for the full-round script, which has built everything from this commit: a full round
          --passed        with --full-round: run nothing, and end with 0 when this commit already passed a full round, with 3
                          when it did not; with --again it did not, from now on
        """;

    public RunKind Kind => FullRound is null ? RunKind.Scoped : RunKind.FullRound;

    public static RoundOptions Parse(IReadOnlyList<string> arguments)
    {
        var projects = new List<string>();
        var classes = new List<string>();
        var single = new Dictionary<Option, string>();
        var asksOnly = false;
        for (var index = 0; index < arguments.Count; index++)
        {
            var argument = arguments[index];
            if (!argument.StartsWith('-'))
            {
                projects.Add(Project(argument));
                continue;
            }
            if (argument == AskOnly && !asksOnly)
            {
                asksOnly = true;
                continue;
            }
            if (!Names.TryGetValue(argument, out var option) || ++index >= arguments.Count) throw Misused(argument);
            if (option == Option.Class) classes.Add(arguments[index]);
            else if (!single.TryAdd(option, arguments[index])) throw Misused(argument);
        }
        if (projects.Count == 0) throw new RoundRefusedException(RefusalReason.Usage, $"No test project was given.\n{Usage}");
        var twice = projects.GroupBy(Path.GetFileName, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        if (twice is not null) throw new RoundRefusedException(RefusalReason.ProjectNamedTwice, twice.Key!);
        if (asksOnly && !single.ContainsKey(Option.FullRound)) throw Misused(AskOnly);
        if (classes.Count > 0 && single.ContainsKey(Option.FullRound)) throw new RoundRefusedException(RefusalReason.Usage, "A full round runs every class.");
        return new RoundOptions(projects, Count(single.GetValueOrDefault(Option.Processes)),
            single.TryGetValue(Option.Logs, out var logs) ? Path.GetFullPath(logs) : Directory.CreateTempSubdirectory("test-round-").FullName,
            single.TryGetValue(Option.Times, out var times) ? Path.GetFullPath(times) : null, classes,
            single.GetValueOrDefault(Option.Again), single.GetValueOrDefault(Option.FullRound), asksOnly);
    }

    /// <summary>A test project is a folder with a project file of the same name.</summary>
    private static string Project(string path)
    {
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        return File.Exists(Path.Combine(folder, $"{Path.GetFileName(folder)}.csproj")) ? folder
            : throw new RoundRefusedException(RefusalReason.ProjectMissing, $"{path} is not the folder of a project of that name.");
    }

    private static int Count(string? text) => text is null ? UsualProcesses
        : int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count is >= 1 and <= MostProcesses ? count
        : throw new RoundRefusedException(RefusalReason.Usage, $"--processes must be 1 to {MostProcesses}, not '{text}'.");

    private static RoundRefusedException Misused(string argument) =>
        new(RefusalReason.Usage, $"Unknown, repeated or valueless option '{argument}'.\n{Usage}");
}
