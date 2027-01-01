using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-SPATIAL-QUERIES: the persistent trees and the one query service, read through their defined interfaces
/// (<see cref="SpatialIndex"/>, <see cref="SpatialQueries"/>). Rows E1–E3 build seeded scenes of production collider records (all seven
/// kinds, static and dynamic bodies with random velocities and spins, compound bodies, a disabled collider, jointed pairs), step them over
/// many substeps so every tree mutation path runs (reinsertion, leaf pairing, slot compaction, node collapse, a membership rebuild), and
/// compare each result with an all-collider enumeration of the same definition: the defect under test is culling and order, so the
/// reference differs in exactly that cause (oracle ruling, 20 December 2026). E3b checks the crossings at literal analytic surfaces.</summary>
public sealed class SpatialQueryTests
{
    private const float Step = WorkshopConstraintSolver.SubstepSeconds;

    // ---- E1: candidate pairs ------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(11, 48, 2f)]
    [InlineData(29, 160, 6f)]
    public void SeededMixedScenesMakeExactlyTheAllPairsCandidatesInCanonicalOrder(int seed, int colliders, float width)
    {
        var scene = Scene.Seeded(seed, colliders, width);
        var (index, _) = scene.Index();
        var pairs = new List<(SimCollider ColA, SimCollider ColB)>();
        var compared = 0;
        for (var substep = 0; substep < 120; substep++)
        {
            scene.Advance(substep, index);
            index.Pairs(pairs);
            var expected = scene.AllPairs();
            var actual = pairs.Select(p => (p.ColA.Index, p.ColB.Index)).ToList();
            Assert.True(expected.SequenceEqual(actual), $"substep {substep}: missing {string.Join(" ", expected.Except(actual))}; " +
                $"extra {string.Join(" ", actual.Except(expected))}");
            compared += expected.Count;
        }
        // The comparison is not vacuous: the scenes keep many candidates, and the motion forced reinsertions.
        Assert.True(compared > 100, $"only {compared} candidate pairs over the run");
        Assert.True(index.Diagnostics.Reinsertions > 0, "no leaf was reinserted, so the mutation paths did not run");

        // Boundary (D3: the margin sum m_A + m_B = 8 mm for two resting colliders, each carrying the 4 mm slop): 0.5 mm inside it is a
        // candidate, 1 mm beyond it is not.
        Assert.Single(TwoRestingSpheres(gap: .008f - .0005f));
        Assert.Empty(TwoRestingSpheres(gap: .008f + .001f));
    }

    private static List<(SimCollider, SimCollider)> TwoRestingSpheres(float gap)
    {
        var scene = new Scene();
        var a = scene.Body(new Vector3(0, 1, 0), Quaternion.Identity, RigidMotionKind.Dynamic);
        var b = scene.Body(new Vector3(.2f + gap, 1, 0), Quaternion.Identity, RigidMotionKind.Dynamic);
        scene.Collider(a, ColliderShapeKind.Sphere, .1f);
        scene.Collider(b, ColliderShapeKind.Sphere, .1f);
        var (index, _) = scene.Index();
        var pairs = new List<(SimCollider, SimCollider)>();
        index.Sync();
        index.Pairs(pairs);
        return pairs;
    }

    /// <summary>The lasting pairs against the definition tested over every collider pair, on each of 200 substeps, for every way a pair
    /// can begin or end: two boxes at rest against each other and on a static floor box; a disabled and a jointed box touching them; a
    /// ball passing over them at 3 m/s and out of reach; that ball withdrawn from the world for ten substeps while it is over them; a
    /// body whose box stops being finite and is finite again; and the static floor box lifted to a body that hung clear of it
    /// (failure: a neighbour the pairs miss, so a body falls through its support).</summary>
    [Fact]
    public void ThePairsThatLastAreTheCandidatesOnEverySubstep()
    {
        var scene = new Scene();
        var half = new Vector3(.1f);
        SimCollider Box(Vector3 at, RigidMotionKind motion, CollisionParticipation participation = CollisionParticipation.Enabled) =>
            scene.Collider(scene.Body(at, Quaternion.Identity, motion), ColliderShapeKind.Box, half: half, participation: participation);
        var floor = Box(new(0f, -.1f, 0f), RigidMotionKind.Static);
        var left = Box(new(0f, .1f, 0f), RigidMotionKind.Dynamic);
        var right = Box(new(.2f, .1f, 0f), RigidMotionKind.Dynamic);
        Box(new(0f, .1f, .2f), RigidMotionKind.Dynamic, CollisionParticipation.Disabled);
        var jointed = Box(new(0f, .1f, -.2f), RigidMotionKind.Dynamic);
        scene.Prismatics.Add(new SimJoint { A = left.Body, B = jointed.Body, Collision = 0 });
        var hanging = Box(new(-.15f, .3f, 0f), RigidMotionKind.Dynamic);
        var ball = scene.Collider(scene.Body(new(-.6f, .27f, 0f), Quaternion.Identity, RigidMotionKind.Dynamic), ColliderShapeKind.Sphere, .06f);
        ball.Body.Vx = 3f;
        var (index, _) = scene.Index();
        var pairs = new List<(SimCollider ColA, SimCollider ColB)>();
        var seen = new HashSet<(int, int)>();
        for (var substep = 0; substep < 200; substep++)
        {
            ball.Body.Px += ball.Body.Vx * Step;
            if (substep == 90) scene.Withhold(ball);
            if (substep == 100) scene.Withhold();
            if (substep == 130) floor.Body.Py = .1f - .004f;
            if (substep is 90 or 100 or 130)
            {
                WorkshopCollisionKernels.RefreshCollider(floor);
                scene.Decode(index);
            }
            if (substep == 150) right.Body.Py = float.NaN;
            if (substep == 160) right.Body.Py = .1f;
            index.Sync();
            index.Pairs(pairs);
            var expected = scene.AllPairs();
            Assert.Equal(expected, pairs.Select(pair => (pair.ColA.Index, pair.ColB.Index)));
            seen.UnionWith(expected);
        }
        // Setup preconditions: the ball met and left the boxes, and the lifted floor reached the hanging box.
        Assert.Contains((left.Index, ball.Index), seen);
        Assert.DoesNotContain((left.Index, ball.Index), scene.AllPairs());
        Assert.Contains((floor.Index, hanging.Index), seen);
    }

    // ---- E1b: no contact is lost to culling -------------------------------------------------------------------------------------

    [Theory]
    [InlineData(11, 48, 2f)]
    [InlineData(29, 160, 6f)]
    public void NoContactOverAllPairsIsLostToCulling(int seed, int colliders, float width)
    {
        var scene = Scene.Seeded(seed, colliders, width);
        var (index, _) = scene.Index();
        var pairs = new List<(SimCollider ColA, SimCollider ColB)>();
        var contacts = new List<ContactPoint>();
        var touching = 0;
        for (var substep = 0; substep < 60; substep++)
        {
            scene.Advance(substep, index);
            index.Pairs(pairs);
            var candidates = pairs.Select(p => (p.ColA.Index, p.ColB.Index)).ToHashSet();
            foreach (var (a, b) in scene.EligiblePairs())
            {
                contacts.Clear();
                // The narrowphase margin as the production L3 forms it for the pair: the slop plus the relative sweep of one substep.
                var relative = (a.Body.LinearVelocity - b.Body.LinearVelocity).Length() +
                    a.Body.AngularVelocity.Length() * WorkshopCollisionKernels.SweepReach(a) +
                    b.Body.AngularVelocity.Length() * WorkshopCollisionKernels.SweepReach(b);
                WorkshopCollisionKernels.GenerateManifold(a, b, WorkshopConstraintSolver.NarrowphaseMargin + relative * Step, contacts);
                if (contacts.Count == 0) continue;
                touching++;
                Assert.Contains((a.Index, b.Index), candidates);
            }
        }
        Assert.True(touching > 20, $"only {touching} contacting pairs over the run");

        // The Run form: a seeded scene of the same kinds declared and stepped by the production engine, whose L3 takes its pairs from
        // the index; the per-substep comparison is inside SeededRun.
        var (runCandidates, reached, staticStatic, sameBody) = SeededRun(seed, colliders, width);
        Assert.True(runCandidates > 100, $"precondition: only {runCandidates} reference candidates over the Run");
        Assert.True(reached > 10, $"precondition: the narrowphase reached only {reached} pairs over the Run");
        Assert.True(staticStatic > 0 && sameBody > 0,
            $"control: touching static-static pairs {staticStatic} and same-body pairs {sameBody}, each excluded by the reference");
    }

    /// <summary>E1b's Run form: a seeded scene of production declarations (a plane as floor; a static tube, torus and frustum; three static
    /// boxes standing on the floor; weightless dynamic spheres, boxes and cylinders, a quarter of them compound with an overlapping child
    /// sphere, the first child disabled, moving at up to 1 m/s and spinning at up to 3 rad/s, placed 2 cm clear of one another), stepped
    /// 15 ticks by the production engine. On every substep, at L3 (the row hook), the D3 reference over every collider pair at the
    /// engine's own poses and velocities has exactly the engine's candidate count, and every pair the narrowphase reaches with L3's margin
    /// is a reference candidate (failure: a contact lost to culling). Returns the reference candidates and reached pairs summed over the
    /// Run, and the touching static-static and same-body pairs the reference excludes.</summary>
    private static (long Candidates, long Reached, long StaticStatic, long SameBody) SeededRun(int seed, int colliders, float width)
    {
        var random = new Random(seed);
        var material = new LawMaterial(.3f, .1f, .5f, 0f);
        var scene = new LawScene();
        var placed = new List<(Vector3 Centre, float Reach)>();
        Vector3 Place(float reach, float? height = null)
        {
            while (true)
            {
                var point = new Vector3(Next(random, -width / 2, width / 2), height ?? LawScene.BenchY + reach + Next(random, 0f, 1f),
                    Next(random, -1f, 1f));
                if (!placed.All(other => Vector3.Distance(other.Centre, point) > other.Reach + reach + .02f)) continue;
                placed.Add((point, reach));
                return point;
            }
        }
        scene.StaticHollow(ColliderShapeKind.Tube, Place(.45f), Quaternion.Identity, .3f, new(.2f, .2f, 0f), material);
        scene.StaticHollow(ColliderShapeKind.Torus, Place(.36f), Quaternion.Identity, .3f, new(0f, .06f, ColliderDeclaration.FullSweep), material);
        scene.StaticHollow(ColliderShapeKind.Frustum, Place(.37f), Quaternion.Identity, .3f, new(.08f, .2f, .2f), material);
        var count = 4;
        for (var i = 0; i < 3; i++, count++)
        {
            var half = new Vector3(Next(random, .05f, .2f), Next(random, .05f, .2f), Next(random, .05f, .2f));
            scene.StaticBox(Place(half.Length(), LawScene.BenchY + half.Y), half, material: material);
        }
        var disabled = false;
        while (count < colliders)
        {
            var velocity = new Vector3(Next(random, -1, 1), Next(random, -1, 1), Next(random, -1, 1));
            var spin = new Vector3(Next(random, -3, 3), Next(random, -3, 3), Next(random, -3, 3));
            var compound = random.Next(4) == 0 && count + 1 < colliders;
            var extra = compound ? .1f : 0f;
            GpuBodyId body;
            switch (random.Next(3))
            {
                case 0:
                    var radius = Next(random, .04f, .15f);
                    body = scene.Sphere(Place(radius + extra), radius, 1f, material, velocity, spin, 0f, 0f);
                    break;
                case 1:
                    var half = new Vector3(Next(random, .03f, .12f), Next(random, .03f, .12f), Next(random, .03f, .12f));
                    body = scene.Box(Place(half.Length() + extra), half, 1f, material, RandomTurn(random), velocity, spin, 0f);
                    break;
                default:
                    var (r, h) = (Next(random, .07f, .12f), Next(random, .03f, .12f));
                    body = scene.Cylinder(Place(MathF.Sqrt(r * r + h * h) + extra), r, h, 1f, material, RandomTurn(random), velocity, spin, 0f);
                    break;
            }
            count++;
            if (!compound) continue;
            var child = scene.ChildCollider(body, ColliderShapeKind.Sphere, new(.05f, 0f, 0f), .05f);
            count++;
            if (disabled) continue;
            scene.DisableCollision(child);
            disabled = true;
        }

        WorkshopPhysicsEngine engine = null!;
        var contacts = new List<ContactPoint>();
        var reference = new HashSet<(int, int)>();
        long candidates = 0, reached = 0, staticStatic = 0, sameBody = 0;
        scene.Admit().Step(15, prepare: e =>
        {
            engine = e;
            engine.RowAssembled = (_, _, _) =>
            {
                var all = engine.CapturedSources.Colliders;
                D3Reference(engine.CapturedSources, reference);
                for (var i = 0; i < all.Count; i++)
                    for (var j = i + 1; j < all.Count; j++)
                    {
                        var (a, b) = all[i].Index < all[j].Index ? (all[i], all[j]) : (all[j], all[i]);
                        if (a.Participation == CollisionParticipation.Disabled || b.Participation == CollisionParticipation.Disabled) continue;
                        var bothStatic = a.Body.Motion == RigidMotionKind.Static && b.Body.Motion == RigidMotionKind.Static;
                        if (bothStatic || a.BodySlot == b.BodySlot)
                        {
                            contacts.Clear();
                            WorkshopCollisionKernels.GenerateManifold(a, b, WorkshopConstraintSolver.NarrowphaseMargin, contacts);
                            if (contacts.Count > 0 && bothStatic) staticStatic++;
                            else if (contacts.Count > 0) sameBody++;
                            continue;
                        }
                        var relative = (a.Body.LinearVelocity - b.Body.LinearVelocity).Length() +
                            a.Body.AngularVelocity.Length() * WorkshopCollisionKernels.SweepReach(a) +
                            b.Body.AngularVelocity.Length() * WorkshopCollisionKernels.SweepReach(b);
                        contacts.Clear();
                        WorkshopCollisionKernels.GenerateManifold(a, b, WorkshopConstraintSolver.NarrowphaseMargin + relative * Step, contacts);
                        if (contacts.Count == 0) continue;
                        reached++;
                        Assert.Contains((a.Index, b.Index), reference);
                    }
                Assert.Equal(reference.Count, engine.CapturedCandidatePairs);
                candidates += reference.Count;
            };
        });
        return (candidates, reached, staticStatic, sameBody);
    }

