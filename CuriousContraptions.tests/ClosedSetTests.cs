using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>The one closed-set validity check, <see cref="ClosedSet.IsDefined{TEnum}(TEnum)"/> (ENGINE-SUPPLY-DEMAND run log E12; the
/// coordinator's ruling of 21 December 2026 under owner delegation). <see cref="Enum.IsDefined{TEnum}(TEnum)"/> kept its member table in
/// the enum type's weakly held runtime cache, so every full collection made the next tick and candidate check rebuild those caches
/// (about 250 B per enum type), which the allocation guards read as a per-tick allocation after a collection. The check's own
/// semantics are read on test enums: exactly the declared members, as before.</summary>
public sealed partial class ClosedSetTests
{
    private static readonly LawMaterial Grip = new(.5f, .5f, 0f, 0f);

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

    /// <summary>A Run's tick and its candidate check, each measured right after a forced full blocking collection, allocate exactly
    /// what the same tick and check allocate in the steady state (failure: enum caches rebuilt after every collection, an allocation
    /// the Run pays again after each one). The scene is a static box and two spheres, one moving, stepped 0.5 s; the steady tick and
    /// check are the second of two measured ticks.</summary>
    [Fact]
    public void ATickAndItsCandidateCheckAllocateNoMoreRightAfterAFullCollection()
    {
        var scene = new LawScene(bench: false);
        scene.StaticBox(new(0f, 8f, 0f), new(.05f));
        scene.Sphere(new(-1f, 5f, 0f), .05f, .1f, Grip, new(2f, 0f, 0f), Vector3.Zero, 0f, 0f);
        scene.Sphere(new(-.2f, 5f, .4f), .05f, .1f, Grip, Vector3.Zero, Vector3.Zero, 0f, 0f);
        var world = scene.Admit();
        var engine = new WorkshopPhysicsEngine(world.Scene.DrivenSurfaces);
        var (source, candidate) = ((byte[])world.Admitted.Clone(), new byte[world.Admitted.Length]);
        var interactions = world.InitialInteractions;
        var held = world.Held(true);
        var tick = 0UL;
        for (; tick < (ulong)world.TicksPerSecond / 2; tick++)
        {
            interactions = engine.Advance(source, candidate, world.Inputs(source, held), interactions);
            engine.KeepCarriedState();
            (source, candidate) = (candidate, source);
        }
        Measured(collect: false);
        var (steadyTick, steadyCheck) = Measured(collect: false);
        var (collectedTick, collectedCheck) = Measured(collect: true);

        Assert.Equal(steadyTick, collectedTick);
        Assert.Equal(steadyCheck, collectedCheck);

        (long Tick, long Check) Measured(bool collect)
        {
            var inputs = world.Inputs(source, held);
            var committed = interactions;
            if (collect) Collect();
            var bytes = ThreadAllocations.During([MethodImpl(MethodImplOptions.AggressiveOptimization)] () =>
                interactions = engine.Advance(source, candidate, inputs, interactions));
            var proposed = interactions;
            var expected = new SimulationTick(++tick);
            if (collect) Collect();
            var check = ThreadAllocations.During([MethodImpl(MethodImplOptions.AggressiveOptimization)] () =>
                PhysicsGpuAbi.ValidateCandidate(candidate, source, expected, proposed, committed));
            engine.KeepCarriedState();
            (source, candidate) = (candidate, source);
            return (bytes, check);
        }
    }

    private static void Collect()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
    }

    /// <summary>The production C# projects the guard reads, relative to the repository root.</summary>
    private static readonly string[] ProductionProjects =
    [
        "engine", "CuriousContraptions.Abstractions", "CuriousContraptions.Abstractions.Electrical", "CuriousContraptions.Abstractions.Fluid",
        "CuriousContraptions.Abstractions.Mechanical", "CuriousContraptions.Abstractions.Signal", "CuriousContraptions.Bundle",
        "CuriousContraptions.Simulation", "CuriousContraptions.Core", "CuriousContraptions.Animation", "CuriousContraptions.Animation.Worker",
    ];

    [GeneratedRegex(@"\bEnum\s*\.\s*IsDefined\b")]
    private static partial Regex ReflectedCheck();

    private static IEnumerable<int> ReflectedCheckLines(string source)
    {
        // Comments are not code; their newlines are kept so the reported lines hold.
        var code = Regex.Replace(source, @"//[^\n]*|/\*[\s\S]*?\*/", comment => new string('\n', comment.Value.Count(c => c == '\n')));
        return ReflectedCheck().Matches(code).Select(match => code[..match.Index].Count(c => c == '\n') + 1);
    }

    /// <summary>Architecture guard: no production source calls <see cref="Enum.IsDefined{TEnum}(TEnum)"/>; every closed-set validity
    /// check goes through <see cref="ClosedSet"/> (one rule; failure: a check that rebuilds runtime caches after each collection).
    /// Its positive controls are the rows of <see cref="TheGuardFindsAReflectedCheckOnlyInCode"/>.</summary>
    [Fact]
    public void NoProductionSourceCallsEnumIsDefined()
    {
        var root = twodog.Engine.ResolveProjectDir();
        var files = ProductionProjects.SelectMany(project => Directory.EnumerateFiles(Path.Combine(root, project), "*.cs", SearchOption.AllDirectories))
            .Where(path => !Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj")).ToArray();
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
