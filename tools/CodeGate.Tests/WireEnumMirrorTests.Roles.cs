using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-CAPABILITY-INSTANCES D2 completeness (B2a review repair, decided 22 Dec 2026 by the coordinator under owner
/// delegation): every enum declared in production C# source has exactly one wire role, so a closed set cannot cross a worker or
/// thread boundary as a raw integer with no schema enum. The universe is read from source with Roslyn across every
/// <see cref="ProductionSourceRoots"/> project, keyed by fully qualified name, so it includes the worker projects whose assemblies
/// this test does not load. Failure: a set added, or newly carried by a record, without a decision about how it crosses.</summary>
public sealed partial class WireEnumMirrorTests
{
    /// <summary>How a production enum relates to the encoded records that cross a worker or thread boundary.</summary>
    internal enum WireRole
    {
        /// <summary>An encoded record carries it across a boundary, so it has a schema enum and a pair in <see cref="Pairs"/>.</summary>
        Paired,
        /// <summary>Marked [MirroredToTypeScript]: TypeScript reads it through tools/EnumMirror, and no encoded record carries it. Its
        /// integer crosses only a JavaScript interop call, so it converts only at a listed interop member.</summary>
        MirroredToTypeScript,
        /// <summary>Written to and read from the Simulation worker's world bytes only, including the row order of a joint's impulse
        /// slots; those bytes never leave that worker.</summary>
        WorldAbiInternal,
        /// <summary>Carried only by the canonical body record, whose codec no production code calls.</summary>
        TestOnlyCodec,
        /// <summary>No record carries it, but the Simulation project converts it to an integer for in-process use only: an array
        /// index, a bit position or the high half of a packed solver-row or contact-feature key, never a value written to bytes.</summary>
        SimulationInProcess,
        /// <summary>No record carries it and TypeScript does not read it, but a listed member converts it to an integer for in-process
        /// use only: a table or component index, a dense route-table index, a flag bit, a packed contact-feature key, a sign, a
        /// displayed code or a declared choice option index.</summary>
        InProcessInteger,
        /// <summary>No encoded or hand-laid record carries its value and TypeScript does not read it: in-process C#, never converted
        /// to or from a number or another set.</summary>
        NoRecord,
    }

    private static readonly string[] WorldAbiInternal =
    [
        "CuriousContraptions.Gpu.CompliantSampleState",
        "CuriousContraptions.Gpu.OrientationSensorPhase",
        "CuriousContraptions.Gpu.PhysicsCandidateStatus",
        "CuriousContraptions.Gpu.PhysicsFailure",
        "CuriousContraptions.Gpu.PrismaticDriveKind",
        "CuriousContraptions.Gpu.PrismaticRowKind",
        "CuriousContraptions.Gpu.RevoluteDriveKind",
        "CuriousContraptions.Gpu.RevoluteRowKind",
        "CuriousContraptions.Gpu.RopeTouch",
        "CuriousContraptions.Gpu.RopeTurn",
        "CuriousContraptions.Gpu.RopeWay",
    ];

    private static readonly string[] TestOnlyCodec =
    [
        "CuriousContraptions.Gpu.BodyCandidateStatus",
        "CuriousContraptions.Gpu.CellScale",
        "CuriousContraptions.Gpu.TimeScale",
    ];

    private static readonly string[] SimulationInProcess =
    [
        "CuriousContraptions.Simulation.Rows.ContactRowKind",
        "CuriousContraptions.Simulation.Rows.JointSourceKind",
        "CuriousContraptions.Simulation.QueryUser",
        "CuriousContraptions.Simulation.Rows.RowPasses",
        "CuriousContraptions.Simulation.Rows.RowSourceStep",
        "CuriousContraptions.Simulation.Rows.RowSourceTable",
        "CuriousContraptions.Simulation.Rows.SolverPass",
        "CuriousContraptions.Simulation.WorkshopCollisionKernels.CylinderFeature",
    ];

    private static readonly string[] InProcessInteger =
    [
        "CuriousContraptions.Abstractions.TargetSelectorKind",
        "CuriousContraptions.Bundle.BundleErrorCode",
        "CuriousContraptions.Elements.Fan.FanElementDeclaration.SupplyMode",
        "CuriousContraptions.Gpu.HollowContactQuery.HollowFeature",
        "CuriousContraptions.Gpu.HollowSurface",
        "CuriousContraptions.Presentation.AnimationBatch.AnimationKind",
        "CuriousContraptions.Presentation.AnimationRepeat",
        "CuriousContraptions.ResizeAxes",
        "CuriousContraptions.WorkshopVisualBinding.ColourComponent",
    ];

    private static readonly string[] NoRecord =
    [
        "CuriousContraptions.Abstractions.ActuatorObservationState",
        "CuriousContraptions.Abstractions.AdmissionRefusal",
        "CuriousContraptions.Abstractions.ElementCategory",
        "CuriousContraptions.Abstractions.EngineProviderId",
        "CuriousContraptions.Abstractions.EngineProviderRefusal",
        "CuriousContraptions.Abstractions.EventSourceIdentity",
        "CuriousContraptions.Abstractions.FiniteWorkObservationState",
        "CuriousContraptions.Abstractions.Fluid.FluidPortRole",
        "CuriousContraptions.Abstractions.GeometryComponent",
        "CuriousContraptions.Abstractions.GeometryTargetKind",
        "CuriousContraptions.Abstractions.MaterialComponent",
        "CuriousContraptions.Abstractions.Mechanical.BodyMassSourceKind",
        "CuriousContraptions.Abstractions.Mechanical.HingeSupportOrder.VisitState",
        "CuriousContraptions.Abstractions.Mechanical.KinematicMode",
        "CuriousContraptions.Abstractions.Mechanical.MechanicalValueSource",
        "CuriousContraptions.Abstractions.Mechanical.PrincipalMomentOperation",
        "CuriousContraptions.Abstractions.Mechanical.PrismaticCommand",
        "CuriousContraptions.Abstractions.ParameterEditorPolicy",
        "CuriousContraptions.Abstractions.ParameterKind",
        "CuriousContraptions.Abstractions.ParameterRunEdit",
        "CuriousContraptions.Abstractions.ParameterUnit",
        "CuriousContraptions.Abstractions.PortDirection",
        "CuriousContraptions.Abstractions.PortSignalKind",
        "CuriousContraptions.Abstractions.PresentationActuator",
        "CuriousContraptions.Abstractions.PresentationAxes",
        "CuriousContraptions.Abstractions.PresentationDriverFamily",
        "CuriousContraptions.Abstractions.PresentationDriverRules.CurvePlayback",
        "CuriousContraptions.Abstractions.PresentationMappings",
        "CuriousContraptions.Abstractions.PresentationReference",
        "CuriousContraptions.Abstractions.PresentationStatePayload",
        "CuriousContraptions.Abstractions.RingSlotCopy",
        "CuriousContraptions.Abstractions.RopeAttachmentRole",
        "CuriousContraptions.Abstractions.Signal.CoordinateMeasure",
        "CuriousContraptions.Abstractions.Signal.SignalNodeKind",
        "CuriousContraptions.Abstractions.Signal.SignalTerminal",
        "CuriousContraptions.Abstractions.Signal.SignalTopologyRejection",
        "CuriousContraptions.Abstractions.Signal.ThresholdLevelKind",
        "CuriousContraptions.Abstractions.SignalEventMagnitude",
        "CuriousContraptions.Abstractions.SnapSocketKind",
        "CuriousContraptions.Gpu.ActivationFields",
        "CuriousContraptions.Gpu.ActivationInput",
        "CuriousContraptions.Gpu.ActivationMemoryFields",
        "CuriousContraptions.Gpu.ActivationOccurrenceTiming",
        "CuriousContraptions.Gpu.ActivationOrigins.OriginRefusal",
        "CuriousContraptions.Gpu.ActivationProvenance",
        "CuriousContraptions.Gpu.ActivationSensor",
        "CuriousContraptions.Gpu.ActivationTransitionKind",
        "CuriousContraptions.Gpu.AssistanceValue",
        "CuriousContraptions.Gpu.AuthoredInventoryUse",
        "CuriousContraptions.Gpu.BoxQueryRefusal",
        "CuriousContraptions.Gpu.BrowserWorkshopClient.CancelPreparation",
        "CuriousContraptions.Gpu.CaptureInstallation",
        "CuriousContraptions.Gpu.ConnectionFault",
        "CuriousContraptions.Gpu.ContactOwnerForm",
        "CuriousContraptions.Gpu.ContactWorkEffect",
        "CuriousContraptions.Gpu.ElementPortRejection",
        "CuriousContraptions.Gpu.EnergyExpressionKind",
        "CuriousContraptions.Gpu.GasInventoryPhase",
        "CuriousContraptions.Gpu.GoalField",
        "CuriousContraptions.Gpu.GpuDeviceOwnership",
        "CuriousContraptions.Gpu.HollowContactSupport",
        "CuriousContraptions.Gpu.MaterialQueryResult",
        "CuriousContraptions.Gpu.MaterialSweepQuery.Division",
        "CuriousContraptions.Gpu.PhysicalRequestLane",
        "CuriousContraptions.Gpu.PartAllowanceKind",
        "CuriousContraptions.Gpu.PassageSensorPhase",
        "CuriousContraptions.Gpu.PuzzleAvailability",
        "CuriousContraptions.Gpu.SimulationMemoryPhase",
        "CuriousContraptions.Gpu.StoredKind",
        "CuriousContraptions.Gpu.SupplyTopologyRefusal",
        "CuriousContraptions.Gpu.TickAttempt",
        "CuriousContraptions.Gpu.TickContent",
        "CuriousContraptions.Gpu.WireFaultReason",
        "CuriousContraptions.Gpu.WorkbenchColour",
        "CuriousContraptions.Gpu.WorkerEnvelopeRejection",
        "CuriousContraptions.Gpu.WorkshopCommandEffect",
        "CuriousContraptions.Gpu.WorkshopCommandRoute",
        "CuriousContraptions.Gpu.WorkshopEditRejection",
        "CuriousContraptions.Gpu.WorkshopGoalPhase",
        "CuriousContraptions.Gpu.WorkshopGpuOperation",
        "CuriousContraptions.Gpu.WorkshopPortDirection",
        "CuriousContraptions.Gpu.WorkshopSaveRejection",
        "CuriousContraptions.Gpu.WorkshopSignalKind",
        "CuriousContraptions.Gpu.WorkshopUiFeedback",
        "CuriousContraptions.Gpu.WorkshopUiTarget",
        "CuriousContraptions.Gpu.WorkshopWireFlatBuffers.ResponseReadPhase",
        "CuriousContraptions.BenchTarget",
        "CuriousContraptions.DeleteAnswer",
        "CuriousContraptions.KeptState",
        "CuriousContraptions.LineKind",
        "CuriousContraptions.MarkLook",
        "CuriousContraptions.NumberRow.StepOutcome",
        "CuriousContraptions.PartHandles",
        "CuriousContraptions.PartPanelForm",
        "CuriousContraptions.PlacementRefusal",
        "CuriousContraptions.PointedFace",
        "CuriousContraptions.RefusedRequest",
        "CuriousContraptions.SaveAnswer",
        "CuriousContraptions.Workshop.AskedFrom",
        "CuriousContraptions.Workshop.LessonDifficulty",
        "CuriousContraptions.Workshop.RopeCut",
        "CuriousContraptions.Presentation.AnimationClock",
        "CuriousContraptions.Presentation.AnimationEndpoint",
        "CuriousContraptions.Presentation.AnimationImpulseCurve",
        "CuriousContraptions.Presentation.AnimationImpulseOverlap",
        "CuriousContraptions.Presentation.AnimationImpulseState.OccurrencePhase",
        "CuriousContraptions.Presentation.AnimationPlayback",
        "CuriousContraptions.Presentation.AnimationStop",
        "CuriousContraptions.Simulation.ContactSupport",
        "CuriousContraptions.Simulation.CrossingKind",
        "CuriousContraptions.Simulation.HollowPartnerManifold",
        "CuriousContraptions.Simulation.Rows.BoxSide",
        "CuriousContraptions.Simulation.Rows.BudgetSide",
        "CuriousContraptions.Simulation.Rows.ExactRowKind",
        "CuriousContraptions.Simulation.Rows.ExactRowSolver.HardRow",
        "CuriousContraptions.Simulation.Rows.ExactRowSolver.Rhs",
        "CuriousContraptions.Simulation.Rows.ExactRowSolver.Step",
        "CuriousContraptions.Simulation.Rows.ExactSolveEnd",
        "CuriousContraptions.Simulation.Rows.LedgerPayerKind",
        "CuriousContraptions.Simulation.Rows.LedgerRowKind",
        "CuriousContraptions.Simulation.Rows.RowBoundKind",
        "CuriousContraptions.Simulation.Rows.RowFamily",
        "CuriousContraptions.Simulation.Rows.RowMeasure",
        "CuriousContraptions.Simulation.Rows.RowSoftness",
        "CuriousContraptions.Simulation.Rows.RowStatus",
        "CuriousContraptions.Simulation.Rows.SlotState",
        "CuriousContraptions.Simulation.Rows.WakeCause",
        "CuriousContraptions.Simulation.SpatialTree",
        "CuriousContraptions.Simulation.WorkshopConstraintSolver.RollingSupport",
        "CuriousContraptions.SwipeList.Finger",
        "CuriousContraptions.WorkshopUiControl",
        "CuriousContraptions.WorkshopVisualBinding.MaterialUse",
    ];

    // engine/gpu files outside the world ABI types and the Simulation project that still run only in the Simulation worker and read
    // its world rows: the activation network evaluates orientation sensor rows, and a numerical failure is raised as an exception there.
    private static readonly string[] WorldAbiConsumers = ["engine/gpu/ActivationSources.cs","engine/gpu/PhysicsNumericalException.cs"];

    // The canonical body codec's own files: its static codec, the runtime codec interface and the Core adapter that exposes it.
    private static readonly string[] CanonicalBodyCodecFiles =
    [
        "engine/gpu/CanonicalBodyCodec.cs", "CuriousContraptions.Abstractions/RuntimeCodecs.cs",
        "CuriousContraptions.Core/CoreCanonicalBodyCodec.cs", "CuriousContraptions.Core/CoreRuntimeCodecs.cs",
    ];

    private static readonly Lazy<SourceFile[]> Sources = new(LoadProductionSources);

    [Fact]
    public void EveryProductionEnumHasExactlyOneWireRole()
    {
        var sources = Sources.Value;
        // Every C# root contributes parsed source; schemas holds the .fbs schema and no C#.
        string[] silent = [.. ProductionSourceRoots.Directories.Where(root => root != "schemas" &&
            !sources.Any(source => source.Path.StartsWith(root + "/", StringComparison.Ordinal)))];
        Assert.True(silent.Length == 0, "Production roots with no C# source: " + string.Join(", ", silent));
        var declared = Declarations(sources);
        string[] duplicates = [.. declared.GroupBy(declaration => declaration.Name, StringComparer.Ordinal).Where(group => group.Count() > 1)
            .Select(group => $"{group.Key} ({string.Join(", ", group.Select(declaration => declaration.Path))})")];
        Assert.True(duplicates.Length == 0, "Enums declared twice: " + string.Join("; ", duplicates));
        // Setup preconditions: the universe reaches the worker projects the old assembly scan never loaded, and a nested enum.
        Assert.Contains(declared, declaration => declaration.Path.StartsWith("CuriousContraptions.Simulation/", StringComparison.Ordinal));
        Assert.Contains(declared, declaration => declaration.Name == "CuriousContraptions.Gpu.BrowserWorkshopClient.CancelPreparation");
        string[] failures = [.. ClassificationFailures(declared.Select(declaration => declaration.Name), Classified(declared))];
        Assert.True(failures.Length == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void ClassificationReportsAnUnclassifiedEnumOneInTwoRolesAndOneDeclaredNowhere()
    {
        // Control: every declared enum in exactly one role.
        Assert.Empty(ClassificationFailures(["A.X", "A.Y"], [("A.X", WireRole.Paired), ("A.Y", WireRole.NoRecord)]));
        Assert.Equal(["A.Y: no wire role"], ClassificationFailures(["A.X", "A.Y"], [("A.X", WireRole.Paired)]));
        Assert.Equal(["A.X: roles Paired and NoRecord"],
            ClassificationFailures(["A.X"], [("A.X", WireRole.Paired), ("A.X", WireRole.NoRecord)]));
        // A role kept for a set that no longer exists fails too.
        Assert.Equal(["A.X: classified but declared nowhere"], ClassificationFailures([], [("A.X", WireRole.TestOnlyCodec)]));
    }

    [Fact]
    public void DeclarationsNameEachEnumByNamespaceAndContainingTypeInEveryConditionalBranch()
    {
        var file = Parse("engine/X.cs", """
            namespace A.B;
            [MirroredToTypeScript] public enum Top { One }
            public sealed class Outer { private enum Inner { One } }
            #if PLAYTEST
            public enum Diagnostic { One }
            #endif
            """);
        var block = Parse("engine/Y.cs", "namespace C { namespace D { enum Deep { One } } }");
        (string, bool)[] expected = [("A.B.Diagnostic", false), ("A.B.Outer.Inner", false), ("A.B.Top", true), ("C.D.Deep", false)];
        Assert.Equal(expected, Declarations([file, block]).Select(declaration => (declaration.Name, declaration.Mirrored))
            .OrderBy(declaration => declaration.Name, StringComparer.Ordinal));
    }

    private sealed record SourceFile(string Path, SyntaxNode[] Roots);

    private sealed record EnumDeclaration(string Name, string Path, bool Mirrored);

    // Each source is parsed without and with the project's conditional symbols, so an enum in either branch is seen.
    private static readonly CSharpParseOptions[] ParseModes = [new(), new(preprocessorSymbols: ["PLAYTEST", "TWODOG_WEB_BOOT"])];

    private static SourceFile[] LoadProductionSources()
    {
        var root = RepositoryFiles.Root;
        return [.. ProductionSourceRoots.Directories
            .SelectMany(directory => Directory.EnumerateFiles(Path.Combine(root, directory), "*.cs", SearchOption.AllDirectories))
            .Select(path => Path.GetRelativePath(root, path)).Where(path => !ProductionSourceRoots.IsBuildOutput(path))
            .Order(StringComparer.Ordinal)
            .Select(path => Parse(path.Replace(Path.DirectorySeparatorChar, '/'), File.ReadAllText(Path.Combine(root, path))))];
    }

    private static SourceFile Parse(string path, string text) =>
        new(path, [.. ParseModes.Select(options => CSharpSyntaxTree.ParseText(text, options).GetRoot())]);

    private static EnumDeclaration[] Declarations(IEnumerable<SourceFile> sources) =>
        [.. sources.SelectMany(source => source.Roots.SelectMany(root => root.DescendantNodes().OfType<EnumDeclarationSyntax>())
            .Select(declaration => new EnumDeclaration(FullName(declaration), source.Path, Mirrored(declaration))))
            .Distinct()];

    private static string FullName(EnumDeclarationSyntax declaration)
    {
        var parts = new List<string> { declaration.Identifier.ValueText };
        foreach (var ancestor in declaration.Ancestors())
        {
            if (ancestor is BaseTypeDeclarationSyntax type) parts.Add(type.Identifier.ValueText);
            else if (ancestor is BaseNamespaceDeclarationSyntax space) parts.Add(space.Name.ToString());
        }
        parts.Reverse();
        return string.Join('.', parts);
    }

    private static bool Mirrored(EnumDeclarationSyntax declaration) =>
        declaration.AttributeLists.SelectMany(list => list.Attributes)
            .Any(attribute => attribute.Name.ToString().Split('.')[^1] is "MirroredToTypeScript" or "MirroredToTypeScriptAttribute");

    private static IEnumerable<(string Name, WireRole Role)> Classified(IEnumerable<EnumDeclaration> declared) =>
        Pairs.Select(pair => (pair.Domain.FullName!.Replace('+', '.'), WireRole.Paired))
            .Concat(declared.Where(declaration => declaration.Mirrored).Select(declaration => (declaration.Name, WireRole.MirroredToTypeScript)))
            .Concat(WorldAbiInternal.Select(name => (name, WireRole.WorldAbiInternal)))
            .Concat(TestOnlyCodec.Select(name => (name, WireRole.TestOnlyCodec)))
            .Concat(SimulationInProcess.Select(name => (name, WireRole.SimulationInProcess)))
            .Concat(InProcessInteger.Select(name => (name, WireRole.InProcessInteger)))
            .Concat(NoRecord.Select(name => (name, WireRole.NoRecord)));

    /// <summary>Each declared enum with no role or more than one, and each classified name that nothing declares.</summary>
    internal static IEnumerable<string> ClassificationFailures(IEnumerable<string> declared, IEnumerable<(string Name, WireRole Role)> classified)
    {
        var universe = declared.ToHashSet(StringComparer.Ordinal);
        var roles = classified.GroupBy(entry => entry.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(entry => entry.Role).Distinct().Order().ToArray(), StringComparer.Ordinal);
        foreach (var name in universe.Order(StringComparer.Ordinal))
        {
            if (!roles.TryGetValue(name, out var found)) yield return $"{name}: no wire role";
            else if (found.Length > 1) yield return $"{name}: roles {string.Join(" and ", found)}";
        }
        foreach (var name in roles.Keys.Where(name => !universe.Contains(name)).Order(StringComparer.Ordinal))
            yield return $"{name}: classified but declared nowhere";
    }
}
