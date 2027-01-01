using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using Google.FlatBuffers;
using Wire = CuriousContraptions.Wire;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-CAPABILITY-INSTANCES D6, rows Q5 and Q24: the supply logic node declares two to 256 condition inputs, each fed by
/// one socket or by an internal edge, and its operation reads them all. Fixtures are parts no package matches: a three-input node and a
/// forty-input node made from the Both gate's body with their own sockets, a node fed by the Linear pusher body's own endpoint contact,
/// and a Junction loop. Every outcome runs the production compiler, supply graph and Run.</summary>
public sealed class SupplyLogicNodeTests
{
    internal static readonly PartId Kind = new("s_condition_node_fixture");
    private const ulong Gate = 10, Consumer = 11, PowerBattery = 9;
    private static readonly bool[] SuppliedThenUnsupplied = [true, false];
    // D6 word layouts: forty inputs all powered; the same with input 33 (bit 1 of word 1) unpowered; a two-input read with only
    // input 0 powered; thirty-two inputs all powered (one full word); thirty-three with only input 32 (bit 0 of word 1) powered.
    private static readonly uint[] FortyPowered = [0xFFFFFFFFu, 0xFFu], FortyWithout33 = [0xFFFFFFFFu, 0xFDu], PairFirstOnly = [0b01u],
        FullWord = [0xFFFFFFFFu], OnlyInput32 = [0u, 0b01u];

    /// <summary>A part with one logic node of <paramref name="operation"/> over <paramref name="count"/> declared inputs, socket
    /// <c>Condition{i}</c> bound to input <c>c{i}</c>; <paramref name="reversed"/> declares the input list in reverse order.</summary>
    internal static BundleEntry Entry(LogicGateOperation operation, int count, bool reversed = false)
    {
        var source = TestBundle.Entry(new PartId("both_gate"));
        var template = source.Ports.Single(port => port.Id == GatePorts.First);
        var sockets = Enumerable.Range(0, count).Select(Socket).ToArray();
        var inputs = Enumerable.Range(0, count).Select(Input).ToArray();
        return source with
        {
            Metadata = source.Metadata with { Id = Kind.Value },
            Ports = [.. source.Ports.Where(port => port.Id == new PortId("PowerIn") || port.Id == new PortId("Supply")),
                .. sockets.Select((id, i) => template with { Id = id, Presentation = new(id.Value),
                    LocalPosition = new(-.94f, .35f - .7f * i / Math.Max(1, count - 1), 0f) })],
            Electrical = new(new SupplyGraphDescriptor(
                [new SupplyLogicDescriptor(new("logic"), operation, reversed ? [.. inputs.Reverse()] : inputs)], [],
                [new(new PortId("PowerIn"), new(new("logic"), SupplyTerminal.PowerIn)), new(new PortId("Supply"), new(new("logic"), SupplyTerminal.Output)),
                 .. sockets.Select((id, i) => new SupplyPortBinding(id, new(new("logic"), SupplyTerminal.Input, inputs[i])))])),
            Presentation = source.Presentation with { Bindings = [] }
        };
    }

    internal static PortId Socket(int i) => new($"Condition{i}");
    internal static LocalSupplyInputId Input(int i) => new($"c{i}");
    private static WorkshopConnection Link(ulong source, ulong target, PortId input) =>
        new(new(source), new PortId("Supply"), new(target), input, WorkshopConnectionDomain.Electrical);

