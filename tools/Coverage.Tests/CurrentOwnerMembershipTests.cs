using System.Text.RegularExpressions;
using CuriousContraptions.Coverage;
using Ownership;
using Xunit;

namespace CuriousContraptions.CoverageTests;

/// <summary>The current owners are exactly those that the invest documents declare in a heading or in a table, and a malformed
/// declaration is refused. The document-reading tests read the committed fixture tree (<see cref="CurrentInputsFixture"/>), never the
/// repository's own invest documents.</summary>
public class CurrentOwnerMembershipTests
{
    private const string InvestPath = "docs/planning/invest";
    private const string NextSlot = "<a id=\"level-070\"></a>";

    // Minimal valid engine and consumers documents; no numbered LEVEL- heading.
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

    // Valid documents with every form of declaration, and with identities in prose that declare nothing.
    private const string EveryFormEngine = """
        ## ENGINE-CORE-1
        ### ENGINE-CORE-2d · sub-slice owner
        ## LEGACY-0 · roadmap owner
        ## Disposition of every P0 ID
        | ID | Staged at | Current disposition |
        | --- | --- | --- |
        | P0-001–003 | Current | Current |
        | P0-022 / P0-023 | Current | Current |
        """;
    private const string EveryFormConsumers = """
        ## CAT-001-I Ball
        ## CAT-002-I Other
        Source criteria CAT-001-D, S010-D and S999-I are prose, not owner declarations.
        ## Exact fixture proof children
        | Canonical owner | Current level/instance | Kind / locked | Consumer proof | Source criteria |
        | --- | --- | --- | --- | --- |
        | <a id="fix-001-001"></a>FIX-001-001 | first/ball | ball / True | CAT-001-V | FIX-001-001 |
        """;
    private const string EveryFormScope = """
        ## S269 Current owner
        ### LAW-FIELD-I Grouped owner
        Grouped LAW-FIELD-F criterion only.
        ## ANIM-1
        ## MOBILE-02
        ## MOBILE-03
        ## MOBILE-05
        ## MOBILE-06
        ## OPT-SLEEP
        ## LEVEL-001
        ## LEVEL-069c
        ## ELEMENT-n Generic placeholder
        """;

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

