using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CuriousContraptions.Tests;

/// <summary>
/// No member without a use (_bmad-output/implementation-artifacts/spec-csharp-quality-rules.md). IDE0051 and IDE0052 see one project and
/// private members only, and neither looks into a type with unsafe code. This reads every recorded compile, so a use in any project or any
/// configuration counts, a test's too. What only assigns to a field or an automatic property is no use of it, and neither is a member's use
/// of itself. A use of an implementation is one of the interface's member. There is no list of exceptions.
/// Asked are methods, properties, fields and events. Not asked are constructors, indexers, operators, enum members and types, nor a method
/// that one of the patterns in <see cref="CalledByTheCompiler"/> can call. Add, Dispose and DisposeAsync are asked: a collection
/// initialiser, a using and a foreach use the one that the compiler binds. A collection expression counts as a use of every Add of its type,
/// because the compiler does not tell which one it binds.
/// </summary>
public sealed partial class CSharpStaticGateTests
{
    /// <summary>A member with one of these is called from outside the C# sources: by the page, by native code, by the runtime or by xUnit.</summary>
    private static readonly HashSet<string> CalledFromOutside = new(StringComparer.Ordinal)
    {
        "JSExportAttribute", "UnmanagedCallersOnlyAttribute", "ModuleInitializerAttribute", "FactAttribute", "TheoryAttribute",
    };

    /// <summary>The compiler itself calls a member with one of these names, for a statement that does not name it.</summary>
    private static readonly HashSet<string> CalledByTheCompiler = new(StringComparer.Ordinal)
    {
        "AppendFormatted", "AppendLiteral", "Current", "Deconstruct", "GetAsyncEnumerator", "GetAwaiter", "GetEnumerator",
        "GetPinnableReference", "MoveNext", "MoveNextAsync", "PrintMembers",
    };

    /// <summary>The places of planted sources, which no file of the repository has.</summary>
    private static readonly string[] PlantedSources = ["Planted.cs", "PlantedToo.cs"];

    private static readonly Lazy<HashSet<string>> WrittenSources = new(() => [.. Files, .. PlantedSources]);

    /// <summary>A member as every compile that holds or refers to it knows it. Two programs may each have a member with the same documentation
    /// id.</summary>
    private readonly record struct MemberKey(string Assembly, string Id);

    /// <summary>What all the compiles together declare and use.</summary>
    private sealed class MemberUses
    {
        /// <summary>Where a member that needs a use is declared. A source that several projects compile declares it in each of them.</summary>
        public ConcurrentDictionary<MemberKey, string> Declared { get; } = new();
        public ConcurrentDictionary<MemberKey, bool> Used { get; } = new();
        /// <summary>Which member implements which member of an interface. The class that says so may be one that only inherits the first.</summary>
        public ConcurrentDictionary<(MemberKey Implementation, MemberKey Promised), bool> Implements { get; } = new();

        /// <summary>The places and ids that no program uses.</summary>
        public IEnumerable<(string Place, string Id)> Unused()
        {
            var implementations = Implements.Keys.Select(pair => pair.Implementation).ToHashSet();
            var reached = Used.Keys.Concat(Implements.Keys.Where(pair => Used.ContainsKey(pair.Implementation)).Select(pair => pair.Promised)).ToHashSet();
            return Declared.GroupBy(member => (Place: member.Value, member.Key.Id))
                .Where(copies => !copies.Any(copy => reached.Contains(copy.Key) || implementations.Contains(copy.Key)))
                .Select(copies => copies.Key).OrderBy(member => member.Place, StringComparer.Ordinal).ThenBy(member => member.Id, StringComparer.Ordinal);
        }
    }

