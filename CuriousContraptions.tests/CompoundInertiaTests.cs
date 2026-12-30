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
    public static readonly string[] Parts = ["boxing_glove", "flipper"];
    public static TheoryData<string> Names => [.. Parts];
    private const float Step = .005f;

    // The tolerances are 2 mm on the centre and 3% of the largest moment. The defect they exclude is a mass frame left behind when a shape
    // changes: a glove taken as one 0.28 m ball is 85 mm and a third out, and a bat with an even board's centre 100 mm.
    [Theory]
    [MemberData(nameof(Names))]
    public void ItTurnsAsTheThingDrawn(string part)
    {
        _ = godot;
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new WorkshopConstruction(new ConstructionRevision(1),
            WorkshopCadenceSettings.Default(), new WorkshopInstances(Machine.Part(part, 1, Vector3.Zero))), new(1, 2));
        var body = Assert.Single(scene.Bodies.ToArray(), row => row.Motion == RigidMotionKind.Dynamic);
        var solids = scene.Colliders.ToArray().Where(row => row.Body == body.Id && row.Extrusion is null).ToArray();
        var (centre, tensor) = Sampled(solids, body.Mass.Value);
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

    private static (Vector3 Centre, Vector3[] Tensor) Sampled(ColliderDeclaration[] solids, float mass)
    {
        var placed = solids.Select(row => (Row: row, At: new Vector3(row.Pose.Translation.X, row.Pose.Translation.Y, row.Pose.Translation.Z), Back: Quaternion.Conjugate(Turn(row.Pose.Rotation)))).ToArray();
        // Half a step off the middle, so that no face lies on a row of samples; each solid samples only its own surroundings.
        var points = new HashSet<Vector3>();
        foreach (var solid in placed)
        {
            var half = MathF.Ceiling(Reach(solid.Row) / Step);
            var middle = new Vector3(MathF.Round(solid.At.X / Step), MathF.Round(solid.At.Y / Step), MathF.Round(solid.At.Z / Step));
            for (var x = -half; x <= half; x++)
                for (var y = -half; y <= half; y++)
                    for (var z = -half; z <= half; z++)
                    {
                        var point = (middle + new Vector3(x + .5f, y + .5f, z + .5f)) * Step;
                        if (Inside(solid.Row, Vector3.Transform(point - solid.At, solid.Back))) points.Add(point);
                    }
        }
        var centre = points.Aggregate(Vector3.Zero, (sum, point) => sum + point / points.Count);
        var each = mass / points.Count;
        var tensor = new Vector3[3];
        foreach (var arm in points.Select(point => point - centre))
        {
            tensor[0] += each * (Vector3.UnitX * arm.LengthSquared() - arm.X * arm);
            tensor[1] += each * (Vector3.UnitY * arm.LengthSquared() - arm.Y * arm);
            tensor[2] += each * (Vector3.UnitZ * arm.LengthSquared() - arm.Z * arm);
        }
        return (centre, tensor);
    }

    /// <summary>The farthest a solid reaches from its own middle.</summary>
    private static float Reach(ColliderDeclaration solid) => solid.Shape switch
    {
        ColliderShapeKind.Sphere => solid.Radius.Value,
        ColliderShapeKind.Box => new Vector3(solid.HalfExtents.X, solid.HalfExtents.Y, solid.HalfExtents.Z).Length(),
        ColliderShapeKind.Cylinder => new Vector2(solid.Radius.Value, solid.HalfExtents.Y).Length(),
        _ => throw new InvalidOperationException($"A moving body holds a {solid.Shape}, whose reach this test does not know.")
    };

    private static bool Inside(ColliderDeclaration solid, Vector3 point) => solid.Shape switch
    {
        ColliderShapeKind.Sphere => point.Length() <= solid.Radius.Value,
        ColliderShapeKind.Box => MathF.Abs(point.X) <= solid.HalfExtents.X && MathF.Abs(point.Y) <= solid.HalfExtents.Y && MathF.Abs(point.Z) <= solid.HalfExtents.Z,
        ColliderShapeKind.Cylinder => new Vector2(point.X, point.Z).Length() <= solid.Radius.Value && MathF.Abs(point.Y) <= solid.HalfExtents.Y,
        _ => throw new InvalidOperationException($"A moving body holds a {solid.Shape}, whose inside this test does not know.")
    };
}
