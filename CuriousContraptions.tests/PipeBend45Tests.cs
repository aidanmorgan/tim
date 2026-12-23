using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text.Json;
using CuriousContraptions.Gpu;
using Godot;
using Xunit;

namespace CuriousContraptions.Tests;

[Collection<NativeSceneCollectionDefinition>]
public sealed class PipeBend45Tests(NativeSceneFixture godot)
{
    private static WorkshopConstruction Lesson(float precision) =>
        PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("gentle_bend"), new(1), WorkshopCadenceSettings.Default(), new(1), new(precision));

    [Fact]
    public void PartRegistry_DiscoversPipeBend45DefinitionAndConfiguresInstance()
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();

        Assert.True(registry.Definitions.ContainsKey(new PartId("pipe_bend_45")));
        var def = registry.Definitions[new PartId("pipe_bend_45")];
        Assert.Equal(new PartId("pipe_bend_45"), def.PartId);
        Assert.Equal("pipe_bend_45", def.Id);
        Assert.Equal("45° pipe bend", def.Title);
        Assert.Equal(CuriousContraptions.Abstractions.ElementCategory.Motion, def.Category);
        Assert.Equal("A 45-degree hollow curve. Turns falling balls smoothly through a gentle angle under gravity.", def.Description);
        Assert.NotNull(def.Scene);

        var part = registry.Create(new PartId("pipe_bend_45"));
        try
        {
            godot.Tree.Root.AddChild(part);
            Assert.NotNull(part);
            Assert.Same(def, part.Definition);
            Assert.Equal(new PartId("pipe_bend_45"), part.PartId);
        }
        finally
        {
            part.GetParent()?.RemoveChild(part);
            part.Free();
        }
    }

    [Fact]
    public void PipeBend45Scene_ExtractsItsTorusArcStubsCollarsAndTwoMouthPortLocators()
    {
        var packedScene = WorkshopResources.LoadScene("res://elements/PipeBend45/pipe_bend_45.tscn");
        Assert.NotNull(packedScene);
        var instance = packedScene.Instantiate<Node3D>();
        try
        {
            var (colliders, ports) = TestBundle.SceneGeometry(instance);

            BendColliders.Assert(colliders, 45);

            // 2 port locators: mouth_start and mouth_end
            Assert.Equal(2, ports.Count);
            Assert.True(ports.ContainsKey("mouth_start"));
            Assert.True(ports.ContainsKey("mouth_end"));

            var start = ports["mouth_start"];
            Assert.Equal("mouth_start", start.PortId);
            Assert.InRange(start.Position.X, -1.01f, -1.00f);
            Assert.InRange(start.Position.Y, 0.18f, 0.19f);
            Assert.True(MathF.Abs(start.Position.Z) < 0.001f);

            var end = ports["mouth_end"];
            Assert.Equal("mouth_end", end.PortId);
            Assert.InRange(end.Position.X, 0.84f, 0.85f);
            Assert.InRange(end.Position.Y, -0.59f, -0.58f);
            Assert.True(MathF.Abs(end.Position.Z) < 0.001f);
        }
        finally
        {
            instance.Free();
        }
    }

    [Fact]
    public void WorkshopCanonicalColliders_MatchesPipeBend45Colliders()
    {
        BendColliders.Assert(DeclaredPhysics.Colliders(RuntimeTestServices.Bundle, new PartId("pipe_bend_45")), 45);
    }

    [Fact]
    public void WorkshopPhysicsCompiler_CompilesPipeBend45IntoStaticBodyWithItsHollowColliders()
    {
        var bend = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe_bend_45"), new GpuBodyId(10), 0, 3, 0, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(new ConstructionRevision(1), WorkshopCadenceSettings.Default(), new WorkshopInstances(bend));
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));

        Assert.Equal(2, scene.Bodies.Length); // plane + pipe_bend_45
        var body = Assert.Single(scene.Bodies.ToArray(), b => b.Id == new GpuBodyId(10));
        Assert.Equal(RigidMotionKind.Static, body.Motion);
        Assert.Equal(new Kilograms(0f), body.Mass);
        Assert.Equal(new InverseSeconds(0f), body.LinearDrag);
        Assert.Equal(default, body.Gravity);

        var colliders = scene.Colliders.ToArray().Where(c => c.Body == body.Id).ToArray();
        Assert.Equal(BendColliders.Kinds, colliders.Select(c => c.Shape).ToArray());

        // All colliders use the body's material: the pipe family's documented restitution 0.15 (CAT-049).
        var material = Assert.Single(scene.Materials.ToArray(), m => m.Id == colliders[0].Material);
        Assert.Equal(new Restitution(.15f), material.Restitution);
        Assert.Equal(new LinearSpeed(0.1f), material.BounceThreshold);
        Assert.Equal(new FrictionCoefficient(0.3f), material.Friction);
        Assert.Equal(new RollingResistance(0f), material.RollingResistance);
    }

    [Fact]
    public void SaveCodec_RoundTripsPipeBend45AndPreservesDeclaredColliders()
    {
        var bend = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe_bend_45"), new GpuBodyId(10), 0, 3, 0, 0, 0, 0, 1);
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new GpuBodyId(2), 0, 4, 0, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(new ConstructionRevision(1), WorkshopCadenceSettings.Default(), new WorkshopInstances(ball, bend));
        var save = new WorkshopSavedConstruction(construction, new(11));

        var bytes = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, save);
        var decoded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,bytes);

        Assert.Equal(save, decoded);
        Assert.Equal(save, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, decoded)));

        var decodedBend = Assert.IsType<WorkshopGenericInstance>(decoded.Construction.Instances[1]);
        Assert.Equal(new PartId("pipe_bend_45"), decodedBend.PartId);
        BendColliders.Assert(decodedBend.DeclaredColliders(RuntimeTestServices.Bundle), 45);

        // Verify FlatBuffers schema preserves PartId on saved instance record
        var fbSave = WorkshopSaveCodec.Open(RuntimeTestServices.Core.Codecs.Commands, bytes);
        Assert.True(fbSave.Construction.HasValue);
        var fbBend = fbSave.Construction.Value.Instances(1);
        Assert.True(fbBend.HasValue);
        Assert.Equal("pipe_bend_45", fbBend.Value.PartId);
    }

    [Fact]
    public void WorkbenchCapacity_AdmitsPipeBendsWithoutColliderLimit()
    {
        // Story 9R.5b: the compiled scene is the footprint authority; the workbench plane adds one static body and collider.
        var world = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new WorkshopConstruction(new ConstructionRevision(1), WorkshopCadenceSettings.Default(),
            new WorkshopInstances(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe_bend_45"), new GpuBodyId(1), 0, 3, 0, 0, 0, 0, 1))), new(1, 2)).World;
        Assert.Equal((1 + 1, 0, 5 + 1, 0, 0, 0), (world.Bodies, world.Dynamic, world.Colliders, world.Triggers, world.ContactWorks, world.ElectricalSources));

        // 2 pipe_bend_45: validates cleanly with unbounded colliders
        var twoBends = new WorkshopInstances(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe_bend_45"), new GpuBodyId(1), 0, 3, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe_bend_45"), new GpuBodyId(2), 5, 3, 0, 0, 0, 0, 1));
        new WorkshopInstances([.. twoBends]).Validate(RuntimeTestServices.Bundle);

        // 20 pipe_bend_45: validates cleanly
        var twentyBends = new WorkshopInstances(
            Enumerable.Range(1, 20).Select(i => (IWorkshopInstance)WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe_bend_45"), new GpuBodyId((ulong)i), (float)(i * 2), 3, 0, 0, 0, 0, 1)).ToArray());
        new WorkshopInstances([.. twentyBends]).Validate(RuntimeTestServices.Bundle);
    }

    [Fact]
    public void BoreGeometry_MatchesTheDeclaredMouths()
    {
        BendColliders.AssertBore(DeclaredPhysics.Colliders(RuntimeTestServices.Bundle, new PartId("pipe_bend_45")), TestBundle.Entry(new PartId("pipe_bend_45")));

        // Actual fitting and oversized passage is exercised by
        // WorkshopPhysicsLawHollowTests.ActualPackageWallsPassAFittingPayloadAndStopAnOversizedPayload.
    }

    [Fact]
    public void PhysicsGpuAbi_AdmissionAcceptsPipeBend45SceneDeclaration()
    {
        var bend = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe_bend_45"), new GpuBodyId(10), 0, 3, 0, 0, 0, 0, 1);
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new GpuBodyId(2), 0, 5, 0, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(new ConstructionRevision(1), WorkshopCadenceSettings.Default(), new WorkshopInstances(ball, bend));
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));

        var profile = new WorkshopGpuProfile(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1));
        var bytes = PhysicsGpuAbi.Admission(scene, new(1), profile);

        Assert.Equal(scene.World.ByteLength, bytes.Length);
        Assert.Equal(profile, PhysicsGpuAbi.ReadProfile(bytes));
        Assert.Equal(PhysicsFailure.None, PhysicsGpuAbi.ReadFailure(bytes));
    }

    [Fact]
    public void GentleBend_AuthoredSettingsAndFixturesMatchPuzzlesJson()
    {
        using var source = JsonDocument.Parse(File.ReadAllText(Path.Combine(twodog.Engine.ResolveProjectDir(), "content/puzzles.json")));
        var level = source.RootElement.EnumerateArray().Single(p => p.GetProperty("id").GetString() == "gentle_bend");
        Assert.Equal("A gentle turn", level.GetProperty("title").GetString());
        Assert.Equal(1, level.GetProperty("inventory").EnumerateArray().Single(row => row.GetProperty("part").GetString() == "pipe_bend_45").GetProperty("count").GetInt32());

        var construction = Lesson(0f);
        Assert.Equal(WorkshopGoalKind.Captured, construction.Puzzle.Goal.Kind);
        Assert.Equal(new GpuBodyId(1), construction.Puzzle.Goal.Body);
        Assert.Equal(new GpuBodyId(2), construction.Puzzle.Goal.Target);

        var fixtures = level.GetProperty("placements").EnumerateArray().Select(row => row.GetProperty("instance")).ToArray();
        AuthoredContentAssertions.Placement(fixtures[0], Payloads.First(construction));
        AuthoredContentAssertions.Placement(fixtures[1], ((WorkshopGenericInstance)construction.Instances.Single(instance => instance.PartId == new PartId("basket"))));
        Assert.True(Payloads.First(construction).Locked && ((WorkshopGenericInstance)construction.Instances.Single(instance => instance.PartId == new PartId("basket"))).Locked);

        AuthoredContentAssertions.Profile(fixtures[0].GetProperty("assistance"), construction.Puzzle.PrimaryAssistance);
        AuthoredContentAssertions.Profile(fixtures[1].GetProperty("assistance"), construction.Puzzle.TargetAssistance);

        var solution = level.GetProperty("solution").EnumerateArray().Select(row => row.GetProperty("instance")).ToArray();
        AuthoredContentAssertions.Profile(solution.Single(v => v.GetProperty("part").GetString() == "pipe_bend_45").GetProperty("assistance"),
            construction.Puzzle.PlacementAssistance);

        var inventory = WorkshopInventoryPolicy.Authored(construction.Puzzle);
        Assert.Equal(PartAllowance.Counted(1), inventory[new PartId("pipe_bend_45")]);
    }

    [Fact]
    public void GentleBend_ValidateEnforcesFixturesAndInventory()
    {
        var construction = Lesson(0f);
        construction.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);

        var bend = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe_bend_45"), new(3), 0, 4, 0, 0, 0, -0.7071068f, 0.7071068f);
        var placed = construction.WithInstance(RuntimeTestServices.Bundle, bend);
        placed.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);

        // Second pipe bend 45 exceeds inventory limit
        var bend2 = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe_bend_45"), new(4), 1, 3, 0, 0, 0, 0, 1);
        EditRefusal.Is(WorkshopEditRejection.InventoryExceeded, () => placed.WithInstance(RuntimeTestServices.Bundle, bend2).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));

        // Locked player pipe bend is rejected
        EditRefusal.Is(WorkshopEditRejection.InventoryUnsupported, () => construction.WithInstance(RuntimeTestServices.Bundle, bend with { Locked = true }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));

        // Unlocking fixed ball or receiver is rejected
        EditRefusal.Is(WorkshopEditRejection.FixedPart, () => construction.WithInstance(RuntimeTestServices.Bundle, Payloads.First(construction) with { Locked = false }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        EditRefusal.Is(WorkshopEditRejection.FixedPart, () => construction.WithInstance(RuntimeTestServices.Bundle, ((WorkshopGenericInstance)construction.Instances.Single(instance => instance.PartId == new PartId("basket"))) with { Locked = false }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));

        // Unauthorized parts are rejected
        var pipe = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe"),new(5), 0, 1, 0, 0, 0, 0, 1);
        EditRefusal.Is(WorkshopEditRejection.InventoryUnsupported, () => placed.WithInstance(RuntimeTestServices.Bundle, pipe).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));

        // Tampering with assistance profiles is rejected
        EditRefusal.Is(WorkshopEditRejection.PuzzleSettings, () => (placed with { Puzzle = placed.Puzzle with { PlacementAssistance = PuzzleCatalogue.Definition(new("first_principles")).Placement } }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        EditRefusal.Is(WorkshopEditRejection.PuzzleSettings, () => (placed with { Puzzle = placed.Puzzle with { Inventory = new([new(new PartId("pipe_bend_45"), 2)]) } }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
    }

    [Theory]
    [InlineData(0, 0.3, 3.0, 0.15, 12)]
    [InlineData(0.45, 0.174, 2.325, 0.24, 6.6)]
    [InlineData(1.0, 0.02, 1.5, 0.35, 0)]
    public void GentleBend_PrecisionEvaluatesAssistanceAndRoundtripsSaveCodec(double precision, double margin, double speed, double dwell, double accel)
    {
        var construction = Lesson((float)precision);
        var receiver = ((WorkshopGenericInstance)construction.Instances.Single(instance => instance.PartId == new PartId("basket")));

        Assert.Equal((float)margin, receiver.Parameters[new("capture_margin")]);
        Assert.Equal((float)speed, receiver.Parameters[new("capture_speed_limit")]);
        Assert.Equal((float)dwell, receiver.Parameters[new("capture_dwell")]);
        Assert.Equal((float)accel, receiver.Parameters[new("force_maximum_acceleration")]);

        var bend = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe_bend_45"), new(3), 0, 4, 0, 0, 0, -0.7071068f, 0.7071068f);
        var placed = construction.WithInstance(RuntimeTestServices.Bundle, bend);
        placed.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);

        var save = new WorkshopSavedConstruction(placed, new(10));
        var bytes = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, save);
        var decoded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,bytes);
        Assert.Equal(save, decoded);

        var updated = PuzzleCatalogue.WithPrecision(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, placed, new(0.45f));
        Assert.Equal(0.174f, ((WorkshopGenericInstance)updated.Instances.Single(instance => instance.PartId == new PartId("basket"))).Parameters[new("capture_margin")]);
    }

    [Fact]
    public void GentleBend_CompilerEmitsCompoundCollidersAndSensors()
    {
        var construction = Lesson(0.45f);
        var bend = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("pipe_bend_45"), new(3), 0, 4, 0, 0, 0, -0.7071068f, 0.7071068f);
        var placed = construction.WithInstance(RuntimeTestServices.Bundle, bend);

        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, placed, new(1, 2));

        // Plane (1) + Ball (1) + Receiver (1) + PipeBend45 (1) = 4 bodies
        Assert.Equal(4, scene.Bodies.Length);

        // Plane (1) + Ball sphere (1; its seam is printed) + Receiver 5 boxes (5) + PipeBend45 arc, 2 stubs and 2 collars (5) = 12 colliders
        Assert.Equal(12, scene.Colliders.Length);
        Assert.Equal(new[] { ColliderShapeKind.Sphere },
            scene.Colliders.ToArray().Where(c => c.Body == new GpuBodyId(1)).Select(c => c.Shape));

        // Capture sensor and guide present
        Assert.Single(scene.Sensors.ToArray());
        Assert.Single(scene.Guides.ToArray());
        Assert.Equal(placed.Puzzle.Goal.Target, scene.Sensors[0].Frame);
        var payload = scene.Bodies.ToArray().Single(body => body.Id == placed.Puzzle.Goal.Body);
        Assert.True(scene.Sensors[0].Targets.Contains(payload.Id, payload.Classes));
    }




}

