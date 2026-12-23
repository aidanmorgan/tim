using CuriousContraptions.Abstractions;
using System;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Gpu;
using Godot;
using Xunit;

namespace CuriousContraptions.Tests;

[Collection<NativeSceneCollectionDefinition>]
public sealed class CounterTests(NativeSceneFixture godot)
{
    [Fact]
    public void PartRegistry_DiscoversCounterDefinitionAndConfiguresInstance()
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();

        Assert.True(registry.Definitions.ContainsKey(new PartId("counter")));
        var def = registry.Definitions[new PartId("counter")];
        Assert.Equal(new PartId("counter"), def.PartId);
        Assert.Equal("counter", def.Id);
        Assert.Equal("Counter", def.Title);
        Assert.Equal(CuriousContraptions.Abstractions.ElementCategory.Control, def.Category);
        Assert.NotNull(def.Scene);

        var part = registry.Create(new PartId("counter"));
        try
        {
            godot.Tree.Root.AddChild(part);
            Assert.NotNull(part);
            Assert.Same(def, part.Definition);
            Assert.Equal(new PartId("counter"), part.PartId);
            Assert.Equal(1.2f, part.PickRadius);

            var visual = part.FindChild("Visual", recursive: false) as Node3D;
            Assert.NotNull(visual);
            Assert.NotNull(visual.FindChild("Housing", recursive: false));
            Assert.NotNull(visual.FindChild("Foot", recursive: false));
            Assert.NotNull(visual.FindChild("Face", recursive: false));
            for (var i = 0; i < 9; i++)
            {
                Assert.NotNull(visual.FindChild($"DotLamp_{i}", recursive: false));
            }
            Assert.NotNull(visual.FindChild("Visual_Socket_ActivationIn", recursive: false));
            Assert.NotNull(visual.FindChild("Visual_Socket_ActivationOut", recursive: false));
            Assert.NotNull(visual.FindChild("Visual_Socket_PowerIn", recursive: false));
            Assert.NotNull(visual.FindChild("Visual_Socket_Supply", recursive: false));

            // Native property application boundary; committed-count behavior is covered by simulation unit tests.
            for (var i = 0; i < def.Presentation.Bindings.Count; i++)
            {
                var binding = def.Presentation.Bindings[i];
                part.ApplyDeclaredProperty(i, WorkshopDeclaredPresentation.Value(binding.Property,
                    binding.Threshold <= 3 ? binding.To : binding.From));
            }
            var lamp0 = visual.FindChild("DotLamp_0", recursive: false) as MeshInstance3D;
            var lamp4 = visual.FindChild("DotLamp_4", recursive: false) as MeshInstance3D;
            Assert.NotNull(lamp0);
            Assert.NotNull(lamp4);
            var mat0 = lamp0.MaterialOverride as StandardMaterial3D;
            var mat4 = lamp4.MaterialOverride as StandardMaterial3D;
            Assert.NotNull(mat0);
            Assert.NotNull(mat4);
            Assert.Equal(new Color("#f7cb52"), mat0.AlbedoColor);
            Assert.Equal(new Color("#556573"), mat4.AlbedoColor);

            part.ResetPhysicalVisuals();
            Assert.Equal(new Color("#556573"), ((StandardMaterial3D)lamp0.MaterialOverride).AlbedoColor);
        }
        finally
        {
            part.GetParent()?.RemoveChild(part);
            part.Free();
        }
    }

    [Fact]
    public void CounterScene_ExtractsItsSolidPartsAsCollidersAndPortLocators()
    {
        var packedScene = WorkshopResources.LoadScene("res://elements/Counter/counter.tscn");
        Assert.NotNull(packedScene);
        var instance = packedScene.Instantiate<Node3D>();
        try
        {
            var (colliders, ports) = TestBundle.SceneGeometry(instance);

            // Housing, Foot, then the parts that stand proud of the housing (visible = solid): the face panel, the nine dot lamps in
            // rows from the top left, and the three sockets outside the foot (the ActivationOut socket lies wholly inside the foot and
            // has no collider).
            Assert.Equal(15, colliders.Count);

            var housing = colliders[0];
            Assert.Equal(CuriousContraptions.Abstractions.ColliderShapeKind.Box, housing.ShapeKind);
            Assert.Equal(new MetreVector(0.825f, 0.625f, 0.325f), housing.HalfExtents);
            Assert.Equal(0f, housing.LocalPose.Translation.X);
            Assert.Equal(0f, housing.LocalPose.Translation.Y);
            Assert.Equal(0f, housing.LocalPose.Translation.Z);

            var foot = colliders[1];
            Assert.Equal(CuriousContraptions.Abstractions.ColliderShapeKind.Box, foot.ShapeKind);
            Assert.Equal(new MetreVector(0.9f, 0.08f, 0.425f), foot.HalfExtents);
            Assert.Equal(0f, foot.LocalPose.Translation.X);
            Assert.Equal(-0.72f, foot.LocalPose.Translation.Y);
            Assert.Equal(0f, foot.LocalPose.Translation.Z);

            TestBundle.AssertCollider(colliders[2], CuriousContraptions.Abstractions.ColliderShapeKind.Box, 0f, new(0.7f, 0.51f, 0.02f), new(0f, 0f, 0.35f));
            for (var lamp = 0; lamp < 9; lamp++)
                TestBundle.AssertCollider(colliders[3 + lamp], CuriousContraptions.Abstractions.ColliderShapeKind.Sphere, 0.1f, default,
                    new((lamp % 3 - 1) * 0.36f, (1 - lamp / 3) * 0.3f, 0.4f));
            TestBundle.AssertCollider(colliders[12], CuriousContraptions.Abstractions.ColliderShapeKind.Sphere, 0.075f, default, new(0f, 0.72f, 0.1f));
            TestBundle.AssertCollider(colliders[13], CuriousContraptions.Abstractions.ColliderShapeKind.Sphere, 0.075f, default, new(-0.93f, 0f, 0f));
            TestBundle.AssertCollider(colliders[14], CuriousContraptions.Abstractions.ColliderShapeKind.Sphere, 0.075f, default, new(0.93f, 0f, 0f));

            Assert.True(ports.ContainsKey("ActivationIn"));
            Assert.True(ports.ContainsKey("ActivationOut"));
            Assert.True(ports.ContainsKey("PowerIn"));
            Assert.True(ports.ContainsKey("Supply"));

            Assert.Equal(new Godot.Vector3(0, 0.72f, 0.1f), ports["ActivationIn"].Position);
            Assert.Equal(new Godot.Vector3(0, -0.72f, 0.1f), ports["ActivationOut"].Position);
            Assert.Equal(new Godot.Vector3(-0.93f, 0, 0), ports["PowerIn"].Position);
            Assert.Equal(new Godot.Vector3(0.93f, 0, 0), ports["Supply"].Position);
        }
        finally
        {
            instance.Free();
        }
    }

    [Fact]
    public void Ports_DeclareExactSocketsAndDirections()
    {
        var ports = DeclaredPorts.Current.Of(new PartId("counter")).ToArray();
        Assert.Equal(4, ports.Length);

        var actIn = ports.First(p => p.Id == new PortId("ActivationIn"));
        Assert.Equal(WorkshopConnectionDomain.Activation, actIn.Domain);
        Assert.Equal(WorkshopPortDirection.Input, actIn.Direction);

        var actOut = ports.First(p => p.Id == new PortId("ActivationOut"));
        Assert.Equal(WorkshopConnectionDomain.Activation, actOut.Domain);
        Assert.Equal(WorkshopPortDirection.Output, actOut.Direction);

        var powerIn = ports.First(p => p.Id == new PortId("PowerIn"));
        Assert.Equal(WorkshopConnectionDomain.Electrical, powerIn.Domain);
        Assert.Equal(WorkshopPortDirection.Input, powerIn.Direction);

        var supply = ports.First(p => p.Id == new PortId("Supply"));
        Assert.Equal(WorkshopConnectionDomain.Electrical, supply.Domain);
        Assert.Equal(WorkshopPortDirection.Output, supply.Direction);

        Assert.Equal(new System.Numerics.Vector3(0f, 0.72f, 0.1f), DeclaredPorts.Current.LocalPosition(new PartId("counter"), new PortId("ActivationIn")));
        Assert.Equal(new System.Numerics.Vector3(0f, -0.72f, 0.1f), DeclaredPorts.Current.LocalPosition(new PartId("counter"), new PortId("ActivationOut")));
        Assert.Equal(new System.Numerics.Vector3(-0.93f, 0f, 0f), DeclaredPorts.Current.LocalPosition(new PartId("counter"), new PortId("PowerIn")));
        Assert.Equal(new System.Numerics.Vector3(0.93f, 0f, 0f), DeclaredPorts.Current.LocalPosition(new PartId("counter"), new PortId("Supply")));
    }

    // C-Memory (D3): the target is the declared WholeNumber target_count, [1, 9], default 3 (the former placement value, so a newly
    // placed counter is unchanged). Construction validation admits 1–9 and refuses 0, -1, 10, 2.5, NaN, +Infinity and a missing target.
    [Fact]
    public void TheDeclaredTargetIsAWholeNumberFromOneToNine()
    {
        for (var t = 1; t <= 9; t++) PlacedParts.Counter(new(1), 0, 0, 0, 0, 0, 0, 1, t).Validate(RuntimeTestServices.Bundle);
        Assert.Equal(3f, InstanceParameterCollection.Defaults(new PartId("counter"))[new ParameterId("target_count")]);
        static void Refused(float target) => Assert.Throws<ArgumentException>(() => WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("counter"), new(1), 0, 0, 0, 0, 0, 0, 1,
            new([new(new("target_count"), target)])).Validate(RuntimeTestServices.Bundle));
        foreach (var target in new[] { 0f, -1f, 10f, 2.5f, float.NaN, float.PositiveInfinity }) Refused(target);
        Assert.Throws<ArgumentException>(() => (WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("counter"), new(1), 0, 0, 0, 0, 0, 0, 1) with
            { Parameters = InstanceParameterCollection.Empty }).Validate(RuntimeTestServices.Bundle));
    }

    [Fact]
    public void Connections_AcceptsValidActivationAndElectricalLinks()
    {
        var counter = PlacedParts.Counter(new(1), 0, 0, 0, 0, 0, 0, 1, 3);
        var detector = PlacedParts.Detector(new(2), -2, 0, 0, 0, 0, 0, 1);
        var lamp = PlacedParts.Lamp(new(3), 2, 0, 0, 0, 0, 0, 1);
        var battery = PlacedParts.Battery(new(4), 0, -2, 0);
        var gate = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(5), 0, 2, 0, 0, 0, 0, 1);

        var instances = new WorkshopInstances(counter, detector, lamp, battery, gate);

        var conn1 = new WorkshopConnection(detector.Id, new PortId("ActivationOut"), counter.Id, new PortId("ActivationIn"), WorkshopConnectionDomain.Activation);
        var conn2 = new WorkshopConnection(counter.Id, new PortId("ActivationOut"), lamp.Id, new PortId("ActivationIn"), WorkshopConnectionDomain.Activation);
        var conn3 = new WorkshopConnection(battery.Id, new PortId("Supply"), counter.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);
        var conn4 = new WorkshopConnection(counter.Id, new PortId("Supply"), gate.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);

        var connections = new WorkshopConnections(conn1, conn2, conn3, conn4);
        connections.Validate(RuntimeTestServices.Core.Supply, instances);

        // Invalid: Activation on electrical socket
        var invalidConn = new WorkshopConnection(detector.Id, new PortId("ActivationOut"), counter.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Activation);
        EditRefusal.Is(WorkshopEditRejection.InvalidConnection, () => new WorkshopConnections(invalidConn).Validate(RuntimeTestServices.Core.Supply, instances));
    }

    [Fact]
    public void PhysicsCompiler_CompilesCollidersAndCounterPower()
    {
        var counter = PlacedParts.Counter(new(1), 0, 0, 0, 0, 0, 0, 1, 3);
        var battery = PlacedParts.Battery(new(2), -2, 0, 0);
        var gate = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(3), 2, 0, 0, 0, 0, 0, 1);

        // Without battery connected: gate blade drag is 0
        var connNoBattery = new WorkshopConnection(counter.Id, new PortId("Supply"), gate.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);
        var constructionUnpowered = new WorkshopConstruction(
            new(1),
            WorkshopCadenceSettings.Default(),
            new([counter, battery, gate]),
            Connections: new([connNoBattery]));

        var sceneUnpowered = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, constructionUnpowered, new(1, 1));
        var bladeUnpowered = sceneUnpowered.Bodies.ToArray().First(b => b.Id == constructionUnpowered.Instances.Identities[gate.Id].Sliders[0].Body);
        Assert.Equal(0f, bladeUnpowered.LinearDrag.Value);

        // The counter's static body has its housing and foot boxes first, then the 13 proud parts (face, dot lamps, sockets)
        var counterColliders = sceneUnpowered.Colliders.ToArray().Where(c => c.Body == counter.Id).ToArray();
        Assert.Equal(15, counterColliders.Length);
        Assert.Equal(new MetreVector(0.825f, 0.625f, 0.325f), counterColliders[0].HalfExtents);
        Assert.Equal(new MetreVector(0.9f, 0.08f, 0.425f), counterColliders[1].HalfExtents);

        // With battery connected to counter PowerIn and counter Supply to gate PowerIn the gate is a switched route resolved per tick from
        // the Counter's committed contact; the blade carries no mode-encoding drag.
        var connBattery = new WorkshopConnection(battery.Id, new PortId("Supply"), counter.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);
        var constructionPowered = new WorkshopConstruction(
            new(1),
            WorkshopCadenceSettings.Default(),
            new([counter, battery, gate]),
            Connections: new([connBattery, connNoBattery]));

        var scenePowered = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, constructionPowered, new(1, 1));
        var bladePowered = scenePowered.Bodies.ToArray().First(b => b.Id == constructionPowered.Instances.Identities[gate.Id].Sliders[0].Body);
        Assert.Equal(0f, bladePowered.LinearDrag.Value);
        Assert.Contains(scenePowered.SupplyGraph.Nodes.ToArray(),node=>node.Owner==counter.Id && node.Kind==SupplyNodeKind.Contact);
        Assert.Equal(battery.Id,scenePowered.Electrical.Sources[0].Owner);
    }

    [Fact]
    public void ActivationNetwork_CountingProgression_SingleEmission_AndSaturation()
    {
        var detector = PlacedParts.Detector(new(1), -2, 0, 0, 0, 0, 0, 1);
        var counter = PlacedParts.Counter(new(2), 0, 0, 0, 0, 0, 0, 1, 3);
        var lamp = PlacedParts.Lamp(new(3), 2, 0, 0, 0, 0, 0, 1);

        var conn1 = new WorkshopConnection(detector.Id, new PortId("ActivationOut"), counter.Id, new PortId("ActivationIn"), WorkshopConnectionDomain.Activation);
        var conn2 = new WorkshopConnection(counter.Id, new PortId("ActivationOut"), lamp.Id, new PortId("ActivationIn"), WorkshopConnectionDomain.Activation);

        var construction = new WorkshopConstruction(
            new(1),
            WorkshopCadenceSettings.Default(),
            new([detector, counter, lamp, WorkshopInput.Generic(RuntimeTestServices.Bundle, new("ball"), new(10), 3, 4, 0, 0, 0, 0, 1)]),
            Connections: new([conn1, conn2]));

        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);
        var counterNode = SignalTestNodes.Only(network, counter.Id);
        var target = network.GetPulseCountTarget(counterNode);
        var counterContact = construction.Instances.Identities[counter.Id].Supply.Values.First().Node;
        var state = new ActivationCheckpoint(network.Clear(), network.ClearTimers(), network.ClearMemory());

        Assert.Equal(0U, network.Memory(state.Memory, counterNode).Count);
        Assert.Equal(3u, target);
        Assert.False(network.ContactClosed(state.Activations, state.Timers, counterContact));

        var sensorId = construction.Instances.Identities[detector.Id].Signals[new("signal")].Passage;
        var ballBodyId = new GpuBodyId(10);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var ballColliderId = scene.Colliders.ToArray().First(collider => collider.Body == ballBodyId && collider.Participation == CollisionParticipation.Enabled).Id;

        // The first receipt counts once and leaves the output clear.
        var first = Passage(1);
        state = ActivationTestTicks.Advance(network, scene, state, [], new(1), [], [first]);

        Assert.Equal(1U, network.Memory(state.Memory, counterNode).Count);
        Assert.False(network.ContactClosed(state.Activations, state.Timers, counterContact));
        var lampSlot = network.Nodes.ToArray().ToList().FindIndex(n => n.Id == construction.Instances.Identities[lamp.Id].Signals[new("signal")].Node);
        Assert.Equal(ActivationPhase.Clear, state.Activations[lampSlot].Phase);

        // An exact replay leaves the accepted input count at one.
        var cpHeld = ActivationTestTicks.Advance(network, scene, state, [], new(2), [], [first]);
        Assert.Equal(1U, network.Memory(cpHeld.Memory, counterNode).Count);
        Assert.Empty(ThresholdEmissions(cpHeld));

        state = ActivationTestTicks.Advance(network, scene, state, [], new(2), [], [Passage(2)]);

        Assert.Equal(2U, network.Memory(state.Memory, counterNode).Count);
        Assert.False(network.ContactClosed(state.Activations, state.Timers, counterContact));

        state = ActivationTestTicks.Advance(network, scene, state, [], new(target), [], [Passage(target)]);

        Assert.Equal(target, network.Memory(state.Memory, counterNode).Count);
        Assert.True(network.ContactClosed(state.Activations, state.Timers, counterContact));

        var threshold = Assert.Single(ThresholdEmissions(state));
        Assert.Equal(target, threshold.Count);
        Assert.Equal(ActivationPhase.Latched, state.Activations[lampSlot].Phase);
        Assert.Equal(threshold.Occurrence, state.Activations[lampSlot].Occurrence);

        const uint extraPassages = 20;
        var acceptedPulses = target + extraPassages;
        for (var sequence = target + 1; sequence <= acceptedPulses; sequence++)
        {
            state = ActivationTestTicks.Advance(network, scene, state, [], new(sequence), [], [Passage(sequence)]);
            Assert.Empty(ThresholdEmissions(state));
        }

        // Reached memory stays between the authored target and the number of accepted pulses.
        Assert.InRange(network.Memory(state.Memory, counterNode).Count, target, acceptedPulses);
        Assert.True(network.ContactClosed(state.Activations, state.Timers, counterContact));
        Assert.Equal(ActivationPhase.Latched, state.Activations[lampSlot].Phase);
        Assert.Equal(threshold.Occurrence, state.Activations[lampSlot].Occurrence);

        // Ordinary Reset clears both the reached memory and the latched output.
        state = new(network.Clear(), network.ClearTimers(), network.ClearMemory());
        Assert.Equal(0U, network.Memory(state.Memory, counterNode).Count);
        Assert.False(network.ContactClosed(state.Activations, state.Timers, counterContact));
        Assert.Equal(ActivationPhase.Clear, state.Activations[lampSlot].Phase);

        for (uint sequence = 1; sequence < target; sequence++)
        {
            state = ActivationTestTicks.Advance(network, scene, state, [], new(sequence), [], [Passage(sequence)]);
            Assert.Empty(ThresholdEmissions(state));
        }
        Assert.Equal(ActivationPhase.Clear, state.Activations[lampSlot].Phase);

        state = ActivationTestTicks.Advance(network, scene, state, [], new(target), [], [Passage(target)]);
        var freshThreshold = Assert.Single(ThresholdEmissions(state));
        Assert.Equal(target, freshThreshold.Count);
        Assert.Equal(target, network.Memory(state.Memory, counterNode).Count);
        Assert.True(network.ContactClosed(state.Activations, state.Timers, counterContact));
        Assert.Equal(ActivationPhase.Latched, state.Activations[lampSlot].Phase);
        Assert.Equal(freshThreshold.Occurrence, state.Activations[lampSlot].Occurrence);

        PassageSensorRead Passage(uint sequence) =>
            new(sensorId, detector.Id, ballBodyId, ballColliderId, PassageSensorPhase.Fired, sequence, 0f, new(2f), new(sequence));

        IEnumerable<ActivationTransition> ThresholdEmissions(ActivationCheckpoint checkpoint) =>
            Enumerable.Range(0, checkpoint.Transitions.Count).Select(index => checkpoint.Transitions[index])
                .Where(transition => transition.Kind == ActivationTransitionKind.Emitted &&
                    transition.Node == counterNode &&
                    transition.Occurrence.Kind == ActivationOccurrenceKind.ThresholdReached);
    }

    // Story 9R.1 D3: the count is committed discrete state. A candidate's count is visible only in its own checkpoint, so a
    // superseded (discarded) candidate cannot advance the committed count, and admission (Reset) starts from 0.
    [Fact]
    public void CounterCount_LivesInTheCommittedCheckpoint_SupersededCandidateLeavesItUnchanged_AndResetClearsIt()
    {
        var detector = PlacedParts.Detector(new(1), -2, 0, 0, 0, 0, 0, 1);
        var counter = PlacedParts.Counter(new(2), 0, 0, 0, 0, 0, 0, 1, 3);
        var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new([detector, counter,
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new("ball"), new(10), 3, 4, 0, 0, 0, 0, 1)]),
            Connections: new([new WorkshopConnection(detector.Id, new PortId("ActivationOut"), counter.Id, new PortId("ActivationIn"),
                WorkshopConnectionDomain.Activation)]));
        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);
        var counterContact = construction.Instances.Identities[counter.Id].Supply.Values.First().Node;
        var sensor = construction.Instances.Identities[detector.Id].Signals[new("signal")].Passage;
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var ballCollider = scene.Colliders.ToArray().First(collider => collider.Body == new GpuBodyId(10) && collider.Participation == CollisionParticipation.Enabled).Id;
        PassageSensorRead Pass(uint ordinal) => new(sensor, detector.Id, new(10), ballCollider, PassageSensorPhase.Fired, ordinal, 0f, new(2f), new(ordinal / 4));

        var committed = ActivationTestTicks.Advance(network, scene, new(network.Clear(), network.ClearTimers(), network.ClearMemory()), [], new(1), [], [Pass(4)]);
        committed = ActivationTestTicks.Advance(network, scene, committed, [], new(2), [], [Pass(8)]);
        var row = network.Memory(committed.Memory, SignalTestNodes.Only(network, counter.Id));
        Assert.Equal(2U, row.Count); // target - 1
        Assert.Equal(new ActivationTime(8,0f), row.Last);
        Assert.Equal(ActivationNodeKind.PulseCount, row.Kind);

        // A candidate that counts the third passage is superseded: the committed checkpoint still holds count 2.
        var superseded = ActivationTestTicks.Advance(network, scene, committed, [], new(3), [], [Pass(12)]);
        Assert.Equal(3U, network.Memory(superseded.Memory, SignalTestNodes.Only(network, counter.Id)).Count);
        Assert.Equal(2U, network.Memory(committed.Memory, SignalTestNodes.Only(network, counter.Id)).Count);
        var retried = ActivationTestTicks.Advance(network, scene, committed, [], new(3), [], [Pass(12)]);
        Assert.Equal(3U, network.Memory(retried.Memory, SignalTestNodes.Only(network, counter.Id)).Count);
        Assert.True(network.ContactClosed(retried.Activations, network.ClearTimers(), counterContact));

        // Admission (Reset) recompiles the network and clears the row: count 0, no last input, contact open.
        var reset = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);
        var cleared = network.Memory(reset.ClearMemory(), SignalTestNodes.Only(network, counter.Id));
        Assert.Equal(ActivationMemory.Clear(reset.Nodes.ToArray().Single(node => node.Owner == counter.Id)), cleared);
        Assert.Equal(0U, cleared.Count);
        Assert.False(reset.ContactClosed(reset.Clear(), reset.ClearTimers(), counterContact));

        // A checkpoint without the counter's row is rejected rather than counted from an implicit zero.
        Assert.Throws<ArgumentException>(() => ActivationTestTicks.Advance(network, scene, committed with { Memory = default }, [], new(3), [], [Pass(12)]));
    }

    // C-Memory: the counter crosses the wire as its generic instance; the target is its declared parameter, decoded as written.
    [Theory]
    [InlineData(7)]
    [InlineData(5)]
    public void WorkshopWireFlatBuffers_SerializesAndDeserializesCounter(int target)
    {
        var counter = PlacedParts.Counter(new(10), 0.1f, 3.2f, -0.3f, 0, 0, 0, 1, target);
        var construction = new WorkshopConstruction(new ConstructionRevision(1), WorkshopCadenceSettings.Default(), new([counter]));
        var cmd = new WorkshopCommand(new(1), WorkshopCommandKind.Construct, new(0), new(1), CompiledSceneFixture.Compile(construction), Session: new(1, 2), Cadence: new(1), Projection: new(1));
        var bytes = WorkshopWireFlatBuffers.EncodeCommand(cmd);
        var decodedCmd = WorkshopWireFlatBuffers.DecodeCommand(bytes);
        Assert.NotNull(decodedCmd.Scene);
        var decoded = decodedCmd.Scene;
        var node = Assert.Single(decoded.Activation.Nodes.ToArray());
        Assert.Equal(counter.Id, node.Owner);
        Assert.Equal(ActivationNodeKind.PulseCount, node.Kind);
        Assert.Equal((uint)target, node.TargetCount);
    }

    [Fact]
    public void WorkbenchCapacity_ValidatesCounterFootprint()
    {
        var counter = PlacedParts.Counter(new(1), 0, 0, 0, 0, 0, 0, 1, 3);
        IWorkshopInstance[] instances = [counter];
        new WorkshopInstances([.. instances]).Validate(RuntimeTestServices.Bundle);

        // Story 9R.5b: the compiled scene is the footprint authority; the workbench plane adds one static body and collider.
        var world = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new WorkshopConstruction(new ConstructionRevision(1), WorkshopCadenceSettings.Default(),
            new WorkshopInstances(counter)), new(1, 2)).World;
        Assert.Equal(1 + 1, world.Bodies);
        Assert.Equal(0, world.Dynamic);
        Assert.Equal(15 + 1, world.Colliders);
        Assert.Equal(0, world.Triggers);
        Assert.Equal(0, world.ContactWorks);
        Assert.Equal(0, world.ElectricalSources);
        Assert.Equal(0, world.Prismatics);
    }
}
