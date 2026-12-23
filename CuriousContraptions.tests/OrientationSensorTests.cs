using System.Buffers.Binary;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>The orientation-threshold sensor is declaration data compiled only for a wired Domino; the network routes it like any other source.</summary>
public sealed class OrientationSensorTests
{
    private const double Upright = -0.46 + .55;
    private static readonly WorkshopGpuProfile Profile = new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1));
    private static readonly WorkshopConnection Wire = new(new(2), new PortId("ActivationOut"), new(3), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation);
    private static WorkshopConstruction Construction(bool wired = true) => new(new(1), WorkshopCadenceSettings.Default(),
        new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1), -.4f, 3, 0, 0, 0, 0, 1),
            PlacedParts.Domino(new(2), 0, (float)(Upright), 0, 0, 0, 0, 1),
            PlacedParts.Lamp(new(3), 3, 1, 0, 0, 0, 0, 1)),
        Connections: wired ? new(Wire) : WorkshopConnections.Empty);
    private static GpuColliderId ColliderOf(WorkshopConstruction construction, IPhysicsSceneDeclaration scene, GpuBodyId body)
    {
        var declared = construction.Instances.Identities[body].Colliders;
        var owned = scene.Colliders.ToArray().Where(c => c.Body == body).ToArray();
        Assert.Equal(declared.ToArray(), owned.Select(c => c.Id).ToArray());
        Assert.Equal(new[] { ColliderShapeKind.Box, ColliderShapeKind.Sphere, ColliderShapeKind.Sphere }, owned.Select(c => c.Shape));
        // Orientation event provenance is the first declared child; all children remain owned.
        return declared[0];
    }
    private static Span<byte> Record(byte[] bytes, int slot) => bytes.AsSpan(PhysicsGpuAbi.Layout(bytes).OrientationSensorOffset(slot), PhysicsGpuAbi.OrientationSensorBytes);
    private static void Fire(byte[] bytes, int slot, uint ordinal)
    {
        var record = Record(bytes, slot);
        BinaryPrimitives.WriteUInt32LittleEndian(record[PhysicsGpuAbi.OrientationSensorPhaseOffset..], 1);
        BinaryPrimitives.WriteUInt32LittleEndian(record[PhysicsGpuAbi.OrientationSensorOrdinalOffset..], ordinal);
    }

    // A tick-N candidate over an unchanged world: header time advanced and a minimal valid motion description (bodies at rest).
    private static byte[] Candidate(byte[] source, uint tick)
    {
        var bytes = (byte[])source.Clone(); var span = bytes.AsSpan();
        const uint steps = 4; var ordinal = tick * steps;
        BinaryPrimitives.WriteUInt64LittleEndian(span[PhysicsGpuAbi.HeaderTickOffset..], tick);
        BinaryPrimitives.WriteUInt64LittleEndian(span[PhysicsGpuAbi.HeaderPhysicalRevisionOffset..], checked(PhysicsGpuAbi.ReadPhysicalRevision(source).Value + 1));
        BinaryPrimitives.WriteUInt32LittleEndian(span[PhysicsGpuAbi.HeaderSourceOrdinalOffset..], ordinal);
        var layout = PhysicsGpuAbi.Layout(span);
        var motion = span.Slice(layout.MotionOffset, layout.MotionBytes); motion.Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(motion[PhysicsMotionRead.SubstepsOffset..], steps);
        BinaryPrimitives.WriteUInt32LittleEndian(motion[PhysicsMotionRead.FirstOrdinalOffset..], ordinal - steps);
        BinaryPrimitives.WriteUInt32LittleEndian(motion[PhysicsMotionRead.LastOrdinalOffset..], ordinal);
        var count = 0;
        var bodyCount = BinaryPrimitives.ReadUInt32LittleEndian(span[PhysicsGpuAbi.HeaderBodyCountOffset..]);
        for (var slot = 0; slot < bodyCount; slot++)
        {
            var record = span.Slice(layout.BodyOffset(slot), PhysicsGpuAbi.BodyBytes);
            if ((RigidMotionKind)BinaryPrimitives.ReadUInt32LittleEndian(record[PhysicsGpuAbi.BodyMotionOffset..]) != RigidMotionKind.Dynamic) continue;
            for (var s = 0u; s < steps; s++)
            {
                var piece = motion.Slice(PhysicsMotionRead.HeaderBytes + count++ * PhysicsMotionRead.PieceBytes, PhysicsMotionRead.PieceBytes);
                BinaryPrimitives.WriteUInt32LittleEndian(piece[PhysicsMotionRead.StartOrdinalOffset..], ordinal - steps + s);
                BinaryPrimitives.WriteUInt32LittleEndian(piece[PhysicsMotionRead.EndOrdinalOffset..], ordinal - steps + s + 1);
                CopyRestingPose(record, piece);
            }
        }
        BinaryPrimitives.WriteUInt32LittleEndian(motion[PhysicsMotionRead.CountOffset..], (uint)count);
        return bytes;
    }

    /// <summary>A resting body's identity, cell, f32 remainder and rotation copied from its body record into a motion piece.</summary>
    internal static void CopyRestingPose(ReadOnlySpan<byte> body, Span<byte> piece)
    {
        body.Slice(PhysicsGpuAbi.RecordIdentityOffset, 8).CopyTo(piece[PhysicsMotionRead.OwnerOffset..]);
        body.Slice(PhysicsGpuAbi.BodyCellOffset, PhysicsGpuAbi.VectorBytes).CopyTo(piece[PhysicsMotionRead.CellOffset..]);
        body.Slice(PhysicsGpuAbi.BodyLocalOffset, PhysicsGpuAbi.VectorBytes).CopyTo(piece[PhysicsMotionRead.CentreRemainderOffset..]);
        body.Slice(PhysicsGpuAbi.BodyRotationOffset, PhysicsGpuAbi.RotationBytes).CopyTo(piece[PhysicsMotionRead.RotationOffset..]);
    }

    [Fact]
    public void SensorAndSourceNodeCompileForEveryDeclaredDomino()
    {
        var unwired = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Construction(false), new(1, 2));
        Assert.Single(unwired.OrientationSensors.ToArray());
        Assert.Equal(2, (int)WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Construction(false)).Clear().Count);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Construction(), new(1, 2));
        var sensor = Assert.Single(scene.OrientationSensors.ToArray());
        Assert.Equal(Construction().Instances.Identities[new(2)].Signals[new("signal")].Orientation, sensor.Id);
        Assert.Equal(new GpuBodyId(2), sensor.Body);
        Assert.Equal(CanonicalRotation.Identity, sensor.Initial);
        Assert.Equal(OrientationThreshold.Degrees(45), sensor.Threshold);
        Assert.Equal((float)Math.Cos(Math.PI / 8), sensor.Threshold.CosineHalfAngle);
        Assert.Empty(scene.Triggers.ToArray());
        var clear = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Construction()).Clear();
        Assert.Equal(2, (int)clear.Count);
        Assert.Equal(new GpuBodyId(2), clear[0].Owner); Assert.Equal(ActivationPhase.Clear, clear[0].Phase);
        Assert.Equal(new GpuBodyId(3), clear[1].Owner);
    }

    [Fact]
    public void ThresholdDeclarationAndNodeRulesReject()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => OrientationThreshold.Degrees(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => OrientationThreshold.Degrees(3.9f));
        Assert.Throws<ArgumentOutOfRangeException>(() => OrientationThreshold.Degrees(179.5f));
        Assert.Throws<ArgumentOutOfRangeException>(() => OrientationThreshold.Degrees(180));
        OrientationThreshold.Degrees(4).Validate(); OrientationThreshold.Degrees(179).Validate();
        Assert.True(OrientationThreshold.Degrees(4).CosineHalfAngle < 1f);
        Assert.Throws<ArgumentOutOfRangeException>(() => OrientationThreshold.Degrees((float)(double.NaN)));
        Assert.Throws<ArgumentException>(() => new OrientationThreshold(1f).Validate());
        Assert.Throws<ArgumentException>(() => new OrientationThreshold(0f).Validate());
        Assert.Throws<ArgumentException>(() => new OrientationThreshold(float.NaN).Validate());
        OrientationThreshold.Degrees(45).Validate();
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Construction(), new(1, 2));
        var sensor = scene.OrientationSensors[0];
        PhysicsSceneDeclaration Replace(params OrientationSensorDeclaration[] values) => new(scene.Document, scene.NextIdentity,
            scene.Bodies, scene.Colliders, scene.Materials, scene.Sensors, scene.Guides, scene.Triggers, scene.ContactWorks, values,
            targetClassCount: scene.TargetClassCount);
        Assert.Equal(sensor, Replace(sensor).OrientationSensors[0]);
        Assert.Throws<ArgumentException>(() => Replace(sensor with { Body = new(3) }));
        Assert.Throws<ArgumentException>(() => Replace(sensor with { Body = new(99) }));
        Assert.Throws<ArgumentException>(() => Replace(sensor with { Id = new(scene.NextIdentity) }));
        Assert.Throws<ArgumentException>(() => Replace(sensor with { Id = new(sensor.Body.Value) }));
        Assert.Throws<ArgumentException>(() => Replace(sensor, sensor with { Id = new(sensor.Id.Value + 1) }));
        Assert.Throws<ArgumentException>(() => Replace(sensor with { Initial = new(1f, 1f, 0f, 0f) }));
        // A valid rotation that is not the body's admitted rotation is rejected too: the angle is measured from the admitted pose.
        Assert.Throws<ArgumentException>(() => Replace(sensor with { Initial = new(0f, (float)Math.Sqrt(.5), 0f, (float)Math.Sqrt(.5)) }));
        Assert.Throws<ArgumentException>(() => Replace(sensor with { Threshold = new(1f) }));
        // Node declarations: an orientation source names exactly its sensor and never a trigger; nothing routes into a source.
        var owner = new GpuBodyId(2); var sensorId = new GpuOrientationSensorId(sensor.Id.Value);
        var lamp = new ActivationNodeDeclaration(new(3), new(3), ActivationNodeKind.StickyFirstInput, default);
        _ = new ActivationNetwork([new(new(2), owner, ActivationNodeKind.OrientationSource, default, 0, sensorId), lamp], [new(new(2), new(3), PortRole.ActivationIn)]);
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([new(new(2), owner, ActivationNodeKind.OrientationSource, default), lamp], []));
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([new(new(2), owner, ActivationNodeKind.OrientationSource, new(5), 0, sensorId), lamp], []));
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([new(new(2), owner, ActivationNodeKind.ContactSource, new(5), 0, sensorId), lamp], []));
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([new(new(2), owner, ActivationNodeKind.StickyFirstInput, default, 0, sensorId), lamp], []));
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([new(new(2), owner, ActivationNodeKind.OrientationSource, default, 0, sensorId), lamp], [new(new(3), new(2), PortRole.ActivationIn)]));
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([new(new(2), owner, ActivationNodeKind.OrientationSource, default, 0, sensorId),
            new(new(4), new(4), ActivationNodeKind.OrientationSource, default, 0, sensorId)], []));
    }

    [Fact]
    public void AdmissionWritesTheSensorAndCandidateValidationEnforcesStickyOnce()
    {
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Construction(), new(1, 2));
        var bytes = PhysicsGpuAbi.Admission(scene, new(1), Profile);
        Assert.Equal(1u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(PhysicsGpuAbi.HeaderOrientationSensorCountOffset)));
        // Story 9R.5b: the sensor table is exactly its population, directly before the motion payload.
        var layout = PhysicsGpuAbi.Layout(bytes);
        Assert.Equal(layout.OrientationSensorsOffset + PhysicsGpuAbi.OrientationSensorBytes, layout.MotionOffset);
        PhysicsGpuAbi.ValidateCandidate(bytes, bytes, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        var armed = new OrientationSensorRead(scene.OrientationSensors[0].Id, new(2), ColliderOf(Construction(), scene, new(2)), OrientationSensorPhase.Armed, 0, 0f);
        Assert.Equal(armed, PhysicsGpuAbi.ReadOrientationSensor(bytes, 0));
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadOrientationSensor(bytes, 1));
        Assert.Equal(BitConverter.SingleToUInt32Bits((float)Math.Cos(Math.PI / 8)),
            BinaryPrimitives.ReadUInt32LittleEndian(Record(bytes, 0)[PhysicsGpuAbi.OrientationSensorCosineOffset..]));
        // Every byte of the sensor table is covered at admission: declaration, state and padding.
        for (var offset = layout.OrientationSensorsOffset; offset < layout.MotionOffset; offset++)
        {
            var changed = (byte[])bytes.Clone(); changed[offset] ^= 1;
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(changed, bytes, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        }
        var turned = (byte[])bytes.Clone();
        BinaryPrimitives.WriteSingleLittleEndian(Record(turned, 0)[20..], MathF.Sqrt(.5f));
        BinaryPrimitives.WriteSingleLittleEndian(Record(turned, 0)[28..], MathF.Sqrt(.5f));
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(turned, turned, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        // After admission the body rotates freely; the declaration bytes, not the live rotation, carry the admitted pose.
        var rotating = Candidate(bytes, 1);
        var sensedBody = layout.BodyOffset(checked((int)BinaryPrimitives.ReadUInt32LittleEndian(Record(rotating, 0)[8..])));
        BinaryPrimitives.WriteSingleLittleEndian(rotating.AsSpan(sensedBody + 56), .25f);
        BinaryPrimitives.WriteSingleLittleEndian(rotating.AsSpan(sensedBody + 60), MathF.Sqrt(1 - .0625f));
        Assert.Equal(OrientationSensorPhase.Armed, PhysicsGpuAbi.ReadOrientationSensor(rotating, 0).Phase);
        var still = Candidate(bytes, 1);
        PhysicsGpuAbi.ValidateCandidate(still, bytes, new(1), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        // A new event must lie inside the candidate interval: at tick 2 (source end ordinal 4) ordinals 3 and 4 reject, 5 is admitted.
        foreach (var ordinal in new uint[] { 3, 4 })
        {
            var late = Candidate(still, 2); Fire(late, 0, ordinal);
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(late, still, new(2), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        }
        var inside = Candidate(still, 2); Fire(inside, 0, 5);
        PhysicsGpuAbi.ValidateCandidate(inside, still, new(2), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        var fired = Candidate(bytes, 1); Fire(fired, 0, 3);
        PhysicsGpuAbi.ValidateCandidate(fired, bytes, new(1), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        Assert.Equal(armed with { Phase = OrientationSensorPhase.Fired, EventOrdinal = 3 }, PhysicsGpuAbi.ReadOrientationSensor(fired, 0));
        foreach (var ordinal in new uint[] { 0, 5 })
        {
            var outside = Candidate(bytes, 1); Fire(outside, 0, ordinal);
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(outside, bytes, new(1), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        }
        var phased = Candidate(bytes, 1); Fire(phased, 0, 3); phased[layout.OrientationSensorOffset(0) + PhysicsGpuAbi.OrientationSensorEventPhaseOffset + 3] = 0x3f;
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(phased, bytes, new(1), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        // Sticky: the next interval keeps the same event; regression, re-emission and a changed declaration all reject.
        var kept = Candidate(fired, 2);
        PhysicsGpuAbi.ValidateCandidate(kept, fired, new(2), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        var regressed = Candidate(fired, 2); Record(regressed, 0)[40..].Clear();
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(regressed, fired, new(2), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        var reemitted = Candidate(fired, 2); Fire(reemitted, 0, 7);
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(reemitted, fired, new(2), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        var redeclared = Candidate(fired, 2); Record(redeclared, 0)[32] ^= 1;
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(redeclared, fired, new(2), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        // A fresh admission rearms: the sensor is armed again in the new world.
        var reset = PhysicsGpuAbi.Admission(scene, new(2), Profile);
        Assert.Equal(armed, PhysicsGpuAbi.ReadOrientationSensor(reset, 0));
    }

    [Fact]
    public void NetworkLatchesTheDominoThenTheLampOnceAndRejectsRegressionOrForeignReads()
    {
        var construction = Construction();
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);
        var sensor = scene.OrientationSensors[0];
        var collider = ColliderOf(construction, scene, new(2));
        var fired = new OrientationSensorRead(sensor.Id, new(2), collider, OrientationSensorPhase.Fired, 3, 0f);
        var clear = new ActivationCheckpoint(network.Clear(), network.ClearTimers(), network.ClearMemory());
        var checkpoint = ActivationTestTicks.Advance(network, scene, clear, [], new(1), [fired]);
        var active = checkpoint.Activations;
        Assert.Equal(ActivationPhase.Clear, clear.Activations[0].Phase); Assert.Equal(ActivationPhase.Clear, clear.Activations[1].Phase);
        var domino = active[0]; var lamp = active[1];
        Assert.Equal(ActivationPhase.Latched, domino.Phase); Assert.Equal(ActivationPhase.Latched, lamp.Phase);
        Assert.Equal(ActivationOccurrenceKind.Orientation, domino.Kind);
        Assert.Equal(sensor.Id.Value, domino.Source.Value); Assert.Equal(new GpuBodyId(2), domino.Body); Assert.Equal(collider, domino.Collider);
        Assert.Equal(3u, domino.EventOrdinal); Assert.Equal(0f, domino.ApproachSpeed.Value); Assert.Equal(SignalTestNodes.Only(network, new(2)), domino.Emitter);
        Assert.Equal(domino.Occurrence, lamp.Occurrence);
        // The committed stream repeats the sticky read; the latch does not change, and it never regresses.
        var replay = ActivationTestTicks.Advance(network, scene, checkpoint, [], new(2), [fired]).Activations;
        Assert.Equal(domino, replay[0]); Assert.Equal(lamp, replay[1]);
        Assert.Throws<ArgumentException>(() => ActivationTestTicks.Advance(network, scene, checkpoint, [], new(2), [fired with { Phase = OrientationSensorPhase.Armed, EventOrdinal = 0 }]));
        Assert.Throws<ArgumentException>(() => ActivationTestTicks.Advance(network, scene, checkpoint, [], new(2), [fired with { EventOrdinal = 7 }]));
        Assert.Equal("Unowned orientation occurrence.", Assert.Throws<ArgumentException>(() =>
            ActivationTestTicks.Advance(network, scene, clear, [], new(1), [fired with { Body = new(1) }])).Message);
        Assert.Throws<ArgumentException>(() => ActivationTestTicks.Advance(network, scene, clear, [], new(1), [fired with { Id = new(99) }]));
        Assert.Throws<ArgumentException>(() => ActivationTestTicks.Advance(network, scene, clear, [], new(1), [fired, fired]));
        Assert.Throws<ArgumentException>(() => ActivationTestTicks.Advance(network, scene, clear, [], new(1), []));
        Assert.Throws<ArgumentException>(() => ActivationTestTicks.Advance(network, scene, clear, [], new(1), [fired with { EventOrdinal = 9 }]));
        Assert.Equal(ActivationPhase.Clear, ActivationTestTicks.Advance(network, scene, clear, [], new(1), [fired with { Phase = OrientationSensorPhase.Armed, EventOrdinal = 0 }]).Activations[0].Phase);
        // Read contract: the latched occurrence must name the declared sensor on its owner; foreign kinds, causes and scenes reject.
        network.ValidateRead(checkpoint, new(1), 4, scene);
        Assert.Throws<ArgumentException>(() => network.ValidateRead(checkpoint, new(0), 4, scene));
        Assert.Throws<ArgumentException>(() => network.ValidateRead(checkpoint, new(1), 4,
            new PhysicsSceneDeclaration(scene.Document, scene.NextIdentity, scene.Bodies, scene.Colliders, scene.Materials, [], [],
                targetClassCount: scene.TargetClassCount)));
        foreach (var changed in new[]
        {
            domino with { Kind = ActivationOccurrenceKind.Contact }, domino with { Source = new(99) }, domino with { Body = new(1) },
            domino with { Collider = new(99) }, domino with { ApproachSpeed = new(1f) }, domino with { EventOrdinal = 2, CauseOrdinal = 2 }
        }) Assert.Throws<ArgumentException>(() => network.ValidateRead(checkpoint with { Activations = new([changed, lamp]) }, new(1), 4, scene));
        Assert.Throws<ArgumentException>(() => network.ValidateRead(checkpoint with { Activations = new([domino, clear.Activations[1]]) }, new(1), 4, scene));
        Assert.Equal(ActivationPhase.Clear, network.Clear()[0].Phase);
    }

    [Fact]
    public void ARotatedDominoCompilesItsAdmittedRotationAsTheSensorInitialPose()
    {
        var turned = PlacedParts.Domino(new(2), 0, (float)(Upright), 0, 0, (float)(Math.Sqrt(.5)), 0, (float)(Math.Sqrt(.5)));
        var construction = Construction() with { Instances = new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1), -.4f, 3, 0, 0, 0, 0, 1), turned, PlacedParts.Lamp(new(3), 3, 1, 0, 0, 0, 0, 1)) };
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var sensor = Assert.Single(scene.OrientationSensors.ToArray());
        Assert.Equal(turned.Rotation, sensor.Initial);
        Assert.NotEqual(CanonicalRotation.Identity, sensor.Initial);
        var bytes = PhysicsGpuAbi.Admission(scene, new(1), Profile);
        PhysicsGpuAbi.ValidateCandidate(bytes, bytes, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        Assert.Equal(turned.Rotation.Y, BinaryPrimitives.ReadSingleLittleEndian(Record(bytes, 0)[20..]));
        Assert.Equal(OrientationSensorPhase.Armed, PhysicsGpuAbi.ReadOrientationSensor(bytes, 0).Phase);
    }

    [Fact]
    public void OrientationCauseCarriesThroughADelayToTheLamp()
    {
        var delayed = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(),
            new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1), -.4f, 3, 0, 0, 0, 0, 1), PlacedParts.Domino(new(2), 0, (float)(Upright), 0, 0, 0, 0, 1),
                PlacedParts.Lamp(new(3), 3, 1, 0, 0, 0, 0, 1), WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("delay"), new(4), 0, 1, 0, 0, 0, 0, 1)),
            Connections: new(new WorkshopConnection(new(2), new PortId("ActivationOut"), new(4), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation),
                new WorkshopConnection(new(4), new PortId("ActivationOut"), new(3), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation)));
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, delayed, new(1, 2));
        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, delayed);
        var sensor = scene.OrientationSensors[0];
        var fired = new OrientationSensorRead(sensor.Id, new(2), ColliderOf(delayed, scene, new(2)), OrientationSensorPhase.Fired, 11, 0f);
        var counting = ActivationTestTicks.Advance(network, scene, new(network.Clear(), network.ClearTimers(), network.ClearMemory()), [], new(3), [fired]);
        Assert.Equal(ActivationTimerPhase.Counting, counting.Timers[0].Phase);
        Assert.Equal(ActivationOccurrenceKind.Orientation, counting.Timers[0].Input.Kind);
        Assert.Equal(ActivationPhase.Clear, counting.Activations[1].Phase);
        network.ValidateRead(counting, new(3), 4, scene);
        var boundary = new SimulationTick(123);
        var scheduled = network.AdvanceScheduled(counting, boundary, scene);
        var elapsed = Assert.Single(scheduled.Deferred.ToArray());
        var inputNode = Assert.Single(network.Nodes.ToArray(), node => node.Sensor == sensor.Id);
        var wrongBody = elapsed.Cause with { Body = new(1) };
        var foreignCollider = scene.Colliders.ToArray().First(collider => collider.Body == wrongBody.Body).Id;
        var wrongCollider = elapsed.Cause with { Collider = foreignCollider };
        foreach (var (cause, reason) in new[]
        {
            (wrongBody, "Activation cause differs from the declared orientation sensor."),
            (wrongCollider, "Activation cause collider is unowned.")
        })
        {
            var input = counting.Timers[0].Input with { Cause = cause };
            var rows = Enumerable.Range(0, counting.Activations.Count).Select(i => counting.Activations[i])
                .Select(row => row.Node == inputNode.Id ? ActivationLatch.From(inputNode, input) : row).ToArray();
            var forged = counting with { Activations = new(rows), Timers = new([counting.Timers[0] with { Input = input }]) };
            Assert.Equal(reason, Assert.Throws<ArgumentException>(() => network.ValidateRead(
                forged, new(3), network.Substeps, scene)).Message);
            Assert.Equal(reason, Assert.Throws<ArgumentException>(() => network.AdvanceScheduled(forged, boundary, scene)).Message);
            var malformed = new ActivationSchedule((ActivationNetwork)network, boundary, scene, scheduled.State,
                [elapsed with { Cause = cause }]);
            Assert.Equal(reason, Assert.Throws<ArgumentException>(() =>
                network.ConsumeScheduled(malformed, [], boundary, [fired], [], default, [], [])).Message);
            Assert.Equal(elapsed, Assert.Single(scheduled.Deferred.ToArray()));
        }
        var due = network.ConsumeScheduled(scheduled, [], boundary, [fired], [], default, [], []);
        var lamp = due.Activations[1]; // nodes are ordered by id: Domino 2, Lamp 3, Delay 4
        Assert.Equal(new GpuBodyId(3), lamp.Owner);
        Assert.Equal(ActivationPhase.Latched, lamp.Phase);
        Assert.Equal(ActivationOccurrenceKind.TimerElapsed, lamp.Kind);
        Assert.Equal(sensor.Id.Value, lamp.Source.Value);
        Assert.Equal(SignalTestNodes.Only(network, new(4)), lamp.Emitter);
        Assert.Equal(123u * 4, lamp.EventOrdinal);
        network.ValidateRead(due, new(123), 4, scene);
    }

    [Fact]
    public void WiringIntoADominoRejectsAndAnyNumberOfWiredSourcesCompiles()
    {
        var intoDomino = new WorkshopConnection(new(3), new PortId("ActivationOut"), new(2), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation);
        EditRefusal.Is(WorkshopEditRejection.InvalidConnection, () => (Construction(false) with { Connections = new(intoDomino) }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        var items = new List<IWorkshopInstance>();
        for (var i = 1; i <= 8; i++) items.Add(PlacedParts.Domino(new((ulong)i), (float)(-6 + i), (float)(Upright), 0, 0, 0, 0, 1));
        items.Add(PlacedParts.Lamp(new(9), 4, 1, 0, 0, 0, 0, 1));
        var instances = new WorkshopInstances([.. items]);
        instances.Validate(RuntimeTestServices.Bundle);
        WorkshopConnection Link(int source) => new(new((ulong)source), new PortId("ActivationOut"), new(9), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation);
        var seven = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), instances, Connections: new([.. Enumerable.Range(1, 7).Select(Link)]));
        seven.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);
        Assert.Equal(9, (int)WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, seven).Clear().Count);
        Assert.Equal(8, WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, seven, new(1, 2)).OrientationSensors.Length);
        // Owner decision, 20 Oct 2026: no activation-slot limit. The ninth node (the eighth wired Domino) compiles.
        var eight = seven with { Connections = seven.Connections.With(Link(8)) };
        eight.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);
        Assert.Equal(9, (int)WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, eight).Clear().Count);
        Assert.Equal(8, WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, eight, new(1, 2)).OrientationSensors.Length);
    }
}
