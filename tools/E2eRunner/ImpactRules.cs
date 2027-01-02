namespace CuriousContraptions.E2eRunner;

/// <summary>What a changed path affects (spec ImpactRules task). Each path resolves to exactly one kind.</summary>
internal enum ImpactKind { NoBrowserImpact = 1, Suite, SharedTestModule, Element, Level, WorkshopArea, PackageBuild, Catalogue, Full }

/// <summary>Why a path selects the full run (the guide's Tier 3 triggers, plus central interaction files and unknown paths).</summary>
internal enum FullReason { MaterialEngine = 1, SharedRuntime, SharedDriverInfrastructure, AllInteraction, RunnerItself, Build, Unknown }

/// <summary>One path-classification rule: a name (reported in reasons), its kind and its path predicate.</summary>
internal sealed record PathRule(string Name, ImpactKind Kind, Func<string, bool> Matches, FullReason? Full = null);

internal sealed class ImpactRules
{
    private readonly IReadOnlyDictionary<string, PartId>? _packages;
    public ImpactRules(IReadOnlyDictionary<string, PartId>? packages)
    {
        _packages = packages;
        Rules = CreateRules();
    }

    public IReadOnlyList<PathRule> Rules { get; }

    public bool MappingUnavailableFor(string path) => _packages is null && Under(path, "elements");

    private bool IsPackageSource(string path) => PackagePart(path) is not null && !path.EndsWith(".csproj", StringComparison.Ordinal);

