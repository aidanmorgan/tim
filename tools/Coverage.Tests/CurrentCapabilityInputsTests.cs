using CuriousContraptions.Coverage;
using Xunit;

namespace CuriousContraptions.CoverageTests;

/// <summary>The capability preparation over current inputs. The document-reading tests read the committed fixture tree
/// (<see cref="CurrentInputsFixture"/>), never the repository's own documents (owner decision 24ac).</summary>
public class CurrentCapabilityInputsTests
{
    private static readonly SourcePath BallResource = new("elements/Ball/BallElementDeclaration.cs");
    private static readonly SourcePath BaseballResource = new("elements/Baseball/BaseballElementDeclaration.cs");
    private static readonly SourceKey GrantedTask = new(RequirementOrigin.Task, new("sequence-task-265"));
    private static readonly SourceKey AmbiguousTask = new(RequirementOrigin.Task, new("sequence-task-266"));
    private static readonly SourceKey NamedTask = new(RequirementOrigin.Task, new("sequence-task-530"));
    [Fact]
    public void RetiredImplementationClaimsDoNotRemoveCapabilityObligations()
    {
        Assert.False(CapabilityImplementationRequirements.CurrentDeclarations.ContainsKey(EngineCapability.ElectricalPower));
        Assert.False(CapabilityImplementationRequirements.CurrentDeclarations.ContainsKey(EngineCapability.JointConstraint));
        Assert.False(CapabilityImplementationRequirements.CurrentDeclarations.ContainsKey(EngineCapability.FiniteLedger));
        Assert.Contains(EngineCapability.ElectricalPower, CapabilityCatalogueRequirements.Values[new("battery")]);
        Assert.Contains(EngineCapability.FiniteLedger, CapabilityCatalogueRequirements.Values[new("battery")]);
        Assert.NotEmpty(CapabilityImplementationRequirements.CurrentDeclarations[EngineCapability.ContactImpulse]);
        Assert.Equal(Enum.GetValues<EngineCapability>().Length, CapabilityRequirements.Dependencies.Count);
    }

