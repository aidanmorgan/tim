using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;
using GpuShape = CuriousContraptions.Gpu.ColliderShapeKind;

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

        // Boundary (the margin sum m_A + m_B = 8 mm for two resting colliders): 0.5 mm inside it is a candidate, 1 mm beyond it is not.
        Assert.Single(TwoRestingSpheres(gap: 2 * SpatialIndex.Slop - .0005f));
        Assert.Empty(TwoRestingSpheres(gap: 2 * SpatialIndex.Slop + .001f));
    }

    private static List<(SimCollider, SimCollider)> TwoRestingSpheres(float gap)
    {
        var scene = new Scene();
        var a = scene.Body(new Vector3(0, 1, 0), Quaternion.Identity, RigidMotionKind.Dynamic);
        var b = scene.Body(new Vector3(.2f + gap, 1, 0), Quaternion.Identity, RigidMotionKind.Dynamic);
        scene.Collider(a, ShapeKind.Sphere, .1f);
        scene.Collider(b, ShapeKind.Sphere, .1f);
        var (index, _) = scene.Index();
        var pairs = new List<(SimCollider, SimCollider)>();
        index.Sync();
        index.Pairs(pairs);
        return pairs;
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
    }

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
        var boxA = scene.Collider(a, ShapeKind.Box, half: new(.1f));
        var boxB = scene.Collider(b, ShapeKind.Box, half: new(.1f));
        var boxC = scene.Collider(c, ShapeKind.Box, half: new(.1f));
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

    // ---- E2: box, region and point queries --------------------------------------------------------------------------------------

    [Theory]
    [InlineData(11, 48, 2f)]
    [InlineData(29, 160, 6f)]
    public void BoxRegionAndPointQueriesReturnExactlyTheirReference(int seed, int colliders, float width)
    {
        var scene = Scene.Seeded(seed, colliders, width);
        var (index, queries) = scene.Index();
        for (var substep = 0; substep < 30; substep++) scene.Advance(substep, index);
        var random = new Random(seed + 1);
        var boxes = Enumerable.Range(0, 32).Select(_ =>
        {
            var centre = scene.RandomPoint(random);
            var half = new Vector3(Next(random, .05f, .4f), Next(random, .05f, .4f), Next(random, .05f, .4f));
            return (centre - half, centre + half);
        }).ToArray();
        var boxResults = new QueryResults<int>();
        queries.BoxOverlap(boxes, boxResults, QueryUser.Chambers);
        for (var i = 0; i < boxes.Length; i++)
            Assert.Equal(scene.Present.Where(c => Overlaps(c, boxes[i].Item1, boxes[i].Item2)).Select(c => c.Index), boxResults.Of(i).ToArray());

        var regions = Enumerable.Range(0, 32).Select(i => Region(random, scene.RandomPoint(random), cylinder: i % 2 == 1)).ToArray();
        var regionResults = new QueryResults<RegionHit>();
        queries.Region(regions, regionResults, QueryUser.Chambers);
        var material = new MaterialQueryWorkspace();
        var hits = 0;
        for (var i = 0; i < regions.Length; i++)
        {
            var expected = scene.Present.Where(c => c.Participation == CollisionParticipation.Enabled)
                .Select(c => new RegionHit(c.Index, c.Shape == ShapeKind.Plane
                    ? material.SweepMaterial(regions[i], WorkshopCollisionKernels.Partner(c), Vector3.Zero)
                    : material.SweepMaterial(WorkshopCollisionKernels.Partner(c), regions[i], Vector3.Zero)))
                .Where(hit => hit.Result != MaterialQueryResult.Clear).ToArray();
            Assert.Equal(expected, regionResults.Of(i).ToArray());
            hits += expected.Length;
        }
        Assert.True(hits > 0, "no region met any collider");

        var points = Enumerable.Range(0, 64).Select(_ => scene.RandomPoint(random)).ToArray();
        var pointResults = new QueryResults<int>();
        queries.Contains(points, pointResults, QueryUser.Chambers);
        for (var i = 0; i < points.Length; i++)
            Assert.Equal(scene.Present.Where(c => c.Participation == CollisionParticipation.Enabled &&
                SegmentCrossings.SignedDistance(c, points[i]) <= 0f).Select(c => c.Index), pointResults.Of(i).ToArray());

        // Boundary: the cull reaches the material query's 0.2 mm separation, so a collider 0.1 mm from a region is found and one 0.3 mm
        // from it is not.
        Assert.Single(RegionNearBox(.0001f));
        Assert.Empty(RegionNearBox(.0003f));
    }

    private static RegionHit[] RegionNearBox(float gap)
    {
        var scene = new Scene();
        var body = scene.Body(Vector3.Zero, Quaternion.Identity, RigidMotionKind.Static);
        scene.Collider(body, ShapeKind.Box, half: new(.1f));
        var (_, queries) = scene.Index();
        var region = new HollowPartner(GpuShape.Box, new Vector3(.2f + gap, 0, 0), Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, 0, .1f, .1f, .1f);
        var results = new QueryResults<RegionHit>();
        queries.Region([region], results, QueryUser.Chambers);
        return results.Of(0).ToArray();
    }

    private static HollowPartner Region(Random random, Vector3 centre, bool cylinder)
    {
        var turn = RandomTurn(random);
        return new(cylinder ? GpuShape.Cylinder : GpuShape.Box, centre, Vector3.Transform(Vector3.UnitX, turn),
            Vector3.Transform(Vector3.UnitY, turn), Vector3.Transform(Vector3.UnitZ, turn), cylinder ? Next(random, .05f, .3f) : 0f,
            Next(random, .05f, .3f), Next(random, .05f, .3f), Next(random, .05f, .3f));
    }

    private static bool Overlaps(SimCollider collider, Vector3 min, Vector3 max)
    {
        SpatialIndex.TightBounds(collider, out var low, out var high);
        return SpatialIndex.Overlap(low, high, min, max);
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
        var inside = SingleCast(GpuShape.Box, Vector3.Zero, new Vector3(1, 0, 0));
        Assert.True(inside is [{ Entry: 0f, StartsInside: true, Kind: CrossingKind.Material }], "a segment from inside a box");
        Assert.Empty(SingleCast(GpuShape.Tube, new Vector3(-1, 0, .5f + 5e-6f), new Vector3(1, 0, .5f + 5e-6f)));
    }

    // ---- E3b: literal analytic crossings ----------------------------------------------------------------------------------------

    /// <summary>Each kind's crossings of a literal segment sit at its analytic surfaces (the shapes are named on
    /// <see cref="SingleCast"/>). Every segment but the plane's runs along x from −1 to 1 through the origin; the plane's runs down y from
    /// 1 to −1. Positions are compared on the segment's axis within 0.1 mm: under half the thinnest admitted solid (1/256 m), so a crossing
    /// on the wrong wall or face fails. Entry normals within 0.001 of the analytic outward normal (a wrong face or wall is off by at least
    /// 0.24, the frustum's taper).</summary>
    [Theory]
    [InlineData(GpuShape.Sphere)]
    [InlineData(GpuShape.Box)]
    [InlineData(GpuShape.Plane)]
    [InlineData(GpuShape.Cylinder)]
    [InlineData(GpuShape.Tube)]
    [InlineData(GpuShape.Torus)]
    [InlineData(GpuShape.Frustum)]
    public void EachShapeKindsCrossingsSitAtItsAnalyticSurfaces(GpuShape kind)
    {
        var plane = kind == GpuShape.Plane;
        var (from, to) = plane ? (new Vector3(0, 1, 0), new Vector3(0, -1, 0)) : (new Vector3(-1, 0, 0), new Vector3(1, 0, 0));
        var outerTaper = Vector3.Normalize(new Vector3(-1, .25f, 0));
        var innerTaper = Vector3.Normalize(new Vector3(-1, -.25f, 0));
        (float Entry, float Exit, int Feature, Vector3 Normal)[] expected = kind switch
        {
            GpuShape.Sphere => [(-.5f, .5f, 0, -Vector3.UnitX)],
            GpuShape.Box => [(-.3f, .3f, 1, -Vector3.UnitX)],
            GpuShape.Plane => [(0f, -1f, 0, Vector3.UnitY)],
            GpuShape.Cylinder => [(-.3f, .3f, 0, -Vector3.UnitX)],
            GpuShape.Tube => [(-.5f, -.3f, 0, -Vector3.UnitX), (.3f, .5f, 0, -Vector3.UnitX)],
            GpuShape.Torus => [(-.6f, -.4f, 0, -Vector3.UnitX), (.4f, .6f, 0, -Vector3.UnitX)],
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
        if (kind is GpuShape.Tube or GpuShape.Frustum or GpuShape.Torus)
            Assert.Empty(SingleCast(kind, new Vector3(0, -1, 0), new Vector3(0, 1, 0)));
    }

    /// <summary>One collider of <paramref name="kind"/> at the origin, axis +Y: sphere r 0.5; box half-extents (0.3, 0.25, 0.4); plane
    /// n = +Y; cylinder r 0.3, half-length 0.4; tube r_o 0.5, r_i 0.3, half-length 0.4; torus R 0.5, solid tube r_o 0.1, full sweep;
    /// frustum r_0 0.5 at −h, wall 0.1, r_1 0.3 at +h, h 0.4 (outer 0.4 and inner 0.3 at y = 0).</summary>
    private static SegmentCrossing[] SingleCast(GpuShape kind, Vector3 from, Vector3 to)
    {
        var scene = new Scene();
        var body = scene.Body(Vector3.Zero, Quaternion.Identity, RigidMotionKind.Static);
        _ = kind switch
        {
            GpuShape.Sphere => scene.Collider(body, ShapeKind.Sphere, .5f),
            GpuShape.Box => scene.Collider(body, ShapeKind.Box, half: new(.3f, .25f, .4f)),
            GpuShape.Plane => scene.Collider(body, ShapeKind.Plane),
            GpuShape.Cylinder => scene.Collider(body, ShapeKind.Cylinder, .3f, new(0, .4f, 0)),
            GpuShape.Tube => scene.Collider(body, ShapeKind.Tube, .5f, new(.3f, .4f, 0)),
            GpuShape.Torus => scene.Collider(body, ShapeKind.Torus, .5f, new(0, .1f, ColliderDeclaration.FullSweep)),
            GpuShape.Frustum => scene.Collider(body, ShapeKind.Frustum, .5f, new(.1f, .4f, .3f)),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        var (_, queries) = scene.Index();
        var results = new QueryResults<SegmentCrossing>();
        queries.SegmentCast([(from, to)], results, QueryUser.Airflow);
        return results.Of(0).ToArray();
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
        var before = GC.GetAllocatedBytesForCurrentThread();
        queries.SegmentCast(segments, batch, QueryUser.Airflow);
        var first = GC.GetAllocatedBytesForCurrentThread() - before;
        var single = new QueryResults<SegmentCrossing>();
        for (var i = 0; i < segments.Length; i++)
        {
            queries.SegmentCast(segments.AsSpan(i, 1), single, QueryUser.Airflow);
            Assert.Equal(single.Of(0).ToArray(), batch.Of(i).ToArray());
        }
        queries.SegmentCast(segments, batch, QueryUser.Airflow);
        before = GC.GetAllocatedBytesForCurrentThread();
        for (var repeat = 0; repeat < 100; repeat++) queries.SegmentCast(segments, batch, QueryUser.Airflow);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        // Control: the first batch grew the result columns, so the measurement can see an allocation.
        Assert.True(first > 0, "the first batch allocated nothing, so the allocation read cannot see growth");
    }

    // ---- E5b (index part): fat boxes --------------------------------------------------------------------------------------------

    /// <summary>On R1's 8 × 8 resting grid after 1 s no leaf is reinserted on any of ten ticks (a resting body's margin box never leaves
    /// its fat box F = T ± 2m, m = 4 mm). A ball rolling at 1 m/s for 1 s is reinserted at least once per 0.05 m it travels (failure: a
    /// stale fat box, which would miss its new neighbours). Boundary, on the index: a resting box moved 5 mm, beyond its 4 mm margin
    /// inside F, is reinserted on that sync; moved 3 mm, it is not.</summary>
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
        var end = StepFixture(admitted.Scene, 120, (_, diagnostics, _) => reinsertions += diagnostics.Reinsertions);
        var travelled = end[ball].Position.X - admitted.Initial(ball).Position.X;
        Assert.True(travelled > .5f, $"the ball travelled only {travelled} m");
        Assert.True(reinsertions >= travelled / .05f, $"{reinsertions} reinsertions over {travelled} m");

        Assert.Equal(1, NudgedReinsertions(.005f));
        Assert.Equal(0, NudgedReinsertions(.003f));
    }

    private static long NudgedReinsertions(float shift)
    {
        var scene = new Scene();
        var box = scene.Body(new Vector3(0, .1f, 0), Quaternion.Identity, RigidMotionKind.Dynamic);
        scene.Collider(box, ShapeKind.Box, half: new(.1f));
        var (index, _) = scene.Index();
        index.Sync();
        box.Px += shift;
        index.Sync();
        return index.Diagnostics.Reinsertions;
    }

    /// <summary>Steps <paramref name="physics"/> through the production engine for <paramref name="ticks"/> ticks, handing each tick's
    /// solver diagnostics read to <paramref name="observe"/>.</summary>
    private static LawState StepFixture(IPhysicsSceneDeclaration physics, int ticks, Action<int, SolverDiagnostics, LawState> observe)
    {
        var world = new LawWorld(physics, PhysicsGpuAbi.Admission(physics, new(1),
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1))), SimulationCadence.Hz120);
        WorkshopPhysicsEngine engine = null!;
        return world.Step(ticks, (tick, state) => observe(tick, engine.RowDiagnostics, state), supplied: true, prepare: e => engine = e);
    }

    // ---- E5: discard and reset, through Runs ---------------------------------------------------------------------------------------

    /// <summary>A mixed scene (balls rolling at 1 m/s on a floor, two of them colliding head on, a fan pushing a floating receiver and a
    /// finite-work chamber holding its payload) run for 1 s. With a discarded candidate tick before the committed one at ticks 30 and
    /// 60 (each after a tick that reinserted at least two leaves), or with the same engine first run for 1 s and then restarted from the
    /// admitted world (a reset that keeps the engine), every body ends within 1 mm of the plain run's position: tree state leaking into
    /// a query would change a contact, a push or an occupancy and move bodies by centimetres.</summary>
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
        var nozzle = scene.StaticBox(new(0f, 1f, 1f), new(.05f), material: material);
        scene.Airflow(nozzle, new(ContinuousWorkInputKind.Store, scene.EnergyStore(nozzle, 1e6f, 1e6f), default, default, 0, true));
        var receiver = scene.Sphere(new(1f, 1f, 1f), .1f, 1f, material, Vector3.Zero, Vector3.Zero, 0f, 0f);
        scene.AirflowTarget(receiver);
        bodies.Add(receiver);
        var frame = scene.StaticBox(new(2f, .6f, -2f), new(.1f), material: material, colliderOffset: new(0f, -2f, 0f));
        var payload = scene.Sphere(new(2f, .6f, -2f), .3f, 1f, material, Vector3.Zero, Vector3.Zero, 0f, 0f);
        scene.FiniteWork(frame, payload, 45f, 45f);
        bodies.Add(payload);
        var world = scene.Admit();

        var plain = Run(new WorkshopPhysicsEngine(), discards: false);
        WorkshopPhysicsEngine engine = new();
        if (reset) _ = Run(engine, discards: false);
        var other = Run(engine, discards: !reset);
        foreach (var body in bodies)
        {
            var (expected, actual) = (LawState.Read(world.Scene, plain, body).Position, LawState.Read(world.Scene, other, body).Position);
            Assert.True(Vector3.Distance(expected, actual) <= .001f, $"body {body.Value}: {actual}, plain run {expected}");
        }

        byte[] Run(WorkshopPhysicsEngine engine, bool discards)
        {
            var source = (byte[])world.Admitted.Clone();
            var candidate = new byte[source.Length];
            var scratch = new byte[source.Length];
            var interactions = world.InitialInteractions;
            var held = world.Held(true);
            for (var tick = 1; tick <= 120; tick++)
            {
                if (discards && tick is 30 or 60)
                {
                    Assert.True(engine.RowDiagnostics.Reinsertions >= 2, $"tick {tick - 1} reinserted {engine.RowDiagnostics.Reinsertions} leaves");
                    _ = engine.Advance(source, scratch, world.Inputs(source, held), interactions);
                    engine.DiscardCarriedState();
                }
                interactions = engine.Advance(source, candidate, world.Inputs(source, held), interactions);
                engine.KeepCarriedState();
                (source, candidate) = (candidate, source);
            }
            return source;
        }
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
            LineOfSightObstacle.BoreAlongStream => scene.ColliderOf(scene.StaticHollow(GpuShape.Tube, new(.5f, 5, 0), alongStream, .2f,
                new(.1f, .1f, 0), LawMaterial.Bench)),
            LineOfSightObstacle.WallOffSegment => scene.ColliderOf(scene.StaticBox(new(.5f, 5.31f, 0), across)),
            LineOfSightObstacle.WallAcross => scene.ColliderOf(scene.StaticBox(new(.5f, 5, 0), across)),
            _ => scene.ChildCollider(frame, GpuShape.Box, new(.5f, 0, 0), 0, across)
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
            _ => fixture.ChildCollider(frame, GpuShape.Sphere, new(0, .8f, 0), .1f)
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
        var collider = Array.Find(colliders, row => row.Body == owner)!.Id;
        var scene = new PhysicsSceneDeclaration(source.Document, source.NextIdentity + 3, source.Bodies.ToArray(),
            source.Colliders.ToArray(), source.Materials.ToArray(), [], [], gasStores: stores, inventoryMasses: [new(owner, dry)],
            integrityObservers: [new(new(source.NextIdentity + 2), collider, venting.Id, 3, .1f)]);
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
        });
        Assert.True(ventingTicks > 0, "the first store never vented, so the sum was never exercised while it changed");
        if (sealedStore) Assert.Equal(sealedCharge.Mass, PhysicsGpuAbi.ReadGas(state.World)[1].State.Mass);
    }

    // ---- E11: capability work stays with its volume, on R4 ----------------------------------------------------------------------

    public enum CountedCapability { Airflow, Chambers }

    /// <summary>On R4 (<see cref="RowKernelPerformanceFixtures.CapabilityVolumes"/>) at 1 and 4 instances, a capability's collider
    /// visits per tick (tick 10) are equal with 8 and 64 bodies outside every volume (failure: a scan over every body, which grows the
    /// count with them), and one body added inside its first volume raises them (the control that the count sees its candidates).</summary>
    [Theory]
    [InlineData(CountedCapability.Airflow)]
    [InlineData(CountedCapability.Chambers)]
    public void CapabilityWorkIgnoresBodiesOutsideItsVolume(CountedCapability capability)
    {
        var user = capability == CountedCapability.Airflow ? QueryUser.Airflow : QueryUser.Chambers;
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

    private static Quaternion RandomTurn(Random random) =>
        Quaternion.Normalize(new Quaternion(Next(random, -1, 1), Next(random, -1, 1), Next(random, -1, 1), Next(random, -1, 1)));

    /// <summary>A scene of production body and collider records, its index and a test integrator that moves the dynamic bodies.</summary>
    private sealed class Scene
    {
        public readonly List<SimBody> Bodies = [];
        public readonly List<SimCollider> Colliders = [];
        public readonly List<SimJoint> Prismatics = [];
        public readonly List<SimRevoluteJoint> Revolutes = [];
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

        public SimCollider Collider(SimBody body, ShapeKind shape, float radius = 0f, Vector3 half = default, Vector3 offset = default,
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

        private void Decode(SpatialIndex index)
        {
            index.BeginDecode(Colliders.Count);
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
            scene.Collider(ground, ShapeKind.Plane);
            var fixtures = scene.Body(new Vector3(0, .4f, 0), Quaternion.Identity, RigidMotionKind.Static);
            scene.Collider(fixtures, ShapeKind.Tube, .3f, new(.2f, .2f, 0), new(-.5f, 0, 0));
            scene.Collider(fixtures, ShapeKind.Torus, .3f, new(0, .06f, ColliderDeclaration.FullSweep), new(.5f, 0, 0));
            scene.Collider(fixtures, ShapeKind.Frustum, .3f, new(.08f, .2f, .2f), new(0, 0, .5f));
            for (var i = 0; i < 3; i++)
                scene.Collider(scene.Body(scene.RandomPoint(random), RandomTurn(random), RigidMotionKind.Static), ShapeKind.Box,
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
                        0 => scene.Collider(body, ShapeKind.Sphere, Next(random, .04f, .15f), offset: offset, participation: participation),
                        1 => scene.Collider(body, ShapeKind.Box, half: new(Next(random, .03f, .12f), Next(random, .03f, .12f),
                            Next(random, .03f, .12f)), offset: offset, participation: participation),
                        _ => scene.Collider(body, ShapeKind.Cylinder, Next(random, .04f, .12f), new(0, Next(random, .03f, .12f), 0),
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
