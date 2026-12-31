using System.Text.Json;

namespace CuriousContraptions.TestRound;

/// <summary>The file of recorded times: seconds by full method name, all rows of a theory together. Rounds in several worktrees share it.</summary>
internal static class RecordedTimes
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>The recorded times, or none before the first pass.</summary>
    public static IReadOnlyDictionary<string, double> Read(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, double>>(File.ReadAllText(path)) ?? [] : []; }
        catch (JsonException error)
        {
            throw new RoundRefusedException(RefusalReason.UnreadableTimes, $"{path} is damaged ({error.Message}); delete it to start again without recorded times.", error);
        }
    }

    /// <summary>Adds the new times to those now in the file. The file is replaced whole, so another round never reads half of one.</summary>
    public static void Save(string path, IEnumerable<KeyValuePair<string, double>> times)
    {
        var all = new SortedDictionary<string, double>(Read(path).ToDictionary(), StringComparer.Ordinal);
        foreach (var (method, seconds) in times) all[method] = seconds;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var next = $"{path}.{Guid.NewGuid():N}";
        File.WriteAllText(next, JsonSerializer.Serialize(all, Indented));
        File.Move(next, path, overwrite: true);
    }
}
