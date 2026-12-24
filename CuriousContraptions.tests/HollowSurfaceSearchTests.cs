using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>The hollow pair search (Hollow SDF Geometry §3): what it may leave out, and what it costs a Run.</summary>
public sealed class HollowSurfaceSearchTests
{
    public enum Meeting { RingStrikesArc, RingThreadedOnTube, RingRestsInFrustum }

    /// <summary>A search leaves out only surface that cannot be within its margin: it reports exactly the contacts within that margin
    /// which a search of a 10 m margin, too wide to leave anything out, reports there. The margins are a resting pair's, and those of
    /// pairs closing at about 10 and 50 m/s over one 1/480 s substep; the gaps are an overlap and a near miss. Defect: a skipped patch
    /// that held a contact, so a fast ring passes into a wall (a contact missing: count one lower).</summary>
    [Theory]
    [InlineData(Meeting.RingStrikesArc)]
    [InlineData(Meeting.RingThreadedOnTube)]
    [InlineData(Meeting.RingRestsInFrustum)]
    public void ASearchFindsEveryContactWithinItsMargin(Meeting meeting)
    {
        foreach (var turn in new[] { Quaternion.Identity, Quaternion.CreateFromYawPitchRoll(.7f, -.4f, 1.1f) })
            foreach (var gap in new[] { -.003f, .004f, .015f })
                foreach (var margin in new[] { .005f, .02f, .1f })
                {
                    var (ring, solid) = Meet(meeting, gap, turn);
                    var (found, work) = Search(ring, solid, margin);
                    var (all, allWork) = Search(ring, solid, 10f);
                    var expected = all.Where(contact => contact.Gap <= margin).ToArray();
                    var name = $"{meeting}, gap {gap}, margin {margin}";
                    Assert.True(gap > margin || expected.Length > 0, $"{name}: the wide search found no contact.");
                    Assert.True(found.Length == expected.Length, $"{name}: {found.Length} contacts, {expected.Length} expected.");
                    foreach (var contact in expected)
                        Assert.Contains(found, other => Vector3.Distance(other.Point, contact.Point) < 1e-4f &&
                            Vector3.Dot(other.Normal, contact.Normal) > .999f && MathF.Abs(other.Gap - contact.Gap) < 1e-4f);
                    // The narrower search must be the one that leaves surface out, or the comparison shows nothing.
                    Assert.True(work.Points < allWork.Points, $"{name}: {work.Points} points measured of {allWork.Points}.");
                }
    }

    /// <summary>A Weight beside a curved pipe but clear of it costs no surface search, falls and rests as it does alone. The layouts are
    /// those that stopped the machine in play. Defect: the bend's box covers its whole revolution, so the Weight's three rings are
    /// searched in each of the 240 ticks it is inside (65,340 points a tick).</summary>
    [Theory]
    [InlineData("pipe_bend_90", .6f, 6.6f, .6f, 2.6f)]
    [InlineData("pipe_bend_90", .6f, 6.6f, -2.6f, 6.6f)]
    [InlineData("pipe_bend_45", 0f, 4.6f, .4f, 1.4f)]
    public void AWeightClearOfACurvedPipeCostsNoSurfaceSearch(string pipe, float pipeX, float pipeY, float x, float y)
    {
        var alone = Run((new("weight"), x, y));
        var beside = Run((new("weight"), x, y), (new(pipe), pipeX, pipeY));
        Assert.Equal(0, beside.Points.Sum());
        // It lands where it lands alone: a phantom contact with the pipe's empty side would hold it metres higher.
        Assert.Equal(alone.Heights[^1], beside.Heights[^1], .01f);
        Assert.InRange(beside.Heights[^1], WorkshopConstruction.WorkbenchSurface.Value - .01f, y - .5f);
    }

    /// <summary>A Weight that does reach a curved part is stopped by it, at a bounded cost: landing on a bend, resting in a Funnel and
    /// hanging in a Wound spring's sleeve. Control: the same drop without the part falls to the bench. Defects: a box too tight for the
    /// part's material lets the Weight through to the bench (the control's height); a search that leaves nothing out takes 105,000
    /// distances or more in a tick (65,340 points, and at least 132 refinements of about 300 distances each), over a tick's time.</summary>
    [Theory]
    [InlineData("pipe_bend_90", .6f, 3f)]
    [InlineData("funnel", 0f, 4.6f)]
    [InlineData("wound_spring", 0f, 4.6f)]
    public void AWeightThatMeetsACurvedPartIsHeldByIt(string part, float x, float y)
    {
        var alone = Run((new("weight"), x, y + 3f));
        var held = Run((new("weight"), x, y + 3f), (new(part), x, y));
        Assert.True(held.Heights[^1] > alone.Heights[^1] + .3f, $"held at {held.Heights[^1]}, alone {alone.Heights[^1]}");
        Assert.InRange(held.Distances.Max(), 1, 105_000 / 2);
    }

