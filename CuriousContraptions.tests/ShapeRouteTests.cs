using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using DeclaredDescriptor = CuriousContraptions.Abstractions.ColliderDescriptor;
using DeclaredKind = CuriousContraptions.Abstractions.ColliderShapeKind;
using MaterialProperties = CuriousContraptions.Abstractions.MaterialProperties;

namespace CuriousContraptions.Tests;

/// <summary>
/// S6f shape-pair tables (owner decision 24h: S6 closes when every per-capability enum chain is a table with a test that every enum
/// value has a route). Contract: _bmad-output/implementation-artifacts/spec-s6f-shape-pair-tables.md, rows F1 to F5.
/// <para>F1 proves every solid contact cell through a real Run in both declaration orders; F2 and F3 enumerate the physics and
/// declaration shape enums through their public queries; F4 (architecture guard: allocation-free dispatch) and F5 (architecture guard:
/// route coverage) are the named guards.</para>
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
    /// (PhysicalTolerance.ContactSeparationMetres): a wrong row misses by at least one lane (50 mm in this data). Boundary: Plane's
    /// refusals.</summary>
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
            Assert.StartsWith("Support requires a finite collider.",
                Assert.Throws<ArgumentException>(() => MaterialSupport.Point(plane, Vector3.UnitY)).Message);
            Assert.StartsWith("A rigid union requires finite collider surfaces.",
                Assert.Throws<ArgumentException>(() => HollowContactQuery.SurfaceDistance(plane, probe, out _, out _)).Message);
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

    /// <summary>An undefined value of either shape enum.</summary>
    private const byte Undefined = byte.MaxValue;

    public static TheoryData<DeclaredKind> DeclaredKinds()
    {
        var data = new TheoryData<DeclaredKind>();
        foreach (var kind in Enum.GetValues<DeclaredKind>()) data.Add(kind);
        data.Add((DeclaredKind)Undefined);
        return data;
    }

    /// <summary>F3: every declaration kind admits into the physics kind of the same name with the declared lanes, or is refused as an
    /// unsupported baked shape. Boundary: an undefined declaration value is refused at admission, and an undefined physics shape at
    /// dimension validation. Control: the cylinder of the same size is admitted.</summary>
    [Theory]
    [MemberData(nameof(DeclaredKinds))]
    public void EveryDeclaredShapeAdmitsItsLanesOrIsRefused(DeclaredKind kind)
    {
        if (kind == (DeclaredKind)Undefined)
        {
            Assert.StartsWith("Unsupported baked collider shape.", Assert.Throws<ArgumentException>(() => ExtractedCollider.Admit(
                new DeclaredDescriptor(kind, new(.1f), Vector3.Zero, Quaternion.Identity, default, 0f))).Message);
            Assert.StartsWith("Unsupported shape.", Assert.Throws<ArgumentException>(() =>
                ColliderDeclaration.ValidateDimensions((ColliderShapeKind)Undefined, .1f, default)).Message);
            ColliderDeclaration.ValidateDimensions(ColliderShapeKind.Sphere, .1f, default);
            return;
        }
        (Vector3 Extents, float Radius, ColliderShapeKind? Physics, float LaneRadius, MetreVector Lanes) row = kind switch
        {
            DeclaredKind.Sphere => (new(.2f), 0f, ColliderShapeKind.Sphere, .2f, default),
            DeclaredKind.Box => (new(.1f, .2f, .3f), 0f, ColliderShapeKind.Box, 0f, new(.1f, .2f, .3f)),
            DeclaredKind.Cylinder => (new(.25f, .15f, .25f), 0f, ColliderShapeKind.Cylinder, .25f, new(0f, .15f, 0f)),
            DeclaredKind.Tube => (new(.2f, .1f, 0f), .3f, ColliderShapeKind.Tube, .3f, new(.2f, .1f, 0f)),
            DeclaredKind.Torus => (new(.05f, .1f, ColliderDeclaration.FullSweep), .3f, ColliderShapeKind.Torus, .3f,
                new(.05f, .1f, ColliderDeclaration.FullSweep)),
            DeclaredKind.Frustum => (new(.05f, .1f, .2f), .3f, ColliderShapeKind.Frustum, .3f, new(.05f, .1f, .2f)),
            DeclaredKind.Plane or DeclaredKind.Capsule or DeclaredKind.Mesh => (new(.25f, .15f, .25f), 0f, null, 0f, default),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), $"{kind} has no expectation in the test data")
        };
        var descriptor = new DeclaredDescriptor(kind, row.Extents, Vector3.Zero, Quaternion.Identity, new MaterialProperties(0f, .3f, 0f, .1f),
            row.Radius);
        if (row.Physics is not { } physics)
        {
            Assert.StartsWith("Unsupported baked collider shape.",
                Assert.Throws<ArgumentException>(() => ExtractedCollider.Admit(descriptor)).Message);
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
    /// list (unchanged by S6f, 120 B per call on fd8bd173, run log E4; deferred-work). Control: a list allocation is counted.</summary>
    [Fact]
    public void TheShapePairDispatchAllocatesNothing()
    {
        const int calls = 1000;
        var kinds = Enum.GetValues<ShapeKind>();
        // One warm-up lookup runs the tables' one-time static construction outside the measured window.
        var resolved = ShapeRoutes.Pair(ShapeKind.Sphere, ShapeKind.Sphere).Swapped ? 1 : 0;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < calls; i++)
            foreach (var a in kinds)
                foreach (var b in kinds)
                    resolved += ShapeRoutes.Pair(a, b).Swapped ? 1 : 0;
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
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
                before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < calls; i++) { contacts.Clear(); WorkshopCollisionKernels.GenerateManifold(first, second, .005f, contacts); }
                Assert.True(GC.GetAllocatedBytesForCurrentThread() - before == 0, $"({a}, {b}) allocated per call");
                Assert.Empty(contacts);
            }

        before = GC.GetAllocatedBytesForCurrentThread();
        GC.KeepAlive(new List<ContactPoint>(8));
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before > 0, "control: the counter missed an allocation");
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

    /// <summary>F5 (architecture guard: route coverage, owner decision 24h): every shape table has one row per enum value naming its
    /// own key, the pair table has a cell for every ordered pair with one contact function for both orders, the hollow contact query
    /// resolves a partner of every kind, and each accessor refuses an undefined value.</summary>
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
        foreach (var kind in Enum.GetValues<ColliderShapeKind>())
        {
            Assert.Equal(kind, ShapeGeometry.Row(kind).Kind);
            Assert.Equal(kind, ColliderShapeRows.Physics(kind).Kind);
        }
        foreach (var kind in Enum.GetValues<DeclaredKind>()) Assert.Equal(kind, ColliderShapeRows.Declared(kind).Kind);

        var tube = new HollowSolid(ColliderShapeKind.Tube, Vector3.Zero, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, .3f, .2f, .1f, 0f);
        Span<HollowContact> found = stackalloc HollowContact[HollowContactQuery.Capacity];
        foreach (var kind in Enum.GetValues<ColliderShapeKind>())
        {
            var far = new HollowPartner(kind, new(0f, kind == ColliderShapeKind.Plane ? -5f : 5f, 0f), Vector3.UnitX, Vector3.UnitY,
                Vector3.UnitZ, Kinds.TryGetValue(kind, out var lanes) ? lanes.Radius : 0f, lanes?.Lanes.X ?? 0f, lanes?.Lanes.Y ?? 0f,
                lanes?.Lanes.Z ?? 0f);
            Assert.Equal(0, HollowContactQuery.Measure(far, tube, .005f, found));
        }

        Assert.Throws<ArgumentException>(() => ShapeRoutes.Row((ShapeKind)Undefined));
        Assert.Throws<ArgumentException>(() => ShapeRoutes.Pair(ShapeKind.Sphere, (ShapeKind)Undefined));
        Assert.Throws<ArgumentException>(() => ShapeGeometry.Row((ColliderShapeKind)Undefined));
        Assert.Throws<ArgumentException>(() => ColliderShapeRows.Physics((ColliderShapeKind)Undefined));
        Assert.Throws<ArgumentException>(() => ColliderShapeRows.Declared((DeclaredKind)Undefined));
    }
}