    [Fact]
    public void CurrentPreparationPreservesObligationsAndReportsAllUnresolvedRoles()
    {
        var root = CurrentInputsFixture.Copy();
        try
        {
            var sources = RequirementDiscovery.Discover(root);
            var preparation = CapabilityInputs.Prepare(root, sources);
            var expected = preparation.Expectations;
            // The fixture's obligations, each kept separate: three tasks (265, 266 and the named 530), two catalogue parts
            // (ball, laser), one authored fixture (first_lesson/ball) and two research containers (the gap audit and the
            // docs/*research.md file).
            Assert.Equal(8, sources.Count);
            Assert.Equal(2, sources.Count(source => source.Key.Origin == RequirementOrigin.Catalogue));
            Assert.Equal(1, sources.Count(source => source.Key.Origin == RequirementOrigin.Fixture));
            Assert.Equal(["docs/component-research.md", "docs/physics-puzzle-gap-audit.md"],
                sources.Where(source => source.Key.Origin == RequirementOrigin.Research).Select(source => source.Key.Id.Value));
            // One Configuration mode each for ball and laser; the named Baseball mode waits for a granted owner.
            Assert.Equal(2, expected.Modes.Count);
            Assert.Equal(sources.Count, expected.Classifications.Count);
            // S010-D is an owner the capability owner map names and the fixture documents do not declare.
            Assert.Contains(preparation.Issues, issue => issue.Problem == CurrentInputProblem.UnknownOwner && issue.Identity == "S010-D");
            var ambiguous = Assert.Single(preparation.Issues, issue => issue.Identity == AmbiguousTask.Id.Value);
            Assert.Equal(CurrentInputProblem.AmbiguousScope, ambiguous.Problem);
            Assert.Equal([new WorkOrderId("S257"), new WorkOrderId("S270")], ambiguous.Candidates);
            Assert.Equal(CurrentInputProblem.MissingScope,
                Assert.Single(preparation.Issues, issue => issue.Identity == NamedTask.Id.Value).Problem);
            // Control: the explicitly granted task resolves to its one owner and reports nothing.
            Assert.DoesNotContain(preparation.Issues, issue => issue.Identity == GrantedTask.Id.Value);
            Assert.Equal(new WorkOrderId("S269"), expected.SourceOwners[GrantedTask]);
            Assert.Empty(expected.ImplementationEligibleOwners);
            var ball = new SourceKey(RequirementOrigin.Catalogue, new("ball"));
            var planned = new SourceKey(RequirementOrigin.Catalogue, new("laser"));
            Assert.Equal(ConsumerKind.CurrentPart, expected.Classifications[ball].Consumer);
            Assert.Equal(ConsumerKind.FutureDeclaration, expected.Classifications[planned].Consumer);
            Assert.NotEmpty(expected.RequiredSymbols[ball]);
            Assert.False(expected.RequiredSymbols.ContainsKey(planned));
            Assert.Equal(CapabilityCatalogueRequirements.Values[planned.Id], expected.RequiredCapabilities[planned]);
            Assert.Equal(new WorkOrderId("CAT-001-I"), expected.SourceOwners[ball]);
            var error = Assert.Throws<InvalidDataException>(() => CapabilityInputs.Discover(root, sources));
            Assert.Contains("Current capability inputs unresolved", error.Message);
            Assert.Contains("AmbiguousScope: sequence-task-266 [S257, S270]", error.Message);
            Assert.DoesNotContain("work-register", error.Message);
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void PlannedAbsentResourcesDoNotBlockCurrentInputsButAdmittedRemovalDoes()
    {
        var target = CurrentInputsFixture.Copy();
        try
        {
            // Ball and Baseball are admitted packages; Laser is planned with no package.
            Assert.False(Directory.Exists(Path.Combine(target.FullName, "elements/Laser")));
            var sources = RequirementDiscovery.Discover(target);
            var prepared = CapabilityInputs.Prepare(target, sources);
            Assert.Equal(8, sources.Count);
            Assert.Equal(2, prepared.Expectations.Modes.Count);
            Assert.Equal(2, prepared.Expectations.RequiredCapabilities.Keys.Count(key => key.Origin == RequirementOrigin.Catalogue));
            var catalogue = CurrentCatalogue.Read(target);
            Assert.Equal(2, catalogue.Elements.Length);
            Assert.Equal("FIX-001-001", Assert.Single(catalogue.Fixtures).Id.Value);
            Assert.Equal(BallResource, catalogue.Admitted[new("ball")]);
            var baseball = Path.Combine(target.FullName, BaseballResource.Value);
            var baseballText = File.ReadAllText(baseball);
            File.WriteAllText(baseball, baseballText.Replace("Id: \"baseball\"", "Id: \"ball\""));
            Assert.Contains("'ball' is declared by both", Assert.Throws<InvalidDataException>(() => CurrentCatalogue.Read(target)).Message);
            File.WriteAllText(baseball, baseballText.Replace("Id: \"baseball\"", "Id: \"softball\""));
            Assert.Contains("'softball' is not a declared part identity",
                Assert.Throws<InvalidDataException>(() => CurrentCatalogue.Read(target)).Message);
            File.WriteAllText(baseball, baseballText);
            Assert.Equal(BaseballResource, CurrentCatalogue.Read(target).Admitted[new("baseball")]);
            File.Delete(Path.Combine(target.FullName, BallResource.Value));
            Assert.Contains("have no element declaration: ball.", Assert.Throws<InvalidDataException>(() => CurrentCatalogue.Read(target)).Message);
        }
        finally { if (target.Exists) target.Delete(true); }
    }

    [Fact]
    public void LinkCardinalityNeverGrantsProofAndRepeatedExplicitRolesCoalesce()
    {
        var ids = new HashSet<WorkOrderId> { new("S269"), new("S270") };
        const string link = "**Exact source clauses:** [sequence-task-265](../requirements.md#sequence-task-265).";
        var key = new SourceKey(RequirementOrigin.Task, new("sequence-task-265"));
        var single = CurrentOwnerRelations.Parse(ids, ["## S269\n" + link]);
        var issues = new List<CurrentInputIssue>();
        Assert.Null(single.ResolveProof(key, issues));
        Assert.Equal(CurrentInputProblem.UnresolvedProofRole, Assert.Single(issues).Problem);
        var grant = "## S269\nOriginal owner, all criteria and technical stage: S269. " + link;
        var explicitRole = CurrentOwnerRelations.Parse(ids, [grant, grant]);
        issues.Clear();
        Assert.Equal(new WorkOrderId("S269"), explicitRole.ResolveProof(key, issues));
        Assert.Empty(issues);
        var multiple = CurrentOwnerRelations.Parse(ids, [grant, "## S270\n" + link]);
        issues.Clear();
        Assert.Null(multiple.ResolveProof(key, issues));
        Assert.Equal(CurrentInputProblem.AmbiguousScope, Assert.Single(issues).Problem);
        Assert.Equal(2, issues[0].Candidates.Length);
        Assert.Throws<InvalidDataException>(() => CurrentOwnerRelations.Parse(ids, [grant.Replace("stage: S269", "stage: S270")]));
        Assert.Throws<InvalidDataException>(() => CurrentOwnerRelations.Parse(ids, [link]));
    }

    private static readonly SymbolId[] ConstructionSymbols = [new("PartRegistry"), new("MachinePart"), new("WorkshopResources")];

    [Fact]
    public void AdmittedResourceClosureRejectsMissingDuplicateAndEscapingLinksAndBindsBytes()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(directory, "elements/Ball"));
        Directory.CreateDirectory(Path.Combine(directory, "engine"));
        var root = new DirectoryInfo(directory);
        var resource = Path.Combine(directory, BallResource.Value);
        var scene = Path.Combine(directory, "elements/Ball/ball.tscn");
        var script = Path.Combine(directory, "engine/MachinePart.cs");
        const string resourceText = "Id: \"ball\",\nScenePath: \"res://elements/Ball/ball.tscn\",";
        const string sceneText = "[node name=\"ball\" type=\"Node3D\"]";
        try
        {
            File.WriteAllText(resource, resourceText);
            File.WriteAllText(scene, sceneText);
            File.WriteAllText(script, "public class MachinePart {}");
            File.WriteAllText(Path.Combine(directory, "engine/PartRegistry.cs"), "public class PartRegistry {}");
            File.WriteAllText(Path.Combine(directory, "engine/WorkshopResources.cs"), "public class WorkshopResources {}");
            var first = CapabilityInputs.ReadResourceClosure(root, BallResource);
            Assert.Equal(2, first.Artifacts.Length);
            Assert.Equal(ConstructionSymbols, first.Symbols.Select(symbol => symbol.Symbol));
            File.WriteAllText(script, "public class MachinePart { public float Mass; }");
            Assert.NotEqual(first.Symbols[1].FileHash, CapabilityInputs.ReadResourceClosure(root, BallResource).Symbols[1].FileHash);
            File.WriteAllText(scene, sceneText + "\n# authored change");
            Assert.NotEqual(first.Artifacts[1].Hash, CapabilityInputs.ReadResourceClosure(root, BallResource).Artifacts[1].Hash);
            File.WriteAllText(resource, resourceText + "\n" + resourceText);
            Assert.Throws<InvalidDataException>(() => CapabilityInputs.ReadResourceClosure(root, BallResource));
            File.WriteAllText(resource, resourceText.Replace("elements/Ball/ball.tscn", "../outside.tscn"));
            Assert.Throws<ArgumentException>(() => CapabilityInputs.ReadResourceClosure(root, BallResource)); // SourcePath refuses it
            File.WriteAllText(resource, resourceText);
            File.Delete(scene);
            Assert.Throws<FileNotFoundException>(() => CapabilityInputs.ReadResourceClosure(root, BallResource));
        }
        finally { Directory.Delete(directory, true); }
    }

