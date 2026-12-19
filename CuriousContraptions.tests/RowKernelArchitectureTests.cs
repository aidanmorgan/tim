using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CuriousContraptions.Tests;

/// <summary>Architecture guard G2 of ENGINE-ROW-KERNEL (epics.md, story ENGINE-ROW-KERNEL, Architecture guards): the row assembly and
/// kernel code lives in one directory, <c>CuriousContraptions.Simulation/Rows/</c>, under one namespace, and is <c>f32</c> throughout
/// (Physics Core §3.1, kernel postcondition 4). Each guard carries its own positive control, a source text the scan must report.</summary>
public sealed class RowKernelArchitectureTests
{
    private const string RowsNamespace = "CuriousContraptions.Simulation.Rows";

    /// <summary>Every C# file of the layer directory, found by enumeration (a new layer file is covered with no list edit).</summary>
    internal static IReadOnlyList<string> LayerFiles()
    {
        var root = Path.Combine(twodog.Engine.ResolveProjectDir(), "CuriousContraptions.Simulation", "Rows");
        return [.. Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];
    }

    private static SyntaxNode Parse(string source) =>
        CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken)
            .GetRoot(TestContext.Current.CancellationToken);

    private static IEnumerable<(string File, SyntaxNode Root)> LayerSyntax() =>
        LayerFiles().Select(file => (file, Parse(File.ReadAllText(file))));

    /// <summary>The files of <paramref name="files"/> that declare no <see cref="RowsNamespace"/> namespace.</summary>
    private static string[] OutsideTheRowsNamespace(IEnumerable<(string File, SyntaxNode Root)> files) =>
        [.. files.Where(file => !file.Root.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>()
                .Any(ns => ns.Name.ToString() == RowsNamespace))
            .Select(file => file.File)];

    private static readonly HashSet<string> DoubleMath = ["Sqrt", "Pow", "Exp", "Log", "Log10", "Sin", "Cos", "Tan", "Atan", "Atan2",
        "Asin", "Acos", "Cbrt", "Round", "Floor", "Ceiling", "Truncate", "PI", "E", "Tau"];

    /// <summary>Every double form in <paramref name="root"/>: the double keyword and the Double type, a real literal without the f
    /// suffix (a double constant), and the Math members that compute in double.</summary>
    private static IEnumerable<(int Line, string Text)> DoubleForms(SyntaxNode root)
    {
        static int Line(Location location) => location.GetLineSpan().StartLinePosition.Line + 1;
        foreach (var token in root.DescendantTokens())
            if (token.IsKind(SyntaxKind.DoubleKeyword) || (token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == "Double") ||
                (token.IsKind(SyntaxKind.NumericLiteralToken) && token.Value is double))
                yield return (Line(token.GetLocation()), token.Text);
        foreach (var access in root.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
            if (access.Expression.ToString() is "Math" or "System.Math" && DoubleMath.Contains(access.Name.Identifier.ValueText))
                yield return (Line(access.GetLocation()), access.ToString());
    }

    // Guard G2, namespace half. Failure: layer code outside the one namespace the scans and the layer model name. Positive control: a
    // source text declaring another namespace is reported, and one declaring the rows namespace is not.
    [Fact]
    public void GuardG2EveryLayerFileDeclaresTheRowsNamespace()
    {
        Assert.Equal("other.cs", Assert.Single(OutsideTheRowsNamespace([("other.cs", Parse("namespace CuriousContraptions.Simulation; class C { }")),
            ("rows.cs", Parse($"namespace {RowsNamespace}; class C {{ }}"))])));
        var wrong = OutsideTheRowsNamespace(LayerSyntax());
        Assert.True(wrong.Length == 0, $"outside {RowsNamespace}: " + string.Join(", ", wrong));
    }

    // Guard G2, f32 half. Failure: a double path in row assembly or the kernel (kernel postcondition 4: every row and solve runs in
    // f32). Precondition: the scanned directory holds the row kernel (IslandKernel.cs), so an empty or moved directory cannot pass.
    // Positive controls: a double keyword, a double literal and Math.Sqrt are each found; their f32 forms and Math.Max on floats are not.
    [Fact]
    public void GuardG2TheLayerCodeHasNoDouble()
    {
        static bool Found(string statement) => DoubleForms(Parse($"class C {{ void M() {{ {statement} }} }}")).Any();
        Assert.True(Found("double x = 1;"), "the scan missed a double keyword");
        Assert.True(Found("var x = 0.5;"), "the scan missed a double literal");
        Assert.True(Found("var x = Math.Sqrt(2f);"), "the scan missed Math.Sqrt");
        Assert.False(Found("var x = 0.5f;"), "the scan reported an f32 literal");
        Assert.False(Found("var x = MathF.Sqrt(2f);"), "the scan reported MathF.Sqrt");
        Assert.False(Found("var x = Math.Max(1f, 2f);"), "the scan reported Math.Max on floats");
        Assert.Contains(LayerFiles(), file => Path.GetFileName(file) == "IslandKernel.cs");
        var problems = LayerSyntax()
            .SelectMany(file => DoubleForms(file.Root).Select(form => $"{Path.GetFileName(file.File)}:{form.Line}: {form.Text}"))
            .ToArray();
        Assert.True(problems.Length == 0, string.Join(Environment.NewLine, problems));
    }
}
