using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>S6e: supply nodes, consumers, logic operations, terminals, run-control lanes and value kinds, port roles, domains,
/// directions and signal kinds, connection domains and parameter units each route through one table row. Every expectation here is
/// written from the rule it names, never read from a production table; behaviour runs through the real compiler, graph and Run.</summary>
public sealed class SupplyControlPortRouteTests
{
    /// <summary>Architecture guard. Every value of each closed enum reaches a row of each of its tables through the production path
    /// that reads it, and a value outside the enum reaches none where the lookup is direct. Tables private to a compiler or validator
    /// are reached by running that compiler or validator over declarations that use every value (the guard asserts that coverage), so
    /// a missing row fails the run. The run-control lane binders refuse a second row for one lane when they are built. A dictionary
    /// table holds at most one row per value by construction. A value added without its rows fails here before a site meets it.</summary>
    [Fact]
    public void EveryClosedValueHasExactlyOneRoute()
    {
        Assert.All(Enum.GetValues<SupplyNodeKind>(), kind => Assert.True(SupplyNodeRoutes.TryGet(kind, out _), $"{kind}"));
        Assert.False(SupplyNodeRoutes.TryGet((SupplyNodeKind)255, out _));
        // Each kind exposes at least one terminal, and every terminal belongs to some kind.
        Assert.All(Enum.GetValues<SupplyNodeKind>(), kind => Assert.True(SupplyNodeRoutes.TryGet(kind, out var route) && route.Terminals.Count > 0));
        Assert.Equal(Enum.GetValues<SupplyTerminal>().Order(), Enum.GetValues<SupplyNodeKind>()
            .SelectMany(kind => SupplyNodeRoutes.TryGet(kind, out var route) ? route.Terminals : []).Distinct().Order());
        // The engine's node admission and power law, consumer admission and compiled-scene consumer ownership run over a scene that
        // uses every node kind and one that uses every consumer kind.
        var everyNode = WithStoreProbe(() => CompiledSceneFixture.Compile(EveryKindTwice()));
        Assert.Equal(Enum.GetValues<SupplyNodeKind>().Order(), everyNode.Physics.SupplyGraph.Nodes.ToArray().Select(node => node.Kind).Distinct().Order());
        Assert.Equal(Enum.GetValues<SupplyConsumerKind>().Order(), Consumers(CompiledSceneFixture.Compile(EveryConsumer()))
            .Select(consumer => consumer.Kind).Distinct().Order());
        // The bundle's node validators run over every delivered supply graph and the Store probe, which together use every node kind.
        var graphs = DeclaredPhysics.Entries.Values.Where(entry => entry.Electrical?.SupplyGraph is not null).Append(StoreProbe()).ToArray();
        Assert.All(graphs, entry => Assert.Empty(SupplyBundleValidation.Validate(entry)));
        Assert.Equal(Enum.GetValues<SupplyNodeKind>().Order(), graphs.SelectMany(entry => entry.Electrical!.SupplyGraph!.Nodes)
            .Select(node => node.TryGetKind(out var kind) ? kind : (SupplyNodeKind?)null).OfType<SupplyNodeKind>().Distinct().Order());
        // The lane binders run over every delivered run-control parameter, which together bind every lane.
        var bound = DeclaredPhysics.Entries.Values.SelectMany(entry => entry.Metadata.Parameters
            .Where(parameter => parameter.RunEdit == ParameterRunEdit.RunControl)
            .SelectMany(parameter => RunControlBindings.Lanes(entry, parameter.Key))).Distinct().Order();
        Assert.Equal(Enum.GetValues<RunControlLane>().Order(), bound);
        Assert.All(Enum.GetValues<SupplyConsumerKind>(), kind => Assert.True(SupplyConsumerRoutes.TryGet(kind, out _), $"{kind}"));
        Assert.False(SupplyConsumerRoutes.TryGet((SupplyConsumerKind)255, out _));
        Assert.All(Enum.GetValues<SupplyTerminal>(), terminal => Assert.True(ElectricalLogicRead.Reads(terminal), $"{terminal}"));
        Assert.False(ElectricalLogicRead.Reads((SupplyTerminal)255));
        Assert.All(Enum.GetValues<LogicGateOperation>(), operation => Assert.True(LogicGateRoutes.TryGet(operation, out _), $"{operation}"));
        Assert.False(LogicGateRoutes.TryGet((LogicGateOperation)255, out _));
        Assert.All(Enum.GetValues<RunControlLane>(), lane => Assert.True(Enum.IsDefined(RunControlLanes.ValueKind(lane)), $"{lane}"));
        Assert.Throws<ArgumentOutOfRangeException>(() => RunControlLanes.ValueKind((RunControlLane)255));
        // A disabled enable with a zero scalar is canonical for every kind, so each kind's canonical-form row is reached.
        Assert.All(Enum.GetValues<RunControlValueKind>(), kind => Assert.True(RunControlValue.TryCreate(kind, ElectricalEnable.Disabled, 0f, out _), $"{kind}"));
        Assert.False(RunControlValue.TryCreate((RunControlValueKind)255, ElectricalEnable.Disabled, 0f, out _));
        Assert.All(Enum.GetValues<RunControlValueKind>(), kind => Assert.True(Workshop.TryGetRunControlView(kind, out _), $"{kind}"));
        Assert.False(Workshop.TryGetRunControlView((RunControlValueKind)255, out _));
        // Each single domain has a row; None and every combination have none.
        Assert.All(Enum.GetValues<SimulationDomain>(), domain =>
            Assert.Equal(domain != SimulationDomain.None, SimulationDomains.TryGet(domain, out _)));
        Assert.False(SimulationDomains.TryGet(SimulationDomain.Mechanical | SimulationDomain.Electrical, out _));
        Assert.All(Enum.GetValues<PortRole>(), role => Assert.True(PortRoles.TryGet(role, out _), $"{role}"));
        Assert.False(PortRoles.TryGet((PortRole)255, out _));
        Assert.All(Enum.GetValues<WorkshopConnectionDomain>(), domain =>
        {
            Assert.True(ConnectionDomains.TryGet(domain, out _), $"{domain}");
            Assert.False(string.IsNullOrEmpty(Workshop.ConnectionViewOf(domain).Prompt));
        });
        Assert.False(ConnectionDomains.TryGet((WorkshopConnectionDomain)255, out _));
        Assert.All(Enum.GetValues<PortDirection>(), direction => Assert.True(WorkshopPortDirections.TryGetDeclared(direction, out _), $"{direction}"));
        Assert.False(WorkshopPortDirections.TryGetDeclared((PortDirection)255, out _));
        Assert.All(Enum.GetValues<WorkshopPortDirection>(), direction => Assert.True(WorkshopPortDirections.TryGet(direction, out _), $"{direction}"));
        Assert.False(WorkshopPortDirections.TryGet((WorkshopPortDirection)255, out _));
        Assert.All(Enum.GetValues<PortSignalKind>(), kind => Assert.True(WorkshopSignalKinds.TryGetDeclared(kind, out _), $"{kind}"));
        Assert.False(WorkshopSignalKinds.TryGetDeclared((PortSignalKind)255, out _));
        Assert.All(Enum.GetValues<WorkshopSignalKind>(), kind => Assert.True(WorkshopSignalKinds.TryGet(kind, out _), $"{kind}"));
        Assert.False(WorkshopSignalKinds.TryGet((WorkshopSignalKind)255, out _));
        Assert.All(Enum.GetValues<ParameterUnit>(), unit => Assert.NotNull(Workshop.ParameterUnits(unit)));
        Assert.Throws<System.Diagnostics.UnreachableException>(() => Workshop.ParameterUnits((ParameterUnit)255));
    }

