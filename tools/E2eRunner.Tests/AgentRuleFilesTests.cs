using System.Text.RegularExpressions;
using Xunit;

namespace CuriousContraptions.E2eRunner.Tests;

/// <summary>The files in .claude/rules reach an agent only when Claude Code can read their `paths` and a pattern matches the file the agent opens.
/// A file with a wrong value is left out without a message, so these tests give that message. They judge no words.</summary>
public sealed partial class AgentRuleFilesTests
{
    private const string Folder = ".claude/rules";

    [Fact]
    public async Task EveryRuleFileLoadsForAFileOfTheRepositoryAndItsLinksLeadSomewhere()
    {
        var files = await TestRepository.ListFilesAsync();
        var rules = files.Where(file => file.StartsWith($"{Folder}/", StringComparison.Ordinal) && file.EndsWith(".md", StringComparison.Ordinal)).ToList();

        Assert.NotEmpty(rules);
        Assert.Empty(rules.SelectMany(rule => FaultsOf(TestRepository.Read(rule), files).Select(fault => $"{rule}: {fault}")));
    }

    [Theory]
    [InlineData("# Rules", RuleFault.NoFrontMatter)]
    [InlineData("---\npaths:\n  - \"**/ui/**/*.cs\"\n# Rules", RuleFault.NoFrontMatter)]
    [InlineData("---\ndescription: Rules\n---", RuleFault.PathsAreNoList)]
    [InlineData("---\npaths: \"**/ui/**/*.cs\"\n---", RuleFault.PathsAreNoList)]
    [InlineData("---\npaths:\n---", RuleFault.PathsAreNoList)]
    [InlineData("---\npaths:\n  - **/ui/**/*.cs\n---", RuleFault.PatternIsNoQuotedText)]
    [InlineData("---\npaths:\n  - 7\n---", RuleFault.PatternIsNoQuotedText)]
    [InlineData("---\npaths:\n  - \"\"\n---", RuleFault.PatternIsNoQuotedText)]
    [InlineData("---\npaths:\n  - \"**/no-such-folder/*.cs\"\n---", RuleFault.PatternMatchesNothing)]
    [InlineData("---\npaths:\n  - \"**/planning-artifacts/*.md\"\n---", RuleFault.PatternMatchesNothing)] // a folder that only the old records have
    [InlineData("---\npaths:\n  - \"**/ui/**/*.cs\"\n---\n[gone](../../docs/no-such-file.md)", RuleFault.LinkLeadsNowhere)]
    [InlineData("---\npaths:\n  - \"**/ui/**/*.cs\"\n---\n[from the root](docs/testing-guidance.md)", RuleFault.LinkLeadsNowhere)]
    [InlineData("---\npaths:\n  - \"**/ui/**/*.cs\"\n---\n[gone](../../docs/testing-guidance.md#no-such-heading)", RuleFault.AnchorIsMissing)]
    public async Task AFaultyRuleFileIsNamedByItsOneFault(string text, RuleFault expected) =>
        Assert.Equal(expected, Assert.Single(FaultsOf(text, await TestRepository.ListFilesAsync())).Kind);

    [Theory]
    [InlineData("../../ui")]
    [InlineData("../../docs/testing-guidance.md")]
    [InlineData("../../docs/testing-guidance.md#failure-notes")]
    [InlineData("../../docs/testing-guidance.md#float-comparison-and-effort-rules")]
    [InlineData("https://example.org/page#part")]
    public async Task ALinkToAFileAFolderAnAnchorOrAHeadingIsNoFault(string link) =>
        Assert.Empty(FaultsOf($"---\npaths:\n  - \"**/ui/**/*.cs\"\n---\n[there]({link})", await TestRepository.ListFilesAsync()));

    [Theory]
    [InlineData("**/ui/**/*.cs", "ui/Workshop.cs", true)]
    [InlineData("**/ui/**/*.cs", "lane/ui/deep/er/Workshop.cs", true)]
    [InlineData("**/ui/**/*.cs", "gui/Workshop.cs", false)]
    [InlineData("**/ui/**/*.cs", "ui/Workshop.css", false)]
    [InlineData("**/elements/*/*.cs", "elements/Windmill/Windmill.cs", true)]
    [InlineData("**/elements/*/*.cs", "elements/Windmill/obj/Windmill.cs", false)]
    public void AStarStaysInItsFolderAndTwoStarsCrossAnyNumberOfFolders(string pattern, string file, bool matches) =>
        Assert.Equal(matches, Matcher(pattern).IsMatch(file));

