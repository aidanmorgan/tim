using System.Numerics;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

public sealed class MaterialSweepTests
{
    private readonly MaterialQueryWorkspace _queries = new();

    private static HollowPartner Shape(ColliderShapeKind kind, Vector3 position, float radius = .3f,
        float x = .3f, float y = .3f, float z = .3f) =>
        new(kind, position, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, radius, x, y, z);

    [Fact]
    public void ACylinderAcrossARegionThatTouchesItsWallIsInside()
    {
        var region = Shape(ColliderShapeKind.Cylinder, Vector3.Zero, radius: .625f, y: 1f);
        // Exact3-4-5 dimensions: sqrt(.375²+.5²)=.625. The whole finite cylinder
        // fits, with its circular rim touching the cylindrical query boundary.
        var payload = new HollowPartner(ColliderShapeKind.Cylinder, Vector3.Zero,
            -Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ, .375f, 0f, .5f, 0f);
        Assert.True(MaterialQueryWorkspace.ContainsMaterial(region, payload, 0f));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThinObstructionBetweenEndpointsBlocksContinuousTranslation(bool rotated)
    {
        var moving = Shape(ColliderShapeKind.Sphere, new(-1f, 0f, 0f));
        var wall = Shape(ColliderShapeKind.Box, new(.1234f, 0f, 0f), x: .0001f, y: 1f, z: 1f);
        var translation = new Vector3(2f, 0f, 0f);
        var clear = wall with { Position = new(.1234f, 2f, 0f) };
        var turn = rotated ? Quaternion.CreateFromYawPitchRoll(.7f, -.4f, .2f) : Quaternion.Identity;
        Assert.Equal(MaterialQueryResult.Intersecting, Query(Turn(moving, turn), Turn(wall, turn), Vector3.Transform(translation, turn)));
        Assert.Equal(MaterialQueryResult.Clear, Query(Turn(moving, turn), Turn(clear, turn), Vector3.Transform(translation, turn)));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(.01f)]
    public void NestedMaterialCountsEvenWithoutBoundaryCrossing(float distance)
    {
        var large = Shape(ColliderShapeKind.Box, Vector3.Zero, x: 1f, y: 1f, z: 1f);
        var small = Shape(ColliderShapeKind.Sphere, new(.2f, 0f, 0f), radius: .05f);
        Assert.Equal(MaterialQueryResult.Intersecting, Query(large, small, distance * Vector3.UnitX));
        Assert.Equal(MaterialQueryResult.Intersecting, Query(small, large, distance * Vector3.UnitX));
        Assert.Equal(MaterialQueryResult.Clear, Query(small with { Position = new(2f, 0f, 0f) }, large, distance * Vector3.UnitX));
    }

    /// <summary>A ball resting in a region just clear of its end face plainly overlaps it, and the query says so after a few points,
    /// whichever side it is asked from. Control: the same ball a centimetre outside that face is clear. Defect: searching all of the
    /// region's surface, 0.21 mm from the ball, before looking at the ball's → thousands of points.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABallRestingInARegionIsFoundAtOnce(bool regionFirst)
    {
        var region = Shape(ColliderShapeKind.Cylinder, Vector3.Zero, radius: .48f, y: .55f);
        var resting = Shape(ColliderShapeKind.Sphere, new(0f, -.55f + .00021f + .34f, 0f), radius: .34f);
        var outside = resting with { Position = new(0f, -.55f - .01f - .34f, 0f) };
        var before = _queries.SweepPoints;
        Assert.Equal(MaterialQueryResult.Intersecting, regionFirst ? Query(region, resting, Vector3.Zero) : Query(resting, region, Vector3.Zero));
        Assert.InRange(_queries.SweepPoints - before, 1, 100);
        Assert.Equal(MaterialQueryResult.Clear, regionFirst ? Query(region, outside, Vector3.Zero) : Query(outside, region, Vector3.Zero));
    }

    [Theory]
    [InlineData(ColliderShapeKind.Sphere)]
    [InlineData(ColliderShapeKind.Box)]
    [InlineData(ColliderShapeKind.Cylinder)]
    public void ActualAnnularBoreRemainsOpenForFinitePayloads(ColliderShapeKind kind)
    {
        var payload = Shape(kind, new(0f, -1f, 0f));
        var tube = Shape(ColliderShapeKind.Tube, Vector3.Zero, radius: .58f, x: .48f, y: .55f, z: 0f);
        Assert.Equal(MaterialQueryResult.Clear, Query(payload, tube, 2f * Vector3.UnitY));
        Assert.Equal(MaterialQueryResult.Intersecting, Query(payload with { Position = new(.4f, -1f, 0f) }, tube, 2f * Vector3.UnitY));
    }

    [Theory]
    [InlineData(ColliderShapeKind.Torus)]
    [InlineData(ColliderShapeKind.Frustum)]
    public void CurvedHollowMaterialKeepsItsOpenInterior(ColliderShapeKind kind)
    {
        var hollow = kind == ColliderShapeKind.Torus
            ? Shape(kind, Vector3.Zero, radius: .7f, x: 0f, y: .1f, z: ColliderDeclaration.FullSweep)
            : Shape(kind, Vector3.Zero, radius: .58f, x: .1f, y: .55f, z: .7f);
        var ball = Shape(ColliderShapeKind.Sphere, -Vector3.UnitY, radius: .2f);
        Assert.Equal(MaterialQueryResult.Clear, Query(ball, hollow, 2f * Vector3.UnitY));
        Assert.Equal(MaterialQueryResult.Intersecting, Query(ball with { Position = new(.7f, -1f, 0f) }, hollow, 2f * Vector3.UnitY));
    }

    public enum Approach { FlatEnd, RoundSide, Edge }

    /// <summary>A ball short of touching a region is clear and one just within the 0.2 mm margin meets it, whichever is asked first and
    /// whether it is still or passes that close on its way, and no answer takes more than a few thousand points. Defects: dividing the
    /// surface to prove the clearance → 436,000 points at 1 mm and 11 billion at 0.201 mm from the flat end; a pass checked only at its
    /// ends → clear at 0.199 mm.</summary>
    [Theory]
    [InlineData(Approach.FlatEnd)]
    [InlineData(Approach.RoundSide)]
    [InlineData(Approach.Edge)]
    public void ABallNearARegionIsDecidedAtLittleCost(Approach approach)
    {
        var region = Shape(ColliderShapeKind.Cylinder, Vector3.Zero, radius: .48f, y: .55f);
        // The region's point nearest the ball, the way out of it there, and a way past it.
        var (on, away, past) = approach switch
        {
            Approach.FlatEnd => (new Vector3(.1f, .55f, 0f), Vector3.UnitY, Vector3.UnitX),
            Approach.RoundSide => (new Vector3(.48f, .1f, 0f), Vector3.UnitX, Vector3.UnitZ),
            Approach.Edge => (new Vector3(.48f, .55f, 0f), Vector3.Normalize(new Vector3(1f, 1f, 0f)), Vector3.UnitZ),
            _ => throw new ArgumentOutOfRangeException(nameof(approach))
        };
        foreach (var (gap, expected) in new[] { (.001f, MaterialQueryResult.Clear), (.00025f, MaterialQueryResult.Clear),
            (.000201f, MaterialQueryResult.Clear), (.000199f, MaterialQueryResult.Intersecting), (-.001f, MaterialQueryResult.Intersecting) })
        {
            var ball = Shape(ColliderShapeKind.Sphere, on + (.34f + gap) * away, radius: .34f);
            var passing = ball with { Position = ball.Position - 1.3f * past };
            Decides(expected, ball, region, Vector3.Zero, gap);
            Decides(expected, region, ball, Vector3.Zero, gap);
            Decides(expected, passing, region, 3f * past, gap);
        }

        void Decides(MaterialQueryResult expected, HollowPartner moving, HollowPartner obstacle, Vector3 translation, float gap)
        {
            var before = _queries.SweepPoints;
            var result = Query(moving, obstacle, translation);
            var points = _queries.SweepPoints - before;
            Assert.True(result == expected && points <= 5_000, $"{gap * 1000f} mm, {moving.Shape} moving {translation}: {result}, {points} points");
        }
    }

    /// <summary>A box or cylinder a quarter of a millimetre short of a region is not in it and one 20 mm in is, over its end and beside
    /// it, level and tilted, whichever of the two is asked first, and no question measures more than the 16,384 points of its limit
    /// (Physics Core §3.3). Defects: a near miss left undecided, which a sensor counts as present; an answer that depends on the order.</summary>
    [Theory]
    [InlineData(ColliderShapeKind.Box, ColliderShapeKind.Box)]
    [InlineData(ColliderShapeKind.Box, ColliderShapeKind.Cylinder)]
    [InlineData(ColliderShapeKind.Cylinder, ColliderShapeKind.Box)]
    [InlineData(ColliderShapeKind.Cylinder, ColliderShapeKind.Cylinder)]
    public void ABodyAtARegionsBoundaryIsDecidedWhicheverIsAskedFirst(ColliderShapeKind regionKind, ColliderShapeKind bodyKind)
    {
        var region = Shape(regionKind, Vector3.Zero, radius: .48f, x: .48f, y: .55f, z: .48f);
        var side = regionKind == ColliderShapeKind.Box ? Vector3.UnitX : new Vector3(MathF.Cos(.5f), 0f, MathF.Sin(.5f));
        foreach (var angle in new[] { 0f, .3f })
            foreach (var (on, away) in new[] { (new Vector3(.1f, .55f, .05f), Vector3.UnitY), (.48f * side + .1f * Vector3.UnitY, side) })
                foreach (var (gap, expected) in new[] { (.001f, MaterialQueryResult.Clear), (.00025f, MaterialQueryResult.Clear),
                    (-.02f, MaterialQueryResult.Intersecting) })
                {
                    var body = Turn(Shape(bodyKind, Vector3.Zero, radius: .3f, x: .3f, y: .3f, z: .3f),
                        Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(1f, 2f, 3f)), angle));
                    // The body's point nearest the region lies the gap out from the region's face.
                    body = body with { Position = on + gap * away - MaterialSupport.Point(body, -away) };
                    foreach (var (first, second) in new[] { (region, body), (body, region) })
                    {
                        var before = _queries.SweepPoints;
                        var result = _queries.OverlapsMaterial(first, second);
                        var points = _queries.SweepPoints - before;
                        Assert.True(result == expected && points <= 16_384,
                            $"{gap * 1000f} mm along {away}, turned {angle}, {first.Shape} first: {result}, {points} points");
                    }
                }
    }

    /// <summary>A cone nested 1 mm inside another takes more points to prove clear than a question may measure. The search has by then
    /// shown that any overlap is under 10 mm deep, so neither is in the other; whether something may pass that close on its way stays
    /// undecided, which refuses a shot. Control: the outer cone with its wall 20 mm thicker inward is in the inner one. Defects: a
    /// question without a limit → millions of points; a body beside a region read as in it.</summary>
    [Fact]
    public void AQuestionStoppedAtItsLimitLeavesOutOnlyAGraze()
    {
        // The walls slope 0.1 m over 0.5 m, so 1 mm across them is 1.02 mm along the radius.
        var inner = Shape(ColliderShapeKind.Frustum, Vector3.Zero, radius: .15f, x: .05f, y: .25f, z: .25f);
        var outer = Shape(ColliderShapeKind.Frustum, Vector3.Zero, radius: .20102f, x: .05f, y: .25f, z: .30102f);
        foreach (var (first, second) in new[] { (inner, outer), (outer, inner) })
        {
            var before = _queries.SweepPoints;
            Assert.Equal(MaterialQueryResult.Clear, _queries.OverlapsMaterial(first, second));
            Assert.Equal(MaterialQueryResult.Unresolved, Query(first, second, Vector3.Zero));
            Assert.InRange(_queries.SweepPoints - before, 1, 2 * 16_384);
        }
        Assert.Equal(MaterialQueryResult.Intersecting, _queries.OverlapsMaterial(inner, outer with { Hx = .07f }));
    }

    /// <summary>A cylinder carried past a parallel one clears it 2 and 10 mm off and meets it 5 mm in, on whichever side it stands.
    /// Defect: a clearance shown along the mover's own axes only → a shot past a post is refused or allowed by the side it stands on.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(.4f)]
    [InlineData(.8f)]
    public void AParallelCylinderIsClearedOnWhicheverSideItStands(float side)
    {
        var moving = Shape(ColliderShapeKind.Cylinder, Vector3.Zero, radius: .3f, y: .3f);
        MaterialQueryResult Past(float gap) => Query(moving, Shape(ColliderShapeKind.Cylinder,
            new((.6f + gap) * MathF.Cos(side), 1f, (.6f + gap) * MathF.Sin(side)), radius: .3f, y: .5f), 1.5f * Vector3.UnitY);
        Assert.Equal(MaterialQueryResult.Clear, Past(.002f));
        Assert.Equal(MaterialQueryResult.Clear, Past(.01f));
        Assert.Equal(MaterialQueryResult.Intersecting, Past(-.005f));
    }

    /// <summary>A cylinder and a ring carried 4 m through a tube's or cone's hole clear it 2 and 20 mm off its wall and meet it 5 mm in,
    /// and so does the tube carried over them. Defect: a clearance shown only by dividing surfaces → a shot into a pipe is refused when
    /// the payload enters it beside its wall.</summary>
    [Theory]
    [InlineData(ColliderShapeKind.Cylinder, ColliderShapeKind.Tube)]
    [InlineData(ColliderShapeKind.Torus, ColliderShapeKind.Tube)]
    [InlineData(ColliderShapeKind.Cylinder, ColliderShapeKind.Frustum)]
    [InlineData(ColliderShapeKind.Torus, ColliderShapeKind.Frustum)]
    public void ABodyBesideTheWallOfAHoleItPassesThroughIsClear(ColliderShapeKind kind, ColliderShapeKind around)
    {
        // Both reach 0.42 m from their axis; both holes are 0.48 m in radius where they are narrowest.
        var body = kind == ColliderShapeKind.Torus
            ? Shape(kind, -2f * Vector3.UnitY, radius: .37f, x: 0f, y: .05f, z: ColliderDeclaration.FullSweep)
            : Shape(kind, -2f * Vector3.UnitY, radius: .42f, y: .3f);
        var hole = around == ColliderShapeKind.Tube
            ? Shape(around, Vector3.Zero, radius: .53f, x: .48f, y: 1f)
            : Shape(around, Vector3.Zero, radius: .53f, x: .05f, y: 1f, z: .63f);
        var along = 4f * Vector3.UnitY;
        foreach (var (gap, expected) in new[] { (.002f, MaterialQueryResult.Clear), (.02f, MaterialQueryResult.Clear), (-.005f, MaterialQueryResult.Intersecting) })
        {
            var beside = body with { Position = body.Position + (.06f - gap) * Vector3.Normalize(new Vector3(1f, 0f, .4f)) };
            Assert.Equal(expected, Query(beside, hole, along));
            Assert.Equal(expected, Query(hole, beside, -along));
        }
    }

    [Fact]
    public void PlaneSweepUsesWholeShapeSupport()
    {
        var plane = Shape(ColliderShapeKind.Plane, Vector3.Zero);
        var box = Shape(ColliderShapeKind.Box, Vector3.UnitY, x: .4f, y: .2f, z: .3f);
        Assert.Equal(MaterialQueryResult.Clear, Query(box, plane, -.5f * Vector3.UnitY));
        Assert.Equal(MaterialQueryResult.Intersecting, Query(box, plane, -Vector3.UnitY));
    }

    [Fact]
    public void MovingPartialTorusRetainsOpenCutMouthAndActualWall()
    {
        var bend = Shape(ColliderShapeKind.Torus, Vector3.Zero, radius: .7f, x: .16f, y: .24f, z: MathF.PI * .5f);
        var throughMouth = Shape(ColliderShapeKind.Sphere, new(.7f, 0f, -.4f), radius: .08f);
        // At the initial +X mouth the tangent is +Z; the annular cap cannot seal the bore.
        Assert.Equal(MaterialQueryResult.Clear, Query(bend, throughMouth, -.35f * Vector3.UnitZ));
        var rim = throughMouth with { Position = new(.92f, 0f, -.4f) };
        Assert.Equal(MaterialQueryResult.Intersecting, Query(bend, rim, -.5f * Vector3.UnitZ));
    }

    [Theory]
    [InlineData(ColliderShapeKind.Sphere)]
    [InlineData(ColliderShapeKind.Box)]
    [InlineData(ColliderShapeKind.Cylinder)]
    [InlineData(ColliderShapeKind.Tube)]
    [InlineData(ColliderShapeKind.Torus)]
    [InlineData(ColliderShapeKind.Frustum)]
    public void FiniteCylinderContainsWholeMaterialAndRefusesProtrusion(ColliderShapeKind kind)
    {
        var region = Shape(ColliderShapeKind.Cylinder, Vector3.Zero, radius: .48f, y: .55f);
        var shape = kind switch
        {
            ColliderShapeKind.Torus => Shape(kind, Vector3.Zero, radius: .25f, x: .02f, y: .08f, z: MathF.PI),
            ColliderShapeKind.Tube => Shape(kind, Vector3.Zero, radius: .3f, x: .2f, y: .25f),
            ColliderShapeKind.Frustum => Shape(kind, Vector3.Zero, radius: .25f, x: .05f, y: .25f, z: .35f),
            _ => Shape(kind, Vector3.Zero, radius: .3f, x: .25f, y: .25f, z: .25f)
        };
        Assert.True(MaterialQueryWorkspace.ContainsMaterial(region, shape, .001f));
        Assert.False(MaterialQueryWorkspace.ContainsMaterial(region, shape with { Position = new(.4f, 0f, 0f) }, .001f));
        Assert.False(MaterialQueryWorkspace.ContainsMaterial(region, shape with { Position = new(0f, .5f, 0f) }, .001f));
    }

    [Theory]
    [InlineData(ColliderShapeKind.Tube)]
    [InlineData(ColliderShapeKind.Frustum)]
    [InlineData(ColliderShapeKind.Torus)]
    public void CoaxialHollowMaterialAtTheInclusiveRadialBoundaryIsContained(ColliderShapeKind kind)
    {
        var region = Shape(ColliderShapeKind.Cylinder, Vector3.Zero, radius: .5f, y: .55f);
        var tube = kind switch
        {
            ColliderShapeKind.Frustum => Shape(kind, Vector3.Zero, radius: .5f, x: .05f, y: .25f, z: .4f),
            ColliderShapeKind.Torus => Shape(kind, Vector3.Zero, radius: .375f, x: 0f, y: .125f, z: ColliderDeclaration.FullSweep),
            _ => Shape(kind, Vector3.Zero, radius: .5f, x: .4f, y: .25f)
        };
        // The entire outer cylindrical surface lies exactly on the admitted boundary;
        // this is inclusive geometry, not a scene tolerance or historical trajectory.
        Assert.True(MaterialQueryWorkspace.ContainsMaterial(region, tube, 0f));
        Assert.False(MaterialQueryWorkspace.ContainsMaterial(region, tube with { Position = new(.01f, 0f, 0f) }, 0f));
    }

    [Fact]
    public void RadialContainmentChecksBoxCornersBeyondBothTransverseWidths()
    {
        var region = Shape(ColliderShapeKind.Cylinder, Vector3.Zero, radius: .48f, y: .55f);
        var box = Shape(ColliderShapeKind.Box, Vector3.Zero, x: .4f, y: .3f, z: .4f);
        Assert.False(MaterialQueryWorkspace.ContainsMaterial(region, box, .001f));
        var sphere = Shape(ColliderShapeKind.Sphere, Vector3.Zero, radius: .42f);
        Assert.Equal(.84f, Vector3.Dot(MaterialSupport.Point(sphere, Vector3.UnitX) -
            MaterialSupport.Point(sphere, -Vector3.UnitX), Vector3.UnitX));
        Assert.True(MaterialQueryWorkspace.ContainsMaterial(region, sphere, .001f));
    }

    /// <summary>Whatever its shape, attitude and place, a solid is in a cylinder 1 mm wider than its farthest material from the axis and
    /// not in one 1 mm narrower. The farthest material is the farthest of its surface points on a grid that misses the true farthest by
    /// under 0.3 mm. The arcs are swept from an eighth of a turn to the half that admission allows, and round, so the farthest lies on the
    /// round and on an end.
    /// Defect: a rim or an arc's end left out of the reach → a launcher that fires a load jammed across its barrel.</summary>
    [Theory]
    [InlineData(ColliderShapeKind.Cylinder)]
    [InlineData(ColliderShapeKind.Tube)]
    [InlineData(ColliderShapeKind.Frustum)]
    [InlineData(ColliderShapeKind.Torus)]
    public void ASolidIsContainedByItsFarthestMaterial(ColliderShapeKind kind)
    {
        const int grid = 128;
        var random = new Random(11);
        float Next(float low, float high) => low + (high - low) * random.NextSingle();
        for (var trial = 0; trial < 60; trial++)
        {
            var turn = trial % 4 == 0 ? Quaternion.Identity : Quaternion.CreateFromYawPitchRoll(Next(0f, 6.2f), Next(0f, 6.2f), Next(0f, 6.2f));
            var shape = kind switch
            {
                ColliderShapeKind.Torus => Shape(kind, Vector3.Zero, radius: .3f, x: .02f, y: .08f,
                    z: trial % 5 == 0 ? ColliderDeclaration.FullSweep : trial % 5 * MathF.PI / 4f),
                ColliderShapeKind.Frustum => Shape(kind, Vector3.Zero, radius: .25f, x: .05f, y: .25f, z: .35f),
                _ => Shape(kind, Vector3.Zero, radius: .3f, x: .2f, y: .25f)
            };
            shape = Turn(shape, turn) with { Position = trial % 3 == 0 ? Vector3.Zero : new(Next(-.3f, .3f), Next(-.3f, .3f), Next(-.3f, .3f)) };
            var farthest = 0f;
            for (var face = 0; face < MaterialSurface.Count(shape); face++)
                for (var u = 0; u <= grid; u++)
                    for (var v = 0; v <= grid; v++)
                    {
                        var point = new MaterialSurface(shape, face).Point((float)u / grid, (float)v / grid);
                        farthest = MathF.Max(farthest, MathF.Sqrt(point.X * point.X + point.Z * point.Z));
                    }
            bool Contained(float radius) => MaterialQueryWorkspace.ContainsMaterial(
                Shape(ColliderShapeKind.Cylinder, Vector3.Zero, radius: radius, y: 2f), shape, 0f);
            Assert.True(Contained(farthest + .001f), $"trial {trial}: outside {farthest + .001f}");
            Assert.False(Contained(farthest - .001f), $"trial {trial}: inside {farthest - .001f}");
        }
    }

    private static readonly float[] AlmostSquare = [0f, 1e-7f, 1e-6f, 3e-6f, 1e-5f, 1e-4f, 1e-3f];

    /// <summary>From exactly along its axis to a milliradian off it, a solid's support point is on the solid and as far that way as its
    /// farthest surface point on a grid that misses the true farthest by under 0.3 mm. Defect: the way across the axis taken as what is
    /// left of an almost axial direction, which is mostly rounding → a support point up to 0.3 m off the solid.</summary>
    [Theory]
    [InlineData(ColliderShapeKind.Cylinder)]
    [InlineData(ColliderShapeKind.Tube)]
    [InlineData(ColliderShapeKind.Frustum)]
    [InlineData(ColliderShapeKind.Torus)]
    public void ASupportAlmostAlongTheAxisIsTheFarthestMaterial(ColliderShapeKind kind)
    {
        var random = new Random(13);
        foreach (var tilt in AlmostSquare)
            for (var trial = 0; trial < 24; trial++)
            {
                var shape = Turn(Sample(kind, segment: trial % 2 == 1), AnyTurn(random));
                var direction = Vector3.Normalize((trial % 3 == 0 ? -shape.U1 : shape.U1) + tilt * AnyAcross(shape, random));
                var support = MaterialSupport.Point(shape, direction);
                var off = HollowContactQuery.SurfaceDistance(shape, support, out _, out _);
                var beyond = Vector3.Dot(support, direction) - Farthest(shape, direction);
                Assert.True(MathF.Abs(off) < .0002f && MathF.Abs(beyond) < .001f,
                    $"tilt {tilt}: {off * 1000f} mm off the solid, {beyond * 1000f} mm beyond the farthest");
            }
    }

    /// <summary>An almost upright tube, cone or ring whose lowest point is 2 mm above a floor or a box has its nearest contact there, and
    /// none that is closer. Defect: the same support point off the solid → contact 2 mm short read as hundreds of millimetres deep.</summary>
    [Theory]
    [InlineData(ColliderShapeKind.Tube, ColliderShapeKind.Plane)]
    [InlineData(ColliderShapeKind.Tube, ColliderShapeKind.Box)]
    [InlineData(ColliderShapeKind.Frustum, ColliderShapeKind.Plane)]
    [InlineData(ColliderShapeKind.Frustum, ColliderShapeKind.Box)]
    [InlineData(ColliderShapeKind.Torus, ColliderShapeKind.Plane)]
    [InlineData(ColliderShapeKind.Torus, ColliderShapeKind.Box)]
    public void AnAlmostUprightHollowSolidTouchesAFloorWhereItIs(ColliderShapeKind kind, ColliderShapeKind floorKind)
    {
        var random = new Random(19);
        var contacts = new HollowContact[HollowContactQuery.Capacity];
        var floor = floorKind == ColliderShapeKind.Plane ? Shape(floorKind, Vector3.Zero) : Shape(floorKind, -.5f * Vector3.UnitY, x: 2f, y: .5f, z: 2f);
        foreach (var tilt in AlmostSquare)
            for (var trial = 0; trial < 24; trial++)
            {
                var turn = AnyTurn(random);
                var ground = Turn(floor, turn);
                var shape = Sample(kind, segment: false);
                shape = Turn(Turn(shape, Quaternion.CreateFromAxisAngle(AnyAcross(shape, random), tilt)), turn);
                shape = shape with { Position = (.002f + Farthest(shape, -ground.U1)) * ground.U1 };
                var count = HollowContactQuery.Measure(ground, ShapeGeometry.Solid(shape), .01f, contacts);
                var nearest = contacts.Take(count).Select(contact => contact.Gap).DefaultIfEmpty(float.NaN).Min();
                Assert.True(MathF.Abs(nearest - .002f) < .001f, $"tilt {tilt}: nearest contact {nearest * 1000f} mm");
            }
    }

    /// <summary>A cylinder leaning by a few millionths of a radian, as a Weight does when it has come to rest, is carried end on against
    /// the wall of a tube or cone. It meets a wall that stands 5 mm or more in its way, and clears one 5 mm short of it. Defect: the
    /// two called apart along their nearly common axis → a cannon fires a Weight into a pipe.</summary>
    [Theory]
    [InlineData(ColliderShapeKind.Tube)]
    [InlineData(ColliderShapeKind.Frustum)]
    public void AnAlmostSquareCylinderMeetsTheWallInItsWay(ColliderShapeKind kind)
    {
        var random = new Random(17);
        foreach (var tilt in AlmostSquare)
            for (var trial = 0; trial < 40; trial++)
            {
                var cylinder = Shape(ColliderShapeKind.Cylinder, Vector3.Zero, radius: .36f, y: .28f);
                cylinder = Turn(cylinder, Quaternion.CreateFromAxisAngle(AnyAcross(cylinder, random), tilt));
                var turn = AnyTurn(random);
                foreach (var (inWay, expected) in new[] { (-.005f, MaterialQueryResult.Clear), (.005f, MaterialQueryResult.Intersecting),
                    (.05f, MaterialQueryResult.Intersecting), (.25f, MaterialQueryResult.Intersecting) })
                {
                    // The wall's lower end passes over the cylinder's middle; the cylinder's upper end travels 1 m, to 1.28 m.
                    var wall = Sample(kind, segment: false) with { Position = new(.675f, 1.28f - inWay + .5f, 0f) };
                    var result = Query(Turn(cylinder, turn), Turn(wall, turn), Vector3.Transform(Vector3.UnitY, turn));
                    Assert.True(result == expected, $"tilt {tilt}, {inWay * 1000f} mm in the way: {result}");
                }
            }
    }

    private static HollowPartner Sample(ColliderShapeKind kind, bool segment) => kind switch
    {
        ColliderShapeKind.Torus => Shape(kind, Vector3.Zero, radius: .6f, x: .02f, y: .2f, z: segment ? MathF.PI / 2f : ColliderDeclaration.FullSweep),
        ColliderShapeKind.Frustum => Shape(kind, Vector3.Zero, radius: .7f, x: .05f, y: .5f, z: .6f),
        _ => Shape(kind, Vector3.Zero, radius: .7f, x: .65f, y: .5f)
    };

    private static Vector3 AnyAcross(HollowPartner shape, Random random)
    {
        var (sin, cos) = MathF.SinCos(MathF.Tau * random.NextSingle());
        return cos * shape.U0 + sin * shape.U2;
    }

    /// <summary>How far a solid's surface points on a dense grid reach along a direction.</summary>
    private static float Farthest(HollowPartner shape, Vector3 direction)
    {
        const int grid = 128;
        var farthest = float.NegativeInfinity;
        for (var face = 0; face < MaterialSurface.Count(shape); face++)
            for (var u = 0; u <= grid; u++)
                for (var v = 0; v <= grid; v++)
                    farthest = MathF.Max(farthest, Vector3.Dot(new MaterialSurface(shape, face).Point((float)u / grid, (float)v / grid), direction));
        return farthest;
    }

    [Fact]
    public void ReusedWorkspaceDiscardsPendingCellsAfterEarlyReturns()
    {
        var large = Shape(ColliderShapeKind.Box, Vector3.Zero, x: 1f, y: 1f, z: 1f);
        var small = Shape(ColliderShapeKind.Sphere, Vector3.Zero, radius: .05f);
        Assert.Equal(MaterialQueryResult.Intersecting, Query(large, small, Vector3.Zero));
        Assert.Equal(MaterialQueryResult.Clear, Query(large, small with { Position = 3f * Vector3.UnitX }, Vector3.Zero));
        var independent = new MaterialQueryWorkspace();
        Assert.Equal(MaterialQueryResult.Clear, independent.SweepMaterial(large, small with { Position = 3f * Vector3.UnitX }, Vector3.Zero));
        Assert.Equal(MaterialQueryResult.Intersecting, Query(large, small, Vector3.Zero));
    }

    private MaterialQueryResult Query(HollowPartner moving, HollowPartner obstacle, Vector3 translation) =>
        _queries.SweepMaterial(moving, obstacle, translation);

    private static Quaternion AnyTurn(Random random) => Quaternion.CreateFromYawPitchRoll(
        MathF.Tau * random.NextSingle(), MathF.Tau * random.NextSingle(), MathF.Tau * random.NextSingle());

    private static HollowPartner Turn(HollowPartner shape, Quaternion turn) => shape with
    {
        Position = Vector3.Transform(shape.Position, turn), U0 = Vector3.Transform(shape.U0, turn),
        U1 = Vector3.Transform(shape.U1, turn), U2 = Vector3.Transform(shape.U2, turn)
    };
}