    /// <summary>The D3 candidate definition evaluated over every pair of <paramref name="sources"/>' colliders at their current poses and
    /// velocities, with no tree: margin boxes T ± m overlapping, on different bodies, at least one dynamic and not in a stored island
    /// (Physics Core §5.3, life of an island), both enabled and not a body pair whose joint has collision off. Fills <paramref name="reference"/> with each candidate as (lower slot, higher slot). It
    /// differs from the engine's L3 pairs only in culling, so it is their reference at the row hook (E1b, E12).</summary>
    internal static void D3Reference(RowSources sources, HashSet<(int, int)> reference)
    {
        reference.Clear();
        var jointed = new HashSet<(int, int)>();
        foreach (var joint in sources.Prismatics) if (joint.Collision == 0) jointed.Add(Ordered(joint.A.BodySlot, joint.B.BodySlot));
        foreach (var joint in sources.Revolutes) if (joint.Collision == 0) jointed.Add(Ordered(joint.A.BodySlot, joint.B.BodySlot));
        var all = sources.Colliders;
        for (var i = 0; i < all.Count; i++)
            for (var j = i + 1; j < all.Count; j++)
            {
                var (a, b) = all[i].Index < all[j].Index ? (all[i], all[j]) : (all[j], all[i]);
                if (a.Participation == CollisionParticipation.Disabled || b.Participation == CollisionParticipation.Disabled ||
                    a.BodySlot == b.BodySlot || !(Worked(a.Body) || Worked(b.Body)) ||
                    jointed.Contains(Ordered(a.BodySlot, b.BodySlot))) continue;
                SpatialIndex.TightBounds(a, out var minA, out var maxA);
                SpatialIndex.TightBounds(b, out var minB, out var maxB);
                var (reachA, reachB) = (new Vector3(SpatialIndex.MotionMargin(a)), new Vector3(SpatialIndex.MotionMargin(b)));
                if (SpatialIndex.Overlap(minA - reachA, maxA + reachA, minB - reachB, maxB + reachB)) reference.Add((a.Index, b.Index));
            }
    }

    /// <summary>Whether a pair with <paramref name="body"/> is examined at all. The stored state is read from the engine's own
    /// <c>Body.Resting</c>, so this reference checks which pairs are found given the stored islands, not which islands are stored;
    /// <see cref="RestingIslandTests"/> checks that by what the stored bodies do.</summary>
    private static bool Worked(SimBody body) => body.Motion == RigidMotionKind.Dynamic && body.Resting is null;

    private static (int, int) Ordered(int a, int b) => a < b ? (a, b) : (b, a);

    // ---- E1c: jointed pairs -----------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false, 0u)]
    [InlineData(false, 1u)]
    [InlineData(true, 0u)]
    [InlineData(true, 1u)]
    public void JointedBodiesCollideExactlyWhenTheirJointAllows(bool revolute, uint collision)
    {
        var scene = new Scene();
        var a = scene.Body(new Vector3(0, 1, 0), Quaternion.Identity, RigidMotionKind.Dynamic);
        var b = scene.Body(new Vector3(.15f, 1, 0), Quaternion.Identity, RigidMotionKind.Dynamic);
        var c = scene.Body(new Vector3(-.15f, 1, 0), Quaternion.Identity, RigidMotionKind.Dynamic);
        var boxA = scene.Collider(a, ColliderShapeKind.Box, half: new(.1f));
        var boxB = scene.Collider(b, ColliderShapeKind.Box, half: new(.1f));
        var boxC = scene.Collider(c, ColliderShapeKind.Box, half: new(.1f));
        if (revolute) scene.Revolutes.Add(new SimRevoluteJoint { A = a, B = b, Collision = collision });
        else scene.Prismatics.Add(new SimJoint { A = a, B = b, Collision = collision });
        var (index, _) = scene.Index();
        var pairs = new List<(SimCollider ColA, SimCollider ColB)>();
        index.Sync();
        index.Pairs(pairs);
        var found = pairs.Select(p => (p.ColA.Index, p.ColB.Index)).ToList();
        Assert.Equal(collision != 0, found.Contains((boxA.Index, boxB.Index)));
        Assert.Contains((boxA.Index, boxC.Index), found);
    }

    // ---- E2: box, region and point queries -------------------------------------------------------------------------------------

    /// <summary>The one box query (<see cref="SpatialIndex.Overlapping"/>) returns exactly the colliders whose tight boxes overlap each
    /// box, enabled or not, ascending; the region query finds exactly the bodies of which the shared material query at zero translation
    /// meets an enabled collider, each by such a collider, region first. That order is the production one for every kind (a region is always finite, and only a plane
    /// may not be the swept side), and for every finite kind it gives the same answer as the collider first, checked on every region
    /// and collider here (failure: an order-dependent answer, which would make a chamber's occupancy depend on the collider's kind).
    /// Point containment through the trees equals its answer over every enabled collider, and skips the disabled one.</summary>
    [Theory]
    [InlineData(11, 48, 2f)]
    [InlineData(29, 160, 6f)]
    public void BoxRegionAndPointQueriesReturnExactlyTheirReference(int seed, int colliders, float width)
    {
        var scene = Scene.Seeded(seed, colliders, width);
        var (index, queries) = scene.Index();
        for (var substep = 0; substep < 30; substep++) scene.Advance(substep, index);
        var random = new Random(seed + 1);
        var boxHits = new List<int>();
        for (var i = 0; i < 32; i++)
        {
            var centre = scene.RandomPoint(random);
            var half = new Vector3(Next(random, .05f, .4f), Next(random, .05f, .4f), Next(random, .05f, .4f));
            boxHits.Clear();
            index.Overlapping(centre - half, centre + half, boxHits, QueryUser.Chambers);
            Assert.Equal(scene.Present.Where(c => Overlaps(c, centre - half, centre + half)).Select(c => c.Index), boxHits);
        }
        // D2: participation is each user's filter, so the box query finds the disabled collider at its own box.
        var disabled = scene.Present.Single(c => c.Participation == CollisionParticipation.Disabled);
        SpatialIndex.TightBounds(disabled, out var disabledMin, out var disabledMax);
        boxHits.Clear();
        index.Overlapping(disabledMin, disabledMax, boxHits, QueryUser.Chambers);
        Assert.Contains(disabled.Index, boxHits);

        var regions = Enumerable.Range(0, 32).Select(i => Region(random, scene.RandomPoint(random), cylinder: i % 2 == 1)).ToArray();
        var regionResults = new QueryResults<RegionHit>();
        queries.Region(regions, regionResults, QueryUser.Chambers);
        var material = new MaterialQueryWorkspace();
        var hits = 0;
        for (var i = 0; i < regions.Length; i++)
        {
            // A region's answer is about bodies: every body with a collider that meets it, once, by one collider that does, ascending by slot.
            var expected = scene.Present.Where(c => c.Participation == CollisionParticipation.Enabled &&
                material.SweepMaterial(regions[i], WorkshopCollisionKernels.Partner(c), Vector3.Zero) == MaterialQueryResult.Intersecting).ToArray();
            var found = regionResults.Of(i).ToArray();
            Assert.All(found, hit => Assert.Contains(expected, collider => hit == new RegionHit(collider.Index, MaterialQueryResult.Intersecting)));
            var bodies = found.Select(hit => index.Collider(hit.Collider)!.Body).ToArray();
            Assert.Equal(expected.Select(c => c.Body).ToHashSet(), bodies.ToHashSet());
            Assert.Distinct(bodies);
            Assert.Equal(found.Select(hit => hit.Collider).Order(), found.Select(hit => hit.Collider));
            hits += expected.Length;
            foreach (var collider in scene.Present.Where(c => c.Shape != ColliderShapeKind.Plane))
            {
                var partner = WorkshopCollisionKernels.Partner(collider);
                Assert.Equal(material.SweepMaterial(regions[i], partner, Vector3.Zero), material.SweepMaterial(partner, regions[i], Vector3.Zero));
            }
        }
        Assert.True(hits > 0, "no region met any collider");

        // Cull control for point containment: through the trees it equals the answer over every enabled collider without them (failure:
        // the cull drops a collider whose material holds a point). E2e checks each kind's answer against its analytic material.
        var points = Enumerable.Range(0, 64).Select(_ => scene.RandomPoint(random)).ToArray();
        var pointResults = new QueryResults<int>();
        queries.Contains(points, pointResults, QueryUser.Chambers);
        var contained = 0;
        for (var i = 0; i < points.Length; i++)
        {
            var expected = scene.Present.Where(c => c.Participation == CollisionParticipation.Enabled &&
                SegmentCrossings.SignedDistance(c, points[i]) <= 0f).Select(c => c.Index).ToArray();
            Assert.Equal(expected, pointResults.Of(i).ToArray());
            contained += expected.Length;
        }
        Assert.True(contained > 0, "no point lay in any collider, so the cull control saw nothing");
        // Containment answers about material, so the disabled collider (solid and convex, so its box centre is in it) is not found.
        var disabledCentre = (disabledMin + disabledMax) / 2f;
        Assert.True(SegmentCrossings.SignedDistance(disabled, disabledCentre) <= 0f, "precondition: the disabled collider holds its box centre");
        queries.Contains([disabledCentre], pointResults, QueryUser.Chambers);
        Assert.DoesNotContain(disabled.Index, pointResults.Of(0).ToArray());

        // Boundary: the cull reaches the material query's 0.2 mm separation, so a collider 0.1 mm from a region is found and one 0.3 mm
        // from it is not.
        Assert.Single(RegionNearBox(.0001f));
        Assert.Empty(RegionNearBox(.0003f));
    }

    private static RegionHit[] RegionNearBox(float gap)
    {
        var scene = new Scene();
        var body = scene.Body(Vector3.Zero, Quaternion.Identity, RigidMotionKind.Static);
        scene.Collider(body, ColliderShapeKind.Box, half: new(.1f));
        var (_, queries) = scene.Index();
        var region = new HollowPartner(ColliderShapeKind.Box, new Vector3(.2f + gap, 0, 0), Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, 0, .1f, .1f, .1f);
        var results = new QueryResults<RegionHit>();
        queries.Region([region], results, QueryUser.Chambers);
        return results.Of(0).ToArray();
    }

    private static HollowPartner Region(Random random, Vector3 centre, bool cylinder)
    {
        var turn = RandomTurn(random);
        return new(cylinder ? ColliderShapeKind.Cylinder : ColliderShapeKind.Box, centre, Vector3.Transform(Vector3.UnitX, turn),
            Vector3.Transform(Vector3.UnitY, turn), Vector3.Transform(Vector3.UnitZ, turn), cylinder ? Next(random, .05f, .3f) : 0f,
            Next(random, .05f, .3f), Next(random, .05f, .3f), Next(random, .05f, .3f));
    }

    private static bool Overlaps(SimCollider collider, Vector3 min, Vector3 max)
    {
        SpatialIndex.TightBounds(collider, out var low, out var high);
        return SpatialIndex.Overlap(low, high, min, max);
    }

    /// <summary>The slots the one box query finds in <paramref name="min"/> to <paramref name="max"/>.</summary>
    private static int[] Probe(SpatialIndex index, Vector3 min, Vector3 max)
    {
        var hits = new List<int>();
        index.Overlapping(min, max, hits, QueryUser.Chambers);
        return [.. hits];
    }

    // ---- E2b: the dynamic tree holds every collider whose geometry moves (D2) ----------------------------------------------------

    /// <summary>D2's static-tree exclusions, each read through the one box query after the geometry moves (failure: a collider held in
    /// the static tree keeps its decode-time box, so a query misses it at its new extent and its contacts and pushes are lost):
    /// - an extrusion-bound box on a static body (cut 0, distal offset 0.1 m, half cross-section 0.05 m) following its joint's B along
    ///   +y: with B at 0.5 m its end is at 0.6 m and a probe at y 1.3–1.4 m finds nothing; once B is at 1.5 m (end 1.6 m) and the index
    ///   syncs, the probe finds it;
    /// - a gas-shape sphere on a static body (marked moving) whose radius grows from 0.1 to 0.3 m after the decode: a probe 0.2–0.25 m
    ///   from its centre finds it after the sync. Control: the same sphere unmarked keeps its decode box, so the probe misses it (the
    ///   probe tells the trees apart);
    /// - a body that switches static → dynamic → static across decodes: while dynamic it moves 1 m, the probe at its new place finds it
    ///   and its pair with a static post it now touches is the one candidate; static again, that pair is not a candidate (both static).</summary>
    [Fact]
    public void TheDynamicTreeHoldsEveryColliderWhoseGeometryMoves()
    {
        var extruded = new Scene();
        var anchor = extruded.Body(Vector3.Zero, Quaternion.Identity, RigidMotionKind.Static);
        var follower = extruded.Body(new Vector3(0, .5f, 0), Quaternion.Identity, RigidMotionKind.Dynamic);
        var rod = extruded.Collider(anchor, ColliderShapeKind.Box, half: new(.05f, 0f, .05f));
        rod.Extrusion = new SimJoint { A = anchor, B = follower, Qa = Quaternion.Identity, Qb = Quaternion.Identity };
        rod.DistalOffset = .1f;
        WorkshopCollisionKernels.RefreshCollider(rod);
        var (rodIndex, _) = extruded.Index();
        rodIndex.Sync();
        var (rodMin, rodMax) = (new Vector3(-.01f, 1.3f, -.01f), new Vector3(.01f, 1.4f, .01f));
        Assert.Empty(Probe(rodIndex, rodMin, rodMax));
        follower.Py = 1.5f;
        rodIndex.Sync();
        Assert.Equal([rod.Index], Probe(rodIndex, rodMin, rodMax));

        var (rimMin, rimMax) = (new Vector3(.2f, -.01f, -.01f), new Vector3(.25f, .01f, .01f));
        foreach (var marked in (bool[])[true, false])
        {
            var gas = new Scene();
            var balloon = gas.Collider(gas.Body(Vector3.Zero, Quaternion.Identity, RigidMotionKind.Static), ColliderShapeKind.Sphere, .1f);
            if (marked) gas.MovingStatic.Add(balloon.Index);
            var (gasIndex, _) = gas.Index();
            gasIndex.Sync();
            Assert.Empty(Probe(gasIndex, rimMin, rimMax));
            balloon.Radius = .3f;
            gasIndex.Sync();
            Assert.Equal(marked ? [balloon.Index] : [], Probe(gasIndex, rimMin, rimMax));
        }

        var switching = new Scene();
        var post = switching.Collider(switching.Body(new Vector3(1.2f, .1f, 0), Quaternion.Identity, RigidMotionKind.Static), ColliderShapeKind.Box,
            half: new(.1f));
        var mover = switching.Body(new Vector3(0, .1f, 0), Quaternion.Identity, RigidMotionKind.Static);
        var moverBox = switching.Collider(mover, ColliderShapeKind.Box, half: new(.1f));
        var (switchIndex, _) = switching.Index();
        var (placeMin, placeMax) = (new Vector3(.95f, .05f, -.05f), new Vector3(1.05f, .15f, .05f));
        Assert.Empty(Probe(switchIndex, placeMin, placeMax));
        mover.Motion = RigidMotionKind.Dynamic;
        switching.Decode(switchIndex);
        mover.Px = 1f;
        switchIndex.Sync();
        Assert.Equal([moverBox.Index], Probe(switchIndex, placeMin, placeMax));
        var pairs = new List<(SimCollider ColA, SimCollider ColB)>();
        switchIndex.Pairs(pairs);
        Assert.Equal([(post.Index, moverBox.Index)], pairs.Select(p => (p.ColA.Index, p.ColB.Index)));
        mover.Motion = RigidMotionKind.Static;
        switching.Decode(switchIndex);
        switchIndex.Sync();
        switchIndex.Pairs(pairs);
        Assert.Empty(pairs);
        Assert.Equal([moverBox.Index], Probe(switchIndex, placeMin, placeMax));
    }

