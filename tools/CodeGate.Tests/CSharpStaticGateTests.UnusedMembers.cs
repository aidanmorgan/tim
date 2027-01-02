using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CuriousContraptions.Tests;

/// <summary>
/// No member without a use (_bmad-output/implementation-artifacts/spec-csharp-quality-rules.md). IDE0051 and IDE0052 see one project and
/// private members only, and neither looks into a type with unsafe code. This reads every recorded compile, so a use in any project or any
/// configuration counts, a test's too. What only assigns to a field or an automatic property is no use of it, and neither is a member's use
/// of itself. A use of an implementation is one of the interface's member. There is no list of exceptions.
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
        "Add", "AppendFormatted", "AppendLiteral", "Current", "Deconstruct", "Dispose", "DisposeAsync", "GetAsyncEnumerator", "GetAwaiter",
        "GetEnumerator", "GetPinnableReference", "MoveNext", "MoveNextAsync", "PrintMembers",
    };

    /// <summary>The place of a planted source, which no file of the repository has.</summary>
    private const string PlantedSource = "Planted.cs";

    private static readonly Lazy<HashSet<string>> WrittenSources = new(() => [.. Files, PlantedSource]);

    /// <summary>A declared member, by the documentation id that it has in each compile that holds or refers to it.</summary>
    private sealed record DeclaredMember(string Id, string Place);

    [Fact]
    public async Task EveryMemberHasAUse()
    {
        var declared = new ConcurrentDictionary<string, DeclaredMember>(StringComparer.Ordinal);
        var used = new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);
        var runs = CscRuns.Value.Where(run => ProjectOf(run) != VendoredProject)
            .DistinctBy(run => string.Join('\n', [run.Project, .. run.Arguments, .. run.Sources]));
        await Parallel.ForEachAsync(runs, new ParallelOptions { MaxDegreeOfParallelism = ScoredAtOnce, CancellationToken = TestContext.Current.CancellationToken },
            (run, _) =>
            {
                CollectMembers(ReplayedAnalysis.WithGenerators(Replay(run)), declared, used);
                return ValueTask.CompletedTask;
            });
        Assert.NotEmpty(declared); // Otherwise no recorded path is one of the repository's files, and nothing was asked.
        AssertNone(Unused(declared, used));
    }

    private static IEnumerable<string> Unused(ConcurrentDictionary<string, DeclaredMember> declared, ConcurrentDictionary<string, bool> used) =>
        declared.Values.Where(member => !used.ContainsKey(member.Id)).OrderBy(member => member.Place, StringComparer.Ordinal)
            .Select(member => $"{member.Place}: {member.Id[2..]} has no use: delete it");

    private static void CollectMembers(CSharpCompilation compilation, ConcurrentDictionary<string, DeclaredMember> declared, ConcurrentDictionary<string, bool> used)
    {
        foreach (var tree in compilation.SyntaxTrees.Where(tree => !NamesEveryMember(tree)))
        {
            var model = compilation.GetSemanticModel(tree);
            // Not what a generator writes, wherever the replay puts it.
            var written = WrittenSources.Value.Contains(Relative(tree.FilePath));
            foreach (var node in tree.GetRoot().DescendantNodes())
            {
                if (node is SimpleNameSyntax name) CollectUse(model, name, used);
                else if (written && DeclaredBy(model, node) is { } member && NeedsAUse(member) && member.GetDocumentationCommentId() is { } id)
                    declared.TryAdd(id, new(id, $"{Relative(tree.FilePath)}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}"));
            }
        }
    }

    /// <summary>Godot's generators write a table of every member of each script, which is no use of one.</summary>
    private static bool NamesEveryMember(SyntaxTree tree) => tree.FilePath.Contains("Godot.SourceGenerators", StringComparison.Ordinal);

    private static ISymbol? DeclaredBy(SemanticModel model, SyntaxNode node) => node switch
    {
        MethodDeclarationSyntax or PropertyDeclarationSyntax or EventDeclarationSyntax => model.GetDeclaredSymbol(node),
        VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax } => model.GetDeclaredSymbol(node),
        _ => null,
    };

    private static bool NeedsAUse(ISymbol member) =>
        !member.IsOverride && !CalledByTheCompiler.Contains(member.Name) && !IsEntryPoint(member) && !IsImplementation(member) &&
        !member.GetAttributes().Any(attribute => CalledFromOutside.Contains(attribute.AttributeClass!.Name)) &&
        !IsReadAsAWhole(member);

    private static bool IsEntryPoint(ISymbol member) => member is IMethodSymbol { Name: "Main", IsStatic: true };

    private static bool IsImplementation(ISymbol member) => Promised(member).Any();

    /// <summary>The members of interfaces that this one implements.</summary>
    private static IEnumerable<ISymbol> Promised(ISymbol member) => member.ContainingType is not { TypeKind: TypeKind.Class or TypeKind.Struct } type
        ? []
        : type.AllInterfaces.SelectMany(promise => promise.GetMembers(member.Name[(member.Name.LastIndexOf('.') + 1)..]))
            .Where(promised => SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(promised), member))
            .Select(promised => promised.OriginalDefinition);

    /// <summary>State that is read without its name: a record's by its equality and its text, and that of a type with a declared layout by
    /// whoever reads its bytes.</summary>
    private static bool IsReadAsAWhole(ISymbol member) => !member.IsStatic && member is IFieldSymbol or IPropertySymbol &&
        (member.ContainingType.IsRecord || member.ContainingType.GetAttributes().Any(attribute => attribute.AttributeClass!.Name is "StructLayoutAttribute" or "InlineArrayAttribute"));

    private static void CollectUse(SemanticModel model, SimpleNameSyntax name, ConcurrentDictionary<string, bool> used)
    {
        var found = model.GetSymbolInfo(name);
        foreach (var symbol in found.Symbol is { } one ? [one] : found.CandidateSymbols)
        {
            if (symbol is not (IMethodSymbol or IPropertySymbol or IFieldSymbol or IEventSymbol)) continue;
            var member = Declaration(symbol);
            if (OnlyAssigns(name, member) || IsInside(name, member)) continue;
            for (var each = member; each is not null; each = Overridden(each))
                foreach (var reached in Promised(each).Prepend(each))
                    if (reached.GetDocumentationCommentId() is { } id) used.TryAdd(id, true);
        }
    }

    private static ISymbol Declaration(ISymbol symbol) => symbol is IMethodSymbol { ReducedFrom: { } extension } ? extension.OriginalDefinition : symbol.OriginalDefinition;

    private static ISymbol? Overridden(ISymbol member) => member switch
    {
        IMethodSymbol method => method.OverriddenMethod?.OriginalDefinition,
        IPropertySymbol property => property.OverriddenProperty?.OriginalDefinition,
        IEventSymbol @event => @event.OverriddenEvent?.OriginalDefinition,
        _ => null,
    };

    private static bool IsInside(SyntaxNode name, ISymbol member) => member.DeclaringSyntaxReferences
        .Any(declaration => declaration.SyntaxTree == name.SyntaxTree && declaration.Span.Contains(name.Span));

    /// <summary>Whether this name stands where a field, or a property without code of its own, gets a value that nothing there reads.</summary>
    private static bool OnlyAssigns(SimpleNameSyntax name, ISymbol member)
    {
        if (member is not (IFieldSymbol or IPropertySymbol) || (member is IPropertySymbol property && !IsAutomatic(property))) return false;
        ExpressionSyntax target = name.Parent is MemberAccessExpressionSyntax access && access.Name == name ? access : name;
        return target.Parent switch
        {
            AssignmentExpressionSyntax assignment when assignment.Left == target => assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)
                ? assignment.Parent is ExpressionStatementSyntax or InitializerExpressionSyntax
                : assignment.Parent is ExpressionStatementSyntax && !assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression),
            PostfixUnaryExpressionSyntax { Parent: ExpressionStatementSyntax } step => step.Operand == target,
            PrefixUnaryExpressionSyntax { Parent: ExpressionStatementSyntax } step => step.Operand == target,
            _ => false,
        };
    }

    private static bool IsAutomatic(IPropertySymbol property) => property.ContainingType.GetMembers().OfType<IFieldSymbol>()
        .Any(field => SymbolEqualityComparer.Default.Equals(field.AssociatedSymbol, property));

    // Each source is one program. A member that is named as unused is one that could be deleted with what assigns to it.
    [Theory]
    [InlineData("class A { public void Left() { } }", "A.Left")]
    [InlineData("class A { internal int Left => 1; }", "A.Left")]
    [InlineData("unsafe class A { int* p; static int Left(int x) { var s = stackalloc int[1]; return s[0] + x; } public int* Kept() => p; static void Main() => new A().Kept(); }", "A.Left(System.Int32)")]
    [InlineData("class A { public int Left; void Set(int x) { Left = x; Left += 1; Left++; } static void Main() => new A().Set(1); }", "A.Left")]
    [InlineData("class A { public int Left { get; set; } static void Main() => System.Console.WriteLine(new A { Left = 1 }.ToString()); }", "A.Left")]
    [InlineData("class A { public static int Left(int x) => x == 0 ? 0 : Left(x - 1); }", "A.Left(System.Int32)")]
    [InlineData("struct A { public float Left; static void Main() => System.Console.WriteLine(new A { Left = 1f }.ToString()); }", "A.Left")]
    [InlineData("class A { /// <summary><see cref=\"Left\"/></summary>\n public const int Left = 1; }", "A.Left")]
    [InlineData("interface I { void Left(); } class A : I { public void Left() { } }", "I.Left")]
    [InlineData("class A { public static event System.Action? Left; }", "A.Left")]
    public void AMemberWithoutAUseIsNamed(string source, string expected) => Assert.Equal([expected], UnusedIn(source));

    [Theory]
    [InlineData("class A { public int Kept; static void Main() => System.Console.WriteLine(new A { Kept = 1 }.Kept); }")]
    [InlineData("class A { int Kept; int Next() => ++Kept; static void Main() => new A().Next(); }")]
    [InlineData("class A { object? kept; object Get() { return kept ??= new(); } static void Main() => new A().Get(); }")]
    [InlineData("class A { int[] kept = []; void Grow() => System.Array.Resize(ref kept, 2); static void Main() => new A().Grow(); }")]
    [InlineData("class A { int Kept { set => System.Console.WriteLine(value); } static void Main() => new A().Kept = 1; }")]
    [InlineData("static class A { static int Kept(this int x) => x; static void Main() => System.Console.WriteLine(1.Kept()); }")]
    [InlineData("class A<T> { public static T? Kept; static class B { static void Main() => System.Console.WriteLine(A<int>.Kept); } }")]
    [InlineData("abstract class A { public abstract void Kept(); } class B : A { public override void Kept() { } static void Main() => new B().Kept(); }")]
    [InlineData("interface I { void Kept(); } class A : I { public void Kept() { } static void Main() => new A().Kept(); }")]
    [InlineData("interface I<T> { void Kept(T x); } class A : I<int> { public void Kept(int x) { } static void Main() => new A().Kept(1); }")]
    [InlineData("class A : System.IComparable { public int CompareTo(object? other) => 0; public override string ToString() => \"\"; }")]
    [InlineData("class A : System.IFormattable { string System.IFormattable.ToString(string? format, System.IFormatProvider? provider) => \"\"; }")]
    [InlineData("record A(int Kept) { public int Also { get; init; } }")]
    [InlineData("[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct A { public int Kept; }")]
    [InlineData("class A { void Kept(object? sender, System.EventArgs e) { } static void Main() => System.AppDomain.CurrentDomain.ProcessExit += new A().Kept; }")]
    public void AMemberWithAUseIsNot(string source) => Assert.Empty(UnusedIn(source));

    /// <summary>The members without a use when this source stands in place of those of a small recorded program.</summary>
    private static string[] UnusedIn(string source)
    {
        var compile = Replay(CscRuns.Value.First(run => ProjectOf(run) == "tools/anvil/CheckStagedTests.cs.csproj"));
        var tree = CSharpSyntaxTree.ParseText(source, compile.Arguments.ParseOptions, Path.Combine(Root, PlantedSource), cancellationToken: TestContext.Current.CancellationToken);
        var compilation = compile.Compilation.RemoveAllSyntaxTrees().AddSyntaxTrees(tree);
        compilation = compilation.WithOptions(compilation.Options.WithOutputKind(OutputKind.DynamicallyLinkedLibrary).WithAllowUnsafe(true));
        Assert.Empty(compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.DefaultSeverity == DiagnosticSeverity.Error));
        var declared = new ConcurrentDictionary<string, DeclaredMember>(StringComparer.Ordinal);
        var used = new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);
        CollectMembers(compilation, declared, used);
        return [.. declared.Keys.Where(id => !used.ContainsKey(id)).Select(id => id[2..]).Order(StringComparer.Ordinal)];
    }
}
