using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>A ring and a solid cylinder at the edge of a box: the edges far from them are left out of the contact search (Hollow SDF
/// Geometry §3, Far edges), and no contact may go with them. Every distance is worked out from the shapes: the farthest point of the ring
/// is <c>.45 m</c> from its middle in every direction of its plane, the cylinder's rim <c>√(.3² + .1²) m</c>.</summary>
public sealed class BoxEdgeContactTests
{
    public enum Shape { Ring, Cylinder }
    public enum Turning { Not, AboutTheEdge, AboutTheWayIn }

    private const float Centreline = .4f, Tube = .05f, Radius = .3f, HalfWidth = .1f;
    /// <summary>How far a contact may be from touching while it bears: the envelope's temporary penetration (Physics Core §7), 5 mm.</summary>
    private const float Touch = .005f;
    /// <summary>The way out of the box at its upper edge, halfway between the two faces that meet there.</summary>
    private static readonly Vector3 Outward = Vector3.Normalize(new(1, 1, 0));
    private static readonly LawMaterial Dead = new(0f, .1f, .5f, 0f);
    private static readonly Shape[] Shapes = [Shape.Ring, Shape.Cylinder];

    private static SimCollider Collider(int index, ColliderShapeKind kind, Vector3 at, Quaternion turn, float radius, Vector3 half)
    {
        var body = new SimBody
        {
            BodySlot = index, Id = (ulong)index + 1, Motion = index == 0 ? RigidMotionKind.Static : RigidMotionKind.Dynamic,
            Px = at.X, Py = at.Y, Pz = at.Z, Qx = turn.X, Qy = turn.Y, Qz = turn.Z, Qw = turn.W,
            Mass = 1, InvMass = 1, Principal = Quaternion.Identity, Q0 = turn, InvI = Vector3.One
        };
        var collider = new SimCollider
        {
            Index = index, Body = body, BodySlot = index, Shape = kind, Radius = radius, Hx = half.X, Hy = half.Y, Hz = half.Z,
            Rq = Quaternion.Identity
        };
        WorkshopCollisionKernels.RefreshCollider(collider);
        return collider;
    }

    /// <summary>Shape, thin bar or board, margin, shift from the middle of the world, and place along the edge (m).</summary>
    public static MatrixTheoryData<Shape, bool, float, float, float> Edges { get; } =
        new(Shapes, [false, true], [.004f, .054f, .27f], [0f, 40f], [0f, 3f]);

    // Defect: an edge that can still give a contact is taken for a far one, so a fast part meets the edge without a contact and passes into
    // the box. The shape's farthest point is turned straight at the edge, where the ball around the shape leaves nothing to spare: with the
    // gap 1 mm inside the margin there is a contact at that gap, and 1 mm outside it there is none. The margins are those at rest, at
    // 24 m/s and at the 128 m/s of two parts that meet at full speed (4 mm + v ÷ 480); the boxes are a board as large as the bench and a
    // thin bar; 40 m is near the end of the world, where a coordinate is rounded to 4 µm, which the 0.1 mm of tolerance covers.
    [Theory]
    [MemberData(nameof(Edges))]
    public void TheEdgeIsMetRightUpToTheMargin(Shape shape, bool bar, float margin, float shift, float along)
    {
        var half = bar ? new Vector3(.02f, .02f, 6f) : new Vector3(8.4f, .03f, 4.9f);
        var middle = new Vector3(shift, 0, -shift);
        var box = Collider(0, ColliderShapeKind.Box, middle, Quaternion.Identity, 0f, half);
        var ring = shape == Shape.Ring;
        // The ring stands across the edge; the cylinder is tipped until its rim is the point nearest the edge.
        var turn = ring ? Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2)
            : Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 1.25f * MathF.PI - MathF.Atan2(HalfWidth, Radius));
        var reach = ring ? Centreline + Tube : MathF.Sqrt(Radius * Radius + HalfWidth * HalfWidth);
        List<ContactPoint> Contacts(float gap)
        {
            var at = middle + new Vector3(half.X, half.Y, along) + Outward * (reach + gap);
            var contacts = new List<ContactPoint>();
            WorkshopCollisionKernels.GenerateManifold(box, ring
                ? Collider(1, ColliderShapeKind.Torus, at, turn, Centreline, new(0f, Tube, ColliderDeclaration.FullSweep))
                : Collider(1, ColliderShapeKind.Cylinder, at, turn, Radius, new(0f, HalfWidth, 0f)), margin, contacts);
            return contacts;
        }
        var inside = Contacts(margin - .001f);
        Assert.NotEmpty(inside);
        Assert.InRange(inside.Min(contact => contact.Gap), margin - .0011f, margin - .0009f);
        Assert.Empty(Contacts(margin + .001f));
    }

    private static GpuBodyId Add(LawScene scene, Shape shape, Vector3 at, Quaternion turn, Vector3 velocity, Vector3 spin, float gravity)
    {
        const float across = Centreline * Centreline / 2 + .625f * Tube * Tube, axial = Centreline * Centreline + .75f * Tube * Tube;
        return shape == Shape.Ring
            ? scene.DynamicHollow(ColliderShapeKind.Torus, at, turn, Centreline, new(0f, Tube, ColliderDeclaration.FullSweep), Dead, 1f,
                new(across, axial, across), velocity, gravity, spin)
            : scene.Cylinder(at, Radius, HalfWidth, 1f, Dead, turn, velocity, spin, gravity);
    }

    public static MatrixTheoryData<Shape, float, Turning> Throws { get; } = new(Shapes, [.2f, 30f], Enum.GetValues<Turning>());

    // Defect: a part that comes fast or turning gets no contact with the edge, and goes into the board or through it. The nearest point of
    // the ring (in whose plane the way in lies) and of the cylinder (whose axis is square to it) stays at the same distance from its middle
    // however it turns here, so the middle comes that near to the edge and no nearer, and stays on its side. Control: the same throw a
    // little to the side goes past the edge as if nothing were there.
    [Theory]
    [MemberData(nameof(Throws))]
    public void AThrowAtAnEdgeStopsWhereItTouches(Shape shape, float speed, Turning turning)
    {
        var reach = shape == Shape.Ring ? Centreline + Tube : Radius;
        var spin = turning switch { Turning.AboutTheEdge => Vector3.UnitZ * 10f, Turning.AboutTheWayIn => Outward * 10f, _ => Vector3.Zero };
        var half = new Vector3(4f, .03f, 2f);
        var edge = new Vector3(half.X, half.Y, 0);
        var from = edge + Outward * (reach + speed / 30f + .02f);
        LawBody Throw(Vector3 at, Action<Vector3> see)
        {
            var scene = new LawScene(bench: false);
            scene.StaticBox(Vector3.Zero, half, material: Dead);
            var body = Add(scene, shape, at, Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2), -Outward * speed, spin, 0f);
            var world = scene.Admit();
            return world.Step(world.TicksPerSecond / 2, (_, state) => see(state[body].Position))[body];
        }
        var nearest = float.MaxValue;
        var end = Throw(from, at => nearest = MathF.Min(nearest, new Vector2(at.X - edge.X, at.Y - edge.Y).Length()));
        Assert.InRange(nearest, reach - Touch, reach + Touch);
        Assert.True(Vector3.Dot(end.Position - edge, Outward) > 0f, $"it went through the edge to {end.Position}");

        var beside = from + Vector3.Normalize(new(1, -1, 0)) * (reach + .1f);
        Assert.InRange(Vector3.Distance(Throw(beside, _ => { }).Position, beside - Outward * speed * .5f), 0f, Touch);
    }

    public static MatrixTheoryData<Shape, float, float> Landings { get; } = new(Shapes, [.5f, 20f], [0f, 5f]);

    // Defect: a part that hangs over the edge, with its middle on the board, tips off it, sinks in or keeps moving, because the line where
    // it crosses the edge bears nothing. It lies flat at its own half height and stands still.
    [Theory]
    [MemberData(nameof(Landings))]
    public void APartThatHangsOverTheEdgeRestsOnTheBoard(Shape shape, float speed, float spin)
    {
        var scene = new LawScene(bench: false);
        scene.StaticBox(Vector3.Zero, new(4f, .03f, 2f), material: Dead);
        var height = .03f + (shape == Shape.Ring ? Tube : HalfWidth);
        var body = Add(scene, shape, new(3.85f, height + .3f, 0), Quaternion.Identity, Vector3.UnitY * -speed, Vector3.UnitY * spin, LawScene.Gravity);
        var world = scene.Admit();
        var end = world.Step(3 * world.TicksPerSecond)[body];
        Assert.InRange(end.Position.Y, height - .0015f, height + .0015f);
        Assert.InRange(end.Speed, 0f, .01f);
    }

    // Defect: a ring around a thin pole gets no contact with the pole's long edges, which are far longer than the ring is wide, and flies
    // off through it. The edge that it meets comes as far from the ring's middle as the inside of the ring is, and no farther.
    [Theory]
    [InlineData(2f, 0f)]
    [InlineData(2f, 5f)]
    [InlineData(30f, 0f)]
    [InlineData(30f, 5f)]
    public void ARingAroundAPoleIsHeldByIt(float speed, float spin)
    {
        const float half = .05f;
        var scene = new LawScene(bench: false);
        scene.StaticBox(Vector3.Zero, new(half, 6f, half), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 4), Dead);
        var ring = Add(scene, Shape.Ring, new(0, 2f, 0), Quaternion.Identity, Vector3.UnitX * speed, Vector3.UnitY * spin, 0f);
        var corner = half * MathF.Sqrt(2f);
        Vector2[] corners = [new(corner, 0), new(-corner, 0), new(0, corner), new(0, -corner)];
        var world = scene.Admit();
        var farthest = 0f;
        world.Step(world.TicksPerSecond, (_, state) =>
        {
            var at = new Vector2(state[ring].Position.X, state[ring].Position.Z);
            farthest = MathF.Max(farthest, corners.Max(edge => Vector2.Distance(at, edge)));
        });
        Assert.InRange(farthest, Centreline - Tube - Touch, Centreline - Tube + Touch);
    }
}
