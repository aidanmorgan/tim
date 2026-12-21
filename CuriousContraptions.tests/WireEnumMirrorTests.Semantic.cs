using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-CAPABILITY-INSTANCES D2 role verification by Roslyn's semantic model (B2a repair rounds 3 and 4, decided 22 Dec
/// 2026 by the coordinator under owner delegation: a library, not text patterns, and a closed rule with no reachability). Facts are
/// read from the replayed production compiles (<see cref="CSharpStaticGateTests.MatchingCompiles"/>: the real sources, references and
/// defines, the PLAYTEST compiles included); each rule is a pure function over those facts, so the controls run the same rule on
/// synthetic compiles.</summary>
public sealed partial class WireEnumMirrorTests
{
    private const string SimulationDirectory = "CuriousContraptions.Simulation/";
    private const string CanonicalBodyValuesFile = "CuriousContraptions.Abstractions/CanonicalBodyValues.cs";

    // The world ABI types: their members read and write the Simulation worker's world bytes, partials included.
    private static readonly string[] WorldTypes = ["CuriousContraptions.Gpu.PhysicsGpuAbi", "CuriousContraptions.Simulation.WorkshopPhysicsEngine"];

    private static readonly string[] CanonicalBodyCodecTypes =
    [
        "CuriousContraptions.Gpu.CanonicalBodyCodec", "CuriousContraptions.Gpu.ICanonicalBodyCodec", "CuriousContraptions.Runtime.CoreCanonicalBodyCodec",
    ];

    /// <summary>The only members that convert a MirroredToTypeScript or InProcessInteger set, or a WorldAbiInternal set outside the
    /// world ABI types and the Simulation project, to or from an integer: each with the set it converts and why.</summary>
    private static readonly (string Member, string Set)[] ListedConversions =
    [
        // Mirrored: the transport status the [JSImport] client returns as an integer, validated by ClosedSet.IsDefined.
        ("CuriousContraptions.Gpu.BrowserWorkshopClient.TransportState.get", "CuriousContraptions.Gpu.WorkshopTransportState"),
        // Mirrored: the query kind workshop-observation.ts passes to the observation port, refused as UnknownQuery when undefined.
        ("CuriousContraptions.Gpu.BrowserWorkshopObservation.Query(CuriousContraptions.Gpu.IPresentationServices, CuriousContraptions.Gpu.IWorkshopObservation, int)",
            "CuriousContraptions.Gpu.WorkshopObservationQuery"),
        // Mirrored: the committed-read admission the Animation worker's [JSExport] returns to worker.ts.
        ("CuriousContraptions.Animation.Worker.Program.CommittedRead(byte[])", "CuriousContraptions.Gpu.CommittedReadAdmission"),
        // Mirrored: the refusal set as the "refusal" property of the JavaScript object the observation port returns.
        ("CuriousContraptions.Gpu.BrowserWorkshopObservation.Result(CuriousContraptions.Gpu.WorkshopObservationRefusal)",
            "CuriousContraptions.Gpu.WorkshopObservationRefusal"),
        // Mirrored: the presentation diagnostic's "quality" property on the observation's JavaScript object.
        ("CuriousContraptions.Gpu.WorkshopObservationProjection.ProjectDiagnostic<T>(ref T, CuriousContraptions.Gpu.WorkshopPresentationDiagnostic)",
            "CuriousContraptions.Gpu.PresentationQuality"),
        // Mirrored: the clock sample diagnostic's "outcome" property on the observation's JavaScript object.
        ("CuriousContraptions.Gpu.WorkshopObservationProjection.ProjectDiagnostic<T>(ref T, CuriousContraptions.Gpu.WorkshopClockSampleDiagnostic)",
            "CuriousContraptions.Gpu.ClockProbeOutcome"),
        // Mirrored: the diagnostic's "category" property on the observation's JavaScript object.
        ("CuriousContraptions.Gpu.WorkshopObservationProjection.Diagnostic<T>(CuriousContraptions.Gpu.IPresentationServices, CuriousContraptions.Gpu.WorkshopDiagnostic, CuriousContraptions.Gpu.WorkshopAuthoredScene?)",
            "CuriousContraptions.Gpu.WorkshopDiagnosticCategory"),
        // World ABI: the prismatic row geometry fills a joint's rows in the world ABI's impulse-slot order.
        ("CuriousContraptions.Gpu.PrismaticRows.Prepare(CuriousContraptions.Gpu.ConstraintBodyFrame, CuriousContraptions.Gpu.ConstraintBodyFrame, CuriousContraptions.Gpu.ConstraintFrame, CuriousContraptions.Gpu.ConstraintFrame, float, float, System.Span<CuriousContraptions.Gpu.PrismaticRow>)",
            "CuriousContraptions.Gpu.PrismaticRowKind"),
        // World ABI: the revolute row geometry fills a joint's rows in the world ABI's impulse-slot order.
        ("CuriousContraptions.Gpu.RevoluteRows.Prepare(CuriousContraptions.Gpu.ConstraintBodyFrame, CuriousContraptions.Gpu.ConstraintBodyFrame, CuriousContraptions.Gpu.ConstraintFrame, CuriousContraptions.Gpu.ConstraintFrame, float, float, System.Span<CuriousContraptions.Gpu.RevoluteRow>)",
            "CuriousContraptions.Gpu.RevoluteRowKind"),
        // In process: the bundle error's displayed code, BUNDLE followed by the code's number.
        ("CuriousContraptions.Bundle.BundleError.Text.get", "CuriousContraptions.Bundle.BundleErrorCode"),
        // In process: the Fan's supply mode names the option index of its own declared "supply" choice parameter.
        ("CuriousContraptions.Elements.Fan.FanElementDeclaration.Select(CuriousContraptions.Elements.Fan.FanElementDeclaration.SupplyMode)",
            "CuriousContraptions.Elements.Fan.FanElementDeclaration.SupplyMode"),
        // In process: the hollow contact's feature key packs its feature kind above the detail bits.
        ("CuriousContraptions.Gpu.HollowContactQuery.Feature(CuriousContraptions.Gpu.HollowContactQuery.HollowFeature, int)",
            "CuriousContraptions.Gpu.HollowContactQuery.HollowFeature"),
        // In process: the sphere contact's surface is the detail of its contact feature key.
        ("CuriousContraptions.Gpu.HollowContactQuery.Sphere(CuriousContraptions.Gpu.HollowPartner, CuriousContraptions.Gpu.HollowSolid, float, ref CuriousContraptions.Gpu.HollowContactQuery.CandidateBuffer)",
            "CuriousContraptions.Gpu.HollowSurface"),
        // In process: the profile quad's nearest edge index names its surface.
        ("CuriousContraptions.Gpu.HollowSolid.Quad(System.Numerics.Vector2, out System.Numerics.Vector2, out System.Numerics.Vector2, out CuriousContraptions.Gpu.HollowSurface)",
            "CuriousContraptions.Gpu.HollowSurface"),
        // In process: the winding's value is the tangent's sign, -1 or +1.
        ("CuriousContraptions.Gpu.RopeGeometry.TangentAngles(System.Numerics.Vector2, System.Numerics.Vector2, CuriousContraptions.Gpu.RopeWinding, float)",
            "CuriousContraptions.Gpu.RopeWinding"),
        // In process: the animation kind indexes its rule table, checked against the rule's own kind.
        ("CuriousContraptions.Presentation.AnimationBatch.Rule(CuriousContraptions.Presentation.AnimationBatch.AnimationKind)",
            "CuriousContraptions.Presentation.AnimationBatch.AnimationKind"),
        // In process: the repeat mode indexes its rule table, checked against the rule's own mode.
        ("CuriousContraptions.Presentation.AnimationRepeatRule.Find(CuriousContraptions.Presentation.AnimationRepeat)", "CuriousContraptions.Presentation.AnimationRepeat"),
        // In process: the gizmo's axis index selects the resize axis flag bit.
        ("CuriousContraptions.RotationGizmo.AxisEnabled(int)", "CuriousContraptions.ResizeAxes"),
        // In process: the colour component indexes Godot's Color channels.
        ("CuriousContraptions.WorkshopVisualBinding.ApplyColour(Godot.Node3D, CuriousContraptions.WorkshopVisualBinding.ColourComponent, CuriousContraptions.WorkshopVisualBinding.MaterialUse, float)",
            "CuriousContraptions.WorkshopVisualBinding.ColourComponent"),
    ];

