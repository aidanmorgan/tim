using System;
using System.Linq;
using CuriousContraptions.Gpu;
using Godot;
using NumQuaternion = System.Numerics.Quaternion;
using NumVector3 = System.Numerics.Vector3;

namespace CuriousContraptions.Tests;

[Collection<NativeSceneCollectionDefinition>]
public sealed class BallDetectorTests(NativeSceneFixture godot)
{
    [Fact]
    public void PartRegistry_DiscoversBallDetectorDefinitionAndConfiguresInstance()
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();

        Assert.True(registry.Definitions.ContainsKey(new PartId("ball_detector")));
        var def = registry.Definitions[new PartId("ball_detector")];
        Assert.Equal(new PartId("ball_detector"), def.PartId);
        Assert.Equal("ball_detector", def.Id);
        Assert.Equal("Ball detector", def.Title);
        Assert.Equal(CuriousContraptions.Abstractions.ElementCategory.Control, def.Category);
        Assert.Equal("An open collar sends one trigger when a ball passes in the arrow direction. It must clear the upstream side before triggering again. Snaps to matching tube mouths; does not supply electricity.", def.Description);
        Assert.NotNull(def.Scene);

        var part = registry.Create(new PartId("ball_detector"));
        try
        {
            godot.Tree.Root.AddChild(part);
            Assert.NotNull(part);
            Assert.Same(def, part.Definition);
            Assert.Equal(new PartId("ball_detector"), part.PartId);
        }
        finally
        {
            part.GetParent()?.RemoveChild(part);
            part.Free();
        }
    }

    [Fact]
    public void BallDetectorScene_ExtractsItsCollarTubeHousingSocketIndicatorAndThreePortLocators()
    {
        var packedScene = WorkshopResources.LoadScene("res://elements/BallDetector/ball_detector.tscn");
        Assert.NotNull(packedScene);
        var instance = packedScene.Instantiate<Node3D>();
        try
        {
            var (colliders, ports) = TestBundle.SceneGeometry(instance);

            // Four colliders: the collar Tube (engine-hollow-shapes), the housing, and (elements-visible-solid) the activation socket
            // and the indicator spheres.
            Assert.Equal(4, colliders.Count);

            // The collar is solid from the 0.65 m bore to the drawn 0.82 m collar along its 0.28 m half-length, about local X.
            TestBundle.AssertHollow(colliders[0], ColliderShapeKind.Tube, .82f, new(.65f, .28f, 0f), System.Numerics.Vector3.Zero,
                System.Numerics.Vector3.UnitX);

            // 1 housing collider
            var housing = colliders[1];
            Assert.Equal(ColliderShapeKind.Box, housing.ShapeKind);
            Assert.Equal(new MetreVector(0.25f, 0.12f, 0.25f), housing.HalfExtents);
            Assert.Equal(0f, housing.LocalPose.Translation.X);
            Assert.Equal(0.93f, housing.LocalPose.Translation.Y);
            Assert.Equal(0f, housing.LocalPose.Translation.Z);

            // 3 port locators: ActivationOut, mouth_start, mouth_end
            Assert.Equal(3, ports.Count);
            Assert.True(ports.ContainsKey("ActivationOut"));
            Assert.True(ports.ContainsKey("mouth_start"));
            Assert.True(ports.ContainsKey("mouth_end"));

            var actOut = ports["ActivationOut"];
            Assert.Equal("ActivationOut", actOut.PortId);
            Assert.True(MathF.Abs(actOut.Position.X) < 0.001f);
            Assert.True(MathF.Abs(actOut.Position.Y - 1.12f) < 0.001f);
            Assert.True(MathF.Abs(actOut.Position.Z) < 0.001f);

            var start = ports["mouth_start"];
            Assert.Equal("mouth_start", start.PortId);
            Assert.True(MathF.Abs(start.Position.X - (-0.28f)) < 0.001f);
            Assert.True(MathF.Abs(start.Position.Y) < 0.001f);
            Assert.True(MathF.Abs(start.Position.Z) < 0.001f);

            var end = ports["mouth_end"];
            Assert.Equal("mouth_end", end.PortId);
            Assert.True(MathF.Abs(end.Position.X - 0.28f) < 0.001f);
            Assert.True(MathF.Abs(end.Position.Y) < 0.001f);
            Assert.True(MathF.Abs(end.Position.Z) < 0.001f);
        }
        finally
        {
            instance.Free();
        }
    }

    [Fact]
    public void WorkshopPhysicsCompiler_CompilesBallDetectorAndActivationNetwork()
    {
        var detector = PlacedParts.Detector(new GpuBodyId(10), 0, 3, 0, 0, 0, 0, 1);
        var lamp = PlacedParts.Lamp(new GpuBodyId(20), 5, 3, 0, 0, 0, 0, 1);
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new GpuBodyId(2), 0, 10, 0, 0, 0, 0, 1);
        var connection = new WorkshopConnection(
            new GpuBodyId(10), new PortId("ActivationOut"),
            new GpuBodyId(20), new PortId("ActivationIn"),
            WorkshopConnectionDomain.Activation);

        var construction = new WorkshopConstruction(
            new ConstructionRevision(1),
            WorkshopCadenceSettings.Default(),
            new WorkshopInstances(ball, detector, lamp),
            Connections: new WorkshopConnections(connection));

        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);

        Assert.Equal(4, scene.Bodies.Length);
        var detectorBody = Assert.Single(scene.Bodies.ToArray(), b => b.Id == new GpuBodyId(10));
        Assert.Equal(RigidMotionKind.Static, detectorBody.Motion);

        var colliders = scene.Colliders.ToArray().Where(c => c.Body == detectorBody.Id).ToArray();
        Assert.Equal([ColliderShapeKind.Tube, ColliderShapeKind.Box, ColliderShapeKind.Sphere, ColliderShapeKind.Sphere],
            colliders.Select(c => c.Shape).ToArray()); // the collar tube, the housing, the socket and the indicator

        // Network checks
        Assert.Equal(2, network.Nodes.Length);
        var detectorNode = Assert.Single(network.Nodes.ToArray(), n => n.Owner == detector.Id);
        Assert.Equal(ActivationNodeKind.PassageSource, detectorNode.Kind);
        Assert.Equal(construction.Instances.Identities[detector.Id].Signals[new("signal")].Passage, detectorNode.Passage);

        var lampNode = Assert.Single(network.Nodes.ToArray(), n => n.Owner == lamp.Id);
        Assert.Equal(ActivationNodeKind.StickyFirstInput, lampNode.Kind);

        Assert.Equal(1, network.Edges.Length);
        Assert.Equal(new ActivationEdge(detectorNode.Id, lampNode.Id, PortRole.ActivationIn), network.Edges[0]);

        // The physics scene owns the aperture the network's node routes: at the detector body's origin along its +X, counting every
        // forward crossing (minimum 0).
        var sensor = Assert.Single(scene.PassageSensors.ToArray());
        Assert.Equal((detectorNode.Passage, detector.Id), (sensor.Id, sensor.Frame));
        Assert.Equal(default, sensor.Pose.Translation);
        Assert.Equal(CanonicalRotation.Identity, sensor.Pose.Rotation);
        Assert.Equal((0.65f, 0.02f, 0f), (sensor.Radius.Value, sensor.RearmClearance.Value, sensor.MinimumCrossingSpeed.Value));
    }

    /// <summary>The Basketball (radius 0.34 m) launched weightless along the detector's turned axis from 1 m upstream to 1.5 m
    /// downstream, through the 0.65 m bore without touching the collar. Expected: one Passage naming the ball and the detector, at
    /// the ball's speed within 5 % (a crossing timed per tick instead of per substep is 8× off, and one read from the world rather
    /// than the frame axis is off by the turn's cosine, 6 % at 20°), and the wired lamp latches on it. Each turn rotates the
    /// detector about Z; at −90° its forward is straight down.</summary>
    [Theory]
    [InlineData(4f, 20f)]
    [InlineData(40f, 30f)]
    [InlineData(60f, 40f)]
    [InlineData(40f, -90f)]
    public void ABallThroughTheBoreCountsOnceAtItsSpeedAtEveryTurn(float speed, float angleDegrees)
    {
        const float from = -1f, to = 1.5f;
        var turn = NumQuaternion.CreateFromAxisAngle(NumVector3.UnitZ, angleDegrees * MathF.PI / 180f);
        var detector = PlacedParts.Detector(new GpuBodyId(10), 0, 3, 0, turn.X, turn.Y, turn.Z, turn.W);
        var lamp = PlacedParts.Lamp(new GpuBodyId(20), 5, 3, 0, 0, 0, 0, 1);
        var centre = new NumVector3(0, 3, 0);
        var forward = NumVector3.Transform(NumVector3.UnitX, turn);
        var start = centre + forward * from;
        var ballId = new GpuBodyId(2);
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), ballId, start.X, start.Y, start.Z, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(
            new ConstructionRevision(1),
            WorkshopCadenceSettings.Default() with { Simulation = SimulationCadence.Hz60 },
            new WorkshopInstances(ball, detector, lamp),
            Connections: new WorkshopConnections(new WorkshopConnection(detector.Id, new PortId("ActivationOut"), lamp.Id, new PortId("ActivationIn"),
                WorkshopConnectionDomain.Activation)));
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);

        var ticks = (int)MathF.Ceiling((to - from) / speed * 60f);
        var (fired, end) = PassageWorlds.Run(PassageWorlds.Launched(scene, ballId, start, forward * speed, SimulationCadence.Hz60), ticks);

        Assert.True(NumVector3.Dot(end[ballId].Position - centre, forward) > 1f, "setup precondition: the ball ran through the bore");
        var pass = Assert.Single(fired);
        Assert.Equal((ballId, detector.Id), (pass.Body, pass.Frame));
        Assert.InRange(pass.Speed.Value, speed * .95f, speed * 1.05f);

        var tick = new SimulationTick((pass.EventOrdinal + network.Substeps - 1) / network.Substeps);
        var committed = ActivationTestTicks.Advance(network, scene, new(network.Clear(), network.ClearTimers(), network.ClearMemory()),
            default, tick, default, [pass]);
        var lampSlot = Array.FindIndex(network.Nodes.ToArray(), node => node.Owner == lamp.Id);
        Assert.Equal(ActivationPhase.Latched, committed.Activations[lampSlot].Phase);
    }

    public enum DetectorControl { Reverse, Outside, Stationary }

    /// <summary>Controls on the production engine, each with the Basketball weightless: travelling the bore backwards (+2 m to −2 m
    /// at 4 m/s), passing forward 1.5 m above the axis (outside the 0.65 m bore and clear of the housing), and resting at the bore's
    /// centre for 100 ticks. Expected: no Passage. Failure: a crossing test without direction counts the reverse; one without the
    /// bore counts the high pass; one that arms a body first seen inside the band counts the resting ball.</summary>
    [Theory]
    [InlineData(DetectorControl.Reverse)]
    [InlineData(DetectorControl.Outside)]
    [InlineData(DetectorControl.Stationary)]
    public void NoPassageIsCountedBackwardsOutsideTheBoreOrAtRest(DetectorControl control)
    {
        var detector = PlacedParts.Detector(new GpuBodyId(10), 0, 3, 0, 0, 0, 0, 1);
        var ballId = new GpuBodyId(2);
        var (start, velocity, ticks) = control switch
        {
            DetectorControl.Reverse => (new NumVector3(2f, 3f, 0f), new NumVector3(-4f, 0f, 0f), 120),
            DetectorControl.Outside => (new NumVector3(-1f, 4.5f, 0f), new NumVector3(4f, 0f, 0f), 90),
            _ => (new NumVector3(0f, 3f, 0f), NumVector3.Zero, 100)
        };
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), ballId, start.X, start.Y, start.Z, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(new ConstructionRevision(1), WorkshopCadenceSettings.Default(),
            new WorkshopInstances(ball, detector));
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));

        var (fired, end) = PassageWorlds.Run(PassageWorlds.Launched(scene, ballId, start, velocity), ticks);

        if (control != DetectorControl.Stationary)
            Assert.True(MathF.Sign(end[ballId].Position.X) == MathF.Sign(velocity.X) && MathF.Abs(end[ballId].Position.X) > 1f,
                "setup precondition: the ball travelled past the detector's plane");
        Assert.Empty(fired);
    }

    /// <summary>Two balls launched along the bore at 4 m/s, the Basketball 1 m and a Bowling ball 2 m upstream. Expected: two
    /// Passages, the Basketball's first, numbered 1 and 2 on the aperture. Failure: participants beyond the first ignored, or a
    /// per-body count in place of the aperture's sequence.</summary>
    [Fact]
    public void TwoBallsThroughTheBoreAreCountedInTheirOrder()
    {
        var detector = PlacedParts.Detector(new GpuBodyId(10), 0, 3, 0, 0, 0, 0, 1);
        var ballA = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new GpuBodyId(2), -1, 3, 0, 0, 0, 0, 1);
        // Authored 1 m behind ball A: two balls on one centre are an initial overlap admission refuses (story initial-overlap-refusal).
        var ballB = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("bowling"), new GpuBodyId(3), -2, 3, 0, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(new ConstructionRevision(1), WorkshopCadenceSettings.Default(),
            new WorkshopInstances(ballA, ballB, detector));
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var along = new NumVector3(4f, 0f, 0f);

        var (fired, _) = PassageWorlds.Run(PassageWorlds.Launched(scene,
            [(ballA.Id, new NumVector3(-1f, 3f, 0f), along), (ballB.Id, new NumVector3(-2f, 3f, 0f), along)]), 90);

        Assert.Equal([(ballA.Id, 1UL), (ballB.Id, 2UL)], fired.Select(read => (read.Body, read.Sequence.Value)));
        Assert.True(fired[0].EventOrdinal < fired[1].EventOrdinal);
    }

    [Fact]
    public void WorkbenchCapacity_AdmitsBallDetectorsWithoutColliderLimit()
    {
        // Story 9R.5b: the compiled scene is the footprint authority; the workbench plane adds one static body and collider.
        var world = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new WorkshopConstruction(new ConstructionRevision(1), WorkshopCadenceSettings.Default(),
            new WorkshopInstances(PlacedParts.Detector(new GpuBodyId(1), 0, 3, 0, 0, 0, 0, 1))), new(1, 2)).World;
        Assert.Equal((1 + 1, 0, 4 + 1, 0, 0), (world.Bodies, world.Dynamic, world.Colliders, world.Triggers, world.ContactWorks));

        // 3 detectors = 57 colliders + 1 plane collider = 58
        var threeDetectors = new WorkshopInstances(
            PlacedParts.Detector(new GpuBodyId(1), 0, 3, 0, 0, 0, 0, 1),
            PlacedParts.Detector(new GpuBodyId(2), 5, 3, 0, 0, 0, 0, 1),
            PlacedParts.Detector(new GpuBodyId(3), 10, 3, 0, 0, 0, 0, 1));
        new WorkshopInstances([.. threeDetectors]).Validate(RuntimeTestServices.Bundle);

        // 4 detectors = 76 colliders: validates cleanly with unbounded colliders
        var fourDetectors = new WorkshopInstances(
            PlacedParts.Detector(new GpuBodyId(1), 0, 3, 0, 0, 0, 0, 1),
            PlacedParts.Detector(new GpuBodyId(2), 5, 3, 0, 0, 0, 0, 1),
            PlacedParts.Detector(new GpuBodyId(3), 10, 3, 0, 0, 0, 0, 1),
            PlacedParts.Detector(new GpuBodyId(4), 15, 3, 0, 0, 0, 0, 1));
        new WorkshopInstances([.. fourDetectors]).Validate(RuntimeTestServices.Bundle);
    }

    [Fact]
    public void SaveCodec_RoundTripsBallDetectorAndPreservesDeclaredColliders()
    {
        var detector = PlacedParts.Detector(new GpuBodyId(10), 0, 3, 0, 0, 0, 0, 1);
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new GpuBodyId(2), 0, 4, 0, 0, 0, 0, 1);
        var lamp = PlacedParts.Lamp(new GpuBodyId(20), 5, 3, 0, 0, 0, 0, 1);
        var connection = new WorkshopConnection(
            new GpuBodyId(10), new PortId("ActivationOut"),
            new GpuBodyId(20), new PortId("ActivationIn"),
            WorkshopConnectionDomain.Activation);

        var construction = new WorkshopConstruction(
            new ConstructionRevision(1),
            WorkshopCadenceSettings.Default(),
            new WorkshopInstances(ball, detector, lamp),
            Connections: new WorkshopConnections(connection));
        var save = new WorkshopSavedConstruction(construction, new(100));

        var bytes = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, save);
        var decoded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,bytes);

        Assert.Equal(save, decoded);
        Assert.Equal(save, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, decoded)));

        var decodedDetector = Assert.IsType<WorkshopGenericInstance>(decoded.Construction.Instances[1]);
        Assert.Equal(new PartId("ball_detector"), decodedDetector.PartId);
        Assert.Equal(ColliderShapeKind.Tube, decodedDetector.DeclaredColliders(RuntimeTestServices.Bundle)[0].ShapeKind);
        Assert.Equal(4, decodedDetector.DeclaredColliders(RuntimeTestServices.Bundle).Count);

        // Verify FlatBuffers schema preserves PartId on saved instance record
        var fbSave = WorkshopSaveCodec.Open(RuntimeTestServices.Core.Codecs.Commands, bytes);
        Assert.True(fbSave.Construction.HasValue);
        var fbDetector = fbSave.Construction.Value.Instances(1);
        Assert.True(fbDetector.HasValue);
        Assert.Equal("ball_detector", fbDetector.Value.PartId);
    }
}