    // ---- E2c: a smaller world leaves no ghosts ----------------------------------------------------------------------------------

    /// <summary>The index and the engine reused with a world of fewer colliders keep nothing of the larger one (failure: slots past the
    /// new count keep their old colliders and tree membership, so ghost colliders reach the pairs and the box query and push or stop
    /// real bodies). On the index: eight dynamic 0.1 m spheres 0.19 m apart in a row (seven touching pairs, five reaching slots 3–7),
    /// then the first three alone: the pairs are exactly (0, 1) and (1, 2) and a box over the whole row finds slots 0–2. Through Runs:
    /// one engine runs a world with six extra balls resting on its floor inside the fan's cone (declared last, so the smaller world
    /// matches its leading slots) for 10 ticks, then the world without them for 30 ticks; every tick its candidate pairs and airflow
    /// visits equal a fresh engine's on the smaller world, and its floating receiver ends within 1 mm of the fresh run's. Preconditions:
    /// the larger world's extras made candidate pairs and airflow visits the smaller world does not have.</summary>
    [Fact]
    public void ASmallerWorldLeavesNoGhosts()
    {
        static Scene Row(int count)
        {
            var row = new Scene();
            for (var k = 0; k < count; k++)
                row.Collider(row.Body(new Vector3(.19f * k, .1f, 0), Quaternion.Identity, RigidMotionKind.Dynamic), ColliderShapeKind.Sphere, .1f);
            return row;
        }
        var index = new SpatialIndex(new SolverDiagnostics());
        var pairs = new List<(SimCollider ColA, SimCollider ColB)>();
        var big = Row(8);
        big.Decode(index);
        index.Sync();
        index.Pairs(pairs);
        Assert.Equal(7, pairs.Count(p => p.ColB.Index - p.ColA.Index == 1));
        var small = Row(3);
        small.Decode(index);
        index.Sync();
        index.Pairs(pairs);
        Assert.Equal([(0, 1), (1, 2)], pairs.Select(p => (p.ColA.Index, p.ColB.Index)));
        Assert.Equal([0, 1, 2], Probe(index, new(-1f), new(2f)));

        var larger = GhostWorld(extras: 6);
        var smaller = GhostWorld(extras: 0);
        var reused = new WorkshopPhysicsEngine();
        var (largerTicks, _) = RunWorld(reused, larger.World, 10);
        var (reusedTicks, reusedEnd) = RunWorld(reused, smaller.World, 30);
        var (freshTicks, freshEnd) = RunWorld(new WorkshopPhysicsEngine(), smaller.World, 30);
        Assert.True(largerTicks[^1].Pairs > freshTicks[^1].Pairs && largerTicks[^1].Airflow > freshTicks[^1].Airflow,
            $"precondition: the extras made {largerTicks[^1].Pairs} pairs and {largerTicks[^1].Airflow} airflow visits, the smaller world " +
            $"{freshTicks[^1].Pairs} and {freshTicks[^1].Airflow}");
        Assert.Equal(freshTicks, reusedTicks);
        var (expected, actual) = (LawState.Read(smaller.World.Scene, freshEnd, smaller.Receiver).Position,
            LawState.Read(smaller.World.Scene, reusedEnd, smaller.Receiver).Position);
        Assert.True(Vector3.Distance(expected, actual) <= .001f, $"the receiver ended at {actual}, a fresh engine's at {expected}");
    }

    /// <summary>E2c's world: a static floor whose top is y = 0, a fan on a static nozzle at (0, 1, 0) blowing along +x (reach 5 m, terminal
    /// radius 1 m, store fed) and a weightless 0.1 m receiver at (1, 1, 0) in its cone, then <paramref name="extras"/> 0.1 m balls resting
    /// on the floor at z 0.6 m from x 1 m, 0.4 m apart, inside the cone's box.</summary>
    private static (LawWorld World, GpuBodyId Receiver) GhostWorld(int extras)
    {
        var scene = new LawScene(bench: false);
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        scene.StaticBox(new(0f, -.5f, 0f), new(5f, .5f, 5f), material: material);
        var nozzle = scene.StaticBox(new(0f, 1f, 0f), new(.05f), material: material);
        scene.Airflow(nozzle, new(ContinuousWorkInputKind.Store, scene.EnergyStore(nozzle, 1e6f, 1e6f), default, default, 0, true));
        var receiver = scene.Sphere(new(1f, 1f, 0f), .1f, 1f, material, Vector3.Zero, Vector3.Zero, 0f, 0f);
        scene.AirflowTarget(receiver);
        for (var k = 0; k < extras; k++)
            scene.Sphere(new(1f + .4f * k, .1f, .6f), .1f, 1f, material, Vector3.Zero, Vector3.Zero, 0f, LawScene.Gravity);
        return (scene.Admit(), receiver);
    }

    /// <summary>Runs <paramref name="world"/> from its admitted bytes on <paramref name="engine"/> for <paramref name="ticks"/> committed
    /// ticks, returning each tick's candidate pairs and airflow visits and the final world.</summary>
    private static (List<(long Pairs, long Airflow)> Ticks, byte[] End) RunWorld(WorkshopPhysicsEngine engine, LawWorld world, int ticks)
    {
        var source = (byte[])world.Admitted.Clone();
        var candidate = new byte[source.Length];
        var interactions = world.InitialInteractions;
        var held = world.Held(true);
        var reads = new List<(long, long)>();
        for (var tick = 1; tick <= ticks; tick++)
        {
            interactions = engine.Advance(source, candidate, world.Inputs(source, held), interactions);
            engine.KeepCarriedState();
            (source, candidate) = (candidate, source);
            reads.Add((engine.RowDiagnostics.CandidatePairs, engine.RowDiagnostics.Visits(QueryUser.Airflow)));
        }
        return (reads, source);
    }

    // ---- E2d: a non-finite pose hides no other collider -------------------------------------------------------------------------

    /// <summary>A collider whose pose is not finite is kept out of its tree, so it hides no other (failure: its NaN box poisons every
    /// ancestor node, whose overlap tests then fail, and healthy colliders lose their pairs and query hits, so they fall through or
    /// pass through one another). Sixteen dynamic 0.1 m spheres in eight touching pairs 0.5 m apart, and a seventeenth 0.19 m beyond the
    /// last, whose position is NaN, once from the decode (the tree is built with it) and once from a sync after a finite start: the
    /// eight pairs are exactly the candidates and a box over the whole scene finds the sixteen healthy spheres and not it. Control: with
    /// its position finite again the next sync returns it, touching its neighbour, a ninth pair (15, 16).</summary>
    [Fact]
    public void ANonFinitePoseHidesNoOtherCollider()
    {
        var healthyPairs = Enumerable.Range(0, 8).Select(k => (2 * k, 2 * k + 1)).ToArray();
        foreach (var atDecode in (bool[])[true, false])
        {
            var scene = new Scene();
            for (var k = 0; k < 8; k++)
            {
                scene.Collider(scene.Body(new Vector3(.5f * k, .1f, 0), Quaternion.Identity, RigidMotionKind.Dynamic), ColliderShapeKind.Sphere, .1f);
                scene.Collider(scene.Body(new Vector3(.5f * k + .19f, .1f, 0), Quaternion.Identity, RigidMotionKind.Dynamic), ColliderShapeKind.Sphere, .1f);
            }
            var stray = scene.Body(new Vector3(3.88f, .1f, 0), Quaternion.Identity, RigidMotionKind.Dynamic);
            var strayCollider = scene.Collider(stray, ColliderShapeKind.Sphere, .1f);
            if (atDecode)
            {
                stray.Px = float.NaN;
                WorkshopCollisionKernels.RefreshCollider(strayCollider);
            }
            var (index, _) = scene.Index();
            index.Sync();
            if (!atDecode)
            {
                stray.Px = float.NaN;
                index.Sync();
            }
            var pairs = new List<(SimCollider ColA, SimCollider ColB)>();
            index.Pairs(pairs);
            Assert.Equal(healthyPairs, pairs.Select(p => (p.ColA.Index, p.ColB.Index)));
            Assert.Equal(Enumerable.Range(0, 16), Probe(index, new(-1f), new(5f)));
            stray.Px = 3.88f;
            index.Sync();
            index.Pairs(pairs);
            Assert.Equal([.. healthyPairs, (15, 16)], pairs.Select(p => (p.ColA.Index, p.ColB.Index)));
        }
    }

    // ---- E2e: point containment against each kind's analytic material ----------------------------------------------------------

    /// <summary>One batch of points against <see cref="SingleShape"/>'s collider of each kind returns, per point, the collider exactly when
    /// the point lies in its analytic material, in that point's own range. Each kind has a point well inside, one well outside and a
    /// boundary pair 1 mm either side of a surface; the hollow kinds also have points in the bore, which is not material, and a pair at
    /// the inner surface (the frustum's bore is its outer radius less the 0.1 m wall, radially: 0.3 m at y = 0). 1 mm is far above f32 rounding of a sub-metre distance and far below the thinnest wall
    /// (0.1 m), so a wrong sign, a surface misplaced by a millimetre or more, or a bore read as material fails. Failure: a liquid
    /// or sensor point reported inside a collider it is not in, or missed in one it is in, or an answer filed under another point.</summary>
    [Theory]
    [InlineData(ColliderShapeKind.Sphere)]
    [InlineData(ColliderShapeKind.Box)]
    [InlineData(ColliderShapeKind.Plane)]
    [InlineData(ColliderShapeKind.Cylinder)]
    [InlineData(ColliderShapeKind.Tube)]
    [InlineData(ColliderShapeKind.Torus)]
    [InlineData(ColliderShapeKind.Frustum)]
    public void PointContainmentFollowsEachShapeKindsAnalyticMaterial(ColliderShapeKind kind)
    {
        (Vector3 Point, bool Inside)[] cases = kind switch
        {
            ColliderShapeKind.Sphere => [(new(.2f, .1f, -.1f), true), (new(.4f, .4f, 0), false), (new(.499f, 0, 0), true), (new(.501f, 0, 0), false)],
            ColliderShapeKind.Box => [(new(.2f, -.2f, .3f), true), (new(.29f, .24f, .41f), false), (new(0, .249f, 0), true), (new(0, .251f, 0), false)],
            ColliderShapeKind.Plane => [(new(1f, -.5f, 2f), true), (new(1f, .5f, 2f), false), (new(0, -.001f, 0), true), (new(0, .001f, 0), false)],
            ColliderShapeKind.Cylinder => [(new(.2f, .3f, .1f), true), (new(.25f, 0, .25f), false), (new(0, .399f, 0), true), (new(0, .401f, 0), false),
                (new(.299f, 0, 0), true), (new(.301f, 0, 0), false)],
            ColliderShapeKind.Tube => [(new(.4f, 0, 0), true), (new(.6f, 0, 0), false), (new(.499f, 0, 0), true), (new(.501f, 0, 0), false),
                (new(.301f, 0, 0), true), (new(.299f, 0, 0), false), (Vector3.Zero, false), (new(0, .2f, 0), false),
                (new(.4f, .399f, 0), true), (new(.4f, .401f, 0), false)],
            ColliderShapeKind.Torus => [(new(.55f, .05f, 0), true), (new(.5f, .15f, 0), false), (new(.599f, 0, 0), true), (new(.601f, 0, 0), false),
                (new(0, 0, .401f), true), (new(0, 0, .399f), false), (Vector3.Zero, false)],
            _ => [(new(.35f, 0, 0), true), (new(.45f, 0, 0), false), (new(.399f, 0, 0), true), (new(.401f, 0, 0), false),
                (new(.301f, 0, 0), true), (new(.299f, 0, 0), false), (Vector3.Zero, false), (new(.25f, .399f, 0), true),
                (new(.25f, .401f, 0), false)]
        };
        var (collider, queries) = SingleShape(kind);
        var results = new QueryResults<int>();
        queries.Contains(cases.Select(c => c.Point).ToArray(), results, QueryUser.Chambers);
        Assert.Equal(cases.Length, results.Inputs);
        Assert.Equal(cases.Count(c => c.Inside), results.Count);
        for (var i = 0; i < cases.Length; i++)
            Assert.True(cases[i].Inside ? results.Of(i).SequenceEqual([collider.Index]) : results.Of(i).IsEmpty,
                $"{kind} point {cases[i].Point}: expected {(cases[i].Inside ? "inside" : "outside")}, got [{string.Join(", ", results.Of(i).ToArray())}]");
    }