    // A property, not a field: its parts are fields of the other partial file, whose initialisation order against this one is unspecified.
    private static HashSet<string> Watched => new(WorldAbiInternal.Concat(TestOnlyCodec).Concat(CanonicalBodyCodecTypes), StringComparer.Ordinal);

    private static readonly Lazy<SemanticFacts> ProductionFacts = new(() =>
    {
        var root = twodog.Engine.ResolveProjectDir();
        var facts = new SemanticFacts();
        foreach (var compile in CSharpStaticGateTests.MatchingCompiles())
            Collect(facts, compile.Compilation, tree => ProductionPath(root, tree.FilePath), Watched);
        return facts;
    });

    /// <summary>Where a fact was found: its file and line, the member whose body holds it, and whether that member belongs to a
    /// world ABI type.</summary>
    internal readonly record struct Site(string Path, int Line, string Member, bool InWorldType);

    /// <summary>What production source binds; a file compiled by several compiles is the union.</summary>
    internal sealed class SemanticFacts
    {
        /// <summary>Every production path some compile bound.</summary>
        public HashSet<string> Files { get; } = new(StringComparer.Ordinal);
        /// <summary>Each conversion between a concrete production enum and an integer or a generated wire enum.</summary>
        public HashSet<(Site Site, string Enum)> Crossings { get; } = [];
        /// <summary>Each method type parameter that its own body converts to or from an integer.</summary>
        public HashSet<(string Method, int Ordinal)> ConvertingParameters { get; } = [];
        /// <summary>Each generic method passing its own type parameter on as another generic method's type argument.</summary>
        public HashSet<(Site Site, string From, int FromOrdinal, string To, int ToOrdinal)> Forwards { get; } = [];
        /// <summary>Each concrete enum given as a generic method's type argument.</summary>
        public HashSet<(Site Site, string Method, int Ordinal, string Enum)> TypeArguments { get; } = [];
        /// <summary>Each watched type bound, or whose member is called.</summary>
        public HashSet<(Site Site, string Type)> Bound { get; } = [];
        /// <summary>Each call of a world ABI type's Read… member.</summary>
        public HashSet<(Site Site, string Member)> WorldReads { get; } = [];
    }

