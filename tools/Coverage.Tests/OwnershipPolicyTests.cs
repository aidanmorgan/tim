using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Ownership;
using Xunit;

namespace CuriousContraptions.CoverageTests;

/// <summary>The ownership policy names members of the game as texts, which no compiler checks.</summary>
public sealed class OwnershipPolicyTests
{
    /// <summary>Without this, a member that is renamed or deleted in the game leaves its name in the policy, and only a run of
    /// <c>Ownership --oracles .</c> by hand finds it. The names are looked up in the source alone: a declaration needs no references.</summary>
    [Fact]
    public void EveryMemberThatTheOwnershipPolicyNamesIsDeclaredInTheSource()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "CuriousContraptions.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        string[] built = ["bin", "obj", "node_modules"];
        // Folders with a leading dot are hidden, and an enumeration with options passes over them.
        var sources = Directory.EnumerateFiles(root.FullName, "*.cs", new EnumerationOptions { RecurseSubdirectories = true })
            .Where(path => !Path.GetRelativePath(root.FullName, path).Split(Path.DirectorySeparatorChar).Any(built.Contains))
            .Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path, cancellationToken: cancellation));
        var compilation = CSharpCompilation.Create("Source", sources);

        OwnershipPolicy.RequireDeclared(OwnershipPolicy.Expected.Keys
            .Where(member => !DocumentationCommentId.GetSymbolsForDeclarationId(member.Value, compilation).IsEmpty));
    }

    [Fact]
    public void AMemberThatIsNotDeclaredIsRefusedByName()
    {
        var missing = new MemberId("F:CuriousContraptions.MachineWorld._parts");

        var refusal = Assert.Throws<InvalidDataException>(() =>
            OwnershipPolicy.RequireDeclared(OwnershipPolicy.Expected.Keys.Where(member => member != missing)));

        Assert.Contains(missing.Value, refusal.Message, StringComparison.Ordinal);
    }
}
