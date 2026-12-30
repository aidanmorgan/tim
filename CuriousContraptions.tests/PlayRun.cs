using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;
using Vector3 = System.Numerics.Vector3;
using Quaternion = System.Numerics.Quaternion;

namespace CuriousContraptions.Tests;

/// <summary>Placed parts and their production Run, read in world metres: tests place packages by id with their declared defaults, then read
/// the harness's committed bodies, captures and switches. It holds no expectation of its own.</summary>
internal static class PlayRun
{
    public const int Hz = 120;
    public static float Bench => WorkshopConstruction.WorkbenchSurface.Value;

    /// <summary>A part at a pose, with its declared defaults except the given parameters.</summary>
    public static WorkshopGenericInstance Part(string part, ulong id, Vector3 at, Quaternion? turn = null, params (string Key, float Value)[] set)
    {
        var q = turn ?? Quaternion.Identity;
        var values = InstanceParameterCollection.Defaults(new PartId(part)).ToDictionary(p => p.Key, p => p.Value);
        foreach (var (key, value) in set) values[new ParameterId(key)] = value;
        return WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(part), new(id), at.X, at.Y, at.Z, q.X, q.Y, q.Z, q.W, new(values));
    }

    /// <summary>A turn about an axis, in degrees.</summary>
    public static Quaternion Turn(Vector3 axis, float degrees) => Quaternion.CreateFromAxisAngle(axis, degrees * MathF.PI / 180f);

    public static WorkshopConstruction Scene(params IWorkshopInstance[] parts) => new(new(2), WorkshopCadenceSettings.Default(), new(parts));

    public static Task<WorkshopIntegrationHarness> Running(params IWorkshopInstance[] parts) => WorkshopIntegrationHarness.Running(Scene(parts));

    public static WorkshopConstruction Wired(IWorkshopInstance[] parts, params WorkshopConnection[] wires) =>
        new(new(2), WorkshopCadenceSettings.Default(), new(parts), Connections: new(wires));

    /// <summary>An electrical wire from a part's Supply to another's PowerIn.</summary>
    public static WorkshopConnection Supply(ulong from, ulong to) =>
        new(new(from), new PortId("Supply"), new(to), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);

    /// <summary>An activation wire from a part's ActivationOut to another's ActivationIn.</summary>
    public static WorkshopConnection Signal(ulong from, ulong to) =>
        new(new(from), new PortId("ActivationOut"), new(to), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation);

    /// <summary>The compiled production solver with some bodies already moving, which a placed construction cannot express.</summary>
    public static LawWorld Thrown(WorkshopConstruction construction, params (ulong Id, Vector3 Velocity)[] moving)
    {
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var world = new LawWorld(scene, PhysicsGpuAbi.Admission(scene, new(1),
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1))), SimulationCadence.Hz120);
        foreach (var (id, velocity) in moving) world.SetVelocity(new(id), velocity, Vector3.Zero);
        return world;
    }

    /// <summary>The compiled scene of these parts, and the colliders that are theirs: all but the bench's.</summary>
    public static (IPhysicsSceneDeclaration Scene, ColliderDeclaration[] Colliders) Compiled(WorkshopInstances placed) =>
        Compiled(new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), placed));

    public static (IPhysicsSceneDeclaration Scene, ColliderDeclaration[] Colliders) Compiled(WorkshopConstruction construction)
    {
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        return (scene, [.. scene.Colliders.ToArray().Where(collider => collider.Body != construction.Instances.Identities.Bench)]);
    }

    /// <summary>A part with these parameter values is refused when it is placed, when it is loaded from a save and when it arrives as a
    /// command.</summary>
    public static void RefusesParameters(string part, WorkshopSaveRejection save, params (string Key, float Value)[] values)
    {
        Assert.Throws<ArgumentException>(() => WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(part), new(1), 0, 3, 0, 0, 0, 0, 1,
            new(values.ToDictionary(v => new ParameterId(v.Key), v => v.Value))));
        var bytes = PayloadInstanceTests.GenericSave(part, values);
        SaveFixture.Refused(save, () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands,
            RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, bytes));
        var record = WorkshopSaveCodec.Open(RuntimeTestServices.Core.Codecs.Commands, bytes).Construction!.Value.Instances(0)!.Value;
        Assert.Equal(WireFaultReason.OutOfRange,
            Assert.Throws<WireFaultException>(() => WorkshopAuthoringFlatBuffers.MapInstance(record)).Reason);
    }

    /// <summary>The construction after a save and a load through the save codec.</summary>
    public static WorkshopConstruction Reloaded(WorkshopConstruction construction) => WorkshopSaveCodec.Decode(
        RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,
        WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(construction, new(construction.Instances.Max(i => i.Id.Value) + 1)))).Construction;

    public static PhysicsBodyRead Body(this WorkshopIntegrationHarness run, ulong id)
    {
        Assert.True(run.Committed.Bodies.TryGet(new(id), out var body), $"body {id} is not in the committed world");
        return body;
    }

    public static Vector3 Position(this WorkshopIntegrationHarness run, ulong id)
    {
        var b = run.Body(id).Body;
        return new((b.Cell.X + b.Local.X) / 16f, (b.Cell.Y + b.Local.Y) / 16f, (b.Cell.Z + b.Local.Z) / 16f);
    }

    public static Vector3 Velocity(this WorkshopIntegrationHarness run, ulong id)
    {
        var v = run.Body(id).Body.Velocity;
        return new(v.X, v.Y, v.Z);
    }

    public static Vector3 Spin(this WorkshopIntegrationHarness run, ulong id)
    {
        var w = run.Body(id).AngularVelocity;
        return new(w.X, w.Y, w.Z);
    }

    public static Quaternion Rotation(this WorkshopIntegrationHarness run, ulong id)
    {
        var q = run.Body(id).Rotation;
        return new(q.X, q.Y, q.Z, q.W);
    }

    /// <summary>Advances up to <paramref name="ticks"/> ticks and stops after the first one <paramref name="until"/> accepts; false when
    /// none was accepted.</summary>
    public static async Task<bool> Until(this WorkshopIntegrationHarness run, int ticks, Func<bool> until)
    {
        for (var tick = 0; tick < ticks; tick++)
        {
            await run.Advance(1);
            if (until()) return true;
        }
        return false;
    }

    /// <summary>The greatest speed (m/s), spin (rad/s) and distance from its starting point (m) of a body over the next
    /// <paramref name="ticks"/> ticks.</summary>
    public static async Task<(float Speed, float Spin, float Drift)> Motion(this WorkshopIntegrationHarness run, ulong id, int ticks)
    {
        var from = run.Position(id);
        var (speed, spin, drift) = (0f, 0f, 0f);
        await run.Until(ticks, () =>
        {
            speed = MathF.Max(speed, run.Velocity(id).Length());
            spin = MathF.Max(spin, run.Spin(id).Length());
            drift = MathF.Max(drift, (run.Position(id) - from).Length());
            return false;
        });
        return (speed, spin, drift);
    }

    /// <summary>Whether a residence sensor holds a latched capture of a body.</summary>
    public static bool Captured(this WorkshopIntegrationHarness run, ulong target)
    {
        var captures = run.Committed.Captures;
        return Enumerable.Range(0, captures.Count).Select(i => captures[i])
            .Any(capture => capture.Target == new GpuBodyId(target) && capture.Phase == CaptureLatchPhase.Latched);
    }

    /// <summary>Whether a contact-load switch is on.</summary>
    public static bool Switched(this WorkshopIntegrationHarness run, ulong owner)
    {
        var activations = run.Committed.Activations;
        return Assert.Single(Enumerable.Range(0, activations.Count).Select(i => activations[i]), a => a.Owner == new GpuBodyId(owner)).Phase ==
            ActivationPhase.Latched;
    }
}

