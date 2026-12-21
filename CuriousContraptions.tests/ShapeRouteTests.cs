using System.Numerics;
using System.Runtime.CompilerServices;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using DeclaredDescriptor = CuriousContraptions.Abstractions.ColliderDescriptor;
using DeclaredKind = CuriousContraptions.Abstractions.ColliderShapeKind;
using MaterialProperties = CuriousContraptions.Abstractions.MaterialProperties;

namespace CuriousContraptions.Tests;

/// <summary>
/// S6f shape-pair tables (owner decision 24h: S6 closes when every per-capability enum chain is a table with a test that every enum
/// value has a route). Contract: _bmad-output/implementation-artifacts/spec-s6f-shape-pair-tables.md, rows F1 to F7.
/// <para>F1 proves every solid contact cell, and F6 the hollow–solid and hollow–hollow cells, through real Runs in both declaration
/// orders; F2 and F3 enumerate the physics and declaration shape enums through their public queries, and F7 the off-axis containment
/// surfaces; F4 (architecture guard: allocation-free dispatch) and F5 (architecture guard: route coverage) are the named guards.
/// Placement's route coverage is PlacementPoseTests.EveryColliderKindRestsByItsPlacementRowOrIsRefused.</para>
/// </summary>
public sealed class ShapeRouteTests
{
    public enum Support : byte { Plane, Box, Sphere, Cylinder }
    public enum Falling : byte { Sphere, Box, Cylinder }

    /// <summary>The falling body's half-size: sphere radius, box half-extent, cylinder radius and half-width (m).</summary>
    private const float Size = .1f;
    /// <summary>The release gap between the body's lowest point and the support top at y = 0 (m).</summary>
    private const float Gap = .05f;
    /// <summary>Contact-slop scale (m): a resting or landing body's lowest point stays within it of the support top. A missing or
    /// wrongly oriented cell puts the body more than <see cref="FellThrough"/> below the top within the window, ten times this.</summary>
    private const float Slop = .01f;
    /// <summary>The fall-through depth (m) the control must exceed, and a missing cell would exceed, within the window.</summary>
    private const float FellThrough = .1f;
    /// <summary>The control's lateral offset (m): beyond every support's half-width (0.5 m) plus the body's half-size.</summary>
    private const float Beside = 1.5f;
    private static readonly LawMaterial Dead = new(0f, .1f, .5f, 0f);

    /// <summary>The first value past each shape enum's last member, and the largest byte: an off-by-one bounds check (≤ for &lt;)
    /// admits the first and refuses only the second.</summary>
    private const byte FirstUndefinedPhysics = 7, FirstUndefinedDeclared = 9, Undefined = byte.MaxValue;

    public static TheoryData<Falling, Support, bool> SolidPairs()
    {
        var data = new TheoryData<Falling, Support, bool>();
        foreach (var falling in Enum.GetValues<Falling>())
            foreach (var support in Enum.GetValues<Support>())
                foreach (var supportFirst in new[] { false, true })
                    data.Add(falling, support, supportFirst);
        return data;
    }

    /// <summary>F1: a body released 0.05 m above a support's top lands and rests on it, in both collider index orders, so every ordered
    /// solid cell (15) is reached with its own orientation. Control, inline: the same body beside a finite support (or, over the
    /// unbounded plane, with its collision disabled) falls through y = 0.</summary>
    [Theory]
    [MemberData(nameof(SolidPairs))]
    public void EverySolidPairArrestsAFallingBodyInBothDeclarationOrders(Falling falling, Support support, bool supportFirst)
    {
        var scene = new LawScene(bench: false);
        var release = new Vector3(0f, Size + Gap, 0f);
        if (supportFirst) DeclareSupport(scene, support);
        var body = DeclareFalling(scene, falling, release);
        if (!supportFirst) DeclareSupport(scene, support);
        var control = DeclareFalling(scene, falling, release + new Vector3(Beside, 0f, 0f));
        if (support == Support.Plane) scene.DisableCollision(scene.ColliderOf(control));
        var world = scene.Admit();
        var deepest = float.PositiveInfinity;
        var final = world.Step(world.TicksPerSecond / 2, (_, state) => deepest = MathF.Min(deepest, Lowest(falling, state[body])));
        Assert.True(deepest > -Slop, $"the body sank {-deepest} m below the support top");
        Assert.InRange(Lowest(falling, final[body]), -Slop, Slop);
        Assert.True(Lowest(falling, final[control]) < -FellThrough, "control: the body beside the support did not fall");
    }