    /// <summary>A document left out of the reading would take its clauses away, and each would only show as a missing scope.</summary>
    [Fact]
    public void AnOwnerAndItsClauseAreReadFromEachInvestDocument()
    {
        // The seven documents that declare owners, each with an owner and a source clause that no other document has.
        (string Document, string Number)[] added = [("engine", "901"), ("current-consumers", "902"), ("gpu-physics", "903"),
            ("refinements", "904"), ("decisions", "905"), ("scope-corrections", "906"), ("campaign", "907")];
        var root = CurrentInputsFixture.Copy();
        try
        {
            foreach (var (document, number) in added)
                File.AppendAllText(Path.Combine(root.FullName, InvestPath, document + ".md"),
                    $"\n\n## S{number}\n\n**Exact source clauses:** [sequence-task-{number}](../requirements.md#sequence-task-{number}).\n");

            var scopes = CurrentOwnerRelations.Read(root).Scopes;

            Assert.All(added, item => Assert.Equal([new WorkOrderId("S" + item.Number)],
                scopes.GetValueOrDefault(new(RequirementOrigin.Task, new("sequence-task-" + item.Number)), [])));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void TheOwnersAreExactlyThoseThatHeadingsAndTablesDeclare()
    {
        // Two scope documents declare the same owners: each counts once.
        var owners = CurrentOwnerMembership.Parse(EveryFormEngine, EveryFormConsumers, [EveryFormScope, EveryFormScope]);

        // Whole-set equality: an owner taken from prose (CAT-001-D, S010-D, S999-I, LAW-FIELD-F), from the placeholder ELEMENT-n or from
        // outside a P0 range fails it, and so does a lost one. A fixture row declares its fixture and its proof.
        string[] declared = ["ENGINE-CORE-1", "ENGINE-CORE-2d", "LEGACY-0", "P0-001", "P0-002", "P0-003", "P0-022", "P0-023",
            "CAT-001-I", "CAT-002-I", "CAT-001-V", "FIX-001-001",
            "S269", "LAW-FIELD-I", "ANIM-1", "MOBILE-02", "MOBILE-03", "MOBILE-05", "MOBILE-06", "OPT-SLEEP", "LEVEL-001", "LEVEL-069c"];
        Assert.Equal(Sorted(declared), Sorted(owners.Select(id => id.Value)));
    }

    /// <summary>Each row changes one thing in the valid engine document. Accepted, it would lose or invent P0 owners without a word.</summary>
    [Theory]
    [InlineData("001–003", "003–001", "Invalid current P0 range.")]
    [InlineData("001–003", "001–1000", "Unknown current P0 ID syntax.")]
    [InlineData("001–003", "001..003", "Unknown current P0 ID syntax.")]
    [InlineData("## Disposition of every P0 ID", "## Another table", "Missing or duplicate current P0 disposition table.")]
    public void AMalformedP0TableIsRefused(string valid, string malformed, string refusal)
    {
        var engine = EveryFormEngine.Replace(valid, malformed, StringComparison.Ordinal);
        var error = Assert.Throws<InvalidDataException>(() => CurrentOwnerMembership.Parse(engine, EveryFormConsumers, [EveryFormScope]));
        Assert.Equal(refusal, error.Message);
    }

    /// <summary>Each row changes one thing in the valid consumers document: a proof whose catalogue owner no heading declares, an anchor
    /// that names another fixture, no anchor, a second table, the same row again, and the same fixture with another declared owner's proof.</summary>
    [Theory]
    [InlineData("## CAT-001-I Ball", "## CAT-003-I Ball", "Fixture proof criterion has no declared catalogue owner.")]
    [InlineData("id=\"fix-001-001\"", "id=\"fix-001-002\"", "Malformed current fixture owner declaration.")]
    [InlineData("<a id=\"fix-001-001\"></a>", "", "Malformed current fixture owner declaration.")]
    [InlineData("## Exact fixture proof children", "## Exact fixture proof children\n## Exact fixture proof children",
        "Current fixture owner table is missing or duplicated.")]
    [InlineData("| FIX-001-001 |",
        "| FIX-001-001 |\n| <a id=\"fix-001-001\"></a>FIX-001-001 | first/ball | ball / True | CAT-001-V | FIX-001-001 |",
        "Duplicate current fixture identity.")]
    [InlineData("CAT-001-V | FIX-001-001 |",
        "CAT-001-V | FIX-001-001 |\n| <a id=\"fix-001-001\"></a>FIX-001-001 | first/ball | ball / True | CAT-002-V | FIX-001-001 |",
        "Duplicate current fixture identity.")]
    public void AMalformedFixtureTableIsRefused(string valid, string malformed, string refusal)
    {
        var consumers = EveryFormConsumers.Replace(valid, malformed, StringComparison.Ordinal);
        var error = Assert.Throws<InvalidDataException>(() => CurrentOwnerMembership.Parse(EveryFormEngine, consumers, [EveryFormScope]));
        Assert.Equal(refusal, error.Message);
    }

    /// <summary>A document that lost its text would otherwise take its owners away unnoticed.</summary>
    [Fact]
    public void ADocumentThatDeclaresNoOwnerIsRefused()
    {
        var error = Assert.Throws<InvalidDataException>(() => CurrentOwnerMembership.Parse(EveryFormEngine, EveryFormConsumers, [EveryFormScope, ""]));
        Assert.Equal("Current authority document has no declared owner headings.", error.Message);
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
    [InlineData("S269-?")]
    [InlineData("LEGACY-0aa")]
    [InlineData("LEGACY-0A")]
    // A sub-slice letter follows a numbered slice only.
    [InlineData("ENGINE-COREa")]
    public void AMalformedOwnerIdentityIsRefusedNamingIt(string identity)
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