/// <summary>The runs the fixed ball presets share: a drop beside the bench's delivered balls, a plate, a ramp, a capture and a refused
/// save.</summary>
internal static class BallRuns
{
    /// <summary>A ball dropped onto the bench with its centre 3 m above the bench origin: its first rebound as a fraction of its fall, and
    /// its last second.</summary>
    public readonly record struct Dropped(float Fraction, float RestHeight, float LastSpeed, float LastSpin);

    public static async Task<Dropped> Drop(string part, float radius, int settle)
    {
        const float release = 3f;
        var rest = PlayRun.Bench + radius;
        await using var run = await PlayRun.Running(PlayRun.Part(part, 1, new(0, release, 0)));
        Assert.True(await run.Until(5 * PlayRun.Hz, () => run.Velocity(1).Y > 0), $"{part}: no rebound within the five-second stall guard");
        var peak = run.Position(1).Y;
        await run.Until(5 * PlayRun.Hz, () =>
        {
            peak = MathF.Max(peak, run.Position(1).Y);
            return run.Velocity(1).Y <= 0;
        });
        await run.Advance(settle);
        var last = await run.Motion(1, PlayRun.Hz);
        return new((peak - rest) / (release - rest), run.Position(1).Y - rest, last.Speed, last.Spin);
    }

