using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>A solid cylinder that stands with its end on a box: where it is held, and that it stands, tips and rocks as a real one.
/// The box's upper face lies at height zero, and every expected place is worked out from the shapes.</summary>
public sealed class CylinderEndOnBoxTests
{
    private const float Radius = .3f, HalfWidth = .1f;
    /// <summary>How near a contact is offered at rest (Physics Core §5.2): 4 mm.</summary>
    private const float Reach = .004f;
    private static readonly LawMaterial Dead = new(0f, .1f, .5f, 0f);
    private static readonly Vector3 BoxHalf = new(2f, .5f, 2f);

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

    /// <summary>A lean of the upright cylinder toward a direction on the box, after a turn about its own axis (degrees).</summary>
    private static Quaternion Lean(float degrees, float toward, float turned)
    {
        var (sin, cos) = MathF.SinCos(toward * MathF.PI / 180);
        return Quaternion.CreateFromAxisAngle(new(sin, 0, -cos), degrees * MathF.PI / 180) *
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, turned * MathF.PI / 180);
    }

    /// <summary>How far the lowest point of a cylinder lies below its middle: h |a_y| + r √(1 − a_y²).</summary>
    private static float Lowest(Quaternion turn, float radius, float halfWidth)
    {
        var up = MathF.Abs(Vector3.Transform(Vector3.UnitY, turn).Y);
        return halfWidth * up + radius * MathF.Sqrt(MathF.Max(0f, 1f - up * up));
    }

    private static List<ContactPoint> Contacts(Quaternion turn, float gap)
    {
        var contacts = new List<ContactPoint>();
        WorkshopCollisionKernels.GenerateManifold(Collider(0, ColliderShapeKind.Box, new(0, -BoxHalf.Y, 0), Quaternion.Identity, 0f, BoxHalf),
            Collider(1, ColliderShapeKind.Cylinder, new(0, Lowest(turn, Radius, HalfWidth) + gap, 0), turn, Radius, new(0f, HalfWidth, 0f)),
            Reach, contacts);
        return contacts;
    }

    public static MatrixTheoryData<float, float> Leans { get; } = new([.7f, 1f, 1.6f], [0f, 17f]);

    // Defect: a cylinder that leans on its rim gets the lowest place of the rim twice, or a second one right beside it (0 to 12 cm away on
    // this rim of 30 cm), which costs the solver a point that holds nothing. Correct: at each of these leans only the lowest place, 1 mm
    // up, is in reach: a quarter of the rim on, 42 cm away, the rim is at least 3.7 mm higher, and so more than 4 mm up. The bound of half
    // a radius, 15 cm, lies between the two distances.
    [Theory]
    [MemberData(nameof(Leans))]
    public void ALeaningCylinderIsHeldAtEachPlaceOnce(float degrees, float turned)
    {
        for (var toward = 0f; toward < 360f; toward += 11.25f)
        {
            var contacts = Contacts(Lean(degrees, toward, turned), .001f);
            Assert.NotEmpty(contacts);
            Assert.InRange(contacts.Min(contact => contact.Gap), .0009f, .0011f);
            Assert.All(contacts, contact => Assert.InRange(contact.Gap, 0f, Reach));
            for (var i = 0; i < contacts.Count; i++)
                for (var j = 0; j < i; j++)
                    Assert.True(Vector3.Distance(contacts[i].Point, contacts[j].Point) > Radius / 2,
                        $"toward {toward}: held at {contacts[j].Point} and {contacts[i].Point}");
        }
    }

    // Defect: the points crowd on one side, so that a cylinder that stands flat rocks, creeps or falls over. Correct: they stand on the rim,
    // a quarter of it apart, so that no gap between neighbours is over 90 degrees; one point missing leaves 180, and 110 lies well under
    // half way. The cylinder stays where it was put, within the 0.5 mm of resting depth (Physics Core §7).
    [Theory]
    [InlineData(0f)]
    [InlineData(17f)]
    [InlineData(45f)]
    public void AFlatCylinderStandsOnPointsAllRoundItsRim(float turned)
    {
        var turn = Lean(0f, 0f, turned);
        var contacts = Contacts(turn, .001f);
        Assert.All(contacts, contact => Assert.InRange(new Vector2(contact.Point.X, contact.Point.Z).Length(), Radius - .001f, Radius + .001f));
        var angles = contacts.Select(contact => MathF.Atan2(contact.Point.Z, contact.Point.X) * 180 / MathF.PI).Order().ToArray();
        Assert.NotEmpty(angles);
        for (var i = 0; i < angles.Length; i++)
            Assert.InRange(i + 1 < angles.Length ? angles[i + 1] - angles[i] : angles[0] + 360f - angles[i], 0f, 110f);

        var scene = new LawScene(bench: false);
        scene.StaticBox(new(0, -BoxHalf.Y, 0), BoxHalf, material: Dead);
        var start = new Vector3(0, HalfWidth, 0);
        var body = scene.Cylinder(start, Radius, HalfWidth, 1f, Dead, turn);
        var world = scene.Admit();
        var farthest = 0f;
        var end = world.Step(3 * world.TicksPerSecond, (_, state) =>
            farthest = MathF.Max(farthest, Vector3.Distance(state[body].Position, start)))[body];
        Assert.InRange(farthest, 0f, .0005f);
        Assert.InRange(end.Tilt, 0f, .1f);
        Assert.InRange(end.Speed + end.Spin * Radius, 0f, .001f);
    }

    public static MatrixTheoryData<bool, float> Overhangs { get; } = new([false, true], [0f, 17f, 45f]);

    // Defect: the part of the end that hangs over is held as if the box went on there, or the part on the box is not held where the rim
    // crosses the edge, so the cylinder tips too late or too early. A body stands while its middle is over the ground that bears it: with
    // the middle 1 cm inside the edge (or the corner, on its diagonal) it stands, and 1 cm outside it, the only difference, it falls. The
    // nearest wrong place to tip is where a missing crossing leaves the bearing line, half a radius or more (15 cm) away.
    [Theory]
    [MemberData(nameof(Overhangs))]
    public void AnEndThatHangsOverTipsWhereItsMiddlePassesTheEdge(bool corner, float turned)
    {
        LawBody Stand(float outside)
        {
            var scene = new LawScene(bench: false);
            scene.StaticBox(new(0, -BoxHalf.Y, 0), BoxHalf, material: Dead);
            var body = scene.Cylinder(new(BoxHalf.X + outside, HalfWidth, corner ? BoxHalf.Z + outside : 0f), Radius, HalfWidth, 1f, Dead,
                Lean(0f, 0f, turned));
            var world = scene.Admit();
            return world.Step(3 * world.TicksPerSecond)[body];
        }
        var inside = Stand(-.01f);
        Assert.InRange(inside.Tilt, 0f, 1f);
        Assert.InRange(inside.Position.Y, HalfWidth - .0015f, HalfWidth + .0015f);
        Assert.InRange(inside.Speed, 0f, .01f);
        Assert.True(Stand(.01f).Position.Y < -Radius, "it stands with its middle past the edge");
    }

    public static MatrixTheoryData<float, float, float> Rockings { get; } = new([.1f, .3f], [0f, 30f, 45f], [0f, 17f]);

    // Defect: when the lowest place jumps to the other side of the rim as the cylinder rocks through upright, the new point is taken for a
    // deep one and throws the cylinder up: pushed out at 0.15 m/s it rises 1.25 mm in one tick, 12.3 mJ per kilogram, and swings out farther
    // than before. Correct: no tick adds more than a lift through the slop band of 0.2 mm (Physics Core §5.5), 1.96 mJ, and every swing is
    // lower than the last, since a dead landing keeps less than all of the energy (83 % of it for the thin cylinder). A tenth of a degree
    // cannot be seen; 12.3 mJ raises a swing of the thin one by more than half a degree. The slow lift out of the depth of a landing is not
    // part of the rocking. That it passes upright is checked, since a cylinder that only settles would prove nothing.
    [Theory]
    [MemberData(nameof(Rockings))]
    public void ACylinderThatRocksThroughUprightGainsNoEnergy(float radius, float toward, float turned)
    {
        const float height = .4f;
        var turn = Lean(4f, toward, turned);
        var scene = new LawScene(bench: false);
        scene.StaticBox(new(0, -BoxHalf.Y, 0), BoxHalf, material: Dead);
        var body = scene.Cylinder(new(0, Lowest(turn, radius, height) + .0005f, 0), radius, height, 1f, Dead, turn);
        var world = scene.Admit();
        double across = radius * radius / 4 + height * height / 3, axial = radius * radius / 2;
        var first = Vector3.Transform(Vector3.UnitY, turn);
        double last = double.MaxValue, gain = 0;
        List<float> swings = [0f];
        var side = true;
        var end = world.Step(4 * world.TicksPerSecond, (_, state) =>
        {
            var at = state[body];
            var axis = Vector3.Transform(Vector3.UnitY, at.Rotation);
            if (axis.X * first.X + axis.Z * first.Z > 0f != side) { side = !side; swings.Add(0f); }
            swings[^1] = MathF.Max(swings[^1], at.Tilt);
            double along = Vector3.Dot(at.Angular, axis);
            var energy = -LawScene.Gravity * at.Position.Y +
                .5 * (at.Speed * at.Speed + across * (at.Spin * at.Spin - along * along) + axial * along * along);
            gain = Math.Max(gain, energy - last);
            last = energy;
        })[body];
        Assert.True(swings.Count > 1, "precondition: it rocks through upright");
        Assert.InRange(gain, 0, -LawScene.Gravity * 2e-4);
        for (var swing = 1; swing < swings.Count; swing++) Assert.InRange(swings[swing], 0f, swings[swing - 1] + .1f);
        Assert.InRange(end.Tilt, 0f, 1f);
    }
}
