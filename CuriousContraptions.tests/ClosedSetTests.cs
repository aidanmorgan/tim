using System.Text.RegularExpressions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>The one closed-set validity check, <see cref="ClosedSet.IsDefined{TEnum}(TEnum)"/> (ENGINE-SUPPLY-DEMAND run log E12; the
/// coordinator's ruling of 21 December 2026 under owner delegation). <see cref="Enum.IsDefined{TEnum}(TEnum)"/> kept its member table in
/// the enum type's weakly held runtime cache, so every full collection made the next tick and candidate check rebuild those caches
/// (about 250 B per enum type); <see cref="PostCollectionAllocationTests"/> holds the behaviour test. The check's own semantics are read
/// on test enums: exactly the declared members, as before.</summary>
public sealed partial class ClosedSetTests
{
    private enum Contiguous : uint { First, Second, Third }

    private enum Gapped : byte { Low = 1, High = 5 }

    [Flags]
    private enum Marks : byte { None = 0, Left = 1, Right = 2, Both = Left | Right, Top = 4 }

    // A contiguous set admits its members and refuses one past its largest member and the far end of its range.
    [Theory]
    [InlineData(0u, true)]
    [InlineData(2u, true)]
    [InlineData(3u, false)]
    [InlineData(uint.MaxValue, false)]
    public void AContiguousSetAdmitsExactlyItsMembers(uint raw, bool defined) =>
        Assert.Equal(defined, ClosedSet.IsDefined((Contiguous)raw));

    // A non-contiguous set refuses a value inside its gap as well as values outside it (failure: a range check between the extremes).
    [Theory]
    [InlineData(1, true)]
    [InlineData(5, true)]
    [InlineData(3, false)]
    [InlineData(0, false)]
    [InlineData(6, false)]
    public void AGappedSetRefusesAValueInsideItsGap(byte raw, bool defined) => Assert.Equal(defined, ClosedSet.IsDefined((Gapped)raw));

    // A [Flags] set admits only its declared members: Both is declared, Left | Top is not (failure: flag-combination semantics).
    [Theory]
    [InlineData(0, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    [InlineData(5, false)]
    [InlineData(7, false)]
    public void AFlagsSetAdmitsOnlyItsDeclaredMembers(byte raw, bool defined) => Assert.Equal(defined, ClosedSet.IsDefined((Marks)raw));

    // The by-name lookup admits exactly a declared member's name and yields that member (failure: a numeric, case-folded, padded or
    // comma-joined text read as a member, as Enum.Parse reads it). A refused name yields the default.
    [Theory]
    [InlineData("High", true, (byte)5)]
    [InlineData("Low", true, (byte)1)]
    [InlineData("5", false, (byte)0)]
    [InlineData("3", false, (byte)0)]
    [InlineData("high", false, (byte)0)]
    [InlineData(" High", false, (byte)0)]
    [InlineData("Low, High", false, (byte)0)]
    [InlineData("", false, (byte)0)]
    [InlineData(null, false, (byte)0)]
    public void TheByNameLookupAdmitsExactlyADeclaredName(string? name, bool found, byte member)
    {
        Assert.Equal(found, ClosedSet.TryParseName<Gapped>(name, out var value));
        Assert.Equal((Gapped)member, value);
    }

    // A [Flags] set's declared combination is a name; an undeclared combination's comma-joined text is not.
    [Theory]
    [InlineData("Both", true)]
    [InlineData("Left, Right", false)]
    [InlineData("Left, Top", false)]
    [InlineData("3", false)]
    public void AFlagsSetIsLookedUpOnlyByADeclaredName(string name, bool found) => Assert.Equal(found, ClosedSet.TryParseName<Marks>(name, out _));

    // The rule it replaces, over every value of the byte sets: the same verdict for each (failure: a value admitted or refused that
    // the replaced check refused or admitted).
    [Fact]
    public void ItRefusesExactlyWhatTheReplacedCheckRefused()
    {
        for (var raw = 0; raw <= byte.MaxValue; raw++)
        {
            Assert.Equal(Enum.IsDefined((Gapped)raw), ClosedSet.IsDefined((Gapped)raw));
            Assert.Equal(Enum.IsDefined((Marks)raw), ClosedSet.IsDefined((Marks)raw));
        }
    }

    [GeneratedRegex(@"\bEnum\s*\.\s*IsDefined\b")]
    private static partial Regex ReflectedCheck();

    private static IEnumerable<int> ReflectedCheckLines(string source)
    {
        // Comments are not code; their newlines are kept so the reported lines hold.
        var code = Regex.Replace(source, @"//[^\n]*|/\*[\s\S]*?\*/", comment => new string('\n', comment.Value.Count(c => c == '\n')));
        return ReflectedCheck().Matches(code).Select(match => code[..match.Index].Count(c => c == '\n') + 1);
    }

    /// <summary>Architecture guard: no production source under any shipping root (<see cref="ProductionSourceRoots"/>) calls
    /// <see cref="Enum.IsDefined{TEnum}(TEnum)"/>; every closed-set validity check goes through <see cref="ClosedSet"/> (one rule;
    /// failure: a check that rebuilds runtime caches after each collection). Its positive controls are the rows of
    /// <see cref="TheGuardFindsAReflectedCheckOnlyInCode"/>.</summary>
    [Fact]
    public void NoProductionSourceCallsEnumIsDefined()
    {
        var root = twodog.Engine.ResolveProjectDir();
        var files = ProductionSourceRoots.Directories
            .SelectMany(directory => Directory.EnumerateFiles(Path.Combine(root, directory), "*.cs", SearchOption.AllDirectories))
            .Where(path => !ProductionSourceRoots.IsBuildOutput(Path.GetRelativePath(root, path))).ToArray();
        Assert.Contains(files, path => path.EndsWith("WorkshopPhysicsEngine.cs", StringComparison.Ordinal)); // setup precondition
        var hits = files.SelectMany(path => ReflectedCheckLines(File.ReadAllText(path)).Select(line => $"{Path.GetRelativePath(root, path)}:{line}"))
            .ToArray();
        Assert.True(hits.Length == 0, "Enum.IsDefined in production: " + string.Join(", ", hits));
    }

    [Theory]
    [InlineData("if (!Enum.IsDefined(kind)) throw new ArgumentException();", true)]
    [InlineData("var ok = System.Enum.IsDefined<Kind>(kind);", true)]
    [InlineData("if (!ClosedSet.IsDefined(kind)) throw new ArgumentException();", false)]
    [InlineData("// Enum.IsDefined(kind) was the old check", false)]
    [InlineData("/* Enum.IsDefined(kind) */ var ok = true;", false)]
    public void TheGuardFindsAReflectedCheckOnlyInCode(string source, bool found) => Assert.Equal(found, ReflectedCheckLines(source).Any());
}