    // ---- E3: segment casts ------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(11, 48, 2f)]
    [InlineData(29, 160, 6f)]
    public void SegmentCastCrossingsMatchTheirReferenceInOrder(int seed, int colliders, float width)
    {
        var scene = Scene.Seeded(seed, colliders, width);
        var (index, queries) = scene.Index();
        for (var substep = 0; substep < 30; substep++) scene.Advance(substep, index);
        var random = new Random(seed + 2);
        var segments = Enumerable.Range(0, 64).Select(_ => (scene.RandomPoint(random), scene.RandomPoint(random))).ToArray();
        var results = new QueryResults<SegmentCrossing>();
        queries.SegmentCast(segments, results, QueryUser.Airflow);
        var reference = new QueryResults<SegmentCrossing>();
        var crossings = 0;
        for (var i = 0; i < segments.Length; i++)
        {
            reference.Clear();
            reference.BeginInput();
            foreach (var collider in scene.Present.Where(c => c.Participation == CollisionParticipation.Enabled))
                SegmentCrossings.Cast(collider, segments[i].Item1, segments[i].Item2, reference);
            var expected = reference.Of(0).ToArray().OrderBy(c => c.Entry).ThenBy(c => c.Collider).ToArray();
            Assert.Equal(expected, results.Of(i).ToArray());
            crossings += expected.Length;
        }
        Assert.True(crossings > 10, $"only {crossings} crossings over 64 segments");

        // Boundary: a segment starting inside a collider enters at t = 0 and starts inside; a segment grazing a tube's outer wall 5 µm
        // outside finishes within the step budget and crosses nothing (an exhausted budget would report an Unresolved crossing).
        var inside = SingleCast(ColliderShapeKind.Box, Vector3.Zero, new Vector3(1, 0, 0));
        Assert.True(inside is [{ Entry: 0f, StartsInside: true, Kind: CrossingKind.Material }], "a segment from inside a box");
        Assert.Empty(SingleCast(ColliderShapeKind.Tube, new Vector3(-1, 0, .5f + 5e-6f), new Vector3(1, 0, .5f + 5e-6f)));

        // Zero-length segments (an airflow sample on its source's axis takes one, by signed distance): a point strictly inside a box's
        // material crosses it as [0, 0], starting inside; a point outside it, or in a tube's bore, crosses nothing (failure: a sample on
        // the axis shadowed by its own clear air, or never by the wall it sits in).
        Assert.True(SingleCast(ColliderShapeKind.Box, Vector3.Zero, Vector3.Zero) is
            [{ Entry: 0f, Exit: 0f, StartsInside: true, Kind: CrossingKind.Material }], "a zero-length segment inside a box");
        Assert.Empty(SingleCast(ColliderShapeKind.Box, new Vector3(1, 0, 0), new Vector3(1, 0, 0)));
        Assert.Empty(SingleCast(ColliderShapeKind.Tube, Vector3.Zero, Vector3.Zero));

        // Budget boundary (D9): the same 5 µm graze of a 12 m tube's outer wall needs about 4√(2R/resolution) ≈ 5,600 evaluations (the
        // 0.5 m graze above, about 1,150), more than the 4,096 budget, so the cast ends with one Unresolved crossing from where the march
        // stopped, past the tangent point, to t = 1 (failure: a march that runs on unbounded, or reports a resolved miss).
        var tube = new Scene();
        tube.Collider(tube.Body(Vector3.Zero, Quaternion.Identity, RigidMotionKind.Static), ColliderShapeKind.Tube, 12f, new(11.8f, .4f, 0));
        var (_, wide) = tube.Index();
        var exhausted = new QueryResults<SegmentCrossing>();
        wide.SegmentCast([(new Vector3(-10, 0, 12f + 5e-6f), new Vector3(10, 0, 12f + 5e-6f))], exhausted, QueryUser.Airflow);
        Assert.True(exhausted.Of(0) is [{ Kind: CrossingKind.Unresolved, Exit: 1f, Entry: > .5f and < 1f }],
            $"the 12 m graze: {string.Join(", ", exhausted.Of(0).ToArray())}");
    }

    // ---- E3b: literal analytic crossings ----------------------------------------------------------------------------------------

    /// <summary>Each kind's crossings of a literal segment sit at its analytic surfaces (the shapes are named on
    /// <see cref="SingleCast"/>). Every segment but the plane's runs along x from −1 to 1 through the origin; the plane's runs down y from
    /// 1 to −1. Positions are compared on the segment's axis within 0.1 mm: under half the thinnest admitted solid (1/256 m), so a crossing
    /// on the wrong wall or face fails. Entry normals within 0.001 of the analytic outward normal (a wrong face or wall is off by at least
    /// 0.24, the frustum's taper).</summary>
    [Theory]
    [InlineData(ColliderShapeKind.Sphere)]
    [InlineData(ColliderShapeKind.Box)]
    [InlineData(ColliderShapeKind.Plane)]
    [InlineData(ColliderShapeKind.Cylinder)]
    [InlineData(ColliderShapeKind.Tube)]
    [InlineData(ColliderShapeKind.Torus)]
    [InlineData(ColliderShapeKind.Frustum)]
    public void EachShapeKindsCrossingsSitAtItsAnalyticSurfaces(ColliderShapeKind kind)
    {
        var plane = kind == ColliderShapeKind.Plane;
        var (from, to) = plane ? (new Vector3(0, 1, 0), new Vector3(0, -1, 0)) : (new Vector3(-1, 0, 0), new Vector3(1, 0, 0));
        var outerTaper = Vector3.Normalize(new Vector3(-1, .25f, 0));
        var innerTaper = Vector3.Normalize(new Vector3(-1, -.25f, 0));
        (float Entry, float Exit, int Feature, Vector3 Normal)[] expected = kind switch
        {
            ColliderShapeKind.Sphere => [(-.5f, .5f, 0, -Vector3.UnitX)],
            ColliderShapeKind.Box => [(-.3f, .3f, 1, -Vector3.UnitX)],
            ColliderShapeKind.Plane => [(0f, -1f, 0, Vector3.UnitY)],
            ColliderShapeKind.Cylinder => [(-.3f, .3f, 0, -Vector3.UnitX)],
            ColliderShapeKind.Tube => [(-.5f, -.3f, 0, -Vector3.UnitX), (.3f, .5f, 0, -Vector3.UnitX)],
            ColliderShapeKind.Torus => [(-.6f, -.4f, 0, -Vector3.UnitX), (.4f, .6f, 0, -Vector3.UnitX)],
            _ => [(-.4f, -.3f, 0, outerTaper), (.3f, .4f, 0, innerTaper)]
        };
        var crossings = SingleCast(kind, from, to);
        Assert.Equal(expected.Length, crossings.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            var (entry, exit) = (from + crossings[i].Entry * (to - from), from + crossings[i].Exit * (to - from));
            var (entryCoordinate, exitCoordinate) = plane ? (entry.Y, exit.Y) : (entry.X, exit.X);
            Assert.True(MathF.Abs(entryCoordinate - expected[i].Entry) <= 1e-4f, $"{kind} crossing {i} enters at {entryCoordinate}, analytic {expected[i].Entry}");
            Assert.True(MathF.Abs(exitCoordinate - expected[i].Exit) <= 1e-4f, $"{kind} crossing {i} exits at {exitCoordinate}, analytic {expected[i].Exit}");
            Assert.Equal(CrossingKind.Material, crossings[i].Kind);
            Assert.Equal(expected[i].Feature, crossings[i].Feature);
            Assert.True(Vector3.Distance(expected[i].Normal, crossings[i].Normal) <= 1e-3f,
                $"{kind} crossing {i} normal {crossings[i].Normal}, analytic {expected[i].Normal}");
        }
        // Hollow bores are not material: a segment along the axis through the bore crosses nothing.
        if (kind is ColliderShapeKind.Tube or ColliderShapeKind.Frustum or ColliderShapeKind.Torus)
            Assert.Empty(SingleCast(kind, new Vector3(0, -1, 0), new Vector3(0, 1, 0)));
    }

    /// <summary>Every face of <see cref="SingleCast"/>'s box and both caps of its cylinder report the face entered: a segment from 1 m
    /// outside along the face's inward normal through the centre enters at the face and exits at the opposite one (within 0.1 mm, as
    /// E3b), with the face's feature (box: 2 × axis, plus 0 for the + face and 1 for the − face; cylinder: 1 top, 2 bottom) and its
    /// outward normal (within 0.001; a neighbouring face's normal is off by √2). Failure: a swapped or wrong face feature or normal,
    /// which a consumer would read as the wrong surface.</summary>
    [Fact]
    public void EveryBoxFaceAndCylinderCapReportsItsFeatureAndNormal()
    {
        (ColliderShapeKind Kind, Vector3 Outward, float Depth, int Feature)[] faces =
        [
            (ColliderShapeKind.Box, Vector3.UnitX, .3f, 0), (ColliderShapeKind.Box, -Vector3.UnitX, .3f, 1),
            (ColliderShapeKind.Box, Vector3.UnitY, .25f, 2), (ColliderShapeKind.Box, -Vector3.UnitY, .25f, 3),
            (ColliderShapeKind.Box, Vector3.UnitZ, .4f, 4), (ColliderShapeKind.Box, -Vector3.UnitZ, .4f, 5),
            (ColliderShapeKind.Cylinder, Vector3.UnitY, .4f, 1), (ColliderShapeKind.Cylinder, -Vector3.UnitY, .4f, 2)
        ];
        foreach (var (kind, outward, depth, feature) in faces)
        {
            var crossing = Assert.Single(SingleCast(kind, outward, -outward));
            var (entry, exit) = (Vector3.Dot(outward * (1f - 2f * crossing.Entry), outward), Vector3.Dot(outward * (1f - 2f * crossing.Exit), outward));
            Assert.True(MathF.Abs(entry - depth) <= 1e-4f, $"{kind} face {outward}: entered at {entry}, analytic {depth}");
            Assert.True(MathF.Abs(exit + depth) <= 1e-4f, $"{kind} face {outward}: exited at {exit}, analytic {-depth}");
            Assert.Equal(feature, crossing.Feature);
            Assert.True(Vector3.Distance(outward, crossing.Normal) <= 1e-3f, $"{kind} face {outward}: normal {crossing.Normal}");
        }
    }

    private static SegmentCrossing[] SingleCast(ColliderShapeKind kind, Vector3 from, Vector3 to)
    {
        var (_, queries) = SingleShape(kind);
        var results = new QueryResults<SegmentCrossing>();
        queries.SegmentCast([(from, to)], results, QueryUser.Airflow);
        return results.Of(0).ToArray();
    }