    /// <summary>Runs <paramref name="act"/> with the admitted fixture part installed beside the delivered bundle, and only then.</summary>
    internal static T Scoped<T>(BundleEntry entry, Func<T> act)
    {
        Assert.Empty(BundleValidator.Validate([new("fixture", entry)]));
        var entries = PartRegistry.Read(RuntimeTestServices.Bundle, BundleSchema.WriteEntries([entry]));
        using var physics = DeclaredPhysics.Scoped(entries);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend(entries.Select(read => (new PartId(read.Metadata.Id), read.Ports))));
        return act();
    }

    /// <summary>Builds <paramref name="machine"/> with the fixture installed, runs it, and applies each phase's run controls before
    /// advancing that phase's ticks; returns each phase's committed reads.</summary>
    internal static async Task<List<List<WorkshopRead>>> RunPhases(BundleEntry entry, Func<WorkshopConstruction> machine,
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
            Link(PowerBattery, Gate, new PortId("PowerIn")), Link(Gate, Consumer, new PortId("PowerIn"))));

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
    /// neither a socket nor an internal edge feeds, one input bound by two sockets, and a socket bound to an input the node does not
    /// declare. Control: the three-input fixture is admitted (an input fed by an internal edge alone is admitted by the contact fixture).</summary>
    [Fact]
    public void ALogicNodeNeedsTwoOrMoreDistinctInputsEachFedByOneSocketOrAnInternalEdge()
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
        var doubled = WithGraph(graph with { Ports = [.. graph.Ports, new SupplyPortBinding(Socket(3), new(new("logic"), SupplyTerminal.Input, Input(2)))] })
            with { Ports = [.. entry.Ports, entry.Ports.Single(port => port.Id == Socket(2)) with { Id = Socket(3),
                Presentation = new(Socket(3).Value), LocalPosition = new(-.94f, -.7f, 0f) }] };
        Assert.DoesNotContain(SupplyBundleValidation.Validate(doubled), error => error.Detail.Contains("Port.", StringComparison.Ordinal));
        Refused(doubled, "Logic.InputBinding");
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

    /// <summary>Q5 upper bound (blind review F1): a logic node declares at most 256 inputs, eight powered words, so no declaration, edit
    /// or decoded scene can make a tick evaluate and allocate without limit. Boundary at the bundle (failure: a 257-input package
    /// admitted): 256 admitted, 257 refused under Logic.Inputs. Boundary at the topology every editor, compiler and decoded-scene path
    /// builds (failure: a count past the bound reaching the solver): 256 admitted, 257 refused, typed LogicInputsExceeded. The decoded
    /// scene's refusal is in the forty-input codec test.</summary>
    [Fact]
    public void ALogicNodeDeclaresAtMostTwoHundredFiftySixInputs()
    {
        Assert.Empty(SupplyBundleValidation.Validate(Entry(LogicGateOperation.And, 256)));
        Assert.Contains(SupplyBundleValidation.Validate(Entry(LogicGateOperation.And, 257)),
            error => error.Detail.Contains("Logic.Inputs", StringComparison.Ordinal));
        static SupplyNodeDeclaration Node(int count) =>
            new(new(1), new(1), SupplyNodeKind.LogicGate, Operation: LogicGateOperation.And, InputCount: count);
        _ = new SupplyTopology([Node(256)], []);
        Assert.Equal(SupplyTopologyRefusal.LogicInputsExceeded,
            Assert.Throws<SupplyTopologyException>(() => new SupplyTopology([Node(257)], [])).Reason);
    }

    /// <summary>Every supply topology refusal reaches the editor as a typed edit rejection (B1 re-review, blind R1; failure: a refusal
    /// added without its editor mapping, which surfaced as an untyped defect). The expected table is written here, not read from the
    /// mapping; every defined refusal must appear in it and map to a defined rejection, the 256-input bound to its own. Boundary: an
    /// undefined refusal is a defect, never a rejection.</summary>
    [Fact]
    public void EverySupplyTopologyRefusalReachesTheEditorAsATypedRejection()
    {
        var expected = new Dictionary<SupplyTopologyRefusal, WorkshopEditRejection>
        {
            [SupplyTopologyRefusal.InvalidConnection] = WorkshopEditRejection.MalformedConnection,
            [SupplyTopologyRefusal.DuplicateConnection] = WorkshopEditRejection.AlreadyConnected,
            [SupplyTopologyRefusal.ConsumerSources] = WorkshopEditRejection.SecondPowerSource,
            [SupplyTopologyRefusal.InputSupplied] = WorkshopEditRejection.PowerInputSupplied,
            [SupplyTopologyRefusal.NonmonotoneFeedback] = WorkshopEditRejection.NonmonotoneFeedback,
            [SupplyTopologyRefusal.DriveStores] = WorkshopEditRejection.SecondPowerSource,
            [SupplyTopologyRefusal.StoreRouteTarget] = WorkshopEditRejection.StoreRouteTarget,
            [SupplyTopologyRefusal.StandingDrawSource] = WorkshopEditRejection.MalformedConnection,
            [SupplyTopologyRefusal.LogicInputsExceeded] = WorkshopEditRejection.LogicInputsExceeded,
        };
        Assert.Equal(Enum.GetValues<SupplyTopologyRefusal>().Order(), expected.Keys.Order());
        foreach (var (refusal, rejection) in expected)
            Assert.Equal(rejection, WorkshopSupplyCompiler.Rejection(refusal));
        Assert.Throws<InvalidOperationException>(() => WorkshopSupplyCompiler.Rejection((SupplyTopologyRefusal)255));
    }

    /// <summary>D6 word layout at the word boundary, through the read's own contract (failure: an off-by-one in the word count or the
    /// last word's mask). Thirty-two inputs fill exactly one word; input 31 is its top bit and input 32 does not exist. Thirty-three
    /// inputs take a second word holding only bit 0. A stray bit at the count (bit 1 of the second word for 33, a second word at all for
    /// 32) and a missing word are refused.</summary>
    [Fact]
    public void PoweredWordsHoldEveryInputAtTheWordBoundary()
    {
        var full = ElectricalLogicRead.Words(Enumerable.Repeat(true, 32).ToArray());
        Assert.Equal(FullWord, full.ToArray());
        var thirtyTwo = new ElectricalLogicRead(new(1), new(1), 32, full, true, true);
        thirtyTwo.Validate();
        Assert.True(thirtyTwo.IsPowered(31));
        Assert.Throws<ArgumentOutOfRangeException>(() => thirtyTwo.IsPowered(32));
        Assert.Throws<ArgumentException>(() => (thirtyTwo with { Powered = [.. full, 1u] }).Validate());

        var last = new bool[33];
        last[32] = true;
        var second = ElectricalLogicRead.Words(last);
        Assert.Equal(OnlyInput32, second.ToArray());
        var thirtyThree = new ElectricalLogicRead(new(1), new(1), 33, second, true, false);
        thirtyThree.Validate();
        Assert.Equal((true, false), (thirtyThree.IsPowered(32), thirtyThree.IsPowered(31)));
        Assert.Throws<ArgumentException>(() => (thirtyThree with { Powered = [0u, 0b11u] }).Validate());
        Assert.Throws<ArgumentException>(() => (thirtyThree with { Powered = [0u] }).Validate());
    }

    /// <summary>The forty-input machine: battery 1 feeds every condition but 33, battery 2 feeds condition 33, battery 9 the PowerIn.</summary>
    private static WorkshopConstruction FortyInputMachine() => new(new(2), WorkshopCadenceSettings.Default(), new(
        PlacedParts.Battery(new(1), -11, 3, 0), PlacedParts.Battery(new(2), -8, 3, 0), PlacedParts.Battery(new(PowerBattery), -5, 3, 0),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, Kind, new(Gate), 3, 3, 0, 0, 0, 0, 1),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(Consumer), 9, 3, 0, 0, 0, 0, 1)),
        Connections: new([.. Enumerable.Range(0, 40).Select(i => Link(i == 33 ? 2UL : 1UL, Gate, Socket(i))),
            Link(PowerBattery, Gate, new PortId("PowerIn")), Link(Gate, Consumer, new PortId("PowerIn"))]));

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

        // Boundary (informed review F3): the same two words under a count of 32, which needs one, are refused at decode.
        var miscounted = Encoded(dropped);
        var miscountedBuffer = new ByteBuffer(miscounted);
        var logicRow = Assert.Single(CompiledSceneBoundaryTests.Rows(new Table(4 + miscountedBuffer.GetInt(4), miscountedBuffer),
            WireSchemaLayout.VtableOffset<Wire.WorkshopResponse>("electrical_logic")));
        BinaryPrimitives.WriteUInt32LittleEndian(miscounted.AsSpan(CompiledSceneBoundaryTests.Slot(logicRow,
            WireSchemaLayout.VtableOffset<Wire.ElectricalLogicReadRecord>("input_count"))), 32);
        Assert.Equal(32u, new Wire.ElectricalLogicReadRecord().__assign(logicRow.bb_pos, miscountedBuffer).InputCount);
        Assert.Equal(WireFaultReason.OutOfRange, Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(miscounted)).Reason);

        // Boundary (blind review F1): a compiled scene whose gate row claims a million inputs is refused at decode, typed
        // LogicInputsExceeded by the topology the decoded scene builds before anything is sized by the count (failure: a hostile
        // count reaching the solver's buffers).
        var huge = Encoded(dropped);
        var hugeBuffer = new ByteBuffer(huge);
        var sceneTable = CompiledSceneBoundaryTests.Child(new Table(4 + hugeBuffer.GetInt(4), hugeBuffer),
            WireSchemaLayout.VtableOffset<Wire.WorkshopResponse>("scene"));
        var gateRow = Assert.Single(CompiledSceneBoundaryTests.Rows(sceneTable, WireSchemaLayout.VtableOffset<Wire.CompiledSceneRecord>("supply_nodes")),
            row => new Wire.CapabilitySupplyNodeDeclarationRecord().__assign(row.bb_pos, hugeBuffer).InputCount == 40);
        BinaryPrimitives.WriteUInt32LittleEndian(huge.AsSpan(CompiledSceneBoundaryTests.Slot(gateRow,
            WireSchemaLayout.VtableOffset<Wire.CapabilitySupplyNodeDeclarationRecord>("input_count"))), 1_000_000);
        var fault = Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(huge));
        Assert.Equal(WireFaultReason.OutOfRange, fault.Reason);
        Assert.Equal(SupplyTopologyRefusal.LogicInputsExceeded, Assert.IsType<SupplyTopologyException>(TopologyCause(fault)).Reason);

        // Q24 at the observation projection (informed review F5): the decoded forty-input read projects its owner, its count and its
        // two powered words in order, as the TypeScript client reads them.
        using var projected = WorkshopObservationProjection.Response<WorkshopObservationTests.ExternalObject>(RuntimeTestServices.Core.Presentation,
            WorkshopWireFlatBuffers.DecodeResponse(Encoded(dropped)));
        var projectedLogic = Assert.Single(Assert.IsType<WorkshopObservationTests.ExternalObject>(projected.Fields["logic"]).Items);
        Assert.Equal(("10", 40), ((string)projectedLogic.Fields["owner"]!, (int)projectedLogic.Fields["inputCount"]!));
        Assert.Equal(FortyWithout33, Assert.IsType<WorkshopObservationTests.ExternalObject>(projectedLogic.Fields["powered"]).Items
            .Select(word => (uint)word.Fields["bits"]!));
    }

    /// <summary>The first <see cref="SupplyTopologyException"/> in <paramref name="error"/>'s cause chain, or null.</summary>
    private static Exception? TopologyCause(Exception? error) =>
        error is null or SupplyTopologyException ? error : TopologyCause(error.InnerException);

    private static readonly PartId ContactKind = new("s_contact_condition_fixture");
    private static readonly PortId Condition = new("Condition"), GateOut = new("GateOut"), Extend = new("ExtendIn");
    private static readonly GpuBodyId ContactPusher = new(1), ContactPower = new(2), ContactExtend = new(3), ContactLamp = new(5),
        ContactCondition = new(6);

    /// <summary>The Linear pusher body with one more node: an And logic node powered from the pusher's own power junction, whose input
    /// <c>socket</c> is the new <c>Condition</c> socket and whose input <c>home</c> no socket binds; an internal edge feeds it from the
    /// lower endpoint contact. Its output is the new <c>GateOut</c> socket.</summary>
    private static BundleEntry ContactEntry()
    {
        var source = TestBundle.Entry(new PartId("linear_pusher"));
        var graph = source.Electrical!.SupplyGraph!;
        LocalSupplyInputId socket = new("socket"), home = new("home");
        var input = source.Ports.Single(port => port.Id == Extend);
        var output = source.Ports.Single(port => port.Id == new PortId("ExtendedOut"));
        return source with
        {
            Metadata = source.Metadata with { Id = ContactKind.Value },
            Ports = [.. source.Ports,
                input with { Id = Condition, Presentation = new(Condition.Value), LocalPosition = new(-.15f, -.4f, .5f) },
                output with { Id = GateOut, Presentation = new(GateOut.Value), LocalPosition = new(0f, .4f, .45f) }],
            Electrical = source.Electrical with
            {
                SupplyGraph = graph with
                {
                    Nodes = [.. graph.Nodes, new SupplyLogicDescriptor(new("gate"), LogicGateOperation.And, [socket, home])],
                    Edges = [.. graph.Edges,
                        new(new(new("power"), SupplyTerminal.Output), new(new("gate"), SupplyTerminal.PowerIn)),
                        new(new(new("lower"), SupplyTerminal.Output), new(new("gate"), SupplyTerminal.Input, home))],
                    Ports = [.. graph.Ports,
                        new(Condition, new(new("gate"), SupplyTerminal.Input, socket)), new(GateOut, new(new("gate"), SupplyTerminal.Output))]
                }
            }
        };
    }

    /// <summary>The contact fixture with a one-metre stroke, its PowerIn and Condition fed and its Extend command off, and a Powered
    /// gate on GateOut.</summary>
    private static WorkshopConstruction ContactMachine() => new(new(2), WorkshopCadenceSettings.Default(), new(
        WorkshopInput.Generic(RuntimeTestServices.Bundle, ContactKind, ContactPusher, 0, 3, 0, 0, 0, 0, 1,
            new([new(new("stroke"), 1f), new(new("speed"), 1.5f), new(new("acceleration"), 12f), new(new("force"), 40f)])),
        PlacedParts.Battery(ContactPower, -3, 3, 0), PlacedParts.Battery(ContactCondition, -5, 3, 0),
        PlacedParts.Battery(ContactExtend, -7, 3, 0, enabled: ElectricalEnable.Disabled),
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), ContactLamp, 6, 3, 0, 0, 0, 0, 1)),
        Connections: new(
            new(ContactPower, new PortId("Supply"), ContactPusher, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
            new(ContactCondition, new PortId("Supply"), ContactPusher, Condition, WorkshopConnectionDomain.Electrical),
            new(ContactExtend, new PortId("Supply"), ContactPusher, Extend, WorkshopConnectionDomain.Electrical),
            new(ContactPusher, GateOut, ContactLamp, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical)));

    /// <summary>Q5, an input fed by an internal edge (informed review F1): whether an input is a socket is the package's composition,
    /// not an engine rule. The contact fixture's And node reads its socket and its own lower endpoint contact. At rest, home, both
    /// inputs are powered and the output is on. Control: the Condition socket off turns the output off while the contact still powers
    /// input 1. Then, Condition on again and Extend on: the output is on while the head is still home and off once it has departed,
    /// with input 0 still powered and input 1 not (failure: an internal-edge input read as unbound, never live).</summary>
    [Fact]
    public async Task AnInputFedByAnInternalContactFollowsThatContact()
    {
        var phases = await RunPhases(ContactEntry(), ContactMachine,
            ([], 3),
            ([(ContactCondition, RunControlValue.Of(ElectricalEnable.Disabled))], 3),
            ([(ContactCondition, RunControlValue.Of(ElectricalEnable.Enabled)), (ContactExtend, RunControlValue.Of(ElectricalEnable.Enabled))], 300));
        ElectricalLogicRead Logic(WorkshopRead read) => BothGateTests.Logic(read, ContactPusher.Value);
        bool Lamp(WorkshopRead read) => read.Presentation.Actuators.ToArray().Single(row => row.Owner == ContactLamp).SupplyClosed;
        float Head(WorkshopRead read) => read.Presentation.Actuators.ToArray().Single(row => row.Owner == ContactPusher).Coordinate;

        var rest = phases[0][^1];
        Assert.Equal((true, true, true, true), (Logic(rest).IsPowered(0), Logic(rest).IsPowered(1), Logic(rest).Active, Lamp(rest)));
        var withoutCondition = phases[1][^1];
        Assert.Equal((false, true, false, false), (Logic(withoutCondition).IsPowered(0), Logic(withoutCondition).IsPowered(1),
            Logic(withoutCondition).Active, Lamp(withoutCondition)));
        Assert.Contains(phases[2], read => Logic(read).Active && Lamp(read));
        var departed = phases[2][^1];
        Assert.True(Head(departed) >= 1f - PhysicalTolerance.ActuatorStopSlopMetres);
        Assert.Equal((true, false, false, false), (Logic(departed).IsPowered(0), Logic(departed).IsPowered(1), Logic(departed).Active, Lamp(departed)));
    }

    private static readonly PartId LoopKind = new("s_junction_loop_fixture");

    /// <summary>The Both gate's body with only its PowerIn and Supply sockets and two Junctions feeding each other: PowerIn feeds
    /// junction a, a feeds b, b feeds a, and b is the Supply output.</summary>
    private static BundleEntry LoopEntry()
    {
        var source = TestBundle.Entry(new PartId("both_gate"));
        return source with
        {
            Metadata = source.Metadata with { Id = LoopKind.Value },
            Ports = [.. source.Ports.Where(port => port.Id == new PortId("PowerIn") || port.Id == new PortId("Supply"))],
            Electrical = new(new SupplyGraphDescriptor(
                [new SupplyJunctionDescriptor(new("a")), new SupplyJunctionDescriptor(new("b"))],
                [new(new(new("a"), SupplyTerminal.Output), new(new("b"), SupplyTerminal.PowerIn)),
                 new(new(new("b"), SupplyTerminal.Output), new(new("a"), SupplyTerminal.PowerIn))],
                [new(new PortId("PowerIn"), new(new("a"), SupplyTerminal.PowerIn)), new(new PortId("Supply"), new(new("b"), SupplyTerminal.Output))])),
            Presentation = source.Presentation with { Bindings = [] }
        };
    }

    /// <summary>A Junction loop is admitted and never self-latches (blind review F2(a), an intended B1 change): a Junction is monotone,
    /// so a cycle of them is admitted, and the supply solves each tick from unpowered to its least fixed point. With its battery off the
    /// loop and its Powered gate are off; with the battery on, both are on; with the battery off again, both are off again, though the
    /// loop fed itself the tick before (failure: a latch through the cycle). The same holds for a Linear pusher, whose power is a
    /// Junction (LinearPusherTests).</summary>
    [Fact]
    public async Task AJunctionLoopFollowsItsSourceAndNeverLatches()
    {
        var phases = await RunPhases(LoopEntry(), () => new(new(2), WorkshopCadenceSettings.Default(), new(
                PlacedParts.Battery(new(PowerBattery), -5, 3, 0, enabled: ElectricalEnable.Disabled),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, LoopKind, new(Gate), 3, 3, 0, 0, 0, 0, 1),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("powered_gate"), new(Consumer), 9, 3, 0, 0, 0, 0, 1)),
                Connections: new(Link(PowerBattery, Gate, new PortId("PowerIn")), Link(Gate, Consumer, new PortId("PowerIn")))),
            ([], 3),
            ([(new GpuBodyId(PowerBattery), RunControlValue.Of(ElectricalEnable.Enabled))], 3),
            ([(new GpuBodyId(PowerBattery), RunControlValue.Of(ElectricalEnable.Disabled))], 3));
        static bool Lamp(WorkshopRead read) => read.Presentation.Actuators.ToArray().Single(row => row.Owner.Value == Consumer).SupplyClosed;
        Assert.Equal((false, true, false), (Lamp(phases[0][^1]), Lamp(phases[1][^1]), Lamp(phases[2][^1])));
        Assert.Empty(phases[2][^1].Presentation.Logic.ToArray());
    }

    /// <summary>A steady supply solve allocates nothing per logic input and nothing per gate beyond the tick's logic read array
    /// (blind review F4, informed review F6). Three graphs, each one unlimited source feeding a node's PowerIn: an Or over 2 inputs and
    /// an Or over 40, each input fed by the source, and a Junction. The third solve of each is measured, after the first has stored
    /// each gate's powered words. Expected: the 40-input gate allocates exactly what the 2-input gate does (failure: per-input scratch
    /// or words per tick), and the 2-input gate exactly what the Junction does plus one one-row logic read array, the recorded
    /// residual owned by ENGINE-TICK-ALLOCATION (failure: per-gate scratch, words or evaluation buffers per tick).</summary>
    [Fact]
    public void ASteadySupplySolveAllocatesNothingPerLogicInput()
    {
        GpuBodyId owner = new(1);
        var source = new ElectricalSourceDeclaration(new(70), owner, new(0f), new(100f), 0f, ElectricalEnable.Enabled, ElectricalSourcePayment.Unlimited);
        var electrical = new PhysicsElectricalRead([new ElectricalSourceRead(source.Id, owner, default, new(0f), ElectricalEnable.Enabled, 0,
            new(0f), ElectricalSourcePayment.Unlimited)]);
        var stores = new PhysicsEnergyStoreRead([]);
        var controls = new WorkshopTickControls([ElectricalEnable.Enabled]);
        Func<SupplyNodeId, bool> open = static _ => false;
        SupplyNodeDeclaration Battery() => new(new(1), owner, SupplyNodeKind.Source, source.Id);
        CompiledSupplyGraph Graph(SupplyNodeDeclaration node, int inputs) => new([Battery(), node],
            [new(new(1), new(2), SupplyTerminal.PowerIn), .. Enumerable.Range(0, inputs).Select(i => new SupplyEdge(new(1), new(2), SupplyTerminal.Input, i))],
            [source], [], [], [], [], [], []);
        CompiledSupplyGraph Gate(int count) =>
            Graph(new(new(2), owner, SupplyNodeKind.LogicGate, Operation: LogicGateOperation.Or, InputCount: count), count);
        long Steady(CompiledSupplyGraph graph, int gates)
        {
            SupplyResolution resolved = default;
            for (var i = 0; i < 2; i++) resolved = graph.Resolve(controls, open, electrical, stores);
            var bytes = ThreadAllocations.During([MethodImpl(MethodImplOptions.AggressiveOptimization)] () =>
                resolved = graph.Resolve(controls, open, electrical, stores));
            Assert.Equal(gates, resolved.Logic.Length);
            return bytes;
        }
        var junction = Steady(Graph(new(new(2), owner, SupplyNodeKind.Junction), 0), 0);
        var pair = Steady(Gate(2), 1);
        var forty = Steady(Gate(40), 1);
        // The sink keeps the array from being elided. It is a captured local, not a static: a window that is first to touch this class's
        // statics also pays for their initialiser (its six arrays, 192 B), so the reference would depend on which test ran first.
        ElectricalLogicRead[] sink = [];
        var logicArray = ThreadAllocations.During([MethodImpl(MethodImplOptions.AggressiveOptimization)] () => sink = new ElectricalLogicRead[1]);
        Assert.Single(sink);
        Assert.Equal(pair, forty);
        Assert.Equal(junction + logicArray, pair);
    }
}
