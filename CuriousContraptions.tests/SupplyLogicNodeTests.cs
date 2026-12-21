using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using Google.FlatBuffers;
using Wire = CuriousContraptions.Wire;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-CAPABILITY-INSTANCES D6, rows Q5 and Q24: the supply logic node declares two or more condition inputs, each bound to
/// one socket, and its operation reads them all. Fixtures are parts no package matches: a three-input node and a forty-input node,
/// both made from the Both gate's body with their own sockets. Every outcome runs the production compiler, supply graph and Run.</summary>
public sealed class SupplyLogicNodeTests
{
    private static readonly PartId Kind = new("s_condition_node_fixture");
    private const ulong Gate = 10, Consumer = 11, PowerBattery = 9;
    private static readonly bool[] SuppliedThenUnsupplied = [true, false];
    // D6 word layouts: forty inputs all powered; the same with input 33 (bit 1 of word 1) unpowered; a two-input read with only
    // input 0 powered.
    private static readonly uint[] FortyPowered = [0xFFFFFFFFu, 0xFFu], FortyWithout33 = [0xFFFFFFFFu, 0xFDu], PairFirstOnly = [0b01u];

    /// <summary>A part with one logic node of <paramref name="operation"/> over <paramref name="count"/> declared inputs, socket
    /// <c>Condition{i}</c> bound to input <c>c{i}</c>; <paramref name="reversed"/> declares the input list in reverse order.</summary>
    private static BundleEntry Entry(LogicGateOperation operation, int count, bool reversed = false)
    {
        var source = TestBundle.Entry(new PartId("both_gate"));
        var template = source.Ports.Single(port => port.Id == GatePorts.First);
        var sockets = Enumerable.Range(0, count).Select(Socket).ToArray();
        var inputs = Enumerable.Range(0, count).Select(Input).ToArray();
        return source with
        {
            Metadata = source.Metadata with { Id = Kind.Value },
            Ports = [.. source.Ports.Where(port => port.Id == PortId.PowerIn || port.Id == PortId.Supply),
                .. sockets.Select((id, i) => template with { Id = id, Presentation = new(id.Value, SocketGlyph.Text),
                    LocalPosition = new(-.94f, .35f - .7f * i / Math.Max(1, count - 1), 0f) })],
            Electrical = new(new SupplyGraphDescriptor(
                [new SupplyLogicDescriptor(new("logic"), operation, reversed ? [.. inputs.Reverse()] : inputs)], [],
                [new(PortId.PowerIn, new(new("logic"), SupplyTerminal.PowerIn)), new(PortId.Supply, new(new("logic"), SupplyTerminal.Output)),
                 .. sockets.Select((id, i) => new SupplyPortBinding(id, new(new("logic"), SupplyTerminal.Input, inputs[i])))])),
            Presentation = source.Presentation with { Bindings = [] }
        };
    }

    private static PortId Socket(int i) => new($"Condition{i}");
    private static LocalSupplyInputId Input(int i) => new($"c{i}");
    private static WorkshopConnection Link(ulong source, ulong target, PortId input) =>
        new(new(source), PortId.Supply, new(target), input, WorkshopConnectionDomain.Electrical);

