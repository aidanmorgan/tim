using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-SIGNAL-NODES, one scenario per acceptance row, each on two or more differently parameterised declarations of a part no
/// package matches. Every scenario runs the production path: package admission, compile, wire, worker, device and committed read.
/// Ticks are 1/120 s.</summary>
public sealed class SignalNodeRowTests
{
    private static readonly PartId Part = new("signal_row_fixture");
    private const ulong Owner = 10;
    private const int TicksPerSecond = 120;

    // ---- the fixture ----

    private static SignalEdge Wire(string source, string target, SignalTerminal input = SignalTerminal.Input, string? named = null,
        SignalTerminal output = SignalTerminal.Output) =>
        new(new(new(source), output), new(new(target), input, named is null ? null : new SignalInputId(named)));
    private static SupplyConnection Feed(string source, string target) =>
        new(new(new(source), SupplyTerminal.Output), new(new(target), SupplyTerminal.PowerIn));
    private static ParameterDescriptor Seconds(string key, float value, float minimum = .01f) =>
        new(key, key.Replace('_', ' '), ParameterUnit.Second, ParameterKind.Real, minimum, 4f, value, []);
    private static ParameterDescriptor Target(uint value) => new("target", "Target", ParameterUnit.None, ParameterKind.WholeNumber, 1, 100, value, []);
    private static PortId Socket(int index) => new($"Socket{index}");
    private static SignalSupplyEdgeDescriptor Edge(string id, string supply, EdgePolarity polarity) => new(new(id), new(supply), polarity);

    /// <summary>The event each node of a declaration publishes.</summary>
    private static EventDescriptor[] Events(IEnumerable<SignalNodeDescriptor> nodes) =>
        [.. nodes.Where(node => SignalDescriptorRoute.TryGet(node.Kind, out var route) && route.EventWhen(node.DeclaredElapsedSignal()) != SimulationEventKind.None)
            .Select(node => new EventDescriptor(SignalDescriptorRoute.TryGet(node.Kind, out var route) ? route.EventWhen(node.DeclaredElapsedSignal()) : default, node.Id))];

    /// <summary>A part without a body whose electrical socket <c>i</c> feeds supply node <paramref name="sockets"/>[i].</summary>
    private static BundleEntry Entry(SignalNodeDescriptor[] nodes, SignalEdge[] edges, SupplyNodeDescriptor[] supply, SupplyConnection[] feeds,
        string[] sockets, params ParameterDescriptor[] parameters)
    {
        var clock = TestBundle.Entry(new("clock"));
        var socket = clock.Ports.Single(port => port.Id == new PortId("PowerIn"));
        return clock with
        {
            Metadata = clock.Metadata with { Id = Part.Value, PaletteOrder = 420, Parameters = parameters },
            Footprint = default, Mechanical = null, Colliders = [], GeometryBindings = [],
            Ports = [.. sockets.Select((_, i) => socket with { Id = Socket(i), Presentation = new($"Socket{i}"), LocalPosition = new(-.78f, .3f * i, 0f) })],
            Electrical = new(new SupplyGraphDescriptor(supply, feeds,
                [.. sockets.Select((node, i) => new SupplyPortBinding(Socket(i), new(new(node), SupplyTerminal.PowerIn)))])),
            Signal = new(nodes, edges, []),
            Events = Events(nodes),
            Presentation = new(1, PresentationAxes.None, [], [], [], [])
        };
    }