    /// <summary>One collider of <paramref name="kind"/> at the origin, axis +Y: sphere r 0.5; box half-extents (0.3, 0.25, 0.4); plane
    /// n = +Y; cylinder r 0.3, half-length 0.4; tube r_o 0.5, r_i 0.3, half-length 0.4; torus R 0.5, solid tube r_o 0.1, full sweep;
    /// frustum r_0 0.5 at −h, wall 0.1, r_1 0.3 at +h, h 0.4 (outer 0.4 and inner 0.3 at y = 0).</summary>
    private static (SimCollider Collider, SpatialQueries Queries) SingleShape(ColliderShapeKind kind)
    {
        var scene = new Scene();
        var body = scene.Body(Vector3.Zero, Quaternion.Identity, RigidMotionKind.Static);
        var collider = kind switch
        {
            ColliderShapeKind.Sphere => scene.Collider(body, ColliderShapeKind.Sphere, .5f),
            ColliderShapeKind.Box => scene.Collider(body, ColliderShapeKind.Box, half: new(.3f, .25f, .4f)),
            ColliderShapeKind.Plane => scene.Collider(body, ColliderShapeKind.Plane),
            ColliderShapeKind.Cylinder => scene.Collider(body, ColliderShapeKind.Cylinder, .3f, new(0, .4f, 0)),
            ColliderShapeKind.Tube => scene.Collider(body, ColliderShapeKind.Tube, .5f, new(.3f, .4f, 0)),
            ColliderShapeKind.Torus => scene.Collider(body, ColliderShapeKind.Torus, .5f, new(0, .1f, ColliderDeclaration.FullSweep)),
            ColliderShapeKind.Frustum => scene.Collider(body, ColliderShapeKind.Frustum, .5f, new(.1f, .4f, .3f)),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        var (_, queries) = scene.Index();
        return (collider, queries);
    }

    // ---- E3c: batched casts -----------------------------------------------------------------------------------------------------

    [Fact]
    public void ABatchOfCastsEqualsTheSingleCastsAndAllocatesNothing()
    {
        var scene = Scene.Seeded(11, 48, 2f);
        var (index, queries) = scene.Index();
        for (var substep = 0; substep < 10; substep++) scene.Advance(substep, index);
        var random = new Random(5);
        var segments = Enumerable.Range(0, 64).Select(_ => (scene.RandomPoint(random), scene.RandomPoint(random))).ToArray();
        var batch = new QueryResults<SegmentCrossing>();
        var first = ThreadAllocations.During([MethodImpl(MethodImplOptions.AggressiveOptimization)] () =>
            queries.SegmentCast(segments, batch, QueryUser.Airflow));
        var single = new QueryResults<SegmentCrossing>();
        for (var i = 0; i < segments.Length; i++)
        {
            queries.SegmentCast(segments.AsSpan(i, 1), single, QueryUser.Airflow);
            Assert.Equal(single.Of(0).ToArray(), batch.Of(i).ToArray());
        }
        queries.SegmentCast(segments, batch, QueryUser.Airflow);
        Assert.Equal(0L, ThreadAllocations.During([MethodImpl(MethodImplOptions.AggressiveOptimization)] () =>
        {
            for (var repeat = 0; repeat < 100; repeat++) queries.SegmentCast(segments, batch, QueryUser.Airflow);
        }));
        // Control: the first batch grew the result columns, so the measurement can see an allocation.
        Assert.True(first > 0, "the first batch allocated nothing, so the allocation read cannot see growth");
    }

    /// <summary>A batch of points equals the same points queried one at a time, and once its result columns have grown, repeating the
    /// batch allocates nothing (as E3c for casts). Failure: a per-point or per-hit allocation, which liquid streams querying many points a
    /// tick would turn into collector pauses.</summary>
    [Fact]
    public void ABatchOfPointsEqualsTheSinglePointsAndAllocatesNothing()
    {
        var scene = Scene.Seeded(11, 48, 2f);
        var (index, queries) = scene.Index();
        for (var substep = 0; substep < 10; substep++) scene.Advance(substep, index);
        var random = new Random(7);
        var points = Enumerable.Range(0, 64).Select(_ => scene.RandomPoint(random)).ToArray();
        var batch = new QueryResults<int>();
        var first = ThreadAllocations.During([MethodImpl(MethodImplOptions.AggressiveOptimization)] () =>
            queries.Contains(points, batch, QueryUser.Chambers));
        Assert.True(batch.Count > 0, "precondition: no point lay in any collider");
        var single = new QueryResults<int>();
        for (var i = 0; i < points.Length; i++)
        {
            queries.Contains(points.AsSpan(i, 1), single, QueryUser.Chambers);
            Assert.Equal(single.Of(0).ToArray(), batch.Of(i).ToArray());
        }
        queries.Contains(points, batch, QueryUser.Chambers);
        Assert.Equal(0L, ThreadAllocations.During([MethodImpl(MethodImplOptions.AggressiveOptimization)] () =>
        {
            for (var repeat = 0; repeat < 100; repeat++) queries.Contains(points, batch, QueryUser.Chambers);
        }));
        // Control: the first batch grew the result columns, so the measurement can see an allocation.
        Assert.True(first > 0, "the first batch allocated nothing, so the allocation read cannot see growth");
    }

    // ---- E4: a tilted plane, through a Run --------------------------------------------------------------------------------------

    /// <summary>A static plane tilted 15° about z through the origin (D7: its tight box is the half-space within ±100 m, not a +Y slab).
    /// A 0.2 m box (μ 0.5, above tan 15°) set 1 mm off the surface where it is 0.5 m above the plane's point, and a 0.1 m ball beside it,
    /// run for 1 s. From tick 10 the box stays supported: its centre stands its half height above the plane within δ_rest = 1/512 m, so
    /// no contact is deeper than δ_rest (failure: the old +Y box, topped at the point's height + 0.05 m, culls the box's plane pair and
    /// it falls through, metres). The ball rolls down the slope (more than 0.5 m; a ≈ g sin 15° · 5/7 gives about 0.9 m) with its centre
    /// at r from the plane within 5 mm (the Temporary Penetration envelope). Control: the same box on the +Y bench, same band.</summary>
    [Fact]
    public void ABoxRestsOnATiltedPlaneAndABallRollsDownIt()
    {
        const float rest = 1f / 512f;
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 12f);
        var normal = Vector3.Transform(Vector3.UnitY, turn);
        var slope = Vector3.Transform(Vector3.UnitX, turn);
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        var scene = new LawScene(bench: false);
        scene.StaticPlane(Vector3.Zero, turn, material);
        var surface = slope * (.5f / slope.Y);
        var box = scene.Box(surface + normal * .101f, new(.1f), 1f, material, turn);
        var ball = scene.Sphere(surface + new Vector3(0, 0, 1f) + normal * .101f, .1f, 1f, material, Vector3.Zero, Vector3.Zero, 0f,
            LawScene.Gravity);
        var world = scene.Admit();
        var start = world.Initial(ball).Position;
        var (boxLow, boxHigh, ballLow, ballHigh) = (float.PositiveInfinity, float.NegativeInfinity, float.PositiveInfinity, float.NegativeInfinity);
        var end = world.Step(120, (tick, state) =>
        {
            if (tick < 10) return;
            var boxHeight = Vector3.Dot(state[box].Position, normal);
            var ballHeight = Vector3.Dot(state[ball].Position, normal);
            (boxLow, boxHigh) = (MathF.Min(boxLow, boxHeight), MathF.Max(boxHigh, boxHeight));
            (ballLow, ballHigh) = (MathF.Min(ballLow, ballHeight), MathF.Max(ballHigh, ballHeight));
        });
        Assert.True(boxLow >= .1f - rest && boxHigh <= .1f + rest, $"the tilted box's centre stood {boxLow}–{boxHigh} m above the plane");
        Assert.True(ballLow >= .1f - .005f && ballHigh <= .1f + .005f, $"the ball's centre stood {ballLow}–{ballHigh} m above the plane");
        var downhill = -Vector3.Dot(end[ball].Position - start, slope);
        Assert.True(downhill > .5f, $"the ball rolled {downhill} m down the slope");

        var bench = new LawScene();
        var benchBox = bench.Box(new(0f, LawScene.BenchY + .101f, 0f), new(.1f), 1f, material);
        var (benchLow, benchHigh) = (float.PositiveInfinity, float.NegativeInfinity);
        bench.Admit().Step(120, (tick, state) =>
        {
            if (tick < 10) return;
            var height = state[benchBox].Position.Y - LawScene.BenchY;
            (benchLow, benchHigh) = (MathF.Min(benchLow, height), MathF.Max(benchHigh, height));
        });
        Assert.True(benchLow >= .1f - rest && benchHigh <= .1f + rest, $"the bench box's centre stood {benchLow}–{benchHigh} m above it");
    }

    // ---- E5b (index part): fat boxes --------------------------------------------------------------------------------------------

    /// <summary>On R1's 8 × 8 resting grid after 1 s no leaf is reinserted on any of ten ticks (a resting body's margin box never leaves
    /// its fat box F = T ± 2m, m = 4 mm). A ball rolling at 1 m/s for 1 s is reinserted at least once per 0.05 m it travels (failure: a
    /// stale fat box, which would miss its new neighbours) and its floor pair is L3's one candidate on every pass, four a tick (failure:
    /// a pass that drops it, after which the ball would fall through). Boundary, on the index: a resting box moved 5 mm, beyond its 4 mm
    /// margin inside F, is reinserted on that sync; moved 3 mm, it is not.</summary>
    [Fact]
    public void RestingLeavesStayAndMovingLeavesAreReinserted()
    {
        var grid = RowKernelPerformanceFixtures.RestingGrid(8);
        var restingReinsertions = new List<long>();
        StepFixture(grid.Physics, 130, (tick, diagnostics, _) => { if (tick > 120) restingReinsertions.Add(diagnostics.Reinsertions); });
        Assert.All(restingReinsertions, count => Assert.Equal(0, count));

        var scene = new LawScene(bench: false);
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        scene.StaticBox(new(0f, -.5f, 0f), new(5f, .5f, 5f), material: material);
        var ball = scene.Sphere(new(-1f, .1f, 0f), .1f, 1f, material, new(1f, 0f, 0f), new(0f, 0f, -10f), 0f, LawScene.Gravity);
        var admitted = scene.Admit();
        var reinsertions = 0L;
        var floorPairs = new List<long>();
        var end = StepFixture(admitted.Scene, 120, (_, diagnostics, _) =>
        {
            reinsertions += diagnostics.Reinsertions;
            floorPairs.Add(diagnostics.CandidatePairs);
        });
        var travelled = end[ball].Position.X - admitted.Initial(ball).Position.X;
        Assert.True(travelled > .5f, $"the ball travelled only {travelled} m");
        Assert.True(reinsertions >= travelled / .05f, $"{reinsertions} reinsertions over {travelled} m");
        Assert.All(floorPairs, pairs => Assert.Equal(4, pairs));

        Assert.Equal(1, NudgedReinsertions(.005f));
        Assert.Equal(0, NudgedReinsertions(.003f));
    }

    private static long NudgedReinsertions(float shift)
    {
        var scene = new Scene();
        var box = scene.Body(new Vector3(0, .1f, 0), Quaternion.Identity, RigidMotionKind.Dynamic);
        scene.Collider(box, ColliderShapeKind.Box, half: new(.1f));
        var (index, _) = scene.Index();
        index.Sync();
        box.Px += shift;
        index.Sync();
        return index.Diagnostics.Reinsertions;
    }