/// <summary>A pipe bend's true hollow colliders (CAT-049/CAT-050, engine-hollow-shapes), from the bend's documented geometry: a
/// centreline of radius 2.4 m in the XY plane, starting at the start collar heading +X and turning down toward +X through the sweep
/// (45° or 90°), so its centre lies 2.4 m below the start collar and the end collar is at C + 2.4 (sin θ, cos θ); a bore of 0.65 m
/// and a drawn wall of 0.7 m; a 9 cm stub from each collar out to its mouth along the tangent; and the drawn collar TorusMesh (inner
/// 0.65, outer 0.78) at each collar.</summary>
internal static class BendColliders
{
    public static readonly ColliderShapeKind[] Kinds =
        [ColliderShapeKind.Torus, ColliderShapeKind.Tube, ColliderShapeKind.Tube, ColliderShapeKind.Torus, ColliderShapeKind.Torus];

    private static System.Numerics.Vector3 StartCollar(int degrees) => degrees == 45 ? new(-.91844f, .182689f, 0) : new(-1.697056f, .702944f, 0);

    public static void Assert(IReadOnlyList<ExtractedCollider> colliders, int degrees)
    {
        Xunit.Assert.Equal(Kinds, colliders.Select(c => c.ShapeKind).ToArray());
        var sweep = degrees * MathF.PI / 180;
        var start = StartCollar(degrees);
        var centre = start - new System.Numerics.Vector3(0, 2.4f, 0);
        var end = centre + 2.4f * new System.Numerics.Vector3(MathF.Sin(sweep), MathF.Cos(sweep), 0);
        var startTangent = System.Numerics.Vector3.UnitX;
        var endTangent = new System.Numerics.Vector3(MathF.Cos(sweep), -MathF.Sin(sweep), 0);
        TestBundle.AssertHollow(colliders[0], ColliderShapeKind.Torus, 2.4f, new(.65f, .7f, sweep), centre, System.Numerics.Vector3.UnitZ);
        // The sweep starts at the start collar: the arc's local +X points from its centre up to it.
        var q = colliders[0].LocalPose.Rotation;
        var from = System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitX, new System.Numerics.Quaternion(q.X, q.Y, q.Z, q.W));
        Xunit.Assert.True(System.Numerics.Vector3.Distance(from, System.Numerics.Vector3.UnitY) < 1e-5f, $"the arc starts toward {from}");
        TestBundle.AssertHollow(colliders[1], ColliderShapeKind.Tube, .7f, new(.65f, .045f, 0f), start - .045f * startTangent, startTangent);
        TestBundle.AssertHollow(colliders[2], ColliderShapeKind.Tube, .7f, new(.65f, .045f, 0f), end + .045f * endTangent, endTangent);
        TestBundle.AssertHollow(colliders[3], ColliderShapeKind.Torus, .715f, new(0f, .065f, ColliderDeclaration.FullSweep), start, startTangent);
        TestBundle.AssertHollow(colliders[4], ColliderShapeKind.Torus, .715f, new(0f, .065f, ColliderDeclaration.FullSweep), end, endTangent);
    }

    /// <summary>The bore is the mouths' 0.65 m through the stubs, the arc and inside each collar (centreline less tube).</summary>
    public static void AssertBore(IReadOnlyList<ExtractedCollider> colliders, CuriousContraptions.Bundle.BundleEntry entry)
    {
        var bore = entry.TubeMouths.Select(m => m.BoreRadius).Distinct().Single();
        Xunit.Assert.True(MathF.Abs(colliders[0].HalfExtents.X - bore) <= 1e-6f && MathF.Abs(colliders[1].HalfExtents.X - bore) <= 1e-6f &&
            MathF.Abs(colliders[2].HalfExtents.X - bore) <= 1e-6f, "the arc's and stubs' bores are the mouths'");
        foreach (var collar in colliders.Skip(3))
            Xunit.Assert.True(MathF.Abs(collar.Radius - collar.HalfExtents.Y - bore) <= 1e-6f, $"a collar reaches {collar.Radius - collar.HalfExtents.Y}");
    }
}
