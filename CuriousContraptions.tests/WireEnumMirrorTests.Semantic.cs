using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-CAPABILITY-INSTANCES D2 role verification by Roslyn's semantic model (B2a repair round 3, decided 22 Dec 2026 by
/// the coordinator under owner delegation: a library, not text patterns). Facts are read from the replayed production compiles
/// (<see cref="CSharpStaticGateTests.MatchingCompiles"/>: the real sources, references and defines, the PLAYTEST compiles included);
/// each rule is a pure function over those facts, so the controls run the same rule on synthetic compiles.</summary>
public sealed partial class WireEnumMirrorTests
{
    private const string WireNamespace = "CuriousContraptions.Wire";
    private const string BinaryPrimitivesType = "System.Buffers.Binary.BinaryPrimitives";
    private const string CanonicalBodyValuesFile = "CuriousContraptions.Abstractions/CanonicalBodyValues.cs";
    private static readonly string[] JavaScriptInterop =
        ["System.Runtime.InteropServices.JavaScript.JSImportAttribute", "System.Runtime.InteropServices.JavaScript.JSExportAttribute"];

    // The world readers: a Read… member of either reads the Simulation worker's world bytes.
    private static readonly string[] WorldReaders = ["CuriousContraptions.Gpu.PhysicsGpuAbi", "CuriousContraptions.Simulation.WorkshopPhysicsEngine"];

