using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using GodotQuaternion = Godot.Quaternion;
using GodotVector3 = Godot.Vector3;

namespace CuriousContraptions.Tests;

/// <summary>What a large machine costs while its parts only stand on the bench, counted in work and not in time.</summary>
public sealed class StandingMachineWorkTests
{
    private const int Columns = 15, StandingTick = 50, RestingTick = 240;

    /// <summary>A tick's work: collider pairs looked at, pairs that touch, rows solved, and distances measured between curved shapes.</summary>
    private readonly record struct Work(long Pairs, long Contacts, long Rows, long Distances);

    /// <summary>Four times as many standing parts, 120 instead of 30, take four times the work and no more while they are awake, most pairs
    /// that a tick looks at do touch, and once they sleep they take none. Defects excluded: pairs looked at because they are on the same
    /// bench and not because they are near (their number grows with the square, 16 times), work for parts that have come to rest, and a
    /// search between the curves of neighbours that do not touch.</summary>
    [Fact]
    public void TheWorkOfStandingPartsGrowsWithTheirNumberAndEndsWhenTheyRest()
    {
        var (small, smallAtRest) = Worked(rows: 2);
        var (large, largeAtRest) = Worked(rows: 8);
        Assert.True(small.Contacts > 0, $"precondition: the parts stand on the bench: {small}");
        // A tenth more is allowed, because eight rows have more neighbours in front and behind than two.
        Assert.InRange(large.Pairs, 1, 4.4 * small.Pairs);
        Assert.InRange(large.Contacts, 1, 4.4 * small.Contacts);
        Assert.InRange(large.Pairs, large.Contacts, 2 * large.Contacts);
        Assert.InRange(large.Rows, 1, 4.4 * small.Rows);
        Assert.Equal((0, 0), (small.Distances, large.Distances));
        Assert.Equal((default(Work), default(Work)), (smallAtRest, largeAtRest));
    }

    private static (Work Standing, Work Resting) Worked(int rows)
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        PartId[] kinds = [new("domino"), new("lamp"), new("weight")];
        var parts = new List<IWorkshopInstance>();
        for (var row = 0; row < rows; row++)
            for (var column = 0; column < Columns; column++)
                parts.Add(Stand(registry.Definitions, parts, kinds[(row + column) % kinds.Length], -6.3f + .9f * column, -3.5f + row));
        var construction = new WorkshopConstruction(new ConstructionRevision(1), WorkshopCadenceSettings.Default(), new WorkshopInstances([.. parts]));
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var work = default(Work);
        var standing = work;
        SpatialQueryTests.StepFixture(scene, RestingTick, (tick, diagnostics, _) =>
        {
            var solved = 0L;
            foreach (var solve in diagnostics.Solves) solved += solve.Rows;
            work = new(diagnostics.CandidatePairs, diagnostics.ContactsProduced, solved, diagnostics.SurfaceDistances);
            if (tick == StandingTick) standing = work;
        });
        return (standing, work);
    }

    /// <summary>The part at the lowest height, in steps of 0.1 m, at which the Workshop accepts it there.</summary>
    private static WorkshopGenericInstance Stand(IReadOnlyDictionary<PartId, PartDefinition> definitions, List<IWorkshopInstance> placed,
        PartId part, float x, float z)
    {
        var id = new GpuBodyId((ulong)placed.Count + 1);
        for (var step = 0; step < 30; step++)
        {
            var composed = RuntimeTestServices.Placement.Compose(definitions, placed, new(part, id, false),
                new GodotVector3(x, -.6f + .1f * step, z), GodotQuaternion.Identity);
            if (composed.Refusal == PlacementRefusal.None)
                return WorkshopInput.Generic(RuntimeTestServices.Bundle, part, id, composed.Position.X, composed.Position.Y, composed.Position.Z, 0, 0, 0, 1);
        }
        throw new InvalidOperationException($"No place for {part.Value} at {x}, {z}.");
    }
}
