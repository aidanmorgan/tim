using System;
using System.Buffers.Binary;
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
            new GpuBodyId(10), PortId.ActivationOut,
            new GpuBodyId(20), PortId.ActivationIn,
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

        Assert.Equal(1, network.PassageSensors.Length);
        var sensor = network.PassageSensors[0];
        Assert.Equal(detector.Id, sensor.Frame);
        Assert.Equal(0.65f, sensor.Radius.Value);
        Assert.Equal(0.02f, sensor.RearmClearance.Value);
    }

    [Theory]
    [InlineData(4f, 20f)]
    [InlineData(40f, 30f)]
    [InlineData(60f, 40f)]
    [InlineData(40f, -90f)]
    public void PassageSensorTracker_PositiveForwardPass_RotatedAndVariousSpeeds(float speed, float angleDegrees)
    {
        var rad = angleDegrees * MathF.PI / 180f;
        var detector = PlacedParts.Detector(new GpuBodyId(10), 0, 3, 0, 0, 0, (float)(MathF.Sin(rad / 2f)), (float)(MathF.Cos(rad / 2f)));
        var rotation = detector.Rotation;
        var q = new NumQuaternion((float)rotation.X, (float)rotation.Y, (float)rotation.Z, (float)rotation.W);

        var lamp = PlacedParts.Lamp(new GpuBodyId(20), 5, 3, 0, 0, 0, 0, 1);

        var connection = new WorkshopConnection(
            detector.Id, PortId.ActivationOut,
            lamp.Id, PortId.ActivationIn,
            WorkshopConnectionDomain.Activation);

        var ballId = new GpuBodyId(2);
        var detectorPos = new NumVector3(0, 3f, 0);
        var forward = NumVector3.Transform(new NumVector3(1f, 0, 0), q);

        var startLocalX = -1.0f;
        var startPos = detectorPos + forward * startLocalX;

        var ballInitial = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),
            ballId,
            (float)(startPos.X), (float)(startPos.Y), (float)(startPos.Z),
            0, 0, 0, 1);

        var construction = new WorkshopConstruction(
            new ConstructionRevision(1),
            WorkshopCadenceSettings.Default() with { Simulation = SimulationCadence.Hz60 },
            new WorkshopInstances(ballInitial, detector, lamp),
            Connections: new WorkshopConnections(connection));

        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);

        var initialBodies = new PhysicsBodyReadSet([
            new PhysicsBodyRead(new CanonicalBody(ballId, 0, 0, ballInitial.Cell, ballInitial.Local, default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake),
            new PhysicsBodyRead(new CanonicalBody(detector.Id, 0, 0, detector.Cell, detector.Local, default), rotation, default, default, BodySleepPhase.Awake)
        ]);

        var tracker = PassageSensorTracker.Create(network.PassageSensors, scene, initialBodies);
        var trackerMotion = new PassageMotionFixture(initialBodies);
        Assert.Empty(tracker.States);
        Assert.Equal(1, tracker.ParticipantCount);

        var committed = new ActivationCheckpoint(network.Clear(), network.ClearTimers(), network.ClearMemory());

        var dt = 1.0f / 60f;
        var endLocalX = 2.0f;
        var totalDist = endLocalX - startLocalX;
        var totalTime = totalDist / speed;
        var totalSteps = (int)MathF.Ceiling(totalTime / dt);

        var eventCount = 0;
        var firedSpeed = 0f;
        var finalLocalX = 0f;

        for (var step = 1; step <= totalSteps; step++)
        {
            var t = step * dt;
            var currentPos = startPos + forward * (speed * t);
            var localPos = NumVector3.Transform(currentPos - detectorPos, NumQuaternion.Conjugate(q));
            finalLocalX = localPos.X;

            var px = WorkshopInput.Position((float)(currentPos.X));
            var py = WorkshopInput.Position((float)(currentPos.Y));
            var pz = WorkshopInput.Position((float)(currentPos.Z));

            var bodies = new PhysicsBodyReadSet([
                new PhysicsBodyRead(new CanonicalBody(ballId, 0, 0, new(px.Cell, py.Cell, pz.Cell), new((float)px.Local, (float)py.Local, (float)pz.Local), default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake),
                new PhysicsBodyRead(new CanonicalBody(detector.Id, 0, 0, detector.Cell, detector.Local, default), rotation, default, default, BodySleepPhase.Awake)
            ]);

            tracker = tracker.Advance(new SimulationTick((ulong)step), bodies, trackerMotion.Create(bodies));
            var count = tracker.Fired.Length;
            if (count > 0)
            {
                eventCount += count;
                firedSpeed = (float)tracker.Fired[0].Speed.Value;
                committed = ActivationTestTicks.Advance(network, scene, committed, default, new SimulationTick((ulong)step), default, tracker.Fired);
            }
        }

        Assert.Equal(1, eventCount);
        Assert.True(MathF.Abs(firedSpeed - speed) <= 0.002f, $"Speed {firedSpeed} must match {speed} within 0.002 m/s");
        Assert.True(finalLocalX > 1.9f, $"Final local X {finalLocalX} must be > 1.9 m");

        var lampSlot = -1;
        for (var i = 0; i < network.Nodes.Length; i++) if (network.Nodes[i].Owner == lamp.Id) lampSlot = i;
        Assert.True(lampSlot >= 0);
        Assert.Equal(ActivationPhase.Latched, committed.Activations[lampSlot].Phase);

        // Reset clears count and active state
        var resetTracker = PassageSensorTracker.Create(network.PassageSensors, scene, initialBodies);
        var resetActivations = network.Clear();
        Assert.Empty(resetTracker.States);
        Assert.Equal(ActivationPhase.Clear, resetActivations[lampSlot].Phase);
    }

    [Fact]
    public void PassageSensorTracker_NegativeControls_ReverseOutsideStationary()
    {
        var detector = PlacedParts.Detector(new GpuBodyId(10), 0, 3, 0, 0, 0, 0, 1);
        var ballId = new GpuBodyId(2);
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),ballId, 2, 3, 0, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(
            new ConstructionRevision(1),
            WorkshopCadenceSettings.Default(),
            new WorkshopInstances(ball, detector));

        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);

        // Control 1: Reverse motion from X = 2.0 to X = -2.0 at 4 m/s
        var initialBodies = new PhysicsBodyReadSet([
            new PhysicsBodyRead(new CanonicalBody(ballId, 0, 0, ball.Cell, ball.Local, default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake),
            new PhysicsBodyRead(new CanonicalBody(detector.Id, 0, 0, detector.Cell, detector.Local, default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake)
        ]);
        var tracker = PassageSensorTracker.Create(network.PassageSensors, scene, initialBodies);
        var trackerMotion = new PassageMotionFixture(initialBodies);

        var dt = 1.0f / 60f;
        var reverseSteps = (int)MathF.Ceiling(4.0f / (4f * dt));
        var reverseCount = 0;
        for (var step = 1; step <= reverseSteps; step++)
        {
            var posX = 2.0f - 4f * (step * dt);
            var px = WorkshopInput.Position((float)(posX));
            var bodies = new PhysicsBodyReadSet([
                new PhysicsBodyRead(new CanonicalBody(ballId, 0, 0, new(px.Cell, 48, 0), new((float)px.Local, 0f, 0f), default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake),
                new PhysicsBodyRead(new CanonicalBody(detector.Id, 0, 0, detector.Cell, detector.Local, default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake)
            ]);
            tracker = tracker.Advance(new SimulationTick((ulong)step), bodies, trackerMotion.Create(bodies));
            var count = tracker.Fired.Length;
            reverseCount += count;
        }
        Assert.Equal(0, reverseCount);

        // Control 2: Glancing outside pass at Y = +1.4m (outside bore radius 0.65m)
        var startOutsideX = WorkshopInput.Position(-1.0f);
        var outsideY = WorkshopInput.Position(3.0f + 1.4f);
        var outsideInitialBodies = new PhysicsBodyReadSet([
            new PhysicsBodyRead(new CanonicalBody(ballId, 0, 0, new(startOutsideX.Cell, outsideY.Cell, 0), new((float)startOutsideX.Local, (float)outsideY.Local, 0f), default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake),
            new PhysicsBodyRead(new CanonicalBody(detector.Id, 0, 0, detector.Cell, detector.Local, default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake)
        ]);
        var outsideTracker = PassageSensorTracker.Create(network.PassageSensors, scene, outsideInitialBodies);
        var outsideTrackerMotion = new PassageMotionFixture(outsideInitialBodies);
        var outsideSteps = (int)MathF.Ceiling(3.0f / (4f * dt));
        var outsideCount = 0;
        for (var step = 1; step <= outsideSteps; step++)
        {
            var posX = -1.0f + 4f * (step * dt);
            var px = WorkshopInput.Position((float)(posX));
            var bodies = new PhysicsBodyReadSet([
                new PhysicsBodyRead(new CanonicalBody(ballId, 0, 0, new(px.Cell, outsideY.Cell, 0), new((float)px.Local, (float)outsideY.Local, 0f), default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake),
                new PhysicsBodyRead(new CanonicalBody(detector.Id, 0, 0, detector.Cell, detector.Local, default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake)
            ]);
            outsideTracker = outsideTracker.Advance(new SimulationTick((ulong)step), bodies, outsideTrackerMotion.Create(bodies));
            var count = outsideTracker.Fired.Length;
            outsideCount += count;
        }
        Assert.Equal(0, outsideCount);

        // Control 3: Stationary ball at X = 0 for 100 steps
        var stationaryX = WorkshopInput.Position(0f);
        var stationaryBodies = new PhysicsBodyReadSet([
            new PhysicsBodyRead(new CanonicalBody(ballId, 0, 0, new(stationaryX.Cell, 48, 0), new((float)stationaryX.Local, 0f, 0f), default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake),
            new PhysicsBodyRead(new CanonicalBody(detector.Id, 0, 0, detector.Cell, detector.Local, default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake)
        ]);
        var stationaryTracker = PassageSensorTracker.Create(network.PassageSensors, scene, stationaryBodies);
        var stationaryTrackerMotion = new PassageMotionFixture(stationaryBodies);
        var stationaryCount = 0;
        for (var step = 1; step <= 100; step++)
        {
            stationaryTracker = stationaryTracker.Advance(new SimulationTick((ulong)step), stationaryBodies, stationaryTrackerMotion.Create(stationaryBodies));
            var count = stationaryTracker.Fired.Length;
            stationaryCount += count;
        }
        Assert.Equal(0, stationaryCount);
    }

    [Fact]
    public void PassageSensorTracker_JitterAcrossPlane_DoesNotRetriggerWithoutClearance()
    {
        var detector = PlacedParts.Detector(new GpuBodyId(10), 0, 3, 0, 0, 0, 0, 1);
        var ballId = new GpuBodyId(2);
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),ballId, -1, 3, 0, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(
            new ConstructionRevision(1),
            WorkshopCadenceSettings.Default(),
            new WorkshopInstances(ball, detector));

        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);

        var initialBodies = new PhysicsBodyReadSet([
            new PhysicsBodyRead(new CanonicalBody(ballId, 0, 0, ball.Cell, ball.Local, default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake),
            new PhysicsBodyRead(new CanonicalBody(detector.Id, 0, 0, detector.Cell, detector.Local, default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake)
        ]);

        var tracker = PassageSensorTracker.Create(network.PassageSensors, scene, initialBodies);
        var trackerMotion = new PassageMotionFixture(initialBodies);

        // 1. Initial forward crossing from X = -0.5 to X = +0.5
        var pNeg = WorkshopInput.Position(-0.5f);
        var pPos = WorkshopInput.Position(0.5f);
        var bodiesNeg = new PhysicsBodyReadSet([
            new PhysicsBodyRead(new CanonicalBody(ballId, 0, 0, new(pNeg.Cell, 48, 0), new((float)pNeg.Local, 0f, 0f), default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake),
            new PhysicsBodyRead(new CanonicalBody(detector.Id, 0, 0, detector.Cell, detector.Local, default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake)
        ]);
        var bodiesPos = new PhysicsBodyReadSet([
            new PhysicsBodyRead(new CanonicalBody(ballId, 0, 0, new(pPos.Cell, 48, 0), new((float)pPos.Local, 0f, 0f), default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake),
            new PhysicsBodyRead(new CanonicalBody(detector.Id, 0, 0, detector.Cell, detector.Local, default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake)
        ]);

        tracker = tracker.Advance(new SimulationTick(1), bodiesNeg, trackerMotion.Create(bodiesNeg));
        var count1 = tracker.Fired.Length;
        Assert.Equal(0, count1);
        tracker = tracker.Advance(new SimulationTick(2), bodiesPos, trackerMotion.Create(bodiesPos));
        var count2 = tracker.Fired.Length;
        Assert.Equal(1, count2);
        Assert.Single(tracker.Fired.ToArray()); // Story 9A.22: the event producer's Passage rows are exactly these passes

        // 2. Twenty jitter oscillations across X = 0 (between -0.02 and +0.02)
        var pJitterNeg = WorkshopInput.Position(-0.02f);
        var pJitterPos = WorkshopInput.Position(0.02f);
        var bodiesJitterNeg = new PhysicsBodyReadSet([
            new PhysicsBodyRead(new CanonicalBody(ballId, 0, 0, new(pJitterNeg.Cell, 48, 0), new((float)pJitterNeg.Local, 0f, 0f), default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake),
            new PhysicsBodyRead(new CanonicalBody(detector.Id, 0, 0, detector.Cell, detector.Local, default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake)
        ]);
        var bodiesJitterPos = new PhysicsBodyReadSet([
            new PhysicsBodyRead(new CanonicalBody(ballId, 0, 0, new(pJitterPos.Cell, 48, 0), new((float)pJitterPos.Local, 0f, 0f), default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake),
            new PhysicsBodyRead(new CanonicalBody(detector.Id, 0, 0, detector.Cell, detector.Local, default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake)
        ]);

        var jitterFires = 0;
        ulong tick = 3;
        for (var i = 0; i < 20; i++)
        {
            tracker = tracker.Advance(new SimulationTick(tick++), bodiesJitterNeg, trackerMotion.Create(bodiesJitterNeg));
            jitterFires += tracker.Fired.Length;
            tracker = tracker.Advance(new SimulationTick(tick++), bodiesJitterPos, trackerMotion.Create(bodiesJitterPos));
            jitterFires += tracker.Fired.Length;
        }
        Assert.Equal(0, jitterFires);

        // 3. Move fully upstream to X = -1.0m (clearing upstream rearm threshold -0.36m)
        var pUpstream = WorkshopInput.Position(-0.5f);
        var bodiesUpstream = new PhysicsBodyReadSet([
            new PhysicsBodyRead(new CanonicalBody(ballId, 0, 0, new(pUpstream.Cell, 48, 0), new((float)pUpstream.Local, 0f, 0f), default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake),
            new PhysicsBodyRead(new CanonicalBody(detector.Id, 0, 0, detector.Cell, detector.Local, default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake)
        ]);
        tracker = tracker.Advance(new SimulationTick(tick++), bodiesUpstream, trackerMotion.Create(bodiesUpstream));
        var cUp = tracker.Fired.Length;
        Assert.Equal(0, cUp);
        Assert.Equal(PassageSensorPhase.Armed, tracker.States[0].Phase);

        // 4. Move forward across X = 0 again -> triggers second crossing!
        tracker = tracker.Advance(new SimulationTick(tick++), bodiesPos, trackerMotion.Create(bodiesPos));
        var countSecond = tracker.Fired.Length;
        Assert.Equal(1, countSecond);
        Assert.Single(tracker.Fired.ToArray());
        Assert.Equal(2UL, tracker.States[0].PassedCount);
    }

    [Fact]
    public void PassageSensorTracker_MultipleBodies_TwoSeparatedBalls()
    {
        var detector = PlacedParts.Detector(new GpuBodyId(10), 0, 3, 0, 0, 0, 0, 1);
        var ballA = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new GpuBodyId(2), -1, 3, 0, 0, 0, 0, 1);
        // Authored 1 m behind ball A: two balls on one centre are an initial overlap admission refuses (story initial-overlap-refusal).
        var ballB = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("bowling"), new GpuBodyId(3), -2, 3, 0, 0, 0, 0, 1);

        var construction = new WorkshopConstruction(
            new ConstructionRevision(1),
            WorkshopCadenceSettings.Default(),
            new WorkshopInstances(ballA, ballB, detector));

        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);

        var pAInit = WorkshopInput.Position(-1.0f);
        var pBInit = WorkshopInput.Position(-2.0f);
        var initialBodies = new PhysicsBodyReadSet([
            new PhysicsBodyRead(new CanonicalBody(new GpuBodyId(2), 0, 0, new(pAInit.Cell, 48, 0), new((float)pAInit.Local, 0f, 0f), default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake),
            new PhysicsBodyRead(new CanonicalBody(new GpuBodyId(3), 0, 0, new(pBInit.Cell, 48, 0), new((float)pBInit.Local, 0f, 0f), default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake),
            new PhysicsBodyRead(new CanonicalBody(detector.Id, 0, 0, detector.Cell, detector.Local, default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake)
        ]);

        var tracker = PassageSensorTracker.Create(network.PassageSensors, scene, initialBodies);
        var trackerMotion = new PassageMotionFixture(initialBodies);
        Assert.Empty(tracker.States);
        Assert.Equal(2, tracker.ParticipantCount);

        // Step 1: Ball A crosses forward to +0.01 m, Ball B moves up to -1.0 m, still behind the detector (1 m in a 60 Hz tick stays
        // inside the fixture's 64 m/s speed domain)
        var pAPos = WorkshopInput.Position(.01f);
        var pBMid = WorkshopInput.Position(-1f);
        var bodies1 = new PhysicsBodyReadSet([
            new PhysicsBodyRead(new CanonicalBody(new GpuBodyId(2), 0, 0, new(pAPos.Cell, 48, 0), new((float)pAPos.Local, 0f, 0f), default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake),
            new PhysicsBodyRead(new CanonicalBody(new GpuBodyId(3), 0, 0, new(pBMid.Cell, 48, 0), new((float)pBMid.Local, 0f, 0f), default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake),
            new PhysicsBodyRead(new CanonicalBody(detector.Id, 0, 0, detector.Cell, detector.Local, default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake)
        ]);

        tracker = tracker.Advance(new SimulationTick(1), bodies1, trackerMotion.Create(bodies1));
        var count1 = tracker.Fired.Length;
        Assert.Equal(1, count1);
        Assert.Equal(new GpuBodyId(2), tracker.Fired[0].Body);

        // Step 2: Ball A moves further to +0.2 m, Ball B crosses forward to +0.01 m
        var pAFar = WorkshopInput.Position(.2f);
        var pBPos = WorkshopInput.Position(.01f);
        var bodies2 = new PhysicsBodyReadSet([
            new PhysicsBodyRead(new CanonicalBody(new GpuBodyId(2), 0, 0, new(pAFar.Cell, 48, 0), new((float)pAFar.Local, 0f, 0f), default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake),
            new PhysicsBodyRead(new CanonicalBody(new GpuBodyId(3), 0, 0, new(pBPos.Cell, 48, 0), new((float)pBPos.Local, 0f, 0f), default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake),
            new PhysicsBodyRead(new CanonicalBody(detector.Id, 0, 0, detector.Cell, detector.Local, default), CanonicalRotation.Identity, default, default, BodySleepPhase.Awake)
        ]);

        tracker = tracker.Advance(new SimulationTick(2), bodies2, trackerMotion.Create(bodies2));
        var count2 = tracker.Fired.Length;
        Assert.Equal(1, count2);
        Assert.Equal(new GpuBodyId(3), tracker.Fired[0].Body);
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
            new GpuBodyId(10), PortId.ActivationOut,
            new GpuBodyId(20), PortId.ActivationIn,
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