    // ---- E1: supply node kinds ------------------------------------------------------------------------------------------------

    /// <summary>E1: in the Exactly-one machine each node kind plays its part. The Battery source supplies the gate before the ball lands;
    /// the dropped ball closes its Switch contact; the XOR gate then goes active and the Powered gate consumer's supply closes.
    /// Control: before the contact closes nothing downstream of the gate is active.</summary>
    [Fact]
    public async Task EverySupplyNodeKindPlaysItsPartInARun()
    {
        var reads = await WorkshopIntegrationHarness.Observe(ElectricalXorTests.SwitchMachine(GateConditions.FirstOnly, supplyEnabled: true), 120);
        static ElectricalLogicRead Gate(WorkshopRead read) => BothGateTests.Logic(read, 8);
        static bool ConsumerClosed(WorkshopRead read) => read.Presentation.Actuators.ToArray().Single(row => row.Owner.Value == 9).SupplyClosed;
        // While the contact is still open the source already supplies the gate, but neither the gate nor the consumer is active.
        var open = reads.TakeWhile(read => Gate(read).Conditions() ==GateConditions.Neither).ToArray();
        Assert.Contains(open, read => Gate(read).Supplied);
        Assert.All(open, read => Assert.Equal((false, false), (Gate(read).Active, ConsumerClosed(read))));
        var last = reads[^1];
        Assert.Equal((GateConditions.FirstOnly, true, true, true), (Gate(last).Conditions(),Gate(last).Supplied, Gate(last).Active, ConsumerClosed(last)));
    }

