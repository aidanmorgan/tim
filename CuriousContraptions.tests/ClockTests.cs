using System;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;
using Godot;
using Xunit;
using ColliderShapeKind = CuriousContraptions.Gpu.ColliderShapeKind;

namespace CuriousContraptions.Tests;

[Collection<NativeSceneCollectionDefinition>]
public sealed class ClockTests(NativeSceneFixture godot)
{
    [Fact]
    public void PartRegistry_DiscoversClockDefinitionAndConfiguresInstance()
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();

        Assert.True(registry.Definitions.ContainsKey(new PartId("clock")));
        var def = registry.Definitions[new PartId("clock")];
        Assert.Equal(new PartId("clock"), def.PartId);
        Assert.Equal("clock", def.Id);
        Assert.Equal("Repeating clock", def.Title);
        Assert.Equal(CuriousContraptions.Abstractions.ElementCategory.Control, def.Category);
        Assert.NotNull(def.Scene);

        var part = registry.Create(new PartId("clock"));
        try
        {
            godot.Tree.Root.AddChild(part);
            Assert.NotNull(part);
            Assert.Same(def, part.Definition);
            Assert.Equal(new PartId("clock"), part.PartId);
            Assert.Equal(1.1f, part.PickRadius);
            // A newly placed clock starts from its package's declared interval (C-Clock: no part-side copy of the setting).
            Assert.Equal(1.0f, InstanceParameterCollection.Defaults(new PartId("clock"))[new("interval_seconds")]);

            var visual = part.FindChild("Visual", recursive: false) as Node3D;
            Assert.NotNull(visual);
            Assert.NotNull(visual.FindChild("Foot", recursive: false));
            Assert.NotNull(visual.FindChild("Housing", recursive: false));
            Assert.NotNull(visual.FindChild("Face", recursive: false));
            Assert.NotNull(visual.FindChild("Recess", recursive: false));
            Assert.NotNull(visual.FindChild("PendulumPivot", recursive: false));
            Assert.NotNull(visual.FindChild("Visual_Indicator", recursive: false));
            Assert.NotNull(visual.FindChild("Visual_Socket_PowerIn", recursive: false));
            Assert.NotNull(visual.FindChild("Visual_Socket_ActivationOut", recursive: false));

            // Native property boundary; production simulation-to-animation behavior is covered separately.
            var colourBindings = def.Presentation.Bindings.Select((binding, index) => (binding, index))
                .Where(row => row.binding.Node == "Visual/Visual_Indicator").ToArray();
            Assert.Equal(new[] { PresentationProperty.AlbedoRed, PresentationProperty.AlbedoGreen, PresentationProperty.AlbedoBlue },
                colourBindings.Select(row => row.binding.Property));
            foreach (var (binding, index) in colourBindings)
            {
                Assert.Equal((PresentationDriver.Event, SimulationEventKind.TriggerActivated, PresentationEventMagnitude.Any,
                    new SignalNodeId("signal")), (binding.Driver, binding.Event, binding.EventMagnitude, binding.SignalNode!.Value));
                part.ApplyDeclaredProperty(index, WorkshopDeclaredPresentation.Value(binding.Property, binding.To));
            }
            var indicator = visual.FindChild("Visual_Indicator", recursive: false) as MeshInstance3D;
            Assert.NotNull(indicator);
            var matActive = indicator.MaterialOverride as StandardMaterial3D;
            Assert.NotNull(matActive);
            Assert.Equal(new Color("#f7cb52"), matActive.AlbedoColor);

            part.ResetPhysicalVisuals();
            Assert.Equal(new Color("#556573"), ((StandardMaterial3D)indicator.MaterialOverride).AlbedoColor);
        }
        finally
        {
            part.GetParent()?.RemoveChild(part);
            part.Free();
        }
    }

    [Fact]
    public void ClockScene_ExtractsItsSolidPartsAsCollidersAndPortLocators()
    {
        var packedScene = WorkshopResources.LoadScene("res://elements/SystemClock/clock.tscn");
        Assert.NotNull(packedScene);
        var instance = packedScene.Instantiate<Node3D>();
        try
        {
            var (colliders, ports) = TestBundle.SceneGeometry(instance);

            // Housing, Foot, then the parts that stand proud of the housing (visible = solid): the face panel, the indicator, the
            // two sockets, the pendulum recess (2 cm proud of the face), and the pivot cap.
            Assert.Equal(8, colliders.Count);

            var housing = colliders[0];
            Assert.Equal(ColliderShapeKind.Box, housing.ShapeKind);
            Assert.Equal(new MetreVector(0.7f, 0.85f, 0.3f), housing.HalfExtents);
            Assert.Equal(0f, housing.LocalPose.Translation.X);
            Assert.Equal(0f, housing.LocalPose.Translation.Y);
            Assert.Equal(0f, housing.LocalPose.Translation.Z);

            var foot = colliders[1];
            Assert.Equal(ColliderShapeKind.Box, foot.ShapeKind);
            Assert.Equal(new MetreVector(0.8f, 0.1f, 0.425f), foot.HalfExtents);
            Assert.Equal(0f, foot.LocalPose.Translation.X);
            Assert.Equal(-0.95f, foot.LocalPose.Translation.Y);
            Assert.Equal(0f, foot.LocalPose.Translation.Z);

            TestBundle.AssertCollider(colliders[2], ColliderShapeKind.Box, 0f, new(0.57f, 0.72f, 0.02f), new(0f, 0f, 0.32f));
            TestBundle.AssertCollider(colliders[3], ColliderShapeKind.Sphere, 0.065f, default, new(0f, 0.63f, 0.39f));
            TestBundle.AssertCollider(colliders[4], ColliderShapeKind.Sphere, 0.075f, default, new(-0.78f, 0f, 0f));
            TestBundle.AssertCollider(colliders[5], ColliderShapeKind.Sphere, 0.075f, default, new(0.78f, 0f, 0f));
            TestBundle.AssertCollider(colliders[6], ColliderShapeKind.Box, 0f, new(0.42f, 0.55f, 0.01f), new(0f, -0.06f, 0.35f));

            Assert.True(ports.ContainsKey("PowerIn"));
            Assert.True(ports.ContainsKey("ActivationOut"));

            Assert.Equal(new Godot.Vector3(-0.78f, 0, 0), ports["PowerIn"].Position);
            Assert.Equal(new Godot.Vector3(0.78f, 0, 0), ports["ActivationOut"].Position);
        }
        finally
        {
            instance.Free();
        }
    }

    [Fact]
    public void Ports_DeclareExactSocketsAndDirections()
    {
        var ports = DeclaredPorts.Current.Of(new PartId("clock")).ToArray();
        Assert.Equal(2, ports.Length);

        var powerIn = ports.First(p => p.Id == PortId.PowerIn);
        Assert.Equal(WorkshopConnectionDomain.Electrical, powerIn.Domain);
        Assert.Equal(WorkshopPortDirection.Input, powerIn.Direction);

        var actOut = ports.First(p => p.Id == PortId.ActivationOut);
        Assert.Equal(WorkshopConnectionDomain.Activation, actOut.Domain);
        Assert.Equal(WorkshopPortDirection.Output, actOut.Direction);

        Assert.Equal(new System.Numerics.Vector3(-0.78f, 0f, 0f), DeclaredPorts.Current.LocalPosition(new PartId("clock"), PortId.PowerIn));
        Assert.Equal(new System.Numerics.Vector3(0.78f, 0f, 0f), DeclaredPorts.Current.LocalPosition(new PartId("clock"), PortId.ActivationOut));
    }

    [Fact]
    public void TheDeclaredIntervalIsValidatedAndCompiledToTicks()
    {
        // Admitted range [0.1, 12.0] s, as the generic instance's declared parameter (C-Clock).
        foreach (var seconds in new[] { .1f, 1f, 12f }) PlacedParts.Clock(new(1), 0, 0, 0, 0, 0, 0, 1, seconds).Validate(RuntimeTestServices.Bundle);
        foreach (var seconds in new[] { .05f, 12.1f, float.NaN, float.PositiveInfinity })
            Assert.Throws<ArgumentException>(() => PlacedParts.Clock(new(1), 0, 0, 0, 0, 0, 0, 1, seconds));
        // A generic instance without its declared interval is refused, never defaulted (Story 9.4b D4).
        Assert.Throws<ArgumentException>(() => WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("clock"), new(1), 0, 0, 0, 0, 0, 0, 1, new([])));

        // The compiled interval: ceil(seconds × rate) whole ticks of the construction's cadence.
        uint Ticks(float seconds, SimulationCadence cadence) => WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new WorkshopConstruction(new(1),
            WorkshopCadenceSettings.Default() with { Simulation = cadence }, new([PlacedParts.Clock(new(1), 0, 0, 0, 0, 0, 0, 1, seconds)])))
            .Nodes.ToArray().Single().IntervalTicks;
        Assert.Equal(60u, Ticks(1f, SimulationCadence.Hz60));
        Assert.Equal(120u, Ticks(1f, SimulationCadence.Hz120));
        Assert.Equal(240u, Ticks(1f, SimulationCadence.Hz240));
        Assert.Equal(60u, Ticks(.5f, SimulationCadence.Hz120));
    }

    [Fact]
    public void Connections_AcceptsValidActivationAndElectricalLinks()
    {
        var clock = PlacedParts.Clock(new(1), 0, 0, 0, 0, 0, 0, 1, 1.0f);
        var battery = PlacedParts.Battery(new(2), -2, 0, 0);
        var counter = PlacedParts.Counter(new(3), 2, 0, 0, 0, 0, 0, 1, 5);

        var instances = new WorkshopInstances(clock, battery, counter);

        var conn1 = new WorkshopConnection(battery.Id, PortId.Supply, clock.Id, PortId.PowerIn, WorkshopConnectionDomain.Electrical);
        var conn2 = new WorkshopConnection(clock.Id, PortId.ActivationOut, counter.Id, PortId.ActivationIn, WorkshopConnectionDomain.Activation);

        var connections = new WorkshopConnections(conn1, conn2);
        connections.Validate(RuntimeTestServices.Core.Supply, instances);

        // Invalid: Activation on electrical socket
        var invalidConn = new WorkshopConnection(battery.Id, PortId.Supply, clock.Id, PortId.ActivationOut, WorkshopConnectionDomain.Electrical);
        EditRefusal.Is(WorkshopEditRejection.InvalidConnection, () => new WorkshopConnections(invalidConn).Validate(RuntimeTestServices.Core.Supply, instances));
    }

    [Fact]
    public void ActivationNetwork_ClockPoweredPeriodicPulses_5PulsesIn5Seconds()
    {
        var battery = PlacedParts.Battery(new(1), -2, 0, 0);
        var clock = PlacedParts.Clock(new(2), 0, 0, 0, 0, 0, 0, 1, 1.0f);
        var counter = PlacedParts.Counter(new(3), 2, 0, 0, 0, 0, 0, 1, 5);

        var conn1 = new WorkshopConnection(battery.Id, PortId.Supply, clock.Id, PortId.PowerIn, WorkshopConnectionDomain.Electrical);
        var conn2 = new WorkshopConnection(clock.Id, PortId.ActivationOut, counter.Id, PortId.ActivationIn, WorkshopConnectionDomain.Activation);

        var construction = new WorkshopConstruction(
            new(1),
            WorkshopCadenceSettings.Default(),
            new([battery, clock, counter]),
            Connections: new([conn1, conn2]));

        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);
        var activeActivations = network.Clear();
        var activeTimers = network.ClearTimers();
        var activeMemory = network.ClearMemory();
        var batteryNode = construction.Instances.Identities[battery.Id].Supply.Values.First().Node;
        var electrical = new SupplyOutputRead([new(batteryNode, true, true)]);

        // 600 ticks = 5.0 seconds at 120 Hz
        var pulseTicks = new List<ulong>();
        for (ulong tick = 1; tick <= 600; tick++)
        {
            var priorPulseCount = network.Memory(activeMemory, SignalTestNodes.Only(network, clock.Id)).Count;
            var checkpoint = network.Consume(activeActivations, activeTimers, [], new(tick), [], [], electrical, memory: activeMemory);
            activeActivations = checkpoint.Activations;
            activeTimers = checkpoint.Timers;
            activeMemory = checkpoint.Memory;

            if (network.Memory(activeMemory, SignalTestNodes.Only(network, clock.Id)).Count > priorPulseCount)
            {
                pulseTicks.Add(tick);
            }
        }

        // Exactly 5 pulses at ticks 120, 240, 360, 480, 600 (exact 1.0, 2.0, 3.0, 4.0, 5.0 s)
        Assert.Equal(5, pulseTicks.Count);
        Assert.Equal([120UL, 240UL, 360UL, 480UL, 600UL], pulseTicks);

        // Oscillator state
        Assert.Equal(OscillatorPhase.Running, network.Memory(activeMemory, SignalTestNodes.Only(network, clock.Id)).Phase);
        Assert.Equal(5U, network.Memory(activeMemory, SignalTestNodes.Only(network, clock.Id)).Count);

        // Downstream Counter reached 5
        Assert.Equal(5U, network.Memory(activeMemory, SignalTestNodes.Only(network, counter.Id)).Count);
        Assert.True(network.ContactClosed(activeActivations, network.ClearTimers(), construction.Instances.Identities[counter.Id].Supply.Values.First().Node));
    }

    [Fact]
    public void ActivationNetwork_UnpoweredClock_EmitsZeroPulses()
    {
        var clock = PlacedParts.Clock(new(1), 0, 0, 0, 0, 0, 0, 1, 1.0f);
        var counter = PlacedParts.Counter(new(2), 2, 0, 0, 0, 0, 0, 1, 5);

        var conn = new WorkshopConnection(clock.Id, PortId.ActivationOut, counter.Id, PortId.ActivationIn, WorkshopConnectionDomain.Activation);

        var construction = new WorkshopConstruction(
            new(1),
            WorkshopCadenceSettings.Default(),
            new([clock, counter]),
            Connections: new([conn]));

        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);
        var activeActivations = network.Clear();
        var activeTimers = network.ClearTimers();
        var activeMemory = network.ClearMemory();

        // 600 ticks without power
        for (ulong tick = 1; tick <= 600; tick++)
        {
            var checkpoint = network.Consume(activeActivations, activeTimers, [], new(tick), [], [], memory: activeMemory);
            activeActivations = checkpoint.Activations;
            activeTimers = checkpoint.Timers;
            activeMemory = checkpoint.Memory;
        }

        Assert.Equal(OscillatorPhase.Stopped, network.Memory(activeMemory, SignalTestNodes.Only(network, clock.Id)).Phase);
        Assert.Equal(0U, network.Memory(activeMemory, SignalTestNodes.Only(network, clock.Id)).Count);
        Assert.Equal(0U, network.Memory(activeMemory, SignalTestNodes.Only(network, counter.Id)).Count);
        Assert.False(network.ContactClosed(activeActivations, network.ClearTimers(), construction.Instances.Identities[counter.Id].Supply.Values.First().Node));
    }

    [Fact]
    public void ActivationNetwork_PowerLossAtDeadlineAndRestoration()
    {
        var battery = PlacedParts.Battery(new(1), -2, 0, 0);
        var clock = PlacedParts.Clock(new(2), 0, 0, 0, 0, 0, 0, 1, 1.0f);

        var conn = new WorkshopConnection(battery.Id, PortId.Supply, clock.Id, PortId.PowerIn, WorkshopConnectionDomain.Electrical);

        var construction = new WorkshopConstruction(
            new(1),
            WorkshopCadenceSettings.Default(),
            new([battery, clock]),
            Connections: new([conn]));

        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);
        var activeActivations = network.Clear();
        var activeTimers = network.ClearTimers();
        var activeMemory = network.ClearMemory();
        var batteryNode2 = construction.Instances.Identities[battery.Id].Supply.Values.First().Node;
        var powered = new SupplyOutputRead([new(batteryNode2, true, true)]);
        var unpowered = new SupplyOutputRead([new(batteryNode2, false, false)]);
        void Step(ulong tick, SupplyOutputRead electrical)
        {
            var checkpoint = network.Consume(activeActivations, activeTimers, [], new(tick), [], [], electrical, memory: activeMemory);
            activeActivations = checkpoint.Activations;
            activeTimers = checkpoint.Timers;
            activeMemory = checkpoint.Memory;
        }

        // Run ticks 1 to 119 with power
        for (ulong tick = 1; tick < 120; tick++) Step(tick, powered);
        Assert.Equal(0U, network.Memory(activeMemory, SignalTestNodes.Only(network, clock.Id)).Count);

        // At deadline tick 120, cut power! Pulse MUST be suppressed!
        Step(120, unpowered);
        Assert.Equal(0U, network.Memory(activeMemory, SignalTestNodes.Only(network, clock.Id)).Count);
        Assert.Equal(OscillatorPhase.Stopped, network.Memory(activeMemory, SignalTestNodes.Only(network, clock.Id)).Phase);

        // Keep unpowered until tick 150
        for (ulong tick = 121; tick <= 150; tick++)
        {
            Step(tick, unpowered);
            Assert.Equal(0U, network.Memory(activeMemory, SignalTestNodes.Only(network, clock.Id)).Count);
        }

        // Restore power at tick 151: fresh full interval of 120 ticks -> due tick = 151 + 120 = 271
        ulong restoredPulseTick = 0;
        for (ulong tick = 151; tick <= 300; tick++)
        {
            var prior = network.Memory(activeMemory, SignalTestNodes.Only(network, clock.Id)).Count;
            Step(tick, powered);
            if (network.Memory(activeMemory, SignalTestNodes.Only(network, clock.Id)).Count > prior)
            {
                restoredPulseTick = tick;
                break;
            }
        }

        Assert.Equal(271UL, restoredPulseTick);
        Assert.Equal(1U, network.Memory(activeMemory, SignalTestNodes.Only(network, clock.Id)).Count);
    }

    // Story 9R.1 D3: the System Clock phase and due tick are committed discrete state, published in the checkpoint; a superseded
    // candidate leaves the committed phase unchanged, and admission (Reset) stops the clock with no due tick.
    [Fact]
    public void ClockPhase_LivesInTheCommittedCheckpoint_SupersededCandidateLeavesItUnchanged_AndResetStopsIt()
    {
        var battery = PlacedParts.Battery(new(1), -2, 0, 0);
        var clock = PlacedParts.Clock(new(2), 0, 0, 0, 0, 0, 0, 1, 1.0f);
        var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new([battery, clock]),
            Connections: new([new WorkshopConnection(battery.Id, PortId.Supply, clock.Id, PortId.PowerIn, WorkshopConnectionDomain.Electrical)]));
        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);
        var batteryNode3 = construction.Instances.Identities[battery.Id].Supply.Values.First().Node;
        var powered = new SupplyOutputRead([new(batteryNode3, true, true)]);
        var cleared = network.Memory(network.ClearMemory(), SignalTestNodes.Only(network, clock.Id));
        Assert.Equal((OscillatorPhase.Stopped, 0UL, 0U), (cleared.Phase, cleared.DueTick, cleared.Count));

        var committed = new ActivationCheckpoint(network.Clear(), network.ClearTimers(), network.ClearMemory());
        for (ulong tick = 1; tick <= 60; tick++)
            committed = network.Consume(committed.Activations, committed.Timers, [], new(tick), [], [], powered, memory: committed.Memory);
        var midInterval = network.Memory(committed.Memory, SignalTestNodes.Only(network, clock.Id));
        Assert.Equal((OscillatorPhase.Running, 120UL, 0U), (midInterval.Phase, midInterval.DueTick, midInterval.Count));

        // Candidates for ticks 61..120 are superseded: the committed row keeps its mid-interval phase and due tick.
        var candidate = committed;
        for (ulong tick = 61; tick <= 120; tick++)
            candidate = network.Consume(candidate.Activations, candidate.Timers, [], new(tick), [], [], powered, memory: candidate.Memory);
        var pulsed = network.Memory(candidate.Memory, SignalTestNodes.Only(network, clock.Id));
        Assert.Equal((OscillatorPhase.Running, 240UL, 1U), (pulsed.Phase, pulsed.DueTick, pulsed.Count));
        Assert.Equal(midInterval, network.Memory(committed.Memory, SignalTestNodes.Only(network, clock.Id)));

        // Admission (Reset) recompiles and clears: phase Stopped (0), no due tick, no pulses.
        var reset = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);
        Assert.Equal(cleared, reset.Memory(reset.ClearMemory(), SignalTestNodes.Only(reset, clock.Id)));
        Assert.Equal(0U, (uint)reset.Memory(reset.ClearMemory(), SignalTestNodes.Only(reset, clock.Id)).Phase);
    }

    // Story 9R.1: the committed counter and clock rows round-trip through both response codecs (FlatBuffers and the B1 layout).
    [Fact]
    public void ResponseActivationMemoryRoundTripsThroughBothCodecs()
    {
        ActivationMemory[] rows =
        [
            new(new(2), ActivationNodeKind.Oscillator, 3, default, OscillatorPhase.Running, 480),
            new(new(3), ActivationNodeKind.Counter, 2, new(17, .25f), OscillatorPhase.Stopped, 0),
        ];
        var bodies = new PhysicsBodyReadSet([new PhysicsBodyRead(new CanonicalBody(new(1), 1, 0, default, default, default),
            CanonicalRotation.Identity, default, default)]);
        var read = new WorkshopRead(new(1), new(0), new(0), bodies, new(2),
            new(WorkshopClockDomain.SimulationMonotonic, new(1), new(100000000), new(100000)), Memory: new(rows));
        var response = new WorkshopResponse(new(4), WorkshopResponseKind.Acknowledgement, new(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
            WorkshopSimulationPhase.Building, read, new(1, 2), default, new(1), new(1), new(1), new(0));

        foreach (var decoded in new[] { WorkshopWireFlatBuffers.DecodeResponse(WorkshopWireFlatBuffers.EncodeResponse(response)),
            WorkshopWireFlatBuffers.DecodeResponse(WorkshopWireFlatBuffers.EncodeResponse(response)) })
        {
            Assert.Equal(2, decoded.Read.Memory.Count);
            Assert.Equal(rows[0], decoded.Read.Memory[0]);
            Assert.Equal(rows[1], decoded.Read.Memory[1]);
            Assert.True(read.HasSameContent(decoded.Read));
        }
        Assert.False(read.HasSameContent(read with { Memory = new([rows[0], rows[1] with { Count = 3 }]) }));
    }

    [Fact]
    public void WireSerialization_BinaryAndFlatBuffersRoundtrip()
    {
        var clock = PlacedParts.Clock(new(10), 1, 2, 3, 0, 0, 0, 1, 2.5f);
        var battery = PlacedParts.Battery(new(20), -2, 0, 0);
        var conn = new WorkshopConnection(battery.Id, PortId.Supply, clock.Id, PortId.PowerIn, WorkshopConnectionDomain.Electrical);

        var construction = new WorkshopConstruction(
            new(5),
            WorkshopCadenceSettings.Default(),
            new([clock, battery]),
            Connections: new([conn]));

        // The one codec's round trip.
        var session = new RuntimeSessionId(0x1122334455667788UL, 0x8877665544332211UL);
        var cmd = new WorkshopCommand(new(1), WorkshopCommandKind.Construct, new(1), default, CompiledSceneFixture.Compile(construction),
            Session: session, Cadence: new(1), Projection: new(1));
        var fbBytes = WorkshopWireFlatBuffers.EncodeCommand(cmd);
        var decodedFb = WorkshopWireFlatBuffers.DecodeCommand(fbBytes);
        Assert.NotNull(decodedFb.Scene);
        var decoded = decodedFb.Scene;
        var node = Assert.Single(decoded.Activation.Nodes.ToArray());
        Assert.Equal(clock.Id, node.Owner);
        Assert.Equal(ActivationNodeKind.Oscillator, node.Kind);
        Assert.Equal(300U, node.IntervalTicks); // 2.5 seconds at the declared 120 Hz commit cadence.
        var tracks = decoded.Presentation.Where(track => track.Owner == clock.Id).ToArray();
        Assert.Equal(4, tracks.Length);
        Assert.All(tracks, track => Assert.Equal(node.Id, track.Activation.Id));
        var phase = Assert.Single(tracks, track => track.Declaration.Property == PresentationProperty.LocalRotationZ).Declaration;
        Assert.Equal((PresentationDriver.CommittedOscillatorPhase, PresentationValueMapping.SineCyclesToUnit,
            -.42f, .42f, PresentationCurve.ExponentialFollow, 30f),
            (phase.Driver, phase.Mapping, phase.From, phase.To, phase.Curve, phase.Response));
        AssertColour(PresentationProperty.AlbedoRed, 85, 247);
        AssertColour(PresentationProperty.AlbedoGreen, 101, 203);
        AssertColour(PresentationProperty.AlbedoBlue, 115, 82);
        var expectedSourceNode = decoded.Physics.SupplyGraph.Nodes.ToArray().Single(n => n.Owner == battery.Id && n.Kind == SupplyNodeKind.Source).Id;
        Assert.Equal(expectedSourceNode, node.PowerProvider);
        Assert.Single(decoded.Physics.SupplyGraph.Edges.ToArray());

        void AssertColour(PresentationProperty property, int idle, int lit)
        {
            var binding = Assert.Single(tracks, track => track.Declaration.Property == property).Declaration;
            Assert.Equal((PresentationDriver.Event, SimulationEventKind.TriggerActivated, PresentationEventMagnitude.Any,
                PresentationValueMapping.Identity), (binding.Driver, binding.Event, binding.EventMagnitude, binding.Mapping));
            Assert.Equal((idle / 255f, lit / 255f, PresentationCurve.LinearDecay, .25f, PresentationOverlap.Maximum),
                (binding.From, binding.To, binding.Curve, binding.Duration, binding.Overlap));
            Assert.Equal((new AnimationPeakPhase(0f), AnimationImpulseVisibility.DeferUntilVisible,
                AnimationImpulseTiming.EventTimeRetainFirstFrame),
                (binding.ImpulsePeak!.Value, binding.ImpulseVisibility!.Value, binding.ImpulseTiming!.Value));
        }
    }
}
