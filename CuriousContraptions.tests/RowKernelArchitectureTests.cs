using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CuriousContraptions.Tests;

/// <summary>Architecture guards of ENGINE-ROW-KERNEL (epics.md, story ENGINE-ROW-KERNEL, declaration order, no <c>double</c> and
/// <c>Rows/</c> scanned): the row assembly and kernel code lives in one directory, <c>CuriousContraptions.Simulation/Rows/</c>, under one
/// namespace, and is <c>f32</c> throughout (Physics Core §3.1, kernel postcondition 4).</summary>
public sealed class RowKernelArchitectureTests
{
    /// <summary>Every C# file of the layer directory, found by enumeration (a new layer file is covered with no list edit).</summary>
    internal static IReadOnlyList<string> LayerFiles()
    {
        var root = Path.Combine(twodog.Engine.ResolveProjectDir(), "CuriousContraptions.Simulation", "Rows");
        return [.. Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];
    }

    private static IEnumerable<(string File, SyntaxNode Root)> LayerSyntax() =>
        LayerFiles().Select(file => (file, CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot()));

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

    [Fact]
    public void TheLayerDirectoryHoldsTheRowKernel() =>
        Assert.Contains(LayerFiles(), file => Path.GetFileName(file) == "IslandKernel.cs");

    // Failure: layer code outside the one namespace the scans and the layer model name.
    [Fact]
    public void EveryLayerFileDeclaresTheRowsNamespace()
    {
        var wrong = LayerSyntax()
            .Where(file => !file.Root.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>()
                .Any(ns => ns.Name.ToString() == "CuriousContraptions.Simulation.Rows"))
            .Select(file => file.File).ToArray();
        Assert.True(wrong.Length == 0, "outside CuriousContraptions.Simulation.Rows: " + string.Join(", ", wrong));
    }

    // Failure: a double path in row assembly or the kernel (kernel postcondition 4: every row and solve runs in f32).
    [Fact]
    public void TheLayerCodeHasNoDouble()
    {
        var problems = LayerSyntax()
            .SelectMany(file => DoubleForms(file.Root).Select(form => $"{Path.GetFileName(file.File)}:{form.Line}: {form.Text}"))
            .ToArray();
        Assert.True(problems.Length == 0, string.Join(Environment.NewLine, problems));
    }

    // The guard can fail: a double keyword, a double literal and Math.Sqrt are each found (control: their f32 forms are not).
    [Theory]
    [InlineData("double x = 1;", true)]
    [InlineData("var x = 0.5;", true)]
    [InlineData("var x = Math.Sqrt(2f);", true)]
    [InlineData("var x = 0.5f;", false)]
    [InlineData("var x = MathF.Sqrt(2f);", false)]
    [InlineData("var x = Math.Max(1f, 2f);", false)]
    public void TheDoubleScanFindsDoubleForms(string statement, bool found) =>
        Assert.Equal(found, DoubleForms(CSharpSyntaxTree.ParseText($"class C {{ void M() {{ {statement} }} }}",
            cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken)).Any());
}
