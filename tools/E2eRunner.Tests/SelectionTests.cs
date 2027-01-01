using CuriousContraptions.Abstractions;
using Xunit;

namespace CuriousContraptions.E2eRunner.Tests;

/// <summary>AC3: the Tier 2 selection, table-driven over the real repository with base/head overrides.</summary>
public sealed class SelectionTests
{
    private static string? Head(string path) { var full = Path.Combine(TestRepository.Root, path); return File.Exists(full) ? File.ReadAllText(full) : null; }

    private static Task<string?> BaseAsync(string path) => Task.FromResult(Head(path));

    private static Task<Selection> SelectAsync(string[] paths, Func<string, string?>? headOverride = null) =>
        Selector.SelectAsync(paths, new ImpactContext(TestRepository.Root, BaseAsync, headOverride is null ? null : path => headOverride(path) ?? Head(path)));

    private static string[] Names(Selection selection) => [.. selection.Suites.Select(suite => SuiteCatalogue.FileName(suite.Suite)).Order(StringComparer.Ordinal)];
    private static readonly string[] Smoke = ["engine-core-2a1", "engine-core-2b1"];


    [Fact]
    public async Task PackageIdentityComesFromBundleSceneDirectory()
    {
        var bundle = TestRepository.Read(ImpactContext.BundlePath)
            .Replace("res://elements/Counter/counter.tscn", "res://elements/UnfamiliarDirectory/device.tscn", StringComparison.Ordinal);
        Assert.NotEqual(TestRepository.Read(ImpactContext.BundlePath), bundle);
        var selection = await SelectAsync(["elements/UnfamiliarDirectory/Device.cs"], headOverride:
            path => path == ImpactContext.BundlePath ? bundle : null);
        Assert.Equal(SelectionMode.Selected, selection.Mode);
        Assert.Equal("counter", Assert.Single(selection.Paths).Detail);
        Assert.Contains("cat-020", Names(selection));
        Assert.Contains("cat-005", Names(selection));
        Assert.DoesNotContain("cat-049", Names(selection));
        Assert.Equal(SelectionMode.Full, (await SelectAsync(["elements/Counter/Device.cs"], headOverride:
            path => path == ImpactContext.BundlePath ? bundle : null)).Mode);
    }

    [Fact]
    public async Task AnUnfamiliarDeclaredPackageNeedsNoImpactTableEdit()
    {
        const string bundle = """
            {"Elements":[{"Metadata":{"Id":"unfamiliar_part","ScenePath":"res://elements/NovelPackage/device.tscn"},"Ports":[]}]}
            """;
        var context = new ImpactContext(TestRepository.Root, BaseAsync, path => path == ImpactContext.BundlePath ? bundle : Head(path));
        Assert.Equal(new PartId("unfamiliar_part"), context.Rules.PackagePart("elements/NovelPackage/Device.cs"));
        Assert.Equal(ImpactKind.Element, context.Rules.Resolve("elements/NovelPackage/Device.cs").Kind);
        // The distinct coverage gate still refuses a package with no named interaction suite.
        var error = await Assert.ThrowsAsync<RunnerException>(() => Selector.SelectAsync(["elements/NovelPackage/Device.cs"], context));
        Assert.Equal(RunnerError.NoPrimarySuite, error.Error);
        const string lesson = """
            [{"id":"first_principles","availability":"Playable","placements":[{"slot":"probe","instance":{"part":"unfamiliar_part","locked":true}}]}]
            """;
        var covered = new ImpactContext(TestRepository.Root, BaseAsync, path => path switch
        {
            ImpactContext.BundlePath => bundle,
            ImpactContext.LevelsPath => lesson,
            _ => Head(path)
        });
        var selection = await Selector.SelectAsync(["elements/NovelPackage/Device.cs"], covered);
        Assert.Equal(SelectionMode.Selected, selection.Mode);
        Assert.Equal("unfamiliar_part", Assert.Single(selection.Paths).Detail);
        Assert.Contains("anim-1a", Names(selection));
        Assert.Contains("engine-core-2c", Names(selection));
        Assert.Contains("palette-placement", Names(selection));
        Assert.DoesNotContain("cat-020", Names(selection));
    }

