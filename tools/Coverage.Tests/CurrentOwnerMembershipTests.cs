using System.Text.RegularExpressions;
using CuriousContraptions.Coverage;
using Ownership;
using Xunit;

namespace CuriousContraptions.CoverageTests;

/// <summary>A lettered campaign level (LEVEL-069c) is a declared current owner, and no other spelling is. The document-reading tests
/// read the committed fixture tree (<see cref="CurrentInputsFixture"/>), never the repository's own invest documents.</summary>
public class CurrentOwnerMembershipTests
{
    private const string InvestPath = "docs/planning/invest";
    private const string NextSlot = "<a id=\"level-070\"></a>";

    // Minimal valid engine and consumers documents, shaped like the ownership oracle's fixtures; no numbered LEVEL- heading.
    private const string Engine = """
        ## ENGINE-CORE-1
        ## Disposition of every P0 ID
        | ID | Staged at | Current disposition |
        | --- | --- | --- |
        | P0-001 | Current | Current |
        """;
    private const string Consumers = """
        ## CAT-001-I Ball
        ## Exact fixture proof children
        | Canonical owner | Current level/instance | Kind / locked | Consumer proof | Source criteria |
        | --- | --- | --- | --- | --- |
        | <a id="fix-001-001"></a>FIX-001-001 | first/ball | ball / True | CAT-001-V | FIX-001-001 |
        """;
    private static readonly string[] FixtureOwners = ["CAT-001-I", "CAT-001-V", "ENGINE-CORE-1", "FIX-001-001", "P0-001"];

    private const string ClauseLink = "**Exact source clauses:** [sequence-task-265](../requirements.md#sequence-task-265).";
    private static readonly SourceKey ClauseKey = new(RequirementOrigin.Task, new("sequence-task-265"));

    [Fact]
    public void ALetteredLevelHeadingInTheCampaignDocumentIsADeclaredOwner()
    {
        var root = CurrentInputsFixture.Copy();
        try
        {
            var unmodified = CurrentOwnerRelations.Read(root).Members;
            InsertLevel069z(root);
            var inserted = CurrentOwnerRelations.Read(root).Members;

            var lettered = new WorkOrderId("LEVEL-069z");
            // The fixture campaign declares LEVEL-069, the lettered LEVEL-069c and LEVEL-070.
            Assert.All(new WorkOrderId[] { new("LEVEL-069"), new("LEVEL-069c"), new("LEVEL-070") }, level => Assert.Contains(level, unmodified));
            Assert.DoesNotContain(lettered, unmodified);
            // Whole-set equality: an alias to LEVEL-069 or any other added or lost owner fails it.
            Assert.Equal(Sorted(unmodified.Append(lettered).Select(id => id.Value)), Sorted(inserted.Select(id => id.Value)));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void TheInvestHeadingCensusCountsEachDeclaredHeadingAndRefusesAnUndeclaredOne()
    {
        // The fixture's seven documents declare twelve owner headings: ENGINE-CORE-1; OPT-GPU-BATCHING; S269 and S270; S257;
        // S636 and S638; CAT-001-I and CAT-036-I; LEVEL-069, LEVEL-069c and LEVEL-070. The table rows (P0-, FIX-, CAT-…-V
        // owners) and the prose headings are not counted. One more declared heading counts exactly one more.
        var root = CurrentInputsFixture.Copy();
        try
        {
            Assert.Equal(12, CurrentOwnerMembership.CountDeclaredHeadings(root.FullName));
            InsertLevel069z(root);
            Assert.Equal(13, CurrentOwnerMembership.CountDeclaredHeadings(root.FullName));
        }
        finally { root.Delete(true); }

        // A heading the census pattern counts but no owner prefix declares is refused by name, never skipped.
        var undeclared = CurrentInputsFixture.Copy();
        try
        {
            var campaign = Path.Combine(undeclared.FullName, InvestPath, "campaign.md");
            File.WriteAllText(campaign, File.ReadAllText(campaign) + "\n### GAP-18 Not a declared owner\n");
            var error = Assert.Throws<InvalidOperationException>(() => CurrentOwnerMembership.CountDeclaredHeadings(undeclared.FullName));
            Assert.Contains("GAP-18", error.Message, StringComparison.Ordinal);
        }
        finally { undeclared.Delete(true); }
    }

    [Theory]
    [InlineData("LEVEL-001a")]
    [InlineData("LEVEL-069z")]
    [InlineData("LEVEL-150a")]
    public void AWellFormedLetteredLevelIdentityIsAdmitted(string identity)
    {
        var owners = CurrentOwnerMembership.Parse(Engine, Consumers, ["## " + identity]);
        Assert.Equal(Sorted(FixtureOwners.Append(identity)), Sorted(owners.Select(id => id.Value)));
    }

    [Theory]
    [InlineData("LEVEL-069C")]
    [InlineData("LEVEL-069aa")]
    [InlineData("LEVEL-069a1")]
    [InlineData("LEVEL-69a")]
    [InlineData("LEVEL-0069a")]
    public void AMalformedLetteredLevelIdentityIsRefusedNamingIt(string identity)
    {
        var error = Assert.Throws<InvalidDataException>(() => CurrentOwnerMembership.Parse(Engine, Consumers, ["## " + identity]));
        Assert.Equal($"Invalid current owner identity '{identity}'.", error.Message);
    }

    [Theory]
    [InlineData("LEVEL-069c", null)]
    [InlineData("LEVEL-069", "Grouped role owner differs from its current heading.")]
    [InlineData("LEVEL-069aa", "Malformed grouped role owner.")]
    [InlineData("LEVEL-069aa. Original owner, all criteria and technical stage: LEVEL-069c", "Malformed grouped role owner.")]
    [InlineData("LEVEL-069c. Original owner, all criteria and technical stage: LEVEL-069aa", "Malformed grouped role owner.")]
    [InlineData("LEVEL-069c. Original owner, all criteria and technical stage: LEVEL-069c", "Malformed grouped role owner.")]
    public void AGroupedRoleUnderALetteredLevelResolvesToThatLevel(string grantedOwner, string? refusal)
    {
        var level = new WorkOrderId("LEVEL-069c");
        var members = new HashSet<WorkOrderId> { level };
        // The grant and the clause link share one line, as the parser reads a grant only on a clause line.
        var document = "## LEVEL-069c\nOriginal owner, all criteria and technical stage: " + grantedOwner + ". " + ClauseLink;
        if (refusal is not null)
        {
            Assert.Equal(refusal, Assert.Throws<InvalidDataException>(() => CurrentOwnerRelations.Parse(members, [document])).Message);
            return;
        }
        var issues = new List<CurrentInputIssue>();
        var resolved = CurrentOwnerRelations.Parse(members, [document]).ResolveProof(ClauseKey, issues);
        Assert.Empty(issues);
        Assert.Equal(level, resolved);
    }

    private static string[] Sorted(IEnumerable<string> values) => values.Order(StringComparer.Ordinal).ToArray();

    /// <summary>Inserts a LEVEL-069z heading before the LEVEL-070 slot of the copied campaign document. 'z' is outside the planned
    /// letters a to e, so no authored heading can coincide with it.</summary>
    private static void InsertLevel069z(DirectoryInfo root)
    {
        var campaign = Path.Combine(root.FullName, InvestPath, "campaign.md");
        var text = File.ReadAllText(campaign);
        Assert.Single(Regex.Matches(text, Regex.Escape(NextSlot)));
        File.WriteAllText(campaign, text.Replace(NextSlot, "<a id=\"level-069z\"></a>\n### LEVEL-069z\n\n" + NextSlot));
    }
}
