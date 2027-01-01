using System.Text.Json;
using System.Text.Json.Nodes;

namespace CuriousContraptions.Tests;

internal enum Metric { MaintainabilityIndex, CyclomaticComplexity, CognitiveComplexity }
/// <summary>One member over a limit, as the analyzers reported it. SharesName: another member of its type in the file has the same name.</summary>
internal sealed record MemberScore(Metric Metric, string File, int Line, string Member, int Score, bool SharesName);
/// <summary>One entry of the list: the member, and the score it may not exceed.</summary>
internal sealed record ListedMember(string File, string Member, Metric Metric, int Score)
{
    public (string, string, Metric) Key => (File, Member, Metric);
}
internal enum ListFault { OverLimit, OverCeiling, Worse, Improved, NotNeeded, Added, Raised, Repeated, SharedName }
/// <summary>One reason to refuse. Listed is the score on the list, or on main's list for Raised.</summary>
internal sealed record ComplexityFault(ListFault Kind, Metric Metric, string File, int Line, string Member, int Score, int? Listed);

/// <summary>
/// The complexity limits, and the shrinking list of the members that were over them when the owner lowered them
/// (31 December 2026). An entry holds one member's score for one metric. A member that is not listed must meet the limit;
/// a listed one may not get worse, and its entry follows every improvement until it is removed. Nothing is ever added:
/// the list is compared with the one in the commit this checkout shares with origin/main. No entry lifts a member over
/// the ceilings, which are the limits of 5 November 2026. When the list is empty, delete it and this class's list rules.
/// </summary>
internal static class ComplexityList
{
    public const string FilePath = "tools/anvil/complexity-list.json";

    public static int Limit(Metric metric) => metric switch
    {
        Metric.MaintainabilityIndex => 25,
        Metric.CyclomaticComplexity => 20,
        Metric.CognitiveComplexity => 25,
        _ => throw new ArgumentOutOfRangeException(nameof(metric))
    };

    // Cognitive complexity had no limit before, so it has no ceiling.
    private static int? Ceiling(Metric metric) => metric switch
    {
        Metric.MaintainabilityIndex => 20,
        Metric.CyclomaticComplexity => 25,
        Metric.CognitiveComplexity => null,
        _ => throw new ArgumentOutOfRangeException(nameof(metric))
    };

    // How far a score is past a value; a maintainability index gets worse as it falls.
    private static int Past(Metric metric, int score, int value) => metric == Metric.MaintainabilityIndex ? value - score : score - value;

    public static int Excess(MemberScore score) => Past(score.Metric, score.Score, Limit(score.Metric));

    private static bool OverCeiling(MemberScore score) =>
        Ceiling(score.Metric) is { } ceiling && Past(score.Metric, score.Score, ceiling) > 0;

    public static ComplexityFault[] Judge(MemberScore[] scores, ListedMember[] list, ListedMember[] published)
    {
        var listed = list.DistinctBy(entry => entry.Key).ToDictionary(entry => entry.Key, entry => entry.Score);
        var members = Members(scores);
        return [.. members.SelectMany(member => JudgeMember([.. member], listed)),
            .. list.GroupBy(entry => entry.Key).Where(entries => entries.Count() > 1).Select(entries => Refuse(ListFault.Repeated, entries.First())),
            .. list.Where(entry => !members.Contains(entry.Key)).Select(entry => Refuse(ListFault.NotNeeded, entry)),
            .. list.SelectMany(entry => JudgeEntry(entry, published))];
    }

    private static ILookup<(string, string, Metric), MemberScore> Members(MemberScore[] scores) =>
        scores.OrderByDescending(Excess).ToLookup(score => (score.File, score.Member, score.Metric));

    private static IEnumerable<ComplexityFault> JudgeMember(MemberScore[] scores, Dictionary<(string, string, Metric), int> listed)
    {
        var worst = scores[0];
        int? entry = listed.TryGetValue((worst.File, worst.Member, worst.Metric), out var score) ? score : null;
        // An entry does not say which of several overloads it is for, so one could rise to the score that was listed for another.
        if (entry is not null && worst.SharesName) yield return Refuse(ListFault.SharedName, worst, entry);
        else if (JudgeScore(worst, entry) is { } kind) yield return Refuse(kind, worst, entry);
        foreach (var other in scores.Skip(1)) yield return Refuse(ListFault.OverLimit, other, null);
    }

    private static ListFault? JudgeScore(MemberScore score, int? listed)
    {
        if (OverCeiling(score)) return ListFault.OverCeiling;
        if (listed is not { } value) return ListFault.OverLimit;
        return Past(score.Metric, score.Score, value) switch
        {
            > 0 => ListFault.Worse,
            < 0 => ListFault.Improved,
            _ => null
        };
    }

    private static IEnumerable<ComplexityFault> JudgeEntry(ListedMember entry, ListedMember[] published)
    {
        var before = published.FirstOrDefault(other => other.Key == entry.Key);
        if (before is null) yield return Refuse(ListFault.Added, entry);
        else if (Past(entry.Metric, entry.Score, before.Score) > 0)
            yield return Refuse(ListFault.Raised, entry) with { Listed = before.Score };
    }

    private static ComplexityFault Refuse(ListFault kind, MemberScore score, int? listed) =>
        new(kind, score.Metric, score.File, score.Line, score.Member, score.Score, listed);

    private static ComplexityFault Refuse(ListFault kind, ListedMember entry) =>
        new(kind, entry.Metric, entry.File, 0, entry.Member, entry.Score, entry.Score);