    /// <summary>A live repository-consistency check kept as a named exception to owner decision 24ac, alongside
    /// <c>CurrentCatalogueTests.ActualPartIdentityTableDeclaresEveryCatalogueResource</c>: every element package declaration binds
    /// one scene that is native artwork (one Node3D root, no script, well-formed external resources), the rule
    /// <see cref="CapabilityInputs.ReadResourceClosure"/> applies to an admitted package. Element scenes are code, not documents;
    /// this check reads no document, and the packages are discovered, never listed by hand.</summary>
    [Fact]
    public void EveryElementPackageSceneIsNativeArtwork()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "CuriousContraptions.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var declarations = Directory.EnumerateDirectories(Path.Combine(root.FullName, "elements"))
            .SelectMany(directory => Directory.EnumerateFiles(directory, "*ElementDeclaration.cs"))
            .Select(path => new SourcePath(Path.GetRelativePath(root.FullName, path).Replace('\\', '/')))
            .ToArray();
        Assert.NotEmpty(declarations);
        Assert.All(declarations, declaration =>
        {
            var closure = CapabilityInputs.ReadResourceClosure(root, declaration);
            Assert.Equal(declaration, closure.Artifacts[0].Path);
            Assert.EndsWith(".tscn", closure.Artifacts[1].Path.Value, StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData("")]
    [InlineData("ScenePath: \"res://elements/Ball/ball.tscn\",\nScenePath: \"res://elements/Ball/ball.tscn\",")]
    [InlineData("ScenePath: \"res://elements/Ball/ball.svg\",")]
    public void ActualResourcePropertyBindingMustResolve(string binding)
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(directory, "elements/Ball"));
        try
        {
            File.WriteAllText(Path.Combine(directory, BallResource.Value), "Id: \"ball\",\n" + binding);
            File.WriteAllText(Path.Combine(directory, "elements/Ball/ball.tscn"), "[node name=\"ball\" type=\"Node3D\"]");
            Assert.Throws<InvalidDataException>(() => CapabilityInputs.ReadResourceClosure(new(directory), BallResource));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Theory]
    [InlineData("")]
    [InlineData("[node name=\"ball\" type=\"Node\"]")]
    [InlineData("[node name=\"ball\" type=\"Node3D\"]\n[node name=\"other\" type=\"Node3D\"]")]
    [InlineData("[node name=\"ball\" type=\"Node3D\"]\nscript = null")]
    [InlineData("[ext_resource type=\"Script\" path=\"res://engine/MachinePart.cs\" id=\"1\"]\n[node name=\"ball\" type=\"Node3D\"]")]
    [InlineData("[ext_resource type=\"Mesh\" path=\"res://elements/Ball/mesh.obj\" id=\"1\"]\n[ext_resource type=\"Mesh\" path=\"res://elements/Ball/mesh.obj\" id=\"1\"]\n[node name=\"ball\" type=\"Node3D\"]")]
    [InlineData("[ext_resource type=\"Mesh\" id=\"1\"]\n[node name=\"ball\" type=\"Node3D\"]")]
    public void ArtworkRequiresOneNativeRootAndValidExternalIdentities(string scene)
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(directory, "elements/Ball"));
        try
        {
            File.WriteAllText(Path.Combine(directory, BallResource.Value), "Id: \"ball\",\nScenePath: \"res://elements/Ball/ball.tscn\",");
            File.WriteAllText(Path.Combine(directory, "elements/Ball/ball.tscn"), scene);
            Assert.Throws<InvalidDataException>(() => CapabilityInputs.ReadResourceClosure(new(directory), BallResource));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void NamedPackageClosureIsRequiredWithoutGrantingCompletion()
    {
        var target = CurrentInputsFixture.Copy();
        var key = NamedTask;
        try
        {
            var sources = RequirementDiscovery.Discover(target);
            var prepared = CapabilityInputs.Prepare(target, sources);
            Assert.Contains(prepared.Issues, issue => issue.Identity == key.Id.Value && issue.Problem == CurrentInputProblem.MissingScope);
            Assert.False(prepared.Expectations.SourceOwners.ContainsKey(key));
            Assert.DoesNotContain(prepared.Expectations.Modes, mode => mode.Source == key);
            var package = Assert.Single(CurrentCatalogue.Read(target).NamedPackages);
            Assert.Equal(new PlannedMode(ModeDimension.Configuration, ModeChoice.Fixed), Assert.Single(package.Modes));
            Assert.Contains(prepared.Expectations.RequiredArtifacts[key], artifact =>
                artifact.Path == new SourcePath("elements/Baseball/baseball.tscn"));
            Assert.Equal(ConstructionSymbols, prepared.Expectations.RequiredSymbols[key].Select(symbol => symbol.Symbol));
            Assert.Equal(CapabilityTaskRequirements.Values[key].Capabilities, prepared.Expectations.RequiredCapabilities[key]);
            Assert.Empty(prepared.Expectations.ImplementationEligibleOwners);
            // A genuine explicit source-role grant allows the declared mode; package existence alone did not.
            var decisions = Path.Combine(target.FullName, NamedPackageSources.DecisionPath.Value);
            var decisionText = File.ReadAllText(decisions);
            File.WriteAllText(decisions, decisionText.Replace("### S636 · Conditional design decision; adoption status preserved",
                "### S636 · Conditional design decision; adoption status preserved\n\n" +
                "Original owner, all criteria and technical stage: S636. **Exact source clauses:** [sequence-task-530](../requirements.md#sequence-task-530)."));
            var resolved = CapabilityInputs.Prepare(target, RequirementDiscovery.Discover(target));
            Assert.Equal(new WorkOrderId("S636"), resolved.Expectations.SourceOwners[key]);
            Assert.Contains(new ModeContract(key, ModeDimension.Configuration, ModeChoice.Fixed, new("S636")), resolved.Expectations.Modes);
            Assert.DoesNotContain(resolved.Issues, issue => issue.Identity == key.Id.Value);
            Assert.Empty(resolved.Expectations.ImplementationEligibleOwners);
            // Provenance must be rediscovered after a source changes.
            Assert.Throws<InvalidDataException>(() => CapabilityInputs.Prepare(target, sources));
            File.WriteAllText(decisions, decisionText);
            var scene = Path.Combine(target.FullName, "elements/Baseball/baseball.tscn");
            File.Delete(scene);
            Assert.Throws<FileNotFoundException>(() => CapabilityInputs.Prepare(target, RequirementDiscovery.Discover(target)));
            File.Delete(Path.Combine(target.FullName, "elements/Baseball/BaseballElementDeclaration.cs"));
            Assert.Contains("have no element declaration: baseball.", Assert.Throws<InvalidDataException>(() => CurrentCatalogue.Read(target)).Message);
        }
        finally { if (target.Exists) target.Delete(true); }
    }
}
