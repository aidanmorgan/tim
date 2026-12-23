using System;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;
using Xunit;

namespace CuriousContraptions.Tests;

/// <summary>CAT-037 State Latch: catalogue, typed sockets, Reset-dominant bistable memory, switched supply route and persistence.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class StateLatchTests(NativeSceneFixture godot)
{

    [Fact]
    public void IdenticalSocketsWithoutDeclaredSupplyCapabilityNeverSupply()
    {
        var battery = PlacedParts.Battery(new(1), -4, 0, 0);
        var latch = PlacedParts.Latch(new(2), 0, 0, 0, 0, 0, 0, 1);
        var gate = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(3), 4, 0, 0, 0, 0, 0, 1);
        var routed = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new(battery, latch, gate),
            Connections: new(Power(battery.Id, latch.Id), Power(latch.Id, gate.Id)));
        var gateNode = routed.Instances.Identities[gate.Id].Supply.Values.First().Node;
        var batterySource = routed.Instances.Identities[battery.Id].Supply.Values.First().Source;
        Assert.Equal(new[]{batterySource}, WorkshopSupplyCompiler.Compile(RuntimeTestServices.Core.Supply, routed,DeclaredPhysics.Of).UpstreamSources(gateNode));
        foreach (var removed in new[] { battery.PartId, latch.PartId })
        {
            CuriousContraptions.Bundle.BundleEntry Without(PartId part)
            {
                var entry = DeclaredPhysics.Of(part);
                return part == removed ? entry with { Electrical = null } : entry;
            }
            Assert.Empty(WorkshopSupplyCompiler.Compile(RuntimeTestServices.Core.Supply, routed,Without).UpstreamSources(gateNode));
            Assert.Equal(DeclaredPhysics.Of(removed).Ports, Without(removed).Ports);
        }
        var direct = routed with { Connections = new(Power(battery.Id, gate.Id)) };
        var directGateNode = direct.Instances.Identities[gate.Id].Supply.Values.First().Node;
        var directBatterySource = direct.Instances.Identities[battery.Id].Supply.Values.First().Source;
        Assert.Equal(new[]{directBatterySource},WorkshopSupplyCompiler.Compile(RuntimeTestServices.Core.Supply, direct,DeclaredPhysics.Of).UpstreamSources(directGateNode));
        Assert.Empty(WorkshopSupplyCompiler.Compile(RuntimeTestServices.Core.Supply, direct, part =>
        {
            var entry = DeclaredPhysics.Of(part);
            return entry with { Electrical = null };
        }).UpstreamSources(directGateNode));
    }
    private static readonly Color Slate = new("#556573");
    private static readonly Color Gold = new("#f7cb52");

    [Fact]
    public void PartRegistry_DiscoversLatchAndPresentationRestoresRestOnReset()
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle);
        registry.Load();
        var def = registry.Definitions[new PartId("latch")];
        Assert.Equal("latch", def.Id);
        Assert.Equal("Set/Reset latch", def.Title);
        Assert.Equal(CuriousContraptions.Abstractions.ElementCategory.Control, def.Category);

        var part = registry.Create(new PartId("latch"));
        try
        {
            godot.Tree.Root.AddChild(part);
            Assert.Equal(new PartId("latch"), part.PartId);
            Assert.Equal(1.2f, part.PickRadius);
            var visual = (Node3D)part.FindChild("Visual", recursive: false)!;
            foreach (var name in new[] { "Housing", "Foot", "Face", "Rocker", "IndicatorLamp", "SetMarker", "ResetMarker",
                         "Visual_Socket_SetIn", "Visual_Socket_ResetIn", "Visual_Socket_PowerIn", "Visual_Socket_Supply", "Visual_Socket_ActivationOut", "OutMarker" })
                Assert.NotNull(visual.FindChild(name, recursive: false));
            Assert.Equal(12, ((Node3D)visual.FindChild("ResetMarker", recursive: false)!).GetChildCount());
            var rocker = (Node3D)visual.FindChild("Rocker", recursive: false)!;
            var lamp = (MeshInstance3D)visual.FindChild("IndicatorLamp", recursive: false)!;

            // Latch memory is a level (Story 9A.25b): no binding of the latch is cued by a ring record.
            Assert.DoesNotContain(part.Definition.Presentation.Bindings, binding => binding.Driver == CuriousContraptions.Abstractions.PresentationDriver.Event);
            Assert.All(part.Definition.Presentation.Bindings, binding =>
            {
                Assert.Equal(CuriousContraptions.Abstractions.PresentationDriver.CommittedActivation, binding.Driver);
                Assert.Equal(.125f, binding.Duration);
                Assert.Equal(CuriousContraptions.Abstractions.PresentationCurve.SmoothStep, binding.Curve);
            });
            // Icon-only socket choices: the latch package ships two glyphs with different artwork, and each loads as a socket icon.
            var glyphs = DeclaredPorts.Current.Of(new PartId("latch")).ToArray().Select(port => port.Presentation.GlyphPath).OfType<string>().ToArray();
            Assert.Equal(["res://elements/StateLatch/socket_set.svg", "res://elements/StateLatch/socket_reset.svg"], glyphs);
            Assert.All(glyphs, glyph => Assert.NotNull(WorkshopIcons.Element(glyph)));
            static string Artwork(string glyph) => File.ReadAllText(Path.Combine(twodog.Engine.ResolveProjectDir(), glyph["res://".Length..]));
            Assert.NotEqual(Artwork(glyphs[0]), Artwork(glyphs[1]));

            for (var i = 0; i < part.Definition.Presentation.Bindings.Count; i++)
            {
                var binding = part.Definition.Presentation.Bindings[i];
                part.ApplyDeclaredProperty(i, WorkshopDeclaredPresentation.Value(binding.Property, binding.To));
            }
            AssertColour(Gold, ((StandardMaterial3D)lamp.MaterialOverride).AlbedoColor);
            Assert.Equal(0.25f, rocker.Rotation.Z, 3);

            part.ResetPhysicalVisuals();
            AssertColour(Slate, ((StandardMaterial3D)lamp.MaterialOverride).AlbedoColor);
            Assert.Equal(-0.25f, rocker.Rotation.Z, 3);
        }
        finally
        {
            part.GetParent()?.RemoveChild(part);
            part.Free();
        }
    }

    [Fact]
    public void LatchScene_ExtractsHousingFootProudPartsAndFivePortLocators()
    {
        var instance = WorkshopResources.LoadScene("res://elements/StateLatch/latch.tscn").Instantiate<Node3D>();
        try
        {
            var (colliders, ports) = TestBundle.SceneGeometry(instance);
            // Housing, Foot, then the parts that stand proud of the housing (visible = solid): the face panel, the indicator lamp
            // and the five sockets, each at its port.
            Assert.Equal(9, colliders.Count);
            TestBundle.AssertCollider(colliders[0], Abstractions.ColliderShapeKind.Box, 0f, new(0.825f, 0.625f, 0.325f), new(0f, 0f, 0f));
            TestBundle.AssertCollider(colliders[1], Abstractions.ColliderShapeKind.Box, 0f, new(0.9f, 0.08f, 0.425f), new(0f, -0.72f, 0f));
            TestBundle.AssertCollider(colliders[2], Abstractions.ColliderShapeKind.Box, 0f, new(0.7f, 0.51f, 0.02f), new(0f, 0f, 0.35f));
            TestBundle.AssertCollider(colliders[3], Abstractions.ColliderShapeKind.Sphere, 0.09f, default, new(0f, -0.33f, 0.42f));
            MetreVector[] sockets = [new(-0.45f, 0.72f, 0f), new(0.45f, 0.72f, 0f), new(-0.93f, 0f, 0f), new(0.93f, 0f, 0f), new(0f, -0.56f, 0.38f)];
            for (var i = 0; i < sockets.Length; i++)
                TestBundle.AssertCollider(colliders[4 + i], Abstractions.ColliderShapeKind.Sphere, 0.075f, default, sockets[i]);
            Assert.Equal(new Godot.Vector3(-0.45f, 0.72f, 0), ports["SetIn"].Position);
            Assert.Equal(new Godot.Vector3(0.45f, 0.72f, 0), ports["ResetIn"].Position);
            Assert.Equal(new Godot.Vector3(-0.93f, 0, 0), ports["PowerIn"].Position);
            Assert.Equal(new Godot.Vector3(0.93f, 0, 0), ports["Supply"].Position);
            Assert.Equal(new Godot.Vector3(0, -0.56f, 0.38f), ports["ActivationOut"].Position);
        }
        finally { instance.Free(); }
    }

    [Fact]
    public void Ports_DeclareDistinctSetAndResetInputsAndSwitchedSupply()
    {
        var ports = DeclaredPorts.Current.Of(new PartId("latch")).ToArray();
        Assert.Equal(
            [new WorkshopPort(new PortId("SetIn"), PortRole.SetIn, new("SetIn", "res://elements/StateLatch/socket_set.svg"), WorkshopConnectionDomain.Activation, WorkshopPortDirection.Input, WorkshopSignalKind.Pulse, new(-.45f, .72f, 0f)),
             new WorkshopPort(new PortId("ResetIn"), PortRole.ResetIn, new("ResetIn", "res://elements/StateLatch/socket_reset.svg"), WorkshopConnectionDomain.Activation, WorkshopPortDirection.Input, WorkshopSignalKind.Pulse, new(.45f, .72f, 0f)),
             new WorkshopPort(new PortId("PowerIn"), PortRole.PowerIn, new("PowerIn"), WorkshopConnectionDomain.Electrical, WorkshopPortDirection.Input, null, new(-.93f, 0f, 0f)),
             new WorkshopPort(new PortId("ActivationOut"), PortRole.ActivationOut, new("ActivationOut"), WorkshopConnectionDomain.Activation, WorkshopPortDirection.Output, WorkshopSignalKind.Level, new(0f, -.56f, .38f)),
             new WorkshopPort(new PortId("Supply"), PortRole.Supply, new("Supply"), WorkshopConnectionDomain.Electrical, WorkshopPortDirection.Output, null, new(.93f, 0f, 0f))], ports);
        Assert.Equal(2u, (uint)PortRole.SetIn);
        Assert.Equal(3u, (uint)PortRole.ResetIn);
        Assert.Equal(new System.Numerics.Vector3(-0.45f, 0.72f, 0f), DeclaredPorts.Current.LocalPosition(new PartId("latch"), new PortId("SetIn")));
        Assert.Equal(new System.Numerics.Vector3(0.45f, 0.72f, 0f), DeclaredPorts.Current.LocalPosition(new PartId("latch"), new PortId("ResetIn")));
        Assert.Equal(new System.Numerics.Vector3(-0.93f, 0f, 0f), DeclaredPorts.Current.LocalPosition(new PartId("latch"), new PortId("PowerIn")));
        Assert.Equal(new System.Numerics.Vector3(0.93f, 0f, 0f), DeclaredPorts.Current.LocalPosition(new PartId("latch"), new PortId("Supply")));
        Assert.Equal(new System.Numerics.Vector3(0f, -0.56f, 0.38f), DeclaredPorts.Current.LocalPosition(new PartId("latch"), new PortId("ActivationOut")));
        Assert.Equal(ElementPortRejection.UndeclaredSocket,
            Assert.Throws<ElementPortRejectedException>(() => DeclaredPorts.Current.LocalPosition(new PartId("latch"), new PortId("ActivationIn"))).Reason);
    }

    [Fact]
    public void Output_LevelDrivesOnlySignalLampsAndRejectsInvalidShapes()
    {
        var latch = PlacedParts.Latch(new(1), 0, 0, 0, 0, 0, 0, 1);
        var lamp = PlacedParts.Lamp(new(2), 3, 0, 0, 0, 0, 0, 1);
        var counter = PlacedParts.Counter(new(3), -3, 0, 0, 0, 0, 0, 1, 3);
        var hit = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(4), 0, 3, 0, 0, 0, 0, 1);
        var other = PlacedParts.Latch(new(5), 0, -3, 0, 0, 0, 0, 1);
        var instances = new WorkshopInstances(latch, lamp, counter, hit, other);
        var output = Signal(latch.Id, lamp.Id, new PortId("ActivationIn"));
        new WorkshopConnections(output).Validate(RuntimeTestServices.Core.Supply, instances);
        // Story 9R.5: the latch shares the plate's level-output rule and its exact message.
        foreach (var (target, input) in new[] { (counter.Id, new PortId("ActivationIn")), (other.Id, new PortId("SetIn")), (other.Id, new PortId("ResetIn")) })
            Assert.Equal("A level output connects only to an input that admits a level.", EditRefusal.Is(WorkshopEditRejection.LevelDrivesLevelInputOnly,
                () => new WorkshopConnections(Signal(latch.Id, target, input)).Validate(RuntimeTestServices.Core.Supply, instances)).Message);
        EditRefusal.Is(WorkshopEditRejection.LevelInputFollowsOneLevel, () => new WorkshopConnections(output, Signal(hit.Id, lamp.Id, new PortId("ActivationIn"))).Validate(RuntimeTestServices.Core.Supply, instances));
        EditRefusal.Is(WorkshopEditRejection.LevelInputFollowsOneLevel, () => new WorkshopConnections(output, Signal(other.Id, lamp.Id, new PortId("ActivationIn"))).Validate(RuntimeTestServices.Core.Supply, instances));

        // The save codec rejects an invalid stored shape atomically: a latch output aimed at a Counter.
        var valid = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), instances, Connections: new(output));
        var bytes = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(valid, new(6)));
        var invalid = valid with { Connections = new(Signal(latch.Id, counter.Id, new PortId("ActivationIn"))) };
        EditRefusal.Is(WorkshopEditRejection.LevelDrivesLevelInputOnly, () => WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(invalid, new(6))));
        Assert.Equal(output, Assert.Single(WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,bytes).Construction.Connections.ToArray()));
    }

    [Fact]
    public void Network_LevelActivationMirrorsMemoryOnAndOff()
    {
        var setClock = PlacedParts.Clock(new(1), -3, 0, 0, 0, 0, 0, 1, 1f);
        var resetClock = PlacedParts.Clock(new(2), -3, 3, 0, 0, 0, 0, 1, 1.5f);
        var latch = PlacedParts.Latch(new(3), 0, 0, 0, 0, 0, 0, 1);
        var battery = PlacedParts.Battery(new(4), -6, 0, 0);
        var lamp = PlacedParts.Lamp(new(5), 3, 0, 0, 0, 0, 0, 1);
        var sticky = PlacedParts.Lamp(new(6), 3, 3, 0, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(),
            new(setClock, resetClock, latch, battery, lamp, sticky),
            Connections: new(Power(battery.Id, setClock.Id), Power(battery.Id, resetClock.Id),
                Signal(setClock.Id, latch.Id, new PortId("SetIn")), Signal(resetClock.Id, latch.Id, new PortId("ResetIn")),
                Signal(latch.Id, lamp.Id, new PortId("ActivationIn")), Signal(setClock.Id, sticky.Id, new PortId("ActivationIn"))));
        construction.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);
        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);
        var nodes = network.Nodes.ToArray();
        Assert.Equal(ActivationNodeKind.Level, nodes.Single(node => node.Owner == lamp.Id).Kind);
        Assert.Equal(ActivationNodeKind.StickyFirstInput, nodes.Single(node => node.Owner == sticky.Id).Kind);
        var state = new ActivationCheckpoint(network.Clear(), network.ClearTimers(), network.ClearMemory());
        var batteryNode = construction.Instances.Identities[battery.Id].Supply.Values.First().Node;
        var electrical = new SupplyOutputRead([new(batteryNode, true, true)]);
        bool Lit(GpuBodyId owner)
        {
            for (var i = 0; i < state.Activations.Count; i++) if (state.Activations[i].Owner == owner) return state.Activations[i].Phase == ActivationPhase.Latched;
            throw new ArgumentException("No node.");
        }
        for (ulong tick = 1; tick <= 200; tick++)
        {
            state = ActivationTestTicks.Advance(network, ActivationTestTicks.EmptyScene, state, [], new(tick), [], [], electrical);
            var on = network.MemoryPhase(state.Activations, SignalTestNodes.Only(network, latch.Id)) == SimulationMemoryPhase.On;
            Assert.Equal(on, Lit(lamp.Id)); // the level activation mirrors the memory every tick
            if (tick == 150) { Assert.True(on); }
            if (tick == 190) { Assert.False(on); Assert.True(Lit(sticky.Id)); } // Reset at 180 darkens the follower; the sticky lamp holds
        }
    }

    [Fact]
    public void Connections_AdmitOneSourceOnBothInputsAndRejectForeignSockets()
    {
        var source = PlacedParts.Clock(new(1), -3, 0, 0, 0, 0, 0, 1, 1f);
        var latch = PlacedParts.Latch(new(2), 0, 0, 0, 0, 0, 0, 1);
        var lamp = PlacedParts.Lamp(new(3), 3, 0, 0, 0, 0, 0, 1);
        var battery = PlacedParts.Battery(new(4), -3, 2, 0);
        var second = PlacedParts.Battery(new(5), 3, 2, 0);
        var instances = new WorkshopInstances(source, latch, lamp, battery, second);
        var set = Signal(source.Id, latch.Id, new PortId("SetIn"));
        var reset = Signal(source.Id, latch.Id, new PortId("ResetIn"));
        var power = Power(battery.Id, latch.Id);
        new WorkshopConnections(set, reset, power).Validate(RuntimeTestServices.Core.Supply, instances);

        EditRefusal.Is(WorkshopEditRejection.InvalidConnection, () => new WorkshopConnections(Signal(source.Id, latch.Id, new PortId("ActivationIn"))).Validate(RuntimeTestServices.Core.Supply, instances));
        EditRefusal.Is(WorkshopEditRejection.InvalidConnection, () => new WorkshopConnections(Signal(source.Id, lamp.Id, new PortId("SetIn"))).Validate(RuntimeTestServices.Core.Supply, instances));
        new WorkshopConnections(power, Power(second.Id, latch.Id)).Validate(RuntimeTestServices.Core.Supply, instances); // declared contacts admit source-seeded cycles/fan-in
        EditRefusal.Is(WorkshopEditRejection.InvalidConnection, () => new WorkshopConnections(power, power).Validate(RuntimeTestServices.Core.Supply, instances));
        EditRefusal.Is(WorkshopEditRejection.PowerInputSupplied, () => new WorkshopConnections(Power(battery.Id, source.Id), Power(second.Id, source.Id)).Validate(RuntimeTestServices.Core.Supply, instances));
        EditRefusal.Is(WorkshopEditRejection.InvalidConnection, () => new WorkshopConnections(set with { Domain = WorkshopConnectionDomain.Electrical }).Validate(RuntimeTestServices.Core.Supply, instances));
    }

    [Fact]
    public void Network_SetHoldsResetClearsAndSimultaneousRequestsResolveOff()
    {
        // Set clock fires every 1.0 s (ticks 120, 240, 360...), Reset clock every 1.5 s (ticks 180, 360...) at 120 Hz.
        var setClock = PlacedParts.Clock(new(1), -3, 0, 0, 0, 0, 0, 1, 1f);
        var resetClock = PlacedParts.Clock(new(2), -3, 3, 0, 0, 0, 0, 1, 1.5f);
        var latch = PlacedParts.Latch(new(3), 0, 0, 0, 0, 0, 0, 1);
        var battery = PlacedParts.Battery(new(4), -6, 0, 0);
        var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(),
            new(setClock, resetClock, latch, battery),
            Connections: new(Power(battery.Id, setClock.Id), Power(battery.Id, resetClock.Id),
                Signal(setClock.Id, latch.Id, new PortId("SetIn")), Signal(resetClock.Id, latch.Id, new PortId("ResetIn"))));
        construction.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);
        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);
        Assert.Contains(network.Nodes.ToArray(), node => node.Owner == latch.Id && node.Kind == ActivationNodeKind.Memory);
        Assert.Equal(2, network.Edges.ToArray().Count(edge => edge.Target == construction.Instances.Identities[latch.Id].Signals[new("signal")].Node));

        var transitions = new List<(ulong Tick, ActivationTransition Transition)>();
        var batteryNode = construction.Instances.Identities[battery.Id].Supply.Values.First().Node;
        var phases = Run(network, batteryNode, 600, transitions);

        Assert.All(phases.Take(119), phase => Assert.Equal(SimulationMemoryPhase.Off, phase));
        Assert.All(phases.Skip(119).Take(60), phase => Assert.Equal(SimulationMemoryPhase.On, phase)); // ticks 120..179 held without input
        Assert.All(phases.Skip(179).Take(60), phase => Assert.Equal(SimulationMemoryPhase.Off, phase)); // Reset alone at 180
        Assert.All(phases.Skip(239).Take(120), phase => Assert.Equal(SimulationMemoryPhase.On, phase)); // Set at 240, held to 359
        Assert.Equal(SimulationMemoryPhase.Off, phases[359]); // ticks 360: Set and Reset together, Reset dominates
        Assert.Equal(SimulationMemoryPhase.On, phases[479]);
        Assert.Equal(SimulationMemoryPhase.Off, phases[539]);

        // Story 9A.22: the memory node's committed level changes are the network's LevelChanged transitions, which the producer
        // publishes as MemoryChanged. On@120, Off@180, On@240, Off@360, On@480, Off@540, On@600: exactly one per transition, none for
        // redundant requests.
        var memory = transitions.Where(t => t.Transition.Kind == ActivationTransitionKind.LevelChanged).ToArray();
        Assert.Equal([120UL, 180UL, 240UL, 360UL, 480UL, 540UL, 600UL], memory.Select(t => t.Tick).ToArray());
        Assert.Equal([ActivationPhase.Latched, ActivationPhase.Clear, ActivationPhase.Latched, ActivationPhase.Clear,
            ActivationPhase.Latched, ActivationPhase.Clear, ActivationPhase.Latched], memory.Select(t => t.Transition.Level).ToArray());
        Assert.All(memory, t => Assert.Equal(SignalTestNodes.Only(network, latch.Id), t.Transition.Node));

        Assert.Equal(SimulationMemoryPhase.Off, network.MemoryPhase(network.Clear(), SignalTestNodes.Only(network, latch.Id)));
    }

    [Fact]
    public void Network_OneSourceWiredToBothInputsNeverTurnsOn()
    {
        var clock = PlacedParts.Clock(new(1), -3, 0, 0, 0, 0, 0, 1, 1f);
        var latch = PlacedParts.Latch(new(2), 0, 0, 0, 0, 0, 0, 1);
        var battery = PlacedParts.Battery(new(3), -6, 0, 0);
        var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new(clock, latch, battery),
            Connections: new(Power(battery.Id, clock.Id), Signal(clock.Id, latch.Id, new PortId("SetIn")), Signal(clock.Id, latch.Id, new PortId("ResetIn"))));
        construction.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);
        var batteryNode = construction.Instances.Identities[battery.Id].Supply.Values.First().Node;
        var phases = Run(WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction), batteryNode, 480, []);
        Assert.All(phases, phase => Assert.Equal(SimulationMemoryPhase.Off, phase));

        // Control: the same source on SetIn alone turns the latch On at its first pulse.
        var control = construction with { Connections = new(Power(battery.Id, clock.Id), Signal(clock.Id, latch.Id, new PortId("SetIn"))) };
        var transitions = new List<(ulong Tick, ActivationTransition Transition)>();
        var controlPhases = Run(WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, control), batteryNode, 480, transitions);
        Assert.Equal(SimulationMemoryPhase.Off, controlPhases[118]);
        Assert.Equal(SimulationMemoryPhase.On, controlPhases[119]);
        Assert.Equal(SimulationMemoryPhase.On, controlPhases[479]);
        // Repeated Sets at 240, 360 and 480 while already On make no further memory change.
        Assert.Equal(120UL, Assert.Single(transitions, t => t.Transition.Kind == ActivationTransitionKind.LevelChanged).Tick);
    }

    [Fact]
    public void Network_SetThenResetOnAdjacentTicks_TurnsOnThenOff()
    {
        var scene = ActivationTestTicks.ContactScene(new(1), new(2));
        var set = Source(scene, 1); var reset = Source(scene, 2); var latch = Memory(3);
        var network = new ActivationNetwork([set, reset, latch],
            [new(set.Id, latch.Id, PortRole.SetIn), new(reset.Id, latch.Id, PortRole.ResetIn)]);
        var state = new ActivationCheckpoint(network.Clear(), network.ClearTimers(), network.ClearMemory());
        for (ulong tick = 1; tick <= 9; tick++) state = Step(network, scene, state, tick);
        Assert.Equal(SimulationMemoryPhase.Off, network.MemoryPhase(state.Activations, SignalTestNodes.Only(network, latch.Owner)));
        state = Step(network, scene, state, 10, Hit(scene, set, 10));
        Assert.Equal(SimulationMemoryPhase.On, network.MemoryPhase(state.Activations, SignalTestNodes.Only(network, latch.Owner)));
        state = Step(network, scene, state, 11, Hit(scene, reset, 11));
        Assert.Equal(SimulationMemoryPhase.Off, network.MemoryPhase(state.Activations, SignalTestNodes.Only(network, latch.Owner)));
        state = Step(network, scene, state, 12);
        Assert.Equal(SimulationMemoryPhase.Off, network.MemoryPhase(state.Activations, SignalTestNodes.Only(network, latch.Owner)));
    }

    [Fact]
    public void Network_SameTickConflictResolvesOffWhicheverSourceIsOrderedFirst()
    {
        // The Reset source has the lower node id, so it propagates first; every substep and event-array order resolves Off.
        var scene = ActivationTestTicks.ContactScene(new(1), new(2));
        var reset = Source(scene, 1); var set = Source(scene, 2); var latch = Memory(3);
        foreach (var (resetOrdinal, setOrdinal) in new[] { (2u, 3u), (3u, 2u), (2u, 2u) })
            foreach (var resetFirstInBatch in new[] { true, false })
            {
                var network = new ActivationNetwork([reset, set, latch],
                    [new(reset.Id, latch.Id, PortRole.ResetIn), new(set.Id, latch.Id, PortRole.SetIn)]);
                var state = new ActivationCheckpoint(network.Clear(), network.ClearTimers(), network.ClearMemory());
                var r = Hit(scene, reset, 5, resetOrdinal); var s = Hit(scene, set, 5, setOrdinal);
                state = Step(network, scene, state, 5, resetFirstInBatch ? [r, s] : [s, r]);
                Assert.Equal(SimulationMemoryPhase.Off, network.MemoryPhase(state.Activations, SignalTestNodes.Only(network, latch.Owner)));
            }
    }

    [Fact]
    public void Network_FailedOrDiscardedTickNeverCommitsAPendingSet()
    {
        var scene = ActivationTestTicks.ContactScene(new(1), new(2));
        var set = Source(scene, 1); var other = Source(scene, 2); var latch = Memory(3);
        var network = new ActivationNetwork([set, other, latch],
            [new(set.Id, latch.Id, PortRole.SetIn), new(other.Id, latch.Id, PortRole.ResetIn)]);
        var committed = new ActivationCheckpoint(network.Clear(), network.ClearTimers(), network.ClearMemory());
        for (ulong tick = 1; tick <= 4; tick++) committed = Step(network, scene, committed, tick);

        // Failed tick: the Set is accumulated, then a future occurrence in the same batch faults the whole Consume.
        Assert.Throws<ArgumentException>(() => ActivationTestTicks.Advance(network, scene, committed, [Hit(scene, set, 5), Hit(scene, other, 9)], new(5), [], []));
        Assert.Equal(SimulationMemoryPhase.Off, network.MemoryPhase(committed.Activations, SignalTestNodes.Only(network, latch.Owner)));

        // Discarded tick: a candidate holding the Set is never committed; retrying the boundary without it stays Off.
        var candidate = ActivationTestTicks.Advance(network, scene, committed, [Hit(scene, set, 5)], new(5), [], []);
        Assert.Equal(SimulationMemoryPhase.On, network.MemoryPhase(candidate.Activations, SignalTestNodes.Only(network, latch.Owner)));
        Assert.Equal(SimulationMemoryPhase.Off, network.MemoryPhase(committed.Activations, SignalTestNodes.Only(network, latch.Owner)));
        var retried = ActivationTestTicks.Advance(network, scene, committed, [], new(5), [], []);
        Assert.Equal(SimulationMemoryPhase.Off, network.MemoryPhase(retried.Activations, SignalTestNodes.Only(network, latch.Owner)));
        var next = ActivationTestTicks.Advance(network, scene, retried, [], new(6), [], []);
        Assert.Equal(SimulationMemoryPhase.Off, network.MemoryPhase(next.Activations, SignalTestNodes.Only(network, latch.Owner)));
    }

    private static ActivationNodeDeclaration Source(IPhysicsSceneDeclaration scene, ulong id) =>
        new(new(id), new(id), ActivationNodeKind.ContactSource, ActivationTestTicks.ContactId(scene, new(id)));
    private static ActivationNodeDeclaration Memory(ulong id) => new(new(id), new(id), ActivationNodeKind.Memory, default);
    // One impact inside tick `tick` (4 substeps per tick): ordinal (tick − 1) · 4 + substep.
    private static ContactTriggerRead Hit(IPhysicsSceneDeclaration scene, ActivationNodeDeclaration source, ulong tick, uint substep = 2) =>
        ActivationTestTicks.Hit(scene, source.Owner, (uint)((tick - 1) * 4 + substep));
    private static ActivationCheckpoint Step(ActivationNetwork network, IPhysicsSceneDeclaration scene, ActivationCheckpoint state,
        ulong tick, params ContactTriggerRead[] hits) =>
        ActivationTestTicks.Advance(network, scene, state, hits, new(tick), [], []);

    [Fact]
    public void Network_RejectsUntypedOrForeignLatchEdges()
    {
        var source = new ActivationNodeDeclaration(new(1), new(1), ActivationNodeKind.ContactSource, new(9));
        var latch = new ActivationNodeDeclaration(new(2), new(2), ActivationNodeKind.Memory, default);
        var lamp = new ActivationNodeDeclaration(new(3), new(3), ActivationNodeKind.StickyFirstInput, default);
        _ = new ActivationNetwork([source, latch, lamp], [new(source.Id, latch.Id, PortRole.SetIn), new(source.Id, latch.Id, PortRole.ResetIn), new(source.Id, lamp.Id, PortRole.ActivationIn)]);
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([source, latch], [new(source.Id, latch.Id, PortRole.ActivationIn)]));
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([source, lamp], [new(source.Id, lamp.Id, PortRole.SetIn)]));
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([latch, lamp], [new(latch.Id, lamp.Id, PortRole.ActivationIn)]));
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([source, latch], [new(source.Id, latch.Id, PortRole.SetIn), new(source.Id, latch.Id, PortRole.SetIn)]));
        var unrouted = new ActivationNetwork([source, latch], []);
        Assert.Throws<ArgumentException>(() => unrouted.MemoryPhase(unrouted.Clear(), SignalTestNodes.Only(unrouted, new(1))));
    }

    [Fact]
    public void Compiler_SwitchedSupplyRoutesCompileOnceAndTickInputsCloseOnlyWithContactAndEnabledBattery()
    {
        var battery = PlacedParts.Battery(new(1), -4, 0, 0);
        var latch = PlacedParts.Latch(new(2), 0, 0, 0, 0, 0, 0, 1);
        var gate = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(3), 4, 0, 0, 0, 0, 0, 1);
        var routed = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new(battery, latch, gate),
            Connections: new(Power(battery.Id, latch.Id), new(latch.Id, new PortId("Supply"), gate.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical)));
        routed.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, routed, new(1, 2));
        Assert.Equal(latch.Id,Assert.Single(scene.SupplyGraph.Nodes.ToArray(),node=>node.Kind==SupplyNodeKind.Contact).Owner);
        Assert.Equal(gate.Id,scene.Prismatics[0].BodyA);
        Assert.Equal(battery.Id,scene.Electrical.Sources[0].Owner);
        var on = new WorkshopTickControls([ElectricalEnable.Enabled]);
        var off = new WorkshopTickControls([ElectricalEnable.Disabled]);
        Assert.Equal(1, scene.SupplyGraph.DriveSlots); // the gate's driven slider
        Assert.True(TickControlComposition.Compose(scene.SupplyGraph, on, _ => true, PlacedParts.InitialElectrical(scene), PlacedParts.InitialStores(scene)).Supplied(0));
        Assert.False(TickControlComposition.Compose(scene.SupplyGraph, on, _ => false, PlacedParts.InitialElectrical(scene), PlacedParts.InitialStores(scene)).Supplied(0));
        Assert.False(TickControlComposition.Compose(scene.SupplyGraph, off, _ => true, PlacedParts.InitialElectrical(scene), PlacedParts.InitialStores(scene)).Supplied(0));
        Assert.Throws<ArgumentException>(() => new PhysicsTickInputs([ElectricalEnable.Enabled], []) { DriveStores = [-1] }.Validate(1, [true], 0, 0, []));
        // A closed slot is admitted only where a drive is declared.
        new PhysicsTickInputs([ElectricalEnable.Enabled], [[0]]) { DriveStores = [-1] }.Validate(1, [true], 0, 0, []);
        Assert.Throws<ArgumentException>(() => new PhysicsTickInputs([ElectricalEnable.Enabled], [[0]]) { DriveStores = [-1] }.Validate(1, [false], 0, 0, []));
        Assert.Throws<ArgumentException>(() => new WorkshopTickControls([(ElectricalEnable)9]).Validate(1, 0));



        // Memory without a supply compiles no route; a battery wired straight to the gate compiles one Direct route (Story 9R.3).
        var unsupplied = routed with { Connections = new(new WorkshopConnection(latch.Id, new PortId("Supply"), gate.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical)) };
        var unsuppliedScene=WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, unsupplied,new(1,2));
        Assert.False(TickControlComposition.Compose(unsuppliedScene.SupplyGraph,on,_=>true, PlacedParts.InitialElectrical(unsuppliedScene), PlacedParts.InitialStores(unsuppliedScene)).Supplied(0));
        var direct=routed with {Connections=new(Power(battery.Id,gate.Id))};
        var directScene=WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, direct,new(1,2));
        Assert.True(TickControlComposition.Compose(directScene.SupplyGraph,on,_=>false, PlacedParts.InitialElectrical(directScene), PlacedParts.InitialStores(directScene)).Supplied(0));

        // A Counter's supply contact compiles the same route kind: closed only while its committed value is reached.
        var counter = PlacedParts.Counter(new(4), 0, 3, 0, 0, 0, 0, 1, 3);
        var counted = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new(battery, counter, gate),
            Connections: new(Power(battery.Id, counter.Id), new(counter.Id, new PortId("Supply"), gate.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical)));
        counted.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);
        var countedScene=WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, counted,new(1,2));
        Assert.Equal(counter.Id,Assert.Single(countedScene.SupplyGraph.Nodes.ToArray(),node=>node.Kind==SupplyNodeKind.Contact).Owner);
    }

    [Fact]
    public void Compiler_TwoSwitchedGatesEachFollowOnlyTheirOwnRoute()
    {
        // An unswitched gate compiles first, so neither switched route sits at prismatic index 0, and it gives a misrouted slot a
        // third gate to land on.
        var plain = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(1), -8, 0, 0, 0, 0, 0, 1);
        var batteryA = PlacedParts.Battery(new(2), -6, 3, 0);
        var batteryB = PlacedParts.Battery(new(3), -6, -3, 0, enabled: ElectricalEnable.Disabled);
        var latchA = PlacedParts.Latch(new(4), 0, 3, 0, 0, 0, 0, 1);
        var latchB = PlacedParts.Latch(new(5), 0, -3, 0, 0, 0, 0, 1);
        var gateA = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(6), 6, 3, 0, 0, 0, 0, 1);
        var gateB = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(7), 6, -3, 0, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(),
            new(plain, batteryA, batteryB, latchA, latchB, gateA, gateB),
            Connections: new(Power(batteryA.Id, latchA.Id), Power(batteryB.Id, latchB.Id),
                new(latchA.Id, new PortId("Supply"), gateA.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
                new(latchB.Id, new PortId("Supply"), gateB.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical)));
        construction.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        int PrismaticOf(GpuBodyId gate)=>Array.FindIndex(scene.Prismatics.ToArray(),joint=>joint.BodyA==gate);
        int SourceOf(GpuBodyId battery)=>Array.FindIndex(scene.Electrical.Sources.ToArray(),source=>source.Owner==battery);
        // Index 0 is the slot a route that ignores its consumer's slot (a default of 0) would drive; with the unswitched gate there,
        // such a misroute moves a gate no route owns instead of passing as one of the switched gates.
        Assert.True(PrismaticOf(plain.Id) == 0,
            $"Precondition: the unswitched gate compiles to prismatic index 0, so neither switched route sits there (index {PrismaticOf(plain.Id)})");
        var latchANode =scene.SupplyGraph.Nodes.ToArray().Single(n => n.Owner == latchA.Id && n.Kind == SupplyNodeKind.Contact).Id;
        var latchBNode = scene.SupplyGraph.Nodes.ToArray().Single(n => n.Owner == latchB.Id && n.Kind == SupplyNodeKind.Contact).Id;
        bool[] Closed(ElectricalEnable a, ElectricalEnable b, Func<SupplyNodeId, bool> contact)
        {
            var enables = new ElectricalEnable[scene.Electrical.Sources.Length];
            enables[SourceOf(batteryA.Id)] = a; enables[SourceOf(batteryB.Id)] = b;
            return TickControlComposition.Compose(scene.SupplyGraph, new(enables), contact, PlacedParts.InitialElectrical(scene), PlacedParts.InitialStores(scene)).DriveSources
                .Select(paying => paying.Length > 0).ToArray();
        }
        // Both latches On, battery A enabled and battery B disabled (its authored state): only gate A is supplied; the plain gate never is.
        var both = Closed(ElectricalEnable.Enabled, ElectricalEnable.Disabled, _ => true);
        Assert.False(both[PrismaticOf(plain.Id)]); Assert.True(both[PrismaticOf(gateA.Id)]); Assert.False(both[PrismaticOf(gateB.Id)]);
        // Each gate follows its own latch: only latch B closed, both batteries enabled → only gate B.
        var onlyB = Closed(ElectricalEnable.Enabled, ElectricalEnable.Enabled, node => node == latchBNode);
        Assert.False(onlyB[PrismaticOf(gateA.Id)]); Assert.True(onlyB[PrismaticOf(gateB.Id)]);
        // Each gate follows its own battery: latch A closed but battery A disabled, battery B enabled → neither gate.
        var crossed = Closed(ElectricalEnable.Disabled, ElectricalEnable.Enabled, node => node == latchANode);
        Assert.False(crossed[PrismaticOf(gateA.Id)]); Assert.False(crossed[PrismaticOf(gateB.Id)]);
    }

    [Fact]
    public void Network_ContactClosedFollowsCommittedLatchMemoryAndCounterReach()
    {
        var clock = PlacedParts.Clock(new(1), -3, 0, 0, 0, 0, 0, 1, 1f);
        var latch = PlacedParts.Latch(new(2), 0, 0, 0, 0, 0, 0, 1);
        var counter = PlacedParts.Counter(new(3), 0, 3, 0, 0, 0, 0, 1, 2);
        var battery = PlacedParts.Battery(new(4), -6, 0, 0);
        var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new(clock, latch, counter, battery),
            Connections: new(Power(battery.Id, clock.Id), Signal(clock.Id, latch.Id, new PortId("SetIn")),
                Signal(clock.Id, counter.Id, new PortId("ActivationIn"))));
        var network = WorkshopActivationCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction);
        var state = new ActivationCheckpoint(network.Clear(), network.ClearTimers(), network.ClearMemory());
        var batteryNode = construction.Instances.Identities[battery.Id].Supply.Values.First().Node;
        var electrical = new SupplyOutputRead([new(batteryNode, true, true)]);
        var latchContact = construction.Instances.Identities[latch.Id].Supply.Values.First().Node;
        var counterContact = construction.Instances.Identities[counter.Id].Supply.Values.First().Node;
        var clockContact = construction.Instances.Identities[clock.Id].Supply.Values.First().Node;
        var latchClosedAt = 0; var counterClosedAt = 0;
        for (var tick = 1; tick <= 300; tick++)
        {
            state = ActivationTestTicks.Advance(network, ActivationTestTicks.EmptyScene, state, [], new((ulong)tick), [], [], electrical);
            if (latchClosedAt == 0 && network.ContactClosed(state.Activations, state.Timers, latchContact)) latchClosedAt = tick;
            if (counterClosedAt == 0 && network.ContactClosed(state.Activations, state.Timers, counterContact)) counterClosedAt = tick;
        }
        Assert.Equal(120, latchClosedAt);   // first pulse sets the latch
        Assert.Equal(240, counterClosedAt); // the counter (target 2) closes on the second pulse, never on elapsed time alone
        Assert.Throws<ArgumentException>(() => network.ContactClosed(state.Activations, state.Timers, clockContact));
    }

    [Fact]
    public void Compiler_DeclaresStaticLatchBodyWithCanonicalColliders()
    {
        var latch = PlacedParts.Latch(new(7), 1, 0, 0, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new(latch));
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var body = Assert.Single(scene.Bodies.ToArray(), b => b.Id == latch.Id);
        Assert.Equal(RigidMotionKind.Static, body.Motion);
        var colliders = scene.Colliders.ToArray().Where(c => c.Body == latch.Id).ToArray();
        Assert.Equal(DeclaredPhysics.Colliders(RuntimeTestServices.Bundle, new PartId("latch")).Select(c => (c.ShapeKind, c.Radius, c.HalfExtents, c.LocalPose.Translation)),
            colliders.Select(c => (c.Shape, c.Radius.Value, c.HalfExtents, c.Pose.Translation)));
        Assert.Equal(9, colliders.Length);
    }

    [Fact]
    public void Persistence_BinaryFlatBuffersAndSaveCodecPreserveDistinctSockets()
    {
        var setSwitch = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(1), -3, 0, 0, 0, 0, 0, 1);
        var resetSwitch = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(2), -3, 2, 0, 0, 0, 0, 1);
        var latch = PlacedParts.Latch(new(3), 0, 0, 0, 0, 0, 0, 1);
        var battery = PlacedParts.Battery(new(4), -5, 0, 0);
        var gate = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(5), 4, 0, 0, 0, 0, 0, 1);
        var construction = new WorkshopConstruction(new(9), WorkshopCadenceSettings.Default(), new(setSwitch, resetSwitch, latch, battery, gate),
            Connections: new(Signal(setSwitch.Id, latch.Id, new PortId("SetIn")), Signal(resetSwitch.Id, latch.Id, new PortId("ResetIn")),
                Power(battery.Id, latch.Id), new(latch.Id, new PortId("Supply"), gate.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical)));
        construction.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);

        var command = new WorkshopCommand(new(1), WorkshopCommandKind.Construct, new(1), default, CompiledSceneFixture.Compile(construction),
            Session: new RuntimeSessionId(1, 2), Cadence: new(1), Projection: new(1));
        var decoded = WorkshopWireFlatBuffers.DecodeCommand(WorkshopWireFlatBuffers.EncodeCommand(command)).Scene!;
        Assert.Equal(ActivationNodeKind.Memory, decoded.Activation.Nodes.ToArray().Single(node => node.Owner == latch.Id).Kind);
        Assert.Equal(2, decoded.Activation.Edges.Length);
        Assert.Equal(2, decoded.Physics.SupplyGraph.Edges.Length);

        var saved = new WorkshopSavedConstruction(construction, new(6));
        var restored = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved));
        AssertSame(construction, restored.Construction);
        Assert.Equal(saved, restored);
        Assert.Equal(new GpuBodyId(6), restored.NextBodyId);
    }

    // Cosmetic channels travel as f32 animation values, so colours preserve the authored palette.
    private static void AssertColour(Color expected, Color actual)
    {
        Assert.Equal(expected.R, actual.R, 2);
        Assert.Equal(expected.G, actual.G, 2);
        Assert.Equal(expected.B, actual.B, 2);
    }

    private static void AssertSame(WorkshopConstruction expected, WorkshopConstruction actual)
    {
        Assert.Equal(expected.Connections.ToArray(), actual.Connections.ToArray());
        var latch = Assert.Single(actual.Instances, instance => instance.PartId == new PartId("latch"));
        Assert.Equal(expected.Instances.Single(instance => instance.PartId == new PartId("latch")), latch);
    }

    private static SimulationMemoryPhase[] Run(IActivationProgram network, SupplyNodeId battery, int ticks,
        List<(ulong Tick, ActivationTransition Transition)> transitions)
    {
        var latchOwner = network.Nodes.ToArray().Single(node => node.Kind == ActivationNodeKind.Memory).Owner;
        var state = new ActivationCheckpoint(network.Clear(), network.ClearTimers(), network.ClearMemory());
        var electrical = new SupplyOutputRead([new(battery, true, true)]);
        var phases = new SimulationMemoryPhase[ticks];
        for (var tick = 1; tick <= ticks; tick++)
        {
            state = ActivationTestTicks.Advance(network, ActivationTestTicks.EmptyScene, state, [], new((ulong)tick), [], [], electrical);
            for (var i = 0; i < state.Transitions.Count; i++) transitions.Add(((ulong)tick, state.Transitions[i]));
            phases[tick - 1] = network.MemoryPhase(state.Activations, SignalTestNodes.Only(network, latchOwner));
        }
        return phases;
    }

    private static WorkshopConnection Signal(GpuBodyId source, GpuBodyId target, PortId input) =>
        new(source, new PortId("ActivationOut"), target, input, WorkshopConnectionDomain.Activation);

    private static WorkshopConnection Power(GpuBodyId source, GpuBodyId target) =>
        new(source, new PortId("Supply"), target, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);
}