    /// <summary>What keeps a rule file from loading or from being followed.</summary>
    public enum RuleFault { NoFrontMatter, PathsAreNoList, PatternIsNoQuotedText, PatternMatchesNothing, LinkLeadsNowhere, AnchorIsMissing }

    private sealed record Fault(RuleFault Kind, string Where);

    private static List<Fault> FaultsOf(string text, IReadOnlyList<string> files)
    {
        var lines = text.Split('\n');
        var end = Array.IndexOf(lines, "---", 1);
        if (lines[0] != "---" || end < 0) return [new(RuleFault.NoFrontMatter, lines[0])];
        return [.. PatternFaults(lines[1..end], files), .. LinkFaults(string.Join('\n', lines[(end + 1)..]), files)];
    }

    /// <summary>Allows one form only: `paths:` and below it one quoted pattern on each line.</summary>
    private static IEnumerable<Fault> PatternFaults(string[] frontMatter, IReadOnlyList<string> files)
    {
        if (frontMatter.Length < 2 || frontMatter[0] != "paths:") return [new(RuleFault.PathsAreNoList, string.Join(' ', frontMatter))];
        return frontMatter[1..].SelectMany(line => PatternFault(line, files));
    }

    /// <summary>The records in _bmad-output hold old copies of folders. They do not count, or a renamed folder would still seem to be there.</summary>
    private static IEnumerable<Fault> PatternFault(string line, IReadOnlyList<string> files)
    {
        var item = PatternLine().Match(line);
        if (!item.Success) yield return new(RuleFault.PatternIsNoQuotedText, line);
        else if (!files.Where(file => !file.StartsWith("_bmad-output/", StringComparison.Ordinal)).Any(Matcher(item.Groups["pattern"].Value).IsMatch)) yield return new(RuleFault.PatternMatchesNothing, line);
    }

    private static IEnumerable<Fault> LinkFaults(string body, IReadOnlyList<string> files) =>
        Link().Matches(body).Select(link => link.Groups["target"].Value)
            .Where(target => !target.Contains("://", StringComparison.Ordinal)).SelectMany(target => LinkFault(target, files));

    private static IEnumerable<Fault> LinkFault(string target, IReadOnlyList<string> files)
    {
        var parts = target.Split('#', 2);
        var path = Path.GetRelativePath(TestRepository.Root, Path.GetFullPath(Path.Combine(TestRepository.Root, Folder, parts[0]))).Replace('\\', '/');
        if (!files.Any(file => file == path || file.StartsWith($"{path}/", StringComparison.Ordinal))) yield return new(RuleFault.LinkLeadsNowhere, target);
        else if (parts.Length == 2 && !AnchorsOf(TestRepository.Read(path)).Contains(parts[1])) yield return new(RuleFault.AnchorIsMissing, target);
    }

    /// <summary>The written anchors, and those that GitHub makes from headings: lower case, no punctuation, a hyphen for each space.</summary>
    private static HashSet<string> AnchorsOf(string document) =>
        [.. WrittenAnchor().Matches(document).Select(anchor => anchor.Groups["id"].Value),
            .. Heading().Matches(document).Select(heading => Punctuation().Replace(heading.Groups["words"].Value.Trim().ToLowerInvariant(), "").Replace(' ', '-'))];

    private static Regex Matcher(string pattern) =>
        new($"^{Regex.Escape(pattern).Replace(@"\*\*/", "(.*/)?", StringComparison.Ordinal).Replace(@"\*", "[^/]*", StringComparison.Ordinal)}$",
            RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);

    [GeneratedRegex(@"^  - ""(?<pattern>[^""\\]+)""$", RegexOptions.CultureInvariant)]
    private static partial Regex PatternLine();

    [GeneratedRegex(@"\]\((?<target>[^)\s]+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex Link();

    [GeneratedRegex(@"<a id=""(?<id>[^""]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex WrittenAnchor();

    [GeneratedRegex(@"^#{1,6} (?<words>.+)$", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex Heading();

    [GeneratedRegex(@"[^\p{L}\p{N}\s_-]", RegexOptions.CultureInvariant)]
    private static partial Regex Punctuation();
}
