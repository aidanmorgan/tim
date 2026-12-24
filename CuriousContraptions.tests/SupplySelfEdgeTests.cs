using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-SIGNAL-NODES self-edge row, S1–S8: a supply node's output wired into one of its own inputs is a one-node cycle, judged
/// by the same rule as every longer one. A nonmonotone gate's self-edge is refused as feedback; every other self-edge is admitted, settles
/// from unpowered each tick and never powers its node. A terminal is written as <see cref="PowerIn"/> or the position of a declared
/// condition input, and gates have two and three inputs, so every declared input is covered.</summary>
public sealed class SupplySelfEdgeTests
{
    private const int PowerIn = -1;
    private const ulong Held = 1, Switched = 2, Gate = 10, Consumer = 11, NextBody = 20;

    // The synthetic graphs' node ids; each node's owner is its id + 100, so a message naming nodes instead of parts is caught.
    private const ulong SourceNode = 1, SecondSourceNode = 2, SelfNode = 3, ConsumerNode = 4, ContactNode = 5, JunctionNode = 6, UnknownNode = 99;

    private static readonly LogicGateOperation[] MonotoneOperations = [LogicGateOperation.And, LogicGateOperation.Or];
    private static readonly LogicGateOperation[] NonmonotoneOperations = [LogicGateOperation.Xor, LogicGateOperation.Nor, LogicGateOperation.Nand];

    public static TheoryData<LogicGateOperation, int, int> MonotoneTerminals => Terminals(MonotoneOperations);
    public static TheoryData<LogicGateOperation, int, int> NonmonotoneTerminals => Terminals(NonmonotoneOperations);

    /// <summary>Each operation with two and three declared inputs, on its PowerIn and on every declared input.</summary>
    private static TheoryData<LogicGateOperation, int, int> Terminals(LogicGateOperation[] operations)
    {
        var rows = new TheoryData<LogicGateOperation, int, int>();
        foreach (var operation in operations)
            for (var inputs = 2; inputs <= 3; inputs++)
                for (var terminal = PowerIn; terminal < inputs; terminal++) rows.Add(operation, inputs, terminal);
        return rows;
    }

    private static readonly ElectricalSourceDeclaration[] Sources = [Source(70, SourceNode), Source(71, SecondSourceNode)];
    private static ElectricalSourceDeclaration Source(ulong id, ulong node) =>
        new(new(id), Owner(node), new(0f), new(100f), 0f, ElectricalEnable.Enabled, ElectricalSourcePayment.Unlimited);
    private static GpuBodyId Owner(ulong node) => new(node + 100);

    private static SupplyNodeDeclaration Node(ulong id, SupplyNodeKind kind) => new(new(id), Owner(id), kind);
    private static SupplyNodeDeclaration GateNode(LogicGateOperation operation, int inputs) =>
        new(new(SelfNode), Owner(SelfNode), SupplyNodeKind.LogicGate, Operation: operation, InputCount: inputs);

    /// <summary>Both sources, <paramref name="self"/> and a consumer.</summary>
    private static SupplyNodeDeclaration[] Nodes(SupplyNodeDeclaration self) =>
    [
        new(new(SourceNode), Owner(SourceNode), SupplyNodeKind.Source, Sources[0].Id),
        new(new(SecondSourceNode), Owner(SecondSourceNode), SupplyNodeKind.Source, Sources[1].Id),
        self, Node(ConsumerNode, SupplyNodeKind.Consumer)
    ];

    private static SupplyEdge Edge(ulong source, ulong target, int terminal = PowerIn) => terminal == PowerIn
        ? new(new(source), new(target), SupplyTerminal.PowerIn)
        : new(new(source), new(target), SupplyTerminal.Input, terminal);

    private static ISupplyTopology Topology(SupplyNodeDeclaration[] nodes, params SupplyEdge[] edges) =>
        RuntimeTestServices.Core.Supply.CreateTopology(nodes, edges);
    private static CompiledSupplyGraph Graph(SupplyNodeDeclaration[] nodes, params SupplyEdge[] edges) =>
        new(nodes, edges, Sources, [], [], [], [], [], []);