    /// <summary>Whether <paramref name="count"/> balls resting on a plate of a minimum mass switch it within ten seconds.</summary>
    public static async Task<bool> SwitchesPlate(string part, float radius, int count, float minimumMass)
    {
        var plate = PlayRun.Bench + .22f;
        var parts = new List<IWorkshopInstance> { PlacedParts.Plate(new(1), 0, plate, 0, minimumMass) };
        for (var i = 0; i < count; i++)
            parts.Add(PlayRun.Part(part, (ulong)i + 2, new(count == 1 ? 0 : i == 0 ? -.5f : .5f, plate + .08f + radius, 0)));
        await using var run = await PlayRun.Running([.. parts]);
        var switched = await run.Until(10 * PlayRun.Hz, () => run.Switched(1));
        for (var i = 0; i < count; i++) // the balls stayed on the plate, so an unswitched plate was loaded
            Assert.InRange(run.Position((ulong)i + 2).Y, plate + .08f + radius - .01f, plate + .08f + radius + .01f);
        return switched;
    }

    /// <summary>A default Ramp (1) turned 10° whose lower end stands on the bench at x = 0, and a ball (2) resting 1.5 m up it.</summary>
    public static (IWorkshopInstance Ramp, IWorkshopInstance Ball) UpTheRamp(string part, float radius)
    {
        var turn = PlayRun.Turn(Vector3.UnitZ, -10f);
        var centre = new Vector3(0, PlayRun.Bench, 0) - Vector3.Transform(new(1.5f, -.09f, 0), turn);
        return (PlayRun.Part("ramp", 1, centre, turn), PlayRun.Part(part, 2, centre + Vector3.Transform(new(0, .09f + radius, 0), turn)));
    }

    /// <summary>A ball let go 1.5 m up that Ramp: its speed as it passes the end, its speed four seconds later and how far it has gone past
    /// the end.</summary>
    public static async Task<(float Leaving, float Later, float Beyond, float Side)> RollsOffARamp(string part, float radius)
    {
        var (ramp, ball) = UpTheRamp(part, radius);
        await using var run = await PlayRun.Running(ramp, ball);
        Assert.True(await run.Until(10 * PlayRun.Hz, () => run.Position(2).X > radius), $"{part}: did not roll off the ramp");
        var leaving = run.Velocity(2).Length();
        await run.Advance(4 * PlayRun.Hz);
        return (leaving, run.Velocity(2).Length(), run.Position(2).X, MathF.Abs(run.Position(2).Z));
    }

    /// <summary>Whether a Receiver captures a ball let go inside it, or shifted 3 m to its side.</summary>
    public static async Task<bool> ReceiverCaptures(string part, float shift)
    {
        await using var run = await PlayRun.Running(PlayRun.Part("basket", 1, new(0, 1, 0)), PlayRun.Part(part, 2, new(shift, 1.3f, 0)));
        return await run.Until(4 * PlayRun.Hz, () => run.Captured(2));
    }