    private static GpuBodyId DeclareFalling(LawScene scene, Falling falling, Vector3 at) => falling switch
    {
        Falling.Sphere => scene.Sphere(at, Size, 1f, Dead, default, default, 0f, LawScene.Gravity),
        Falling.Box => scene.Box(at, new(Size), 1f, Dead),
        Falling.Cylinder => scene.Cylinder(at, Size, Size, 1f, Dead),
        _ => throw new ArgumentOutOfRangeException(nameof(falling))
    };

    /// <summary>A static support whose top is y = 0, centred under the body. The plane is a child collider of a static carrier body
    /// buried 3 m below it.</summary>
    private static void DeclareSupport(LawScene scene, Support support)
    {
        switch (support)
        {
            case Support.Plane:
                var carrier = scene.StaticBox(new(0f, -3f, 0f), new(Size), material: Dead);
                scene.ChildCollider(carrier, ColliderShapeKind.Plane, new(0f, 3f, 0f), 0f);
                break;
            case Support.Box: scene.StaticBox(new(0f, -.25f, 0f), new(.5f, .25f, .5f), material: Dead); break;
            case Support.Sphere: scene.StaticSphere(new(0f, -.5f, 0f), .5f, Quaternion.Identity, Dead); break;
            case Support.Cylinder: scene.StaticCylinder(new(0f, -.25f, 0f), .5f, .25f, material: Dead); break;
            default: throw new ArgumentOutOfRangeException(nameof(support));
        }
    }

    /// <summary>The body's lowest world height from its pose: the support distance of its shape along −Y.</summary>
    private static float Lowest(Falling falling, LawBody body)
    {
        var x = Vector3.Transform(Vector3.UnitX, body.Rotation).Y;
        var y = Vector3.Transform(Vector3.UnitY, body.Rotation).Y;
        var z = Vector3.Transform(Vector3.UnitZ, body.Rotation).Y;
        var below = falling switch
        {
            Falling.Sphere => Size,
            Falling.Box => Size *(MathF.Abs(x) + MathF.Abs(y) + MathF.Abs(z)),
            _ => Size *MathF.Abs(y) + Size *MathF.Sqrt(MathF.Max(0f, 1f - y * y))
        };
        return body.Position.Y - below;
    }

    public enum HollowRest : byte { BallInLyingTube, BallInFunnel, FrustumRingOnTubeEnd }

    /// <summary>The funnel (a static upright Frustum at the origin): bottom outer radius, wall, half-height and top outer radius (m).
    /// Its inner wall runs from radius 0.08 m at y = −0.3 m to 0.38 m at y = +0.3 m, rising 2 m per metre of radius.</summary>
    private const float FunnelBottom = .1f, FunnelWall = .02f, FunnelHalfHeight = .3f, FunnelTop = .4f;
    /// <summary>The ball in the funnel: wider than its 0.08 m inner bottom, so it cannot pass.</summary>
    private const float FunnelBall = .15f;
    /// <summary>The ball's resting centre on the funnel axis, where its distance to the inner wall line r = 0.08 + k (y + 0.3), k = 0.5,
    /// equals its radius: y = (0.15 √(1 + k²) − 0.08) / k − 0.3 = −0.1246 m. Its contact is on the inner wall at (0.134, −0.192),
    /// inside the wall's height, with the normal into the ball pointing inward and up.</summary>
    private static readonly float FunnelRest =
        (FunnelBall * MathF.Sqrt(1f + Slope * Slope) - (FunnelBottom - FunnelWall)) / Slope - FunnelHalfHeight;
    private const float Slope = (FunnelTop - FunnelBottom) / (2f * FunnelHalfHeight);

    public static TheoryData<HollowRest, bool> HollowRests()
    {
        var data = new TheoryData<HollowRest, bool>();
        foreach (var rest in Enum.GetValues<HollowRest>())
            foreach (var hollowFirst in new[] { false, true })
                data.Add(rest, hollowFirst);
        return data;
    }