    /// <summary>One directory per declared identity; invalid mapping prevents narrowed package selection.</summary>
    public static IReadOnlyDictionary<string, PartId>? PackageDirectories(IReadOnlyList<ImpactContext.BundleElement>? elements)
    {
        if (elements is null || elements.Count == 0) return null;
        var result = new Dictionary<string, PartId>(StringComparer.Ordinal);
        var identities = new HashSet<PartId>();
        foreach (var element in elements)
        {
            const string prefix = "res://elements/";
            if (element.ScenePath is not { } scene || !scene.StartsWith(prefix, StringComparison.Ordinal)) return null;
            var segments = scene[prefix.Length..].Split('/');
            if (segments.Length < 2 || segments.Any(segment => segment.Length == 0 || segment is "." or ".." ||
                    segment.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '_' and not '-' and not '.')) ||
                !scene.EndsWith(".tscn", StringComparison.Ordinal)) return null;
            if (!identities.Add(element.Part) || !result.TryAdd(segments[0], element.Part)) return null;
        }
        return result;
    }

    /// <summary>Every engine/ (outside engine/gpu), ui/ and scenes/ source to its Workshop area. A file's Godot .uid sidecar follows
    /// its source. A test checks the table against `git ls-files engine ui scenes`; a missing file is Unknown, so Full.</summary>
    public static readonly IReadOnlyDictionary<string, WorkshopArea> AreaFiles = new Dictionary<string, WorkshopArea>(StringComparer.Ordinal)
    {
        ["engine/RuntimeProviders.cs"] = WorkshopArea.AllInteraction,
        ["engine/MachineWorld.cs"] = WorkshopArea.AllInteraction,
        ["engine/MachineWorld.Gpu.cs"] = WorkshopArea.AllInteraction,
        ["engine/WorkshopUiBinding.cs"] = WorkshopArea.AllInteraction,
        ["engine/MachinePart.cs"] = WorkshopArea.AllInteraction,
        ["engine/PartOpacity.cs"] = WorkshopArea.AllInteraction,
        ["engine/WorkshopResources.cs"] = WorkshopArea.AllInteraction,
        ["ui/Workshop.cs"] = WorkshopArea.AllInteraction,
        ["ui/SwipeList.cs"] = WorkshopArea.AllInteraction,
        ["ui/WorkshopNumbers.cs"] = WorkshopArea.AllInteraction,
        ["ui/WaitingLine.cs"] = WorkshopArea.AllInteraction,
        ["ui/WorkshopPresses.cs"] = WorkshopArea.AllInteraction,
        ["ui/MachineKeeper.cs"] = WorkshopArea.AllInteraction,
        ["ui/EngineLog.cs"] = WorkshopArea.AllInteraction,
        ["ui/WorkshopKeeping.cs"] = WorkshopArea.AllInteraction,
        ["ui/WorkshopSaves.cs"] = WorkshopArea.AllInteraction,
        ["ui/WorkshopKeys.cs"] = WorkshopArea.AllInteraction,
        ["ui/WorkshopLevels.cs"] = WorkshopArea.LevelPicker,
        ["ui/WorkshopMenu.cs"] = WorkshopArea.Guidance,
        ["ui/WorkshopReasons.cs"] = WorkshopArea.Guidance,
        ["ui/WorkshopStanding.cs"] = WorkshopArea.Configuration,
        ["ui/WorkshopRoom.cs"] = WorkshopArea.AllInteraction,
        ["engine/PlacementRoom.cs"] = WorkshopArea.AllInteraction,
        ["ui/WorkshopUndo.cs"] = WorkshopArea.AllInteraction,
        ["ui/StepButton.cs"] = WorkshopArea.Configuration,
        ["ui/SwitchedOff.cs"] = WorkshopArea.AllInteraction,
        ["ui/ListLook.cs"] = WorkshopArea.AllInteraction,
        ["ui/NumberPad.cs"] = WorkshopArea.Configuration,
        ["ui/WorkshopSettings.cs"] = WorkshopArea.Configuration,
        ["ui/WorkshopGpu.cs"] = WorkshopArea.AllInteraction,
        ["ui/WorkshopRunCommands.cs"] = WorkshopArea.AllInteraction,
        ["ui/RunWishes.cs"] = WorkshopArea.AllInteraction,
        ["ui/WorkshopFallenParts.cs"] = WorkshopArea.AllInteraction,
        ["ui/WorkshopButtonWords.cs"] = WorkshopArea.AllInteraction,
        ["ui/WorkshopSpeedWatch.cs"] = WorkshopArea.AllInteraction,
        ["ui/WorkshopUiFailure.cs"] = WorkshopArea.AllInteraction,
        ["ui/WorkshopRejectionWords.cs"] = WorkshopArea.AllInteraction,
        ["ui/WorkshopBuildWords.cs"] = WorkshopArea.AllInteraction,
        ["ui/UndoWords.cs"] = WorkshopArea.AllInteraction,
        ["ui/BenchPoints.cs"] = WorkshopArea.AllInteraction,
        ["ui/ConnectionKinds.cs"] = WorkshopArea.Connections,
        ["ui/BenchDrawing.cs"] = WorkshopArea.Connections,
        ["ui/PageLayout.cs"] = WorkshopArea.AllInteraction,
        ["ui/OpeningView.cs"] = WorkshopArea.AllInteraction,
        ["ui/WorkshopPage.cs"] = WorkshopArea.AllInteraction,
        ["ui/LessonTools.cs"] = WorkshopArea.Connections,
        ["ui/ConnectionTools.cs"] = WorkshopArea.Connections,
        ["ui/ConnectionToolBar.cs"] = WorkshopArea.Connections,
        ["ui/WorkshopTools.cs"] = WorkshopArea.Connections,
        ["ui/BenchView.cs"] = WorkshopArea.AllInteraction,
        ["ui/WorkshopBenchPress.cs"] = WorkshopArea.AllInteraction,
        ["ui/SocketMarks.cs"] = WorkshopArea.Connections,
        ["ui/SocketWords.cs"] = WorkshopArea.Connections,
        ["ui/WorkshopPartWords.cs"] = WorkshopArea.Palette,
        ["ui/StrandPicking.cs"] = WorkshopArea.Connections,
        ["ui/WorkshopChosenStrand.cs"] = WorkshopArea.Connections,
        ["ui/StrandOffers.cs"] = WorkshopArea.Connections,
        ["ui/StrandStarts.cs"] = WorkshopArea.Connections,
        ["ui/WorkshopStrandWords.cs"] = WorkshopArea.Connections,
        ["ui/WorkshopStrands.cs"] = WorkshopArea.Connections,
        ["scenes/workshop.tscn"] = WorkshopArea.AllInteraction,
        ["engine/PartDefinition.cs"] = WorkshopArea.Palette,
        ["engine/PartRegistry.cs"] = WorkshopArea.Palette,
        ["ui/WorkshopIcons.cs"] = WorkshopArea.Palette,
        ["ui/WorkshopPalette.cs"] = WorkshopArea.Palette,
        ["engine/Workbench.cs"] = WorkshopArea.BenchPlacement,
        ["ui/WorkshopBenchPlacement.cs"] = WorkshopArea.BenchPlacement,
        ["ui/PlacementShadows.cs"] = WorkshopArea.BenchPlacement,
        ["ui/PlaceSearch.cs"] = WorkshopArea.BenchPlacement,
        ["engine/SnapSockets.cs"] = WorkshopArea.BenchPlacement,
        ["engine/PlacementPose.cs"] = WorkshopArea.BenchPlacement,
        ["engine/PlacementPutDown.cs"] = WorkshopArea.BenchPlacement,
        ["ui/RotationGizmo.cs"] = WorkshopArea.Gizmo,
        ["engine/IResizablePart.cs"] = WorkshopArea.Gizmo,
        ["ui/WorkshopGuidance.cs"] = WorkshopArea.Guidance,
        ["ui/WorkshopConnections.cs"] = WorkshopArea.Connections,
        ["ui/StrandEdits.cs"] = WorkshopArea.Connections,
        ["ui/WorkshopHand.cs"] = WorkshopArea.Connections,
        ["ui/WorkshopConfiguration.cs"] = WorkshopArea.Configuration,
        ["ui/WorkshopAtmosphere.cs"] = WorkshopArea.Configuration,
        ["ui/WorkshopPuzzle.cs"] = WorkshopArea.LevelPicker,
        ["engine/WorkshopVisualBinding.cs"] = WorkshopArea.Presentation,
        ["ui/WorkshopAnimation.cs"] = WorkshopArea.Presentation,
        ["ui/WorkshopArtwork.cs"] = WorkshopArea.Presentation,
        ["engine/presentation/AnimationBatch.cs"] = WorkshopArea.Presentation,
        ["engine/presentation/AnimationEvaluation.cs"] = WorkshopArea.Presentation,
        ["engine/presentation/AnimationImpulseDefinition.cs"] = WorkshopArea.Presentation,
        ["engine/presentation/AnimationOscillationDefinition.cs"] = WorkshopArea.Presentation,
        ["engine/presentation/AnimationValues.cs"] = WorkshopArea.Presentation,
    };

    /// <summary>The area of an engine/, ui/ or scenes/ path (its .uid sidecar follows the source), or null when the table lacks it.</summary>
    public static WorkshopArea? AreaOf(string path)
    {
        var source = path.EndsWith(".cs.uid", StringComparison.Ordinal) ? path[..^".uid".Length] : path;
        return AreaFiles.TryGetValue(source, out var area) ? area : null;
    }

    private static readonly string[] NoBrowserToolDirectories =
        ["CodeGate.Tests", "Coverage", "Coverage.Tests", "Ownership", "anvil", "LifecycleContract", "WireContract", "TraceAllocations"];

    private static bool Under(string path, string directory) => path.StartsWith(directory + "/", StringComparison.Ordinal);
    private static bool TopLevelIn(string path, string directory, string extension) =>
        Under(path, directory) && path.IndexOf('/', directory.Length + 1) < 0 && path.EndsWith(extension, StringComparison.Ordinal);
    private static string FileNameOf(string path) => path[(path.LastIndexOf('/') + 1)..];
    private static string? ElementDirectory(string path) =>
        Under(path, "elements") && path.IndexOf('/', "elements/".Length) is var slash and > 0 ? path["elements/".Length..slash] : null;

    /// <summary>The rule table. Full rules take precedence over every other rule (a build file inside a package is a build change);
    /// any other overlap is an error that the rule-table test forbids.</summary>
    private IReadOnlyList<PathRule> CreateRules() =>
    [
        new("docs/**", ImpactKind.NoBrowserImpact, path => Under(path, "docs")),
        new("_bmad-output/**", ImpactKind.NoBrowserImpact, path => Under(path, "_bmad-output")),
        new("_bmad/**", ImpactKind.NoBrowserImpact, path => Under(path, "_bmad")),
        new(".claude/**", ImpactKind.NoBrowserImpact, path => Under(path, ".claude")),
        new(".agents/**", ImpactKind.NoBrowserImpact, path => Under(path, ".agents")),
        new("root *.md", ImpactKind.NoBrowserImpact, path => !path.Contains('/', StringComparison.Ordinal) && path.EndsWith(".md", StringComparison.Ordinal)),
        new("tools/e2e/README.md", ImpactKind.NoBrowserImpact, path => path == "tools/e2e/README.md"),
        new("CuriousContraptions.tests/**", ImpactKind.NoBrowserImpact, path => Under(path, "CuriousContraptions.tests")),
        new("tools/{CodeGate.Tests,Coverage,Coverage.Tests,Ownership,anvil,LifecycleContract,WireContract,TraceAllocations}/**", ImpactKind.NoBrowserImpact,
            path => NoBrowserToolDirectories.Any(directory => Under(path, "tools/" + directory))),
        new("tools/e2e/<suite>.test.ts", ImpactKind.Suite, path => SuiteCatalogue.TryParsePath(path) is not null),
        new("tools/e2e/*.ts (shared module)", ImpactKind.SharedTestModule,
            path => TopLevelIn(path, "tools/e2e", ".ts") && !SuiteCatalogue.IsSuitePath(path)),
        new("tools/*.ts (shared module)", ImpactKind.SharedTestModule, path => TopLevelIn(path, "tools", ".ts")),
        new("elements/<package>/**", ImpactKind.Element, IsPackageSource),
        new("known package and solution build", ImpactKind.PackageBuild, path => path == BuildImpact.Solution || (PackagePart(path) is not null && path.EndsWith(".csproj", StringComparison.Ordinal))),
        new("suite catalogue rows", ImpactKind.Catalogue, path => path == "tools/E2eRunner/SuiteCatalogue.cs"),
        new("content/puzzles.json", ImpactKind.Level, path => path == "content/puzzles.json"),
        new("engine/** (outside engine/gpu), ui/**, scenes/** (area table)", ImpactKind.WorkshopArea,
            path => (Under(path, "engine") && !Under(path, "engine/gpu")) || Under(path, "ui") || Under(path, "scenes")),
        new("engine/gpu/**", ImpactKind.Full, path => Under(path, "engine/gpu"), FullReason.MaterialEngine),
        new("workers, client, contracts and schemas", ImpactKind.Full,
            path => Under(path, "CuriousContraptions.Simulation") || path.StartsWith("CuriousContraptions.Animation", StringComparison.Ordinal) ||
                Under(path, "CuriousContraptions.web") || path.StartsWith("CuriousContraptions.Abstractions", StringComparison.Ordinal) ||
                Under(path, "CuriousContraptions.Bundle") || Under(path, "CuriousContraptions.Core") ||
                Under(path, "CuriousContraptions.FlatBuffers") || Under(path, "schemas"),
            FullReason.SharedRuntime),
        new("tools/{BundleElements,Preview}/**", ImpactKind.Full,
            path => Under(path, "tools/BundleElements") || Under(path, "tools/Preview"), FullReason.SharedDriverInfrastructure),
        new("tools/E2eRunner*/**", ImpactKind.Full,
            path => (Under(path, "tools/E2eRunner") && path != "tools/E2eRunner/SuiteCatalogue.cs") || Under(path, "tools/E2eRunner.Tests"), FullReason.RunnerItself),
        new("build files", ImpactKind.Full,
            path => (path.EndsWith(".csproj", StringComparison.Ordinal) && PackagePart(path) is null) || (path.EndsWith(".slnx", StringComparison.Ordinal) && path != BuildImpact.Solution) ||
                FileNameOf(path).StartsWith("Directory.Build.", StringComparison.Ordinal) ||
                path is "global.json" or "project.godot" or "export_presets.cfg",
            FullReason.Build),
    ];

    /// <summary>The unmatched-path rule.</summary>
    public static readonly PathRule UnknownRule = new("unmatched path", ImpactKind.Full, _ => true, FullReason.Unknown);

    /// <summary>The one rule for a path: a Full rule wins; otherwise exactly one rule matches, or none (Unknown).</summary>
    public PathRule Resolve(string path)
    {
        var matching = Rules.Where(rule => rule.Matches(path)).ToArray();
        if (matching.FirstOrDefault(rule => rule.Kind == ImpactKind.Full) is { } full) return full;
        return matching.Length switch
        {
            0 => UnknownRule,
            1 => matching[0],
            _ => throw new InvalidOperationException(
                $"Overlapping impact rules for {path}: {string.Join(", ", matching.Select(rule => rule.Name))}."),
        };
    }

    /// <summary>The element package directory of an elements/ path (null outside elements/).</summary>
    public PartId? PackagePart(string path) =>
        ElementDirectory(path) is { } directory && _packages is not null && _packages.TryGetValue(directory, out var part) ? part : null;
}