    [Fact]
    public void EveryEnumConversionIsOfASetWhoseRoleLetsItConvertThere()
    {
        var facts = CompiledProductionFacts();
        var conversions = Conversions(facts).ToArray();
        // Setup preconditions: the finite-work decode through ObservationEnum<T> and the chamber's integer-to-phase switch are seen,
        // and a generic helper that only tests membership (ClosedSet.IsDefined) is not a conversion.
        Assert.Contains(conversions, conversion => conversion is
            { Site.Path: "engine/gpu/WorkshopWireFlatBuffers.Chambers.cs", Enum: "CuriousContraptions.Gpu.FiniteWorkRequestResult" });
        Assert.Contains(conversions, conversion => conversion is
            { Site.Path: "CuriousContraptions.Simulation/WorkshopPhysicsEngine.Chambers.cs", Site.Line: 70, Enum: "CuriousContraptions.Gpu.ChamberPhase" });
        Assert.DoesNotContain(facts.ConvertingParameters, parameter => parameter.Method.StartsWith("CuriousContraptions.Abstractions.ClosedSet.", StringComparison.Ordinal));
        // Each listed member still converts its set, and the set's role is one that needs a listing, so no allowance outlives its site.
        var roles = Roles();
        string[] stale = [.. ListedConversions.Where(listed => !conversions.Any(conversion => (conversion.Site.Member, conversion.Enum) == listed) ||
            roles.GetValueOrDefault(listed.Set, WireRole.NoRecord) is not (WireRole.MirroredToTypeScript or WireRole.InProcessInteger or WireRole.WorldAbiInternal))
            .Select(listed => $"{listed.Member} {listed.Set}")];
        Assert.True(stale.Length == 0, "Listed conversions that do not occur or need no listing: " + string.Join(", ", stale));
        var declared = Declarations(Sources.Value).Select(declaration => declaration.Name).ToHashSet(StringComparer.Ordinal);
        string[] failures = [.. ConversionFailures(facts, roles, declared, ListedConversions).Select(failure =>
            $"{failure.Site.Path}:{failure.Site.Line} in {failure.Site.Member}: converts {failure.Enum} " +
            $"({(roles.TryGetValue(failure.Enum, out var role) ? role.ToString() : "no role")}) to or from an integer")
            .Concat(ForwardingFailures(facts))];
        Assert.True(failures.Length == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void EachWorldAbiInternalSetStaysInTheSimulationWorker()
    {
        var facts = CompiledProductionFacts();
        var declared = Declarations(Sources.Value).ToDictionary(declaration => declaration.Name, declaration => declaration.Path, StringComparer.Ordinal);
        string[] missing = [.. WorldAbiInternal.Where(name => !declared.ContainsKey(name))];
        Assert.True(missing.Length == 0, "World ABI sets declared nowhere: " + string.Join(", ", missing));
        // Setup precondition: the walk sees the Simulation worker's own world reads.
        Assert.Contains(facts.WorldReads, read => read.Site.Path.StartsWith(SimulationDirectory, StringComparison.Ordinal));
        string[] leaks = [.. WorldAbiLeaks(facts, WorldAbiInternal.ToDictionary(name => name, name => declared[name], StringComparer.Ordinal))
            .Select(leak => $"{leak.Site.Path}:{leak.Site.Line} in {leak.Site.Member}: {leak.What}")];
        Assert.True(leaks.Length == 0, string.Join(Environment.NewLine, leaks));
    }

    [Fact]
    public void TheCanonicalBodyCodecHasNoProductionCaller()
    {
        var facts = CompiledProductionFacts();
        // Setup precondition: the walk sees the codec's own adapter bind its interface.
        Assert.Contains(facts.Bound, bound => bound is
            { Site.Path: "CuriousContraptions.Core/CoreCanonicalBodyCodec.cs", Type: "CuriousContraptions.Gpu.ICanonicalBodyCodec" });
        string[] callers = [.. CanonicalBodyCodecCallers(facts)];
        Assert.True(callers.Length == 0, string.Join(Environment.NewLine, callers));
    }

    [Theory]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(uint v) => (GasInventoryPhase)v; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(uint v) => (FiniteWorkRequestResult)v; }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(uint v) => Helpers.ObservationEnum<GasInventoryPhase>(v); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(uint v) => Helpers.ObservationEnum<FiniteWorkRequestResult>(v); }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M() => (GasInventoryPhase)Helpers.Raw(); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(uint v) { var raw = v; var phase = (GasInventoryPhase)raw; return phase; } }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(uint v) => (GasInventoryPhase)(object)v; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { uint? M(GasInventoryPhase? p) => (uint?)p; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { int M(GasInventoryPhase p) => System.Convert.ToInt32(p); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(GasInventoryPhase p) => (Wire.WireRootIdentifier)p; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { GasInventoryPhase M() => 0; }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { GasInventoryPhase M(int n) => n switch { 0 => GasInventoryPhase.Charged, _ => GasInventoryPhase.Empty }; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { int M(GasInventoryPhase p) => p switch { GasInventoryPhase.Charged => 0, _ => 1 }; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { GasInventoryPhase M(System.ReadOnlySpan<byte> d) => System.Runtime.InteropServices.MemoryMarshal.Read<GasInventoryPhase>(d); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { GasInventoryPhase M(ref byte b) => System.Runtime.CompilerServices.Unsafe.ReadUnaligned<GasInventoryPhase>(ref b); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { System.Array M() => System.Enum.GetValuesAsUnderlyingType<GasInventoryPhase>(); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/PhysicsPresentationRead.cs", "class Probe { uint M(OrientationSensorPhase p) => (uint)p; }", "OrientationSensorPhase")]
    [InlineData("engine/gpu/PhysicsPresentationRead.cs", "static partial class PhysicsGpuAbi { static uint M(OrientationSensorPhase p) => (uint)p; }", null)]
    [InlineData("CuriousContraptions.Simulation/Probe.cs", "class Probe { uint M(OrientationSensorPhase p) => (uint)p; }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { int Listed(WorkshopTransportState s) => (int)s; }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { int Listed(WorkshopTransportState s) => (int)s; int Other(WorkshopTransportState s) => (int)s; }", "WorkshopTransportState")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { SensorAxes Bit(int axis) => (SensorAxes)(1 << axis); }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { SensorAxes Other(int axis) => (SensorAxes)(1 << axis); }", "SensorAxes")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { int Bit(int axis) => (int)(WorkshopTransportState)axis; }", "WorkshopTransportState")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { uint Rows(OrientationSensorPhase p) => (uint)p; }", null)]
    [InlineData("engine/gpu/Plain.cs", "enum PassBits { A = 1 << (int)GasInventoryPhase.Empty }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { int M(System.DayOfWeek d) => (int)d; }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { int M(Unclassified u) => (int)u; }", "Unclassified")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { [System.Runtime.InteropServices.JavaScript.JSImport(\"status\")] static int Status() => 0; " +
        "void Write(System.Span<byte> d, WorkshopTransportState s) => System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(d, (int)s); }", "WorkshopTransportState")]
    [InlineData("CuriousContraptions.Simulation/Probe.cs", "class Probe { int M(ContactRowKind k) => (int)k; }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { int M(ContactRowKind k) => (int)k; }", "ContactRowKind")]
    public void AnEnumConvertsOnlyWhereItsRoleLetsIt(string path, string source, string? refused)
    {
        // Every row also compiles the prelude's [Flags] SensorAxes, whose own member initialiser XZ = X | Z converts nothing.
        var facts = SyntheticFacts((path, source));
        (string, string)[] expected = refused is null ? [] : [(path, "CuriousContraptions.Gpu." + refused)];
        Assert.Equal(expected, ConversionFailures(facts, SyntheticRoles, SyntheticDeclared, SyntheticListed)
            .Select(failure => (failure.Site.Path, failure.Enum)));
        Assert.Empty(ForwardingFailures(facts));
    }

    [Fact]
    public void ANoRecordCastInANonGenericHelperFailsAtTheHelperWhoeverCallsIt()
    {
        var facts = SyntheticFacts(("engine/gpu/Phases.cs", "static class Phases { public static GasInventoryPhase Of(uint v) => (GasInventoryPhase)v; }"),
            ("engine/gpu/Caller.cs", "class Probe { object M(uint v) => Phases.Of(v); }"));
        Assert.Equal([("engine/gpu/Phases.cs", "CuriousContraptions.Gpu.GasInventoryPhase")],
            ConversionFailures(facts, SyntheticRoles, SyntheticDeclared, []).Select(failure => (failure.Site.Path, failure.Enum)));
    }

    [Fact]
    public void AGenericMethodPassingItsEnumParameterToAConvertingHelperFails()
    {
        // Each generic helper is judged by its own body, so one that only forwards its type parameter to a converting helper is refused.
        var forwarding = SyntheticFacts(("engine/gpu/Plain.cs",
            "class Probe { static T Pass<T>(uint v) where T : struct, System.Enum => Helpers.ObservationEnum<T>(v); }"));
        Assert.Single(ForwardingFailures(forwarding));
        // Control: forwarding to a membership test converts nothing.
        var membership = SyntheticFacts(("engine/gpu/Plain.cs",
            "class Probe { static bool Pass<T>(T v) where T : struct, System.Enum => Helpers.Known(v); }"));
        Assert.Empty(ForwardingFailures(membership));
    }

    [Theory]
    [InlineData("engine/gpu/Reader.cs", "class Probe { object M(System.ReadOnlySpan<byte> d) { var r = PhysicsGpuAbi.ReadOrientationSensor(d, 0); return r.Phase; } }",
        "binds CuriousContraptions.Gpu.OrientationSensorPhase|calls CuriousContraptions.Gpu.PhysicsGpuAbi.ReadOrientationSensor")]
    [InlineData("engine/gpu/PhysicsGpuAbi.Reader.cs", "class Probe { object M(System.ReadOnlySpan<byte> d) { var r = PhysicsGpuAbi.ReadOrientationSensor(d, 0); return r.Phase; } }",
        "binds CuriousContraptions.Gpu.OrientationSensorPhase|calls CuriousContraptions.Gpu.PhysicsGpuAbi.ReadOrientationSensor")]
    [InlineData("engine/gpu/Reader.cs", "class Probe { object M() => OrientationSensorPhase.Armed; }", "binds CuriousContraptions.Gpu.OrientationSensorPhase")]
    [InlineData("engine/gpu/Reader.cs", "static partial class PhysicsGpuAbi { static object M(System.ReadOnlySpan<byte> d) { var r = ReadOrientationSensor(d, 0); return r.Phase; } }", "")]
    [InlineData("engine/gpu/Reader.cs", "static partial class PhysicsGpuAbi { public readonly record struct Copy(OrientationSensorPhase Phase); }", "")]
    [InlineData("engine/gpu/Reader.cs", "class Probe { public readonly record struct Copy(OrientationSensorPhase Phase); }",
        "binds CuriousContraptions.Gpu.OrientationSensorPhase")]
    [InlineData("CuriousContraptions.Simulation/Reader.cs", "class Probe { object M(System.ReadOnlySpan<byte> d) { var r = PhysicsGpuAbi.ReadOrientationSensor(d, 0); return r.Phase; } }", "")]
    [InlineData("engine/gpu/ActivationNetwork.cs", "class Probe { object M() => OrientationSensorPhase.Armed; }", "")]
    [InlineData("engine/gpu/Reader.cs", "class Probe { // OrientationSensorPhase PhysicsGpuAbi.ReadOrientationSensor\n string S = \"OrientationSensorPhase\"; }", "")]
    public void AWorldAbiInternalSetOrWorldReadOutsideTheSimulationWorkerIsALeak(string path, string source, string expected)
    {
        var leaks = WorldAbiLeaks(SyntheticFacts((path, source)), new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["CuriousContraptions.Gpu.OrientationSensorPhase"] = "CuriousContraptions.Abstractions/Sets.cs",
        }).ToArray();
        Assert.All(leaks, leak => Assert.Equal(path, leak.Site.Path));
        Assert.Equal(expected.Split('|', StringSplitOptions.RemoveEmptyEntries), leaks.Select(leak => leak.What).Distinct().Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("engine/gpu/X.cs", "class Probe { byte[] M(IRuntimeCodecs c, CanonicalBody b) => c.Bodies.Encode(b); }", true)]
    [InlineData("engine/gpu/X.cs", "class Probe { object M(IRuntimeCodecs c) { var codec = c.Bodies; return codec; } }", true)]
    [InlineData("engine/gpu/X.cs", "class Probe { object M(byte[] d) => CanonicalBodyCodec.Decode(d); }", true)]
    [InlineData("engine/gpu/X.cs", "class Probe { byte[] M(CanonicalBody b) => b.Encode(); }", true)]
    [InlineData("engine/gpu/X.cs", "class Probe { object M() => CellScale.Metres; }", true)]
    [InlineData("CuriousContraptions.Core/CoreCanonicalBodyCodec.cs", "class Probe { object M(byte[] d) => CanonicalBodyCodec.Decode(d); }", false)]
    [InlineData("engine/gpu/X.cs", "class Probe { int M(int[] r) => r.Length; } // CanonicalBodyCodec.Decode", false)]
    public void ACallOfTheCanonicalBodyCodecOutsideItsOwnFilesIsAProductionCaller(string path, string source, bool caller)
    {
        string[] callers = [.. CanonicalBodyCodecCallers(SyntheticFacts((path, source)))];
        Assert.Equal(caller ? [path] : [], callers.Select(found => found[..found.IndexOf(':', StringComparison.Ordinal)]).Distinct());
    }

    private static SemanticFacts CompiledProductionFacts()
    {
        var facts = ProductionFacts.Value;
        // Every production C# file is bound by at least one replayed compile, so no file escapes the walk.
        string[] unbound = [.. Sources.Value.Select(source => source.Path).Where(path => !facts.Files.Contains(path))];
        Assert.True(unbound.Length == 0, "Production C# no replayed compile binds: " + string.Join(", ", unbound));
        return facts;
    }

    private static Dictionary<string, WireRole> Roles() =>
        Classified(Declarations(Sources.Value)).GroupBy(entry => entry.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Role, StringComparer.Ordinal);

    private static string? ProductionPath(string root, string file)
    {
        var path = Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/');
        return ProductionSourceRoots.Directories.Any(directory => path.StartsWith(directory + "/", StringComparison.Ordinal)) &&
            !ProductionSourceRoots.IsBuildOutput(path) ? path : null;
    }

    /// <summary>Every enum-integer conversion in production: a conversion of a concrete enum, and each concrete enum given as the
    /// type argument of a generic method whose own body converts that type parameter.</summary>
    internal static IEnumerable<(Site Site, string Enum)> Conversions(SemanticFacts facts) =>
        facts.Crossings.Concat(facts.TypeArguments.Where(argument => facts.ConvertingParameters.Contains((argument.Method, argument.Ordinal)))
                .Select(argument => (argument.Site, argument.Enum)))
            .Distinct().OrderBy(conversion => conversion.Site.Path, StringComparer.Ordinal).ThenBy(conversion => conversion.Site.Line)
            .ThenBy(conversion => conversion.Enum, StringComparer.Ordinal);

    /// <summary>Each conversion of a production-declared set that its role does not allow there. Paired, DeletedByG3 and TestOnlyCodec
    /// sets convert anywhere; a WorldAbiInternal set in a world ABI type's member, the Simulation project or a listed member; a
    /// SimulationInProcess set only in the Simulation project; a MirroredToTypeScript or InProcessInteger set only at a listed member;
    /// a NoRecord or unclassified set nowhere. A library's set (System, Godot) is not production's to classify.</summary>
    internal static IEnumerable<(Site Site, string Enum)> ConversionFailures(SemanticFacts facts, IReadOnlyDictionary<string, WireRole> roles,
        IReadOnlySet<string> declared, IReadOnlyCollection<(string Member, string Set)> listed) =>
        Conversions(facts).Where(conversion => declared.Contains(conversion.Enum) && !(roles.TryGetValue(conversion.Enum, out var role) && role switch
        {
            WireRole.Paired or WireRole.DeletedByG3 or WireRole.TestOnlyCodec => true,
            WireRole.WorldAbiInternal => conversion.Site.InWorldType || InSimulation(conversion.Site) || listed.Contains((conversion.Site.Member, conversion.Enum)),
            WireRole.SimulationInProcess => InSimulation(conversion.Site),
            WireRole.MirroredToTypeScript or WireRole.InProcessInteger => listed.Contains((conversion.Site.Member, conversion.Enum)),
            _ => false,
        }));

    /// <summary>Each generic method that passes its own type parameter to a converting helper: a helper is judged by its own body, so
    /// a forwarding one is refused rather than followed.</summary>
    internal static IEnumerable<string> ForwardingFailures(SemanticFacts facts) =>
        facts.Forwards.Where(forward => facts.ConvertingParameters.Contains((forward.To, forward.ToOrdinal)))
            .Select(forward => $"{forward.Site.Path}:{forward.Site.Line}: {forward.From} passes its type parameter to the converting {forward.To}")
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);

    /// <summary>Each binding of a world ABI set (outside its declaring file) and each call of a world ABI type's Read… member, outside
    /// a world ABI type's members, the Simulation project and the named Simulation-worker consumers.</summary>
    internal static IEnumerable<(Site Site, string What)> WorldAbiLeaks(SemanticFacts facts, IReadOnlyDictionary<string, string> sets) =>
        facts.Bound.Where(bound => sets.TryGetValue(bound.Type, out var declaring) && bound.Site.Path != declaring && !InWorld(bound.Site))
            .Select(bound => (bound.Site, What: "binds " + bound.Type))
            .Concat(facts.WorldReads.Where(read => !InWorld(read.Site)).Select(read => (read.Site, What: "calls " + read.Member)))
            .Distinct().OrderBy(leak => leak.Site.Path, StringComparer.Ordinal).ThenBy(leak => leak.Site.Line).ThenBy(leak => leak.What, StringComparer.Ordinal);

    private static bool InSimulation(Site site) => site.Path.StartsWith(SimulationDirectory, StringComparison.Ordinal);

    private static bool InWorld(Site site) => site.InWorldType || InSimulation(site) || WorldAbiConsumers.Contains(site.Path);

    /// <summary>Each binding of the canonical body codec, its interface, its adapter or one of its sets, or call of one of their
    /// members, outside the codec's own files and the sets' declaration.</summary>
    internal static IEnumerable<string> CanonicalBodyCodecCallers(SemanticFacts facts) =>
        facts.Bound.Where(bound => (CanonicalBodyCodecTypes.Contains(bound.Type) || TestOnlyCodec.Contains(bound.Type)) &&
                !CanonicalBodyCodecFiles.Contains(bound.Site.Path) && bound.Site.Path != CanonicalBodyValuesFile)
            .Select(bound => $"{bound.Site.Path}:{bound.Site.Line}: {bound.Type}").Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);

    /// <summary>Reads one compile's facts for every tree <paramref name="pathOf"/> names.</summary>
    internal static void Collect(SemanticFacts facts, Compilation compilation, Func<SyntaxTree, string?> pathOf, IReadOnlySet<string> watched)
    {
        foreach (var tree in compilation.SyntaxTrees)
        {
            if (pathOf(tree) is not { } path) continue;
            facts.Files.Add(path);
            var model = compilation.GetSemanticModel(tree);
            var inspected = new HashSet<IOperation>();
            foreach (var node in tree.GetRoot().DescendantNodes())
            {
                foreach (var name in WireSchemaGuards.BoundTypes(model, node).Select(type => type.OriginalDefinition.ToDisplayString()).Where(watched.Contains))
                    facts.Bound.Add((SiteOf(model, path, node), name));
                if (node is ForEachStatementSyntax loop && model.GetForEachStatementInfo(loop) is { ElementConversion.IsExplicit: true } loopInfo &&
                    model.GetDeclaredSymbol(loop) is { } local)
                    Crossing(facts, model, path, node, loopInfo.ElementType, local.Type);
                if (node is not ExpressionSyntax || model.GetOperation(node) is not { } operation) continue;
                // An implicit conversion has its operand's syntax, so it is reached as that operand's parent.
                foreach (var candidate in new[] { operation, operation.Parent })
                    if (candidate is not null && inspected.Add(candidate)) Inspect(facts, model, path, candidate, watched);
            }
        }
    }

    private static void Inspect(SemanticFacts facts, SemanticModel model, string path, IOperation operation, IReadOnlySet<string> watched)
    {
        var node = operation.Syntax;
        switch (operation)
        {
            // The literal 0's implicit enumeration conversion selects the default member, not a numbered one.
            case IConversionOperation conversion when !conversion.Conversion.IsIdentity &&
                !(conversion.GetConversion() is { IsImplicit: true, IsEnumeration: true }):
                Crossing(facts, model, path, node, conversion.Operand.Type, conversion.Type);
                Crossing(facts, model, path, node, Innermost(conversion.Operand).Type, conversion.Type);
                break;
            // A switch expression mapping integers to enum members, or enum members to integers.
            case ISwitchExpressionOperation mapping:
                Crossing(facts, model, path, node, mapping.Value.Type, mapping.Type);
                break;
            case IInvocationOperation invocation:
                var target = invocation.TargetMethod.ReducedFrom ?? invocation.TargetMethod;
                var owner = target.ContainingType.OriginalDefinition.ToDisplayString();
                if (watched.Contains(owner)) facts.Bound.Add((SiteOf(model, path, node), owner));
                if (WorldTypes.Contains(owner) && target.Name.StartsWith("Read", StringComparison.Ordinal))
                    facts.WorldReads.Add((SiteOf(model, path, node), $"{owner}.{target.Name}"));
                NumericApi(facts, model, path, node, invocation, invocation.TargetMethod, owner);
                for (var ordinal = 0; ordinal < invocation.TargetMethod.TypeArguments.Length; ordinal++)
                    switch (invocation.TargetMethod.TypeArguments[ordinal])
                    {
                        case ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Method, DeclaringMethod: { } declaring } parameter:
                            facts.Forwards.Add((SiteOf(model, path, node), Key(declaring), parameter.Ordinal, Key(target), ordinal));
                            break;
                        case { TypeKind: TypeKind.Enum } argument:
                            facts.TypeArguments.Add((SiteOf(model, path, node), Key(target), ordinal, argument.OriginalDefinition.ToDisplayString()));
                            break;
                    }
                break;
        }
    }

    // The library calls that turn an enum into a number or back: Enum.ToObject(typeof(T), n), Enum.GetValuesAsUnderlyingType,
    // Convert.To<integer>(value), and the MemoryMarshal and Unsafe reinterpretations, whenever a type argument is an enum.
    private static void NumericApi(SemanticFacts facts, SemanticModel model, string path, SyntaxNode node, IInvocationOperation invocation,
        IMethodSymbol target, string owner)
    {
        switch (owner)
        {
            case "System.Enum" when target.Name is "ToObject" or "GetValuesAsUnderlyingType":
                if (invocation.Arguments.Length > 0 && invocation.Arguments[0].Value is ITypeOfOperation typeOf)
                    Subject(facts, model, path, node, typeOf.TypeOperand);
                foreach (var argument in target.TypeArguments.Where(EnumLike)) Subject(facts, model, path, node, argument);
                break;
            case "System.Convert" when IsIntegral(target.ReturnType) && invocation.Arguments.Length > 0 &&
                Innermost(invocation.Arguments[0].Value).Type is { } source && EnumLike(Unwrap(source)):
                Subject(facts, model, path, node, Unwrap(source));
                break;
            case "System.Runtime.InteropServices.MemoryMarshal" when target.Name is "Read" or "Write" or "Cast" or "AsRef":
            case "System.Runtime.CompilerServices.Unsafe" when target.Name is "ReadUnaligned" or "WriteUnaligned" or "As" or "BitCast":
                foreach (var argument in target.TypeArguments.Select(Unwrap).Where(EnumLike)) Subject(facts, model, path, node, argument);
                break;
        }
    }

    // A conversion between an enum (or an enum-constrained method type parameter) that is not a generated wire enum, and an integer or
    // a generated wire enum.
    private static void Crossing(SemanticFacts facts, SemanticModel model, string path, SyntaxNode node, ITypeSymbol? from, ITypeSymbol? to)
    {
        if (from is null || to is null) return;
        var (a, b) = (Unwrap(from), Unwrap(to));
        if (EnumLike(a) && !IsWireType(a) && (IsIntegral(b) || IsWireEnum(b))) Subject(facts, model, path, node, a);
        else if (EnumLike(b) && !IsWireType(b) && (IsIntegral(a) || IsWireEnum(a))) Subject(facts, model, path, node, b);
    }

    // A concrete enum is a conversion at this site; a method type parameter makes its method a converting helper for that ordinal.
    // A type-level type parameter is not followed: the one production generic type that converts its key, DenseRoutes, indexes an array.
    private static void Subject(SemanticFacts facts, SemanticModel model, string path, SyntaxNode node, ITypeSymbol type)
    {
        // An enum member's initialiser defines that enum's own values (XZ = X | Z), so it converts nothing.
        if (node.FirstAncestorOrSelf<EnumMemberDeclarationSyntax>() is { } member &&
            SymbolEqualityComparer.Default.Equals(model.GetDeclaredSymbol(member)?.ContainingType, type.OriginalDefinition)) return;
        if (type is ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Method, DeclaringMethod: { } method } parameter)
            facts.ConvertingParameters.Add((Key(method), parameter.Ordinal));
        else if (type.TypeKind == TypeKind.Enum) facts.Crossings.Add((SiteOf(model, path, node), type.OriginalDefinition.ToDisplayString()));
    }

    private static Site SiteOf(SemanticModel model, string path, SyntaxNode node)
    {
        // Any enclosing type declaration, so a nested type of a world ABI type is one of its members.
        var inWorldType = node.AncestorsAndSelf().OfType<BaseTypeDeclarationSyntax>().Any(declaration =>
            model.GetDeclaredSymbol(declaration) is { } type && WorldTypes.Contains(type.OriginalDefinition.ToDisplayString()));
        return new(path, node.GetLocation().GetLineSpan().StartLinePosition.Line + 1, EnclosingMember(model, node) is { } member ? Key(member) : "", inWorldType);
    }

    // The member-level method whose body holds the node; a local function or lambda belongs to its enclosing member's body.
    private static IMethodSymbol? EnclosingMember(SemanticModel model, SyntaxNode node)
    {
        foreach (var ancestor in node.AncestorsAndSelf())
            switch (ancestor)
            {
                case BaseMethodDeclarationSyntax or AccessorDeclarationSyntax:
                    return model.GetDeclaredSymbol(ancestor) as IMethodSymbol;
                case ArrowExpressionClauseSyntax { Parent: BasePropertyDeclarationSyntax property }:
                    return (model.GetDeclaredSymbol(property) as IPropertySymbol)?.GetMethod;
            }
        return null;
    }

    private static string Key(IMethodSymbol method) => (method.ReducedFrom ?? method).OriginalDefinition.ToDisplayString();

    private static IOperation Innermost(IOperation operation)
    {
        while (operation is IConversionOperation conversion) operation = conversion.Operand;
        return operation;
    }

    private static ITypeSymbol Unwrap(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable ? nullable.TypeArguments[0] : type;

    private static bool EnumLike(ITypeSymbol type) => type.TypeKind == TypeKind.Enum ||
        (type is ITypeParameterSymbol parameter && parameter.ConstraintTypes.Any(constraint => constraint.SpecialType == SpecialType.System_Enum));

    private static bool IsIntegral(ITypeSymbol type) => type.SpecialType is SpecialType.System_SByte or SpecialType.System_Byte or
        SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Int32 or SpecialType.System_UInt32 or
        SpecialType.System_Int64 or SpecialType.System_UInt64 or SpecialType.System_Char or SpecialType.System_IntPtr or
        SpecialType.System_UIntPtr || type.ToDisplayString() is "System.Int128" or "System.UInt128";

    private static bool IsWireType(ITypeSymbol type) => type.ContainingNamespace?.ToDisplayString() == "CuriousContraptions.Wire";

    private static bool IsWireEnum(ITypeSymbol type) => type.TypeKind == TypeKind.Enum && IsWireType(type);

    // Synthetic compiles for the controls: the probe files plus stand-ins at the real paths of the sets, helpers and codecs they use,
    // against the real generated wire assembly. The stand-ins themselves convert no concrete set.
    private static readonly (string Path, string Text)[] SyntheticPrelude =
    [
        ("CuriousContraptions.Abstractions/Sets.cs", "namespace CuriousContraptions.Gpu; public enum GasInventoryPhase : uint { Charged, Empty } " +
            "public enum FiniteWorkRequestResult : byte { Accepted, Refused } public enum OrientationSensorPhase : uint { Armed, Fired } " +
            "public enum WorkshopTransportState { Ready, Backpressure } public enum ContactRowKind { Trigger, Work } " +
            "[System.Flags] public enum SensorAxes { None = 0, X = 1, Z = 4, XZ = X | Z } public enum Unclassified { A, B }"),
        ("engine/gpu/Helpers.cs", "namespace CuriousContraptions.Gpu; public static class Helpers { public static uint Raw() => 1; " +
            "public static T ObservationEnum<T>(uint value) where T : struct, System.Enum => (T)System.Enum.ToObject(typeof(T), value); " +
            "public static bool Known<T>(T value) where T : struct, System.Enum => System.Enum.IsDefined(value); }"),
        ("engine/gpu/PhysicsGpuAbi.cs", "namespace CuriousContraptions.Gpu; public static partial class PhysicsGpuAbi { " +
            "public readonly record struct OrientationSensorRead(OrientationSensorPhase Phase); " +
            "public static OrientationSensorRead ReadOrientationSensor(System.ReadOnlySpan<byte> data, int slot) => default; }"),
        ("engine/gpu/CanonicalBodyCodec.cs", "namespace CuriousContraptions.Gpu; public static class CanonicalBodyCodec { " +
            "public static byte[] Encode(this CanonicalBody body) => []; public static CanonicalBody Decode(byte[] data) => default; }"),
        ("CuriousContraptions.Abstractions/RuntimeCodecs.cs", "namespace CuriousContraptions.Gpu; " +
            "public interface ICanonicalBodyCodec { byte[] Encode(CanonicalBody body); } public interface IRuntimeCodecs { ICanonicalBodyCodec Bodies { get; } }"),
        (CanonicalBodyValuesFile, "namespace CuriousContraptions.Gpu; public enum CellScale : int { Metres = -4 } " +
            "public readonly record struct CanonicalBody(CellScale Scale);"),
    ];

    private static readonly Dictionary<string, WireRole> SyntheticRoles = new(StringComparer.Ordinal)
    {
        ["CuriousContraptions.Gpu.GasInventoryPhase"] = WireRole.NoRecord,
        ["CuriousContraptions.Gpu.FiniteWorkRequestResult"] = WireRole.Paired,
        ["CuriousContraptions.Gpu.OrientationSensorPhase"] = WireRole.WorldAbiInternal,
        ["CuriousContraptions.Gpu.WorkshopTransportState"] = WireRole.MirroredToTypeScript,
        ["CuriousContraptions.Gpu.ContactRowKind"] = WireRole.SimulationInProcess,
        ["CuriousContraptions.Gpu.SensorAxes"] = WireRole.InProcessInteger,
    };

    // The synthetic production universe: every classified stand-in and one declared set with no role.
    private static readonly HashSet<string> SyntheticDeclared = [.. SyntheticRoles.Keys, "CuriousContraptions.Gpu.Unclassified"];

    private static readonly (string Member, string Set)[] SyntheticListed =
    [
        ("CuriousContraptions.Gpu.Probe.Listed(CuriousContraptions.Gpu.WorkshopTransportState)", "CuriousContraptions.Gpu.WorkshopTransportState"),
        ("CuriousContraptions.Gpu.Probe.Bit(int)", "CuriousContraptions.Gpu.SensorAxes"),
        ("CuriousContraptions.Gpu.Probe.Rows(CuriousContraptions.Gpu.OrientationSensorPhase)", "CuriousContraptions.Gpu.OrientationSensorPhase"),
    ];

    private static SemanticFacts SyntheticFacts(params (string Path, string Source)[] probes)
    {
        var trees = SyntheticPrelude.Concat(probes.Select(probe => (probe.Path, Text: $"namespace CuriousContraptions.Gpu;\nusing Wire = CuriousContraptions.Wire;\n{probe.Source}\n")))
            .Select(file => CSharpSyntaxTree.ParseText(file.Text, path: file.Path)).ToArray();
        var compilation = CSharpCompilation.Create("WireRoles", trees, WireSchemaGuards.SyntheticReferences.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
        // A probe that does not bind would bind no symbol, so a passing row would pass for nothing.
        Assert.Empty(compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Select(diagnostic => diagnostic.ToString()));
        var facts = new SemanticFacts();
        Collect(facts, compilation, tree => tree.FilePath, Watched);
        return facts;
    }
}