    private static (float[] Heights, long[] Points, long[] Distances) Run(params (PartId Part, float X, float Y)[] parts)
    {
        var instances = parts.Select((part, i) => (IWorkshopInstance)WorkshopInput.Generic(RuntimeTestServices.Bundle, part.Part,
            new GpuBodyId((ulong)i + 1), part.X, part.Y, 0, 0, 0, 0, 1)).ToArray();
        var construction = new WorkshopConstruction(new ConstructionRevision(1), WorkshopCadenceSettings.Default(), new WorkshopInstances(instances));
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var heights = new List<float>();
        var points = new List<long>();
        var distances = new List<long>();
        SpatialQueryTests.StepFixture(scene, 240, (_, diagnostics, state) =>
        {
            heights.Add(state[new GpuBodyId(1)].Position.Y);
            points.Add(diagnostics.SurfaceSearch.Points);
            distances.Add(diagnostics.SurfaceSearch.Points + 300 * diagnostics.SurfaceSearch.Descents);
        });
        return ([.. heights], [.. points], [.. distances]);
    }

    private static (HollowContact[] Contacts, HollowSearchWork Work) Search(HollowSolid ring, HollowSolid solid, float margin)
    {
        var partner = new HollowPartner(ring.Kind, ring.Position, ring.X, ring.Y, ring.Z, ring.Radius, ring.LaneX, ring.LaneY, ring.LaneZ);
        var contacts = new HollowContact[HollowContactQuery.Capacity];
        var before = HollowContactQuery.SearchWork;
        var count = HollowContactQuery.Measure(partner, solid, margin, contacts);
        var after = HollowContactQuery.SearchWork;
        return (contacts[..count], new(after.Points - before.Points, after.Descents - before.Descents));
    }

    /// <summary>A ring (centreline radius 0.36 m, tube 0.05 m) at a surface distance <paramref name="gap"/> from: the outside of a 90°
    /// arc (radii 2.4 and 0.7 m, so 3.1 m from its centre at 45°), edge on; a tube of radius 0.3 m through its 0.31 m hole; the bore of
    /// a cone widening 0.5 m a metre from 0.25 m, lying level. The whole pose is then turned.</summary>
    private static (HollowSolid Ring, HollowSolid Solid) Meet(Meeting meeting, float gap, Quaternion turn)
    {
        var diagonal = Vector3.Normalize(new Vector3(1, 0, 1));
        var side = Vector3.Normalize(new Vector3(-1, 0, 1));
        var (centre, axis, across) = meeting switch
        {
            Meeting.RingStrikesArc => ((3.1f + .41f + gap) * diagonal, MathF.Cos(.4f) * Vector3.UnitY + MathF.Sin(.4f) * side, diagonal),
            Meeting.RingThreadedOnTube => ((.01f - gap) * Vector3.UnitX, Vector3.UnitY, Vector3.UnitX),
            Meeting.RingRestsInFrustum => ((-1f + .22f + MathF.Sqrt(5f) * (.05f + gap)) * Vector3.UnitY, Vector3.UnitY, Vector3.UnitX),
            _ => throw new ArgumentOutOfRangeException(nameof(meeting))
        };
        var origin = new Vector3(1, 3, -2);
        Vector3 Turn(Vector3 v) => Vector3.Transform(v, turn);
        var ring = new HollowSolid(ColliderShapeKind.Torus, origin + Turn(centre), Turn(across), Turn(axis), Turn(Vector3.Cross(across, axis)),
            .36f, 0f, .05f, ColliderDeclaration.FullSweep);
        var (x, y, z) = (Turn(Vector3.UnitX), Turn(Vector3.UnitY), Turn(Vector3.UnitZ));
        return (ring, meeting switch
        {
            Meeting.RingStrikesArc => new(ColliderShapeKind.Torus, origin, x, y, z, 2.4f, .65f, .7f, MathF.PI / 2f),
            Meeting.RingThreadedOnTube => new(ColliderShapeKind.Tube, origin, x, y, z, .3f, .25f, 1f, 0f),
            Meeting.RingRestsInFrustum => new(ColliderShapeKind.Frustum, origin, x, y, z, .3f, .05f, 1f, 1.3f),
            _ => throw new ArgumentOutOfRangeException(nameof(meeting))
        });
    }
}