    /// <summary>F6: a hollow support holds its partner on its inner side in both collider index orders, so the hollow–solid cells
    /// reach the hollow route with the hollow collider in either declaration position, and one hollow–hollow pair (Tube, Frustum)
    /// does too. Rests, each predicted from the lanes:
    /// <list type="bullet">
    /// <item>a 0.1 m ball released 0.05 m above the bore floor of a lying Tube (outer 0.4 m, inner 0.3 m, half-length 0.5 m along x)
    /// rests on that floor, its centre at y = −0.3 + 0.1 = −0.2 m;</item>
    /// <item>a 0.15 m ball released 24 mm (perpendicular) above the funnel's inner wall rests on the axis at <see cref="FunnelRest"/>;</item>
    /// <item>a Frustum ring (bottom outer 0.3 m, wall 0.05 m, half-height 0.1 m, top 0.25 m) released 0.05 m above a static Tube's end
    /// (outer 0.3 m, inner 0.25 m, top y = 0.2 m) rests coaxially on it, its centre at 0.2 + 0.1 = 0.3 m.</item>
    /// </list>
    /// The deepest centre stays within slop of the rest, the final centre is at it and on the axis (an inward contact normal; an
    /// outward one pushes the partner through the wall below the rest, and a sideways one walks it off the axis). A hollow route that
    /// took the wrong collider as the hollow one refuses the Run ("A hollow solid requires a hollow collider kind."). Control, inline:
    /// the same partner 1.5 m beside the hollow falls more than 0.1 m.</summary>
    [Theory]
    [MemberData(nameof(HollowRests))]
    public void AHollowSupportHoldsItsPartnerInBothDeclarationOrders(HollowRest rest, bool hollowFirst)
    {
        var scene = new LawScene(bench: false);
        var (release, resting) = rest switch
        {
            HollowRest.BallInLyingTube => (new Vector3(0f, -.15f, 0f), -.2f),
            HollowRest.BallInFunnel => (new Vector3(0f, -.07f, 0f), FunnelRest),
            HollowRest.FrustumRingOnTubeEnd => (new Vector3(0f, .35f, 0f), .3f),
            _ => throw new ArgumentOutOfRangeException(nameof(rest))
        };
        if (hollowFirst) DeclareHollow(scene, rest);
        var body = DeclarePartner(scene, rest, release);
        if (!hollowFirst) DeclareHollow(scene, rest);
        var control = DeclarePartner(scene, rest, release + new Vector3(Beside, 0f, 0f));
        var world = scene.Admit();
        var deepest = float.PositiveInfinity;
        var final = world.Step(world.TicksPerSecond, (_, state) => deepest = MathF.Min(deepest, state[body].Position.Y));
        Assert.True(deepest > resting - Slop, $"the partner sank to {deepest} m, below its rest {resting} m");
        Assert.InRange(final[body].Position.Y, resting - Slop, resting + Slop);
        var position = final[body].Position;
        Assert.True(MathF.Sqrt(position.X * position.X + position.Z * position.Z) < Slop, $"the partner left the axis: {position}");
        Assert.True(final[control].Position.Y < release.Y - FellThrough, "control: the partner beside the hollow did not fall");
    }