    [Fact]
    public async Task EveryMemberHasAUse()
    {
        var uses = new MemberUses();
        var runs = CscRuns.Value.Where(run => ProjectOf(run) != VendoredProject)
            .DistinctBy(run => string.Join('\n', [run.Project, .. run.Arguments, .. run.Sources]));
        await Parallel.ForEachAsync(runs, new ParallelOptions { MaxDegreeOfParallelism = ScoredAtOnce, CancellationToken = TestContext.Current.CancellationToken },
            (run, _) =>
            {
                CollectMembers(ReplayedAnalysis.WithGenerators(Replay(run)), uses);
                return ValueTask.CompletedTask;
            });
        Assert.NotEmpty(uses.Declared); // Otherwise no recorded path is one of the repository's files, and nothing was asked.
        AssertNone(uses.Unused().Select(member => $"{member.Place}: {member.Id[2..]} has no use: delete it"));
    }

    private static void CollectMembers(CSharpCompilation compilation, MemberUses uses)
    {
        foreach (var tree in compilation.SyntaxTrees.Where(tree => !NamesEveryMember(tree)))
        {
            var model = compilation.GetSemanticModel(tree);
            // Not what a generator writes, wherever the replay puts it.
            var written = WrittenSources.Value.Contains(Relative(tree.FilePath));
            foreach (var node in tree.GetRoot().DescendantNodes())
            {
                if (node is TypeDeclarationSyntax && model.GetDeclaredSymbol(node) is INamedTypeSymbol type) CollectImplementations(type, uses);
                foreach (var member in UsedBy(model, node)) CollectUse(node, member, uses);
                if (written && DeclaredBy(model, node) is { } declared && NeedsAUse(declared) && KeyOf(declared) is { } key)
                    uses.Declared.TryAdd(key, $"{Relative(tree.FilePath)}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}");
            }
        }
    }

    /// <summary>Godot's generators write a table of every member of each script, which is no use of one.</summary>
    private static bool NamesEveryMember(SyntaxTree tree) => tree.FilePath.Contains("Godot.SourceGenerators", StringComparison.Ordinal);

    private static MemberKey? KeyOf(ISymbol member) => member.GetDocumentationCommentId() is { } id ? new(member.ContainingAssembly.Name, id) : null;

