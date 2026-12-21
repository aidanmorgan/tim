using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-CAPABILITY-INSTANCES D2 role verification by Roslyn's semantic model (B2a repair rounds 3 to 5, decided 22 Dec
/// 2026 by the coordinator under owner delegation: a library, not text patterns, and a closed grammar with no reachability). Facts
/// are read from the replayed production compiles (<see cref="CSharpStaticGateTests.MatchingCompiles"/>: the real sources, references
/// and defines, the PLAYTEST compiles included); each rule is a pure function over those facts, so the controls run the same rule on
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

    /// <summary>The only members (methods, accessors and fields) that convert a MirroredToTypeScript or InProcessInteger set, or a
    /// WorldAbiInternal set outside the world ABI types and the Simulation project: each with the set it converts, exactly how many
    /// times, and why.</summary>
    private static readonly (string Member, string Set, int Count)[] ListedConversions =
    [
        // Mirrored: the transport status the [JSImport] client returns as an integer, validated by ClosedSet.IsDefined.
        ("CuriousContraptions.Gpu.BrowserWorkshopClient.TransportState.get", "CuriousContraptions.Gpu.WorkshopTransportState", 1),
        // Mirrored: the query kind workshop-observation.ts passes to the observation port, refused as UnknownQuery when undefined.
        ("CuriousContraptions.Gpu.BrowserWorkshopObservation.Query(CuriousContraptions.Gpu.IPresentationServices, CuriousContraptions.Gpu.IWorkshopObservation, int)",
            "CuriousContraptions.Gpu.WorkshopObservationQuery", 1),
        // Mirrored: the committed-read admission the Animation worker's [JSExport] returns to worker.ts.
        ("CuriousContraptions.Animation.Worker.Program.CommittedRead(byte[])", "CuriousContraptions.Gpu.CommittedReadAdmission", 1),
        // Mirrored: the refusal set as the "refusal" property of the JavaScript object the observation port returns.
        ("CuriousContraptions.Gpu.BrowserWorkshopObservation.Result(CuriousContraptions.Gpu.WorkshopObservationRefusal)",
            "CuriousContraptions.Gpu.WorkshopObservationRefusal", 1),
        // Mirrored: the presentation diagnostic's "quality" property on the observation's JavaScript object.
        ("CuriousContraptions.Gpu.WorkshopObservationProjection.ProjectDiagnostic<T>(ref T, CuriousContraptions.Gpu.WorkshopPresentationDiagnostic)",
            "CuriousContraptions.Gpu.PresentationQuality", 1),
        // Mirrored: the clock sample diagnostic's "outcome" property on the observation's JavaScript object.
        ("CuriousContraptions.Gpu.WorkshopObservationProjection.ProjectDiagnostic<T>(ref T, CuriousContraptions.Gpu.WorkshopClockSampleDiagnostic)",
            "CuriousContraptions.Gpu.ClockProbeOutcome", 1),
        // Mirrored: the diagnostic's "category" property on the observation's JavaScript object.
        ("CuriousContraptions.Gpu.WorkshopObservationProjection.Diagnostic<T>(CuriousContraptions.Gpu.IPresentationServices, CuriousContraptions.Gpu.WorkshopDiagnostic, CuriousContraptions.Gpu.WorkshopAuthoredScene?)",
            "CuriousContraptions.Gpu.WorkshopDiagnosticCategory", 1),
        // World ABI: the prismatic row geometry fills a joint's rows in the world ABI's impulse-slot order.
        ("CuriousContraptions.Gpu.PrismaticRows.Prepare(CuriousContraptions.Gpu.ConstraintBodyFrame, CuriousContraptions.Gpu.ConstraintBodyFrame, CuriousContraptions.Gpu.ConstraintFrame, CuriousContraptions.Gpu.ConstraintFrame, float, float, System.Span<CuriousContraptions.Gpu.PrismaticRow>)",
            "CuriousContraptions.Gpu.PrismaticRowKind", 8),
        // World ABI: the revolute row geometry fills a joint's rows in the world ABI's impulse-slot order.
        ("CuriousContraptions.Gpu.RevoluteRows.Prepare(CuriousContraptions.Gpu.ConstraintBodyFrame, CuriousContraptions.Gpu.ConstraintBodyFrame, CuriousContraptions.Gpu.ConstraintFrame, CuriousContraptions.Gpu.ConstraintFrame, float, float, System.Span<CuriousContraptions.Gpu.RevoluteRow>)",
            "CuriousContraptions.Gpu.RevoluteRowKind", 10),
        // In process: the bundle error's displayed code, BUNDLE followed by the code's number.
        ("CuriousContraptions.Bundle.BundleError.Text.get", "CuriousContraptions.Bundle.BundleErrorCode", 1),
        // In process: the Fan's supply mode names the option index of its own declared "supply" choice parameter.
        ("CuriousContraptions.Elements.Fan.FanElementDeclaration.Select(CuriousContraptions.Elements.Fan.FanElementDeclaration.SupplyMode)",
            "CuriousContraptions.Elements.Fan.FanElementDeclaration.SupplyMode", 1),
        // In process: the hollow contact's feature key packs its feature kind above the detail bits.
        ("CuriousContraptions.Gpu.HollowContactQuery.Feature(CuriousContraptions.Gpu.HollowContactQuery.HollowFeature, int)",
            "CuriousContraptions.Gpu.HollowContactQuery.HollowFeature", 1),
        // In process: the sphere contact's surface is the detail of its contact feature key.
        ("CuriousContraptions.Gpu.HollowContactQuery.Sphere(CuriousContraptions.Gpu.HollowPartner, CuriousContraptions.Gpu.HollowSolid, float, ref CuriousContraptions.Gpu.HollowContactQuery.CandidateBuffer)",
            "CuriousContraptions.Gpu.HollowSurface", 2),
        // In process: the profile quad's nearest edge index names its surface.
        ("CuriousContraptions.Gpu.HollowSolid.Quad(System.Numerics.Vector2, out System.Numerics.Vector2, out System.Numerics.Vector2, out CuriousContraptions.Gpu.HollowSurface)",
            "CuriousContraptions.Gpu.HollowSurface", 1),
        // In process: the winding's value is the tangent's sign, -1 or +1.
        ("CuriousContraptions.Gpu.RopeGeometry.TangentAngles(System.Numerics.Vector2, System.Numerics.Vector2, CuriousContraptions.Gpu.RopeWinding, float)",
            "CuriousContraptions.Gpu.RopeWinding", 1),
        // In process: the animation kind indexes its rule table, checked against the rule's own kind.
        ("CuriousContraptions.Presentation.AnimationBatch.Rule(CuriousContraptions.Presentation.AnimationBatch.AnimationKind)",
            "CuriousContraptions.Presentation.AnimationBatch.AnimationKind", 1),
        // In process: the repeat mode indexes its rule table, checked against the rule's own mode.
        ("CuriousContraptions.Presentation.AnimationRepeatRule.Find(CuriousContraptions.Presentation.AnimationRepeat)", "CuriousContraptions.Presentation.AnimationRepeat", 1),
        // In process: the gizmo's axis index selects the resize axis flag bit.
        ("CuriousContraptions.RotationGizmo.AxisEnabled(int)", "CuriousContraptions.ResizeAxes", 1),
        // In process: the colour component indexes Godot's Color channels.
        ("CuriousContraptions.WorkshopVisualBinding.ApplyColour(Godot.Node3D, CuriousContraptions.WorkshopVisualBinding.ColourComponent, CuriousContraptions.WorkshopVisualBinding.MaterialUse, float)",
            "CuriousContraptions.WorkshopVisualBinding.ColourComponent", 1),
        // In process: the dense route-table index; DenseRoutes stores each selector's row at the key's integer value.
        ("CuriousContraptions.Gpu.TargetSelectors.Routes", "CuriousContraptions.Abstractions.TargetSelectorKind", 2),
        // In process: the same dense route table, read by the selector lookup.
        ("CuriousContraptions.Gpu.TargetSelectors.TryGet(CuriousContraptions.Abstractions.TargetSelectorKind, out CuriousContraptions.Gpu.TargetSelectorRoute)",
            "CuriousContraptions.Abstractions.TargetSelectorKind", 1),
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

    /// <summary>Where a fact was found: its file and line, the member (method, accessor, field or property) whose declaration holds
    /// it, and whether that member belongs to a world ABI type.</summary>
    internal readonly record struct Site(string Path, int Line, string Member, bool InWorldType);

    /// <summary>What production source binds; a file compiled by several compiles is the union.</summary>
    internal sealed class SemanticFacts
    {
        /// <summary>Every production path some compile bound.</summary>
        public HashSet<string> Files { get; } = new(StringComparer.Ordinal);
        /// <summary>Each conversion of a concrete production enum, at its syntax position.</summary>
        public HashSet<(Site Site, string Enum, int Position)> Crossings { get; } = [];
        /// <summary>Each type parameter (its owning method or type, and its ordinal) that its owner's own code converts.</summary>
        public HashSet<(string Owner, int Ordinal)> ConvertingParameters { get; } = [];
        /// <summary>Each generic method or type passing its own type parameter on as another generic's type argument.</summary>
        public HashSet<(Site Site, string From, int FromOrdinal, string To, int ToOrdinal)> Forwards { get; } = [];
        /// <summary>Each concrete enum given as a type argument of a generic method or a constructed generic type, at its bind site.</summary>
        public HashSet<(Site Site, int Position, string Owner, int Ordinal, string Enum)> TypeArguments { get; } = [];
        /// <summary>Each conversion whose set no symbol names, refused outright.</summary>
        public HashSet<(Site Site, string What)> Refusals { get; } = [];
        /// <summary>Each watched type bound, or whose member is called.</summary>
        public HashSet<(Site Site, string Type)> Bound { get; } = [];
        /// <summary>Each call of a world ABI type's Read… member.</summary>
        public HashSet<(Site Site, string Member)> WorldReads { get; } = [];
    }

    /// <summary>Every representation conversion (a set to or from a number, a generated wire enum or another set, by cast, library
    /// call, reinterpretation or a converting generic) and every position use (a set's value list used other than by foreach or its
    /// Length or Count) is of a set whose role lets it convert there. D2's hazard is a set crossing as a number. A comparison
    /// (relational patterns and operators, CompareTo, IComparable, Comparer, OrderBy, Sort, Min, Max, sorted collections) yields a
    /// boolean or an ordering and carries no number, so it is not a conversion. A hand-written table (a switch, an if-chain, a
    /// conditional or a dictionary, by name or built on order) that encodes a set into a record is outside this decidable grammar
    /// and remains a review-time D2 check.</summary>
    [Fact]
    public void EveryEnumConversionIsOfASetWhoseRoleLetsItConvertThere()
    {
        var facts = CompiledProductionFacts();
        var conversions = Conversions(facts).ToArray();
        // Setup preconditions: the finite-work decode through ObservationEnum<T> and the dense route table's key are seen, and a
        // generic helper that only tests membership (ClosedSet.IsDefined) is not a conversion.
        Assert.Contains(conversions, conversion => conversion is
            { Site.Path: "engine/gpu/WorkshopWireFlatBuffers.Chambers.cs", Enum: "CuriousContraptions.Gpu.FiniteWorkRequestResult" });
        Assert.Contains(("CuriousContraptions.Abstractions.DenseRoutes<TKey, TRow>", 0), facts.ConvertingParameters);
        Assert.DoesNotContain(facts.ConvertingParameters, parameter => parameter.Owner.StartsWith("CuriousContraptions.Gpu.ClosedSet.", StringComparison.Ordinal));
        // Each listed member converts its set exactly as often as listed, and the set's role is one that needs a listing.
        var roles = Roles();
        string[] stale = [.. ListedConversions.Select(listed => (listed, Found: conversions.Count(conversion =>
                conversion.Site.Member == listed.Member && conversion.Enum == listed.Set)))
            .Where(entry => entry.Found != entry.listed.Count ||
                roles.GetValueOrDefault(entry.listed.Set, WireRole.NoRecord) is not (WireRole.MirroredToTypeScript or WireRole.InProcessInteger or WireRole.WorldAbiInternal))
            .Select(entry => $"{entry.listed.Member} {entry.listed.Set}: listed {entry.listed.Count}, found {entry.Found}")];
        Assert.True(stale.Length == 0, "Listed conversions that do not occur as listed or need no listing: " + string.Join(Environment.NewLine, stale));
        var declared = Declarations(Sources.Value).Select(declaration => declaration.Name).ToHashSet(StringComparer.Ordinal);
        string[] failures = [.. ConversionFailures(facts, roles, declared, ListedConversions).Select(failure =>
                $"{failure.Site.Path}:{failure.Site.Line} in {failure.Site.Member}: converts {failure.Enum} " +
                $"({(roles.TryGetValue(failure.Enum, out var role) ? role.ToString() : "no role")})")
            .Concat(facts.Refusals.Select(refusal => $"{refusal.Site.Path}:{refusal.Site.Line} in {refusal.Site.Member}: refused, {refusal.What}"))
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

    // Each row names the failures it expects, separated by '|': a stand-in set's short name for a conversion its role does not
    // allow there, or "refused: …" for a conversion whose set no symbol names.
    [Theory]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(uint v) => (GasInventoryPhase)v; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(uint v) => (FiniteWorkRequestResult)v; }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(uint v) => Helpers.ObservationEnum<GasInventoryPhase>(v); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(uint v) => Helpers.ObservationEnum<FiniteWorkRequestResult>(v); }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M() => (GasInventoryPhase)Helpers.Raw(); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(uint v) { var raw = v; var phase = (GasInventoryPhase)raw; return phase; } }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(uint v) => (GasInventoryPhase)(object)v; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(object o) => (GasInventoryPhase)o; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { uint? M(GasInventoryPhase? p) => (uint?)p; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { float M(GasInventoryPhase p) => (float)p; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(GasInventoryPhase p) => (FiniteWorkRequestResult)p; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(GasInventoryPhase p) => (Unclassified)p; }", "GasInventoryPhase|Unclassified")]
    [InlineData("engine/gpu/Plain.cs", "enum Wide : uint { A = (uint)GasInventoryPhase.Empty }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { int M(GasInventoryPhase p) => System.Convert.ToInt32(p); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(GasInventoryPhase p) => (Wire.WireRootIdentifier)p; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { GasInventoryPhase M() => 0; }", null)]
    // A hand-written by-name table is outside the grammar (a review-time D2 check), in either direction.
    [InlineData("engine/gpu/Plain.cs", "class Probe { int M(GasInventoryPhase p) => p switch { GasInventoryPhase.Charged => 0, _ => 1 }; }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { GasInventoryPhase M(int n) => n switch { 0 => GasInventoryPhase.Charged, _ => GasInventoryPhase.Empty }; }", null)]
    // Order through a field holding a value list: the set at the use site, and a generic holder is not itself marked.
    [InlineData("engine/gpu/Plain.cs", "class Probe { static readonly GasInventoryPhase[] All = System.Enum.GetValues<GasInventoryPhase>(); " +
        "GasInventoryPhase M(int i) => All[i]; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "static class Holder<T> where T : struct, System.Enum { public static readonly T[] All = System.Enum.GetValues<T>(); } " +
        "class Probe { GasInventoryPhase M(int i) => Holder<GasInventoryPhase>.All[i]; }", "GasInventoryPhase")]
    // A converting generic given an unmanaged struct converts the sets the struct holds.
    [InlineData("engine/gpu/Plain.cs", "struct Row { public int A; public GasInventoryPhase P; } " +
        "class Box<T> where T : unmanaged { public static uint I(T v) => System.Runtime.CompilerServices.Unsafe.As<T, uint>(ref v); } class Probe { Box<Row>? b; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "struct Row { public int A; public FiniteWorkRequestResult R; } " +
        "class Box<T> where T : unmanaged { public static uint I(T v) => System.Runtime.CompilerServices.Unsafe.As<T, uint>(ref v); } class Probe { Box<Row>? b; }", null)]
    // A set's value list may only be enumerated by foreach or have its Length or Count read; any other use exposes positions:
    // indexing it directly or through a local, a lookup, LINQ, a copy, passing it on, returning it and a delegate to GetValues.
    [InlineData("engine/gpu/Plain.cs", "class Probe { GasInventoryPhase M(int i) => System.Enum.GetValues<GasInventoryPhase>()[i]; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { GasInventoryPhase M(int i) { var all = System.Enum.GetValues<GasInventoryPhase>(); return all[i]; } }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { int M(GasInventoryPhase p) => System.Array.IndexOf(System.Enum.GetValues<GasInventoryPhase>(), p); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { GasInventoryPhase M(int i) => System.Linq.Enumerable.ElementAt(System.Enum.GetValues<GasInventoryPhase>(), i); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "using System.Linq; class Probe { GasInventoryPhase M(int i) => System.Enum.GetValues<GasInventoryPhase>().ToList()[i]; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { GasInventoryPhase M() => System.Linq.Enumerable.First(System.Enum.GetValues<GasInventoryPhase>()); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { static void Use(GasInventoryPhase[] all) { } void M() => Use(System.Enum.GetValues<GasInventoryPhase>()); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { GasInventoryPhase[] M() => System.Enum.GetValues<GasInventoryPhase>(); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { System.Func<GasInventoryPhase[]> M() => System.Enum.GetValues<GasInventoryPhase>; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { System.Func<System.Type, System.Array> M() => System.Enum.GetValues; }", "refused: a delegate to Enum.GetValues of a type it does not name")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { int M() => System.Enum.GetValues<GasInventoryPhase>().Length; }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { int M() { var n = 0; foreach (var p in System.Enum.GetValues<GasInventoryPhase>()) if (p == GasInventoryPhase.Charged) n++; return n; } }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { static readonly GasInventoryPhase[] All = System.Enum.GetValues<GasInventoryPhase>(); " +
        "bool M(GasInventoryPhase q) { foreach (var p in All) if (p == q) return true; return All.Length == 0; } }", null)]
    // ClosedSet's shape: a generic holder's value list read in a generic method passes by foreach and fails by index, at the call
    // that gives the generic a set.
    [InlineData("engine/gpu/Plain.cs", "static class Holder<T> where T : struct, System.Enum { public static readonly T[] All = System.Enum.GetValues<T>(); } " +
        "static class Look { public static bool Has<T>(T v) where T : struct, System.Enum { foreach (var m in Holder<T>.All) " +
        "if (System.Collections.Generic.EqualityComparer<T>.Default.Equals(m, v)) return true; return false; } } class Probe { bool M(GasInventoryPhase p) => Look.Has(p); }", null)]
    [InlineData("engine/gpu/Plain.cs", "static class Holder<T> where T : struct, System.Enum { public static readonly T[] All = System.Enum.GetValues<T>(); } " +
        "static class Look { public static T At<T>(int i) where T : struct, System.Enum => Holder<T>.All[i]; } " +
        "class Probe { GasInventoryPhase M(int i) => Look.At<GasInventoryPhase>(i); }", "GasInventoryPhase")]
    // A comparison yields a boolean or an ordering and carries no number: relational operators and patterns, CompareTo and Sort
    // are not conversions.
    [InlineData("engine/gpu/Plain.cs", "class Probe { bool M(GasInventoryPhase a, GasInventoryPhase b) => a < b; }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { int M(GasInventoryPhase p) => p switch { >= GasInventoryPhase.Empty => 1, _ => 0 }; }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { int M(GasInventoryPhase a, GasInventoryPhase b) => a.CompareTo(b); }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { void M(GasInventoryPhase[] all) => System.Array.Sort(all); }", null)]
    // Representation: a set held in a reinterpreted unmanaged struct, nested structs included; value-free Unsafe members convert nothing.
    [InlineData("engine/gpu/Plain.cs", "struct Row { public int A; public GasInventoryPhase Phase; } " +
        "class Probe { System.Span<byte> M(System.Span<Row> s) => System.Runtime.InteropServices.MemoryMarshal.AsBytes(s); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "struct Inner { public GasInventoryPhase P; } struct Outer { public int A; public Inner I; } " +
        "class Probe { Outer M(System.ReadOnlySpan<byte> d) => System.Runtime.InteropServices.MemoryMarshal.Read<Outer>(d); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "struct Row { public int A; public FiniteWorkRequestResult R; } " +
        "class Probe { Row M(System.ReadOnlySpan<byte> d) => System.Runtime.InteropServices.MemoryMarshal.Read<Row>(d); }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { int M() => System.Runtime.CompilerServices.Unsafe.SizeOf<GasInventoryPhase>(); }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { bool M(ref GasInventoryPhase p) => System.Runtime.CompilerServices.Unsafe.IsNullRef(ref p); }", null)]
    // Refused: unboxing an untyped box to a number, and an Enum or Convert member given a Type that is not typeof.
    [InlineData("engine/gpu/Plain.cs", "class Probe { int M(object o) => (int)o; }", "refused: unboxing an object, ValueType, Enum or interface to a number")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(System.Type t) => System.Enum.ToObject(t, 1); }", "refused: Enum.ToObject of a type it does not name")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { System.Array M(System.Type t) => System.Enum.GetValuesAsUnderlyingType(t); }",
        "refused: Enum.GetValuesAsUnderlyingType of a type it does not name")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(object v, System.Type t) => System.Convert.ChangeType(v, t); }", "refused: Convert.ChangeType of a type it does not name")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(GasInventoryPhase p) => System.Convert.ChangeType(p, typeof(int)); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { GasInventoryPhase M(System.ReadOnlySpan<byte> d) => System.Runtime.InteropServices.MemoryMarshal.Read<GasInventoryPhase>(d); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { GasInventoryPhase M(ref byte b) => System.Runtime.CompilerServices.Unsafe.ReadUnaligned<GasInventoryPhase>(ref b); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { System.Span<byte> M(System.Span<GasInventoryPhase> s) => System.Runtime.InteropServices.MemoryMarshal.AsBytes(s); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { System.Array M() => System.Enum.GetValuesAsUnderlyingType<GasInventoryPhase>(); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Box<T> where T : unmanaged { public static uint I(T v) => System.Runtime.CompilerServices.Unsafe.As<T, uint>(ref v); } " +
        "class Probe { Box<GasInventoryPhase>? b; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Box<T> where T : unmanaged { public static uint I(T v) => System.Runtime.CompilerServices.Unsafe.As<T, uint>(ref v); } " +
        "class Probe { Box<FiniteWorkRequestResult>? b; }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { static uint I<T>(T v) => System.Runtime.CompilerServices.Unsafe.As<T, uint>(ref v); uint M(GasInventoryPhase p) => I(p); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { System.IConvertible M(GasInventoryPhase p) => p; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { static int C<T>(T v) where T : System.IConvertible => v.ToInt32(null); int M(GasInventoryPhase p) => C(p); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { string M(GasInventoryPhase p) => System.Enum.Format(typeof(GasInventoryPhase), p, \"D\"); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { string M(System.Type t, object v) => System.Enum.Format(t, v, \"D\"); }", "refused: Enum.Format of a type it does not name")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { string M(GasInventoryPhase p) => p.ToString(\"D\"); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { string M(System.Enum e) => e.ToString(\"D\"); }", "refused: a formatted ToString of System.Enum")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { int M(object o) => System.Convert.ToInt32(o); }", "refused: Convert of an object, ValueType or Enum")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { static int C<T>(T v) => System.Convert.ToInt32(v); int M(GasInventoryPhase p) => C(p); }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "unsafe class Probe { void M(GasInventoryPhase* p) { } }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { object M(GasInventoryPhase[] a) => (uint[])(object)a; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/PhysicsPresentationRead.cs", "class Probe { uint M(OrientationSensorPhase p) => (uint)p; }", "OrientationSensorPhase")]
    [InlineData("engine/gpu/PhysicsPresentationRead.cs", "static partial class PhysicsGpuAbi { static uint M(OrientationSensorPhase p) => (uint)p; }", null)]
    [InlineData("CuriousContraptions.Simulation/Probe.cs", "class Probe { uint M(OrientationSensorPhase p) => (uint)p; }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { int Listed(WorkshopTransportState s) => (int)s; }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { int Listed(WorkshopTransportState s) => (int)s + (int)s; }", "WorkshopTransportState")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { int Listed(WorkshopTransportState s) => (int)s; int Other(WorkshopTransportState s) => (int)s; }", "WorkshopTransportState")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { SensorAxes Bit(int axis) => (SensorAxes)(1 << axis); }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { SensorAxes Other(int axis) => (SensorAxes)(1 << axis); }", "SensorAxes")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { static readonly int F = (int)SensorAxes.X; }", null)]
    [InlineData("engine/gpu/Plain.cs", "class Probe { static readonly int G = (int)SensorAxes.X; }", "SensorAxes")]
    [InlineData("engine/gpu/Plain.cs", "class Probe { int Bit(int axis) => (int)(WorkshopTransportState)axis; }", "WorkshopTransportState|WorkshopTransportState")]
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
        (string, string)[] expected = refused is null ? [] :
            [.. refused.Split('|').Select(entry => (path, entry.StartsWith("refused: ", StringComparison.Ordinal) ? entry : "CuriousContraptions.Gpu." + entry))];
        Assert.Equal(expected, ConversionFailures(facts, SyntheticRoles, SyntheticDeclared, SyntheticListed)
            .Select(failure => (failure.Site.Path, failure.Enum))
            .Concat(facts.Refusals.Select(refusal => (refusal.Site.Path, "refused: " + refusal.What))));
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
    public void AGenericPassingItsTypeParameterToAConvertingGenericFails()
    {
        // Each generic is judged by its own code, so one that only forwards its type parameter to a converting generic is refused.
        var method = SyntheticFacts(("engine/gpu/Plain.cs",
            "class Probe { static T Pass<T>(uint v) where T : struct, System.Enum => Helpers.ObservationEnum<T>(v); }"));
        Assert.Single(ForwardingFailures(method));
        var type = SyntheticFacts(("engine/gpu/Plain.cs",
            "class Box<T> where T : unmanaged { public static uint I(T v) => System.Runtime.CompilerServices.Unsafe.As<T, uint>(ref v); } " +
            "class Holder<U> where U : unmanaged { Box<U>? b; }"));
        Assert.Single(ForwardingFailures(type));
        // Control: forwarding to a membership test converts nothing, and a generic naming its own type converts nothing.
        var membership = SyntheticFacts(("engine/gpu/Plain.cs",
            "class Probe { static bool Pass<T>(T v) where T : struct, System.Enum => Helpers.Known(v); } " +
            "class Box<T> where T : unmanaged { public static uint I(T v) => System.Runtime.CompilerServices.Unsafe.As<T, uint>(ref v); Box<T>? self; }"));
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

    /// <summary>Every conversion of a concrete enum in production, one per syntax position: a direct conversion, and each concrete
    /// enum given as the type argument of a generic method or type whose own code converts that type parameter.</summary>
    internal static IEnumerable<(Site Site, string Enum, int Position)> Conversions(SemanticFacts facts) =>
        facts.Crossings.Concat(facts.TypeArguments.Where(argument => facts.ConvertingParameters.Contains((argument.Owner, argument.Ordinal)))
                .Select(argument => (argument.Site, argument.Enum, argument.Position)))
            .Distinct().OrderBy(conversion => conversion.Site.Path, StringComparer.Ordinal).ThenBy(conversion => conversion.Position)
            .ThenBy(conversion => conversion.Enum, StringComparer.Ordinal);

    /// <summary>Each conversion of a production-declared set that its role does not allow there. Paired, DeletedByG3 and TestOnlyCodec
    /// sets convert anywhere; a WorldAbiInternal set in a world ABI type's member, the Simulation project or a listed member; a
    /// SimulationInProcess set only in the Simulation project; a MirroredToTypeScript or InProcessInteger set only at a listed member,
    /// at most its listed number of times; a NoRecord or unclassified set nowhere. A library's set (System, Godot) is not
    /// production's to classify.</summary>
    internal static IEnumerable<(Site Site, string Enum)> ConversionFailures(SemanticFacts facts, IReadOnlyDictionary<string, WireRole> roles,
        IReadOnlySet<string> declared, IReadOnlyCollection<(string Member, string Set, int Count)> listed)
    {
        var seen = new Dictionary<(string, string), int>();
        bool Listed((Site Site, string Enum, int Position) conversion)
        {
            var key = (conversion.Site.Member, conversion.Enum);
            var count = listed.Where(entry => (entry.Member, entry.Set) == key).Select(entry => entry.Count).FirstOrDefault();
            seen[key] = seen.GetValueOrDefault(key) + 1;
            return seen[key] <= count;
        }
        foreach (var conversion in Conversions(facts).Where(conversion => declared.Contains(conversion.Enum)))
        {
            var allowed = roles.TryGetValue(conversion.Enum, out var role) && role switch
            {
                WireRole.Paired or WireRole.DeletedByG3 or WireRole.TestOnlyCodec => true,
                WireRole.WorldAbiInternal => conversion.Site.InWorldType || InSimulation(conversion.Site) || Listed(conversion),
                WireRole.SimulationInProcess => InSimulation(conversion.Site),
                WireRole.MirroredToTypeScript or WireRole.InProcessInteger => Listed(conversion),
                _ => false,
            };
            if (!allowed) yield return (conversion.Site, conversion.Enum);
        }
    }

    /// <summary>Each generic method or type that passes its own type parameter to a converting generic: a generic is judged by its
    /// own code, so a forwarding one is refused rather than followed.</summary>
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
                foreach (var type in WireSchemaGuards.BoundTypes(model, node))
                {
                    var name = type.OriginalDefinition.ToDisplayString();
                    if (watched.Contains(name)) facts.Bound.Add((SiteOf(model, path, node), name));
                    // A constructed generic type: each type argument it is built with, at this bind site.
                    if (type is INamedTypeSymbol { IsGenericType: true } named && !SymbolEqualityComparer.Default.Equals(named, named.OriginalDefinition))
                        Construction(facts, model, path, node, name, named.TypeArguments);
                    if (type is IPointerTypeSymbol pointer) Pointee(facts, model, path, node, pointer);
                }
                if (node is PointerTypeSyntax && model.GetTypeInfo(node).Type is IPointerTypeSymbol declared) Pointee(facts, model, path, node, declared);
                if (node is ForEachStatementSyntax loop && model.GetForEachStatementInfo(loop) is { ElementConversion.IsExplicit: true } loopInfo &&
                    model.GetDeclaredSymbol(loop) is { } local)
                    Crossing(facts, model, path, node, loopInfo.ElementType, local.Type);
                if (model.GetOperation(node) is not { } operation) continue;
                // An implicit conversion has its operand's syntax, so it is reached as that operand's parent.
                foreach (var candidate in new[] { operation, operation.Parent })
                    if (candidate is not null && inspected.Add(candidate)) Inspect(facts, model, path, candidate, watched);
            }
        }
    }

    private static void Inspect(SemanticFacts facts, SemanticModel model, string path, IOperation operation, IReadOnlySet<string> watched)
    {
        var node = operation.Syntax;
        PositionUse(facts, model, path, operation);
        switch (operation)
        {
            // The literal 0's implicit enumeration conversion selects the default member, not a numbered one.
            case IConversionOperation conversion when !conversion.Conversion.IsIdentity &&
                !(conversion.GetConversion() is { IsImplicit: true, IsEnumeration: true }):
                // An implicit conversion the compiler nests inside another, non-identity conversion is a step of that one conversion,
                // judged by the outer conversion's innermost operand; under an identity cast it is judged itself.
                if (!(conversion.IsImplicit && conversion.Parent is IConversionOperation { Conversion.IsIdentity: false }))
                {
                    Crossing(facts, model, path, node, conversion.Operand.Type, conversion.Type);
                    Crossing(facts, model, path, node, Innermost(conversion.Operand).Type, conversion.Type);
                }
                // Unboxing to an enum or a type parameter reads a number the box may hold.
                if (conversion.GetConversion().IsUnboxing && conversion.Type is { } unboxed && IsSet(Unwrap(unboxed)))
                    Subject(facts, model, path, node, Unwrap(unboxed));
                // Unboxing a box no symbol types to a number may read a set's value; no set can be named, so it is refused.
                if (conversion.GetConversion().IsUnboxing && conversion.Type is { } number && IsNumeric(Unwrap(number)) &&
                    conversion.Operand.Type is { } box && (IsUntyped(box) || box.TypeKind == TypeKind.Interface))
                    Refuse(facts, model, path, node, "unboxing an object, ValueType, Enum or interface to a number");
                if (conversion.Type?.ToDisplayString() == "System.IConvertible" && Innermost(conversion.Operand).Type is { } convertible &&
                    IsSet(Unwrap(convertible)))
                    Subject(facts, model, path, node, Unwrap(convertible));
                break;
            case IInvocationOperation invocation:
                var target = invocation.TargetMethod.ReducedFrom ?? invocation.TargetMethod;
                var owner = target.ContainingType.OriginalDefinition.ToDisplayString();
                if (watched.Contains(owner)) facts.Bound.Add((SiteOf(model, path, node), owner));
                if (WorldTypes.Contains(owner) && target.Name.StartsWith("Read", StringComparison.Ordinal))
                    facts.WorldReads.Add((SiteOf(model, path, node), $"{owner}.{target.Name}"));
                Library(facts, model, path, node, invocation, invocation.TargetMethod, owner);
                if (invocation.TargetMethod.IsGenericMethod)
                    Construction(facts, model, path, node, Key(target), invocation.TargetMethod.TypeArguments);
                break;
            case IMethodReferenceOperation { Method.IsGenericMethod: true } reference:
                Construction(facts, model, path, node, Key(reference.Method), reference.Method.TypeArguments);
                break;
        }
    }

    // Each type argument a generic is built with, and each set an unmanaged struct argument holds: a concrete enum is a candidate
    // conversion at this site, and another generic's own type parameter is a forward. A generic naming its own type with its own
    // parameters builds nothing.
    private static void Construction(SemanticFacts facts, SemanticModel model, string path, SyntaxNode node, string owner, IReadOnlyList<ITypeSymbol> arguments)
    {
        for (var ordinal = 0; ordinal < arguments.Count; ordinal++)
            foreach (var set in SetsIn(arguments[ordinal]))
                switch (set)
                {
                    case ITypeParameterSymbol parameter when (Owner(parameter), parameter.Ordinal) != (owner, ordinal):
                        facts.Forwards.Add((SiteOf(model, path, node), Owner(parameter), parameter.Ordinal, owner, ordinal));
                        break;
                    case { TypeKind: TypeKind.Enum }:
                        facts.TypeArguments.Add((SiteOf(model, path, node), node.SpanStart, owner, ordinal, set.OriginalDefinition.ToDisplayString()));
                        break;
                }
    }

    private static void Pointee(SemanticFacts facts, SemanticModel model, string path, SyntaxNode node, IPointerTypeSymbol pointer)
    {
        if (IsSet(Unwrap(pointer.PointedAtType))) Subject(facts, model, path, node, Unwrap(pointer.PointedAtType));
    }

    // A position use: a set's value list (a GetValues call, or the local or field it initialises) used other than as its holder's
    // initialiser, as the collection of a foreach, or as the instance whose Length or Count is read. Indexing it, passing it on,
    // LINQ, copying, assigning and returning it all expose positions, and so does a delegate to GetValues, which hands the list out.
    private static void PositionUse(SemanticFacts facts, SemanticModel model, string path, IOperation operation)
    {
        if (operation is IMethodReferenceOperation { Method: { Name: "GetValues" or "GetValuesAsUnderlyingType" } method } &&
            method.ContainingType.ToDisplayString() == "System.Enum")
        {
            if (method.IsGenericMethod) Subject(facts, model, path, operation.Syntax, Unwrap(method.TypeArguments[0]));
            else Refuse(facts, model, path, operation.Syntax, "a delegate to Enum.GetValues of a type it does not name");
            return;
        }
        if (operation is not (IInvocationOperation or ILocalReferenceOperation or IFieldReferenceOperation) ||
            (operation is not IInvocationOperation && !InitialisedByValues(operation)) || ValuesOf(model, operation) is not { } set) return;
        var use = operation;
        while (use.Parent is IConversionOperation conversion) use = conversion;
        var allowed = use.Parent switch
        {
            IForEachLoopOperation loop => loop.Collection == use,
            IPropertyReferenceOperation { Property.Name: "Length" or "Count" } property => property.Instance == use,
            IVariableInitializerOperation or IFieldInitializerOperation => operation is IInvocationOperation,
            _ => false,
        };
        if (!allowed) Subject(facts, model, path, operation.Syntax, set);
    }

    // A syntax-only screen before binding a holder's initialiser: the local or field is declared with an initialiser that names a
    // GetValues member.
    private static bool InitialisedByValues(IOperation reference) =>
        (reference switch { ILocalReferenceOperation local => local.Local, IFieldReferenceOperation field => field.Field, _ => (ISymbol?)null }) is { } holder &&
        holder.OriginalDefinition.DeclaringSyntaxReferences.Any(declaration => declaration.GetSyntax() is VariableDeclaratorSyntax { Initializer.Value: { } value } &&
            value.DescendantNodesAndSelf().OfType<SimpleNameSyntax>().Any(name => name.Identifier.ValueText.StartsWith("GetValues", StringComparison.Ordinal)));

    // The set whose value list the operand is: a call of Enum.GetValues, GetValues<T> or GetValuesAsUnderlyingType naming its set,
    // directly or through the local or field it initialises. Through a local or field the set is the element type at the use site,
    // so a generic holder of the list is not itself marked; a holder typed System.Array keeps the call's set.
    private static ITypeSymbol? ValuesOf(SemanticModel model, IOperation operand)
    {
        var inner = Innermost(operand);
        (ISymbol Holder, ITypeSymbol Type)? held = inner switch
        {
            ILocalReferenceOperation local => (local.Local, local.Local.Type),
            IFieldReferenceOperation field => (field.Field, field.Field.Type),
            _ => null,
        };
        if (held is not { } holder) return ValuesCall(inner);
        if (Initialiser(model, holder.Holder) is not { } value || ValuesOf(value.Model, value.Value) is not { } declared) return null;
        return Element(holder.Type) is { } element && IsSet(element) ? element : declared;
    }

    private static ITypeSymbol? ValuesCall(IOperation operation) => operation is IInvocationOperation
    {
        TargetMethod: { Name: "GetValues" or "GetValuesAsUnderlyingType" } method,
    } call && method.ContainingType.ToDisplayString() == "System.Enum"
        ? method.IsGenericMethod ? Unwrap(method.TypeArguments[0])
            : call.Arguments.Length > 0 && Innermost(call.Arguments[0].Value) is ITypeOfOperation typeOf ? typeOf.TypeOperand : null
        : null;

    // The initialiser a local or field is declared with, bound in its own tree.
    private static (SemanticModel Model, IOperation Value)? Initialiser(SemanticModel model, ISymbol symbol)
    {
        foreach (var reference in symbol.OriginalDefinition.DeclaringSyntaxReferences)
            if (reference.GetSyntax() is VariableDeclaratorSyntax { Initializer.Value: { } value } &&
                model.Compilation.ContainsSyntaxTree(value.SyntaxTree) &&
                model.Compilation.GetSemanticModel(value.SyntaxTree) is var declaring && declaring.GetOperation(value) is { } bound)
                return (declaring, bound);
        return null;
    }

    // The sets a reinterpreted type holds: the type itself when it is a set, and every set among the instance fields of an
    // unmanaged struct, nested structs included.
    private static IEnumerable<ITypeSymbol> SetsIn(ITypeSymbol type, HashSet<ITypeSymbol>? seen = null)
    {
        type = Unwrap(type);
        if (IsSet(type))
        {
            yield return type;
            yield break;
        }
        if (type is not INamedTypeSymbol { TypeKind: TypeKind.Struct, IsUnmanagedType: true } named) yield break;
        seen ??= new(SymbolEqualityComparer.Default);
        if (!seen.Add(named)) yield break;
        foreach (var field in named.GetMembers().OfType<IFieldSymbol>().Where(field => !field.IsStatic))
            foreach (var set in SetsIn(field.Type, seen))
                yield return set;
    }

    // The library calls that turn an enum into a number or back. Every Unsafe and MemoryMarshal method, decided by containing type,
    // except the value-free SizeOf, NullRef and IsNullRef, with a set as a type argument or as the element of a span or array
    // argument, or held in one's unmanaged struct fields; Enum.ToObject, GetValuesAsUnderlyingType and Format, and Convert.ChangeType,
    // with the set named by typeof; a formatted ToString of an enum; Convert.To<number>; and IConvertible's members. Where no symbol
    // names the set (an object, ValueType or Enum operand, or an Enum or Convert member given a Type that is not typeof), it is refused.
    private static void Library(SemanticFacts facts, SemanticModel model, string path, SyntaxNode node, IInvocationOperation invocation,
        IMethodSymbol target, string owner)
    {
        if (owner is "System.Enum" or "System.Convert")
            foreach (var argument in invocation.Arguments.Where(argument => argument.Parameter?.Type.ToDisplayString() == "System.Type"))
                if (Innermost(argument.Value) is not ITypeOfOperation)
                    Refuse(facts, model, path, node, $"{owner["System.".Length..]}.{target.Name} of a type it does not name");
        switch (owner)
        {
            case "System.Runtime.CompilerServices.Unsafe" or "System.Runtime.InteropServices.MemoryMarshal"
                when target.Name is not ("SizeOf" or "NullRef" or "IsNullRef"):
                foreach (var argument in target.TypeArguments.SelectMany(argument => SetsIn(argument))) Subject(facts, model, path, node, argument);
                foreach (var argument in invocation.Arguments)
                    if (Element(Innermost(argument.Value).Type) is { } element)
                        foreach (var set in SetsIn(element)) Subject(facts, model, path, node, set);
                break;
            case "System.Enum" when target.Name is "ToObject" or "GetValuesAsUnderlyingType" or "Format":
                if (invocation.Arguments.Length > 0 && Innermost(invocation.Arguments[0].Value) is ITypeOfOperation typeOf)
                    Subject(facts, model, path, node, typeOf.TypeOperand);
                foreach (var argument in target.TypeArguments.Select(Unwrap).Where(IsSet)) Subject(facts, model, path, node, argument);
                break;
            case "System.Convert" when target.Name == "ChangeType" && invocation.Arguments.Length > 1 &&
                Innermost(invocation.Arguments[1].Value) is ITypeOfOperation { TypeOperand: var changedTo } &&
                Innermost(invocation.Arguments[0].Value).Type is { } changed:
                if (IsSet(Unwrap(changedTo))) Subject(facts, model, path, node, Unwrap(changedTo));
                else if (IsNumeric(Unwrap(changedTo)) && IsSet(Unwrap(changed))) Subject(facts, model, path, node, Unwrap(changed));
                else if (IsNumeric(Unwrap(changedTo)) && IsUntyped(changed)) Refuse(facts, model, path, node, "Convert of an object, ValueType or Enum");
                break;
            case "System.Enum" when target.Name == "ToString" && target.Parameters.Length > 0:
                if (invocation.Instance is { } receiver && Innermost(receiver).Type is { } formatted && IsSet(Unwrap(formatted)))
                    Subject(facts, model, path, node, Unwrap(formatted));
                else Refuse(facts, model, path, node, "a formatted ToString of System.Enum");
                break;
            case "System.Convert" when IsNumeric(target.ReturnType) && invocation.Arguments.Length > 0 && Innermost(invocation.Arguments[0].Value).Type is { } source:
                if (IsSet(Unwrap(source))) Subject(facts, model, path, node, Unwrap(source));
                else if (IsUntyped(source))
                    Refuse(facts, model, path, node, "Convert of an object, ValueType or Enum");
                break;
            case "System.IConvertible":
                if (invocation.Instance is { } instance && Innermost(instance).Type is { } convertible && IsSet(Unwrap(convertible)))
                    Subject(facts, model, path, node, Unwrap(convertible));
                break;
        }
    }

    // A conversion that crosses between a set and a number, a generated wire enum or another set: an enum that is not a generated wire
    // enum, or a type parameter, on one side, and a number, a wire enum or a different set on the other; or an array of one element
    // type to an array of another.
    private static void Crossing(SemanticFacts facts, SemanticModel model, string path, SyntaxNode node, ITypeSymbol? from, ITypeSymbol? to)
    {
        if (from is null || to is null) return;
        var (a, b) = (Unwrap(from), Unwrap(to));
        if (a is IArrayTypeSymbol { ElementType: var left } && b is IArrayTypeSymbol { ElementType: var right })
        {
            if (SymbolEqualityComparer.Default.Equals(left, right)) return;
            foreach (var element in new[] { Unwrap(left), Unwrap(right) }.Where(IsSet)) Subject(facts, model, path, node, element);
            return;
        }
        if (SymbolEqualityComparer.Default.Equals(a, b)) return;
        if (IsSet(a) && IsSet(b)) { Subject(facts, model, path, node, a); Subject(facts, model, path, node, b); }
        else if (IsSet(a) && (IsNumeric(b) || IsWireEnum(b))) Subject(facts, model, path, node, a);
        else if (IsSet(b) && (IsNumeric(a) || IsWireEnum(a))) Subject(facts, model, path, node, b);
    }

    // A concrete enum is a conversion at this site; a type parameter, of a method or a type, makes its owner a converting generic.
    private static void Subject(SemanticFacts facts, SemanticModel model, string path, SyntaxNode node, ITypeSymbol type)
    {
        // An enum member's initialiser defines that enum's own values (XZ = X | Z), so it converts nothing.
        if (node.FirstAncestorOrSelf<EnumMemberDeclarationSyntax>() is { } member &&
            SymbolEqualityComparer.Default.Equals(model.GetDeclaredSymbol(member)?.ContainingType, type.OriginalDefinition)) return;
        if (type is ITypeParameterSymbol parameter) facts.ConvertingParameters.Add((Owner(parameter), parameter.Ordinal));
        else if (type.TypeKind == TypeKind.Enum && !IsWireType(type))
            facts.Crossings.Add((SiteOf(model, path, node), type.OriginalDefinition.ToDisplayString(), node.SpanStart));
    }

    private static void Refuse(SemanticFacts facts, SemanticModel model, string path, SyntaxNode node, string what) =>
        facts.Refusals.Add((SiteOf(model, path, node), what));

    private static Site SiteOf(SemanticModel model, string path, SyntaxNode node)
    {
        // Any enclosing type declaration, so a nested type of a world ABI type is one of its members.
        var inWorldType = node.AncestorsAndSelf().OfType<BaseTypeDeclarationSyntax>().Any(declaration =>
            model.GetDeclaredSymbol(declaration) is { } type && WorldTypes.Contains(type.OriginalDefinition.ToDisplayString()));
        return new(path, node.GetLocation().GetLineSpan().StartLinePosition.Line + 1, EnclosingMember(model, node) is { } member ? Key(member) : "", inWorldType);
    }

    // The member whose declaration holds the node: a method, accessor or property getter body (a local function or lambda belongs to
    // its enclosing member), a field's type or initialiser, a property's type or initialiser, or an enum member's initialiser.
    private static ISymbol? EnclosingMember(SemanticModel model, SyntaxNode node)
    {
        foreach (var ancestor in node.AncestorsAndSelf())
            switch (ancestor)
            {
                case BaseMethodDeclarationSyntax or AccessorDeclarationSyntax:
                    return model.GetDeclaredSymbol(ancestor);
                case ArrowExpressionClauseSyntax { Parent: BasePropertyDeclarationSyntax property }:
                    return (model.GetDeclaredSymbol(property) as IPropertySymbol)?.GetMethod;
                case VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax } declarator:
                    return model.GetDeclaredSymbol(declarator);
                case BaseFieldDeclarationSyntax field:
                    return model.GetDeclaredSymbol(field.Declaration.Variables[0]);
                case PropertyDeclarationSyntax or EnumMemberDeclarationSyntax:
                    return model.GetDeclaredSymbol(ancestor);
            }
        return null;
    }

    private static string Key(ISymbol member) =>
        (member is IMethodSymbol { ReducedFrom: { } original } ? original : member).OriginalDefinition.ToDisplayString();

    private static string Owner(ITypeParameterSymbol parameter) =>
        parameter.DeclaringMethod is { } method ? Key(method) : parameter.DeclaringType!.OriginalDefinition.ToDisplayString();

    private static IOperation Innermost(IOperation operation)
    {
        while (operation is IConversionOperation conversion) operation = conversion.Operand;
        return operation;
    }

    private static bool IsUntyped(ITypeSymbol type) => type.SpecialType is SpecialType.System_Object or SpecialType.System_ValueType or SpecialType.System_Enum;

    private static ITypeSymbol Unwrap(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable ? nullable.TypeArguments[0] : type;

    // The element of a span, read-only span or array.
    private static ITypeSymbol? Element(ITypeSymbol? type) => type switch
    {
        IArrayTypeSymbol array => Unwrap(array.ElementType),
        INamedTypeSymbol { TypeArguments.Length: 1 } span when span.OriginalDefinition.ToDisplayString() is "System.Span<T>" or "System.ReadOnlySpan<T>" =>
            Unwrap(span.TypeArguments[0]),
        _ => null,
    };

    // A set: a production enum that is not a generated wire enum, or a type parameter that may stand for one.
    private static bool IsSet(ITypeSymbol type) => (type.TypeKind == TypeKind.Enum && !IsWireType(type)) || type is ITypeParameterSymbol;

    private static bool IsNumeric(ITypeSymbol type) => type.SpecialType is SpecialType.System_SByte or SpecialType.System_Byte or
        SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Int32 or SpecialType.System_UInt32 or
        SpecialType.System_Int64 or SpecialType.System_UInt64 or SpecialType.System_Char or SpecialType.System_IntPtr or
        SpecialType.System_UIntPtr or SpecialType.System_Single or SpecialType.System_Double or SpecialType.System_Decimal ||
        type.ToDisplayString() is "System.Int128" or "System.UInt128"; // HalfPrecisionGuardTests refuses the 16-bit float everywhere.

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

    private static readonly (string Member, string Set, int Count)[] SyntheticListed =
    [
        ("CuriousContraptions.Gpu.Probe.Listed(CuriousContraptions.Gpu.WorkshopTransportState)", "CuriousContraptions.Gpu.WorkshopTransportState", 1),
        ("CuriousContraptions.Gpu.Probe.Bit(int)", "CuriousContraptions.Gpu.SensorAxes", 1),
        ("CuriousContraptions.Gpu.Probe.F", "CuriousContraptions.Gpu.SensorAxes", 1),
        ("CuriousContraptions.Gpu.Probe.Rows(CuriousContraptions.Gpu.OrientationSensorPhase)", "CuriousContraptions.Gpu.OrientationSensorPhase", 1),
    ];

    private static SemanticFacts SyntheticFacts(params (string Path, string Source)[] probes)
    {
        var trees = SyntheticPrelude.Concat(probes.Select(probe => (probe.Path, Text: $"#nullable enable\nnamespace CuriousContraptions.Gpu;\nusing Wire = CuriousContraptions.Wire;\n{probe.Source}\n")))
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