    private static void DeclareHollow(LawScene scene, HollowRest rest)
    {
        switch (rest)
        {
            case HollowRest.BallInLyingTube:
                scene.StaticHollow(ColliderShapeKind.Tube, Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2), .4f,
                    new(.3f, .5f, 0f), Dead);
                break;
            case HollowRest.BallInFunnel:
                scene.StaticHollow(ColliderShapeKind.Frustum, Vector3.Zero, Quaternion.Identity, FunnelBottom,
                    new(FunnelWall, FunnelHalfHeight, FunnelTop), Dead);
                break;
            case HollowRest.FrustumRingOnTubeEnd:
                scene.StaticHollow(ColliderShapeKind.Tube, Vector3.Zero, Quaternion.Identity, .3f, new(.25f, .2f, 0f), Dead);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(rest));
        }
    }

    private static GpuBodyId DeclarePartner(LawScene scene, HollowRest rest, Vector3 at) => rest switch
    {
        HollowRest.BallInLyingTube => scene.Sphere(at, Size, 1f, Dead, default, default, 0f, LawScene.Gravity),
        HollowRest.BallInFunnel => scene.Sphere(at, FunnelBall, 1f, Dead, default, default, 0f, LawScene.Gravity),
        HollowRest.FrustumRingOnTubeEnd => scene.DynamicHollow(ColliderShapeKind.Frustum, at, Quaternion.Identity, .3f,
            new(.05f, .1f, .25f), Dead, 1f, Vector3.One, gravity: LawScene.Gravity),
        _ => throw new ArgumentOutOfRangeException(nameof(rest))
    };

    /// <summary>One physics kind's stated lanes and its analytic answers, upright and turned 90° about z: its +Y support height, its
    /// surface distance from (0, 1 m, 0), and its radial extent about its own axis.</summary>
    private sealed record Expected(float Radius, Vector3 Lanes, float UprightSupport, float TurnedSupport, float UprightDistance,
        float TurnedDistance, float RadialExtent);

    /// <summary>Derived by hand from each kind's lane meaning (ColliderDescriptor's documentation). Turned, the query point is local
    /// (1, 0, 0): the tube's outer wall is 0.7 m away, the frustum's nearest feature its outer bottom corner (0.3, −0.1), the torus's
    /// tube centreline 0.7 m away less its 0.1 m tube radius.</summary>
    private static readonly Dictionary<ColliderShapeKind, Expected> Kinds = new()
    {
        [ColliderShapeKind.Sphere] = new(.2f, new(.2f), .2f, .2f, .8f, .8f, .2f),
        [ColliderShapeKind.Box] = new(0f, new(.1f, .2f, .3f), .2f, .1f, .8f, .9f, MathF.Sqrt(.1f * .1f + .3f * .3f)),
        [ColliderShapeKind.Cylinder] = new(.25f, new(.25f, .15f, .25f), .15f, .25f, .85f, .75f, .25f),
        [ColliderShapeKind.Tube] = new(.3f, new(.2f, .1f, 0f), .1f, .3f, MathF.Sqrt(.2f * .2f + .9f * .9f), .7f, .3f),
        [ColliderShapeKind.Frustum] = new(.3f, new(.05f, .1f, .2f), .1f, .3f, MathF.Sqrt(.15f * .15f + .9f * .9f),
            MathF.Sqrt(.7f * .7f + .1f * .1f), .3f),
        [ColliderShapeKind.Torus] = new(.3f, new(.05f, .1f, ColliderDeclaration.FullSweep), .1f, .4f, MathF.Sqrt(.3f * .3f + 1f) - .1f,
            .6f, .4f)
    };

    /// <summary>The containment margin (m) either side of the analytic radial extent: inside the smallest lane difference of the data
    /// (50 mm), far above rounding.</summary>
    private const float Margin = .002f;

    public static TheoryData<ColliderShapeKind, bool> PhysicsKinds()
    {
        var data = new TheoryData<ColliderShapeKind, bool>();
        foreach (var kind in Enum.GetValues<ColliderShapeKind>())
            foreach (var turned in new[] { false, true })
                data.Add(kind, turned);
        return data;
    }

    /// <summary>F2: every physics kind reaches its support, surface distance and coaxial containment rows. Tolerance 0.2 mm
    /// (PhysicalTolerance.ContactSeparationMetres), under half of the smallest gap a wrong row makes in this data. For the closest pair,
    /// a Tube↔Frustum row swap, the surface distance moves by 22 mm upright for the Tube (0.922 m becomes 0.900 m) and 11 mm for the
    /// Frustum (0.912 m becomes 0.901 m), and by 7.1 mm turned for both (0.700 m against 0.707 m), so half the smallest gap is 3.5 mm;
    /// support and coaxial containment do not change under that swap (both kinds' +Y support is the 0.1 m half-height and their largest
    /// radius 0.3 m), and F7 covers the containment surfaces. Boundary: Plane's refusals, with the parameter each public entry names.</summary>
    [Theory]
    [MemberData(nameof(PhysicsKinds))]
    public void EveryPhysicsShapeReachesItsSupportSurfaceAndContainment(ColliderShapeKind kind, bool turned)
    {
        var turn = turned ? Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2) : Quaternion.Identity;
        var (u0, u1, u2) = (Vector3.Transform(Vector3.UnitX, turn), Vector3.Transform(Vector3.UnitY, turn), Vector3.Transform(Vector3.UnitZ, turn));
        var probe = new Vector3(0f, 1f, 0f);
        if (kind == ColliderShapeKind.Plane)
        {
            var plane = new HollowPartner(kind, Vector3.Zero, u0, u1, u2, 0f, 0f, 0f, 0f);
            Refused("Support requires a finite collider.", "shape", () => MaterialSupport.Point(plane, Vector3.UnitY));
            Refused("A rigid union requires finite collider surfaces.", "shape",
                () => HollowContactQuery.SurfaceDistance(plane, probe, out _, out _));
            Refused("A material surface must be finite.", "s", () => MaterialSurface.Count(plane));
            // The passage reach has no public entry that admits a plane participant short of a sensor scene; its row is the entry.
            Refused("Passage participants require finite collider shapes.", "scene", () => ShapeGeometry.Row(kind).PassageReach(0f, default));
            return;
        }
        Assert.True(Kinds.TryGetValue(kind, out var expected), $"{kind} has no expectation in the test data");
        var shape = new HollowPartner(kind, Vector3.Zero, u0, u1, u2, expected.Radius, expected.Lanes.X, expected.Lanes.Y, expected.Lanes.Z);
        const float tolerance = Abstractions.PhysicalTolerance.ContactSeparationMetres;
        Assert.Equal(turned ? expected.TurnedSupport : expected.UprightSupport, MaterialSupport.Point(shape, Vector3.UnitY).Y, tolerance);
        Assert.Equal(turned ? expected.TurnedDistance : expected.UprightDistance,
            HollowContactQuery.SurfaceDistance(shape, probe, out _, out _), tolerance);
        var query = new CylindricalContainmentQuery();
        HollowPartner Region(float radius) => new(ColliderShapeKind.Cylinder, Vector3.Zero, u0, u1, u2, radius, radius, 1f, radius);
        Assert.Equal(MaterialContainmentResult.Inside, query.Contains(Region(expected.RadialExtent + Margin), shape, 0f));
        Assert.Equal(MaterialContainmentResult.Outside, query.Contains(Region(expected.RadialExtent - Margin), shape, 0f));
    }

    /// <summary>F7: a Tube or Frustum turned off an upright region's axis is decided by its material surface patches (their count,
    /// derivative bounds and points), not by a coaxial rule. Turned 90° about z, its axis lies along x, so its farthest material from
    /// the region's y axis is an outer rim point at x = ±h, z = ±r: the extent is √(h² + r²) with r its largest outer radius. The Tube
    /// (outer 0.3 m, inner 0.2 m, h 0.1 m) reaches √0.1 = 0.316 m; the Frustum (bottom 0.2 m, wall 0.05 m, h 0.1 m, top 0.4 m) reaches
    /// √0.17 = 0.412 m. With the Tube's rows the Frustum's lanes would make a 0.2 m cylinder reaching √0.05 = 0.224 m, inside the
    /// 0.410 m region the Frustum must overflow, so a swap of the two rows fails the Outside assertion. Margin 2 mm either side.</summary>
    [Theory]
    [InlineData(ColliderShapeKind.Tube)]
    [InlineData(ColliderShapeKind.Frustum)]
    public void AnOffAxisHollowShapeIsDecidedByItsSurfacePatches(ColliderShapeKind kind)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2);
        var (u0, u1, u2) = (Vector3.Transform(Vector3.UnitX, turn), Vector3.Transform(Vector3.UnitY, turn), Vector3.Transform(Vector3.UnitZ, turn));
        var (shape, extent) = kind == ColliderShapeKind.Tube
            ? (new HollowPartner(kind, Vector3.Zero, u0, u1, u2, .3f, .2f, .1f, 0f), MathF.Sqrt(.1f * .1f + .3f * .3f))
            : (new HollowPartner(kind, Vector3.Zero, u0, u1, u2, .2f, .05f, .1f, .4f), MathF.Sqrt(.1f * .1f + .4f * .4f));
        HollowPartner Region(float radius) =>
            new(ColliderShapeKind.Cylinder, Vector3.Zero, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, radius, radius, 1f, radius);
        Assert.NotEqual(Vector3.UnitY, shape.U1);
        var query = new CylindricalContainmentQuery();
        Assert.Equal(MaterialContainmentResult.Inside, query.Contains(Region(extent + Margin), shape, 0f));
        Assert.Equal(MaterialContainmentResult.Outside, query.Contains(Region(extent - Margin), shape, 0f));
    }

    public static TheoryData<DeclaredKind> DeclaredKinds()
    {
        var data = new TheoryData<DeclaredKind>();
        foreach (var kind in Enum.GetValues<DeclaredKind>()) data.Add(kind);
        data.Add((DeclaredKind)FirstUndefinedDeclared);
        data.Add((DeclaredKind)Undefined);
        return data;
    }

    /// <summary>A declaration kind's stated lanes and the physics kind and lanes it admits into (no physics kind: refused).</summary>
    private static (Vector3 Extents, float Radius, ColliderShapeKind? Physics, float LaneRadius, MetreVector Lanes) DeclaredLanes(
        DeclaredKind kind) => kind switch
    {
        DeclaredKind.Sphere => (new(.2f), 0f, ColliderShapeKind.Sphere, .2f, default),
        DeclaredKind.Box => (new(.1f, .2f, .3f), 0f, ColliderShapeKind.Box, 0f, new(.1f, .2f, .3f)),
        DeclaredKind.Cylinder => (new(.25f, .15f, .25f), 0f, ColliderShapeKind.Cylinder, .25f, new(0f, .15f, 0f)),
        DeclaredKind.Tube => (new(.2f, .1f, 0f), .3f, ColliderShapeKind.Tube, .3f, new(.2f, .1f, 0f)),
        DeclaredKind.Torus => (new(.05f, .1f, ColliderDeclaration.FullSweep), .3f, ColliderShapeKind.Torus, .3f,
            new(.05f, .1f, ColliderDeclaration.FullSweep)),
        DeclaredKind.Frustum => (new(.05f, .1f, .2f), .3f, ColliderShapeKind.Frustum, .3f, new(.05f, .1f, .2f)),
        DeclaredKind.Plane or DeclaredKind.Capsule or DeclaredKind.Mesh => (new(.25f, .15f, .25f), 0f, null, 0f, default),
        _ => (new(.1f), 0f, null, 0f, default)
    };

    private static DeclaredDescriptor Descriptor(DeclaredKind kind) =>
        new(kind, DeclaredLanes(kind).Extents, Vector3.Zero, Quaternion.Identity, new MaterialProperties(0f, .3f, 0f, .1f),
            DeclaredLanes(kind).Radius);

    /// <summary>F3: every declaration kind admits into the physics kind of the same name with the declared lanes, or is refused as an
    /// unsupported baked shape. Boundary: undefined declaration values (the first, 9, and 255) are refused at admission and by the
    /// hollowness query. Control: the cylinder of the same size is admitted.</summary>
    [Theory]
    [MemberData(nameof(DeclaredKinds))]
    public void EveryDeclaredShapeAdmitsItsLanesOrIsRefused(DeclaredKind kind)
    {
        var descriptor = Descriptor(kind);
        if (!Enum.IsDefined(kind))
        {
            Refused("Unsupported baked collider shape.", null, () => ExtractedCollider.Admit(descriptor));
            Refused("Unsupported baked collider shape.", null, () => DeclaredDescriptor.Hollow(kind));
            Assert.Equal(ColliderShapeKind.Cylinder, ExtractedCollider.Admit(Descriptor(DeclaredKind.Cylinder)).ShapeKind);
            return;
        }
        var row = DeclaredLanes(kind);
        if (row.Physics is not { } physics)
        {
            Refused("Unsupported baked collider shape.", null, () => ExtractedCollider.Admit(descriptor));
            Assert.Equal(ColliderShapeKind.Cylinder, ExtractedCollider.Admit(descriptor with { ShapeKind = DeclaredKind.Cylinder }).ShapeKind);
            return;
        }
        var admitted = ExtractedCollider.Admit(descriptor);
        Assert.Equal(physics, admitted.ShapeKind);
        Assert.Equal(row.LaneRadius, admitted.Radius);
        Assert.Equal(row.Lanes, admitted.HalfExtents);
    }

    /// <summary>F4 (architecture guard: allocation-free dispatch): resolving any of the 49 ordered pair cells allocates nothing, and
    /// a no-contact manifold allocates nothing for every solid cell except box against plane, whose kernel builds its own candidate
    /// list (unchanged by S6f: 120 B per call on fd8bd173, run log E11, .tools/s6f-evidence/f4-baseline.log; deferred to
    /// ENGINE-TICK-ALLOCATION). Control: a list allocation is counted. Each window is read inside a no-GC region
    /// (<see cref="ThreadAllocations"/>).</summary>
    [Fact]
    public void TheShapePairDispatchAllocatesNothing()
    {
        const int calls = 1000;
        var kinds = Enum.GetValues<ShapeKind>();
        // One warm-up lookup runs the tables' one-time static construction outside the measured window.
        var resolved = ShapeRoutes.Pair(ShapeKind.Sphere, ShapeKind.Sphere).Swapped ? 1 : 0;
        Assert.Equal(0L, ThreadAllocations.During([MethodImpl(MethodImplOptions.AggressiveOptimization)] () =>
        {
            for (var i = 0; i < calls; i++)
                foreach (var a in kinds)
                    foreach (var b in kinds)
                        resolved += ShapeRoutes.Pair(a, b).Swapped ? 1 : 0;
        }));
        Assert.True(resolved > 0);

        ShapeKind[] solids = [ShapeKind.Sphere, ShapeKind.Box, ShapeKind.Plane, ShapeKind.Cylinder];
        var contacts = new List<ContactPoint>(64);
        foreach (var a in solids)
            foreach (var b in solids)
            {
                if ((a, b) is (ShapeKind.Box, ShapeKind.Plane) or (ShapeKind.Plane, ShapeKind.Box)) continue;
                var first = Separated(a, b == ShapeKind.Plane ? 2f : 0f, 0);
                var second = Separated(b, 2f, 1);
                WorkshopCollisionKernels.GenerateManifold(first, second, .005f, contacts);
                var allocated = ThreadAllocations.During([MethodImpl(MethodImplOptions.AggressiveOptimization)] () =>
                {
                    for (var i = 0; i < calls; i++) { contacts.Clear(); WorkshopCollisionKernels.GenerateManifold(first, second, .005f, contacts); }
                });
                Assert.True(allocated == 0, $"({a}, {b}) allocated per call");
                Assert.Empty(contacts);
            }

        Assert.True(ThreadAllocations.During([MethodImpl(MethodImplOptions.AggressiveOptimization)] () => GC.KeepAlive(new List<ContactPoint>(8))) > 0,
            "control: the counter missed an allocation");
    }

    /// <summary>A 0.1 m collider at height <paramref name="y"/>; a plane lies at y = 0 facing +Y and is static.</summary>
    private static SimCollider Separated(ShapeKind shape, float y, int index)
    {
        var plane = shape == ShapeKind.Plane;
        var body = new SimBody
        {
            Py = plane ? 0f : y, Qw = 1, Motion = plane ? RigidMotionKind.Static : RigidMotionKind.Dynamic,
            Mass = 1, InvMass = 1, Principal = Quaternion.Identity, InvI = Vector3.One, Q0 = Quaternion.Identity
        };
        var collider = new SimCollider
        {
            Index = index, Body = body, Shape = shape, Radius = shape is ShapeKind.Sphere or ShapeKind.Cylinder ? Size : 0f,
            Hx = shape == ShapeKind.Box ? Size : 0f, Hy = shape is ShapeKind.Box or ShapeKind.Cylinder ? Size : 0f,
            Hz = shape == ShapeKind.Box ? Size : 0f, Rq = Quaternion.Identity
        };
        WorkshopCollisionKernels.RefreshCollider(collider);
        return collider;
    }

    /// <summary>F5 (architecture guard: route coverage, owner decision 24h). It covers:
    /// <list type="bullet">
    /// <item>ShapeRoutes.Row and ShapeRoutes.Pair: one row per simulation kind naming its key and physics kind, a cell for every
    /// ordered pair with one contact function for both orders, and the argument-order contract;</item>
    /// <item>ShapeGeometry.Row: one row per physics kind naming its key;</item>
    /// <item>one hollow set: a declaration kind is hollow (ColliderDescriptor.Hollow) exactly when it admits into a physics kind whose
    /// geometry row has a hollow profile (the simulation rows, the hollow query's collectors and placement derive theirs in code);</item>
    /// <item>HollowContactQuery.Collect: a partner of every physics kind resolves;</item>
    /// <item>refusal of the first undefined value and of 255 by ShapeRoutes.Row, ShapeRoutes.Pair (either side), ShapeGeometry.Row
    /// and ShapeGeometry.Profile, ColliderDeclaration.ValidateDimensions (the physics declaration row), HollowContactQuery.Collect
    /// (through Measure), ExtractedCollider.Admit and ColliderDescriptor.Hollow (the declared row).</item>
    /// </list>
    /// The declaration-layer rows are checked against their keys when their tables are built (ColliderShapeRows.Keyed), which the
    /// first admission or validation here runs; placement's refusals are PlacementPoseTests'.</summary>
    [Fact]
    public void EveryShapeRouteTableHasOneRowPerKind()
    {
        foreach (var kind in Enum.GetValues<ShapeKind>())
        {
            var row = ShapeRoutes.Row(kind);
            Assert.Equal(kind, row.Kind);
            Assert.Equal((uint)kind, (uint)row.PhysicsKind);
            foreach (var other in Enum.GetValues<ShapeKind>())
            {
                var cell = ShapeRoutes.Pair(kind, other);
                var reverse = ShapeRoutes.Pair(other, kind);
                Assert.NotNull(cell.Collide);
                Assert.Same(cell.Collide, reverse.Collide);
                // The argument order is the function's contract: a solid pair of one kind keeps declaration order and two different
                // kinds take opposite orders; the hollow route takes its hollow collider second (the first collider when both are).
                if (row.Hollow || ShapeRoutes.Row(other).Hollow) Assert.Equal(row.Hollow, cell.Swapped);
                else Assert.Equal(kind != other && !reverse.Swapped, cell.Swapped);
            }
        }
        foreach (var kind in Enum.GetValues<ColliderShapeKind>()) Assert.Equal(kind, ShapeGeometry.Row(kind).Kind);
        foreach (var kind in Enum.GetValues<DeclaredKind>())
            Assert.Equal(DeclaredLanes(kind).Physics is { } physics && ShapeGeometry.Row(physics).Profile is not null,
                DeclaredDescriptor.Hollow(kind));

        var tube = new HollowSolid(ColliderShapeKind.Tube, Vector3.Zero, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, .3f, .2f, .1f, 0f);
        var found = new HollowContact[HollowContactQuery.Capacity];
        foreach (var kind in Enum.GetValues<ColliderShapeKind>())
            Assert.Equal(0, HollowContactQuery.Measure(Far(kind), tube, .005f, found));

        foreach (var value in new[] { FirstUndefinedPhysics, Undefined })
        {
            Refused("Unsupported shape.", null, () => ShapeRoutes.Row((ShapeKind)value));
            Refused("Unsupported shape.", null, () => ShapeRoutes.Pair(ShapeKind.Sphere, (ShapeKind)value));
            Refused("Unsupported shape.", null, () => ShapeRoutes.Pair((ShapeKind)value, ShapeKind.Sphere));
            Refused("Unsupported shape.", null, () => ShapeGeometry.Row((ColliderShapeKind)value));
            Refused("Unsupported shape.", null, () => ShapeGeometry.Profile((ColliderShapeKind)value));
            Refused("Unsupported shape.", null, () => ColliderDeclaration.ValidateDimensions((ColliderShapeKind)value, .1f, default));
            Refused("Unsupported hollow partner.", "partner", () => HollowContactQuery.Measure(Far((ColliderShapeKind)value), tube, .005f, found));
        }
        foreach (var value in new[] { FirstUndefinedDeclared, Undefined })
        {
            Refused("Unsupported baked collider shape.", null, () => ExtractedCollider.Admit(Descriptor((DeclaredKind)value)));
            Refused("Unsupported baked collider shape.", null, () => DeclaredDescriptor.Hollow((DeclaredKind)value));
        }
    }

    /// <summary>A partner of <paramref name="kind"/> 5 m from the origin (a plane 5 m below, facing up), with F2's lanes.</summary>
    private static HollowPartner Far(ColliderShapeKind kind) =>
        new(kind, new(0f, kind == ColliderShapeKind.Plane ? -5f : 5f, 0f), Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ,
            Kinds.TryGetValue(kind, out var lanes) ? lanes.Radius : 0f, lanes?.Lanes.X ?? 0f, lanes?.Lanes.Y ?? 0f, lanes?.Lanes.Z ?? 0f);

    /// <summary>The call is refused with an ArgumentException whose message starts with <paramref name="message"/> and which names
    /// <paramref name="parameter"/> (or no parameter, when null).</summary>
    private static void Refused(string message, string? parameter, Action call)
    {
        var refusal = Assert.Throws<ArgumentException>(call);
        Assert.StartsWith(message, refusal.Message);
        Assert.Equal(parameter, refusal.ParamName);
    }

    private static void Refused<T>(string message, string? parameter, Func<T> call) => Refused(message, parameter, () => { call(); });
}