    private static readonly string[] CanonicalBodyCodecTypes =
    [
        "CuriousContraptions.Gpu.CanonicalBodyCodec", "CuriousContraptions.Gpu.ICanonicalBodyCodec", "CuriousContraptions.Runtime.CoreCanonicalBodyCodec",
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

    /// <summary>What production source binds, by repository-relative path; a file compiled by several compiles is the union.</summary>
    internal sealed class SemanticFacts
    {
        /// <summary>Every production path some compile bound.</summary>
        public HashSet<string> Files { get; } = new(StringComparer.Ordinal);
        /// <summary>Files that bind a generated wire type or call <c>BinaryPrimitives</c>.</summary>
        public HashSet<string> WireFiles { get; } = new(StringComparer.Ordinal);
        /// <summary>Member-level methods (by display string) whose body binds a generated wire type or calls <c>BinaryPrimitives</c>.</summary>
        public HashSet<string> WireMethods { get; } = new(StringComparer.Ordinal);
        /// <summary>Files that declare a JavaScript import or export.</summary>
        public HashSet<string> InteropFiles { get; } = new(StringComparer.Ordinal);
        /// <summary>Each method, constructor or property getter a file calls.</summary>
        public HashSet<(string Path, string Method)> Calls { get; } = [];
        /// <summary>Each conversion between a concrete production enum and an integer or a generated wire enum.</summary>
        public HashSet<(string Path, int Line, string Enum)> Crossings { get; } = [];
        /// <summary>Each method type parameter that its own body converts to or from an integer.</summary>
        public HashSet<(string Method, int Ordinal)> ConvertingParameters { get; } = [];
        /// <summary>A generic method passing its own type parameter on as another generic method's type argument.</summary>
        public HashSet<(string From, int FromOrdinal, string To, int ToOrdinal)> Forwards { get; } = [];
        /// <summary>Each concrete enum given as a generic method's type argument.</summary>
        public HashSet<(string Path, int Line, string Method, int Ordinal, string Enum)> TypeArguments { get; } = [];
        /// <summary>Each watched type a file binds, or whose member it calls.</summary>
        public HashSet<(string Path, int Line, string Type)> Bound { get; } = [];
        /// <summary>Each call of a world reader's Read… member.</summary>
        public HashSet<(string Path, int Line, string Member)> WorldReads { get; } = [];
    }

    [Fact]
    public void EveryCodecConversionIsOfASetThatMayCrossAnEncodedRecord()
    {
        var facts = CompiledProductionFacts();
        // Setup preconditions: the finite-work decoder is a codec file and its typed decode is seen; a file that touches no record is not.
        var scope = CodecScope(facts);
        Assert.Contains("engine/gpu/WorkshopWireFlatBuffers.Chambers.cs", scope);
        Assert.DoesNotContain("CuriousContraptions.Abstractions/ClosedSet.cs", scope);
        Assert.Contains(CodecConversions(facts), conversion => conversion is
            { Path: "engine/gpu/WorkshopWireFlatBuffers.Chambers.cs", Enum: "CuriousContraptions.Gpu.FiniteWorkRequestResult" });
        var roles = Roles();
        string[] failures = [.. CodecConversionFailures(facts, roles).Select(failure =>
            $"{failure.Path}:{failure.Line}: converts {failure.Enum} ({(roles.TryGetValue(failure.Enum, out var role) ? role.ToString() : "no role")}) to or from an integer")];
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
        Assert.Contains(facts.WorldReads, read => read.Path.StartsWith("CuriousContraptions.Simulation/", StringComparison.Ordinal));
        string[] leaks = [.. WorldAbiLeaks(facts, WorldAbiInternal.ToDictionary(name => name, name => declared[name], StringComparer.Ordinal))
            .Select(leak => $"{leak.Path}:{leak.Line}: {leak.What}")];
        Assert.True(leaks.Length == 0, string.Join(Environment.NewLine, leaks));
    }

    [Fact]
    public void TheCanonicalBodyCodecHasNoProductionCaller()
    {
        var facts = CompiledProductionFacts();
        // Setup precondition: the walk sees the codec's own adapter bind its interface.
        Assert.Contains(facts.Bound, bound => bound is
            { Path: "CuriousContraptions.Core/CoreCanonicalBodyCodec.cs", Type: "CuriousContraptions.Gpu.ICanonicalBodyCodec" });
        string[] callers = [.. CanonicalBodyCodecCallers(facts)];
        Assert.True(callers.Length == 0, string.Join(Environment.NewLine, callers));
    }

    [Theory]
    [InlineData("engine/gpu/Codec.cs", "object M(Wire.WireRootIdentifier root, uint v) => (GasInventoryPhase)v;", "GasInventoryPhase")]
    [InlineData("engine/gpu/Plain.cs", "object M(uint v) => (GasInventoryPhase)v;", null)]
    [InlineData("engine/gpu/Codec.cs", "object M(Wire.WireRootIdentifier root, uint v) => Helpers.ObservationEnum<GasInventoryPhase>(v);", "GasInventoryPhase")]
    [InlineData("engine/gpu/Codec.cs", "object M(Wire.WireRootIdentifier root) => (GasInventoryPhase)Helpers.Raw();", "GasInventoryPhase")]
    [InlineData("engine/gpu/Codec.cs", "object M(Wire.WireRootIdentifier root, uint v) { var raw = v; var phase = (GasInventoryPhase)raw; return phase; }", "GasInventoryPhase")]
    [InlineData("engine/gpu/Codec.cs", "object M(Wire.WireRootIdentifier root, uint v) => (GasInventoryPhase)(object)v;", "GasInventoryPhase")]
    [InlineData("engine/gpu/Codec.cs", "object M(Wire.WireRootIdentifier root, uint v) => Helpers.Forward<GasInventoryPhase>(v);", "GasInventoryPhase")]
    [InlineData("engine/gpu/Codec.cs", "uint? M(Wire.WireRootIdentifier root, GasInventoryPhase? p) => (uint?)p;", "GasInventoryPhase")]
    [InlineData("engine/gpu/Codec.cs", "int M(Wire.WireRootIdentifier root, GasInventoryPhase p) => System.Convert.ToInt32(p);", "GasInventoryPhase")]
    [InlineData("engine/gpu/Codec.cs", "object M(GasInventoryPhase p) => (Wire.WireRootIdentifier)p;", "GasInventoryPhase")]
    [InlineData("engine/gpu/Indirect.cs", "object M(System.ReadOnlySpan<byte> d) => (GasInventoryPhase)Bytes.Read(d);", "GasInventoryPhase")]
    [InlineData("engine/gpu/Direct.cs", "object M(System.ReadOnlySpan<byte> d) => (GasInventoryPhase)System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(d);", "GasInventoryPhase")]
    [InlineData("engine/gpu/Codec.cs", "object M(Wire.WireRootIdentifier root, uint v) => Helpers.ObservationEnum<FiniteWorkRequestResult>(v);", null)]
    [InlineData("engine/gpu/Codec.cs", "object M(Wire.WireRootIdentifier root, uint v) => (OrientationSensorPhase)v;", "OrientationSensorPhase")]
    [InlineData("engine/gpu/PhysicsGpuAbi.Probe.cs", "object M(Wire.WireRootIdentifier root, uint v) => (OrientationSensorPhase)v;", null)]
    [InlineData("engine/gpu/Codec.cs", "GasInventoryPhase M(Wire.WireRootIdentifier root) => 0;", null)]
    [InlineData("engine/gpu/Codec.cs", "int M(Wire.WireRootIdentifier root, WorkshopTransportState s) => (int)s;", "WorkshopTransportState")]
    [InlineData("engine/gpu/Codec.cs", "[System.Runtime.InteropServices.JavaScript.JSImport(\"status\")] static int Status() => 0;\n" +
        "WorkshopTransportState M(Wire.WireRootIdentifier root) => (WorkshopTransportState)Status();", null)]
    [InlineData("CuriousContraptions.Simulation/Codec.cs", "int M(Wire.WireRootIdentifier root, ContactRowKind k) => (int)k;", null)]
    [InlineData("engine/gpu/Codec.cs", "int M(Wire.WireRootIdentifier root, ContactRowKind k) => (int)k;", "ContactRowKind")]
    public void ACodecFileConvertsOnlyASetWhoseRoleLetsItCross(string path, string member, string? refused)
    {
        var facts = SyntheticFacts(path, member);
        (string, string)[] expected = refused is null ? [] : [(path, "CuriousContraptions.Gpu." + refused)];
        Assert.Equal(expected, CodecConversionFailures(facts, SyntheticRoles).Select(failure => (failure.Path, failure.Enum)));
    }

    [Theory]
    [InlineData("engine/gpu/Reader.cs", "object M(System.ReadOnlySpan<byte> d) { var r = PhysicsGpuAbi.ReadOrientationSensor(d, 0); return r.Phase; }",
        "binds CuriousContraptions.Gpu.OrientationSensorPhase|calls CuriousContraptions.Gpu.PhysicsGpuAbi.ReadOrientationSensor")]
    [InlineData("tools/PhysicsGpuAbi.cs", "object M(System.ReadOnlySpan<byte> d) { var r = PhysicsGpuAbi.ReadOrientationSensor(d, 0); return r.Phase; }",
        "binds CuriousContraptions.Gpu.OrientationSensorPhase|calls CuriousContraptions.Gpu.PhysicsGpuAbi.ReadOrientationSensor")]
    [InlineData("engine/gpu/Reader.cs", "object M() => OrientationSensorPhase.Armed;", "binds CuriousContraptions.Gpu.OrientationSensorPhase")]
    [InlineData("CuriousContraptions.Simulation/Reader.cs", "object M(System.ReadOnlySpan<byte> d) { var r = PhysicsGpuAbi.ReadOrientationSensor(d, 0); return r.Phase; }", "")]
    [InlineData("engine/gpu/PhysicsGpuAbi.Reader.cs", "object M(System.ReadOnlySpan<byte> d) { var r = PhysicsGpuAbi.ReadOrientationSensor(d, 0); return r.Phase; }", "")]
    [InlineData("engine/gpu/ActivationNetwork.cs", "object M() => OrientationSensorPhase.Armed;", "")]
    [InlineData("engine/gpu/Reader.cs", "// OrientationSensorPhase PhysicsGpuAbi.ReadOrientationSensor\n string S = \"OrientationSensorPhase\";", "")]
    public void AWorldAbiInternalSetOrWorldReadOutsideTheSimulationWorkerIsALeak(string path, string member, string expected)
    {
        var leaks = WorldAbiLeaks(SyntheticFacts(path, member), new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["CuriousContraptions.Gpu.OrientationSensorPhase"] = "CuriousContraptions.Abstractions/Sets.cs",
        }).ToArray();
        Assert.All(leaks, leak => Assert.Equal(path, leak.Path));
        Assert.Equal(expected.Split('|', StringSplitOptions.RemoveEmptyEntries), leaks.Select(leak => leak.What).Distinct().Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("engine/gpu/X.cs", "byte[] M(IRuntimeCodecs c, CanonicalBody b) => c.Bodies.Encode(b);", true)]
    [InlineData("engine/gpu/X.cs", "object M(IRuntimeCodecs c) { var codec = c.Bodies; return codec; }", true)]
    [InlineData("engine/gpu/X.cs", "object M(byte[] d) => CanonicalBodyCodec.Decode(d);", true)]
    [InlineData("engine/gpu/X.cs", "byte[] M(CanonicalBody b) => b.Encode();", true)]
    [InlineData("engine/gpu/X.cs", "object M() => CellScale.Metres;", true)]
    [InlineData("CuriousContraptions.Core/CoreCanonicalBodyCodec.cs", "object M(byte[] d) => CanonicalBodyCodec.Decode(d);", false)]
    [InlineData("engine/gpu/X.cs", "int M(int[] r) => r.Length; // CanonicalBodyCodec.Decode", false)]
    public void ACallOfTheCanonicalBodyCodecOutsideItsOwnFilesIsAProductionCaller(string path, string member, bool caller)
    {
        string[] callers = [.. CanonicalBodyCodecCallers(SyntheticFacts(path, member))];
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

    /// <summary>Codec scope: a file that binds a generated wire type or calls <c>BinaryPrimitives</c>, or calls a member-level method
    /// whose body does either.</summary>
    internal static HashSet<string> CodecScope(SemanticFacts facts) =>
        new(facts.WireFiles.Concat(facts.Calls.Where(call => facts.WireMethods.Contains(call.Method)).Select(call => call.Path)), StringComparer.Ordinal);

    /// <summary>Each enum-integer conversion in a codec-scope file: a conversion of a concrete enum (explicit, nullable, through
    /// <c>object</c>, by <c>Convert</c>, <c>Enum.ToObject</c> or <c>Unsafe</c>, whatever the operand), and each concrete enum given as
    /// the type argument of a generic method whose body converts that type parameter, directly or by passing it on.</summary>
    internal static IEnumerable<(string Path, int Line, string Enum)> CodecConversions(SemanticFacts facts)
    {
        var converting = facts.ConvertingParameters.ToHashSet();
        for (var grew = true; grew;)
        {
            grew = false;
            foreach (var forward in facts.Forwards)
                if (converting.Contains((forward.To, forward.ToOrdinal)) && converting.Add((forward.From, forward.FromOrdinal))) grew = true;
        }
        var scope = CodecScope(facts);
        return facts.Crossings
            .Concat(facts.TypeArguments.Where(argument => converting.Contains((argument.Method, argument.Ordinal)))
                .Select(argument => (argument.Path, argument.Line, argument.Enum)))
            .Where(conversion => scope.Contains(conversion.Path)).Distinct()
            .OrderBy(conversion => conversion.Path, StringComparer.Ordinal).ThenBy(conversion => conversion.Line)
            .ThenBy(conversion => conversion.Enum, StringComparer.Ordinal);
    }

    /// <summary>Each codec conversion of a set that may not cross an encoded record: only a Paired, DeletedByG3 or TestOnlyCodec set
    /// may; a WorldAbiInternal set only inside the world ABI files; a CodecLocal set only inside the Simulation project; a
    /// MirroredToTypeScript set only in a file that declares a JavaScript import or export, the interop call its integer crosses.</summary>
    internal static IEnumerable<(string Path, int Line, string Enum)> CodecConversionFailures(SemanticFacts facts, IReadOnlyDictionary<string, WireRole> roles) =>
        CodecConversions(facts).Where(conversion => !(roles.TryGetValue(conversion.Enum, out var role) && role switch
        {
            WireRole.Paired or WireRole.DeletedByG3 or WireRole.TestOnlyCodec => true,
            WireRole.WorldAbiInternal => WorldAbiFile(conversion.Path),
            WireRole.CodecLocal => conversion.Path.StartsWith("CuriousContraptions.Simulation/", StringComparison.Ordinal),
            WireRole.MirroredToTypeScript => facts.InteropFiles.Contains(conversion.Path),
            _ => false,
        }));

    /// <summary>Each binding of a world ABI set (outside its declaring file) and each call of a world reader's Read… member, outside
    /// the Simulation project, the engine/gpu world ABI codec files and the named Simulation-worker consumers.</summary>
    internal static IEnumerable<(string Path, int Line, string What)> WorldAbiLeaks(SemanticFacts facts, IReadOnlyDictionary<string, string> sets) =>
        facts.Bound.Where(bound => sets.TryGetValue(bound.Type, out var declaring) && bound.Path != declaring && !WorldAbiFile(bound.Path))
            .Select(bound => (bound.Path, bound.Line, What: "binds " + bound.Type))
            .Concat(facts.WorldReads.Where(read => !WorldAbiFile(read.Path)).Select(read => (read.Path, read.Line, What: "calls " + read.Member)))
            .Distinct().OrderBy(leak => leak.Path, StringComparer.Ordinal).ThenBy(leak => leak.Line).ThenBy(leak => leak.What, StringComparer.Ordinal);

    private static bool WorldAbiFile(string path) =>
        path.StartsWith("CuriousContraptions.Simulation/", StringComparison.Ordinal) || WorldAbiConsumers.Contains(path) ||
        (path.StartsWith("engine/gpu/PhysicsGpuAbi", StringComparison.Ordinal) && path.IndexOf('/', "engine/gpu/".Length) < 0);

    /// <summary>Each binding of the canonical body codec, its interface, its adapter or one of its sets, or call of one of their
    /// members, outside the codec's own files and the sets' declaration.</summary>
    internal static IEnumerable<string> CanonicalBodyCodecCallers(SemanticFacts facts) =>
        facts.Bound.Where(bound => (CanonicalBodyCodecTypes.Contains(bound.Type) || TestOnlyCodec.Contains(bound.Type)) &&
                !CanonicalBodyCodecFiles.Contains(bound.Path) && bound.Path != CanonicalBodyValuesFile)
            .Select(bound => $"{bound.Path}:{bound.Line}: {bound.Type}").Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);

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
                if (node is MethodDeclarationSyntax method && model.GetDeclaredSymbol(method) is { } declared &&
                    declared.GetAttributes().Any(attribute => JavaScriptInterop.Contains(attribute.AttributeClass?.ToDisplayString())))
                    facts.InteropFiles.Add(path);
                foreach (var type in WireSchemaGuards.BoundTypes(model, node))
                {
                    var name = type.OriginalDefinition.ToDisplayString();
                    if (IsWireType(type) || name == BinaryPrimitivesType) TouchesWire(facts, model, path, node);
                    if (watched.Contains(name)) facts.Bound.Add((path, Line(node), name));
                }
                if (node is ForEachStatementSyntax loop && model.GetForEachStatementInfo(loop) is { ElementConversion.IsExplicit: true } loopInfo &&
                    model.GetDeclaredSymbol(loop) is { } local)
                    Crossing(facts, path, Line(node), loopInfo.ElementType, local.Type);
                if (node is not ExpressionSyntax || model.GetOperation(node) is not { } operation) continue;
                // An implicit conversion has its operand's syntax, so it is reached as that operand's parent.
                foreach (var candidate in new[] { operation, operation.Parent })
                    if (candidate is not null && inspected.Add(candidate)) Inspect(facts, model, path, candidate, watched);
            }
        }
    }

    private static void Inspect(SemanticFacts facts, SemanticModel model, string path, IOperation operation, IReadOnlySet<string> watched)
    {
        var line = Line(operation.Syntax);
        switch (operation)
        {
            // The literal 0's implicit enumeration conversion selects the default member, not a numbered one.
            case IConversionOperation conversion when !conversion.Conversion.IsIdentity &&
                !(conversion.GetConversion() is { IsImplicit: true, IsEnumeration: true }):
                Crossing(facts, path, line, conversion.Operand.Type, conversion.Type);
                Crossing(facts, path, line, Innermost(conversion.Operand).Type, conversion.Type);
                break;
            case IObjectCreationOperation { Constructor: { } constructor }:
                facts.Calls.Add((path, Key(constructor)));
                break;
            case IPropertyReferenceOperation { Property.GetMethod: { } getter }:
                facts.Calls.Add((path, Key(getter)));
                break;
            case IInvocationOperation invocation:
                var target = invocation.TargetMethod.ReducedFrom ?? invocation.TargetMethod;
                var owner = target.ContainingType.OriginalDefinition.ToDisplayString();
                facts.Calls.Add((path, Key(target)));
                if (owner == BinaryPrimitivesType) TouchesWire(facts, model, path, operation.Syntax);
                if (watched.Contains(owner)) facts.Bound.Add((path, line, owner));
                if (WorldReaders.Contains(owner) && target.Name.StartsWith("Read", StringComparison.Ordinal))
                    facts.WorldReads.Add((path, line, $"{owner}.{target.Name}"));
                NumericApi(facts, path, line, invocation, invocation.TargetMethod, owner);
                for (var ordinal = 0; ordinal < invocation.TargetMethod.TypeArguments.Length; ordinal++)
                    switch (invocation.TargetMethod.TypeArguments[ordinal])
                    {
                        case ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Method, DeclaringMethod: { } declaring } parameter:
                            facts.Forwards.Add((Key(declaring), parameter.Ordinal, Key(target), ordinal));
                            break;
                        case { TypeKind: TypeKind.Enum } argument:
                            facts.TypeArguments.Add((path, line, Key(target), ordinal, argument.OriginalDefinition.ToDisplayString()));
                            break;
                    }
                break;
        }
    }

    // The library calls that turn an enum into a number or back: Enum.ToObject(typeof(T), n), Convert.To<integer>(value) and
    // Unsafe.As or BitCast between an enum and an integer.
    private static void NumericApi(SemanticFacts facts, string path, int line, IInvocationOperation invocation, IMethodSymbol target, string owner)
    {
        switch (owner)
        {
            case "System.Enum" when target.Name == "ToObject" && invocation.Arguments.Length > 0 && invocation.Arguments[0].Value is ITypeOfOperation typeOf:
                Subject(facts, path, line, typeOf.TypeOperand);
                break;
            case "System.Convert" when IsIntegral(target.ReturnType) && invocation.Arguments.Length > 0 &&
                Innermost(invocation.Arguments[0].Value).Type is { } source && EnumLike(Unwrap(source)):
                Subject(facts, path, line, Unwrap(source));
                break;
            case "System.Runtime.CompilerServices.Unsafe" when target.Name is "As" or "BitCast" && target.TypeArguments.Length == 2:
                Crossing(facts, path, line, target.TypeArguments[0], target.TypeArguments[1]);
                break;
        }
    }

    // A conversion between an enum (or an enum-constrained method type parameter) that is not a generated wire enum, and an integer or
    // a generated wire enum.
    private static void Crossing(SemanticFacts facts, string path, int line, ITypeSymbol? from, ITypeSymbol? to)
    {
        if (from is null || to is null) return;
        var (a, b) = (Unwrap(from), Unwrap(to));
        if (EnumLike(a) && !IsWireType(a) && (IsIntegral(b) || IsWireEnum(b))) Subject(facts, path, line, a);
        else if (EnumLike(b) && !IsWireType(b) && (IsIntegral(a) || IsWireEnum(a))) Subject(facts, path, line, b);
    }

    // A concrete enum is a crossing at this line; a method type parameter makes its method a converting helper for that ordinal.
    // A type-level type parameter is not followed: no production generic type converts its enum argument into a record.
    private static void Subject(SemanticFacts facts, string path, int line, ITypeSymbol type)
    {
        if (type is ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Method, DeclaringMethod: { } method } parameter)
            facts.ConvertingParameters.Add((Key(method), parameter.Ordinal));
        else if (type.TypeKind == TypeKind.Enum) facts.Crossings.Add((path, line, type.OriginalDefinition.ToDisplayString()));
    }

    private static void TouchesWire(SemanticFacts facts, SemanticModel model, string path, SyntaxNode node)
    {
        facts.WireFiles.Add(path);
        if (EnclosingMember(model, node) is { } member) facts.WireMethods.Add(Key(member));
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

    private static bool IsWireType(ITypeSymbol type) => type.ContainingNamespace?.ToDisplayString() == WireNamespace;

    private static bool IsWireEnum(ITypeSymbol type) => type.TypeKind == TypeKind.Enum && IsWireType(type);

    private static int Line(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

    // Synthetic compiles for the controls: the probe file plus stand-ins at the real paths of the sets, helpers and codecs it uses,
    // against the real generated wire assembly.
    private static readonly (string Path, string Text)[] SyntheticPrelude =
    [
        ("CuriousContraptions.Abstractions/Sets.cs", "namespace CuriousContraptions.Gpu; public enum GasInventoryPhase : uint { Charged, Empty } " +
            "public enum FiniteWorkRequestResult : byte { Accepted, Refused } public enum OrientationSensorPhase : uint { Armed, Fired } " +
            "public enum WorkshopTransportState { Ready, Backpressure } public enum ContactRowKind { Trigger, Work }"),
        ("engine/gpu/Helpers.cs", "namespace CuriousContraptions.Gpu; public static class Helpers { public static uint Raw() => 1; " +
            "public static T ObservationEnum<T>(uint value) where T : struct, System.Enum => (T)System.Enum.ToObject(typeof(T), value); " +
            "public static T Forward<T>(uint value) where T : struct, System.Enum => ObservationEnum<T>(value); }"),
        ("engine/gpu/Bytes.cs", "namespace CuriousContraptions.Gpu; public static class Bytes { " +
            "public static uint Read(System.ReadOnlySpan<byte> data) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data); }"),
        ("engine/gpu/PhysicsGpuAbi.cs", "namespace CuriousContraptions.Gpu; public static class PhysicsGpuAbi { " +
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
        ["CuriousContraptions.Gpu.ContactRowKind"] = WireRole.CodecLocal,
    };

    private static SemanticFacts SyntheticFacts(string path, string member)
    {
        var probe = $"namespace CuriousContraptions.Gpu;\nusing Wire = CuriousContraptions.Wire;\nclass Probe\n{{\n{member}\n}}\n";
        var trees = SyntheticPrelude.Append((Path: path, Text: probe)).Select(file => CSharpSyntaxTree.ParseText(file.Text, path: file.Path)).ToArray();
        var compilation = CSharpCompilation.Create("WireRoles", trees, WireSchemaGuards.SyntheticReferences.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        // A probe that does not bind would bind no symbol, so a passing row would pass for nothing.
        Assert.Empty(compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Select(diagnostic => diagnostic.ToString()));
        var facts = new SemanticFacts();
        Collect(facts, compilation, tree => tree.FilePath, Watched);
        return facts;
    }
}