    /// <summary>Runs <paramref name="act"/> with the admitted fixture part installed beside the delivered bundle, and only then.</summary>
    private static T Scoped<T>(BundleEntry entry, Func<T> act)
    {
        Assert.Empty(BundleValidator.Validate([new("fixture", entry)]));
        var entries = PartRegistry.Read(RuntimeTestServices.Bundle, BundleSchema.WriteEntries([entry]));
        using var physics = DeclaredPhysics.Scoped(entries);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend(entries.Select(read => (new PartId(read.Metadata.Id), read.Ports))));
        return act();
    }

    /// <summary>Builds <paramref name="machine"/> with the fixture installed, runs it, and applies each phase's run controls before
    /// advancing that phase's ticks; returns each phase's committed reads.</summary>
    private static async Task<List<List<WorkshopRead>>> RunPhases(BundleEntry entry, Func<WorkshopConstruction> machine,
        params ((GpuBodyId Owner, RunControlValue Value)[] Controls, int Ticks)[] phases)
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        Assert.Empty(BundleValidator.Validate([new("fixture", entry)]));
        var entries = PartRegistry.Read(RuntimeTestServices.Bundle, BundleSchema.WriteEntries([entry]));
        using var physics = DeclaredPhysics.Scoped(entries);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend(entries.Select(read => (new PartId(read.Metadata.Id), read.Ports))));
        await harness.Require(WorkshopCommandKind.Construct, machine());
        await harness.Run();
        var result = new List<List<WorkshopRead>>();
        foreach (var (controls, ticks) in phases)
        {
            foreach (var (owner, value) in controls)
                await harness.Require(WorkshopCommandKind.ConfigureRunControl,
                    runControl: WorkshopIntegrationHarness.RunControl(harness.Simulation.Scene, owner, value));
            result.Add(await harness.Advance(ticks));
        }
        return result;
    }

    /// <summary>The three-input machine: batteries 1–3 feed conditions 0–2, battery 9 the node's PowerIn, and the node's output a
    /// Powered gate. Every battery starts disabled.</summary>
    private static WorkshopConstruction ThreeInputMachine() => new(new(2), WorkshopCadenceSettings.Default(), new(
        PlacedParts.Battery(new(1), -14, 3, 0, enabled: ElectricalEnable.Disabled),
        PlacedParts.Battery(new(2), -11, 3, 0, enabled: ElectricalEnable.Disabled),
        PlacedParts.Battery(new(3), -8, 3, 0, enabled: ElectricalEnable.Disabled),
        PlacedParts.Battery(new(PowerBattery), -5, 3, 0, enabled: ElectricalEnable.Disabled),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, Kind, new(Gate), 3, 3, 0, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(Consumer), 9, 3, 0, 0, 0, 0, 1)),
        Connections: new(Link(1, Gate, Socket(0)), Link(2, Gate, Socket(1)), Link(3, Gate, Socket(2)),
            Link(PowerBattery, Gate, PortId.PowerIn), Link(Gate, Consumer, PortId.PowerIn)));

    /// <summary>Q5 expected outputs, indexed by the powered conditions as bits (condition 0 is bit 0): 000, 100, 010, 110, 001, 101,
    /// 011, 111 written first-to-last. Written from D6 and requirement element-135, never read from the route table.</summary>
    public static TheoryData<LogicGateOperation, bool[], bool> Operations => new()
    {
        { LogicGateOperation.And, [false, false, false, false, false, false, false, true], false },
        { LogicGateOperation.Or, [false, true, true, true, true, true, true, true], false },
        { LogicGateOperation.Nor, [true, false, false, false, false, false, false, false], false },
        { LogicGateOperation.Nand, [true, true, true, true, true, true, true, false], false },
        { LogicGateOperation.Xor, [false, true, true, false, true, false, false, false], false },
        { LogicGateOperation.And, [false, false, false, false, false, false, false, true], true },
        { LogicGateOperation.Xor, [false, true, true, false, true, false, false, false], true },
    };

    private static bool Enabled(int mask, ulong battery) => (mask & (1 << (int)(battery - 1))) != 0;

    /// <summary>Q5: a three-input node of each operation, PowerIn supplied, steps through all eight condition combinations; its output
    /// and the Powered gate it feeds follow the operation's table, and its read reports exactly the powered conditions at their declared
    /// positions. Control: the same eight combinations with PowerIn unsupplied leave the output off. Reversing the declared input list
    /// (And and Xor rows) changes no output; the read then reports condition k at the position k holds in the reversed list.</summary>
    [Theory]
    [MemberData(nameof(Operations))]
    public async Task EveryOperationFollowsItsTableOverEveryThreeInputCombination(LogicGateOperation operation, bool[] expected, bool reversed)
    {
        var rows = SuppliedThenUnsupplied.SelectMany(supplied => Enumerable.Range(0, 8).Select(mask => (Mask: mask, Supplied: supplied))).ToArray();
        var steps = new List<((GpuBodyId, RunControlValue)[], int)>();
        var previous = (Mask: 0, Supplied: false);
        foreach (var row in rows)
        {
            var changed = new List<(GpuBodyId, RunControlValue)>();
            foreach (var battery in new ulong[] { 1, 2, 3 })
                if (Enabled(row.Mask, battery) != Enabled(previous.Mask, battery))
                    changed.Add((new(battery), RunControlValue.Of(Enabled(row.Mask, battery) ? ElectricalEnable.Enabled : ElectricalEnable.Disabled)));
            if (row.Supplied != previous.Supplied)
                changed.Add((new(PowerBattery), RunControlValue.Of(row.Supplied ? ElectricalEnable.Enabled : ElectricalEnable.Disabled)));
            steps.Add(([.. changed], 3));
            previous = row;
        }
        var phases = await RunPhases(Entry(operation, 3, reversed), ThreeInputMachine, [.. steps]);
        for (var i = 0; i < rows.Length; i++)
        {
            var (mask, supplied) = rows[i];
            var on = supplied && expected[mask];
            var read = phases[i][^1];
            var logic = BothGateTests.Logic(read, Gate);
            var consumer = read.Presentation.Actuators.ToArray().Single(row => row.Owner.Value == Consumer).SupplyClosed;
            Assert.Equal((supplied, on, on), (logic.Supplied, logic.Active, consumer));
            Assert.Equal(3, logic.InputCount);
            for (var position = 0; position < 3; position++)
            {
                var condition = reversed ? 2 - position : position;
                Assert.Equal((mask & (1 << condition)) != 0, logic.IsPowered(position));
            }
        }
    }

    /// <summary>Q5 refusals at bundle admission: a node with fewer than two inputs, one naming an input twice, one whose declared input
    /// no socket binds, and a socket bound to an input the node does not declare. Control: the three-input fixture is admitted.</summary>
    [Fact]
    public void ALogicNodeNeedsTwoOrMoreDistinctInputsEachBoundToOneSocket()
    {
        var entry = Entry(LogicGateOperation.And, 3);
        Assert.Empty(SupplyBundleValidation.Validate(entry));
        var graph = entry.Electrical!.SupplyGraph!;
        BundleEntry WithGraph(SupplyGraphDescriptor changed) => entry with { Electrical = entry.Electrical with { SupplyGraph = changed } };
        SupplyGraphDescriptor WithInputs(params LocalSupplyInputId[] inputs) =>
            graph with { Nodes = [new SupplyLogicDescriptor(new("logic"), LogicGateOperation.And, inputs)] };
        void Refused(BundleEntry candidate, string field) =>
            Assert.Contains(SupplyBundleValidation.Validate(candidate), error => error.Detail.Contains(field, StringComparison.Ordinal));
        var single = WithGraph(WithInputs(Input(0)) with
        {
            Ports = [.. graph.Ports.Where(binding => binding.Endpoint.Input is not { } input || input == Input(0))]
        }) with { Ports = [.. entry.Ports.Where(port => port.Id != Socket(1) && port.Id != Socket(2))] };
        Refused(single, "Logic.Inputs");
        Refused(WithGraph(WithInputs(Input(0), Input(1), Input(1))), "Logic.Inputs");
        var unbound = WithGraph(graph with { Ports = [.. graph.Ports.Where(binding => binding.Endpoint.Input != Input(2))] })
            with { Ports = [.. entry.Ports.Where(port => port.Id != Socket(2))] };
        Refused(unbound, "Logic.InputBinding");
        Refused(WithGraph(graph with { Ports = [.. graph.Ports.Select(binding => binding.Endpoint.Input == Input(2)
            ? binding with { Endpoint = binding.Endpoint with { Input = new LocalSupplyInputId("undeclared") } } : binding)] }), "Port.Terminal");
    }

    /// <summary>Q5 at the engine: an Input edge names a position below the target node's declared input count, and every other edge
    /// names position 0. Boundary: the last declared position is admitted, one past it is refused, and a PowerIn edge naming position 1
    /// is refused.</summary>
    [Fact]
    public void AnInputEdgeNamesADeclaredPosition()
    {
        var nodes = Scoped(Entry(LogicGateOperation.Or, 3), () => WorkshopPhysicsCompiler.Compile(
            RuntimeTestServices.Core, RuntimeTestServices.Bundle, ThreeInputMachine(), new(1, 2)).SupplyGraph.Nodes.ToArray());
        var battery = nodes.First(node => node.Kind == SupplyNodeKind.Source).Id;
        var gate = nodes.Single(node => node.Kind == SupplyNodeKind.LogicGate).Id;
        _ = new SupplyTopology(nodes, [new(battery, gate, SupplyTerminal.Input, 2)]);
        Assert.Equal(SupplyTopologyRefusal.InvalidConnection,
            Assert.Throws<SupplyTopologyException>(() => new SupplyTopology(nodes, [new(battery, gate, SupplyTerminal.Input, 3)])).Reason);
        Assert.Equal(SupplyTopologyRefusal.InvalidConnection,
            Assert.Throws<SupplyTopologyException>(() => new SupplyTopology(nodes, [new(battery, gate, SupplyTerminal.PowerIn, 1)])).Reason);
    }

    /// <summary>The forty-input machine: battery 1 feeds every condition but 33, battery 2 feeds condition 33, battery 9 the PowerIn.</summary>
    private static WorkshopConstruction FortyInputMachine() => new(new(2), WorkshopCadenceSettings.Default(), new(
        PlacedParts.Battery(new(1), -11, 3, 0), PlacedParts.Battery(new(2), -8, 3, 0), PlacedParts.Battery(new(PowerBattery), -5, 3, 0),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, Kind, new(Gate), 3, 3, 0, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(Consumer), 9, 3, 0, 0, 0, 0, 1)),
        Connections: new([.. Enumerable.Range(0, 40).Select(i => Link(i == 33 ? 2UL : 1UL, Gate, Socket(i))),
            Link(PowerBattery, Gate, PortId.PowerIn), Link(Gate, Consumer, PortId.PowerIn)]));

    /// <summary>Q24: a forty-input And node with every input powered is on; with input 33 unpowered it is off. The read decoded from the
    /// real response codec reports forty inputs and exactly the powered set: input i at bit i % 32 of word i ÷ 32 (D6), so all inputs
    /// powered is words 0xFFFFFFFF, 0xFF and input 33 off clears bit 1 of word 1. Control: a two-input gate's decoded read is one word.
    /// Boundary: a powered bit one past the input count is refused at decode, and a read with more words than its count needs is
    /// refused when the presentation read is constructed (the decoder builds every read through that constructor).</summary>
    [Fact]
    public async Task AFortyInputNodeReportsItsExactPoweredSetThroughTheCodec()
    {
        var entry = Entry(LogicGateOperation.And, 40);
        var phases = await RunPhases(entry, FortyInputMachine,
            ([], 3), ([(new GpuBodyId(2), RunControlValue.Of(ElectricalEnable.Disabled))], 3));
        var scene = Scoped(entry, () => CompiledSceneFixture.Compile(FortyInputMachine()));
        byte[] Encoded(WorkshopRead read) => WorkshopWireFlatBuffers.EncodeResponse(BothGatePresentationTests.Response(read, 1) with { Scene = scene });
        ElectricalLogicRead Decoded(WorkshopRead read) => BothGateTests.Logic(WorkshopWireFlatBuffers.DecodeResponse(Encoded(read)).Read, Gate);
        bool Consumed(WorkshopRead read) => read.Presentation.Actuators.ToArray().Single(row => row.Owner.Value == Consumer).SupplyClosed;

        var all = phases[0][^1];
        var allLogic = Decoded(all);
        Assert.Equal((40, true, true), (allLogic.InputCount, allLogic.Active, Consumed(all)));
        Assert.Equal(FortyPowered, allLogic.Powered.ToArray());
        var dropped = phases[1][^1];
        var droppedLogic = Decoded(dropped);
        Assert.Equal((40, false, false), (droppedLogic.InputCount, droppedLogic.Active, Consumed(dropped)));
        Assert.Equal(FortyWithout33, droppedLogic.Powered.ToArray());
        Assert.Equal(Enumerable.Range(0, 40).Select(i => i != 33), Enumerable.Range(0, 40).Select(droppedLogic.IsPowered));

        var pairMachine = BothGateTests.Machine(GateConditions.FirstOnly);
        var pair = await WorkshopIntegrationHarness.Observe(pairMachine, 3);
        var pairLogic = BothGateTests.Logic(WorkshopWireFlatBuffers.DecodeResponse(WorkshopWireFlatBuffers.EncodeResponse(
            BothGatePresentationTests.Response(pair[^1], 1) with { Scene = CompiledSceneFixture.Compile(pairMachine) })).Read);
        Assert.Equal(2, pairLogic.InputCount);
        Assert.Equal(PairFirstOnly, pairLogic.Powered.ToArray());

        var poisoned = Encoded(dropped);
        var root = Wire.WorkshopResponse.GetRootAsWorkshopResponse(ByteBufferUtil.RemoveSizePrefix(new ByteBuffer(poisoned)));
        var record = root.ElectricalLogic(0)!.Value;
        Assert.Equal(40u, record.InputCount);
        var words = record.GetPoweredBytes()!.Value;
        poisoned[words.Offset + 4 + 1] |= 0x01; // bit 8 of word 1: input 40, one past the count
        Assert.Equal(WireFaultReason.OutOfRange, Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(poisoned)).Reason);
        Assert.Throws<ArgumentException>(() => new PhysicsPresentationRead([], [], [droppedLogic with { Powered = [.. droppedLogic.Powered, 0u] }]));
    }
}