    /// <summary>Steps <paramref name="physics"/> through the production engine for <paramref name="ticks"/> ticks, handing each tick's
    /// solver diagnostics read to <paramref name="observe"/>.</summary>
    internal static LawState StepFixture(IPhysicsSceneDeclaration physics, int ticks, Action<int, SolverDiagnostics, LawState> observe)
    {
        var world = new LawWorld(physics, PhysicsGpuAbi.Admission(physics, new(1),
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1))), SimulationCadence.Hz120);
        WorkshopPhysicsEngine engine = null!;
        return world.Step(ticks, (tick, state) => observe(tick, engine.RowDiagnostics, state), supplied: true, prepare: e => engine = e);
    }

    // ---- E5: discard and reset, through Runs ---------------------------------------------------------------------------------------

    /// <summary>A mixed scene run for 1 s: six balls rolling at 1 m/s in a row towards a static wall that carries a contact work (target
    /// 2 m/s, admission 0.05 m/s, 50 J store) and two more colliding head on, on a floor; a fan pushing a floating receiver; and a
    /// finite-work chamber whose payload is released at tick 30, so the chamber's phase and occupancy change. The plain run is compared
    /// with a run that discards a candidate tick before the committed one at ticks 30 (the release tick) and 60, each after a tick that
    /// reinserted at least two leaves, and with a run of the same engine restarted from the admitted world after a first 1 s run (a
    /// reset that keeps the engine). Every tick: the decoded chamber region (phase, occupancy, candidate, departing), the actuator's
    /// occurrence count, last result and payload, and the contact-work occurrences (work, collider, target, sequence, event ordinal and
    /// effect, in event order) are equal; the fan's work is within 1 % of the plain run's (a leaked receiver or line-of-sight result
    /// changes it by its whole push). Every body ends within 1 mm of the plain run (a leaked contact moves bodies by centimetres).
    /// Preconditions on the plain run: the chamber's phase changes, the contact work pays and the fan does work. This covers tree and
    /// query state carried across a discard or a reset, read through those decoded outputs; it does not compare every value a tick
    /// writes.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DiscardAndResetLeaveTheSameRun(bool reset)
    {
        var scene = new LawScene(bench: false);
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        scene.StaticBox(new(0f, -.5f, 0f), new(5f, .5f, 5f), material: material);
        var bodies = new List<GpuBodyId>();
        for (var i = 0; i < 6; i++)
            bodies.Add(scene.Sphere(new(-2f + .4f * i, .1f, -1f), .1f, 1f, material, new(1f, 0f, 0f), new(0f, 0f, -10f), 0f, LawScene.Gravity));
        bodies.Add(scene.Sphere(new(-1f, .1f, 0f), .1f, 1f, material, new(1f, 0f, 0f), new(0f, 0f, -10f), 0f, LawScene.Gravity));
        bodies.Add(scene.Sphere(new(1f, .1f, 0f), .1f, 1f, material, new(-1f, 0f, 0f), new(0f, 0f, 10f), 0f, LawScene.Gravity));
        var wall = scene.StaticBox(new(.6f, .2f, -1f), new(.1f, .2f, .5f), material: material);
        scene.ContactWork(wall, new(BodyTargetKind.AllDynamic, default), 2f, 50f, .05f, ContactWorkDeclaration.MinimumCooldownPhysicalSteps);
        var nozzle = scene.StaticBox(new(0f, 1f, 1f), new(.05f), material: material);
        scene.Airflow(nozzle, new(ContinuousWorkInputKind.Store, scene.EnergyStore(nozzle, 1e6f, 1e6f), default, default, 0, true));
        var receiver = scene.Sphere(new(1f, 1f, 1f), .1f, 1f, material, Vector3.Zero, Vector3.Zero, 0f, 0f);
        scene.AirflowTarget(receiver);
        bodies.Add(receiver);
        var frame = scene.StaticBox(new(2f, .6f, -2f), new(.1f), material: material, colliderOffset: new(0f, -2f, 0f));
        // A 0.35 m payload (0.7 m wide, inside the chamber's 0.6–0.84 m width band) seats; a 0.3 m one sits on the band's floor and stays loading.
        var payload = scene.Sphere(new(2f, .6f, -2f), .35f, 1f, material, Vector3.Zero, Vector3.Zero, 0f, 0f);
        var actuator = scene.FiniteWork(frame, payload, 45f, 45f);
        bodies.Add(payload);
        var world = scene.Admit();
        var occurrence = new ActivationOccurrence(ActivationOccurrenceKind.Contact, new(1), new(0, 0f),
            new(new(1), frame, new(1), new(0, 0f), new(0f), ActivationCauseKind.Physical));
        PhysicalRequestInput[] release = [new(PhysicalRequestTarget.ForActuator(actuator), PhysicalRequestOperation.Release, occurrence)];

        var (plain, plainTicks) = Run(new WorkshopPhysicsEngine(), discards: false);
        Assert.True(plainTicks.Select(t => t.Chamber.Phase).Distinct().Count() > 1,
            $"precondition: the chamber's phase never changed (phases {string.Join(", ", plainTicks.Select(t => t.Chamber.Phase).Distinct())}; " +
            $"actuator at the end {plainTicks[^1].Actuator}; occupancy {string.Join(", ", plainTicks.Select(t => t.Chamber.Occupancy).Distinct())})");
        Assert.True(plainTicks.Any(t => t.Contacts.Any(c => c.Effect == ContactWorkEffect.Paid)), "precondition: the contact work never paid");
        Assert.True(plainTicks.Any(t => t.FanWork > 0f), "precondition: the fan did no work");
        WorkshopPhysicsEngine engine = new();
        if (reset) _ = Run(engine, discards: false);
        var (other, otherTicks) = Run(engine, discards: !reset);
        for (var tick = 0; tick < plainTicks.Count; tick++)
        {
            var (expected, actual) = (plainTicks[tick], otherTicks[tick]);
            Assert.Equal(expected.Chamber, actual.Chamber);
            Assert.Equal(expected.Actuator, actual.Actuator);
            Assert.Equal(expected.Contacts, actual.Contacts);
            Assert.True(MathF.Abs(actual.FanWork - expected.FanWork) <= .01f * MathF.Abs(expected.FanWork) + 1e-6f,
                $"tick {tick + 1}: the fan did {actual.FanWork} J, plain run {expected.FanWork} J");
        }
        foreach (var body in bodies)
        {
            var (expected, actual) = (LawState.Read(world.Scene, plain, body).Position, LawState.Read(world.Scene, other, body).Position);
            Assert.True(Vector3.Distance(expected, actual) <= .001f, $"body {body.Value}: {actual}, plain run {expected}");
        }

        (byte[] End, List<RunTick> Ticks) Run(WorkshopPhysicsEngine engine, bool discards)
        {
            var source = (byte[])world.Admitted.Clone();
            var candidate = new byte[source.Length];
            var scratch = new byte[source.Length];
            var interactions = world.InitialInteractions;
            var held = world.Held(true);
            var ticks = new List<RunTick>();
            for (var tick = 1; tick <= 120; tick++)
            {
                var inputs = world.Inputs(source, held);
                if (tick == 30) inputs = inputs with { PhysicalRequests = release };
                if (discards && tick is 30 or 60)
                {
                    Assert.True(engine.RowDiagnostics.Reinsertions >= 2, $"tick {tick - 1} reinserted {engine.RowDiagnostics.Reinsertions} leaves");
                    _ = engine.Advance(source, scratch, inputs, interactions);
                    engine.DiscardCarriedState();
                }
                interactions = engine.Advance(source, candidate, inputs, interactions);
                engine.KeepCarriedState();
                (source, candidate) = (candidate, source);
                var work = Assert.Single(PhysicsGpuAbi.ReadFiniteWorkActuators(source));
                ticks.Add(new(Assert.Single(PhysicsGpuAbi.ReadChamberRegions(source)), (work.OccurrenceCount, work.LastResult, work.LastPayload),
                    Assert.Single(PhysicsGpuAbi.ReadAirflow(source)).Work.Value,
                    [.. interactions.Works.Values.OrderBy(o => o.EventOrdinal).ThenBy(o => o.Sequence)
                        .Select(o => (o.Work, o.Collider, o.Target, o.Sequence, o.EventOrdinal, o.Effect))]));
            }
            return (source, ticks);
        }
    }

    /// <summary>One committed tick of E5's Run, decoded: the chamber region, the actuator's occurrence count, last result and payload,
    /// the fan's work and the contact-work occurrences in event order.</summary>
    private sealed record RunTick(ChamberRegionRead Chamber, (uint Count, FiniteWorkRequestResult? Result, GpuBodyId Payload) Actuator,
        float FanWork, (ContactWorkSlot Work, ColliderSlot Collider, GpuBodyId Target, uint Sequence, uint Ordinal, ContactWorkEffect Effect)[] Contacts);

    // ---- E6: guides, through a Run ----------------------------------------------------------------------------------------------

    /// <summary>A guide (local box ±0.3 m, any support height, 4 m/s²) on a static frame at (0, 1, 0), weightless 0.05 m balls at rest,
    /// one tick. A ball whose origin is 0.2 m off the guide's centre along x and whose only collider is offset a further 0.2 m (its surface
    /// 0.15 m beyond its origin, its box clear of the guide's) is guided: a = −4 · 0.2 = −0.8 m/s² along x, so it gains −0.8/120 m/s
    /// in the tick (failure: a cull of the guide's box alone misses it and leaves it at rest; tolerance 5 × 10⁻⁴ m/s, under half that
    /// gap). A ball at x = 0.6, outside the box, stays at rest exactly. Boundary: a ball with its origin on the box's z face (z = 0.3) is
    /// guided (closed box), −1.2/120 m/s along z.</summary>
    [Fact]
    public void AGuideCentresABodyWhoseOriginLiesOutsideItsMaterial()
    {
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, 1f, 0f), new(.05f), material: material);
        scene.Guide(frame, new(-.3f), new(.3f), -16f, 0f, 4f);
        var offset = scene.Sphere(new(.2f, 1f, 0f), .05f, 1f, material, Vector3.Zero, Vector3.Zero, 0f, 0f, colliderOffset: new(.2f, 0f, 0f));
        var outside = scene.Sphere(new(.6f, 1f, 0f), .05f, 1f, material, Vector3.Zero, Vector3.Zero, 0f, 0f);
        var boundary = scene.Sphere(new(0f, 1f, .3f), .05f, 1f, material, Vector3.Zero, Vector3.Zero, 0f, 0f);
        var end = scene.Admit().Step(1);
        const float tolerance = 5e-4f;
        Assert.InRange(end[offset].Velocity.X, -.8f / 120f - tolerance, -.8f / 120f + tolerance);
        Assert.Equal(Vector3.Zero, end[outside].Velocity);
        Assert.InRange(end[boundary].Velocity.Z, -1.2f / 120f - tolerance, -1.2f / 120f + tolerance);
    }

    // ---- E7: compliant surfaces, through Runs -----------------------------------------------------------------------------------

    /// <summary>A compliant bed (footprint ±1.2 × ±0.9 m, rest plane at y = 0.2, stroke 0.65 m, arrival depth 0.1 m, 300 N/m, ζ 0.12) on
    /// a static frame 5 m below, nothing else under it; one weightless elastic body per Run, read through its committed samples.
    /// <list type="bullet">
    /// <item>Side exit and deep re-entry: a 0.2 × 0.1 × 0.2 m box starts with its trailing corners over the bed about 0.1 m above its
    /// plane, moving (3, −0.42, 0) m/s. Those corners leave the footprint 0.1 m above the plane on the substep after one where they were
    /// still over it, and its box then lies beyond the footprint prism, so only the engaged set visits it (failure: a row left OnTop).
    /// An elastic wall 1.3 m beyond the edge returns it, and it re-enters 0.2 m below the plane, deeper than the arrival depth.
    /// Samples: some OnTop on tick 1, all Outside on tick 12 (beyond the edge), never OnTop after the bounce, all Under on tick 120
    /// (wholly over the bed); never pushed: its vertical velocity stays −0.42 m/s within 0.01 m/s (a stale OnTop row at 0.2 m depth
    /// pushes 60 N, 0.5 m/s a tick).</item>
    /// <item>Control: the same box entering from the side 0.05 m below the plane, within the arrival depth, is OnTop once over.</item>
    /// <item>A 0.05 m ball dropped from 1 m over the bed arrives OnTop (all samples OnTop on the first tick below the plane) and
    /// rebounds (rising faster than 1 m/s later in the second).</item>
    /// </list></summary>
    [Fact]
    public void ASideExitAboveTheBedReentersUnderAndADropArrivesOnTop()
    {
        var elastic = new LawMaterial(1f, 0f, 0f, 0f);
        var half = new Vector3(.1f, .05f, .1f);
        var exit = BedRun(scene =>
        {
            scene.StaticBox(new(2.6f, 0f, 0f), new(.1f, 1.5f, 1.5f), material: elastic);
            return scene.Box(new(1.259f, .3569f, 0f), half, 1f, elastic, velocity: new(3f, -.42f, 0f), gravity: 0f);
        });
        Assert.Contains(CompliantSampleState.OnTop, exit[0].Samples);
        Assert.True(exit[11].Body.Position.X - half.X > 1.21f + .004f, "precondition: the box is beyond the footprint prism on tick 12");
        Assert.All(exit[11].Samples, state => Assert.Equal(CompliantSampleState.Outside, state));
        var bounced = exit.FindIndex(tick => tick.Body.Velocity.X < 0f);
        Assert.True(bounced > 0, "precondition: the wall returned the box");
        Assert.All(exit.Skip(bounced), tick => Assert.DoesNotContain(CompliantSampleState.OnTop, tick.Samples));
        Assert.True(exit[^1].Body.Position.X + half.X < 1.2f, "precondition: the box is wholly over the bed on tick 120");
        Assert.All(exit[^1].Samples, state => Assert.Equal(CompliantSampleState.Under, state));
        Assert.All(exit, tick => Assert.InRange(tick.Body.Velocity.Y, -.42f - .01f, -.42f + .01f));

        var side = BedRun(scene => scene.Box(new(1.5f, .2f, 0f), half, 1f, elastic, velocity: new(-1f, 0f, 0f), gravity: 0f));
        Assert.True(side[59].Body.Position.X + half.X < 1.2f, "precondition: the side entry is wholly over the bed on tick 60");
        Assert.All(side[59].Samples, state => Assert.Equal(CompliantSampleState.OnTop, state));

        var drop = BedRun(scene => scene.Sphere(new(0f, 1.25f, 0f), .05f, 1f, new LawMaterial(0f, .1f, .5f, 0f), Vector3.Zero, Vector3.Zero,
            0f, LawScene.Gravity));
        var arrival = drop.FindIndex(tick => tick.Body.Position.Y - .05f < .2f);
        Assert.True(arrival > 0, "precondition: the ball reached the bed's plane");
        Assert.All(drop[arrival].Samples, state => Assert.Equal(CompliantSampleState.OnTop, state));
        Assert.True(drop.Skip(arrival).Max(tick => tick.Body.Velocity.Y) > 1f, "the dropped ball did not rebound");
    }

    /// <summary>One tick of a bed Run: the only dynamic body's pose and its four committed sample states.</summary>
    private sealed record BedTick(LawBody Body, CompliantSampleState[] Samples);

    /// <summary>Runs E7's bed with the one dynamic body <paramref name="add"/> declares for 120 ticks.</summary>
    private static List<BedTick> BedRun(Func<LawScene, GpuBodyId> add)
    {
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, -5f, 0f), new(.1f));
        scene.CompliantSurface(frame, 1.2f, .9f, 5.2f, .65f, .1f, 300f, .12f);
        var body = add(scene);
        var run = new List<BedTick>();
        scene.Admit().Step(120, (_, state) => run.Add(new(state[body],
            [.. Enumerable.Range(0, PhysicsGpuAbi.CompliantSampleCount).Select(i => PhysicsGpuAbi.ReadCompliantSample(state.World, 0, 0, i).State)])));
        return run;
    }

    // ---- E8, E8b: airflow line of sight, through Runs ------------------------------------------------------------------------------

    public enum LineOfSightObstacle { BoreAlongStream, WallAcross, WallOffSegment, ExcludedWall }

    /// <summary>A fan on a frame at (0, 5, 0) blows along +x at a ball receiver at (1, 5, 0); its one sample is the ball's centre, so its
    /// segment always crosses the ball's own collider (and starts inside the excluded frame). A tube whose bore lies along the stream,
    /// a wall 0.01 m beside the segment and a wall of the fan's own frame that the source declares an internal occluder (exclusions
    /// must be the source element's own colliders) leave the sample reached (the ball is pushed); a wall across the segment blocks it
    /// (no work, no push).</summary>
    [Theory]
    [InlineData(LineOfSightObstacle.BoreAlongStream)]
    [InlineData(LineOfSightObstacle.WallAcross)]
    [InlineData(LineOfSightObstacle.WallOffSegment)]
    [InlineData(LineOfSightObstacle.ExcludedWall)]
    public void AirflowPassesABoreAndStopsAtAWallButNotAtItsReceiverOrExclusions(LineOfSightObstacle obstacle)
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0, 5, 0), new(.1f));
        var ball = scene.Sphere(new(1, 5, 0), .1f, 1, LawMaterial.Domino, default, default, 0, 0);
        // The tube's axis (local +Y) turned onto the stream (+x): outer radius 0.2, bore 0.1, half-length 0.1.
        var alongStream = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2);
        var across = new Vector3(.02f, .3f, .3f);
        var wall = obstacle switch
        {
            LineOfSightObstacle.BoreAlongStream => scene.ColliderOf(scene.StaticHollow(ColliderShapeKind.Tube, new(.5f, 5, 0), alongStream, .2f,
                new(.1f, .1f, 0), LawMaterial.Bench)),
            LineOfSightObstacle.WallOffSegment => scene.ColliderOf(scene.StaticBox(new(.5f, 5.31f, 0), across)),
            LineOfSightObstacle.WallAcross => scene.ColliderOf(scene.StaticBox(new(.5f, 5, 0), across)),
            _ => scene.ChildCollider(frame, ColliderShapeKind.Box, new(.5f, 0, 0), 0, across)
        };
        var store = scene.EnergyStore(frame, 10, 10);
        GpuColliderId[] exclusions = obstacle == LineOfSightObstacle.ExcludedWall ? [wall] : [];
        scene.Airflow(frame, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), exclusions: exclusions);
        scene.AirflowTarget(ball);
        var result = scene.Admit().Step(1);
        var work = PhysicsGpuAbi.ReadAirflow(result.World).Sum(flow => flow.Work.Value);
        var reached = obstacle != LineOfSightObstacle.WallAcross;
        Assert.Equal(reached, work > 0f);
        Assert.Equal(reached, result[ball].Velocity.X > 0f);
    }

    /// <summary>Intended change D11: a sample whose segment passes 0.1 mm outside a wall face (inside the old 0.2 mm band, which blocked
    /// it on <c>ebf5d773</c>) is reached, and a sample whose segment enters a wall 0.1 mm is blocked. The receiver's two samples weigh
    /// half each, so its demand is half the unobstructed 108 W (force 9 N × 12 m/s): blocking both gives none, missing the entry gives
    /// all of it. One tick's slip lowers the demand by under 1% (as <see cref="AirflowGeneralityTests"/> reads it).</summary>
    [Fact]
    public void ANearMissWithinTheOldBandNoLongerShadowsASample()
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0, 5, 0), new(.1f));
        var ball = scene.Sphere(new(1, 5, 0), .1f, 1, LawMaterial.Domino, default, default, 0, 0);
        // Each line-of-sight segment runs along the stream to its sample from the sample's projection on the source plane: from (0, 5, ±0.1)
        // to (1, 5, ±0.1). A 0.05 m cube centred over each at x = 0.5: its lower face 0.1 mm above the first, and 0.1 mm below the second.
        scene.StaticBox(new(.5f, 5 + .025f + .0001f, .1f), new(.025f));
        scene.StaticBox(new(.5f, 5 + .025f - .0001f, -.1f), new(.025f));
        var store = scene.EnergyStore(frame, 10, 10);
        scene.Airflow(frame, new(ContinuousWorkInputKind.Store, store, default, default, 0, true));
        scene.AirflowTarget(ball, new(new(0, 0, .1f), .5f), new(new(0, 0, -.1f), .5f));
        var result = scene.Admit().Step(1);
        var work = Assert.Single(PhysicsGpuAbi.ReadAirflow(result.World)).Work.Value;
        const float half = 54f / 120;
        Assert.InRange(work, half * .99f, half);
    }

    /// <summary>A fan pushes a curved part by the points declared on it, which may lie far from its material: a 45° arc of radius 3 m
    /// whose centre is on the fan's axis and whose material is over 2 m to the side, outside the stream's box, sampled at its centre
    /// and 0.2 m from it. Control: the same arc raised 1.5 m, its samples out of the stream, stays at rest. Defect: receivers looked
    /// for only around their material → the arc is never pushed.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(.2f)]
    public void AFanPushesACurvedPartSampledAwayFromItsMaterial(float offset)
    {
        Assert.True(Pushed(0f) > 0f);
        Assert.Equal(0f, Pushed(1.5f));

        float Pushed(float raised)
        {
            var scene = new LawScene(false);
            var frame = scene.StaticBox(new(0, 5, 0), new(.1f));
            var arc = scene.DynamicHollow(ColliderShapeKind.Torus, new(2, 5 + raised, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f),
                3f, new(.05f, .1f, MathF.PI / 4f), LawMaterial.Bench, 1f, new(5f));
            scene.Airflow(frame, new(ContinuousWorkInputKind.Store, scene.EnergyStore(frame, 10, 10), default, default, 0, true));
            scene.AirflowTarget(arc, new AirflowSample(offset * Vector3.UnitY, 1));
            return scene.Admit().Step(1)[arc].Velocity.X;
        }
    }

    // ---- E9: exit clearance, through a Run ------------------------------------------------------------------------------------------

    public enum ExitObstacle { InPath, BesidePath, OnFrame }

    /// <summary>A seated finite-work payload (sphere r 0.35 at (0, 3, 0), exit along +y) with an obstacle 0.8 m along its exit: a static
    /// plate across the path is <c>Obstructed</c> (the release is refused); the same plate 1.2 m to the side, 0.55 m clear of the
    /// payload's swept path, and a collider of the frame itself in the path (excluded as today) are <c>Clear</c> (it fires).</summary>
    [Theory]
    [InlineData(ExitObstacle.InPath)]
    [InlineData(ExitObstacle.BesidePath)]
    [InlineData(ExitObstacle.OnFrame)]
    public void ExitClearanceSeesOnlyAnObstacleInTheExitPath(ExitObstacle obstacle)
    {
        var fixture = new LawScene(false);
        var centre = new Vector3(0, 3, 0);
        var material = new LawMaterial(0f, 0f, 0f, 0f);
        var frame = fixture.StaticBox(centre, new(.1f), Quaternion.Identity, material, new(0, -2, 0));
        var payload = fixture.Sphere(centre, .35f, 1f, material, Vector3.Zero, Vector3.Zero, 0, 0);
        var plate = new Vector3(.3f, ColliderDeclaration.MinimumHalfExtent, .3f);
        _ = obstacle switch
        {
            ExitObstacle.InPath => fixture.ColliderOf(fixture.StaticBox(centre + new Vector3(0, .8f, 0), plate, null, material)),
            ExitObstacle.BesidePath => fixture.ColliderOf(fixture.StaticBox(centre + new Vector3(0, .8f, 1.2f), plate, null, material)),
            _ => fixture.ChildCollider(frame, ColliderShapeKind.Sphere, new(0, .8f, 0), .1f)
        };
        var actuator = fixture.FiniteWork(frame, payload, 45f, 45f);
        var world = fixture.Admit();
        var candidate = new byte[world.Admitted.Length];
        var occurrence = new ActivationOccurrence(ActivationOccurrenceKind.Contact, new(1), new(0, 0f),
            new(new(1), frame, new(1), new(0, 0f), new(0f), ActivationCauseKind.Physical));
        var input = new PhysicsTickInputs([], [])
        { PhysicalRequests = [new(PhysicalRequestTarget.ForActuator(actuator), PhysicalRequestOperation.Release, occurrence)] };
        var interactions = new WorkshopPhysicsEngine().Advance(world.Admitted, candidate, input, PhysicsInteractionSnapshot.Empty);
        _ = PhysicsGpuAbi.ValidateCandidate(candidate, world.Admitted, new(1), interactions, PhysicsInteractionSnapshot.Empty);
        var work = Assert.Single(PhysicsGpuAbi.ReadFiniteWorkActuators(candidate));
        Assert.Equal(obstacle == ExitObstacle.InPath ? FiniteWorkRequestResult.Obstructed : FiniteWorkRequestResult.Fired, work.LastResult);
    }

    // ---- E10: a body's gas stores, through a Run ------------------------------------------------------------------------------------

    /// <summary>A 2 kg ball carrying a 0.4 m³ store that vents after its impact rupture and, in the first case, a sealed 0.1 m³ store:
    /// every tick its mass is its dry mass plus every store's current mass. The tolerance is 1% of the sealed store's mass, the error a
    /// missed or double-counted store would make; f32 sums at 2 kg are a millionth of that.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABodyWithTwoGasStoresWeighsItsDryMassPlusBoth(bool sealedStore)
    {
        var declared = new LawScene(bench: false);
        var contact = new LawMaterial(1, .1f, 0, 0);
        var owner = declared.Sphere(new(-2, 3, 0), .5f, 2, contact, new(4, 0, 0), Vector3.Zero, 0, 0);
        declared.StaticSphere(new(0, 3, 0), .5f, Quaternion.Identity, contact);
        var source = declared.Admit().Scene;
        var material = new GasMaterial(2000, 3000, 1, 1000, 1, 200000);
        var ventingCharge = IsobaricGas.Charge(material, .4f, 102325, 300);
        var sealedCharge = IsobaricGas.Charge(material, .1f, 102325, 300);
        var venting = new GasStoreDeclaration(new(source.NextIdentity), owner, material, ventingCharge, 101325, 1000, ventingCharge.Mass / 1000);
        var other = new GasStoreDeclaration(new(source.NextIdentity + 1), owner, material, sealedCharge, 101325, 1000, sealedCharge.Mass / 1000);
        GasStoreDeclaration[] stores = sealedStore ? [venting, other] : [venting];
        var dry = 2 - ventingCharge.Mass - (sealedStore ? sealedCharge.Mass : 0f);
        var colliders = source.Colliders.ToArray();
        var collider = Array.Find(colliders, row => row.Body == owner).Id;
        var scene = new PhysicsSceneDeclaration(source.Document, source.NextIdentity + 3, source.Bodies.ToArray(),
            source.Colliders.ToArray(), source.Materials.ToArray(), [], [], gasStores: stores, inventoryMasses: [new(owner, dry)],
            integrityObservers: [new(new(source.NextIdentity + 2), owner, [collider], 3, .1f, IntegrityRepeat.Once)]);
        var admitted = PhysicsGpuAbi.Admission(scene, new(1),
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        var bodyOffset = scene.Layout.GetBodyOffset(owner);
        var tolerance = .01f * sealedCharge.Mass;
        var ventingTicks = 0;
        var state = new LawWorld(scene, admitted, SimulationCadence.Hz120).Step(120, (tick, current) =>
        {
            var gas = PhysicsGpuAbi.ReadGas(current.World);
            var mass = System.Buffers.Binary.BinaryPrimitives.ReadSingleLittleEndian(
                current.World.AsSpan(bodyOffset + PhysicsGpuAbi.BodyMassOffset));
            var expected = dry + gas.Sum(store => store.State.Mass);
            Assert.True(MathF.Abs(mass - expected) <= tolerance, $"tick {tick}: mass {mass}, dry plus stores {expected}");
            if (gas[0].State.Mass < ventingCharge.Mass) ventingTicks++;
        }, edit: WiredOutlet.OpensOnBreak(venting.Id));
        Assert.True(ventingTicks > 0, "the first store never vented, so the sum was never exercised while it changed");
        if (sealedStore) Assert.Equal(sealedCharge.Mass, PhysicsGpuAbi.ReadGas(state.World)[1].State.Mass);
    }

    // ---- E11: capability work stays with its volume, on R4 ----------------------------------------------------------------------

    public enum CountedCapability { Airflow, Chambers, Guides, CompliantSurfaces }

    /// <summary>On R4 (<see cref="RowKernelPerformanceFixtures.CapabilityVolumes"/>) at 1 and 4 instances, a capability's visits per
    /// tick (tick 10) are equal with 8 and 64 bodies outside every volume, each outside body carrying an airflow receiver (failure: a
    /// scan over every body, collider or receiver, which grows the count with them), and one body added inside its first volume raises
    /// them (the control that the count sees its candidates). A capability's visits are every tree candidate its box queries test and
    /// the work it does per candidate: a guide's tested bodies and an airflow source's tested receivers. The reaches those culls grow by
    /// (the origin reach R, the largest sample reach) come from the index's sync pass, which visits each dynamic collider once whatever
    /// capabilities the world declares.</summary>
    [Theory]
    [InlineData(CountedCapability.Airflow)]
    [InlineData(CountedCapability.Chambers)]
    [InlineData(CountedCapability.Guides)]
    [InlineData(CountedCapability.CompliantSurfaces)]
    public void CapabilityWorkIgnoresBodiesOutsideItsVolume(CountedCapability capability)
    {
        var user = capability switch
        {
            CountedCapability.Airflow => QueryUser.Airflow,
            CountedCapability.Chambers => QueryUser.Chambers,
            CountedCapability.Guides => QueryUser.Guides,
            CountedCapability.CompliantSurfaces => QueryUser.CompliantSurfaces,
            _ => throw new ArgumentOutOfRangeException(nameof(capability))
        };
        foreach (var instances in (int[])[1, 4])
        {
            var few = Visits(RowKernelPerformanceFixtures.CapabilityVolumes(instances, 8, false), user);
            var many = Visits(RowKernelPerformanceFixtures.CapabilityVolumes(instances, 64, false), user);
            var inside = Visits(RowKernelPerformanceFixtures.CapabilityVolumes(instances, 64, true), user);
            Assert.True(few > 0, $"{instances} instance(s): {capability} made no box query");
            Assert.Equal(few, many);
            Assert.True(inside > many, $"{instances} instance(s): {capability} visits {inside} with a body inside, {many} without");
        }
    }

    /// <summary>The tick-10 collider visits of <paramref name="user"/> on <paramref name="fixture"/>, stepped by the production engine.</summary>
    private static long Visits(FixtureScene fixture, QueryUser user)
    {
        var visits = 0L;
        StepFixture(fixture.Physics, 10, (_, diagnostics, _) => visits = diagnostics.Visits(user));
        return visits;
    }

    private static float Next(Random random, float low, float high) => low + (float)random.NextDouble() * (high - low);

    // ---- AC5: one query interface (architecture guard) ---------------------------------------------------------------------------

    private static readonly Regex Replaced = new(
        @"\b(?:WorkshopDynamicBvh|AirflowLineClear|AddCandidatePair|PrepareBroadphase|MaxLinearSpeed|MaxAngularSpeed)\b", RegexOptions.CultureInvariant);
    /// <summary>A loop over every collider, body or receiver of the world: a foreach over, or an indexed for bounded by, the engine's
    /// collider and body lists and pools, the index's slot counts or the layout's collider, body and receiver counts.</summary>
    private const string Everything =
        @"(?:_(?:colliders|dynamicBodies|colliderPool|allBodies|bySlot|slots|bodySlots)\b|layout\.(?:Colliders|Bodies|AirflowReceivers)\b)";
    private static readonly Regex WorldScan = new($@"foreach\s*\([^)]*\bin\s+{Everything}|\bfor\s*\([^;]*;[^;]*<\s*{Everything}",
        RegexOptions.CultureInvariant);
    private static readonly Regex Refresh = new(@"\bRefreshCollider\(", RegexOptions.CultureInvariant);
    private static readonly string[] D10Methods = ["ApplyGuides", "ApplyCompliantMembranes", "UpdateCompliantContacts", "SampleMembrane"];
    private static readonly string[] D10Files = ["Airflow", "RotaryAirflow", "Chambers", "Gas", "Spatial", "Sensors"];
    private static readonly string[] IndexSubstepMethods = ["Sync", "Pairs", "Overlapping"];
    /// <summary>The per-tick decodes the scanned files hold, which read each source row once a tick by design: the collider→receiver
    /// index, the body→gas-store index, the spatial decode and the compliant engagement read (the S × D table and its read belong to
    /// ENGINE-CAPABILITY-INSTANCES).</summary>
    private static readonly string[] TickDecodes = ["DecodeAirflowReceivers", "DecodeGasStores", "DecodeSpatial", "DecodeEngagedBodies"];

    /// <summary>Architecture guard (AC5): the replaced spatial code is gone and every per-substep user takes its candidates from the
    /// query interface. No production C# source (the simulation and the engine's GPU layer) names the old tree, the old line-of-sight
    /// test, the old broadphase and pair callback or the speed-clamp fattening constants. The users of D10 (the guide and compliant-
    /// surface functions; the airflow, rotary airflow, chamber, gas and spatial files without their per-tick decodes) and the index's
    /// per-substep methods (sync, pairs, box query) contain no loop over every collider, body or receiver, foreach or indexed. The row
    /// substep (the row-capture file) refreshes no collider: the per-substep refresh of every collider was deleted, and the index's sync
    /// refreshes the moving ones. Positive controls: each pattern matches the replaced forms, and the method reader captures a method's
    /// whole body and stops at its end.</summary>
    [Fact]
    public void SpatialCandidatesComeFromTheQueryInterface()
    {
        var root = twodog.Engine.ResolveProjectDir();
        string Source(string path) => File.ReadAllText(Path.Combine(root, path));
        var production = CSharpStaticGateTests.RepositoryFiles().Where(path => path.EndsWith(".cs", StringComparison.Ordinal) &&
            (path.StartsWith("CuriousContraptions.Simulation/", StringComparison.Ordinal) || path.StartsWith("engine/", StringComparison.Ordinal)))
            .ToList();
        Assert.Contains("CuriousContraptions.Simulation/SpatialIndex.cs", production);
        Assert.Contains("engine/gpu/ShapeGeometry.cs", production);
        Assert.All(production, path => Assert.False(Replaced.IsMatch(Source(path)), $"{path} names replaced spatial code"));

        var engine = Source("CuriousContraptions.Simulation/WorkshopPhysicsEngine.cs");
        var index = Source("CuriousContraptions.Simulation/SpatialIndex.cs");
        var users = D10Methods.Select(name => (name, Method(engine, name)))
            .Concat(D10Files.Select(part => (part, Without(Source($"CuriousContraptions.Simulation/WorkshopPhysicsEngine.{part}.cs"), TickDecodes))))
            .Concat(IndexSubstepMethods.Select(name => ($"SpatialIndex.{name}", Method(index, name))));
        Assert.All(users, user => Assert.False(WorldScan.IsMatch(user.Item2), $"{user.Item1} loops over every collider, body or receiver"));
        Assert.DoesNotMatch(Refresh, Source("CuriousContraptions.Simulation/WorkshopPhysicsEngine.RowCapture.cs"));

        Assert.Matches(WorldScan, "foreach (var child in _colliders)");
        Assert.Matches(WorldScan, "foreach(var targetBody in _dynamicBodies)");
        Assert.Matches(WorldScan, "foreach (var body in _allBodies)");
        Assert.Matches(WorldScan, "for (var d = 0; d < _dynamicBodies.Count; d++)");
        Assert.Matches(WorldScan, "for (var i = 0; i < _colliderPool.Length; i++)");
        Assert.Matches(WorldScan, "for (var slot = 0; slot < _slots; slot++)");
        Assert.Matches(WorldScan, "for (var receiver = 0; receiver < layout.AirflowReceivers; receiver++)");
        Assert.Matches(Refresh, "foreach (var collider in _colliders) WorkshopCollisionKernels.RefreshCollider(collider);");
        Assert.Matches(Replaced, "private readonly WorkshopDynamicBvh _bvh = new();");
        const string sample = "    private void First()\n    {\n        foreach (var c in _colliders) { }\n    }\n\n    private bool Second()\n    {\n    }\n";
        var first = Method(sample, "First");
        Assert.Matches(WorldScan, first);
        Assert.DoesNotContain("Second", first);
        Assert.DoesNotMatch(WorldScan, Without(sample, ["First"]));
        Assert.Contains("CollectBodies(", Method(engine, "ApplyGuides"));
    }

    /// <summary>The text of the method <paramref name="name"/> in <paramref name="source"/>, from its declaration to its closing brace at
    /// member indentation; a missing method fails.</summary>
    private static string Method(string source, string name)
    {
        var declaration = Regex.Match(source, $@"\b(?:void|bool)\s+{name}\(", RegexOptions.CultureInvariant);
        Assert.True(declaration.Success, $"no method {name}");
        var end = source.IndexOf("\n    }\n", declaration.Index, StringComparison.Ordinal);
        Assert.True(end > declaration.Index, $"no end of method {name}");
        return source[declaration.Index..end];
    }

    /// <summary><paramref name="source"/> without the bodies of those of <paramref name="methods"/> it declares.</summary>
    private static string Without(string source, IEnumerable<string> methods)
    {
        foreach (var name in methods)
            if (Regex.IsMatch(source, $@"\b(?:void|bool)\s+{name}\(", RegexOptions.CultureInvariant)) source = source.Replace(Method(source, name), "");
        return source;
    }

    private static Quaternion RandomTurn(Random random) =>
        Quaternion.Normalize(new Quaternion(Next(random, -1, 1), Next(random, -1, 1), Next(random, -1, 1), Next(random, -1, 1)));

    /// <summary>A scene of production body and collider records, its index and a test integrator that moves the dynamic bodies.</summary>
    private sealed class Scene
    {
        public readonly List<SimBody> Bodies = [];
        public readonly List<SimCollider> Colliders = [];
        public readonly List<SimJoint> Prismatics = [];
        public readonly List<SimRevoluteJoint> Revolutes = [];
        /// <summary>The slots of colliders on static bodies whose geometry moves (a gas-shape row's), marked at each decode.</summary>
        public readonly HashSet<int> MovingStatic = [];
        private readonly HashSet<int> _absent = [];
        private Random _random = new(0);
        private float _width = 2f;

        /// <summary>The colliders present this substep (all but one withheld across the membership-rebuild substeps).</summary>
        public IEnumerable<SimCollider> Present => Colliders.Where(c => !_absent.Contains(c.Index));

        public SimBody Body(Vector3 position, Quaternion rotation, RigidMotionKind motion)
        {
            var body = new SimBody
            {
                BodySlot = Bodies.Count, Px = position.X, Py = position.Y, Pz = position.Z,
                Qx = rotation.X, Qy = rotation.Y, Qz = rotation.Z, Qw = rotation.W, Motion = motion, Mass = 1, InvMass = 1,
                Principal = Quaternion.Identity, InvI = Vector3.One, Q0 = Quaternion.Identity
            };
            Bodies.Add(body);
            return body;
        }

        public SimCollider Collider(SimBody body, ColliderShapeKind shape, float radius = 0f, Vector3 half = default, Vector3 offset = default,
            CollisionParticipation participation = CollisionParticipation.Enabled)
        {
            var collider = new SimCollider
            {
                Index = Colliders.Count, Id = (ulong)Colliders.Count + 1, Body = body, BodySlot = body.BodySlot, Shape = shape,
                Radius = radius, Hx = half.X, Hy = half.Y, Hz = half.Z, Tx = offset.X, Ty = offset.Y, Tz = offset.Z,
                Rq = Quaternion.Identity, Participation = participation, Friction = .5f
            };
            WorkshopCollisionKernels.RefreshCollider(collider);
            Colliders.Add(collider);
            return collider;
        }

        public (SpatialIndex Index, SpatialQueries Queries) Index()
        {
            var index = new SpatialIndex(new SolverDiagnostics());
            Decode(index);
            return (index, new SpatialQueries(index, new MaterialQueryWorkspace()));
        }

        /// <summary>Withholds exactly <paramref name="colliders"/> from the next decode on.</summary>
        public void Withhold(params SimCollider[] colliders)
        {
            _absent.Clear();
            _absent.UnionWith(colliders.Select(collider => collider.Index));
        }

        /// <summary>The tick's decode into <paramref name="index"/>: the present colliders, with <see cref="MovingStatic"/> marked.</summary>
        public void Decode(SpatialIndex index)
        {
            index.BeginDecode(Colliders.Count);
            foreach (var slot in MovingStatic) index.MarkMovingStatic(slot);
            index.Decode(Present.ToList(), Bodies.Count, Prismatics, Revolutes);
        }

        /// <summary>Seeded mixed scene: a +Y floor plane, a static tube, torus and frustum on one body and a few static boxes, then
        /// dynamic spheres, boxes and cylinders (some compound, one collider disabled) with random poses, velocities up to 6 m/s and spins
        /// up to 12 rad/s, packed so that many are near one another, and prismatic and revolute joints, each with collision on and off,
        /// between some dynamic pairs.</summary>
        public static Scene Seeded(int seed, int colliders, float width)
        {
            var scene = new Scene { _random = new Random(seed), _width = width };
            var random = scene._random;
            var ground = scene.Body(Vector3.Zero, Quaternion.Identity, RigidMotionKind.Static);
            scene.Collider(ground, ColliderShapeKind.Plane);
            var fixtures = scene.Body(new Vector3(0, .4f, 0), Quaternion.Identity, RigidMotionKind.Static);
            scene.Collider(fixtures, ColliderShapeKind.Tube, .3f, new(.2f, .2f, 0), new(-.5f, 0, 0));
            scene.Collider(fixtures, ColliderShapeKind.Torus, .3f, new(0, .06f, ColliderDeclaration.FullSweep), new(.5f, 0, 0));
            scene.Collider(fixtures, ColliderShapeKind.Frustum, .3f, new(.08f, .2f, .2f), new(0, 0, .5f));
            for (var i = 0; i < 3; i++)
                scene.Collider(scene.Body(scene.RandomPoint(random), RandomTurn(random), RigidMotionKind.Static), ColliderShapeKind.Box,
                    half: new(Next(random, .05f, .2f), Next(random, .05f, .2f), Next(random, .05f, .2f)));
            var dynamic = new List<SimBody>();
            while (scene.Colliders.Count < colliders)
            {
                var body = scene.Body(scene.RandomPoint(random), RandomTurn(random), RigidMotionKind.Dynamic);
                scene.Randomise(body);
                dynamic.Add(body);
                var parts = random.Next(4) == 0 ? 2 : 1;
                for (var part = 0; part < parts && scene.Colliders.Count < colliders; part++)
                {
                    var offset = part == 0 ? Vector3.Zero : new Vector3(Next(random, -.15f, .15f), Next(random, -.15f, .15f), 0);
                    var participation = scene.Colliders.Count == colliders / 2 ? CollisionParticipation.Disabled : CollisionParticipation.Enabled;
                    _ = random.Next(3) switch
                    {
                        0 => scene.Collider(body, ColliderShapeKind.Sphere, Next(random, .04f, .15f), offset: offset, participation: participation),
                        1 => scene.Collider(body, ColliderShapeKind.Box, half: new(Next(random, .03f, .12f), Next(random, .03f, .12f),
                            Next(random, .03f, .12f)), offset: offset, participation: participation),
                        _ => scene.Collider(body, ColliderShapeKind.Cylinder, Next(random, .04f, .12f), new(0, Next(random, .03f, .12f), 0),
                            offset, participation)
                    };
                }
            }
            for (var i = 0; i + 1 < dynamic.Count; i += 7)
            {
                var collision = (uint)(i / 14 % 2);
                if (i % 2 == 0) scene.Prismatics.Add(new SimJoint { A = dynamic[i], B = dynamic[i + 1], Collision = collision });
                else scene.Revolutes.Add(new SimRevoluteJoint { A = dynamic[i], B = dynamic[i + 1], Collision = collision });
            }
            return scene;
        }

        public Vector3 RandomPoint(Random random) =>
            new(Next(random, -_width / 2, _width / 2), Next(random, 0f, 1f), Next(random, -1f, 1f));

        private void Randomise(SimBody body)
        {
            (body.Vx, body.Vy, body.Vz) = (Next(_random, -6, 6), Next(_random, -6, 6), Next(_random, -6, 6));
            (body.Wx, body.Wy, body.Wz) = (Next(_random, -12, 12), Next(_random, -12, 12), Next(_random, -12, 12));
        }

        /// <summary>One substep: every dynamic body moves by its velocity and turns by its spin (reflected at the scene's walls), some
        /// get new velocities every 20 substeps, the last collider is withheld from substep 40 to 44 (a membership rebuild of its tree,
        /// then its return), and the index syncs.</summary>
        public void Advance(int substep, SpatialIndex index)
        {
            foreach (var body in Bodies.Where(b => b.Motion == RigidMotionKind.Dynamic))
            {
                if (substep % 20 == 19 && _random.Next(3) == 0) Randomise(body);
                body.Px += body.Vx * Step; body.Py += body.Vy * Step; body.Pz += body.Vz * Step;
                if (MathF.Abs(body.Px) > _width / 2) body.Vx = -body.Vx;
                if (body.Py < 0f || body.Py > 1f) body.Vy = -body.Vy;
                if (MathF.Abs(body.Pz) > 1f) body.Vz = -body.Vz;
                var q = new Quaternion(body.Qx, body.Qy, body.Qz, body.Qw);
                q = Quaternion.Normalize(q + new Quaternion(body.Wx, body.Wy, body.Wz, 0) * q * (.5f * Step));
                (body.Qx, body.Qy, body.Qz, body.Qw) = (q.X, q.Y, q.Z, q.W);
            }
            if (substep is 40 or 45)
            {
                if (substep == 40) _absent.Add(Colliders[^1].Index); else _absent.Clear();
                Decode(index);
            }
            index.Sync();
        }

        /// <summary>The D3 definition over every pair of present colliders, as (lower slot, higher slot), sorted.</summary>
        public List<(int, int)> AllPairs()
        {
            var pairs = new List<(int, int)>();
            foreach (var (a, b) in EligiblePairs())
            {
                SpatialIndex.TightBounds(a, out var minA, out var maxA);
                SpatialIndex.TightBounds(b, out var minB, out var maxB);
                var (reachA, reachB) = (new Vector3(SpatialIndex.MotionMargin(a)), new Vector3(SpatialIndex.MotionMargin(b)));
                if (SpatialIndex.Overlap(minA - reachA, maxA + reachA, minB - reachB, maxB + reachB)) pairs.Add((a.Index, b.Index));
            }
            return pairs;
        }

        /// <summary>Every pair of present colliders the definition's non-geometric terms admit: different bodies, not both static, both
        /// enabled and not a jointed body pair whose joint disables collision, in (lower, higher) slot order.</summary>
        public IEnumerable<(SimCollider, SimCollider)> EligiblePairs()
        {
            var present = Present.ToList();
            for (var i = 0; i < present.Count; i++)
            for (var j = i + 1; j < present.Count; j++)
            {
                var (a, b) = (present[i], present[j]);
                if (a.BodySlot == b.BodySlot || a.Participation == CollisionParticipation.Disabled ||
                    b.Participation == CollisionParticipation.Disabled) continue;
                if (a.Body.Motion == RigidMotionKind.Static && b.Body.Motion == RigidMotionKind.Static) continue;
                if (Prismatics.Any(joint => joint.Collision == 0 && Same(joint.A, joint.B, a.Body, b.Body)) ||
                    Revolutes.Any(joint => joint.Collision == 0 && Same(joint.A, joint.B, a.Body, b.Body))) continue;
                yield return (a, b);
            }
        }

        private static bool Same(SimBody jointA, SimBody jointB, SimBody a, SimBody b) =>
            (jointA == a && jointB == b) || (jointA == b && jointB == a);
    }
}
