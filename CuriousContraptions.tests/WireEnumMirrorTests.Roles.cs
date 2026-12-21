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
        /// <summary>Marked [MirroredToTypeScript]: TypeScript reads it through tools/EnumMirror, and no encoded record carries it.</summary>
        MirroredToTypeScript,
        /// <summary>The C# owner of a set the contract lets TypeScript declare itself (Boundaries: the TypeScript-only enums of run
        /// log E8). It crosses only the main thread's managed observation export, never an encoded record.</summary>
        TypeScriptOnlyExempt,
        /// <summary>Written to and read from the Simulation worker's world bytes only; those bytes never leave that worker.</summary>
        WorldAbiInternal,
        /// <summary>Carried only by the canonical body record, whose codec no production code calls.</summary>
        TestOnlyCodec,
        /// <summary>Carried by the compiled body record's <c>payload</c> field, which G3 deletes with the set (contract Deletes).</summary>
        DeletedByG3,
        /// <summary>No encoded or hand-laid record carries its value and TypeScript does not read it: in-process C#, including
        /// row indices.</summary>
        NoRecord,
    }

    private static readonly string[] TypeScriptOnlyExempt =
    [
        "CuriousContraptions.Gpu.WorkshopDiagnosticCategory",
        "CuriousContraptions.Gpu.WorkshopObservationQuery",
        "CuriousContraptions.Gpu.WorkshopObservationRefusal",
    ];

    private static readonly string[] WorldAbiInternal =
    [
        "CuriousContraptions.Gpu.CompliantSampleState",
        "CuriousContraptions.Gpu.OrientationSensorPhase",
        "CuriousContraptions.Gpu.PhysicsCandidateStatus",
        "CuriousContraptions.Gpu.PhysicsFailure",
        "CuriousContraptions.Gpu.PrismaticDriveKind",
        "CuriousContraptions.Gpu.RevoluteDriveKind",
    ];

    private static readonly string[] TestOnlyCodec =
    [
        "CuriousContraptions.Gpu.BodyCandidateStatus",
        "CuriousContraptions.Gpu.CellScale",
        "CuriousContraptions.Gpu.TimeScale",
    ];

    private const string DeletedByG3 = "CuriousContraptions.Abstractions.Mechanical.PayloadPolicy";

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
        "CuriousContraptions.Abstractions.Signal.SignalNodeKind",
        "CuriousContraptions.Abstractions.Signal.SignalTerminal",
        "CuriousContraptions.Abstractions.Signal.SignalTopologyRejection",
        "CuriousContraptions.Abstractions.SignalEventMagnitude",
        "CuriousContraptions.Abstractions.SocketGlyph",
        "CuriousContraptions.Abstractions.TargetSelectorKind",
        "CuriousContraptions.Abstractions.TubeEnd",
        "CuriousContraptions.Bundle.BundleErrorCode",
        "CuriousContraptions.Elements.Fan.FanElementDeclaration.SupplyMode",
        "CuriousContraptions.Gpu.ActivationFields",
        "CuriousContraptions.Gpu.ActivationInput",
        "CuriousContraptions.Gpu.ActivationNetwork.CounterPaths",
        "CuriousContraptions.Gpu.ActivationNetwork.EvaluationStage",
        "CuriousContraptions.Gpu.ActivationNetwork.InputMatch",
        "CuriousContraptions.Gpu.ActivationNetwork.OriginRefusal",
        "CuriousContraptions.Gpu.ActivationNetwork.WitnessStatus",
        "CuriousContraptions.Gpu.ActivationOccurrenceTiming",
        "CuriousContraptions.Gpu.ActivationProvenance",
        "CuriousContraptions.Gpu.ActivationSensor",
        "CuriousContraptions.Gpu.ActivationTransitionKind",
        "CuriousContraptions.Gpu.AnimationServiceTurn",
        "CuriousContraptions.Gpu.AssistanceValue",
        "CuriousContraptions.Gpu.AuthoredInventoryUse",
        "CuriousContraptions.Gpu.BoxQueryRefusal",
        "CuriousContraptions.Gpu.BrowserWorkshopClient.CancelPreparation",
        "CuriousContraptions.Gpu.ClockBookkeepingFlags",
        "CuriousContraptions.Gpu.ContactOwnerForm",
        "CuriousContraptions.Gpu.ContactWorkEffect",
        "CuriousContraptions.Gpu.ElementPortRejection",
        "CuriousContraptions.Gpu.EnergyExpressionKind",
        "CuriousContraptions.Gpu.GasInventoryPhase",
        "CuriousContraptions.Gpu.GoalField",
        "CuriousContraptions.Gpu.GpuDeviceOwnership",
        "CuriousContraptions.Gpu.HollowContactQuery.HollowFeature",
        "CuriousContraptions.Gpu.HollowContactSupport",
        "CuriousContraptions.Gpu.HollowSurface",
        "CuriousContraptions.Gpu.MaterialContainmentResult",
        "CuriousContraptions.Gpu.MaterialQueryResult",
        "CuriousContraptions.Gpu.PartAllowanceKind",
        "CuriousContraptions.Gpu.PassageSensorPhase",
        "CuriousContraptions.Gpu.PresentationBoundary",
        "CuriousContraptions.Gpu.PrismaticRowKind",
        "CuriousContraptions.Gpu.PuzzleAvailability",
        "CuriousContraptions.Gpu.ReadReceiptRejection",
        "CuriousContraptions.Gpu.RevoluteRowKind",
        "CuriousContraptions.Gpu.RopeWinding",
        "CuriousContraptions.Gpu.SimulationMemoryPhase",
        "CuriousContraptions.Gpu.StateLatchRequest",
        "CuriousContraptions.Gpu.SupplyTopologyRefusal",
        "CuriousContraptions.Gpu.TickAttempt",
        "CuriousContraptions.Gpu.WireFaultReason",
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
        "CuriousContraptions.PlacementRefusal",
        "CuriousContraptions.Presentation.AnimationBatch.AnimationKind",
        "CuriousContraptions.Presentation.AnimationClock",
        "CuriousContraptions.Presentation.AnimationEndpoint",
        "CuriousContraptions.Presentation.AnimationImpulseCurve",
        "CuriousContraptions.Presentation.AnimationImpulseOverlap",
        "CuriousContraptions.Presentation.AnimationImpulseState.OccurrencePhase",
        "CuriousContraptions.Presentation.AnimationPlayback",
        "CuriousContraptions.Presentation.AnimationRepeat",
        "CuriousContraptions.Presentation.AnimationStop",
        "CuriousContraptions.ResizeAxes",
        "CuriousContraptions.Simulation.ContactSupport",
        "CuriousContraptions.Simulation.CrossingKind",
        "CuriousContraptions.Simulation.HollowPartnerManifold",
        "CuriousContraptions.Simulation.QueryUser",
        "CuriousContraptions.Simulation.Rows.BoxSide",
        "CuriousContraptions.Simulation.Rows.BudgetSide",
        "CuriousContraptions.Simulation.Rows.ContactRowKind",
        "CuriousContraptions.Simulation.Rows.ExactRowKind",
        "CuriousContraptions.Simulation.Rows.ExactRowSolver.HardRow",
        "CuriousContraptions.Simulation.Rows.ExactRowSolver.Rhs",
        "CuriousContraptions.Simulation.Rows.ExactRowSolver.Step",
        "CuriousContraptions.Simulation.Rows.ExactSolveEnd",
        "CuriousContraptions.Simulation.Rows.JointSourceKind",
        "CuriousContraptions.Simulation.Rows.LedgerPayerKind",
        "CuriousContraptions.Simulation.Rows.LedgerRowKind",
        "CuriousContraptions.Simulation.Rows.RowBoundKind",
        "CuriousContraptions.Simulation.Rows.RowFamily",
        "CuriousContraptions.Simulation.Rows.RowMeasure",
        "CuriousContraptions.Simulation.Rows.RowPasses",
        "CuriousContraptions.Simulation.Rows.RowSoftness",
        "CuriousContraptions.Simulation.Rows.RowSourceStep",
        "CuriousContraptions.Simulation.Rows.RowSourceTable",
        "CuriousContraptions.Simulation.Rows.RowStatus",
        "CuriousContraptions.Simulation.Rows.SolverPass",
        "CuriousContraptions.Simulation.Rows.WakeCause",
        "CuriousContraptions.Simulation.SpatialTree",
        "CuriousContraptions.Simulation.WorkshopCollisionKernels.CylinderFeature",
        "CuriousContraptions.Simulation.WorkshopConstraintSolver.RollingSupport",
        "CuriousContraptions.TubeMouthEnd",
        "CuriousContraptions.WorkshopUiControl",
        "CuriousContraptions.WorkshopVisualBinding.ColourComponent",
        "CuriousContraptions.WorkshopVisualBinding.MaterialUse",
    ];

    // Production files outside the world ABI codecs and the Simulation project that still run only in the Simulation worker and read
    // its world rows: the activation network evaluates orientation sensor rows, and a numerical failure is raised as an exception there.
    private static readonly string[] WorldAbiConsumers = ["engine/gpu/ActivationNetwork.cs", "engine/gpu/PhysicsNumericalException.cs"];

    // The canonical body codec's own files: its static codec, the runtime codec interface and the Core adapter that exposes it.
    private static readonly string[] CanonicalBodyCodecFiles =
    [
        "engine/gpu/CanonicalBodyCodec.cs", "CuriousContraptions.Abstractions/RuntimeCodecs.cs",
        "CuriousContraptions.Core/CoreCanonicalBodyCodec.cs", "CuriousContraptions.Core/CoreRuntimeCodecs.cs",
    ];

    private static readonly string[] CanonicalBodyCodecTypes = ["CanonicalBodyCodec", "ICanonicalBodyCodec", "CoreCanonicalBodyCodec"];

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
    public void EachWorldAbiInternalSetStaysInTheSimulationWorker()
    {
        var sources = Sources.Value;
        var declared = Declarations(sources).ToDictionary(declaration => declaration.Name, declaration => declaration.Path, StringComparer.Ordinal);
        string[] missing = [.. WorldAbiInternal.Where(name => !declared.ContainsKey(name))];
        Assert.True(missing.Length == 0, "World ABI sets declared nowhere: " + string.Join(", ", missing));
        string[] leaks = [.. WorldAbiLeaks(sources, WorldAbiInternal.ToDictionary(name => name, name => declared[name], StringComparer.Ordinal))];
        Assert.True(leaks.Length == 0, string.Join(Environment.NewLine, leaks));
    }

    [Fact]
    public void TheCanonicalBodyCodecHasNoProductionCaller()
    {
        string[] callers = [.. CanonicalBodyCodecCallers(Sources.Value)];
        Assert.True(callers.Length == 0, string.Join(Environment.NewLine, callers));
    }

    [Fact]
    public void ClassificationReportsAnUnclassifiedEnumOneInTwoRolesAndOneDeclaredNowhere()
    {
        // Control: every declared enum in exactly one role.
        Assert.Empty(ClassificationFailures(["A.X", "A.Y"], [("A.X", WireRole.Paired), ("A.Y", WireRole.NoRecord)]));
        Assert.Equal(["A.Y: no wire role"], ClassificationFailures(["A.X", "A.Y"], [("A.X", WireRole.Paired)]));
        Assert.Equal(["A.X: roles Paired and NoRecord"],
            ClassificationFailures(["A.X"], [("A.X", WireRole.Paired), ("A.X", WireRole.NoRecord)]));
        // A role kept for a set that no longer exists (the DeletedByG3 entry after G3) fails too.
        Assert.Equal(["A.X: classified but declared nowhere"], ClassificationFailures([], [("A.X", WireRole.DeletedByG3)]));
    }

    [Theory]
    [InlineData("engine/gpu/WorkshopWireFlatBuffers.Chambers.cs", "class C { object M() => OrientationSensorPhase.Armed; }", true)]
    [InlineData("engine/gpu/BrowserWorkshopClient.cs", "class C { OrientationSensorPhase Phase; }", true)]
    [InlineData("engine/gpu/PhysicsGpuAbi.cs", "class C { object M() => OrientationSensorPhase.Armed; }", false)]
    [InlineData("CuriousContraptions.Simulation/WorkshopGpuDevice.cs", "class C { object M() => OrientationSensorPhase.Armed; }", false)]
    [InlineData("engine/gpu/WorkshopWireFlatBuffers.Chambers.cs", "class C { // OrientationSensorPhase\n string S = \"OrientationSensorPhase\"; }", false)]
    public void AWorldAbiInternalSetReferencedOutsideTheSimulationWorkerIsALeak(string path, string source, bool leaks)
    {
        string[] found = [.. WorldAbiLeaks([Parse(path, source)], new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["CuriousContraptions.Gpu.OrientationSensorPhase"] = "CuriousContraptions.Abstractions/OrientationSensorDeclarationValues.cs",
        })];
        string[] expected = leaks ? [$"CuriousContraptions.Gpu.OrientationSensorPhase referenced from {path}"] : [];
        Assert.Equal(expected, found);
    }

    [Theory]
    [InlineData("engine/gpu/X.cs", "class C { byte[] M(IRuntimeCodecs c, CanonicalBody b) => c.Bodies.Encode(b); }", true)]
    [InlineData("engine/gpu/X.cs", "class C { object M(byte[] d) => CanonicalBodyCodec.Decode(d); }", true)]
    [InlineData("engine/gpu/X.cs", "class C { byte[] M(CanonicalBody b) => b.Encode(); }", true)]
    [InlineData("engine/gpu/X.cs", "class C { object M() => CellScale.Metres; }", true)]
    [InlineData("CuriousContraptions.Core/CoreCanonicalBodyCodec.cs", "class C { object M(byte[] d) => CanonicalBodyCodec.Decode(d); }", false)]
    [InlineData("engine/gpu/X.cs", "class C { int M(Read r) => r.Bodies.Count; }", false)]
    public void ACallOfTheCanonicalBodyCodecOutsideItsOwnFilesIsAProductionCaller(string path, string source, bool caller)
    {
        Assert.Equal(caller, CanonicalBodyCodecCallers([Parse(path, source)]).Any());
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
        var root = twodog.Engine.ResolveProjectDir();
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
            .Concat(TypeScriptOnlyExempt.Select(name => (name, WireRole.TypeScriptOnlyExempt)))
            .Concat(WorldAbiInternal.Select(name => (name, WireRole.WorldAbiInternal)))
            .Concat(TestOnlyCodec.Select(name => (name, WireRole.TestOnlyCodec)))
            .Append((DeletedByG3, WireRole.DeletedByG3))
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

    /// <summary>Each reference to a world ABI set (keyed to its declaring file) outside its declaration, the world ABI codecs, the
    /// Simulation project and the named Simulation-worker consumers. Identifiers only: comments and strings are not references.</summary>
    private static IEnumerable<string> WorldAbiLeaks(IEnumerable<SourceFile> sources, IReadOnlyDictionary<string, string> sets)
    {
        foreach (var source in sources)
        {
            if (WorldAbiFile(source.Path)) continue;
            var names = Identifiers(source);
            foreach (var (name, declaringPath) in sets.OrderBy(set => set.Key, StringComparer.Ordinal))
                if (source.Path != declaringPath && names.Contains(name[(name.LastIndexOf('.') + 1)..]))
                    yield return $"{name} referenced from {source.Path}";
        }
    }

    private static bool WorldAbiFile(string path)
    {
        var file = Path.GetFileName(path);
        return file.StartsWith("PhysicsGpuAbi", StringComparison.Ordinal) || file.StartsWith("WorkshopPhysicsEngine", StringComparison.Ordinal) ||
            path.StartsWith("CuriousContraptions.Simulation/", StringComparison.Ordinal) || WorldAbiConsumers.Contains(path);
    }

    /// <summary>Each production source outside the codec's own files (and the sets' declaration) that names the codec, one of its
    /// sets, or calls it through <c>IRuntimeCodecs.Bodies</c> or its <c>Encode()</c> extension.</summary>
    private static IEnumerable<string> CanonicalBodyCodecCallers(IEnumerable<SourceFile> sources)
    {
        foreach (var source in sources)
        {
            if (CanonicalBodyCodecFiles.Contains(source.Path) || source.Path == "CuriousContraptions.Abstractions/CanonicalBodyValues.cs")
                continue;
            var names = Identifiers(source);
            var named = CanonicalBodyCodecTypes.Concat(TestOnlyCodec.Select(name => name[(name.LastIndexOf('.') + 1)..])).Where(names.Contains);
            var calls = source.Roots.SelectMany(root => root.DescendantNodes().OfType<InvocationExpressionSyntax>())
                .Where(call => call.Expression is MemberAccessExpressionSyntax access &&
                    ((access.Name.Identifier.ValueText is "Encode" or "Write" or "Decode" && access.Expression is MemberAccessExpressionSyntax
                        { Name.Identifier.ValueText: "Bodies" }) ||
                     (access.Name.Identifier.ValueText == "Encode" && call.ArgumentList.Arguments.Count == 0)))
                .Select(call => call.ToString());
            foreach (var reference in named.Concat(calls).Distinct(StringComparer.Ordinal))
                yield return $"{source.Path}: {reference}";
        }
    }

    private static HashSet<string> Identifiers(SourceFile source) =>
        source.Roots.SelectMany(root => root.DescendantNodes().OfType<IdentifierNameSyntax>())
            .Select(identifier => identifier.Identifier.ValueText).ToHashSet(StringComparer.Ordinal);
}