    private static PortId Socket(int terminal) => terminal == PowerIn ? new("PowerIn") : SupplyLogicNodeTests.Socket(terminal);
    private static WorkshopConnection Link(ulong source, ulong target, int terminal = PowerIn) =>
        new(new(source), new PortId("Supply"), new(target), Socket(terminal), WorkshopConnectionDomain.Electrical);

    /// <summary>The fixture gate feeding a Powered gate. Battery 1, always enabled, feeds the <paramref name="held"/> terminals; battery
    /// 2, disabled at Run, feeds the <paramref name="switched"/> one.</summary>
    private static WorkshopConstruction Machine(int[] held, int switched, params int[] self) =>
        new(new(2), WorkshopCadenceSettings.Default(), new(
            PlacedParts.Battery(new(Held), -8, 3, 0),
            PlacedParts.Battery(new(Switched), -5, 3, 0, enabled: ElectricalEnable.Disabled),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, SupplyLogicNodeTests.Kind, new(Gate), 3, 3, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(Consumer), 9, 3, 0, 0, 0, 0, 1)),
            Connections: new([.. held.Select(terminal => Link(Held, Gate, terminal)), .. self.Select(terminal => Link(Gate, Gate, terminal)),
                Link(Switched, Gate, switched), Link(Gate, Consumer)]));

    private static (GpuBodyId, RunControlValue)[] Set(ElectricalEnable enable) => [(new(Switched), RunControlValue.Of(enable))];
    private static ElectricalLogicRead Logic(WorkshopRead read) => BothGateTests.Logic(read, Gate);
    private static bool ConsumerPowered(WorkshopRead read) =>
        read.Presentation.Actuators.ToArray().Single(row => row.Owner.Value == Consumer).SupplyClosed;

    /// <summary>S1. Failure: the self-edge refused as an invalid connection, which tells the player nothing about the loop. Control: the
    /// same graph without the self-edge is created.</summary>
    [Theory]
    [MemberData(nameof(NonmonotoneTerminals))]
    public void ASelfEdgeOnANonmonotoneLogicNodeIsRefusedAsFeedback(LogicGateOperation operation, int inputs, int terminal)
    {
        var nodes = Nodes(GateNode(operation, inputs));
        SupplyEdge[] open = [Edge(SourceNode, SelfNode), Edge(SelfNode, ConsumerNode)];
        Assert.Equal(open, Topology(nodes, open).Edges);
        var refusal = Assert.Throws<SupplyTopologyException>(() => Topology(nodes, [.. open, Edge(SelfNode, SelfNode, terminal)]));
        Assert.Equal(SupplyTopologyRefusal.NonmonotoneFeedback, refusal.Reason);
        Assert.Equal("Break the wire loop through parts 103. This gate's output cannot feed its own inputs.", refusal.Message);
    }

    /// <summary>S2 on the worker. Every terminal the gate needs besides the self-fed one is powered (an Or self-fed on a condition gets
    /// only its PowerIn, since any other condition would power it), so its own output is all it lacks. Failure: the gate powers itself,
    /// at Run or once battery 2 has powered it. Control: battery 2 on the self-fed terminal powers the gate and the consumer.</summary>
    [Theory]
    [MemberData(nameof(MonotoneTerminals))]
    public async Task ASelfEdgeOnAMonotoneLogicNodeIsAdmittedAndNeverPowersItself(LogicGateOperation operation, int inputs, int terminal)
    {
        int[] held = operation == LogicGateOperation.Or && terminal != PowerIn
            ? [PowerIn] : [.. Enumerable.Range(PowerIn, inputs + 1).Where(other => other != terminal)];
        var phases = await SupplyLogicNodeTests.RunPhases(SupplyLogicNodeTests.Entry(operation, inputs), () => Machine(held, terminal, terminal),
            ([], 60), (Set(ElectricalEnable.Enabled), 3), (Set(ElectricalEnable.Disabled), 60));
        void Off(WorkshopRead read)
        {
            var logic = Logic(read);
            Assert.Equal((false, false), (logic.Active, ConsumerPowered(read)));
            Assert.Equal(held.Contains(PowerIn), logic.Supplied);
            for (var input = 0; input < inputs; input++) Assert.Equal(held.Contains(input), logic.IsPowered(input));
        }
        Assert.All(phases[0], Off);
        Assert.All(phases[1], read => Assert.Equal((true, true), (Logic(read).Active, ConsumerPowered(read))));
        Assert.All(phases[2], Off);
    }

    /// <summary>S3. An Or gate supplied on PowerIn and self-fed on one input follows a source on another. Failure: the gate holds itself
    /// on after the source is disabled. While it is on, its self-fed input reads powered, so the self-wire is live when the source goes;
    /// off before enabling, and off from the first committed tick after disabling.</summary>
    [Theory]
    [InlineData(2, 0, 1)]
    [InlineData(2, 1, 0)]
    [InlineData(3, 0, 2)]
    [InlineData(3, 2, 1)]
    public async Task AnOrNodeFeedingItselfFollowsItsOtherInputAndForgetsIt(int inputs, int self, int other)
    {
        var phases = await SupplyLogicNodeTests.RunPhases(SupplyLogicNodeTests.Entry(LogicGateOperation.Or, inputs), () => Machine([PowerIn], other, self),
            ([], 3), (Set(ElectricalEnable.Enabled), 3), (Set(ElectricalEnable.Disabled), 60));
        void Follows(WorkshopRead read, bool on)
        {
            var logic = Logic(read);
            Assert.Equal((true, on, on), (logic.Supplied, logic.Active, ConsumerPowered(read)));
            Assert.Equal((on, on), (logic.IsPowered(self), logic.IsPowered(other)));
        }
        Assert.All(phases[0], read => Follows(read, false));
        Assert.All(phases[1], read => Follows(read, true));
        Assert.All(phases[2], read => Follows(read, false));
    }

    /// <summary>S4. An Impact switch self-fed on PowerIn. Failure: a closed contact passes its own output round and stays powered.
    /// Closed: unpowered until the battery on the same PowerIn is enabled, powered while it is, unpowered again after. Open (no ball): the
    /// enabled battery does not pass either. The same self-edge on an Input terminal is refused in S7.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AContactFeedingItsOwnPowerInIsAdmittedAndInert(bool closed)
    {
        const ulong Switch = 3, Ball = 4;
        var parts = new List<IWorkshopInstance>
        {
            PlacedParts.Battery(new(Switched), -5, 3, 0, enabled: ElectricalEnable.Disabled),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(Switch), 0, 1, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(Consumer), 9, 3, 0, 0, 0, 0, 1)
        };
        if (closed) parts.Add(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(Ball), 0, 3, 0, 0, 0, 0, 1));
        var phases = await WorkshopIntegrationHarness.ObservePhases(new(new(2), WorkshopCadenceSettings.Default(), new([.. parts]),
                Connections: new(Link(Switched, Switch), Link(Switch, Switch), Link(Switch, Consumer))),
            ([], 180), (Set(ElectricalEnable.Enabled), 3), (Set(ElectricalEnable.Disabled), 60));
        bool Latched(WorkshopRead read) => Enumerable.Range(0, read.Activations.Count).Select(i => read.Activations[i])
            .Any(row => row.Owner.Value == Switch && row.Phase == ActivationPhase.Latched);
        Assert.Equal(closed, Latched(phases[0][^60])); // the contact has been closed (or open) for the last second of the unpowered phase
        Assert.All(phases[0], read => Assert.False(ConsumerPowered(read)));
        Assert.All(phases[1], read => Assert.Equal(closed, ConsumerPowered(read)));
        Assert.All(phases[2], read => Assert.False(ConsumerPowered(read)));
    }

    private static WorkshopSavedConstruction Load(byte[] save) => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands,
        RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements.Append(SupplyLogicNodeTests.Kind).ToHashSet(), save);

    /// <summary>S5. A three-input nonmonotone gate's self-wire on each terminal, at each boundary: the edit, the save load and the main
    /// compile name the feedback, and direct graph construction refuses the cycle. Failure: one boundary admits it or reports another
    /// reason. Control: the same machine without the self-wire is built first, and stays installed and saved as it was.</summary>
    [Theory]
    [InlineData(LogicGateOperation.Xor)]
    [InlineData(LogicGateOperation.Nor)]
    [InlineData(LogicGateOperation.Nand)]
    public async Task ANonmonotoneSelfWireIsRefusedInEditSaveCompileAndGraphConstruction(LogicGateOperation operation)
    {
        var entry = SupplyLogicNodeTests.Entry(operation, 3);
        await using var device = new WorkshopGpuDevice(new CuriousContraptions.Simulation.BrowserGpuTransport(new EventRingPublication()), new(101, 206));
        await using var simulation = new WorkshopSimulation(device, new WorkshopPhysicsEngineTests.StepClock(), CompiledSceneFixture.EmptyWorkshop,
            new(1), new WorkshopPhysicsEngineTests.NoInstallation(), GpuDeviceOwnership.Borrowed);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Initialize()).Outcome);
        var (open, save, scene) = SupplyLogicNodeTests.Scoped(entry, () =>
        {
            var machine = Machine([PowerIn, 0, 1], 2);
            return (machine, WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(machine, new(NextBody))),
                CompiledSceneFixture.Compile(machine));
        });
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Construct(scene)).Outcome);
        var installed = simulation.Scene;

        var reloaded = SupplyLogicNodeTests.Scoped(entry, () =>
        {
            for (var terminal = PowerIn; terminal < 3; terminal++)
            {
                var looped = open with { Connections = open.Connections.With(Link(Gate, Gate, terminal)) };
                EditRefusal.Is(WorkshopEditRejection.NonmonotoneFeedback,
                    () => looped.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
                var refusal = SaveFixture.Refused(WorkshopSaveRejection.InvalidConnection, () => Load(SaveFixture.Forged(looped, NextBody)));
                Assert.Equal(WorkshopEditRejection.NonmonotoneFeedback, Assert.IsType<WorkshopEditRejectedException>(refusal.InnerException).Reason);
                EditRefusal.Is(WorkshopEditRejection.NonmonotoneFeedback, () => CompiledSceneFixture.Compile(looped));
            }
            return Load(save).Construction;
        });
        Assert.Equal(installed, simulation.Scene);
        Assert.Equal(open, reloaded);

        var nodes = Nodes(GateNode(operation, 3));
        _ = Graph(nodes, Edge(SourceNode, SelfNode));
        for (var terminal = PowerIn; terminal < 3; terminal++)
        {
            var self = Edge(SelfNode, SelfNode, terminal);
            Assert.Equal("A nonmonotone electrical gate lies on a directed cycle.",
                Assert.Throws<ArgumentException>(() => Graph(nodes, Edge(SourceNode, SelfNode), self)).Message);
        }
    }

    /// <summary>Whether <paramref name="observed"/> is powered, the same on three successive solves of <paramref name="graph"/>, with the
    /// first source enabled, the second as given and every contact closed or open.</summary>
    private static bool Settled(CompiledSupplyGraph graph, ulong observed, bool second, bool closed = false)
    {
        var controls = new WorkshopTickControls([ElectricalEnable.Enabled, second ? ElectricalEnable.Enabled : ElectricalEnable.Disabled]);
        var electrical = new PhysicsElectricalRead([.. Sources.Select(source => new ElectricalSourceRead(source.Id, source.Owner, default,
            new(0f), ElectricalEnable.Enabled, 0, new(0f), ElectricalSourcePayment.Unlimited))]);
        var solves = Enumerable.Range(0, 3).Select(_ =>
            graph.Resolve(controls, _ => closed, electrical, new PhysicsEnergyStoreRead([])).Outputs.IsPowered(new(observed))).ToArray();
        return Assert.Single(solves.Distinct());
    }

    /// <summary>S2–S4 as law, over three declaration orders. (a) An Or fed by nothing but itself on PowerIn and one input is unpowered,
    /// although powered would satisfy its equation too: the least fixed point. (b) An Or self-fed on an input follows the second source on
    /// another and drops it on the first solve after. (c) A closed contact self-fed on PowerIn passes its source, an open one does not.
    /// (d) An And self-fed on one input, all else powered, never powers its consumer; its control, the second source on that input too,
    /// does. (e) A junction fed by nothing but itself is unpowered. Failure in each: the self-edge counts as power already present.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void ASelfEdgedNodeSettlesFromUnpoweredInASyntheticGraph(int inputs)
    {
        for (var order = 0; order < 3; order++)
        {
            SupplyNodeDeclaration[] Ordered(SupplyNodeDeclaration self)
            {
                var nodes = Nodes(self);
                return order switch { 0 => nodes, 1 => [.. nodes.Reverse()], _ => [.. nodes.Skip(2), .. nodes.Take(2)] };
            }
            var or = Ordered(GateNode(LogicGateOperation.Or, inputs));
            var and = Ordered(GateNode(LogicGateOperation.And, inputs));
            for (var self = 0; self < inputs; self++)
            {
                Assert.False(Settled(Graph(or, Edge(SelfNode, SelfNode), Edge(SelfNode, SelfNode, self)), SelfNode, second: true)); // (a)

                var other = (self + 1) % inputs;
                var following = Graph(or, Edge(SourceNode, SelfNode), Edge(SelfNode, SelfNode, self), Edge(SecondSourceNode, SelfNode, other),
                    Edge(SelfNode, ConsumerNode)); // (b)
                Assert.True(Settled(following, ConsumerNode, second: true));
                Assert.False(Settled(following, ConsumerNode, second: false));

                SupplyEdge[] lacking = [Edge(SourceNode, SelfNode), Edge(SelfNode, SelfNode, self), Edge(SelfNode, ConsumerNode),
                    .. Enumerable.Range(0, inputs).Where(input => input != self).Select(input => Edge(SecondSourceNode, SelfNode, input))]; // (d)
                Assert.False(Settled(Graph(and, lacking), ConsumerNode, second: true));
                Assert.True(Settled(Graph(and, [.. lacking, Edge(SecondSourceNode, SelfNode, self)]), ConsumerNode, second: true));
            }
            var contact = Graph(Ordered(Node(SelfNode, SupplyNodeKind.Contact)), Edge(SourceNode, SelfNode), Edge(SelfNode, SelfNode),
                Edge(SelfNode, ConsumerNode)); // (c)
            Assert.True(Settled(contact, ConsumerNode, second: false, closed: true));
            Assert.False(Settled(contact, ConsumerNode, second: false, closed: false));
            Assert.False(Settled(Graph(Ordered(Node(SelfNode, SupplyNodeKind.Junction)), Edge(SelfNode, SelfNode)), SelfNode, second: true)); // (e)
        }
    }

    /// <summary>S6. A three-input gate's admitted self-wire, on PowerIn and on its last input, survives a save and load, runs on the worker
    /// and Resets to the built state. The Or is powered through another input while it runs and the And is not (its own output is what it
    /// lacks). Failure: the self-wire dropped by the save, refused by the worker, or left powering the gate after Reset.</summary>
    [Theory]
    [InlineData(LogicGateOperation.And, PowerIn, false)]
    [InlineData(LogicGateOperation.And, 2, false)]
    [InlineData(LogicGateOperation.Or, 2, true)]
    public async Task AMonotoneSelfWireSurvivesSaveLoadRunAndReset(LogicGateOperation operation, int self, bool powered)
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        var entries = PartRegistry.Read(RuntimeTestServices.Bundle, BundleSchema.WriteEntries([SupplyLogicNodeTests.Entry(operation, 3)]));
        using var physics = DeclaredPhysics.Scoped(entries);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend(entries.Select(read => (new PartId(read.Metadata.Id), read.Ports))));
        int[] held = [.. Enumerable.Range(PowerIn, 4).Where(terminal => terminal != self)];
        var saved = new WorkshopSavedConstruction(Machine(held, self, self), new(NextBody));
        var loaded = Load(WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved));
        Assert.Equal(saved, loaded);
        Assert.Contains(Link(Gate, Gate, self), loaded.Construction.Connections);

        await harness.Require(WorkshopCommandKind.Construct, loaded.Construction);
        var built = harness.Committed;
        await harness.Run();
        var ran = (await harness.Advance(60))[^1];
        Assert.Equal((powered, powered), (Logic(ran).Active, ConsumerPowered(ran)));
        Assert.NotEqual(Logic(built), Logic(ran)); // Reset has something to restore
        await harness.Reset();
        NoFixedCapacityTests.AssertSameState(built, harness.Committed, "self-wired gate Reset");
        Assert.Equal(built.Presentation.Logic.ToArray(), harness.Committed.Presentation.Logic.ToArray());
        Assert.Equal(built.Presentation.Actuators.ToArray(), harness.Committed.Presentation.Actuators.ToArray());
    }

    public enum BadEdge
    {
        UnknownSource, UnknownTarget, Duplicate, DuplicateSelf, FromConsumer, IntoSource, InputOnContact, InputOnConsumer,
        ContactSelfInput, JunctionSelfInput, SourceSelf, ConsumerSelf, SelfPastLastInput
    }

    /// <summary>S7. Failure: removing the self-edge refusal lets another bad edge through, or gives it another reason. Control: the same
    /// graph without the bad edge is created; for the duplicated self-edge that graph holds the self-edge once.</summary>
    [Theory]
    [InlineData(BadEdge.UnknownSource)]
    [InlineData(BadEdge.UnknownTarget)]
    [InlineData(BadEdge.Duplicate)]
    [InlineData(BadEdge.DuplicateSelf)]
    [InlineData(BadEdge.FromConsumer)]
    [InlineData(BadEdge.IntoSource)]
    [InlineData(BadEdge.InputOnContact)]
    [InlineData(BadEdge.InputOnConsumer)]
    [InlineData(BadEdge.ContactSelfInput)]
    [InlineData(BadEdge.JunctionSelfInput)]
    [InlineData(BadEdge.SourceSelf)]
    [InlineData(BadEdge.ConsumerSelf)]
    [InlineData(BadEdge.SelfPastLastInput)]
    public void InvalidConnectionStillRefusesEveryOtherBadEdge(BadEdge fault)
    {
        SupplyNodeDeclaration[] nodes = [.. Nodes(GateNode(LogicGateOperation.Or, 3)), Node(ContactNode, SupplyNodeKind.Contact),
            Node(JunctionNode, SupplyNodeKind.Junction)];
        SupplyEdge[] good = [Edge(SourceNode, SelfNode), Edge(SelfNode, SelfNode, 2)];
        var bad = fault switch
        {
            BadEdge.UnknownSource => Edge(UnknownNode, SelfNode),
            BadEdge.UnknownTarget => Edge(SourceNode, UnknownNode),
            BadEdge.Duplicate => good[0],
            BadEdge.DuplicateSelf => good[1],
            BadEdge.FromConsumer => Edge(ConsumerNode, SelfNode),
            BadEdge.IntoSource => Edge(SelfNode, SourceNode),
            BadEdge.InputOnContact => Edge(SourceNode, ContactNode, 0),
            BadEdge.InputOnConsumer => Edge(SourceNode, ConsumerNode, 0),
            BadEdge.ContactSelfInput => Edge(ContactNode, ContactNode, 0),
            BadEdge.JunctionSelfInput => Edge(JunctionNode, JunctionNode, 0),
            BadEdge.SourceSelf => Edge(SourceNode, SourceNode),
            BadEdge.ConsumerSelf => Edge(ConsumerNode, ConsumerNode),
            BadEdge.SelfPastLastInput => Edge(SelfNode, SelfNode, 3),
            _ => throw new ArgumentOutOfRangeException(nameof(fault))
        };
        Assert.Equal(good, Topology(nodes, good).Edges);
        // An edge the graph already has is a good edge given twice, so it has its own reason.
        var reason = fault is BadEdge.Duplicate or BadEdge.DuplicateSelf ? SupplyTopologyRefusal.DuplicateConnection : SupplyTopologyRefusal.InvalidConnection;
        Assert.Equal(reason, Assert.Throws<SupplyTopologyException>(() => Topology(nodes, [.. good, bad])).Reason);
    }

    /// <summary><paramref name="entry"/> with <paramref name="edges"/> added to its declared supply graph.</summary>
    private static BundleEntry With(BundleEntry entry, params SupplyConnection[] edges)
    {
        var graph = entry.Electrical!.SupplyGraph;
        return entry with { Electrical = entry.Electrical with { SupplyGraph = graph with { Edges = [.. graph.Edges, .. edges] } } };
    }
    private static SupplyConnection Declared(LocalSupplyNodeId source, LocalSupplyNodeId target, int terminal = PowerIn) =>
        new(new(source, SupplyTerminal.Output), terminal == PowerIn ? new(target, SupplyTerminal.PowerIn)
            : new(target, SupplyTerminal.Input, SupplyLogicNodeTests.Input(terminal)));
    /// <summary>The delivered part <paramref name="part"/> with its one <typeparamref name="T"/> node declared to feed itself.</summary>
    private static BundleEntry SelfFed<T>(string part, int terminal = PowerIn) where T : SupplyNodeDescriptor
    {
        var entry = TestBundle.Entry(new PartId(part));
        var node = entry.Electrical!.SupplyGraph.Nodes.OfType<T>().Single().Id;
        return With(entry, Declared(node, node, terminal));
    }
    private static void Admitted(BundleEntry entry) => Assert.Empty(SupplyBundleValidation.Validate(entry));
    private static void Refused(string field, BundleEntry entry) =>
        Assert.EndsWith(".SupplyGraph." + field, Assert.Single(SupplyBundleValidation.Validate(entry)).Detail, StringComparison.Ordinal);

    /// <summary>S8. A package's declared self-edge meets the same rule at bundle admission, and only that rule: a monotone gate on any
    /// terminal, a contact and a junction are admitted, a nonmonotone gate is a cycle, and an edge no terminal takes, or one declared
    /// twice, is still a terminal fault. An input whose only feed is the gate's own output counts as fed, as by any internal edge; without
    /// that edge it is unbound. Control: a declared two-node Xor cycle, refused as before, and admitted without its return edge.</summary>
    [Fact]
    public void ADeclaredInternalSelfEdgeFollowsTheCycleRule()
    {
        LocalSupplyNodeId logic = new("logic"), second = new("second");
        for (var inputs = 2; inputs <= 3; inputs++)
            for (var terminal = PowerIn; terminal < inputs; terminal++)
            {
                foreach (var operation in MonotoneOperations)
                    Admitted(With(SupplyLogicNodeTests.Entry(operation, inputs), Declared(logic, logic, terminal)));
                foreach (var operation in NonmonotoneOperations)
                    Refused("NonmonotoneCycle", With(SupplyLogicNodeTests.Entry(operation, inputs), Declared(logic, logic, terminal)));
            }
        Assert.Empty(BundleValidator.Validate([new("fixture", With(SupplyLogicNodeTests.Entry(LogicGateOperation.Or, 3), Declared(logic, logic, 2)))]));
        Assert.EndsWith(".SupplyGraph.NonmonotoneCycle", Assert.Single(BundleValidator.Validate(
            [new("fixture", With(SupplyLogicNodeTests.Entry(LogicGateOperation.Xor, 3), Declared(logic, logic, 2)))])).Detail, StringComparison.Ordinal);

        Admitted(SelfFed<SupplyContactDescriptor>("switch"));
        Admitted(SelfFed<SupplyJunctionDescriptor>("linear_pusher"));
        Refused("Edge.Terminal", SelfFed<SupplyContactDescriptor>("switch", terminal: 0));
        Refused("Edge.Terminal", SelfFed<SupplySourceDescriptor>("battery"));
        Refused("Edge.Terminal", SelfFed<SupplyConsumerDescriptor>("powered_gate"));
        Refused("Edge.Terminal", With(SupplyLogicNodeTests.Entry(LogicGateOperation.Or, 3), Declared(logic, logic, 2), Declared(logic, logic, 2)));

        var three = SupplyLogicNodeTests.Entry(LogicGateOperation.Or, 3);
        var unsocketed = three with
        {
            Ports = [.. three.Ports.Where(port => port.Id != Socket(2))],
            Electrical = three.Electrical! with
            {
                SupplyGraph = three.Electrical.SupplyGraph with { Ports = [.. three.Electrical.SupplyGraph.Ports.Where(binding => binding.Port != Socket(2))] }
            }
        };
        Refused("Logic.InputBinding", unsocketed);
        Admitted(With(unsocketed, Declared(logic, logic, 2)));

        var xor = SupplyLogicNodeTests.Entry(LogicGateOperation.Xor, 2);
        var chained = With(xor with
        {
            Electrical = xor.Electrical! with
            {
                SupplyGraph = xor.Electrical.SupplyGraph with
                {
                    Nodes = [.. xor.Electrical.SupplyGraph.Nodes,
                        new SupplyLogicDescriptor(second, LogicGateOperation.Xor, [SupplyLogicNodeTests.Input(0), SupplyLogicNodeTests.Input(1)])]
                }
            }
        }, Declared(logic, second, 0), Declared(logic, second, 1));
        Admitted(chained);
        Refused("NonmonotoneCycle", With(chained, Declared(second, logic)));
    }
}