    /// <summary>The list these scores allow: only main's entries, removed or lowered.
    /// A member that got worse keeps main's score, and one that shares its name loses its entry, so the gate still refuses both.</summary>
    public static ListedMember[] Shrink(MemberScore[] scores, ListedMember[] published)
    {
        var worst = Members(scores).Select(member => member.First()).Where(member => !member.SharesName).ToArray();
        var before = published.ToDictionary(entry => entry.Key);
        return [.. worst.Select(List).Where(entry => before.ContainsKey(entry.Key))
            .Select(entry => Past(entry.Metric, entry.Score, before[entry.Key].Score) > 0 ? before[entry.Key] : entry)];

        static ListedMember List(MemberScore score) => new(score.File, score.Member, score.Metric, score.Score);
    }

    public static string Describe(ComplexityFault fault)
    {
        var place = fault.Line > 0 ? $"{fault.File}:{fault.Line}" : fault.File;
        return $"{place} {fault.Member}: {Name(fault.Metric)} {Reason(fault)}";
    }

    private static string Reason(ComplexityFault fault) => fault.Kind switch
    {
        ListFault.OverLimit => $"{fault.Score}, limit {Limit(fault.Metric)}, not listed. Simplify it; the list takes no new entries.",
        ListFault.OverCeiling => $"{fault.Score}, over the ceiling {Ceiling(fault.Metric)}, which no entry lifts. Simplify it.",
        ListFault.Worse => $"{fault.Score}, limit {Limit(fault.Metric)}, listed {fault.Listed}. This checkout made it worse; bring it back to {fault.Listed} or better.",
        ListFault.Improved => $"{fault.Score}, limit {Limit(fault.Metric)}, listed {fault.Listed}. It improved: set its entry in {FilePath} to {fault.Score}.",
        ListFault.NotNeeded => $"listed {fault.Listed}, but it now meets the limit {Limit(fault.Metric)} or is gone. Remove its entry from {FilePath}.",
        ListFault.Added => $"listed {fault.Listed}, but main does not list it. Remove the entry and simplify the member to the limit {Limit(fault.Metric)}.",
        ListFault.Raised => $"listed {fault.Score}, but main lists {fault.Listed}. Restore main's entry.",
        ListFault.Repeated => $"listed more than once in {FilePath}. Keep one entry.",
        ListFault.SharedName => $"{fault.Score}, limit {Limit(fault.Metric)}, listed {fault.Listed}, but other members of its type have the same name, so its entry does not say which one it is for. Simplify it to the limit and remove its entry, or rename the others.",
        _ => throw new ArgumentOutOfRangeException(nameof(fault))
    };

    private static string Label(Metric metric) => metric switch
    {
        Metric.MaintainabilityIndex => "MI",
        Metric.CyclomaticComplexity => "CC",
        Metric.CognitiveComplexity => "COG",
        _ => throw new ArgumentOutOfRangeException(nameof(metric))
    };

    private static string Name(Metric metric) => metric switch
    {
        Metric.MaintainabilityIndex => "maintainability index",
        Metric.CyclomaticComplexity => "cyclomatic complexity",
        Metric.CognitiveComplexity => "cognitive complexity",
        _ => throw new ArgumentOutOfRangeException(nameof(metric))
    };

    private static Metric ParseMetric(string label) => Enum.GetValues<Metric>().Where(metric => Label(metric) == label).ToArray() is [var metric]
        ? metric : throw new InvalidOperationException($"{FilePath} names an unknown metric: {label}");

    public static ListedMember[] Load(string root) => Parse(File.ReadAllText(Path.Combine(root, FilePath)));

    /// <summary>The list in the commit this checkout shares with origin/main. A commit without one is refused.</summary>
    public static async Task<ListedMember[]> PublishedAsync(string root)
    {
        var shared = (await GitAsync(root, "merge-base", "HEAD", "origin/main")).Trim();
        return Parse(await GitAsync(root, "show", $"{shared}:{FilePath}"));
    }

    private static async Task<string> GitAsync(string root, params string[] arguments)
    {
        var run = await FinishedProcess.RunAsync(new("git", ["-C", root, .. arguments]));
        return run.ExitCode == 0 ? run.Output : throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed: {run.Errors}");
    }

    public static ListedMember[] Parse(string json)
    {
        try { return [.. JsonNode.Parse(json)!.AsArray().Select(ReadEntry)]; }
        catch (Exception error) when (error is JsonException or FormatException or NullReferenceException)
        {
            throw new InvalidOperationException($"{FilePath} is not a list of file, member, metric and score: {error.Message}", error);
        }
    }

    private static ListedMember ReadEntry(JsonNode? node) => node is JsonObject { Count: 4 } entry
        ? new(entry["file"]!.GetValue<string>(), entry["member"]!.GetValue<string>(),
            ParseMetric(entry["metric"]!.GetValue<string>()), entry["score"]!.GetValue<int>())
        : throw new InvalidOperationException($"{FilePath}: every entry needs exactly file, member, metric and score.");

    // One entry a line, in a fixed order, so that lanes that remove distant entries merge cleanly. Neighbouring removals
    // conflict in git; the answer to such a conflict is to remove both.
    public static string Write(ListedMember[] list)
    {
        var lines = list.OrderBy(entry => entry.File, StringComparer.Ordinal).ThenBy(entry => entry.Member, StringComparer.Ordinal)
            .ThenBy(entry => entry.Metric).Select(entry => "  " + new JsonObject
            {
                ["file"] = entry.File, ["member"] = entry.Member, ["metric"] = Label(entry.Metric), ["score"] = entry.Score
            }.ToJsonString());
        return "[\n" + string.Join(",\n", lines) + "\n]\n";
    }
}
