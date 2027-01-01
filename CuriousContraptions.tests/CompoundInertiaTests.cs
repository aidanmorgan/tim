using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>A moving body built from many overlapping solids turns as the thing drawn: its compiled mass frame is that of the union of its own
/// solids at one density, found here by sampling space. A part's rod is drawn between two bodies and carries no mass of its own.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class CompoundInertiaTests(NativeSceneFixture godot, ITestOutputHelper output)
{
    public static readonly string[] Parts =
        ["boxing_glove", "flipper", "mouse_motor", "pool_cue", "eccentric_cam", "twin_cam", "pausing_cam", "docking_lift", "rack_pinion", "brake",
            "cage", "hanging_bucket", "hook", "mixer"];
    public static TheoryData<string> Names => [.. Parts];

    // The tolerances are 2 mm on the centre and 3% of the largest moment. The defect they exclude is a mass frame left behind when a shape
    // changes: a glove taken as one 0.28 m ball is 85 mm and a third out, and a bat with an even board's centre 100 mm.
    [Theory]
    [MemberData(nameof(Names))]
    public void ItTurnsAsTheThingDrawn(string part)
    {
        _ = godot;
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new WorkshopConstruction(new ConstructionRevision(1),
            WorkshopCadenceSettings.Default(), new WorkshopInstances(Machine.Part(part, 1, Vector3.Zero))), new(1, 2));
        var moving = scene.Bodies.ToArray().Where(row => row.Motion == RigidMotionKind.Dynamic).ToArray();
        Assert.NotEmpty(moving);
        foreach (var body in moving) TurnsAsDrawn(part, scene, body);
    }

    private void TurnsAsDrawn(string part, IPhysicsSceneDeclaration scene, RigidBodyDeclaration body)
    {
        var solids = scene.Colliders.ToArray().Where(row => row.Body == body.Id && row.Extrusion is null).ToArray();
        // At 5 mm there are twelve steps to a cue's radius, which count its round section 1.4% short and move the middle of the 1.6 m stick 4 mm.
        var (centre, tensor) = Sampled(solids, body.Mass.Value, part == "pool_cue" ? .0025f : .005f);
        var declared = body.MassProperties;
        var at = new Vector3(declared.LocalCentreOfMass.X, declared.LocalCentreOfMass.Y, declared.LocalCentreOfMass.Z);
        var frame = Turn(declared.PrincipalFrame);
        Vector3 Turned(Vector3 axis)
        {
            var v = Vector3.Transform(axis, Quaternion.Conjugate(frame));
            return Vector3.Transform(v * new Vector3(declared.X.Moment, declared.Y.Moment, declared.Z.Moment), frame);
        }
        output.WriteLine($"{part}: solids' centre {centre}, declared {at}; solids' moments {tensor[0].X:F5} {tensor[1].Y:F5} {tensor[2].Z:F5}, declared {Turned(Vector3.UnitX).X:F5} {Turned(Vector3.UnitY).Y:F5} {Turned(Vector3.UnitZ).Z:F5}");
        Assert.InRange(Vector3.Distance(centre, at), 0f, .002f);
        var largest = MathF.Max(tensor[0].X, MathF.Max(tensor[1].Y, tensor[2].Z));
        foreach (var (axis, row) in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ }.Zip(tensor))
            Assert.InRange(Vector3.Distance(Turned(axis), row), 0f, .03f * largest);
    }

    private static Quaternion Turn(CanonicalRotation q) => new(q.X, q.Y, q.Z, q.W);

    private static (Vector3 Centre, Vector3[] Tensor) Sampled(ColliderDeclaration[] solids, float mass, float widest)
    {
        var placed = solids.Select(row => (Row: row, At: new Vector3(row.Pose.Translation.X, row.Pose.Translation.Y, row.Pose.Translation.Z), Back: Quaternion.Conjugate(Turn(row.Pose.Rotation)))).ToArray();
        // Between two steps of the grid, so that no face lies on a row of samples; each solid samples only its own surroundings.
        // The step is at most an eighth of the thinnest bar.
        var points = new HashSet<Vector3>();
        var step = MathF.Min(widest, solids.Select(Reach).Min(reach => MathF.Min(reach.X, MathF.Min(reach.Y, reach.Z))) / 4f);
        foreach (var solid in placed)
        {
            var turned = Matrix4x4.CreateFromQuaternion(solid.Back);
            var reach = Reach(solid.Row);
            float Cells(Vector3 row) => MathF.Ceiling(Vector3.Dot(Vector3.Abs(row), reach) / step);
            // The rows of the turn back are the world's axes seen from the solid.
            var (across, up, deep) = (Cells(new(turned.M11, turned.M12, turned.M13)), Cells(new(turned.M21, turned.M22, turned.M23)), Cells(new(turned.M31, turned.M32, turned.M33)));
            var middle = new Vector3(MathF.Round(solid.At.X / step), MathF.Round(solid.At.Y / step), MathF.Round(solid.At.Z / step));
            for (var x = -across; x <= across; x++)
                for (var y = -up; y <= up; y++)
                    for (var z = -deep; z <= deep; z++)
                    {
                        var point = (middle + new Vector3(x + .5f, y + .5f, z + .5f)) * step;
                        if (Inside(solid.Row, Vector3.Transform(point - solid.At, solid.Back))) points.Add(point);
                    }
        }
        var centre = Mean(points);
        return (centre, [.. new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ }.Select(axis => mass * Mean(points.Select(point =>
        {
            var arm = point - centre;
            return axis * arm.LengthSquared() - Vector3.Dot(axis, arm) * arm;
        })))]);
    }

    /// <summary>A mean by way of groups: a million small numbers added one by one to a growing sum lose their last digits.</summary>
    private static Vector3 Mean(IEnumerable<Vector3> values)
    {
        var groups = values.Chunk(1000).Select(group => (group.Length, Sum: group.Aggregate(Vector3.Zero, Vector3.Add))).ToArray();
        return groups.Aggregate(Vector3.Zero, (sum, group) => sum + group.Sum) / groups.Sum(group => group.Length);
    }

    /// <summary>How far a solid reaches from its own middle along each of its own axes.</summary>
    private static Vector3 Reach(ColliderDeclaration solid) => solid.Shape switch
    {
        ColliderShapeKind.Sphere => new(solid.Radius.Value),
        ColliderShapeKind.Box => new(solid.HalfExtents.X, solid.HalfExtents.Y, solid.HalfExtents.Z),
        ColliderShapeKind.Cylinder => new(solid.Radius.Value, solid.HalfExtents.Y, solid.Radius.Value),
        // A ring's radius is that of its middle line, and its second half extent is half its thickness.
        ColliderShapeKind.Torus => new(solid.Radius.Value + solid.HalfExtents.Y, solid.HalfExtents.Y, solid.Radius.Value + solid.HalfExtents.Y),
        // A frustum's radius is its outer one at the lower end and its third half extent that at the upper end.
        ColliderShapeKind.Frustum => new(Wide(solid), solid.HalfExtents.Y, Wide(solid)),
        _ => throw new InvalidOperationException($"A moving body holds a {solid.Shape}, whose reach this test does not know.")
    };

    private static bool Inside(ColliderDeclaration solid, Vector3 point) => solid.Shape switch
    {
        ColliderShapeKind.Sphere => point.Length() <= solid.Radius.Value,
        ColliderShapeKind.Box => MathF.Abs(point.X) <= solid.HalfExtents.X && MathF.Abs(point.Y) <= solid.HalfExtents.Y && MathF.Abs(point.Z) <= solid.HalfExtents.Z,
        ColliderShapeKind.Cylinder => new Vector2(point.X, point.Z).Length() <= solid.Radius.Value && MathF.Abs(point.Y) <= solid.HalfExtents.Y,
        ColliderShapeKind.Torus => new Vector2(new Vector2(point.X, point.Z).Length() - solid.Radius.Value, point.Y).Length() <= solid.HalfExtents.Y,
        // Its wall is as thick everywhere as its first half extent, measured across the axis.
        ColliderShapeKind.Frustum => MathF.Abs(point.Y) <= solid.HalfExtents.Y && WallDepth(solid, point) is var depth && depth >= 0 && depth <= solid.HalfExtents.X,
        _ => throw new InvalidOperationException($"A moving body holds a {solid.Shape}, whose inside this test does not know.")
    };

    private static float Wide(ColliderDeclaration frustum) => MathF.Max(frustum.Radius.Value, frustum.HalfExtents.Z);
    /// <summary>How far a point lies inside a frustum's outer face, measured across the axis.</summary>
    private static float WallDepth(ColliderDeclaration frustum, Vector3 point) =>
        float.Lerp(frustum.Radius.Value, frustum.HalfExtents.Z, (point.Y / frustum.HalfExtents.Y + 1) / 2) - new Vector2(point.X, point.Z).Length();
}