    [Theory]
    [InlineData("res://elements/Counter/../device.tscn")]
    [InlineData("res://elements//device.tscn")]
    [InlineData("res://parts/Counter/device.tscn")]
    [InlineData("res://elements/Counter/device.svg")]
    [InlineData("res://elements/Counter/device.tscn?x")]
    [InlineData(null)]
    public async Task MalformedPackagePathsSelectFullImpact(string? scene)
    {
        var bundle = System.Text.Json.JsonSerializer.Serialize(new
        {
            Elements = new[] { new { Metadata = new { Id = "counter", ScenePath = scene }, Ports = Array.Empty<object>() } }
        });
        var selection = await SelectAsync(["elements/Counter/Device.cs"], headOverride: path => path == ImpactContext.BundlePath ? bundle : null);
        Assert.Equal(SelectionMode.Full, selection.Mode);
        Assert.Equal(FullReason.Unknown, Assert.Single(selection.Paths).Full);
    }

    [Theory]
    [InlineData("counter", "Other")]
    [InlineData("other", "Counter")]
    public async Task DuplicatePackageIdentitiesOrDirectoriesSelectFullImpact(string secondId, string secondDirectory)
    {
        var bundle = System.Text.Json.JsonSerializer.Serialize(new
        {
            Elements = new[]
            {
                new { Metadata = new { Id = "counter", ScenePath = "res://elements/Counter/device.tscn" }, Ports = Array.Empty<object>() },
                new { Metadata = new { Id = secondId, ScenePath = $"res://elements/{secondDirectory}/device.tscn" }, Ports = Array.Empty<object>() }
            }
        });
        var selection = await SelectAsync(["elements/Counter/Device.cs"], headOverride: path => path == ImpactContext.BundlePath ? bundle : null);
        Assert.Equal(SelectionMode.Full, selection.Mode);
        Assert.Null(await BuildImpact.Parts(BuildImpact.Solution, new ImpactContext(TestRepository.Root, BaseAsync,
            path => path == ImpactContext.BundlePath ? bundle : Head(path))));
    }

    [Fact]
    public async Task CounterDeclarationSelectsOwnIntegrationConnectedAndSmoke()
    {
        var selection = await SelectAsync(["elements/Counter/CounterElementDeclaration.cs"]);
        Assert.Equal(SelectionMode.Selected, selection.Mode);
        var required = new[] { "arch-9a-catalogue", "cat-002", "cat-005", "cat-015a", "cat-017", "cat-020", "cat-023b", "cat-037", "cat-051", "cat-052",
            "cat-052-lamp", "cat-052-two-plates", "engine-core-2a1", "engine-core-2b1", "palette-placement", "pkg-3", "anim-1b" };
        Assert.All(required, name => Assert.Contains(name, Names(selection)));
        Assert.DoesNotContain("cat-049", Names(selection)); // unrelated bend-only proof must not turn this into Full
        IReadOnlyList<string> Reasons(SuiteId id) => selection.Suites.Single(suite => suite.Suite == id).Reasons;
        Assert.Contains("integration: places counter", Reasons(SuiteId.Cat052Lamp));
        Assert.Contains("own: elements/Counter/CounterElementDeclaration.cs changes counter", Reasons(SuiteId.Cat020));
        Assert.Contains("integration: places counter", Reasons(SuiteId.Cat020));
        Assert.Contains("connected: counter.ActivationIn Signal pressure_plate.ActivationOut", Reasons(SuiteId.Cat052));
        Assert.Contains("connected: counter.PowerIn Electrical battery.Supply", Reasons(SuiteId.Cat005));
        Assert.Contains("integration: places every palette part (counter)", Reasons(SuiteId.PalettePlacement));
        Assert.Contains("smoke pair", Reasons(SuiteId.EngineCore2b1));
        Assert.False(selection.Tier3Required);
    }

    [Theory]
    [InlineData("elements/Ball/ball.tscn", "ball")]
    [InlineData("elements/Ball/icon.svg", "ball")]
    [InlineData("elements/SignalLamp/SignalLampElementDeclaration.cs", "lamp")]
    [InlineData("elements/Receiver/ReceiverElementDeclaration.cs", "basket")]
    // PKG-3: the moved scenes map to their parts by content; their primary suites are cat-022 (Story 9.5a) and cat-063 (C-Switch).
    [InlineData("elements/DelayBox/delay.tscn", "delay")]
    [InlineData("elements/ImpactSwitch/switch.tscn", "switch")]
    public async Task ElementWithoutAPrimarySuiteUsesDeclaredCoverage(string path, string part)
    {
        var selection = await SelectAsync([path]);
        Assert.Equal(SelectionMode.Selected, selection.Mode);
        Assert.Contains(selection.Suites, suite => suite.Reasons.Any(reason => reason.Contains($"places {part}", StringComparison.Ordinal)));
        Assert.All(SuiteCatalogue.SmokePair, smoke => Assert.Contains(selection.Suites, suite => suite.Suite == smoke));
    }