    /// <summary>Every supply node kind placed twice, unconnected: two Batteries, two Switches, two XOR gates, two Powered gates, two
    /// Store probes and two Junction probes.</summary>
    private static WorkshopConstruction EveryKindTwice() => new(new(2), WorkshopCadenceSettings.Default(), new(
        PlacedParts.Battery(new(1), -21, 3, 0), PlacedParts.Battery(new(2), -15, 3, 0),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(3), -9, 1, 0, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(4), -3, 1, 0, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, ElectricalXorTests.Kind, new(5), 3, 3, 0, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, ElectricalXorTests.Kind, new(6), 9, 3, 0, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(7), 15, 3, 0, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(8), 21, 3, 0, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, StoreProbePart, new(9), 27, 3, 0, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, StoreProbePart, new(10), 33, 3, 0, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, JunctionProbePart, new(11), 39, 3, 0, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, JunctionProbePart, new(12), 45, 3, 0, 0, 0, 0, 1)));

    private static readonly PartId StoreProbePart = new("s_supply_store_probe");
    private static readonly PartId JunctionProbePart = new("s_supply_junction_probe");

    /// <summary>A part whose supply graph is one unconnected Junction node: the Bumper with its electrical ports removed. LinearPusher
    /// declares a junction among consumers and contacts, so this probe adds exactly one node of that kind.</summary>
    private static BundleEntry JunctionProbe()
    {
        var bumper = TestBundle.Entry(new PartId("bumper"));
        return bumper with
        {
            Metadata = bumper.Metadata with { Id = JunctionProbePart.Value },
            Ports = [.. bumper.Ports.Where(port => port.Domain != SimulationDomain.Electrical)],
            Electrical = new ElectricalPayload(new SupplyGraphDescriptor([new SupplyJunctionDescriptor(new("junction"))], [], []))
        };
    }

    /// <summary>A Store node on one of the package's own energy stores (D1). No delivered package declares one until EL-234 and EL-095,
    /// so this probe, the Bumper whose supply graph is one Store node on its spring store (its charging input removed), reaches the
    /// Store rows.</summary>
    private static BundleEntry StoreProbe()
    {
        var bumper = TestBundle.Entry(new PartId("bumper"));
        return bumper with
        {
            Metadata = bumper.Metadata with { Id = StoreProbePart.Value },
            Ports = [.. bumper.Ports.Where(port => port.Domain != SimulationDomain.Electrical)],
            Electrical = new ElectricalPayload(new SupplyGraphDescriptor([new SupplyStoreDescriptor(new("store"), new(1))], [], []))
        };
    }

    /// <summary>Runs <paramref name="act"/> with the Store probe registered, and only then. Isolation: the probe's part id is named by
    /// no other test, so no other test resolves it; the registration adds that one id to the installed bundle and its disposal
    /// restores the bundle it found, under the bundle's lock, before this method returns, even when <paramref name="act"/> throws.
    /// No other test can observe the window: the assembly places every test class in the one collection made by
    /// <see cref="NativeSceneCollectionFactory"/> with parallelization disabled, and sets <c>DisableTestParallelization</c>
    /// (<c>BundlePortsTests.cs</c>), so tests run one at a time whatever the runner configuration says.</summary>
    private static T WithStoreProbe<T>(Func<T> act)
    {
        var (store, junction) = (StoreProbe(), JunctionProbe());
        using var physics = DeclaredPhysics.Scoped([store, junction]);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(StoreProbePart, store.Ports), (JunctionProbePart, junction.Ports)]));
        return act();
    }

    private static readonly Lazy<IPhysicsSceneDeclaration> EveryKindScene = new(() => WithStoreProbe(() =>
        WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, EveryKindTwice(), new(1, 2))));

    private static CompiledSupplyGraph Graph(IPhysicsSceneDeclaration scene, SupplyNodeDeclaration[] nodes, SupplyEdge[] edges) =>
        new(nodes, edges, scene.Electrical.Sources, scene.Prismatics, scene.PrismaticDrives, scene.Revolutes, scene.RevoluteDrives, [],
            scene.EnergyStores);

    public static TheoryData<bool> EntryPoints => new() { false, true };

    /// <summary>E1b: an edge is admitted exactly where the electrical rules admit it, through the topology and the compiled graph.
    /// Sources, stores, contacts, gates and junctions supply; contacts, consumers, gates and junctions take PowerIn; only gates take Input; an undefined
    /// terminal is taken by none.</summary>
    [Theory]
    [MemberData(nameof(EntryPoints))]
    public void NodeKindsAdmitOnlyTheirEdges(bool compiled)
    {
        var scene = EveryKindScene.Value;
        var nodes = scene.SupplyGraph.Nodes.ToArray();
        Assert.All(Enum.GetValues<SupplyNodeKind>(), kind => Assert.Equal(2, nodes.Count(node => node.Kind == kind)));
        var terminals = Enum.GetValues<SupplyTerminal>().Append((SupplyTerminal)4).ToArray();
        foreach (var from in Enum.GetValues<SupplyNodeKind>())
            foreach (var to in Enum.GetValues<SupplyNodeKind>())
                foreach (var terminal in terminals)
                {
                    var source = nodes.First(node => node.Kind == from);
                    var target = nodes.Last(node => node.Kind == to);
                    var supplies = from is SupplyNodeKind.Source or SupplyNodeKind.Store or SupplyNodeKind.Contact or SupplyNodeKind.LogicGate or SupplyNodeKind.Junction;
                    var takes = terminal == SupplyTerminal.PowerIn && to is SupplyNodeKind.Contact or SupplyNodeKind.Consumer or SupplyNodeKind.LogicGate or SupplyNodeKind.Junction ||
                        terminal == SupplyTerminal.Input && to == SupplyNodeKind.LogicGate;
                    SupplyEdge[] edges = [new(source.Id, target.Id, terminal)];
                    var label = $"{from} -> {to} at {terminal}";
                    if (supplies && takes)
                    {
                        if (compiled) _ = Graph(scene, nodes, edges);
                        else _ = new SupplyTopology(nodes, edges);
                    }
                    else if (compiled)
                        Assert.True(Assert.Throws<SupplyTopologyException>(() => Graph(scene, nodes, edges)).Reason ==
                            SupplyTopologyRefusal.InvalidConnection, label);
                    else
                        Assert.True(Assert.Throws<SupplyTopologyException>(() => new SupplyTopology(nodes, edges)).Reason ==
                            SupplyTopologyRefusal.InvalidConnection, label);
                }
    }

    /// <summary>E1c: each kind admits its own fields (the unmodified scene) and refuses another kind's: a source identity, a logic
    /// operation, a coordinate contact, a store; a source without its identity, a gate without its operation and a store node without its store are refused alike.</summary>
    [Theory]
    [MemberData(nameof(EntryPoints))]
    public void NodeKindsRefuseAnotherKindsFields(bool compiled)
    {
        var scene = EveryKindScene.Value;
        var nodes = scene.SupplyGraph.Nodes.ToArray();
        void Admit(SupplyNodeDeclaration[] declared)
        {
            if (compiled) _ = Graph(scene, declared, []);
            else _ = new SupplyTopology(declared, []);
        }
        Admit(nodes);
        const string Source = "A source capability requires a unique source.";
        const string Operation = "A logic capability requires a defined operation and two or more declared inputs.";
        const string Store = "A store capability requires a unique energy store.";
        const string Contact = "A coordinate contact requires a defined endpoint and exact joint.";
        for (var i = 0; i < nodes.Length; i++)
        {
            var node = nodes[i];
            var changes = new List<(SupplyNodeDeclaration Changed, string Message)>
            {
                node.Kind == SupplyNodeKind.Source ? (node with { Source = default }, Source) : (node with { Source = new(900) }, Source),
                node.Kind == SupplyNodeKind.LogicGate ? (node with { Operation = null }, Operation) : (node with { Operation = LogicGateOperation.And }, Operation),
                node.Kind == SupplyNodeKind.LogicGate ? (node with { InputCount = 1 }, Operation) : (node with { InputCount = 2 }, Operation),
                node.Kind == SupplyNodeKind.Store ? (node with { Store = default }, Store) : (node with { Store = new(900) }, Store),
            };
            if (node.Kind != SupplyNodeKind.Contact)
                changes.Add((node with { CoordinateContact = new(new(1), CoordinateEndpoint.Lower) }, Contact));
            foreach (var (changed, message) in changes)
            {
                var declared = (SupplyNodeDeclaration[])nodes.Clone();
                declared[i] = changed;
                var refusal = Assert.ThrowsAny<ArgumentException>(() => Admit(declared));
                Assert.Equal((node.Kind, message), (node.Kind, refusal.Message));
            }
        }
    }

    // ---- E2: logic operations --------------------------------------------------------------------------------------------------

    public static TheoryData<LogicGateOperation, bool[], bool> Operations => new()
    {
        // Truth rows 00, 01, 10, 11 (first, second), then whether more powered inputs can never unpower the output.
        { LogicGateOperation.And, [false, false, false, true], true },
        { LogicGateOperation.Nand, [true, true, true, false], false },
        { LogicGateOperation.Nor, [true, false, false, false], false },
        { LogicGateOperation.Or, [false, true, true, true], true },
        { LogicGateOperation.Xor, [false, true, true, false], false },
    };

    /// <summary>E2: each operation gives its truth table and monotonicity, and a resolved gate node of that operation is active exactly
    /// when supplied and the table says so. Control: an unsupplied gate is inactive whatever its inputs.</summary>
    [Theory]
    [MemberData(nameof(Operations))]
    public void EveryLogicOperationGivesItsTruthTableAndMonotonicity(LogicGateOperation operation, bool[] truth, bool monotone)
    {
        Assert.Equal(monotone, SupplyCycles.IsMonotone(operation));
        var construction = BothGateTests.Machine();
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var nodes = scene.SupplyGraph.Nodes.ToArray().Select(node => node.Kind == SupplyNodeKind.LogicGate ? node with { Operation = operation } : node).ToArray();
        var edges = WorkshopSupplyCompiler.Compile(RuntimeTestServices.Core.Supply, construction, DeclaredPhysics.Of).Edges.ToArray();
        var graph = Graph(scene, nodes, edges);
        var electrical = PlacedParts.InitialElectrical(scene);
        var stores = PlacedParts.InitialStores(scene);
        var sources = scene.Electrical.Sources.ToArray();
        for (var row = 0; row < 4; row++)
        {
            bool first = row >= 2, second = row % 2 == 1;
            Assert.Equal(truth[row], CompiledSupplyGraph.Evaluate(operation, [first, second]));
            foreach (var supplied in new[] { true, false })
            {
                // Battery 1 drives the first input, Battery 2 the second and Battery 3 the gate's PowerIn.
                var enables = sources.Select(source => (source.Owner.Value switch { 1 => first, 2 => second, _ => supplied })
                    ? ElectricalEnable.Enabled : ElectricalEnable.Disabled).ToArray();
                var logic = Assert.Single(graph.Resolve(new(enables), _ => false, electrical, stores).Logic);
                Assert.Equal((row, supplied, supplied && truth[row]), (row, logic.Supplied, logic.Active));
            }
        }
    }

    // ---- E3: consumer kinds ----------------------------------------------------------------------------------------------------

    /// <summary>A Motor (revolute drive), a Powered gate (prismatic drive) and a Clutch (timed transmission), each on its own Battery.</summary>
    private static WorkshopConstruction EveryConsumer() => new(new(2), WorkshopCadenceSettings.Default(), new(
        PlacedParts.Battery(new(1), -12, 3, 0),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("motor"), new(2), -6, 4, 0, 0, 0, 0, 1),
        PlacedParts.Battery(new(3), 0, 3, 0),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(4), 6, 3, 0, 0, 0, 0, 1),
        PlacedParts.Battery(new(5), 12, 3, 0),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("clutch"), new(6), 18, 4, 0, 0, 0, 0, 1)),
        Connections: new(BothGateTests.Link(1, 2), BothGateTests.Link(3, 4), BothGateTests.Link(5, 6)));

    private static SupplyConsumer[] Consumers(ICompiledScene scene) =>
        scene.Physics.SupplyGraph.Nodes.ToArray().Where(node => node.Kind == SupplyNodeKind.Consumer)
            .SelectMany(node => node.Consumers.IsDefault ? [] : node.Consumers.ToArray()).ToArray();

    /// <summary>E3: each consumer kind crosses the command codec with its target identity, names a target of its own table, and once
    /// supplied is paid (both drives close) or closed (the transmission engages). Boundary: the transmission's identity is a
    /// transmission id and its joint identities are unset.</summary>
    [Fact]
    public async Task EveryConsumerKindRoundTripsAndIsEnabled()
    {
        var construction = EveryConsumer();
        var direct = WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(101, 206), new(2));
        var decoded = CompiledSceneFixture.Compile(construction);
        Assert.Equal(Consumers(direct), Consumers(decoded));
        var consumers = Consumers(decoded);
        Assert.Equal(Enum.GetValues<SupplyConsumerKind>().Order(), consumers.Select(consumer => consumer.Kind).Order());
        var physics = decoded.Physics;
        var prismatic = consumers.Single(consumer => consumer.Kind == SupplyConsumerKind.PrismaticDrive);
        Assert.Contains(physics.Prismatics.ToArray(), joint => joint.Id == prismatic.PrismaticJoint);
        var revolute = consumers.Single(consumer => consumer.Kind == SupplyConsumerKind.RevoluteDrive);
        Assert.Contains(physics.RevoluteDrives.ToArray(), drive => drive.Joint == revolute.RevoluteJoint);
        var transmission = consumers.Single(consumer => consumer.Kind == SupplyConsumerKind.MechanicalTransmission);
        Assert.Contains(physics.Transmissions.ToArray(), declared => declared.Id == transmission.TransmissionId);
        Assert.Equal((default(PrismaticConstraintId), default(RevoluteConstraintId)), (transmission.PrismaticJoint, transmission.RevoluteJoint));

        await using var harness = await WorkshopIntegrationHarness.Running(construction);
        await harness.Advance(36);
        var read = harness.Committed;
        Assert.True(read.Presentation.Actuators.ToArray().Single(row => row.Drive == prismatic).SupplyClosed);
        Assert.True(read.Presentation.Actuators.ToArray().Single(row => row.Drive == revolute).SupplyClosed);
        Assert.True(read.Presentation.Transmissions.ToArray().Single(row => row.Owner.Value == 6).Closure > 0f);
    }

    /// <summary>E2b: the logic read tells the first condition from the second. Every gate operation is symmetric in its inputs, so
    /// only a read of each input separates them: with only the first condition's battery enabled, the committed read of the gate
    /// (the read its two condition lamps show) has input 0 lit and input 1 dark, and the other way round. A swap of the two
    /// inputs fails both rows.</summary>
    [Theory]
    [InlineData(GateConditions.FirstOnly)]
    [InlineData(GateConditions.SecondOnly)]
    public async Task LogicTerminalReadsTellTheFirstConditionFromTheSecond(GateConditions supplied)
    {
        var reads = await WorkshopIntegrationHarness.Observe(BothGateTests.Machine(supplied), 24);
        var gate = BothGateTests.Logic(reads[^1]);
        Assert.Equal((supplied == GateConditions.FirstOnly, supplied == GateConditions.SecondOnly),
            (gate.At(new(SupplyTerminal.Input, 0)), gate.At(new(SupplyTerminal.Input, 1))));
    }

    public static TheoryData<SupplyConsumerKind> ConsumerKinds => new(Enum.GetValues<SupplyConsumerKind>());

    /// <summary>E3b: only drive consumers are actuator drives. A prismatic or revolute drive is admitted with its slot (a revolute
    /// reports no moving contact); a transmission is refused by Validate and by Slot.</summary>
    [Theory]
    [MemberData(nameof(ConsumerKinds))]
    public void OnlyDriveConsumersAreActuatorDrives(SupplyConsumerKind kind)
    {
        var consumer = kind switch
        {
            SupplyConsumerKind.PrismaticDrive => SupplyConsumer.Prismatic(new(4)),
            SupplyConsumerKind.RevoluteDrive => SupplyConsumer.Revolute(new(4)),
            _ => SupplyConsumer.Transmission(new(4)),
        };
        var read = new ActuatorDriveRead(consumer, new(1), true, false, 0f, 0f, -1f, 1f);
        if (kind == SupplyConsumerKind.MechanicalTransmission)
        {
            Assert.Throws<ArgumentException>(read.Validate);
            Assert.Equal("Undefined actuator drive kind.", Assert.Throws<InvalidOperationException>(() => read.Slot).Message);
            return;
        }
        read.Validate();
        Assert.Equal((kind, 4ul), read.Slot);
        var moving = read with { MovingContact = true };
        if (kind == SupplyConsumerKind.RevoluteDrive) Assert.Throws<ArgumentException>(moving.Validate);
        else moving.Validate();
    }

    // ---- E4: run-control lanes -------------------------------------------------------------------------------------------------

    public static TheoryData<RunControlLane> Lanes => new(Enum.GetValues<RunControlLane>());

    /// <summary>A Battery and the delivered part whose run control drives <paramref name="lane"/>: a Powered gate for the Battery's
    /// enable, a Motor for its speed.</summary>
    private static WorkshopConstruction LaneBench(RunControlLane lane) => new(new(2), WorkshopCadenceSettings.Default(), new(
        PlacedParts.Battery(new(1), -3, 3, 0),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId(lane == RunControlLane.SourceEnable ? "powered_gate" : "motor"), new(2), 3, 4, 0, 0, 0, 0, 1)),
        Connections: new(BothGateTests.Link(1, 2)));

    /// <summary>E4: each lane's compiled row resolves and its bounds are admitted; a copy differing only in its bounds still resolves
    /// but its bounds are refused; a value held during Run is applied to the row's slot and read back from the committed read.</summary>
    [Theory]
    [MemberData(nameof(Lanes))]
    public async Task EveryRunControlLaneAdmitsItsBoundsAndDrivesItsSlot(RunControlLane lane)
    {
        await using var harness = await WorkshopIntegrationHarness.Running(LaneBench(lane));
        var physics = harness.Simulation.Scene.Physics;
        var row = harness.Simulation.Scene.RunControls.Single(row => row.Lane == lane);
        Assert.Equal((true, true), (RunControlLanes.Resolves(row, physics), RunControlLanes.BoundsAdmitted(row)));
        var outside = lane == RunControlLane.SourceEnable ? row with { Maximum = 1f } : row with { Minimum = row.Maximum + 1f };
        Assert.Equal((true, false), (RunControlLanes.Resolves(outside, physics), RunControlLanes.BoundsAdmitted(outside)));
        var before = harness.Committed.RunControl(physics, row);
        var held = lane == RunControlLane.SourceEnable ? RunControlValue.Of(ElectricalEnable.Disabled) : RunControlValue.Of(row.Maximum * .5f);
        Assert.NotEqual(before, held);
        await harness.Require(WorkshopCommandKind.ConfigureRunControl, runControl: WorkshopIntegrationHarness.RunControl(row, held));
        await harness.Advance(2);
        Assert.Equal(held, harness.Committed.RunControl(physics, row));
    }

    // ---- E5: port roles, domains, directions and signal kinds -------------------------------------------------------------------

    public static TheoryData<PortRole> Roles => new(Enum.GetValues<PortRole>());

    /// <summary>The declared domain and direction of each role, written from the socket definitions.</summary>
    private static (SimulationDomain Domain, PortDirection Direction) RoleDefinition(PortRole role) => role switch
    {
        PortRole.ActivationOut => (SimulationDomain.Signal, PortDirection.Output),
        PortRole.ActivationIn or PortRole.SetIn or PortRole.ResetIn => (SimulationDomain.Signal, PortDirection.Input),
        PortRole.Supply => (SimulationDomain.Electrical, PortDirection.Output),
        PortRole.PowerIn => (SimulationDomain.Electrical, PortDirection.Input),
        PortRole.Tie => (SimulationDomain.Rope, PortDirection.Bidirectional),
        PortRole.Drive => (SimulationDomain.Mechanical, PortDirection.Output),
        PortRole.DriveIn => (SimulationDomain.Mechanical, PortDirection.Input),
        _ => throw new ArgumentOutOfRangeException(nameof(role)),
    };

    private static readonly Dictionary<SimulationDomain, WorkshopConnectionDomain> Connected = new()
    {
        [SimulationDomain.Signal] = WorkshopConnectionDomain.Activation, [SimulationDomain.Electrical] = WorkshopConnectionDomain.Electrical,
        [SimulationDomain.Rope] = WorkshopConnectionDomain.Rope, [SimulationDomain.Mechanical] = WorkshopConnectionDomain.Mechanical,
    };

    private static PortDescriptor Port(PortRole role, SimulationDomain domain, PortDirection direction, PortSignalKind? signal) =>
        new(new("probe"), domain, direction, role, new("Probe"), signal, Vector3.Zero, Vector3.UnitY,
            AttachmentRole: domain == SimulationDomain.Rope ? RopeAttachmentRole.Anchor : RopeAttachmentRole.None,
            Coordinate: domain == SimulationDomain.Mechanical ? new(CoordinateKind.Revolute, 0) : null,
            CoordinatePerRadian: domain == SimulationDomain.Mechanical ? 1f : 0f);

    private static ElementPortRejection? Declare(PortDescriptor port, out WorkshopPort admitted)
    {
        admitted = default;
        try
        {
            admitted = ElementPortCatalogue.Declare([(new PartId("s6e_probe"), [port])]).Of(new("s6e_probe")).ToArray().Single();
            return null;
        }
        catch (ElementPortRejectedException refusal) { return refusal.Reason; }
    }

    /// <summary>E5: a role crossed with every domain value, direction and signal kind is admitted exactly at the role's declared domain
    /// and direction with the domain's signal-kind rule (a Signal port declares Pulse or Level, every other port none), and refused with
    /// today's reason otherwise: a domain the engine does not connect, a socket that disagrees with its role, a disagreeing signal kind.</summary>
    [Theory]
    [MemberData(nameof(Roles))]
    public void EveryPortRoleDomainDirectionAndSignalKindIsAdmittedOrRefusedAsDeclared(PortRole role)
    {
        var (roleDomain, roleDirection) = RoleDefinition(role);
        PortSignalKind?[] signals = [null, PortSignalKind.Pulse, PortSignalKind.Level];
        foreach (var domain in Enum.GetValues<SimulationDomain>())
            foreach (var direction in Enum.GetValues<PortDirection>())
                foreach (var signal in signals)
                {
                    ElementPortRejection? expected = !Connected.ContainsKey(domain) ? ElementPortRejection.UnsupportedDomain
                        : (domain, direction) != (roleDomain, roleDirection) ? ElementPortRejection.SocketDisagrees
                        : (domain == SimulationDomain.Signal) != signal.HasValue ? ElementPortRejection.SignalKindDisagrees
                        : null;
                    var actual = Declare(Port(role, domain, direction, signal), out var admitted);
                    Assert.True(expected == actual, $"{role} as {domain} {direction} {signal}: expected {expected}, got {actual}");
                    if (expected is not null) continue;
                    WorkshopSignalKind? engineSignal = signal switch
                    {
                        PortSignalKind.Pulse => WorkshopSignalKind.Pulse, PortSignalKind.Level => WorkshopSignalKind.Level, _ => null,
                    };
                    var engineDirection = direction switch
                    {
                        PortDirection.Input => WorkshopPortDirection.Input, PortDirection.Output => WorkshopPortDirection.Output,
                        _ => WorkshopPortDirection.Bidirectional,
                    };
                    Assert.Equal((role, Connected[domain], engineDirection, engineSignal), (admitted.Role, admitted.Domain, admitted.Direction, admitted.Signal));
                }
    }

    public static TheoryData<string> BundlePortCases => new()
    {
        "rope port without attachment", "rope role off the rope domain", "mechanical role on a non-mechanical port",
        "mechanical port with another domain's role", "mechanical port in the wrong direction", "signal kind on a non-signal port",
    };

    /// <summary>E5b: the bundle's rope, mechanical and signal-kind port rules follow the role rows. Each delivered package is admitted
    /// unchanged (the control); one changed port is refused at its field.</summary>
    [Theory]
    [MemberData(nameof(BundlePortCases))]
    public void BundlePortRulesFollowTheRoleRows(string change)
    {
        var (package, role, edit, field) = change switch
        {
            "rope port without attachment" => ("rope_anchor", PortRole.Tie,
                (Func<PortDescriptor, PortDescriptor>)(port => port with { AttachmentRole = RopeAttachmentRole.None }), ".AttachmentRole"),
            "rope role off the rope domain" => ("rope_anchor", PortRole.Tie, port => port with { Domain = SimulationDomain.Electrical }, ".AttachmentRole"),
            "mechanical role on a non-mechanical port" => ("battery", PortRole.Supply, port => port with { Role = PortRole.Drive }, ".Role"),
            "mechanical port with another domain's role" => ("motor", PortRole.Drive, port => port with { Role = PortRole.PowerIn }, ".Role"),
            "mechanical port in the wrong direction" => ("motor", PortRole.Drive, port => port with { Direction = PortDirection.Input }, ".Direction"),
            _ => ("battery", PortRole.Supply, port => port with { Signal = PortSignalKind.Pulse }, ".Signal"),
        };
        var entry = TestBundle.Entry(new(package));
        Assert.Empty(BundleValidator.Validate([new(package, entry)]));
        var index = entry.Ports.ToList().FindIndex(port => port.Role == role);
        var ports = entry.Ports.ToArray();
        ports[index] = edit(ports[index]);
        var errors = BundleValidator.Validate([new(package, entry with { Ports = ports })]);
        if (field == ".Signal")
            Assert.Contains(errors, error => error.Code == BundleErrorCode.PortSignalKind && error.Detail.StartsWith($"{package}.Ports[{index}].Signal", StringComparison.Ordinal));
        else
            Assert.Contains(errors, error => error.Code == BundleErrorCode.OutOfRange && error.Detail == $"{package}.Ports[{index}]{field}: outside its declared range");
    }

    // ---- E6: undefined values ----------------------------------------------------------------------------------------------------

    public static TheoryData<string> UndefinedSites => new()
    {
        "Evaluate", "IsMonotone", "topology operation", "graph operation", "topology kind", "graph kind", "At", "edge terminal",
        "Admits", "ValueKind", "Resolves", "BoundsAdmitted", "Slot", "row read", "For", "Find", "TryCreate", "combined domain",
        "unknown domain bit", "undefined role", "undefined direction", "undefined signal kind", "connection domain", "connection view",
        "parameter unit", "bundle domains", "owner read",
    };

    /// <summary>E6: each site meets a value outside its enum exactly as on the baseline, with the listed exception and message, or
    /// false/null.</summary>
    [Theory]
    [MemberData(nameof(UndefinedSites))]
    public async Task UndefinedValuesAreRefusedAtEverySite(string site)
    {
        var scene = EveryKindScene.Value;
        var nodes = scene.SupplyGraph.Nodes.ToArray();
        SupplyNodeDeclaration[] WithGate(Func<SupplyNodeDeclaration, SupplyNodeDeclaration> change) =>
            nodes.Select(node => node.Kind == SupplyNodeKind.LogicGate ? change(node) : node).ToArray();
        void Message<T>(string message, Action act) where T : Exception => Assert.Equal(message, Assert.Throws<T>(act).Message);
        void Parameter(string name, Action act) => Assert.Equal(name, Assert.Throws<ArgumentOutOfRangeException>(act).ParamName);
        ElementPortRejection Rejected(PortDescriptor port) =>
            Assert.Throws<ElementPortRejectedException>(() => ElementPortCatalogue.Declare([(new PartId("s6e_probe"), [port])])).Reason;
        var signalPort = Port(PortRole.ActivationOut, SimulationDomain.Signal, PortDirection.Output, PortSignalKind.Pulse);
        const RunControlLane Undefined = (RunControlLane)0;
        switch (site)
        {
            case "Evaluate": Parameter("operation", () => CompiledSupplyGraph.Evaluate((LogicGateOperation)5, [true, true])); break;
            case "IsMonotone": Parameter("operation", () => SupplyCycles.IsMonotone((LogicGateOperation)5)); break;
            case "topology operation":
                Message<ArgumentException>("A logic capability requires a defined operation and two or more declared inputs.",
                    () => _ = new SupplyTopology(WithGate(node => node with { Operation = (LogicGateOperation)5 }), []));
                break;
            case "graph operation":
                Message<ArgumentException>("A logic capability requires a defined operation and two or more declared inputs.",
                    () => Graph(scene, WithGate(node => node with { Operation = (LogicGateOperation)5 }), []));
                break;
            case "topology kind":
                Message<ArgumentException>("A supply node requires a unique identity and defined kind.",
                    () => _ = new SupplyTopology(WithGate(node => node with { Kind = (SupplyNodeKind)6 }), []));
                break;
            case "graph kind":
                Message<ArgumentException>("A supply node requires a unique identity and defined kind.",
                    () => Graph(scene, WithGate(node => node with { Kind = (SupplyNodeKind)6 }), []));
                break;
            case "At": Parameter("socket", () => GateReads.Read(new(1), new(1), GateConditions.Both, true, true).At(new((SupplyTerminal)4, 0))); break;
            case "edge terminal":
                var gates = nodes.Where(node => node.Kind == SupplyNodeKind.LogicGate).ToArray();
                Assert.Equal(SupplyTopologyRefusal.InvalidConnection, Assert.Throws<SupplyTopologyException>(() =>
                    new SupplyTopology(nodes, [new(gates[0].Id, gates[1].Id, (SupplyTerminal)4)])).Reason);
                break;
            case "Admits": Assert.False(SupplyTerminals.Admits(new SupplyLogicDescriptor(new("gate"), LogicGateOperation.Xor, [new("a"), new("b")]), (SupplyTerminal)4)); break;
            case "ValueKind": Parameter("lane", () => RunControlLanes.ValueKind(Undefined)); break;
            case "TryCreate": Assert.False(RunControlValue.TryCreate((RunControlValueKind)0, ElectricalEnable.Enabled, 0f, out _)); break;
            case "combined domain":
                Assert.Equal(ElementPortRejection.UnsupportedDomain, Rejected(signalPort with { Domain = SimulationDomain.Mechanical | SimulationDomain.Electrical }));
                break;
            case "unknown domain bit": Assert.Equal(ElementPortRejection.UnsupportedDomain, Rejected(signalPort with { Domain = (SimulationDomain)(1 << 6) })); break;
            case "undefined role": Assert.Equal(ElementPortRejection.UndefinedSocket, Rejected(signalPort with { Role = 0 })); break;
            case "undefined direction": Assert.Equal(ElementPortRejection.UnsupportedDirection, Rejected(signalPort with { Direction = (PortDirection)9 })); break;
            case "undefined signal kind": Assert.Equal(ElementPortRejection.SignalKindDisagrees, Rejected(signalPort with { Signal = (PortSignalKind)9 })); break;
            case "connection domain":
                Assert.Equal("Unsupported or duplicate connection.", EditRefusal.Is(WorkshopEditRejection.InvalidConnection, () =>
                    new WorkshopConnections(new WorkshopConnection(new(1), new PortId("Supply"), new(2), new PortId("PowerIn"), 0)).Validate(RuntimeTestServices.Core.Supply,
                        LaneBench(RunControlLane.SourceEnable).Instances)).Message);
                break;
            case "connection view": Parameter("domain", () => Workshop.ConnectionViewOf(0)); Parameter("domain", () => Workshop.ConnectionPrompt(0)); break;
            case "parameter unit":
                Message<System.Diagnostics.UnreachableException>("The admitted schema contains an undefined parameter unit.", () => Workshop.ParameterUnits((ParameterUnit)200));
                break;
            case "bundle domains":
                var battery = TestBundle.Entry(new("battery"));
                Assert.Contains(BundleValidator.Validate([new("battery", battery with { Domains = [SimulationDomain.Mechanical | SimulationDomain.Electrical] })]),
                    error => error.Code == BundleErrorCode.UndefinedEnum && error.Detail == "battery.SupportedDomains: undefined enum value");
                break;
            default:
                await using (var harness = await WorkshopIntegrationHarness.Building(LaneBench(RunControlLane.SourceEnable)))
                {
                    var physics = harness.Simulation.Scene.Physics;
                    var row = harness.Simulation.Scene.RunControls.Single() with { Lane = Undefined };
                    var read = harness.Committed;
                    switch (site)
                    {
                        case "Resolves": Assert.False(RunControlLanes.Resolves(row, physics)); break;
                        case "BoundsAdmitted": Assert.False(RunControlLanes.BoundsAdmitted(row)); break;
                        case "Slot": Message<ArgumentException>("The owner has no slot on this run-control lane.", () => RunControlLanes.Slot(physics, Undefined, row.Owner)); break;
                        case "row read": Message<ArgumentException>("Undefined run-control lane.", () => read.RunControl(physics, row)); break;
                        case "For":
                            Parameter("held", () => TickControlComposition.For(read.Electrical, read.DriveTargets, [(row, RunControlValue.Of(ElectricalEnable.Enabled))]));
                            break;
                        case "Find": Assert.Null(RunControlLanes.Find(harness.Simulation.Scene.RunControls, row.Owner, Undefined)); break;
                        case "owner read":
                            Message<ArgumentException>("The committed read carries no slot for this owner on this run-control lane.",
                                () => read.RunControl(physics, row.Owner, Undefined));
                            break;
                        default: throw new ArgumentOutOfRangeException(nameof(site), site, "No such site.");
                    }
                }
                break;
        }
    }

    /// <summary>E6b: a committed drive row read without the installed physics is refused as a missing argument, as on the baseline,
    /// not by a null dereference. Control: the same read with the physics answers the committed target.</summary>
    [Fact]
    public async Task ARowReadWithoutPhysicsIsRefused()
    {
        await using var harness = await WorkshopIntegrationHarness.Building(LaneBench(RunControlLane.RevoluteDriveTarget));
        var row = harness.Simulation.Scene.RunControls.Single(row => row.Lane == RunControlLane.RevoluteDriveTarget);
        var read = harness.Committed;
        Assert.Equal(RunControlValueKind.Scalar, read.RunControl(harness.Simulation.Scene.Physics, row).Kind);
        Assert.Equal("physics", Assert.Throws<ArgumentNullException>(() => read.RunControl(null!, row)).ParamName);
    }

    private enum SignedKey { Row }
    private enum WideKey : ulong { Row }

    /// <summary>E6c: a dense route table is built only over an unsigned enum of at most 32 bits; a signed or 64-bit key enum is refused,
    /// naming the type, before any row is stored (each delivered dense table, over byte or uint keys, is built by the runs above).</summary>
    [Fact]
    public void ADenseTableRefusesASignedKey() =>
        Assert.Contains(nameof(SignedKey), Assert.Throws<NotSupportedException>(() =>
            new DenseRoutes<SignedKey, string>(new Dictionary<SignedKey, string> { [SignedKey.Row] = "row" })).Message);

    /// <summary>E6c: the 64-bit counterpart of <see cref="ADenseTableRefusesASignedKey"/>.</summary>
    [Fact]
    public void ADenseTableRefusesAWideKey() =>
        Assert.Contains(nameof(WideKey), Assert.Throws<NotSupportedException>(() =>
            new DenseRoutes<WideKey, string>(new Dictionary<WideKey, string> { [WideKey.Row] = "row" })).Message);

    // ---- E7: connection domains --------------------------------------------------------------------------------------------------

    /// <summary>One part of each connecting kind, unconnected: a Switch (pulse out), a Counter (pulse in), a Latch (level out), a
    /// Battery, a Powered gate, two Motors, a Clutch, a rope anchor and a Weight.</summary>
    private static readonly Lazy<WorkshopInstances> Parts = new(() => new(
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(1), 0, 3, 0, 0, 0, 0, 1),
        PlacedParts.Counter(new(2), -3, 0, 0, 0, 0, 0, 1, 3),
        PlacedParts.Latch(new(3), 0, 0, 0, 0, 0, 0, 1),
        PlacedParts.Battery(new(4), 6, 3, 0),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(5), 9, 3, 0, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("motor"), new(6), -6, 4, 0, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("clutch"), new(7), -2.5f, 4, 0, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("rope_anchor"), new(8), 12, 6.5f, 0, 0, 0, 0, 1),
        WeightTests.Placed(9, 12, 3, 0, 2f),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("motor"), new(10), -6, 8, 0, 0, 0, 0, 1)));

    private static void Validate(params WorkshopConnection[] links) =>
        new WorkshopConnections(links).Validate(RuntimeTestServices.Core.Supply, Parts.Value);

    private static void RefusedAs(string message, params WorkshopConnection[] links) =>
        Assert.Equal(message, EditRefusal.Is(WorkshopEditRejection.InvalidConnection, () => Validate(links)).Message);

    private const string NoMatchingPorts = "Connection does not own matching declared ports.";

    public static TheoryData<WorkshopConnectionDomain> ConnectionDomainValues => new(Enum.GetValues<WorkshopConnectionDomain>());

    /// <summary>E7: each domain admits its real connection; the same ports under another domain, and (except the bidirectional rope)
    /// the pair swapped, are refused as not owning matching declared ports. The Workshop's prompt, labels, status text and drawn link
    /// are the values written here.</summary>
    [Theory]
    [MemberData(nameof(ConnectionDomainValues))]
    public void EveryConnectionDomainValidatesAndTalksAsToday(WorkshopConnectionDomain domain)
    {
        var (real, other, expected) = domain switch
        {
            WorkshopConnectionDomain.Activation => (new WorkshopConnection(new(1), new PortId("ActivationOut"), new(2), new PortId("ActivationIn"), domain),
                WorkshopConnectionDomain.Electrical,
                new Workshop.ConnectionView("Click a part with an ActivationIn socket. Escape cancels.", "Disconnect signal", "Activation connected.",
                    "Activation disconnected.", "#ffd899", .025f, false)),
            WorkshopConnectionDomain.Electrical => (new WorkshopConnection(new(4), new PortId("Supply"), new(5), new PortId("PowerIn"), domain),
                WorkshopConnectionDomain.Activation,
                new Workshop.ConnectionView("Click a part with a PowerIn socket. Escape cancels.", "Disconnect supply", "Supply connected.",
                    "Supply disconnected.", "#293954", .035f, false)),
            WorkshopConnectionDomain.Rope => (new WorkshopConnection(new(8), new PortId("Tie"), new(9), new PortId("Tie"), domain, 3f),
                WorkshopConnectionDomain.Electrical,
                new Workshop.ConnectionView("Click another Tie socket. Rope length is measured when connected. Escape cancels.", "Disconnect rope",
                    "Rope connected.", "Rope disconnected.", "#d69c47", .025f, true)),
            _ => (new WorkshopConnection(new(6), new PortId("Drive"), new(7), new PortId("DriveIn"), domain),
                WorkshopConnectionDomain.Electrical,
                new Workshop.ConnectionView("Click a part with a DriveIn socket. Escape cancels.", "Disconnect shaft", "Shaft connected.",
                    "Shaft disconnected.", null, 0f, false)),
        };
        Validate(real);
        RefusedAs(NoMatchingPorts, real with { Domain = other, RopeLength = null });
        if (domain != WorkshopConnectionDomain.Rope)
            RefusedAs(NoMatchingPorts, real with { Source = real.Target, Output = real.Input, Target = real.Source, Input = real.Output });
        Assert.Equal(expected, Workshop.ConnectionViewOf(domain));
        Assert.Equal((expected.Prompt, expected.Disconnect), (Workshop.ConnectionPrompt(domain), Workshop.DisconnectLabel(domain)));
    }

    public static TheoryData<string> ReachableRules => new()
    {
        "level output into a pulse input", "rope shorter than 0.05 m", "rope longer than 200 m", "length on a non-rope link",
        "second drive into one coordinate",
    };

    /// <summary>E7b: each domain rule an admitted port pair can still break refuses as today, beside its admitted control.</summary>
    [Theory]
    [MemberData(nameof(ReachableRules))]
    public void ReachableConnectionRulesRefuseAsToday(string rule)
    {
        var rope = new WorkshopConnection(new(8), new PortId("Tie"), new(9), new PortId("Tie"), WorkshopConnectionDomain.Rope, 3f);
        var drive = new WorkshopConnection(new(6), new PortId("Drive"), new(7), new PortId("DriveIn"), WorkshopConnectionDomain.Mechanical);
        const string RopeLength = "Rope length must be between 0.05 and 200 metres.";
        switch (rule)
        {
            case "level output into a pulse input":
                Validate(new WorkshopConnection(new(1), new PortId("ActivationOut"), new(2), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation));
                Assert.Equal("A level output connects only to an input that admits a level.", EditRefusal.Is(WorkshopEditRejection.LevelDrivesLevelInputOnly, () =>
                    Validate(new WorkshopConnection(new(3), new PortId("ActivationOut"), new(2), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation))).Message);
                break;
            case "rope shorter than 0.05 m": Validate(rope with { RopeLength = .05f }); RefusedAs(RopeLength, rope with { RopeLength = .04f }); break;
            case "rope longer than 200 m": Validate(rope with { RopeLength = 200f }); RefusedAs(RopeLength, rope with { RopeLength = 201f }); break;
            case "length on a non-rope link":
                var supply = new WorkshopConnection(new(4), new PortId("Supply"), new(5), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical);
                Validate(supply);
                RefusedAs("Only rope connections carry length.", supply with { RopeLength = 1f });
                break;
            default:
                Validate(drive);
                RefusedAs("Duplicate mechanical drive connection to the same coordinate role.", drive, drive with { Source = new(10) });
                break;
        }
    }

    public static TheoryData<WorkshopPortDirection> PortDirections => new(Enum.GetValues<WorkshopPortDirection>());

    /// <summary>E7c: a connection starts exactly at an Output or Bidirectional port and ends exactly at an Input or Bidirectional port.
    /// A link from an Input port, or into an Output port, is refused; a rope links its bidirectional ties either way.</summary>
    [Theory]
    [MemberData(nameof(PortDirections))]
    public void PortDirectionsStartAndEndConnections(WorkshopPortDirection direction)
    {
        var (starts, ends) = direction switch
        {
            WorkshopPortDirection.Input => (false, true),
            WorkshopPortDirection.Output => (true, false),
            _ => (true, true),
        };
        Assert.Equal((starts, ends), (WorkshopPortDirections.StartsConnection(direction), WorkshopPortDirections.EndsConnection(direction)));
        switch (direction)
        {
            case WorkshopPortDirection.Input:
                RefusedAs(NoMatchingPorts, new WorkshopConnection(new(5), new PortId("PowerIn"), new(7), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical));
                break;
            case WorkshopPortDirection.Output:
                RefusedAs(NoMatchingPorts, new WorkshopConnection(new(6), new PortId("Drive"), new(10), new PortId("Drive"), WorkshopConnectionDomain.Mechanical));
                break;
            default:
                Validate(new WorkshopConnection(new(9), new PortId("Tie"), new(8), new PortId("Tie"), WorkshopConnectionDomain.Rope, 3f));
                break;
        }
    }

    // ---- E8: parameter units -----------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(ParameterUnit.None, "")]
    [InlineData(ParameterUnit.InverseSecond, "s⁻¹")]
    [InlineData(ParameterUnit.RadianPerSecondPerNewton, "rad/s/N")]
    [InlineData(ParameterUnit.Metre, "m")]
    [InlineData(ParameterUnit.Kilogram, "kg")]
    [InlineData(ParameterUnit.Second, "s")]
    [InlineData(ParameterUnit.MetrePerSecond, "m/s")]
    [InlineData(ParameterUnit.MetrePerSecondSquared, "m/s²")]
    [InlineData(ParameterUnit.NewtonPerMetre, "N/m")]
    [InlineData(ParameterUnit.NewtonSecondPerMetre, "N·s/m")]
    [InlineData(ParameterUnit.Joule, "J")]
    [InlineData(ParameterUnit.Watt, "W")]
    [InlineData(ParameterUnit.Degree, "°")]
    [InlineData(ParameterUnit.RadianPerSecond, "rad/s")]
    [InlineData(ParameterUnit.NewtonMetre, "N·m")]
    [InlineData(ParameterUnit.Newton, "N")]
    [InlineData(ParameterUnit.MetrePerRadian, "m/rad")]
    [InlineData(ParameterUnit.RadianPerMetre, "rad/m")]
    public void EveryParameterUnitHasItsLabel(ParameterUnit unit, string label) => Assert.Equal(label, Workshop.ParameterUnits(unit));
}