    /// <summary>Builds the part with one battery per socket, runs it and hands the running harness to <paramref name="act"/>.</summary>
    private static async Task On(BundleEntry entry, ElectricalEnable[] batteries, Func<WorkshopIntegrationHarness, Task> act,
        InstanceParameterCollection? parameters = null, float powerLimit = 120f, SimulationCadence cadence = SimulationCadence.Hz120, float charge = 1f)
    {
        Assert.Empty(BundleValidator.Validate([new("fixture", entry)]));
        var settings = WorkshopCadenceSettings.Default() with { Simulation = cadence };
        await using var harness = await WorkshopIntegrationHarness.Initialized(settings);
        var entries = PartRegistry.Read(RuntimeTestServices.Bundle, BundleSchema.WriteEntries([entry]));
        using var physics = DeclaredPhysics.Scoped(entries);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend(entries.Select(read => (new PartId(read.Metadata.Id), read.Ports))));
        await harness.Require(WorkshopCommandKind.Construct, new(new(2), settings, new(
            [.. batteries.Select((enable, i) => PlacedParts.Battery(new((ulong)i + 1), -14 + 3 * i, 3, 0, powerLimit: powerLimit, initialCharge: charge, enabled: enable)),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new(entry.Metadata.Id), new(Owner), 3, 3, 0, 0, 0, 0, 1, parameters)]),
            Connections: new([.. batteries.Select((_, i) => new WorkshopConnection(new((ulong)i + 1), new PortId("Supply"), new(Owner),
                entry.Ports.Where(port => port is { Domain: SimulationDomain.Electrical, Direction: PortDirection.Input }).ElementAt(i).Id,
                WorkshopConnectionDomain.Electrical))])));
        await harness.Run();
        await act(harness);
    }

    private static Task<WorkshopCommandResult> Set(WorkshopIntegrationHarness harness, int battery, bool on) =>
        harness.Require(WorkshopCommandKind.ConfigureRunControl, runControl: WorkshopIntegrationHarness.RunControl(harness.Simulation.Scene,
            new((ulong)battery + 1), RunControlValue.Of(on ? ElectricalEnable.Enabled : ElectricalEnable.Disabled)));

    private static ActivationNodeId Node(WorkshopIntegrationHarness harness, string id) =>
        harness.Construction.Instances.Identities[new(Owner)].Signals[new(id)].Node;
    private static bool Asserted(WorkshopIntegrationHarness harness, string id) => Asserted(harness.Committed, Node(harness, id));
    internal static bool Asserted(WorkshopRead read, ActivationNodeId node) =>
        Enumerable.Range(0, read.Activations.Count).Select(i => read.Activations[i]).Single(row => row.Node == node).Phase == ActivationPhase.Latched;
    private static uint Count(WorkshopIntegrationHarness harness, string id) =>
        harness.Simulation.Scene.Activation.Memory(harness.Committed.Memory, Node(harness, id)).Count;
    /// <summary>The ticks at which a node published <paramref name="kind"/>.</summary>
    private static int[] Ticks(WorkshopIntegrationHarness harness, string id, SimulationEventKind kind = SimulationEventKind.TriggerActivated) =>
        [.. harness.Of(kind).Where(record => record.Source.Value == Node(harness, id).Value).Select(record => (int)record.Tick)];

    // ---- edge ----

    public static TheoryData<EdgePolarity, bool, int[]> Transitions => new()
    {
        { EdgePolarity.Rising, true, [32] }, { EdgePolarity.Falling, true, [31, 62] }, { EdgePolarity.Both, true, [31, 32, 62] },
        { EdgePolarity.Rising, false, [31, 62] }, { EdgePolarity.Falling, false, [32] }, { EdgePolarity.Both, false, [31, 32, 62] },
    };

    /// <summary>A supply that starts on or off changes at tick 31, back at 32 and again at 62. The edge node pulses at exactly its
    /// declared transitions, and a counter it feeds has counted each by the same tick. Failures excluded: a pulse for the state a Run
    /// starts with, a pulse per tick while the input is held, a one-tick opposite state missed, and a pulse routed a tick late.</summary>
    [Theory]
    [MemberData(nameof(Transitions))]
    public Task AnEdgeNodePulsesOncePerDeclaredTransitionAndNeverForTheStateARunStartsWith(EdgePolarity polarity, bool startsOn, int[] expected) =>
        On(Entry([Edge("edge", "input", polarity), new SignalPulseCountDescriptor(new("count"), new("target"))], [Wire("edge", "count")],
                [new SupplyConsumerDescriptor(new("input"), [])], [], ["input"], Target(100)),
            [startsOn ? ElectricalEnable.Enabled : ElectricalEnable.Disabled], async harness =>
            {
                var counted = new List<uint>();
                foreach (var (on, ticks) in new[] { (startsOn, 30), (!startsOn, 1), (startsOn, 30), (!startsOn, 30) })
                {
                    await Set(harness, 0, on);
                    for (var tick = 0; tick < ticks; tick++) { await harness.Advance(1); counted.Add(Count(harness, "count")); }
                }
                Assert.Equal(expected, Ticks(harness, "edge"));
                Assert.All(counted.Select((count, i) => (count, Tick: i + 1)), row => Assert.Equal(expected.Count(tick => tick <= row.Tick), (int)row.count));
            });

    /// <summary>A memory set at tick 31 and cleared at tick 61 closes and opens a contact, and the edge node watches the contact itself.
    /// With power behind the contact each change is one pulse, in the tick after the memory's. Without power the same closing and
    /// opening pulse nothing: the node watches whether the contact passes power, not whether it is closed. Failures excluded: a pulse
    /// from a dead circuit, and a contact whose edges are never seen.</summary>
    [Theory]
    [InlineData(ElectricalEnable.Enabled, new[] { 32, 62 })]
    [InlineData(ElectricalEnable.Disabled, new int[0])]
    public Task AnEdgeNodeOnAContactFollowsThePowerItPasses(ElectricalEnable power, int[] expected) =>
        On(Entry([Edge("press", "button", EdgePolarity.Rising), Edge("lift", "button", EdgePolarity.Falling), new SignalMemoryDescriptor(new("held")),
                    Edge("edge", "gate", EdgePolarity.Both)],
                [Wire("press", "held", SignalTerminal.Set), Wire("lift", "held", SignalTerminal.Reset)],
                [new SupplyJunctionDescriptor(new("power")), new SupplyConsumerDescriptor(new("button"), []),
                    new SupplyContactDescriptor(new("gate"), new SignalStateContactControl(new("held"), SignalContactState.Latched))],
                [Feed("power", "gate")], ["power", "button"]),
            [power, ElectricalEnable.Disabled], async harness =>
            {
                await harness.Advance(30);
                await Set(harness, 1, true);
                await harness.Advance(30);
                Assert.True(Asserted(harness, "held"));
                await Set(harness, 1, false);
                await harness.Advance(30);
                Assert.False(Asserted(harness, "held"));
                Assert.Equal(expected, Ticks(harness, "edge"));
            });

    // ---- count ----

    /// <summary>A clock pulses every six ticks into a counter of target <paramref name="target"/>. Past the target the count stands
    /// still and nothing more is emitted. At tick 66 the clock's pulse and a reset arrive together: the count is 0 and nothing is
    /// emitted, and counting resumes with the next pulse, so the target is reached a second time. Failures excluded: a count that runs
    /// past its target, a second emission without a reset, a reset that loses to a pulse of its own tick, and a count kept by the
    /// machine's Reset.</summary>
    [Theory]
    [InlineData(3u)]
    [InlineData(5u)]
    public Task ACountStopsAtItsTargetEmitsOnceAndAnyResetWinsItsTick(uint target) =>
        On(Entry([new SignalOscillatorDescriptor(new("clock"), new("interval"), new("power")), new SignalPulseCountDescriptor(new("count"), new("target")),
                    Edge("clear", "reset", EdgePolarity.Rising)],
                [Wire("clock", "count"), Wire("clear", "count", SignalTerminal.Reset)],
                [new SupplyConsumerDescriptor(new("power"), []), new SupplyConsumerDescriptor(new("reset"), [])], [], ["power", "reset"],
                Seconds("interval", .05f), Target(target)),
            [ElectricalEnable.Enabled, ElectricalEnable.Disabled], async harness =>
            {
                var first = (int)target * 6;
                await harness.Advance(first);
                Assert.Equal((target, true), (Count(harness, "count"), Asserted(harness, "count")));
                await harness.Advance(65 - first);
                Assert.Equal(target, Count(harness, "count"));
                Assert.Equal([first], Ticks(harness, "count", SimulationEventKind.ThresholdReached));
                await Set(harness, 1, true);
                await harness.Advance(1);
                Assert.Contains(66, Ticks(harness, "clock"));
                Assert.Equal((0u, false), (Count(harness, "count"), Asserted(harness, "count")));
                await harness.Advance(first);
                Assert.Equal([first, 66 + first], Ticks(harness, "count", SimulationEventKind.ThresholdReached));
                await harness.Reset();
                Assert.Equal((0u, false), (Count(harness, "count"), Asserted(harness, "count")));
            });

    // ---- oscillator on a node of its own package ----

    /// <summary>A clock's own supply runs through a contact that is closed until its counter is full. It emits exactly the target number
    /// of pulses in 3 s and then stops, and its public socket stays powered throughout. Failures excluded: a clock that reads the
    /// socket instead of its own supply node, an extra pulse after the gate opens, and the loop refused at admission.</summary>
    [Theory]
    [InlineData(3u, .1f)]
    [InlineData(7u, .05f)]
    public Task AnOscillatorWhosePulsesOpenItsOwnGateEmitsExactlyTheTargetNumber(uint target, float interval) =>
        On(Entry([new SignalOscillatorDescriptor(new("clock"), new("interval"), new("gated")), new SignalPulseCountDescriptor(new("count"), new("target")),
                    new SignalMemoryDescriptor(new("full")), new SignalBooleanDescriptor(new("open"), LogicGateOperation.Nor, [new("full"), new("spare")])],
                [Wire("clock", "count"), Wire("count", "full", SignalTerminal.Set), Wire("full", "open", named: "full")],
                [new SupplyJunctionDescriptor(new("power")), new SupplyContactDescriptor(new("gate"), new SignalStateContactControl(new("open"), SignalContactState.Asserted)),
                    new SupplyConsumerDescriptor(new("gated"), [])],
                [Feed("power", "gate"), Feed("gate", "gated")], ["power"], Seconds("interval", interval), Target(target)),
            [ElectricalEnable.Enabled], async harness =>
            {
                await harness.Advance(3 * TicksPerSecond);
                Assert.Equal((int)target, Ticks(harness, "clock").Length);
                Assert.True(Asserted(harness, "full"));
            });

    // ---- boolean over levels ----

    /// <summary>Every combination of three inputs, a bit each, in an order that changes one or two at a time.</summary>
    private static readonly int[] Combinations = [0, 1, 3, 2, 6, 7, 5, 4, 3];

    /// <summary>Three levels, each following one battery, feed a three-input node, whose level feeds a second node beside an unwired
    /// input. Through all eight combinations both nodes settle in the tick the supplies change: the first by its operation's table, the
    /// second as its negation. Declaring the inputs, nodes and wires in reverse changes nothing. Failures excluded: a chain that takes
    /// a tick per node, an unwired input read as asserted, and a result that depends on declaration order.</summary>
    [Theory]
    [MemberData(nameof(SupplyLogicNodeTests.Operations), MemberType = typeof(SupplyLogicNodeTests))]
    public Task ABooleanNodeCombinesItsLevelsAndAChainSettlesWithinTheTick(LogicGateOperation operation, bool[] expected, bool reversed)
    {
        string[] names = ["a", "b", "c"];
        SignalInputId[] inputs = [.. names.Select(name => new SignalInputId(name))];
        SignalNodeDescriptor[] nodes = [.. names.SelectMany(name => new SignalNodeDescriptor[]
            { Edge($"on_{name}", name, EdgePolarity.Rising), Edge($"off_{name}", name, EdgePolarity.Falling), new SignalMemoryDescriptor(new(name)) }),
            new SignalBooleanDescriptor(new("all"), operation, reversed ? [.. inputs.Reverse()] : inputs),
            new SignalBooleanDescriptor(new("not"), LogicGateOperation.Nor, [new("spare"), new("all")])];
        SignalEdge[] edges = [.. names.SelectMany(name => new[]
            { Wire($"on_{name}", name, SignalTerminal.Set), Wire($"off_{name}", name, SignalTerminal.Reset), Wire(name, "all", named: name) }),
            Wire("all", "not", named: "all")];
        return On(Entry(reversed ? [.. nodes.Reverse()] : nodes, reversed ? [.. edges.Reverse()] : edges,
                [.. names.Select(name => new SupplyConsumerDescriptor(new(name), []))], [], names),
            [ElectricalEnable.Disabled, ElectricalEnable.Disabled, ElectricalEnable.Disabled], async harness =>
            {
                await harness.Advance(2);
                foreach (var combination in Combinations)
                {
                    for (var battery = 0; battery < 3; battery++) await Set(harness, battery, (combination >> battery & 1) != 0);
                    await harness.Advance(1);
                    Assert.Equal((expected[combination], !expected[combination]), (Asserted(harness, "all"), Asserted(harness, "not")));
                }
            });
    }

    // ---- contact set by a parameter ----

    private static BundleEntry Selector(params ContactOption[] options) =>
        Entry([new SignalOscillatorDescriptor(new("clock"), new("interval"), new("gated")), Edge("press", "button", EdgePolarity.Rising),
                new SignalMemoryDescriptor(new("held"))],
            [Wire("press", "held", SignalTerminal.Set)],
            [new SupplyJunctionDescriptor(new("power")), new SupplyConsumerDescriptor(new("button"), []), new SupplyConsumerDescriptor(new("gated"), []),
                new SupplyContactDescriptor(new("contact"), new ChoiceContactControl(new("mode"), options))],
            [Feed("power", "contact"), Feed("contact", "gated")], ["power", "button"], Seconds("interval", .1f),
            new ParameterDescriptor("mode", "Mode", ParameterUnit.None, ParameterKind.Choice, 0, 2, 0, ["Off", "On", "Follow"]));
    private static readonly ContactOption Off = new("Off", new FixedContactControl(false)), On1 = new("On", new FixedContactControl(true)),
        Follow = new("Follow", new SignalStateContactControl(new("held"), SignalContactState.Latched));

    /// <summary>One contact, three options: never closed, always closed, and closed while a memory holds. A clock behind it runs exactly
    /// while it is closed. The memory is set at tick 31. Failures excluded: every option taking one control, an option that ignores its
    /// parameter, and a choice resolved from the default instead of the instance's own value.</summary>
    [Theory]
    [InlineData(0, false, false)]
    [InlineData(1, true, true)]
    [InlineData(2, false, true)]
    public Task AContactTakesTheControlOfItsParametersOption(int option, bool before, bool after) =>
        On(Selector(Off, On1, Follow), [ElectricalEnable.Enabled, ElectricalEnable.Disabled], async harness =>
        {
            await harness.Advance(30);
            Assert.Equal(before, Ticks(harness, "clock").Length != 0);
            await Set(harness, 1, true);
            await harness.Advance(60);
            Assert.Equal(after, Ticks(harness, "clock").Any(tick => tick > 31));
        }, new([new(new("mode"), option), new(new("interval"), .1f)]));

    /// <summary>A choice that leaves an option out, names one twice, names one the parameter lacks, or nests another choice is refused by
    /// package validation; the complete choice is admitted. Failure excluded: a contact with no declared state for a setting the player
    /// can choose.</summary>
    [Fact]
    public void AContactChoiceThatDoesNotCoverItsOptionsOnceEachIsRefused()
    {
        static bool Admitted(params ContactOption[] options) => BundleValidator.Validate([new("fixture", Selector(options))]).Count == 0;
        Assert.True(Admitted(Follow, Off, On1));
        Assert.False(Admitted(Off, On1));
        Assert.False(Admitted(Off, On1, On1));
        Assert.False(Admitted(Off, On1, Follow, Follow with { Option = "Else" }));
        Assert.False(Admitted(Off, On1, new ContactOption("Follow", new ChoiceContactControl(new("mode"), [Off, On1, Follow]))));
        Assert.False(Admitted(Off, On1, new ContactOption("Follow", new SignalStateContactControl(new("held"), (SignalContactState)99))));
    }

    // ---- rearming and zero-duration timers ----

    /// <summary>A clock pulses every six ticks into a rearming timer whose elapse starts a second one. Expected ticks per duration: a
    /// zero delay emits at the boundary after the pulse, and the second at the boundary after that; 0.02 s rounds up to three ticks; a
    /// 0.1 s delay is still counting when the next pulse arrives, ignores it, and is ready again for the pulse on the boundary it
    /// elapses at. Failures excluded: a delay that ends in the tick that started it, a chain that collapses into one tick, a busy timer
    /// that restarts or emits twice, and a timer that never re-arms.</summary>
    [Theory]
    [InlineData(0f, new[] { 7, 13, 19 }, new[] { 8, 14, 20 })]
    [InlineData(.02f, new[] { 9, 15, 21 }, new[] { 12, 18, 24 })]
    [InlineData(.1f, new[] { 18, 30, 42 }, new[] { 30, 42, 54 })]
    public Task ARearmingTimerElapsesOnceEachTimeAndNeverInTheTickThatStartedIt(float delay, int[] first, int[] second) =>
        On(Entry([new SignalOscillatorDescriptor(new("clock"), new("interval"), new("power")), Delay("first"), Delay("second")],
                [Wire("clock", "first"), Wire("first", "second")], [new SupplyConsumerDescriptor(new("power"), [])], [], ["power"],
                Seconds("interval", .05f), Seconds("delay", delay, 0f)),
            [ElectricalEnable.Enabled], async harness =>
            {
                await harness.Advance(60);
                Assert.Equal(first, Ticks(harness, "first").Take(3));
                Assert.Equal(second, Ticks(harness, "second").Take(3));
            });

    /// <summary>One pulse at tick 31 enters a loop of two zero-delay timers. The loop is admitted and passes the pulse on once per tick,
    /// each timer emitting on every other tick. Failure excluded: an endless routing pass inside one tick.</summary>
    [Fact]
    public Task ALoopOfZeroDelaysPassesOneTimerPerTick() =>
        On(Entry([Edge("press", "button", EdgePolarity.Rising), Delay("first"), Delay("second")],
                [Wire("press", "first"), Wire("first", "second"), Wire("second", "first")],
                [new SupplyConsumerDescriptor(new("button"), [])], [], ["button"], Seconds("delay", 0f, 0f)),
            [ElectricalEnable.Disabled], async harness =>
            {
                await harness.Advance(30);
                await Set(harness, 0, true);
                await harness.Advance(9);
                Assert.Equal([32, 34, 36, 38], Ticks(harness, "first"));
                Assert.Equal([33, 35, 37, 39], Ticks(harness, "second"));
            });

    private static SignalTimerDescriptor Delay(string id) =>
        new(new(id), new("delay"), TimerCompletionPolicy.Rearm, TimerBoundary.BeforePhysics, TimerElapsedSignal.Activation);

    // ---- threshold over two scalar kinds ----

    private sealed record Observed(float Value, bool Asserted, uint Crossings);

    /// <summary>The linear pusher's slider with a threshold on its travel, extended and drawn back.</summary>
    private static BundleEntry Slider(float on, float off, float assertHold, float releaseHold)
    {
        var pusher = TestBundle.Entry(new("linear_pusher"));
        return Watched(pusher, new SignalThresholdDescriptor(new("level"), new CoordinateObservation(new(CoordinateKind.Prismatic, 0), CoordinateMeasure.Position),
            ThresholdSense.AtOrAbove, MechanicalValue.Fixed(on), ThresholdLevel.At(MechanicalValue.Fixed(off)), MechanicalValue.Fixed(assertHold),
            MechanicalValue.Fixed(releaseHold), Crossing: EdgePolarity.Both));
    }

    /// <summary>A battery small enough for a motor to drain within seconds, with a threshold on its own charge.</summary>
    private static BundleEntry Gauge(float on, float ratio, float releaseHold)
    {
        var battery = TestBundle.Entry(new("battery"));
        battery = battery with { Metadata = battery.Metadata with { Parameters = [.. battery.Metadata.Parameters.Select(parameter =>
            parameter.Key == "capacity" ? parameter with { Minimum = 1f } : parameter)] } };
        return Watched(battery with { Domains = [.. battery.Domains, SimulationDomain.Signal] }, new SignalThresholdDescriptor(new("level"),
            new SourceFractionObservation(new("source")), ThresholdSense.AtOrAbove, MechanicalValue.Fixed(on), ThresholdLevel.OfOn(ratio),
            default, MechanicalValue.Fixed(releaseHold), Crossing: EdgePolarity.Both));
    }

    private static BundleEntry Watched(BundleEntry entry, SignalThresholdDescriptor level)
    {
        var count = new SignalPulseCountDescriptor(new("crossings"), new("target"));
        SignalNodeDescriptor[] nodes = [.. entry.Signal?.Nodes ?? [], level, count];
        return entry with
        {
            Metadata = entry.Metadata with { Id = Part.Value, Parameters = [.. entry.Metadata.Parameters, Target(100)] },
            Signal = new(nodes, [.. entry.Signal?.Edges ?? [], Wire("level", "crossings", output: SignalTerminal.Crossing)], entry.Signal?.Ports ?? []),
            Events = [.. entry.Events, .. Events([level, count])]
        };
    }

    private static Observed Read(WorkshopIntegrationHarness harness, float value) =>
        new(value, Asserted(harness, "level"), Count(harness, "crossings"));

    /// <summary>A slider's travel crosses a threshold's on level outwards and its off level on the way back. The level asserts on the
    /// last tick of its assert hold and releases on the last tick of its release hold, counted from the first tick past each level, and
    /// a crossing pulse is counted in the same tick. Holds of 0.051 s and 0.1 s are 7 and 12 ticks. Failures excluded: one level used
    /// for both crossings, a hold ignored, swapped with the other or rounded down, and a crossing pulse routed a tick late or missed.</summary>
    [Theory]
    [InlineData(.8f, .4f, .1f, .051f, 12, 7)]
    [InlineData(1.5f, 1.2f, 0f, .1f, 1, 12)]
    public Task AThresholdOnTravelAssertsAndReleasesAtItsOwnLevelsAndHolds(float on, float off, float assertHold, float releaseHold,
        int assertTicks, int releaseTicks) =>
        On(Slider(on, off, assertHold, releaseHold), [ElectricalEnable.Enabled, ElectricalEnable.Enabled, ElectricalEnable.Disabled], async harness =>
        {
            var reads = new List<Observed>();
            async Task Steps(int ticks)
            {
                for (var tick = 0; tick < ticks; tick++)
                {
                    await harness.Advance(1);
                    reads.Add(Read(harness, harness.Committed.Presentation.Actuators.ToArray().Single(row => row.Owner.Value == Owner).Coordinate));
                }
            }
            await Steps(3 * TicksPerSecond);
            await Set(harness, 1, false); await Set(harness, 2, true);
            await Steps(3 * TicksPerSecond);
            var rise = reads.FindIndex(read => read.Value >= on);
            var fall = reads.FindIndex(rise + 1, read => read.Value < off);
            Assert.True(rise > 0 && fall > rise, "Setup precondition: the slider crosses both levels.");
            Assert.All(reads.Select((read, i) => (read, i)), row =>
            {
                var (asserted, released) = (row.i >= rise + assertTicks - 1, row.i >= fall + releaseTicks - 1);
                Assert.Equal(new Observed(row.read.Value, asserted && !released, released ? 2u : asserted ? 1u : 0u), row.read);
            });
        });

    /// <summary>A sprung plate with no drive is let go 0.2 m down. A threshold on its travel, at or below 0.1 m down with no holds, is
    /// asserted before the first tick and follows the plate's own coordinate on every tick. Failure excluded: a coordinate read only
    /// from a driven slider, which leaves a pressed plate or a pulled cord unseen.</summary>
    [Fact]
    public Task AThresholdOnTravelReadsASliderThatNothingDrives()
    {
        var spring = TestBundle.Entry(new("spring"));
        spring = spring with
        {
            Domains = [.. spring.Domains, SimulationDomain.Signal],
            Metadata = spring.Metadata with { Parameters = [.. spring.Metadata.Parameters.Select(parameter =>
                parameter.Key == "initial_compression" ? parameter with { Default = .2f } : parameter)] }
        };
        var pressed = new SignalThresholdDescriptor(new("level"), new CoordinateObservation(new(CoordinateKind.Prismatic, 0), CoordinateMeasure.Position),
            ThresholdSense.AtOrBelow, MechanicalValue.Fixed(-.1f), ThresholdLevel.At(MechanicalValue.Fixed(-.1f)), Crossing: EdgePolarity.Both);
        return On(Watched(spring, pressed), [], async harness =>
        {
            Assert.True(Asserted(harness, "level"));
            var reads = new List<(float Coordinate, bool Asserted)>();
            for (var tick = 0; tick < TicksPerSecond; tick++)
            {
                await harness.Advance(1);
                reads.Add((harness.Committed.Presentation.Actuators.ToArray().Single(row => row.Owner.Value == Owner).Coordinate, Asserted(harness, "level")));
            }
            Assert.Contains(reads, read => read.Coordinate > -.1f);
            Assert.All(reads, read => Assert.Equal(read.Coordinate <= -.1f, read.Asserted));
        });
    }

    /// <summary>A full battery's charge stands above its on level when the machine is built: the level is asserted before the first tick
    /// and no crossing is counted. A motor drains it and the level releases once, at the off level, which is a ratio of the on level.
    /// Reset asserts it again. Failures excluded: a level that starts clear, a pulse for the state a Run starts with, a ratio read as a
    /// value, and a Reset that keeps the drained reading.</summary>
    [Theory]
    [InlineData(.9f, .8f, .1f, 12)]
    [InlineData(1f, .95f, 0f, 1)]
    public async Task AThresholdOnChargeStartsFromTheBuiltStateAndReleasesAtItsRatio(float on, float ratio, float releaseHold, int releaseTicks)
    {
        var entry = Gauge(on, ratio, releaseHold);
        Assert.Empty(BundleValidator.Validate([new("fixture", entry)]));
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        var entries = PartRegistry.Read(RuntimeTestServices.Bundle, BundleSchema.WriteEntries([entry]));
        using var physics = DeclaredPhysics.Scoped(entries);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend(entries.Select(read => (new PartId(read.Metadata.Id), read.Ports))));
        await harness.Require(WorkshopCommandKind.Construct, new(new(2), WorkshopCadenceSettings.Default(), new(
                WorkshopInput.Generic(RuntimeTestServices.Bundle, Part, new(Owner), -6, 3, 0, 0, 0, 0, 1,
                    new([new(new("capacity"), 2f), new(new("power_limit"), 480f), new(new("initial_charge"), 1f), new(new("enabled"), 1f), new(new("target"), 100f)])),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new("motor"), new(2), 3, 3, 0, 0, 0, 0, 1)),
            Connections: new(new WorkshopConnection(new(Owner), new PortId("Supply"), new(2), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical))));
        Observed Reading() => Read(harness, harness.Committed.Electrical[0].Remaining.Value / harness.Committed.Electrical[0].Capacity.Value);
        Assert.Equal(new Observed(1f, true, 0), Reading());
        await harness.Run();
        var reads = new List<Observed>();
        for (var tick = 0; tick < 4 * TicksPerSecond; tick++) { await harness.Advance(1); reads.Add(Reading()); }
        var fall = reads.FindIndex(read => read.Value < on * ratio);
        Assert.True(fall >= 0, "Setup precondition: the motor drains the battery past the off level.");
        Assert.All(reads.Select((read, i) => (read, i)), row =>
            Assert.Equal((row.i < fall + releaseTicks - 1, row.i < fall + releaseTicks - 1 ? 0u : 1u), (row.read.Asserted, row.read.Crossings)));
        await harness.Reset();
        Assert.Equal(new Observed(1f, true, 0), Reading());
    }

    /// <summary>A threshold with one level for both crossings and no holds, over a scalar of a part made <see cref="Watched"/>.</summary>
    private static SignalThresholdDescriptor At(ScalarObservationDescriptor scalar, ThresholdSense sense, float level) =>
        new(new("level"), scalar, sense, MechanicalValue.Fixed(level), ThresholdLevel.At(MechanicalValue.Fixed(level)), Crossing: EdgePolarity.Both);

    /// <summary>A motor's shaft turns at 6 rad/s past a level declared in degrees. On every tick the level is asserted exactly while the
    /// committed angle, in radians, is past the same angle written in radians. Failure excluded: a level that is never converted, or
    /// converted twice, so that a hinge set to 90° switches after fourteen turns or at once.</summary>
    [Theory]
    [InlineData(ThresholdSense.AtOrAbove, 90f, 1.5707964f)]
    [InlineData(ThresholdSense.AtOrBelow, 45f, .7853982f)]
    public Task AThresholdOnAHingeReadsItsLevelInDegrees(ThresholdSense sense, float degrees, float radians)
    {
        var motor = TestBundle.Entry(new("motor"));
        return On(Watched(motor with { Domains = [.. motor.Domains, SimulationDomain.Signal] },
                At(new CoordinateObservation(new(CoordinateKind.Revolute, 0), CoordinateMeasure.Position), sense, degrees)),
            [ElectricalEnable.Enabled], async harness =>
            {
                var seen = new HashSet<bool>();
                for (var tick = 1; tick <= TicksPerSecond / 2; tick++)
                {
                    await harness.Advance(1);
                    var angle = harness.Committed.Presentation.Actuators.ToArray().Single(row => row.Owner.Value == Owner).Coordinate;
                    var past = sense == ThresholdSense.AtOrAbove ? angle >= radians : angle <= radians;
                    Assert.Equal((tick, past), (tick, Asserted(harness, "level")));
                    seen.Add(past);
                }
                Assert.Equal(2, seen.Count); // Setup precondition: the shaft passes the level.
            });
    }

    /// <summary>A bumper's store starts empty and is charged at up to 120 W. The level at half charge is asserted on exactly the ticks
    /// whose committed energy is at least half the store's capacity. A bumper of no strength has a store of 0 J, which reads empty, so
    /// its level never asserts and the Run goes on. Failures excluded: energy read in joules instead of as a share, and a store of no
    /// capacity that faults the machine.</summary>
    [Theory]
    [InlineData(8f, 16f)]
    [InlineData(4f, 4f)]
    [InlineData(0f, null)]
    public Task AThresholdOnAStoreReadsItsShareOfTheCapacity(float strength, float? halfFull)
    {
        var bumper = TestBundle.Entry(new("bumper"));
        bumper = bumper with
        {
            Domains = [.. bumper.Domains, SimulationDomain.Signal],
            Metadata = bumper.Metadata with { Parameters = [.. bumper.Metadata.Parameters.Select(parameter =>
                parameter.Key == "strength" ? parameter with { Default = strength } : parameter)] },
            Mechanical = bumper.Mechanical! with { EnergyStores = [.. bumper.Mechanical.EnergyStores.Select(store =>
                store with { InitialEnergy = EnergyExpression.Direct(MechanicalValue.Fixed(0f)) })] }
        };
        return On(Watched(bumper, At(new StoreFractionObservation(new(1)), ThresholdSense.AtOrAbove, .5f)), [ElectricalEnable.Enabled], async harness =>
        {
            Assert.False(Asserted(harness, "level"));
            var seen = new HashSet<bool>();
            for (var tick = 1; tick <= TicksPerSecond; tick++)
            {
                await harness.Advance(1);
                var charged = harness.Committed.EnergyStores[0].Energy.Value >= halfFull;
                Assert.Equal((tick, charged), (tick, Asserted(harness, "level")));
                seen.Add(charged);
            }
            Assert.Equal(halfFull is null ? 1 : 2, seen.Count); // Setup precondition: a store with a capacity passes half charge.
        });
    }

    /// <summary>A coil that needs 24 W holds from a grant of 12 W and lets go below 9 W. Its battery offers 36, 16 or 10 W, then a second
    /// 24 W load joins and takes an equal share, and then the battery is switched off. The coil is granted 24, 18 and 0 W, or 16, 8 and
    /// 0 W, or 10, 5 and 0 W. A coil that nothing feeds is granted 0 W, so a level at or below 1 W is asserted on it throughout.
    /// Failures excluded: a coil that holds at full strength whenever its circuit is live, however little it is given, one that ignores
    /// a shared supply, and one that keeps holding on a dead battery.</summary>
    [Theory]
    [InlineData(36f, true, true)]
    [InlineData(16f, true, false)]
    [InlineData(10f, false, false)]
    public Task AThresholdOnAStandingDrawReadsWhatItWasGranted(float offered, bool alone, bool shared)
    {
        SupplyConsumerDescriptor Coil(string id) => new(new(id), [new SupplyStandingDrawTarget(new($"{id}_demand"))]);
        ParameterDescriptor Demand(string id) => new($"{id}_demand", $"{id.Replace('_', ' ')} demand", ParameterUnit.Watt, ParameterKind.Real, 1f, 50f, 24f, []);
        var holds = new SignalThresholdDescriptor(new("holds"), new ConsumerGrantObservation(new("coil")), ThresholdSense.AtOrAbove,
            MechanicalValue.Fixed(12f), ThresholdLevel.OfOn(.75f));
        var idle = new SignalThresholdDescriptor(new("idle"), new ConsumerGrantObservation(new("loose")), ThresholdSense.AtOrBelow,
            MechanicalValue.Fixed(1f), ThresholdLevel.At(MechanicalValue.Fixed(2f)));
        return On(Entry([Edge("press", "button", EdgePolarity.Rising), new SignalMemoryDescriptor(new("joined")), holds, idle],
                [Wire("press", "joined", SignalTerminal.Set)],
                [new SupplyJunctionDescriptor(new("power")), new SupplyConsumerDescriptor(new("button"), []), Coil("coil"), Coil("load"), Coil("loose"),
                    new SupplyContactDescriptor(new("gate"), new SignalStateContactControl(new("joined"), SignalContactState.Latched))],
                [Feed("power", "coil"), Feed("power", "gate"), Feed("gate", "load")], ["power", "button"],
                Demand("coil"), Demand("load"), Demand("loose")),
            [ElectricalEnable.Enabled, ElectricalEnable.Disabled], async harness =>
            {
                Assert.False(Asserted(harness, "holds")); // Nothing is granted before the first tick.
                foreach (var (expected, battery, on) in new[] { (alone, 1, true), (shared, 0, false), (false, 0, false) })
                {
                    await harness.Advance(10);
                    Assert.Equal((expected, true), (Asserted(harness, "holds"), Asserted(harness, "idle")));
                    await Set(harness, battery, on);
                }
            }, powerLimit: offered);
    }

    /// <summary>Coils of 15, 30, 60, 120 and 240 W share one battery, each with a level at its full rating and one at 80% of it. A 480 W
    /// battery pays every coil in full and all ten levels are asserted. A 400 W battery pays each coil 86% of its rating, so only the
    /// five lower levels are. Failure excluded: a load declared to act at full power that never acts although it is fully powered,
    /// because its grant reads a rounding step below its rating. Control: the short battery.</summary>
    [Theory]
    [InlineData(SimulationCadence.Hz60, 480f, true)]
    [InlineData(SimulationCadence.Hz60, 400f, false)]
    [InlineData(SimulationCadence.Hz120, 480f, true)]
    [InlineData(SimulationCadence.Hz120, 400f, false)]
    [InlineData(SimulationCadence.Hz240, 480f, true)]
    [InlineData(SimulationCadence.Hz240, 400f, false)]
    public Task AFullyPaidLoadReadsItsWholeRating(SimulationCadence cadence, float offered, bool full)
    {
        float[] ratings = [15f, 30f, 60f, 120f, 240f];
        string[] coils = ["coil_15", "coil_30", "coil_60", "coil_120", "coil_240"];
        SignalThresholdDescriptor Reaches(string id, int coil, float watts) => new(new(id), new ConsumerGrantObservation(new(coils[coil])),
            ThresholdSense.AtOrAbove, MechanicalValue.Fixed(watts), ThresholdLevel.At(MechanicalValue.Fixed(watts)));
        return On(Entry([.. ratings.SelectMany((watts, i) => new[] { Reaches($"full_{i}", i, watts), Reaches($"most_{i}", i, .8f * watts) })], [],
                [new SupplyJunctionDescriptor(new("power")), .. coils.Select(id => new SupplyConsumerDescriptor(new(id), [new SupplyStandingDrawTarget(new($"{id}_demand"))]))],
                [.. coils.Select(id => Feed("power", id))], ["power"],
                [.. coils.Zip(ratings, (id, watts) => new ParameterDescriptor($"{id}_demand", $"{id.Replace('_', ' ')} demand", ParameterUnit.Watt, ParameterKind.Real, 1f, 480f, watts, []))]),
            [ElectricalEnable.Enabled], async harness =>
            {
                await harness.Advance(5);
                Assert.All(ratings.Select((_, i) => i), i => Assert.Equal((full, true), (Asserted(harness, $"full_{i}"), Asserted(harness, $"most_{i}"))));
            }, powerLimit: offered, cadence: cadence);
    }

    /// <summary>Equal coils that together need exactly what the battery is rated for each reach a level at their full rating; with one more
    /// coil on the same battery none does, and each still reaches 70% of it. Failure excluded: three 5 W loads on a 15 W battery of which
    /// one never acts. Control: the extra coil.</summary>
    [Theory]
    [InlineData(3, 3, true)]
    [InlineData(3, 4, false)]
    [InlineData(5, 5, true)]
    [InlineData(5, 6, false)]
    public Task CoilsThatAddUpToTheRatingEachReadFullPower(int covered, int coils, bool full)
    {
        const float watts = 5f;
        return On(Coils(coils, watts), [ElectricalEnable.Enabled], async harness =>
            {
                await harness.Advance(TicksPerSecond);
                Assert.All(Enumerable.Range(0, coils), i =>
                    Assert.Equal((full, true), (Asserted(harness, $"full_{i}"), Asserted(harness, $"most_{i}"))));
            }, powerLimit: covered * watts);
    }

    /// <summary>Three 30 W coils take 0.75 J a tick from a battery that holds 36 J, or 36.36 J. Each reads its full rating for 48 ticks.
    /// The first battery is then empty, and the second has under half a tick's worth left, so from tick 49 no coil reads even 70% of its
    /// rating. Failure excluded: a coil that goes on acting at full power on a battery that has run down.</summary>
    [Theory]
    [InlineData(.01f)]
    [InlineData(.0101f)]
    public Task CoilsReadFullPowerOnlyWhileTheirBatteryCanPayThem(float charge) =>
        On(Coils(3, 30f), [ElectricalEnable.Enabled], async harness =>
        {
            for (var tick = 1; tick <= TicksPerSecond; tick++)
            {
                await harness.Advance(1);
                for (var coil = 0; coil < 3; coil++)
                    Assert.Equal((tick, coil, tick <= 48, tick <= 48), (tick, coil, Asserted(harness, $"full_{coil}"), Asserted(harness, $"most_{coil}")));
            }
        }, charge: charge);

    /// <summary>A part of <paramref name="count"/> coils of <paramref name="watts"/> W on one electrical socket. Coil <c>i</c> has a level
    /// <c>full_i</c> at its whole rating and <c>most_i</c> at 70% of it.</summary>
    internal static BundleEntry Coils(int count, float watts)
    {
        static SignalThresholdDescriptor Reaches(string id, int coil, float level) => new(new(id), new ConsumerGrantObservation(new($"coil_{coil}")),
            ThresholdSense.AtOrAbove, MechanicalValue.Fixed(level), ThresholdLevel.At(MechanicalValue.Fixed(level)));
        var all = Enumerable.Range(0, count).ToArray();
        return Entry([.. all.SelectMany(i => new[] { Reaches($"full_{i}", i, watts), Reaches($"most_{i}", i, .7f * watts) })], [],
            [new SupplyJunctionDescriptor(new("power")), .. all.Select(i => new SupplyConsumerDescriptor(new($"coil_{i}"), [new SupplyStandingDrawTarget(new($"demand_{i}"))]))],
            [.. all.Select(i => Feed("power", $"coil_{i}"))], ["power"],
            [.. all.Select(i => new ParameterDescriptor($"demand_{i}", $"Demand {i}", ParameterUnit.Watt, ParameterKind.Real, 1f, 50f, watts, []))]);
    }

    /// <summary>A brake holds while its 24 W coil is granted at most 5 W, after an assert hold of 0.5 s, and a counter takes the pulse of
    /// each release. No grant exists before the first tick, so the level is clear until then. On a live battery it stays clear; on a dead
    /// one the first tick asserts it at once. Neither pulses or publishes a change. A real change then does both: the live battery fails
    /// and returns, or the dead one is switched on, and one release is counted. The machine's Reset starts the same way again. Failure
    /// excluded: a machine that begins its Run with a release nobody made, because the unmeasured grant read 0 W.</summary>
    [Theory]
    [InlineData(ElectricalEnable.Enabled)]
    [InlineData(ElectricalEnable.Disabled)]
    public Task AGrantLevelStartsFromTheFirstMeasuredGrantWithoutAPulse(ElectricalEnable battery) =>
        On(Entry([new SignalThresholdDescriptor(new("brake"), new ConsumerGrantObservation(new("coil")), ThresholdSense.AtOrBelow, MechanicalValue.Fixed(5f),
                    ThresholdLevel.At(MechanicalValue.Fixed(5f)), AssertHold: MechanicalValue.Fixed(.5f), Crossing: EdgePolarity.Falling),
                    new SignalPulseCountDescriptor(new("count"), new("target"))], [Wire("brake", "count", output: SignalTerminal.Crossing)],
                [new SupplyConsumerDescriptor(new("coil"), [new SupplyStandingDrawTarget(new("coil_demand"))])], [], ["coil"],
                Target(100), new ParameterDescriptor("coil_demand", "Coil demand", ParameterUnit.Watt, ParameterKind.Real, 1f, 50f, 24f, [])),
            [battery], async harness =>
            {
                var dead = battery == ElectricalEnable.Disabled;
                async Task Starts()
                {
                    Assert.False(Asserted(harness, "brake"));
                    await harness.Advance(1);
                    Assert.Equal((dead, 0u), (Asserted(harness, "brake"), Count(harness, "count")));
                }
                await Starts();
                await harness.Advance(TicksPerSecond);
                Assert.Equal((dead, 0u), (Asserted(harness, "brake"), Count(harness, "count")));
                Assert.Empty(Ticks(harness, "brake", SimulationEventKind.LevelChanged));
                if (!dead) { await Set(harness, 0, false); await harness.Advance(TicksPerSecond); Assert.True(Asserted(harness, "brake")); }
                await Set(harness, 0, true);
                await harness.Advance(5);
                Assert.Equal((false, 1u), (Asserted(harness, "brake"), Count(harness, "count")));
                Assert.Equal(dead ? 1 : 2, Ticks(harness, "brake", SimulationEventKind.LevelChanged).Length);
                await harness.Reset();
                await harness.Run();
                await Starts();
            });

    // ---- package admission ----

    /// <summary>A threshold over a contact load whose release hold is just below 0.1 s, or a parameter that may go below it, is refused by
    /// name, and 0.1 s is admitted. Failure excluded: a load level that drops out under a body that hops while it settles.</summary>
    [Fact]
    public void AContactLoadReleasesNoSoonerThanATenthOfASecond()
    {
        var plate = TestBundle.Entry(new("pressure_plate"));
        var level = Assert.IsType<SignalThresholdDescriptor>(Assert.Single(plate.Signal!.Nodes));
        IReadOnlyList<BundleError> Check(MechanicalValue hold, params ParameterDescriptor[] added) => BundleValidator.Validate([new("fixture", plate with
        {
            Metadata = plate.Metadata with { Parameters = [.. plate.Metadata.Parameters, .. added] },
            Signal = plate.Signal with { Nodes = [level with { ReleaseHold = hold }] }
        })]);
        Assert.Empty(Check(MechanicalValue.Fixed(.1f)));
        Assert.Empty(Check(MechanicalValue.FromParameter("settle"), Seconds("settle", .2f, .1f)));
        Assert.Equal(AdmissionRefusal.ContactLoadReleaseBelowFloor, Assert.Single(Check(MechanicalValue.Fixed(.0999f))).Refusal);
        Assert.Equal(AdmissionRefusal.ContactLoadReleaseBelowFloor,
            Assert.Single(Check(MechanicalValue.FromParameter("settle"), Seconds("settle", .2f, .05f))).Refusal);
    }

    /// <summary>A package threshold is refused by name when its scalar is not its own, its rule is undefined, its levels are out of order
    /// or a hold is negative. Failure excluded: a part that loads and then fails, or never releases, once it is placed.</summary>
    [Fact]
    public void AMalformedPackageThresholdIsRefusedWithItsReason()
    {
        var slider = Slider(.8f, .4f, 0f, 0f);
        var sound = slider.Signal!.Nodes.OfType<SignalThresholdDescriptor>().Single(node => node.Id == new SignalNodeId("level"));
        IReadOnlyList<BundleError> Check(SignalThresholdDescriptor level) => BundleValidator.Validate([new("fixture", slider with
            { Signal = slider.Signal with { Nodes = [.. slider.Signal.Nodes.Select(node => node.Id == level.Id ? level : node)] } })]);
        Assert.Empty(Check(sound));
        foreach (var (level, reason) in new[]
        {
            (sound with { Observation = null! }, AdmissionRefusal.UndefinedThresholdObservation),
            (sound with { Observation = new CoordinateObservation(new(CoordinateKind.Prismatic, 1), CoordinateMeasure.Position) }, AdmissionRefusal.UndefinedThresholdObservation),
            (sound with { Observation = new CoordinateObservation(new(CoordinateKind.Prismatic, 0), (CoordinateMeasure)99) }, AdmissionRefusal.UndefinedThresholdObservation),
            (sound with { Observation = new SourceFractionObservation(new("motor")) }, AdmissionRefusal.UndefinedThresholdObservation),
            // The motor is a consumer without a standing draw; the power node is no consumer.
            (sound with { Observation = new ConsumerGrantObservation(new("motor")) }, AdmissionRefusal.UndefinedThresholdObservation),
            (sound with { Observation = new ConsumerGrantObservation(new("power")) }, AdmissionRefusal.UndefinedThresholdObservation),
            (sound with { Sense = (ThresholdSense)99 }, AdmissionRefusal.UndefinedThresholdRule),
            (sound with { Crossing = (EdgePolarity)99 }, AdmissionRefusal.UndefinedThresholdRule),
            (sound with { Off = ThresholdLevel.At(MechanicalValue.Fixed(.9f)) }, AdmissionRefusal.ThresholdLevelsOutOfOrder),
            (sound with { Rearm = ThresholdLevel.At(MechanicalValue.Fixed(.5f)) }, AdmissionRefusal.ThresholdLevelsOutOfOrder),
            (sound with { On = MechanicalValue.FromParameter("missing") }, AdmissionRefusal.ThresholdLevelsOutOfOrder),
            (sound with { AssertHold = MechanicalValue.Fixed(-.1f) }, AdmissionRefusal.ThresholdHoldOutsideRange),
            (sound with { ReleaseHold = MechanicalValue.Fixed(1e10f) }, AdmissionRefusal.ThresholdHoldOutsideRange)
        })
            Assert.Contains(Check(level), error => error.Refusal == reason);
    }

    /// <summary>A level on a source's charge is admitted on a battery and refused by name on a source that holds no charge, whether its
    /// shaft or the mains pays it. Failure excluded: a charge gauge on a generator that loads and never reads anything.</summary>
    [Fact]
    public void AChargeLevelIsRefusedOnASourceThatHoldsNoCharge()
    {
        var gauge = Gauge(.5f, .9f, 0f);
        bool Refused(Func<SupplySourceDescriptor, SupplySourcePayment> payment) => BundleValidator.Validate([new("fixture", gauge with
        {
            Electrical = gauge.Electrical! with { SupplyGraph = gauge.Electrical.SupplyGraph! with { Nodes =
                [.. gauge.Electrical.SupplyGraph.Nodes.Select(node => node is SupplySourceDescriptor source ? source with { Payment = payment(source) } : node)] } }
        })]).Any(error => error.Refusal == AdmissionRefusal.UndefinedThresholdObservation);
        Assert.False(Refused(source => source.Payment));
        Assert.True(Refused(source => new SupplySourceUnlimitedDescriptor(source.Payment.PowerLimit, source.Payment.Enable)));
        Assert.True(Refused(source => new SupplySourceShaftDescriptor(new(CoordinateKind.Revolute, 0), source.Payment.PowerLimit, new("brake"),
            new("cut_in"), new("efficiency"), source.Payment.Enable)));
    }

    /// <summary>A package edge node or boolean node with an undefined member, a supply node its package lacks, or a missing, single,
    /// repeated or excessive input list is refused. Failure excluded: malformed content that throws instead of being named.</summary>
    [Fact]
    public void MalformedPackageEdgeAndBooleanNodesAreRefused()
    {
        static int Errors(SignalNodeDescriptor node) => BundleValidator.Validate([new("fixture",
            Entry([node], [], [new SupplyConsumerDescriptor(new("input"), [])], [], ["input"]))]).Count;
        static SignalBooleanDescriptor Both(LogicGateOperation operation, params SignalInputId[] inputs) => new(new("both"), operation, inputs);
        static SignalInputId[] Inputs(int count) => [.. Enumerable.Range(0, count).Select(i => new SignalInputId($"i{i}"))];
        Assert.Equal((0, 0, 0), (Errors(Edge("edge", "input", EdgePolarity.Both)), Errors(Both(LogicGateOperation.And, Inputs(2))), Errors(Both(LogicGateOperation.Xor, Inputs(256)))));
        Assert.All(new SignalNodeDescriptor[]
        {
            Edge("edge", "input", (EdgePolarity)99), Edge("edge", "missing", EdgePolarity.Both), Both((LogicGateOperation)99, Inputs(2)),
            Both(LogicGateOperation.And, Inputs(1)), Both(LogicGateOperation.And, Inputs(257)), Both(LogicGateOperation.And, new("a"), new("a")),
            Both(LogicGateOperation.And, new("a"), default), Both(LogicGateOperation.And) with { Inputs = null! }
        }, node => Assert.NotEqual(0, Errors(node)));
    }
}
