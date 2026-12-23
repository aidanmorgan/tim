using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using System.Buffers.Binary;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

public sealed class ContactActivationTests
{
    private static WorkshopConstruction Construction() => new(new(1), WorkshopCadenceSettings.Default(),
        new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1), 0, 3, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(2), 0, 1, 0, 0, 0, 0, 1),
            PlacedParts.Lamp(new(3), 3, 1, 0, 0, 0, 0, 1)));

    private static ActivationCheckpoint Consume(IActivationProgram network, IPhysicsSceneDeclaration scene, ActivationCheckpoint prior, ContactTriggerRead[] events)
    {
        var tick = events.Length == 0 ? 1UL : events.Max(e => new ActivationTime(e.EventOrdinal,(float)e.EventPhase).CeilingTick(4));
        return ActivationTestTicks.Advance(network, scene, prior, events, new(tick), []);
    }
    private static ActivationCheckpoint Clear(IActivationProgram network) =>
        new(network.Clear(), network.ClearTimers(), network.ClearMemory());

    [Fact]
    public void CompilerKeepsEverySwitchColliderAsDrawnWithTheInheritedStaticMaterial()
    {
        var construction = Construction();
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var colliders = scene.Colliders.ToArray().Where(c => c.Body == new GpuBodyId(2)).ToArray();
        // The base and the button, then (elements-visible-solid) the two terminal spheres and the activation socket sphere.
        Assert.Equal(5, colliders.Length);
        Assert.Equal(CuriousContraptions.Abstractions.ColliderShapeKind.Box, colliders[0].Shape);
        Assert.Equal(new MetreVector(0f, -.15f, 0f), colliders[0].Pose.Translation);
        Assert.Equal(new MetreVector(.55f, .125f, .5f), colliders[0].HalfExtents);
        // The drawn button (elements-visible-solid): a cylinder of radius 0.38 and height 0.18 at y 0.06, axis local +Y.
        Assert.Equal(CuriousContraptions.Abstractions.ColliderShapeKind.Cylinder, colliders[1].Shape);
        Assert.Equal(new MetreVector(0f, .06f, 0f), colliders[1].Pose.Translation);
        Assert.Equal((.38f, new MetreVector(0f, .09f, 0f)), (colliders[1].Radius.Value, colliders[1].HalfExtents));
        // The terminals (spheres r 0.08 at x ∓0.58) and the ActivationOut socket (sphere r 0.09 at (0.45, 0, 0.4)), as drawn.
        Assert.Equal([(CuriousContraptions.Abstractions.ColliderShapeKind.Sphere, new MetreVector(-.58f, 0f, 0f), .08f), (CuriousContraptions.Abstractions.ColliderShapeKind.Sphere, new MetreVector(.58f, 0f, 0f), .08f),
                (CuriousContraptions.Abstractions.ColliderShapeKind.Sphere, new MetreVector(.45f, 0f, .4f), .09f)],
            colliders[2..].Select(c => (c.Shape, c.Pose.Translation, c.Radius.Value)));
        // Every collider of the switch takes the inherited static material.
        Assert.All(colliders, collider =>
        {
            var material = scene.Materials.ToArray().Single(m => m.Id == collider.Material);
            Assert.Equal((new Restitution(1f), new LinearSpeed(.1f), new FrictionCoefficient(.3f)),
                (material.Restitution, material.BounceThreshold, material.Friction));
        });
        var trigger = Assert.Single(scene.Triggers.ToArray());
        Assert.Equal(new GpuBodyId(2), trigger.Owner);
        Assert.Equal(new BodyTargetSet(BodyTargetKind.AllDynamic, default), trigger.Targets);
        Assert.True(trigger.Targets.Contains(new(1), scene.Bodies.ToArray().Single(body => body.Id == new GpuBodyId(1)).Payload));
        Assert.Equal(new ContactSpeed(.8f), trigger.Threshold);
        // The lamp's base box, bulb sphere and stem cylinder (elements-visible-solid).
        Assert.Equal(3, scene.Colliders.ToArray().Count(c => c.Body == new GpuBodyId(3)));
    }

    [Fact]
    public void TriggerHeaderDeclarationsPaddingAndReservedFieldsReject()
    {
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Construction(), new(1, 2));
        var bytes = PhysicsGpuAbi.Admission(scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        PhysicsGpuAbi.ValidateCandidate(bytes, bytes, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        Assert.Equal(0u, PhysicsGpuAbi.ReadTrigger(bytes, 0).OccurrenceCount);
        // Story 9R.5b: the trigger table is exactly its population, so there is no unused trigger slot to corrupt.
        var trigger = scene.World.TriggerOffset(0);
        foreach (var offset in new[] { PhysicsGpuAbi.HeaderTriggerCountOffset, trigger, trigger + 16,
            trigger + 18, trigger + 36, trigger + 48 })
        {
            var changed = (byte[])bytes.Clone(); changed[offset] ^= 128;
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(changed, bytes, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        }
        var old = (byte[])bytes.Clone(); BinaryPrimitives.WriteUInt32LittleEndian(old, 4);
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadFailure(old));
    }

    [Fact]
    public void TriggerRequiresAnAdmittedOwnerADynamicTargetAndUniqueOwnership()
    {
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Construction(), new(1, 2));
        var trigger = scene.Triggers[0];
        foreach (var invalid in new[]
        {
            trigger with { Owner = new(1), Targets = new(BodyTargetKind.NamedBody, trigger.Owner) },
            trigger with { Owner = new(99) }, trigger with { Targets = new(BodyTargetKind.NamedBody, trigger.Owner) },
            trigger with { Threshold = new(float.NaN) }, trigger with { Threshold = new(-1f) }
        })
            Assert.Throws<ArgumentException>(() => new PhysicsSceneDeclaration(scene.Document, scene.NextIdentity,
                scene.Bodies, scene.Colliders, scene.Materials, scene.Sensors, scene.Guides, new[] { invalid }));
        Assert.Throws<ArgumentException>(() => new PhysicsSceneDeclaration(scene.Document, scene.NextIdentity,
            scene.Bodies, scene.Colliders, scene.Materials, scene.Sensors, scene.Guides, new[] { trigger, trigger }));
    }

    private static (IActivationProgram Network, IPhysicsSceneDeclaration Scene, ContactTriggerRead Event) Activation(bool connected = true)
    {
        var construction = Construction();
        if (connected) construction = construction with { Connections = new(new WorkshopConnection(new(2),
            new PortId("ActivationOut"), new(3), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation)) };
        var source = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var collider = source.Colliders.ToArray().First(c => c.Body == new GpuBodyId(2));
        return (WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction), source, new(source.Triggers[0].Id, new(2), new(1),
            1, collider.Id, 10, 0f, new(.8f)));
    }

    [Fact]
    public void CommittedContactLatchesSourceAndDeclaredTargetOnceWithoutMutatingPriorCheckpoint()
    {
        var (network, admitted, impact) = Activation(); var clear = Clear(network);
        var candidate = Consume(network, admitted, clear, new[] { impact });
        Assert.Equal(ActivationPhase.Clear, clear.Activations[0].Phase);
        Assert.Equal(ActivationPhase.Clear, clear.Activations[1].Phase);
        Assert.Equal(ActivationPhase.Latched, candidate.Activations[0].Phase);
        Assert.Equal(ActivationPhase.Latched, candidate.Activations[1].Phase);
        Assert.Equal(impact.Collider, candidate.Activations[1].Collider);
        Assert.Equal(impact.Id.Value, candidate.Activations[1].Source.Value);
        var replay = Consume(network, admitted, candidate, new[] { impact });
        Assert.Equal(candidate.Activations[0], replay.Activations[0]); Assert.Equal(candidate.Activations[1], replay.Activations[1]);
        var bounced = Consume(network, admitted, candidate, new[] { impact with { EventOrdinal = 20, ApproachSpeed = new(2f) } });
        Assert.Equal(candidate.Activations[0], bounced.Activations[0]); Assert.Equal(candidate.Activations[1], bounced.Activations[1]);
        var reset = Clear(network);
        Assert.Equal(clear.Activations[0], reset.Activations[0]); Assert.Equal(clear.Activations[1], reset.Activations[1]);
    }

    [Fact]
    public void DisconnectedAndAbsentContactCannotActivateLamp()
    {
        var (network, admitted, impact) = Activation(false); var clear = Clear(network);
        var absent = impact with { OccurrenceCount = 0, Collider = default, EventOrdinal = 0,
            EventPhase = 0f, ApproachSpeed = new(0f) };
        Assert.Equal(ActivationPhase.Clear, Consume(network, admitted, clear, new[] { absent }).Activations[0].Phase);
        var candidate = Consume(network, admitted, clear, new[] { impact });
        Assert.Equal(ActivationPhase.Latched, candidate.Activations[0].Phase);
        Assert.Equal(ActivationPhase.Clear, candidate.Activations[1].Phase);
    }

    [Fact]
    public void InvalidOrStaleOccurrenceDiscardsWholeLogicalCandidate()
    {
        var (network, admitted, impact) = Activation(); var clear = Clear(network);
        const string origin = "Activation cause differs from the declared contact.";
        void Refuses(string reason, ActivationCheckpoint prior, params ContactTriggerRead[] events) =>
            Assert.Equal(reason, Assert.Throws<ArgumentException>(() => Consume(network, admitted, prior, events)).Message);
        Refuses("Duplicate contact occurrence batch.", clear, impact, impact with { Owner = new(3) });
        Refuses("Unowned contact occurrence.", clear, impact with { Id = new(99) });
        Refuses(origin, clear, impact with { Owner = new(3) });
        Refuses(origin, clear, impact with { Target = impact.Owner });
        Refuses(origin, clear, impact with { ApproachSpeed = new(.5f) });
        var foreign = admitted.Colliders.ToArray().First(collider => collider.Body == impact.Target).Id;
        Refuses("Activation cause collider is unowned.", clear, impact with { Collider = foreign });
        Assert.Equal(ActivationPhase.Clear, clear.Activations[0].Phase);
        Assert.Equal(ActivationPhase.Clear, clear.Activations[1].Phase);
        var committed = Consume(network, admitted, clear, [impact]);
        Refuses("Stale or changed occurrence.", committed, impact with { EventOrdinal = impact.EventOrdinal - 1, Owner = new(3) });
        Refuses("Stale or changed occurrence.", committed, impact with { Collider = foreign });
        Refuses("Activation cause collider is unowned.", committed, impact with { EventOrdinal = impact.EventOrdinal + 1, Collider = foreign });
        Refuses(origin, committed, impact with { Owner = new(3) });
        Assert.Equal(impact.Collider, committed.Activations[0].Collider);
        Assert.Equal(committed.Activations[1], Consume(network, admitted, committed, [impact]).Activations[1]);
    }

    [Fact]
    public void ReadContractRejectsWrongIdentityRouteInitialAndFutureActivation()
    {
        var construction = Construction() with { Connections = new(new WorkshopConnection(new(2), new PortId("ActivationOut"),
            new(3), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation)) };
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var (network, admitted, impact) = Activation();
        var active = Consume(network, admitted, Clear(network), new[] { impact });
        network.ValidateRead(active, new(3), 4, scene);
        network.ValidateRead(Clear(network), new(0), 4, scene);
        Assert.Throws<ArgumentException>(() => network.ValidateRead(active, new(0), 4, scene));
        Assert.Throws<ArgumentException>(() => network.ValidateRead(active, new(2), 4, scene));
        foreach (var changed in new[]
        {
            active.Activations[0] with { Node = new(1) }, active.Activations[0] with { Owner = new(99) },
            active.Activations[0] with { Collider = new(99) }, active.Activations[0] with { Source = new(99) },
            active.Activations[0] with { Body = new(99) }, active.Activations[0] with { ApproachSpeed = new(.5f) }
        }) Assert.Throws<ArgumentException>(() => network.ValidateRead(active with { Activations = new([changed, active.Activations[1]]) }, new(3), 4, scene));
        var disconnected = Activation(false).Network;
        Assert.Throws<ArgumentException>(() => disconnected.ValidateRead(active, new(3), 4, scene));
        Assert.Throws<ArgumentException>(() => network.ValidateRead(active with { Activations = new([active.Activations[0], network.Clear()[1]]) }, new(3), 4, scene));
    }


    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    public async Task RealImpactAndMissDisconnectedControlsRestoreExactly(bool connected, bool miss, bool lampOn)
    {
        var construction = Construction() with { Revision = new(2), Instances = new(
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1), miss ? 2 : 0, 3, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(2), 0, 1, 0, 0, 0, 0, 1,
                new([new(new ParameterId("trigger_threshold"), 1.234567f)])),
            PlacedParts.Lamp(new(3), 3, 1, 0, 0, 0, 0, 1)) };
        if (connected) construction = construction with { Connections = new(new WorkshopConnection(new(2),
            new PortId("ActivationOut"), new(3), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation)) };
        var saved = new WorkshopSavedConstruction(construction, new(4));
        var bytes = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved);
        var loaded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, bytes);
        Assert.Equal(saved, loaded);
        Assert.Equal(loaded, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, loaded)));
        var (built, reads, reset, _) = await WorkshopIntegrationHarness.ObserveReset(loaded.Construction, 120);
        Assert.Equal(lampOn, reads.Any(read => read.Activations[1].Phase == ActivationPhase.Latched));
        Assert.Equal(!miss, reads.Any(read => read.Activations[0].Phase == ActivationPhase.Latched));
        var latched = reads.Where(read => read.Activations[0].Phase == ActivationPhase.Latched).ToArray();
        if (latched.Length > 0) Assert.All(latched, read => Assert.Equal(latched[0].Activations[0], read.Activations[0]));
        Assert.Equal(built.Activations[0], reset.Activations[0]);
        Assert.Equal(built.Activations[1], reset.Activations[1]);
    }

    [Fact]
    public void NonzeroReservedHeaderRejectsUnsupportedStatesBeforeWorkerMutation()
    {
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Construction(), new(1, 2));
        var bytes = PhysicsGpuAbi.Admission(scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        foreach (var tag in new[] { 1u, uint.MaxValue })
        {
            var old = (byte[])bytes.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(old.AsSpan(PhysicsGpuAbi.HeaderReservedOffset), tag);
            var candidate = (byte[])bytes.Clone();
            var engine = new CuriousContraptions.Simulation.WorkshopPhysicsEngine();
            var initial = PhysicsGpuAbi.ValidateCandidate(bytes, bytes, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);

            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadTrigger(old, 0));
            Assert.Throws<ArgumentException>(() => engine.Advance(old, candidate, new([], []), PhysicsInteractionSnapshot.Empty));
            var unchanged = PhysicsGpuAbi.ValidateCandidate(candidate, bytes, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
            Assert.Equal(initial.Bodies.Count, unchanged.Bodies.Count);
            for (var i = 0; i < initial.Bodies.Count; i++)
                Assert.Equal(initial.Bodies[i], unchanged.Bodies[i]);
            Assert.Equal(PhysicsGpuAbi.ReadTrigger(bytes, 0), PhysicsGpuAbi.ReadTrigger(candidate, 0));
            var interactions = engine.Advance(bytes, candidate, new([], []), PhysicsInteractionSnapshot.Empty);
            var advanced = PhysicsGpuAbi.ValidateCandidate(candidate, bytes, new(1), interactions, PhysicsInteractionSnapshot.Empty);
            Assert.Equal(initial.Bodies.Count, advanced.Bodies.Count);
            Assert.Equal(initial.Bodies[0].Body.Id, advanced.Bodies[0].Body.Id);
            Assert.True(advanced.Bodies[0].Body.Velocity.Y < initial.Bodies[0].Body.Velocity.Y);
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(old, bytes, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        }
        foreach (var padding in new[] { PhysicsGpuAbi.TriggerThresholdPaddingOffset, PhysicsGpuAbi.TriggerNamedPaddingOffset, PhysicsGpuAbi.TriggerPaddingOffset })
        {
            var invalid = (byte[])bytes.Clone(); invalid[scene.World.TriggerOffset(0) + padding] = 1;
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadTrigger(invalid, 0));
        }
    }

    [Fact]
    public void ActualBaseBoxContactUsesInclusiveNonHalfThresholdAndExactReportedSpeed()
    {
        const float threshold = 1.234567f;
        Assert.True(TestPrecision.NeedsMoreThanElevenSignificantBits(threshold));
        foreach (var speed in new[] { MathF.BitDecrement(threshold), threshold, MathF.BitIncrement(threshold) })
        {
            var trigger = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(2), 0, 1, 0, 0, 0, 0, 1,
                new([new(new ParameterId("trigger_threshold"), threshold)]));
            var construction = Construction() with { Instances = new(
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1), -.88f, .85f, 0, 0, 0, 0, 1), trigger,
                PlacedParts.Lamp(new(3), 3, 1, 0, 0, 0, 0, 1),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(4), 6, 3, 0, 0, 0, 0, 1)),
                Connections = new(new WorkshopConnection(new(2), new PortId("ActivationOut"), new(3), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation)) };
            var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
            Assert.Equal(threshold, Assert.Single(scene.Triggers.ToArray()).Threshold.Value);
            var bytes = PhysicsGpuAbi.Admission(scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
            var body = scene.World.BodyOffset(scene.Layout.GetBodySlot(new(1)));
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(body + PhysicsGpuAbi.BodyVelocityOffset), speed);
            bytes.AsSpan(body + PhysicsGpuAbi.BodyGravityOffset, 6).Clear();
            bytes.AsSpan(body + PhysicsGpuAbi.BodyDragOffset, 2).Clear();
            ContactTriggerRead observed = default;
            WorkshopPhysicsEngineTests.StepWorld(bytes, 1, (_, world, _) =>
            {
                observed = PhysicsGpuAbi.ReadTrigger(world, 0);
                if (speed == threshold) AssertRawTriggerTargets(world, scene);
            });
            Assert.Equal(speed >= threshold ? 1u : 0u, observed.OccurrenceCount);
            if (observed.OccurrenceCount == 0) continue;
            Assert.Equal(speed, observed.ApproachSpeed.Value);
            Assert.Equal(scene.Colliders.ToArray().First(row => row.Body == new GpuBodyId(2)).Id, observed.Collider);
            var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);
            var active = Consume(network, scene, Clear(network), [observed]);
            Assert.Equal(ActivationPhase.Latched, active.Activations[1].Phase);
            Assert.Equal(speed, active.Activations[1].ApproachSpeed.Value);
            network.ValidateRead(active, new(1), 4, scene);
            if (speed == threshold) AssertInstalledImpactCollider(network, scene, observed, active);
        }
    }

    private static void AssertInstalledImpactCollider(IActivationProgram network, IPhysicsSceneDeclaration scene,
        ContactTriggerRead observed, ActivationCheckpoint active)
    {
        var colliders = scene.Colliders.ToArray();
        var index = scene.Layout.GetColliderSlot(observed.Collider);
        Assert.Equal((observed.Owner, CollisionParticipation.Enabled), (colliders[index].Body, colliders[index].Participation));
        colliders[index] = colliders[index] with { Participation = CollisionParticipation.Disabled };
        var disabled = new PhysicsSceneDeclaration(scene.Document, scene.NextIdentity, scene.Bodies, colliders,
            scene.Materials, scene.Sensors, scene.Guides, scene.Triggers);
        const string reason = "Activation cause collider is unowned.";
        Assert.Equal(reason, Assert.Throws<ArgumentException>(() => Consume(network, disabled, Clear(network), [observed])).Message);
        Assert.Equal(reason, Assert.Throws<ArgumentException>(() => network.ValidateRead(active, new(1), 4, disabled)).Message);
        network.ValidateRead(Consume(network, scene, Clear(network), [observed]), new(1), 4, scene);
    }

    private static void AssertRawTriggerTargets(byte[] world, IPhysicsSceneDeclaration scene)
    {
        var layout = PhysicsGpuAbi.Layout(world);
        var trigger = layout.TriggerOffset(0);
        var observed = PhysicsGpuAbi.ReadTrigger(world, 0);
        Assert.Equal(1u, observed.OccurrenceCount);
        Assert.Equal(new GpuBodyId(1), observed.Target);
        var unsupportedKind = world.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(unsupportedKind.AsSpan(trigger + PhysicsGpuAbi.TriggerTargetKindOffset),
            (uint)BodyTargetKind.AllPayloads);
        Assert.Equal("Invalid contact trigger declaration or padding.",
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadTrigger(unsupportedKind, 0)).Message);

        var named = world.ToArray();
        var otherTarget = Assert.Single(scene.Bodies.ToArray(), body => body.Id == new GpuBodyId(4));
        Assert.Equal(RigidMotionKind.Dynamic, otherTarget.Motion);
        BinaryPrimitives.WriteUInt32LittleEndian(named.AsSpan(trigger + PhysicsGpuAbi.TriggerTargetKindOffset), (uint)BodyTargetKind.NamedBody);
        BinaryPrimitives.WriteUInt32LittleEndian(named.AsSpan(trigger + PhysicsGpuAbi.TriggerNamedTargetOffset),
            (uint)scene.Layout.GetBodySlot(otherTarget.Id));
        Assert.Equal("Invalid qualifying impact identity, time or normal speed.",
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadTrigger(named, 0)).Message);
        BinaryPrimitives.WriteUInt32LittleEndian(named.AsSpan(trigger + PhysicsGpuAbi.TriggerNamedTargetOffset),
            (uint)scene.Layout.GetBodySlot(observed.Target));
        Assert.Equal(observed, PhysicsGpuAbi.ReadTrigger(named, 0));

        var collider = scene.Layout.GetColliderSlot(observed.Collider);
        var offset = layout.ColliderOffset(collider);
        var invalidCollider = world.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(invalidCollider.AsSpan(offset + PhysicsGpuAbi.ColliderParticipationOffset),
            (uint)CollisionParticipation.Disabled);
        Assert.Equal("Invalid qualifying impact identity, time or normal speed.",
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadTrigger(invalidCollider, 0)).Message);
        Assert.Equal((uint)CollisionParticipation.Enabled, BinaryPrimitives.ReadUInt32LittleEndian(world.AsSpan(offset + PhysicsGpuAbi.ColliderParticipationOffset)));
        var wideParticipation = world.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(wideParticipation.AsSpan(offset + PhysicsGpuAbi.ColliderParticipationOffset), 0x100u);
        Assert.Equal("Invalid qualifying impact identity, time or normal speed.",
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadTrigger(wideParticipation, 0)).Message);

        var missingHandle = world.ToArray();
        BinaryPrimitives.WriteUInt64LittleEndian(missingHandle.AsSpan(offset + PhysicsGpuAbi.RecordIdentityOffset), 0);
        Assert.Equal("Invalid qualifying impact identity, time or normal speed.",
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadTrigger(missingHandle, 0)).Message);
        var foreignOwner = world.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(foreignOwner.AsSpan(offset + PhysicsGpuAbi.ColliderBodyOffset),
            (uint)scene.Layout.GetBodySlot(observed.Target));
        Assert.Equal("Invalid qualifying impact identity, time or normal speed.",
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadTrigger(foreignOwner, 0)).Message);

        var malformed = world.ToArray();
        var targetOffset = layout.BodyOffset(scene.Layout.GetBodySlot(observed.Target));
        BinaryPrimitives.WriteUInt32LittleEndian(malformed.AsSpan(targetOffset + PhysicsGpuAbi.BodyPayloadOffset),
            0x100u | (uint)PayloadPolicy.CaptureTarget);
        Assert.Equal("Undefined body payload policy.", Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadTrigger(malformed, 0)).Message);
        BinaryPrimitives.WriteSingleLittleEndian(malformed.AsSpan(trigger + PhysicsGpuAbi.TriggerApproachOffset), float.NaN);
        Assert.Equal("Invalid qualifying impact identity, time or normal speed.",
            Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadTrigger(malformed, 0)).Message);
    }

    [Fact]
    public void PhysicalAdmissionRejectsForgedTriggerOwnerWithoutChangingCommittedState()
    {
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Construction(), new(1, 2));
        var committed = PhysicsGpuAbi.Admission(scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        var before = PhysicsGpuAbi.ReadTrigger(committed, 0);
        var candidate = (byte[])committed.Clone();
        // TriggerOwner is a physical body slot. Forge a different, existing body.
        BinaryPrimitives.WriteUInt32LittleEndian(candidate.AsSpan(scene.World.TriggerOffset(0) + PhysicsGpuAbi.TriggerOwnerOffset), 0);
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ValidateCandidate(candidate, committed, new(0),
            PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty));
        Assert.Equal(before, PhysicsGpuAbi.ReadTrigger(committed, 0));
        PhysicsGpuAbi.ValidateCandidate(committed, committed, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
    }
}
