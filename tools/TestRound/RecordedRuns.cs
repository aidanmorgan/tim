using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CuriousContraptions.TestRound;

/// <summary>What a run was asked for: named classes, or every test after builds of its own.</summary>
internal enum RunKind { Scoped = 1, FullRound }

/// <summary>What a run says of a class. Passed and failed: it ran. Reused: it did not run, its pass is that of another run. AskedAgain: it is
/// about to run again, so no earlier pass counts any more, whatever becomes of this run.</summary>
internal enum ClassOutcome { Passed = 1, Failed, Reused, AskedAgain }

/// <summary>A test class. A name is unique only inside its program.</summary>
internal readonly record struct ClassKey(string Program, string Class)
{
    /// <summary>The class itself, or the outermost class around a nested one.</summary>
    public ClassKey Outer => this with { Class = Class.Split('+')[0] };

    public static ClassKey Of(TestCase test) => new(test.Key.Program, test.Class);

    /// <summary>Whether --class with this name asks for the class. A nested class belongs to its outer class.</summary>
    public bool IsNamed(string name) => Outer.Class == name || Outer.Class.EndsWith($".{name}", StringComparison.Ordinal);
}

/// <param name="Class">Its full name. For AskedAgain the name as it was asked for, or <see cref="Every"/>: the tests are not listed yet.</param>
/// <param name="Cases">The number of its listed cases that were asked for.</param>
internal sealed record RecordedClass(string Program, string Class, ClassOutcome Outcome, int Cases)
{
    public const string Every = "";

    [JsonIgnore]
    public ClassKey Key => new(Program, Class);

    /// <summary>Whether it ends the use of every earlier pass of that class.</summary>
    public bool Voids(ClassKey key) => Outcome switch
    {
        ClassOutcome.Failed => key == Key,
        ClassOutcome.AskedAgain => key.Program == Program && (Class.Length == 0 || key.IsNamed(Class)),
        ClassOutcome.Passed or ClassOutcome.Reused => false,
        _ => throw new InvalidOperationException($"Undefined outcome {Outcome} of {Class}."),
    };
}

/// <summary>One run. A run that passed as a whole holds its classes, and any other run only those that failed. A repeat adds one more before
/// it builds, with the classes that are asked for again.</summary>
/// <param name="Time">For a pass the start of the run, for a failure its end: a failure counts against every pass that was not started after it.</param>
/// <param name="Worktree">The top folder of the worktree it ran in.</param>
internal sealed record RecordedRun(DateTimeOffset Time, RunKind Kind, string Commit, string Worktree, RunSetup Setup, string Logs, IReadOnlyList<RecordedClass> Classes);

/// <summary>A run as it lies in the record, under its name. A file that cannot be read has no content.</summary>
internal sealed record StoredRun(string Name, DateTimeOffset Time, RecordedRun? Content, IReadOnlyDictionary<ClassKey, RecordedClass> Classes)
{
    /// <summary>The entry that ends the use of every earlier pass of that class, if there is one.</summary>
    public RecordedClass? Voiding(ClassKey key) => Classes.Values.FirstOrDefault(entry => entry.Voids(key));
}

/// <summary>The record of runs that all worktrees share: one file for each run, so two runs that end together do not touch each other's.</summary>
internal static class RecordedRuns
{
    /// <summary>More than a week of work in six worktrees. The oldest files go first, so a failure never goes before a pass that it voids.</summary>
    public const int MostRuns = 500;

    private const string Extension = ".json";

    private static readonly JsonSerializerOptions Strict = new()
    {
        WriteIndented = true, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    public static string Folder(CodeState state) => Path.Combine(state.Shared, "tim-rounds", "runs");

    /// <summary>All runs, newest first. A damaged file may hide a failure, so it keeps its place in time; the caller must not look past it.</summary>
    public static IReadOnlyList<StoredRun> Read(string folder, TextWriter output) => !Directory.Exists(folder) ? []
        : [.. Directory.GetFiles(folder, $"*{Extension}").Select(path => ReadRun(path, output)).OfType<StoredRun>().OrderByDescending(run => run.Time)
            .ThenByDescending(run => run.Classes.Values.Any(entry => entry.Outcome is ClassOutcome.Failed or ClassOutcome.AskedAgain))];

    /// <summary>Adds a run and returns its name. The file appears whole or not at all.</summary>
    public static string Save(string folder, RecordedRun run)
    {
        Directory.CreateDirectory(folder);
        var name = string.Create(CultureInfo.InvariantCulture, $"{run.Time.UtcDateTime:yyyyMMdd'T'HHmmss.fffffff'Z'}-{Guid.NewGuid().ToString("N")[..8]}");
        var unfinished = Path.Combine(folder, $"{name}.unfinished");
        File.WriteAllText(unfinished, JsonSerializer.Serialize(run, Strict));
        File.Move(unfinished, Path.Combine(folder, name + Extension));
        foreach (var old in Directory.GetFiles(folder).OrderDescending(StringComparer.Ordinal).Skip(MostRuns)) File.Delete(old);
        return name;
    }

    private static StoredRun? ReadRun(string path, TextWriter output)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        try
        {
            var run = JsonSerializer.Deserialize<RecordedRun>(File.ReadAllText(path), Strict) ?? throw new JsonException("it is empty");
            return new(name, run.Time, run, run.Classes.ToDictionary(entry => entry.Key));
        }
        // Another run has just removed it as one of the oldest.
        catch (FileNotFoundException) { return null; }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            output.WriteLine($"the record {path} is damaged, so neither it nor any pass before it is used: {error.Message}");
            return new(name, File.GetLastWriteTimeUtc(path), null, new Dictionary<ClassKey, RecordedClass>());
        }
    }
}