    /// <summary>A save naming the preset with any parameter is refused, and so is the same record on the command wire.</summary>
    public static void RefusesAnyParameter(string part)
    {
        var bytes = PayloadInstanceTests.GenericSave(part, [("foreign", 1f)]);
        SaveFixture.Refused(WorkshopSaveRejection.OutOfRange, () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands,
            RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, bytes));
        var record = WorkshopSaveCodec.Open(RuntimeTestServices.Core.Codecs.Commands, bytes).Construction!.Value.Instances(0)!.Value;
        Assert.Equal(WireFaultReason.OutOfRange,
            Assert.Throws<WireFaultException>(() => WorkshopAuthoringFlatBuffers.MapInstance(record)).Reason);
    }

    /// <summary>The compiled ball is one dynamic sphere: its radius, mass, inertia and material as given, with no second collider (a marking
    /// drawn on it is no solid).</summary>
    public static void CompilesAs(string part, float radius, float mass, float restitution, float friction, float rolling)
    {
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
            PlayRun.Scene(PlayRun.Part(part, 1, new(0, 3, 0))), new(1, 2));
        var body = Assert.Single(scene.Bodies.ToArray(), b => b.Id == new GpuBodyId(1));
        Assert.Equal((mass, -9.81f), (body.Mass.Value, body.Gravity.Y));
        // A solid sphere's inertia, 2/5 m r²: 0.01 % excludes a wrong mass or radius exponent and admits the declaration's decimals.
        var inertia = .4 * mass * radius * radius;
        foreach (var moment in new[] { body.MassProperties.X, body.MassProperties.Y, body.MassProperties.Z })
            Assert.InRange(moment.Moment, inertia * .9999, inertia * 1.0001);
        var sphere = Assert.Single(scene.Colliders.ToArray(), c => c.Body == body.Id);
        Assert.Equal((CuriousContraptions.Abstractions.ColliderShapeKind.Sphere, radius), (sphere.Shape, sphere.Radius.Value));
        var material = Assert.Single(scene.Materials.ToArray(), m => m.Id == sphere.Material);
        Assert.Equal((restitution, friction, rolling), (material.Restitution.Value, material.Friction.Value, material.RollingResistance.Value));
        Assert.Equal(.04f, Assert.Single(scene.AmbientLoads.ToArray()).LinearDrag);
    }

    /// <summary>The marking is printed on the ball: every marking vertex lies on the sphere to half a millimetre outside it (the print bound of
    /// FaceMarkingTests), and the marking is not the ball's colour. A proud band, a buried marking and a marking of the ball's own colour
    /// each fail. So does a marking the importer simplifies at a distance: without its inner vertices it is flat, and the ball hides it.</summary>
    public static void AssertPrinted(NativeSceneFixture godot, string part, string sphere, params string[] prints)
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        var node = registry.Create(new PartId(part));
        try
        {
            godot.Tree.Root.AddChild(node);
            node.EnsureConstructed();
            Assert.NotNull(WorkshopIcons.Element(node.Definition.IconPath));
            const float print = .0005f;
            var ball = node.GetNode<MeshInstance3D>(sphere);
            var r = Assert.IsType<SphereMesh>(ball.Mesh).Radius;
            foreach (var path in prints)
            {
                var mark = node.GetNode<MeshInstance3D>(path);
                // The mesh's own vertices: GetFaces rounds to 0.1 mm, a fifth of the print bound. The print is a child of the ball's own origin.
                Assert.Equal(Godot.Transform3D.Identity, node.GetNode<Node3D>("Visual").Transform);
                var radii = Enumerable.Range(0, mark.Mesh!.GetSurfaceCount())
                    .SelectMany(s => mark.Mesh.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Vertex].AsVector3Array())
                    .Select(v => (mark.Transform * v).Length()).ToArray();
                Assert.InRange(radii.Min(), r, r + print);
                Assert.InRange(radii.Max(), r + .0001f, r + print);
                for (var surface = 0; surface < mark.Mesh.GetSurfaceCount(); surface++)
                    Assert.False(RenderingServer.MeshGetSurface(mark.Mesh.GetRid(), surface).TryGetValue("lods", out var simpler)
                        && simpler.AsGodotArray().Count > 0, $"{path} is simplified at a distance");
                Assert.NotEqual(Colour(ball), Colour(mark));
            }
            Assert.Empty(godot.Errors.Drain());
        }
        finally { node.GetParent()?.RemoveChild(node); node.Free(); }
    }

    /// <summary>Each marking is printed on a flat face of a part (a point of the face and its outward normal, in the part's own space): it
    /// lies on the face to half a millimetre outside it (the print bound of FaceMarkingTests), and its front can be seen. A proud, buried
    /// or reversed marking each fail.</summary>
    public static void AssertPrintedFlat(NativeSceneFixture godot, string part, Godot.Vector3 face, Godot.Vector3 normal, params string[] prints)
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        var node = registry.Create(new PartId(part));
        try
        {
            godot.Tree.Root.AddChild(node);
            node.EnsureConstructed();
            Assert.NotNull(WorkshopIcons.Element(node.Definition.IconPath));
            foreach (var path in prints)
            {
                var mark = node.GetNode<MeshInstance3D>(path);
                var toPart = node.GlobalTransform.AffineInverse() * mark.GlobalTransform;
                var corners = mark.Mesh!.GetFaces().Select(v => toPart * v).ToArray();
                // Ten micrometres covers transform rounding at metre scale.
                Assert.All(corners, v => Assert.InRange((v - face).Dot(normal), -.00001f, .0005f + .00001f));
                var seen = 0f;
                for (var i = 0; i < corners.Length; i += 3) // Godot's front faces wind clockwise
                    seen += MathF.Max(0, (corners[i + 2] - corners[i]).Cross(corners[i + 1] - corners[i]).Dot(normal) / 2);
                Assert.True(seen > .001f, $"{path} shows {seen} m² of its face"); // 0.03 m square: smaller cannot be made out
            }
            Assert.Empty(godot.Errors.Drain());
        }
        finally { node.GetParent()?.RemoveChild(node); node.Free(); }
    }

    private static Color Colour(MeshInstance3D mesh) => Assert.IsType<StandardMaterial3D>(mesh.GetActiveMaterial(0)).AlbedoColor;
}