    [Fact]
    public async Task PartPreplacedByADeclaredLevelSelectsThatLevelsSuites()
    {
        // domino_effect's current typed placements lock a Basketball, the end Domino and a Signal lamp. cat-023b declares that
        // level but does not place a Basketball itself, so changing the Basketball selects it only through the level (B1, spec D6).
        var selection = await SelectAsync(["elements/Ball/BallElementDeclaration.cs"]);
        Assert.Equal(SelectionMode.Selected, selection.Mode);
        Assert.Contains("integration: level domino_effect places ball",
            Assert.Single(selection.Suites, suite => suite.Suite == SuiteId.Cat023b).Reasons);
        // Control: the lesson no longer pre-places a Bowling ball, so a Bowling ball change reaches no suite through domino_effect.
        var bowling = (await SelectAsync(["elements/BowlingBall/BowlingBallElementDeclaration.cs"])).Suites.Select(suite => suite.ReasonLine).ToArray();
        Assert.Contains("cat-014\town: elements/BowlingBall/BowlingBallElementDeclaration.cs changes bowling; integration: places bowling", bowling);
        Assert.DoesNotContain(bowling, line => line.Contains("level domino_effect", StringComparison.Ordinal));
    }

    /// <summary>Story 9A.14 deleted the parts tree: a path under it names no element, so it is unknown and selects the full run.</summary>
    [Theory]
    [InlineData("parts/catalog/ball.tres")]
    [InlineData("parts/scenes/ball.tscn")]
    public async Task APathUnderTheDeletedPartsTreeIsUnknown(string path)
    {
        var selection = await SelectAsync([path]);
        Assert.Equal(SelectionMode.Full, selection.Mode);
        Assert.Equal(FullReason.Unknown, Assert.Single(selection.Paths).Full);
    }

    [Fact]
    public async Task OneChangedLevelSelectsTheSuitesDeclaringIt()
    {
        var current = TestRepository.Read(ImpactContext.LevelsPath);
        var edited = current.Replace("\"id\": \"clear_pipe\"", "\"id\": \"clear_pipe\", \"edited\": true", StringComparison.Ordinal);
        Assert.NotEqual(current, edited);
        var selection = await SelectAsync([ImpactContext.LevelsPath], headOverride: path => path == ImpactContext.LevelsPath ? edited : null);
        Assert.Equal(["cat-048b", .. Smoke, "tube-snapping"], Names(selection));
        Assert.Contains("cat-048b\tlevel: declares clear_pipe", selection.Suites.Select(suite => suite.ReasonLine));
    }

