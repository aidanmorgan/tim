using System.Text.RegularExpressions;

namespace CuriousContraptions.Tests;

/// <summary>The rule for what a player may read (PLAY-WORDS, W2): no identifier, no word of a developer, and none of the sentences that the
/// page has given up.</summary>
internal static partial class PlainWords
{
    /// <summary>A word that starts like one of these is a developer's.</summary>
    private static readonly string[] Developers =
    [
        "placement", "rejected", "payload", "receiver", "simulation", "session", "acknowledge", "authored", "committed", "construction",
        "instance", "parameter", "worker", "tick", "nudging", "transport", "capture"
    ];

    /// <summary>A unit has its capital where physics puts it.</summary>
    private static readonly string[] Units = ["kJ", "kW", "kN", "kPa"];

    /// <summary>Sentences the page has given up although each of their words is plain.</summary>
    private static readonly string[] GivenUp =
    [
        "There is no room for this part here", "Part identity is exhausted", "Puzzle identities are exhausted", "Select a movable part",
        "or select a movable part first", "elapsed. Press Back to building", "Cut queued", "OPERATION TIMED OUT", "Reliable response exceeded",
        "This save uses different"
    ];

    [GeneratedRegex(@"[\p{L}_]+")]
    private static partial Regex Words();

    /// <summary>What is wrong with this text, or null when a player can read it.</summary>
    public static string? Fault(string text) =>
        Words().Matches(text).Select(match => match.Value).FirstOrDefault(word => IsIdentifier(word) ||
            Developers.Any(start => word.StartsWith(start, StringComparison.OrdinalIgnoreCase)))
        ?? GivenUp.FirstOrDefault(sentence => text.Contains(sentence, StringComparison.OrdinalIgnoreCase));

    public static void AssertPlain(IEnumerable<string> texts, string where) => Assert.All(texts.Distinct(), text =>
        Assert.True(Fault(text) is null, $"{where}: '{Fault(text)}' in \"{text}\""));

    private static bool IsIdentifier(string word) => word.Contains('_', StringComparison.Ordinal) ||
        word.Skip(1).Any(char.IsUpper) && !word.All(char.IsUpper) && !Units.Contains(word);
}
