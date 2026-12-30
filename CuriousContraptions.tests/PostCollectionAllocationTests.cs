using System.Numerics;
using System.Runtime.CompilerServices;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>A tick and its candidate check allocate no more right after a full collection than in the steady state
/// (ENGINE-SUPPLY-DEMAND run log E12). The runtime holds two caches that a collection discards and the next caller rebuilds on its own
/// thread: an enum type's member table, which <see cref="Enum.IsDefined{TEnum}(TEnum)"/> read (replaced by
/// <see cref="ClosedSet"/>), and the generic-virtual dispatch cache, which LINQ ordering and projection chains on the check path
/// filled (replaced by array sorts).</summary>
public sealed class PostCollectionAllocationTests
{
    private static readonly LawMaterial Grip = new(.5f, .5f, 0f, 0f);

    /// <summary>A Run's tick and its candidate check, each measured right after a forced full blocking collection, allocate exactly
    /// what the same tick and check allocate in the steady state (failures: enum member tables rebuilt after every collection, about
    /// 250 B per enum type the tick or check reads; or the generic-virtual dispatch cache rebuilt by the check's first generic virtual
    /// call, 6,216 B: allocations the Run pays again after each collection). The scene is a static box and two spheres, one moving,
    /// stepped until the still one has begun a tick asleep; the steady tick and check are the second of two measured ticks.</summary>
    [Fact]
    public void ATickAndItsCandidateCheckAllocateNoMoreRightAfterAFullCollection()
    {
        var scene = new LawScene(bench: false);
        scene.StaticBox(new(0f, 8f, 0f), new(.05f));
        scene.Sphere(new(-1f, 5f, 0f), .05f, .1f, Grip, new(2f, 0f, 0f), Vector3.Zero, 0f, 0f);
        var still = scene.Sphere(new(-.2f, 5f, .4f), .05f, .1f, Grip, Vector3.Zero, Vector3.Zero, 0f, 0f);
        var world = scene.Admit();
        var engine = new WorkshopPhysicsEngine(world.Scene.DrivenSurfaces);
        var (source, candidate) = ((byte[])world.Admitted.Clone(), new byte[world.Admitted.Length]);
        var interactions = world.InitialInteractions;
        var held = world.Held(true);
        var tick = 0UL;
        // The first tick of the process that begins with a body at rest compares that body with the one set aside, which creates the
        // runtime's one default comparer for bodies (88 B, never paid again), so the steady state begins after such a tick.
        for (var beganAtRest = false; !beganAtRest; tick++)
        {
            Assert.True(tick < 2 * (ulong)world.TicksPerSecond, "setup precondition: the still sphere falls asleep");
            beganAtRest = new LawState(world.Scene, source, interactions).Asleep(still);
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

    private enum Named : byte { Low = 1, High = 5 }

    /// <summary>The by-name lookup of a closed set, called right after a forced full blocking collection, allocates nothing (failure:
    /// each member's name read from the enum type's weakly held runtime member table, which the collection discards and the next lookup
    /// rebuilds, as <see cref="Enum.IsDefined{TEnum}(TEnum)"/> did in ENGINE-SUPPLY-DEMAND run log E12). One lookup before the
    /// collection builds the set's own table, so only what a collection makes the lookup pay again is in the window.</summary>
    [Fact]
    public void AByNameLookupAllocatesNothingRightAfterAFullCollection()
    {
        Assert.True(ClosedSet.TryParseName<Named>("High", out _), "setup precondition: the lookup finds a declared name");
        Collect();
        var bytes = ThreadAllocations.During([MethodImpl(MethodImplOptions.AggressiveOptimization)] () =>
            _ = ClosedSet.TryParseName<Named>("High", out _));

        Assert.Equal(0L, bytes);
    }

    private static void Collect()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
    }
}