    private static ISymbol? DeclaredBy(SemanticModel model, SyntaxNode node) => node switch
    {
        MethodDeclarationSyntax or PropertyDeclarationSyntax or EventDeclarationSyntax => model.GetDeclaredSymbol(node),
        VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax } => model.GetDeclaredSymbol(node),
        _ => null,
    };

    /// <summary>Whether it has to be used by name. What implements an interface's member needs no use of its own; that is known only when
    /// every type has been read (<see cref="MemberUses.Implements"/>).</summary>
    private static bool NeedsAUse(ISymbol member) =>
        !member.IsOverride && !CalledByTheCompiler.Contains(member.Name) && !IsEntryPoint(member) &&
        !member.GetAttributes().Any(attribute => CalledFromOutside.Contains(attribute.AttributeClass!.Name)) &&
        !IsReadAsAWhole(member);

    private static bool IsEntryPoint(ISymbol member) => member is IMethodSymbol { Name: "Main", IsStatic: true };

    /// <summary>A class may keep the promise of an interface with a member that it inherits from a class that does not know the interface.</summary>
    private static void CollectImplementations(INamedTypeSymbol type, MemberUses uses)
    {
        if (type.TypeKind is not (TypeKind.Class or TypeKind.Struct)) return;
        foreach (var promised in type.AllInterfaces.SelectMany(promise => promise.GetMembers()))
            // An interface's member with a body of its own is no implementation of itself.
            if (type.FindImplementationForInterfaceMember(promised) is { } implementation && !SymbolEqualityComparer.Default.Equals(implementation, promised) &&
                KeyOf(implementation.OriginalDefinition) is { } kept && KeyOf(promised.OriginalDefinition) is { } wanted)
                uses.Implements.TryAdd((kept, wanted), true);
    }

    /// <summary>State that is read without its name: a record's by its equality and its text, and that of a type with a declared layout by
    /// whoever reads its bytes.</summary>
    private static bool IsReadAsAWhole(ISymbol member) => !member.IsStatic && member is IFieldSymbol or IPropertySymbol &&
        (member.ContainingType.IsRecord || member.ContainingType.GetAttributes().Any(attribute => attribute.AttributeClass!.Name is "StructLayoutAttribute" or "InlineArrayAttribute"));

    /// <summary>The members that this piece of code names, or that it makes the compiler call without a name.</summary>
    private static IEnumerable<ISymbol> UsedBy(SemanticModel model, SyntaxNode node) => node switch
    {
        SimpleNameSyntax name => Named(model.GetSymbolInfo(name)).Where(member => !OnlyAssigns(model, name, Declaration(member))),
        InitializerExpressionSyntax { RawKind: (int)SyntaxKind.CollectionInitializerExpression } initialiser =>
            initialiser.Expressions.SelectMany(element => Named(model.GetCollectionInitializerSymbolInfo(element))),
        CollectionExpressionSyntax collection => Methods(model.GetTypeInfo(collection).ConvertedType, "Add"),
        UsingStatementSyntax { Expression: { } owned } statement => Disposal(model.GetTypeInfo(owned).Type, statement.AwaitKeyword),
        UsingStatementSyntax { Declaration: { } owned } statement => Disposal(model.GetTypeInfo(owned.Type).Type, statement.AwaitKeyword),
        LocalDeclarationStatementSyntax { UsingKeyword.RawKind: (int)SyntaxKind.UsingKeyword } owned =>
            Disposal(model.GetTypeInfo(owned.Declaration.Type).Type, owned.AwaitKeyword),
        CommonForEachStatementSyntax loop when model.GetForEachStatementInfo(loop).DisposeMethod is { } disposal => [disposal],
        _ => [],
    };

    private static ImmutableArray<ISymbol> Named(SymbolInfo found) => found.Symbol is { } one ? [one] : found.CandidateSymbols;

    /// <summary>The one that a using calls: of the type itself before that of a class it inherits from.</summary>
    private static IEnumerable<ISymbol> Disposal(ITypeSymbol? owned, SyntaxToken awaited) =>
        Methods(owned, awaited.IsKind(SyntaxKind.AwaitKeyword) ? "DisposeAsync" : "Dispose").Where(method => method is IMethodSymbol { Parameters.Length: 0 }).Take(1);

    private static IEnumerable<ISymbol> Methods(ITypeSymbol? type, string name)
    {
        for (var each = type; each is not null; each = each.BaseType)
            foreach (var method in each.GetMembers(name).OfType<IMethodSymbol>())
                yield return method;
    }

    private static void CollectUse(SyntaxNode place, ISymbol symbol, MemberUses uses)
    {
        if (symbol is not (IMethodSymbol or IPropertySymbol or IFieldSymbol or IEventSymbol)) return;
        var member = Declaration(symbol);
        if (IsInside(place, member)) return;
        for (var each = member; each is not null; each = Overridden(each))
            if (KeyOf(each) is { } key) uses.Used.TryAdd(key, true);
    }

    private static ISymbol Declaration(ISymbol symbol) => symbol is IMethodSymbol { ReducedFrom: { } extension } ? extension.OriginalDefinition : symbol.OriginalDefinition;

    private static ISymbol? Overridden(ISymbol member) => member switch
    {
        IMethodSymbol method => method.OverriddenMethod?.OriginalDefinition,
        IPropertySymbol property => property.OverriddenProperty?.OriginalDefinition,
        IEventSymbol @event => @event.OverriddenEvent?.OriginalDefinition,
        _ => null,
    };

    private static bool IsInside(SyntaxNode place, ISymbol member) => member.DeclaringSyntaxReferences
        .Any(declaration => declaration.SyntaxTree == place.SyntaxTree && declaration.Span.Contains(place.Span));

    /// <summary>Whether this name stands where a field, or a property without code of its own, gets a value that nothing there reads.</summary>
    private static bool OnlyAssigns(SemanticModel model, SimpleNameSyntax name, ISymbol member)
    {
        if (member is not (IFieldSymbol or IPropertySymbol) || (member is IPropertySymbol property && !IsAutomatic(property))) return false;
        var target = name.Parent switch
        {
            MemberAccessExpressionSyntax access when access.Name == name => access,
            MemberBindingExpressionSyntax binding => binding, // a?.Name
            _ => (ExpressionSyntax)name,
        };
        while (target.Parent is ArgumentSyntax { Parent: TupleExpressionSyntax several }) target = several;
        return target.Parent switch
        {
            AssignmentExpressionSyntax assignment when assignment.Left == target => assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)
                ? assignment.Parent is InitializerExpressionSyntax || IsStatement(model, assignment)
                : !assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression) && IsStatement(model, assignment),
            PostfixUnaryExpressionSyntax step => step.Operand == target && IsStatement(model, step),
            PrefixUnaryExpressionSyntax step => step.Operand == target && IsStatement(model, step),
            _ => false,
        };
    }

    /// <summary>Whether the value of this expression goes nowhere, also as the whole body of something that returns nothing.</summary>
    private static bool IsStatement(SemanticModel model, ExpressionSyntax expression) => expression.Parent switch
    {
        ExpressionStatementSyntax => true,
        ForStatementSyntax loop => loop.Condition != expression,
        ConditionalAccessExpressionSyntax whole when whole.WhenNotNull == expression => IsStatement(model, whole),
        ArrowExpressionClauseSyntax { Parent: { } owner } => ReturnsNothing(model.GetDeclaredSymbol(owner)),
        LambdaExpressionSyntax lambda => ReturnsNothing(model.GetSymbolInfo(lambda).Symbol),
        _ => false,
    };

    private static bool ReturnsNothing(ISymbol? code) => code is IMethodSymbol method &&
        (method.ReturnsVoid || (method.IsAsync && method.ReturnType is INamedTypeSymbol { IsGenericType: false }));

    private static bool IsAutomatic(IPropertySymbol property) => property.ContainingType.GetMembers().OfType<IFieldSymbol>()
        .Any(field => SymbolEqualityComparer.Default.Equals(field.AssociatedSymbol, property));

    // Each source is one program. A member that is named as unused is one that could be deleted with what assigns to it.
    [Theory]
    [InlineData("class A { public void Left() { } }", "A.Left")]
    [InlineData("class A { internal int Left => 1; }", "A.Left")]
    [InlineData("unsafe class A { int* p; static int Left(int x) { var s = stackalloc int[1]; return s[0] + x; } public int* Kept() => p; static void Main() => new A().Kept(); }", "A.Left(System.Int32)")]
    [InlineData("class A { public int Left; void Set(int x) { Left = x; Left += 1; Left++; } static void Main() => new A().Set(1); }", "A.Left")]
    [InlineData("class A { public int Left; void Set(int x) => Left = x; static void Main() => new A().Set(1); }", "A.Left")]
    [InlineData("class A { public int Left; void Step() => Left++; static void Main() => new A().Step(); }", "A.Left")]
    [InlineData("class A { public int Left; int Kept { set => Left = value; } static void Main() => new A().Kept = 1; }", "A.Left")]
    [InlineData("class A { public int Left; static void Main() { var a = new A(); System.Action set = () => a.Left = 1; set(); } }", "A.Left")]
    [InlineData("class A { public int Left; async System.Threading.Tasks.Task Set() => Left = await System.Threading.Tasks.Task.FromResult(1); static void Main() => new A().Set(); }", "A.Left")]
    [InlineData("class A { public int Left; static void Main() { var a = new A(); int b; (a.Left, b) = (1, 2); System.Console.WriteLine(b); } }", "A.Left")]
    [InlineData("class A { public int Left; static void Main() { var a = new A(); for (var i = 0; i < 2; i++, a.Left++) { } } }", "A.Left")]
    [InlineData("class A { public int Left { get; set; } static void Main() => System.Console.WriteLine(new A { Left = 1 }.ToString()); }", "A.Left")]
    [InlineData("class A { public static int Left(int x) => x == 0 ? 0 : Left(x - 1); }", "A.Left(System.Int32)")]
    [InlineData("struct A { public float Left; static void Main() => System.Console.WriteLine(new A { Left = 1f }.ToString()); }", "A.Left")]
    [InlineData("class A { /// <summary><see cref=\"Left\"/></summary>\n public const int Left = 1; }", "A.Left")]
    [InlineData("interface I { void Left(); } class A : I { public void Left() { } }", "I.Left")]
    [InlineData("interface I { void Left() { } } class A : I { }", "I.Left")]
    [InlineData("class A { public static event System.Action? Left; }", "A.Left")]
    [InlineData("class A { public void Add(int x) { } }", "A.Add(System.Int32)")]
    [InlineData("class A { public void Dispose() { } }", "A.Dispose")]
    [InlineData("class A { public void Dispose() { } public System.Threading.Tasks.ValueTask DisposeAsync() => default; static async System.Threading.Tasks.Task Main() { await using var a = new A(); } }", "A.Dispose")]
    [InlineData("ref struct A { public void Dispose() { } public System.Threading.Tasks.ValueTask DisposeAsync() => default; static void Main() { using var a = new A(); } }", "A.DisposeAsync")]
    [InlineData("class A { public int Left; static void Main() { A? a = new(); a?.Left = 1; } }", "A.Left")]
    [InlineData("class A { public int Left; A? next; static void Main() { A? a = new(); a?.next?.Left += 1; } }", "A.Left")]
    public void AMemberWithoutAUseIsNamed(string source, string expected) => Assert.Equal([expected], UnusedIn(source));

    [Theory]
    [InlineData("class A { public int Kept; static void Main() => System.Console.WriteLine(new A { Kept = 1 }.Kept); }")]
    [InlineData("class A { int Kept; int Next() => ++Kept; static void Main() => new A().Next(); }")]
    [InlineData("class A { int Kept; int Set(int x) => Kept = x; static void Main() => new A().Set(1); }")]
    [InlineData("class A { int Kept; static void Main() { var a = new A(); System.Func<int> set = () => a.Kept = 1; set(); } }")]
    [InlineData("class A { int Kept; static void Main() { A? a = new(); System.Console.WriteLine(a?.Kept = 1); } }")]
    [InlineData("class A { object? kept; object Get() { return kept ??= new(); } static void Main() => new A().Get(); }")]
    [InlineData("class A { int[] kept = []; void Grow() => System.Array.Resize(ref kept, 2); static void Main() => new A().Grow(); }")]
    [InlineData("class A { int Kept { set => System.Console.WriteLine(value); } static void Main() => new A().Kept = 1; }")]
    [InlineData("static class A { static int Kept(this int x) => x; static void Main() => System.Console.WriteLine(1.Kept()); }")]
    [InlineData("class A<T> { public static T? Kept; static class B { static void Main() => System.Console.WriteLine(A<int>.Kept); } }")]
    [InlineData("abstract class A { public abstract void Kept(); } class B : A { public override void Kept() { } static void Main() => new B().Kept(); }")]
    [InlineData("interface I { void Kept(); } class A : I { public void Kept() { } static void Main() => new A().Kept(); }")]
    [InlineData("interface I<T> { void Kept(T x); } class A : I<int> { public void Kept(int x) { } static void Main() => new A().Kept(1); }")]
    [InlineData("interface I { void Kept(); } class B { public void Kept() { } } class D : B, I { static void Main() { I i = new D(); i.Kept(); } }")]
    [InlineData("class A : System.IComparable { public int CompareTo(object? other) => 0; public override string ToString() => \"\"; }")]
    [InlineData("class A : System.IFormattable { string System.IFormattable.ToString(string? format, System.IFormatProvider? provider) => \"\"; }")]
    [InlineData("class A : System.IDisposable { public void Dispose() { } }")]
    [InlineData("ref struct A { public void Dispose() { } static void Main() { using var a = new A(); } }")]
    [InlineData("ref struct A { public void Dispose() { } static void Main() { using (new A()) { } } }")]
    [InlineData("class A : System.Collections.IEnumerable { public void Add(int x) { } public System.Collections.IEnumerator GetEnumerator() => throw new System.Exception(); static void Main() => System.Console.WriteLine(new A { 1 }); }")]
    [InlineData("class A : System.Collections.IEnumerable { public void Add(object x) { } public System.Collections.IEnumerator GetEnumerator() => throw new System.Exception(); static void Main() { A a = [1]; System.Console.WriteLine(a); } }")]
    [InlineData("record A(int Kept) { public int Also { get; init; } }")]
    [InlineData("[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct A { public int Kept; }")]
    [InlineData("class A { void Kept(object? sender, System.EventArgs e) { } static void Main() => System.AppDomain.CurrentDomain.ProcessExit += new A().Kept; }")]
    public void AMemberWithAUseIsNot(string source) => Assert.Empty(UnusedIn(source));

    private const string Used = "class A { public static int Member = 1; static void Main() => System.Console.WriteLine(Member); }";
    private const string NotUsed = "class A { public static int Member = 1; static void Main() { } }";

    /// <summary>Two programs may each have a class A. A use in one is no use in the other.</summary>
    [Fact]
    public void AMemberOfTheSameNameInAnotherProgramIsNoUse() =>
        Assert.Equal([(PlantedSources[1], "F:A.Member")], UnusedIn(("First", PlantedSources[0], Used), ("Second", PlantedSources[1], NotUsed)));

    /// <summary>One source that two programs compile is one member, so a use in one of them is enough.</summary>
    [Fact]
    public void AUseInOneProgramIsEnoughForASourceThatTwoCompile()
    {
        const string shared = "public class B { public static int Member = 1; }";
        const string user = "class A { static void Main() => System.Console.WriteLine(B.Member); }";
        var uses = new MemberUses();
        CollectMembers(Planted("First", (PlantedSources[0], shared)), uses);
        CollectMembers(Planted("Second", (PlantedSources[0], shared), (PlantedSources[1], user)), uses);
        Assert.Empty(uses.Unused());
    }

    private static string[] UnusedIn(string source) => [.. UnusedIn(("Planted", PlantedSources[0], source)).Select(member => member.Id[2..])];

    /// <summary>The members without a use in these programs of one source each.</summary>
    private static (string Place, string Id)[] UnusedIn(params (string Assembly, string Path, string Source)[] programs)
    {
        var uses = new MemberUses();
        foreach (var (assembly, path, source) in programs) CollectMembers(Planted(assembly, (path, source)), uses);
        return [.. uses.Unused().Select(member => (member.Place[..member.Place.LastIndexOf(':')], member.Id))];
    }

    /// <summary>These sources in place of those of a small recorded program.</summary>
    private static CSharpCompilation Planted(string assembly, params (string Path, string Source)[] sources)
    {
        var compile = Replay(CscRuns.Value.First(run => ProjectOf(run) == "tools/anvil/CheckStagedTests.cs.csproj"));
        var trees = sources.Select(source => CSharpSyntaxTree.ParseText(source.Source, compile.Arguments.ParseOptions, Path.Combine(Root, source.Path),
            cancellationToken: TestContext.Current.CancellationToken));
        var compilation = compile.Compilation.RemoveAllSyntaxTrees().AddSyntaxTrees(trees).WithAssemblyName(assembly);
        compilation = compilation.WithOptions(compilation.Options.WithOutputKind(OutputKind.DynamicallyLinkedLibrary).WithAllowUnsafe(true));
        Assert.Empty(compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.DefaultSeverity == DiagnosticSeverity.Error));
        return compilation;
    }
}