    [Fact]
    public void TheGeneratedBundleIsReadWithNamedDomainsAndDirections()
    {
        var bundle = ImpactContext.BundleElements(TestRepository.Read(ImpactContext.BundlePath));
        Assert.NotNull(bundle);
        var counter = bundle.Single(element => element.Part == new PartId("counter"));
        Assert.Equal([new(new PortId("ActivationIn"), SimulationDomain.Signal, PortDirection.Input), new(new PortId("ActivationOut"), SimulationDomain.Signal, PortDirection.Output),
            new(new PortId("PowerIn"), SimulationDomain.Electrical, PortDirection.Input), new ImpactContext.BundlePort(new PortId("Supply"), SimulationDomain.Electrical, PortDirection.Output)],
            counter.Ports);
        Assert.Equal("res://elements/Counter/counter.tscn", counter.ScenePath);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("{\"Elements\": [{\"Metadata\": {\"Id\": \"counter\", \"ScenePath\": \"res://x.tscn\"}, \"Ports\": [{\"Id\": \"PowerIn\", \"Domain\": 2, \"Direction\": \"Input\"}]}]}")]
    [InlineData("{\"Elements\": [{\"Metadata\": {\"Id\": \"counter\", \"ScenePath\": \"res://x.tscn\"}, \"Ports\": [{\"Id\": \"PowerIn\", \"Domain\": \"Voltage\", \"Direction\": \"Input\"}]}]}")]
    [InlineData("{\"Elements\": [{\"Metadata\": {\"Id\": \"counter\", \"ScenePath\": \"res://x.tscn\"}, \"Ports\": [{\"Id\": \"\", \"Domain\": \"Electrical\", \"Direction\": \"Input\"}]}]}")]
    [InlineData("{\"Elements\": [{\"Metadata\": {\"Id\": \"counter\", \"ScenePath\": \"res://x.tscn\"}, \"Ports\": [{\"Socket\": \"PowerIn\", \"Domain\": \"Electrical\", \"Direction\": \"Input\"}]}]}")]
    public async Task AnElementChangeWithAnUnreadableBundleIsFull(string bundle)
    {
        var selection = await SelectAsync(["elements/Counter/CounterElementDeclaration.cs"], headOverride: path => path == ImpactContext.BundlePath ? bundle : null);
        Assert.Equal(SelectionMode.Full, selection.Mode);
        Assert.Contains("is missing or does not parse", Assert.Single(selection.Paths).Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SharedConsoleModuleSelectsItsImporters()
    {
        var selection = await SelectAsync(["tools/workshop-console.ts"]);
        Assert.Equal(["anim-1a", "arch-9a-catalogue", "capacity-9r", "capacity-9r5b", "cat-002", "cat-014", "cat-017", "cat-020", "cat-023a", "cat-023b", "cat-030", "cat-037", "cat-048a",
            "cat-048b", "cat-049", "cat-050", "cat-050-joined", "cat-051", "cat-051-own-supply", "cat-052", "cat-052-lamp", "cat-052-two-plates", "engine-core-2a1", "engine-core-2b1", "engine-core-2b2", "engine-core-2b3",
            "engine-core-2b4", "engine-core-2c", "pkg-1", "pkg-3", "tube-snapping"], Names(selection));
    }

    private static readonly Dictionary<string, FullReason> FullPaths = new(StringComparer.Ordinal)
    {
        ["tools/e2e/workshop-driver.ts"] = FullReason.SharedDriverInfrastructure,
        ["tools/e2e/workshop-wire.ts"] = FullReason.SharedDriverInfrastructure,
        ["tools/present.ts"] = FullReason.SharedDriverInfrastructure,
        ["tools/workshop-close-findings.ts"] = FullReason.SharedDriverInfrastructure,
        ["engine/gpu/WorkshopSimulation.cs"] = FullReason.MaterialEngine,
        ["engine/gpu/NewSolverStage.cs"] = FullReason.MaterialEngine,
        ["CuriousContraptions.Simulation/Program.cs"] = FullReason.SharedRuntime,
        ["CuriousContraptions.web/wwwroot/workshop-client.js"] = FullReason.SharedRuntime,
        ["ui/Workshop.cs"] = FullReason.AllInteraction,
        ["ui/Workshop.cs.uid"] = FullReason.AllInteraction,
        ["engine/WorkshopResources.cs"] = FullReason.AllInteraction,
        ["engine/WorkshopResources.cs.uid"] = FullReason.AllInteraction,
        ["ui/WorkshopNewPanel.cs"] = FullReason.Unknown,
        ["notes.txt"] = FullReason.Unknown,
        ["tools/e2e/cat-099.test.ts"] = FullReason.Unknown,
        ["tools/E2eRunner/Scheduler.cs"] = FullReason.RunnerItself,
        ["tools/Preview/Program.cs"] = FullReason.SharedDriverInfrastructure,
    };

    public static TheoryData<string> FullPathCases => [.. FullPaths.Keys];

    [Theory]
    [MemberData(nameof(FullPathCases))]
    public async Task SharedOrUnknownChangeSelectsTheFullRun(string path)
    {
        var reason = FullPaths[path];
        var selection = await SelectAsync([path]);
        Assert.Equal(SelectionMode.Full, selection.Mode);
        Assert.True(selection.Tier3Required);
        Assert.Equal(reason, Assert.Single(selection.Paths).Full);
        Assert.Equal(SuiteCatalogue.All.Count, selection.Suites.Count);
        Assert.All(selection.Suites, suite => Assert.StartsWith($"full: {path} ({reason}", suite.Reasons[0], StringComparison.Ordinal));
    }

    [Fact]
    public async Task WorkshopAreaFileSelectsTheAreaSuitesAndSmoke()
    {
        var selection = await SelectAsync(["ui/WorkshopBenchPlacement.cs", "engine/PartRegistry.cs"]);
        // Story 9R.6: tube-snapping also exercises bench placement (the snap-socket join, engine/SnapSockets.cs).
        // PKG-1 and PKG-3: pkg-1 and pkg-3 place their packaged parts from the palette onto the bench; Story 9A.14's
        // arch-9a-catalogue places every bundle element.
        Assert.Equal(["arch-9a-catalogue", "engine-core-2a1", "engine-core-2b1", "palette-placement", "pkg-1", "pkg-3", "tube-snapping"], Names(selection));
        Assert.Contains("palette-placement\tarea: Palette (engine/PartRegistry.cs); area: BenchPlacement (ui/WorkshopBenchPlacement.cs)",
            selection.Suites.Select(suite => suite.ReasonLine));
    }

    [Fact]
    public async Task DocsOnlySelectsTheSmokePair()
    {
        var selection = await SelectAsync(["docs/delivery-workflow.md", "README.md", "_bmad-output/planning-artifacts/epics.md", "tools/e2e/README.md"]);
        Assert.Equal(Smoke, Names(selection));
        Assert.All(selection.Paths, path => Assert.Equal(ImpactKind.NoBrowserImpact, path.Kind));
    }

    [Fact]
    public async Task EmptySetSelectsTheSmokePair()
    {
        var selection = await SelectAsync([]);
        Assert.Equal(SelectionMode.Selected, selection.Mode);
        Assert.Equal(Smoke, Names(selection));
    }

    [Fact]
    public async Task RenameOutOfElementsIsFull()
    {
        var selection = await SelectAsync(["elements/Counter/CounterElementDeclaration.cs", "misc/CounterElementDeclaration.cs"]);
        Assert.Equal(SelectionMode.Full, selection.Mode);
        Assert.Contains(selection.Paths, path => path.Path == "misc/CounterElementDeclaration.cs" && path.Full == FullReason.Unknown);
    }

    [Fact]
    public async Task ChangedSuiteSelectsItself()
    {
        var selection = await SelectAsync(["tools/e2e/cat-049.test.ts"]);
        Assert.Equal(["cat-049", .. Smoke], Names(selection));
    }

    [Theory]
    [InlineData("elements/Counter/icon.svg", "counter")]
    [InlineData("elements/SystemClock/clock.tscn", "clock")]
    [InlineData("elements/Springboard/springboard.tscn", "spring")]
    [InlineData("elements/Funnel/funnel.tscn", "funnel")]
    [InlineData("elements/Pipe/pipe.tscn", "pipe")]
    [InlineData("elements/PipeBend45/pipe_bend_45.tscn", "pipe_bend_45")]
    [InlineData("elements/PipeBend90/pipe_bend_90.tscn", "pipe_bend_90")]
    public async Task CatalogueAndScenesMapByContent(string path, string part) =>
        Assert.Equal(part, Assert.Single((await SelectAsync([path])).Paths).Detail);

    [Fact]
    public async Task RuleTableResolvesEveryTrackedPathWithoutOverlap()
    {
        var failures = new List<string>();
        var context = new ImpactContext(TestRepository.Root, BaseAsync);
        foreach (var path in await TestRepository.ListFilesAsync())
        {
            try { context.Rules.Resolve(path); }
            catch (InvalidOperationException error) { failures.Add(error.Message); }
        }
        Assert.Empty(failures);
    }

    [Fact]
    public async Task AreaTableMatchesEngineUiAndScenes()
    {
        var files = (await TestRepository.ListFilesAsync("engine", "ui", "scenes")).Where(path => !path.StartsWith("engine/gpu/", StringComparison.Ordinal)).ToArray();
        Assert.Equal("", string.Join(", ", files.Where(path => ImpactRules.AreaOf(path) is null)));
        Assert.Equal("", string.Join(", ", ImpactRules.AreaFiles.Keys.Where(path => !files.Contains(path))));
    }

    [Theory]
    [InlineData("/Users/x/repo/README.md")]
    [InlineData("docs/../README.md")]
    [InlineData("docs\\x.md")]
    [InlineData("Tools/e2e/cat-049.test.ts")]
    [InlineData("tools/e2e/CAT-049.test.ts")]
    [InlineData("docs//x.md")]
    public void ChangedListRejectsNonRepositoryOrNonCanonicalPaths(string path)
    {
        var refusal = Assert.Throws<RunnerException>(() => ChangeSet.Validate(TestRepository.Root, path));
        Assert.Equal(RunnerError.InvalidChangedPath, refusal.Error);
    }

    [Fact]
    public void ChangedListAcceptsCanonicalAndDeletedPaths()
    {
        Assert.Equal("tools/e2e/cat-049.test.ts", ChangeSet.Validate(TestRepository.Root, "tools/e2e/cat-049.test.ts"));
        Assert.Equal("tools/e2e/gone.test.ts", ChangeSet.Validate(TestRepository.Root, "tools/e2e/gone.test.ts"));
    }
}
