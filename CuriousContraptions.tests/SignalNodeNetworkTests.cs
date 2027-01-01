using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-SIGNAL-NODES, the compiled network on its own: the re-arm level, a tick the device discards, and the declarations the
/// worker refuses.</summary>
public sealed class SignalNodeNetworkTests
{
    private static readonly GpuBodyId Owner = new(1);
    private static readonly ActivationNodeId Level = new(1), Edge = new(2), Count = new(3), Delay = new(4), Both = new(5);

    private static ThresholdDeclaration Threshold(ThresholdSense sense, float on, float off, float? rearm = null, uint hold = 0) =>
        new(ScalarObservation.StoreFraction(new(7)), sense, on, off, rearm, hold, hold, EdgePolarity.Both);
    private static ActivationNodeDeclaration Node(ActivationNodeId id, ActivationNodeKind kind) => new(id, Owner, kind, default);
    private static ActivationNodeDeclaration Watch(ThresholdDeclaration threshold) => Node(Level, ActivationNodeKind.Threshold) with { Threshold = threshold };

    private static bool Asserted(ActivationCheckpoint state, ActivationNodeId node) =>
        Enumerable.Range(0, state.Activations.Count).Select(i => state.Activations[i]).Single(row => row.Node == node).Phase == ActivationPhase.Latched;

    /// <summary>A level that asserts at 5, releases past 3 and re-arms at 1 ignores a second rise from 2, and answers a rise from 1. The
    /// mirrored declaration does the same below its levels. Failure excluded: a threshold that chatters on a value swinging between its
    /// off and on levels although a re-arm level is declared.</summary>
    [Theory]
    [InlineData(ThresholdSense.AtOrAbove, 1f)]
    [InlineData(ThresholdSense.AtOrBelow, -1f)]
    public void AReleasedLevelAssertsAgainOnlyAfterItsRearmLevel(ThresholdSense sense, float sign)
    {
        var network = new ActivationNetwork([Watch(Threshold(sense, 5f * sign, 3f * sign, 1f * sign))], []);
        var state = network.Admit([new(Level, 0f)]);
        var asserted = new List<bool>();
        foreach (var value in new List<float> { 0, 6, 3, 2, 6, 2, 1, 4, 6 })
        {
            state = ActivationTestTicks.Advance(network, ActivationTestTicks.EmptyScene, state, [], new((ulong)asserted.Count + 1), [],
                observations: [new(Level, value * sign)]);
            asserted.Add(Asserted(state, Level));
        }
        Assert.Equal([false, true, true, false, false, false, false, false, true], asserted);
    }

    /// <summary>Every tick is first computed from contrary inputs and thrown away, as the device does with a refused candidate, then
    /// computed again. The states equal those of a network that never discarded one. Failure excluded: a hold, count, edge or timer that
    /// remembers a tick nobody committed.</summary>
    [Fact]
    public void ADiscardedTickLeavesNothingBehind()
    {
        ActivationNetwork Build() => new(
            [Watch(Threshold(ThresholdSense.AtOrAbove, 5f, 3f, hold: 2)), Node(Edge, ActivationNodeKind.Edge) with { Supply = new(9), Edge = EdgePolarity.Both },
                Node(Count, ActivationNodeKind.PulseCount) with { TargetCount = 3 },
                Node(Delay, ActivationNodeKind.Timer) with { Completion = TimerCompletionPolicy.Rearm, DurationTicks = 2 }],
            [new(Edge, Count, PortRole.ActivationIn), new(Level, Delay, PortRole.ActivationIn)]);
        List<(bool, bool, ActivationTimerPhase, uint)> Trace(bool discards)
        {
            var network = Build();
            var state = network.Admit([new(Level, 0f)]);
            var trace = new List<(bool, bool, ActivationTimerPhase, uint)>();
            for (uint tick = 1; tick <= 24; tick++)
            {
                var (high, powered) = (tick % 8 < 4, tick % 5 < 2);
                ActivationCheckpoint Next(bool contrary) => ActivationTestTicks.Advance(network, ActivationTestTicks.EmptyScene, state, [], new(tick), [],
                    supply: ActivationTestTicks.Supply(network, powered ^ contrary), observations: [new(Level, high ^ contrary ? 6f : 0f)]);
                if (discards) _ = Next(contrary: true);
                state = Next(contrary: false);
                trace.Add((Asserted(state, Level), Asserted(state, Count), state.Timers[0].Phase, network.Memory(state.Memory, Count).Count));
            }
            return trace;
        }
        var expected = Trace(discards: false);
        Assert.True(expected.Select(row => row.Item1).Distinct().Count() == 2 && expected.Select(row => row.Item3).Distinct().Count() == 2 &&
            expected[^1].Item4 == 3, "Setup precondition: the level, the timer and the count all change.");
        Assert.Equal(expected, Trace(discards: true));
    }

    // ---- the committed read ----

    private static readonly GpuBodyId Button = new(21), Second = new(22), Detector = new(23), Ball = new(24), Tile = new(25), Envelope = new(26);

    /// <summary>Two switches, a passage aperture, a ball, a tile that can topple and an envelope that can burst: the physical sources of
    /// the networks below.</summary>
    private static readonly Lazy<IPhysicsSceneDeclaration> Bench = new(() =>
    {
        static WorkshopGenericInstance Part(string id, GpuBodyId owner, float x) =>
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new(id), owner, x, 3, 0, 0, 0, 0, 1);
        return CompiledSceneFixture.Compile(new(new(2), WorkshopCadenceSettings.Default(),
            new(Part("switch", Button, 0), Part("switch", Second, 4), Part("ball_detector", Detector, 8), Part("ball", Ball, 12),
                Part("domino", Tile, 16), Part("balloon", Envelope, 20)))).Physics;
    });
    private static GpuColliderId ColliderOf(GpuBodyId body) => Bench.Value.Colliders.ToArray().First(row => row.Body == body).Id;
    private static ActivationNodeDeclaration Contact(ulong id, GpuBodyId button) =>
        new(new(id), button, ActivationNodeKind.ContactSource, ActivationTestTicks.ContactId(Bench.Value, button));
    private static ContactTriggerRead Strike(GpuBodyId button, uint ordinal) =>
        new(ActivationTestTicks.ContactId(Bench.Value, button), button, Ball, 1, ColliderOf(button), ordinal, 0, new(16));
    private static ActivationNodeDeclaration Timer(ulong id, uint ticks, TimerCompletionPolicy policy = TimerCompletionPolicy.Latch) =>
        Node(new(id), ActivationNodeKind.Timer) with { DurationTicks = ticks, Completion = policy };
    private static ActivationNodeDeclaration Watching(ulong id, ulong supply) =>
        Node(new(id), ActivationNodeKind.Edge) with { Supply = new(supply), Edge = EdgePolarity.Both };
    private static ActivationEdge Into(ulong source, ulong target, PortRole input = PortRole.ActivationIn) => new(new(source), new(target), input);

    private static ActivationLatch Latch(ActivationCheckpoint state, ulong node) =>
        Enumerable.Range(0, state.Activations.Count).Select(i => state.Activations[i]).Single(row => row.Node == new ActivationNodeId(node));

    /// <summary>The checkpoint with some nodes' latches taken from another one.</summary>
    private static ActivationCheckpoint Forge(ActivationCheckpoint state, ActivationCheckpoint other, params ulong[] nodes) => state with
    {
        Activations = new([.. Enumerable.Range(0, state.Activations.Count).Select(i =>
            nodes.Contains(state.Activations[i].Node.Value) ? other.Activations[i] : state.Activations[i])])
    };

    /// <summary>A switch struck in tick 2 lights a lamp, sets a memory, fills a count of 1, which lights a second lamp, and starts a
    /// three-tick delay. A supply edge can reset the memory. The committed read is admitted as it is at every tick, and refused when one
    /// row contradicts the source it is wired to. Failures excluded: a lamp lit by a switch nobody struck, which would solve a level
    /// whose goal is that lamp; a struck switch whose lamp, memory, count or delay shows nothing; a lamp that names another moment
    /// than its switch's only pulse; and a delay still counting at a boundary it should have elapsed at. Control: the memory may read
    /// clear once its reset has pulsed.</summary>
    [Fact]
    public void ACommittedReadAgreesWithTheSourcesItsPulsesCameFrom()
    {
        const ulong button = 1, lamp = 2, memory = 3, count = 4, counted = 5, delay = 6, reset = 7;
        var network = new ActivationNetwork([Contact(button, Button), Node(new(lamp), ActivationNodeKind.StickyFirstInput),
                Node(new(memory), ActivationNodeKind.Memory), Node(new(count), ActivationNodeKind.PulseCount) with { TargetCount = 1 },
                Node(new(counted), ActivationNodeKind.StickyFirstInput), Timer(delay, 3), Watching(reset, 9)],
            [Into(button, lamp), Into(button, memory, PortRole.SetIn), Into(button, count), Into(count, counted), Into(button, delay),
                Into(reset, memory, PortRole.ResetIn)]);
        ActivationCheckpoint Tick(ActivationCheckpoint state, uint tick, uint struck, bool powered = false) => ActivationTestTicks.Advance(network,
            Bench.Value, state, struck == 0 ? [] : [Strike(Button, struck)], new(tick), [], supply: ActivationTestTicks.Supply(network, powered));
        void Admitted(ActivationCheckpoint state, uint tick) => network.ValidateRead(state, new(tick), network.Substeps, Bench.Value);
        void Refused(ActivationCheckpoint state, uint tick) => Assert.Throws<ArgumentException>(() => Admitted(state, tick));

        var clear = Tick(network.Admit([]), 1, 0);
        var struck = Tick(clear, 2, 7);
        Admitted(clear, 1);
        Admitted(struck, 2);
        Assert.All(new[] { button, lamp, memory, count, counted }, node => Assert.Equal(ActivationPhase.Latched, Latch(struck, node).Phase));
        foreach (var node in new[] { button, lamp, memory, counted }) Refused(Forge(struck, clear, node), 2);
        Refused(Forge(struck, clear, count, counted) with { Memory = clear.Memory }, 2);
        Refused(Forge(clear, struck, count, counted) with { Memory = struck.Memory }, 2);
        Refused(struck with { Timers = clear.Timers }, 2);
        Refused(Forge(struck, Tick(clear, 2, 6), lamp), 2);

        // The delay starts at boundary 2 and is due at boundary 5.
        Admitted(struck, 4);
        Refused(struck, 5);

        Admitted(Forge(Tick(struck, 3, 0, powered: true), clear, memory), 3);
    }

    /// <summary>One switch sets a memory, is counted and starts a zero delay; a second switch resets the memory and the count and sends a
    /// physical request. A read taken after the reset is refused with the memory still lit, with the count still kept, or with the
    /// request missing in the tick it was sent. Failures excluded: a lamp or door that a reset leaves on, a counter that a reset leaves
    /// part-full, and a release that is announced and never made. Controls: the request may be dark one tick later, and a memory set by
    /// the delay's pulse, dated exactly when the reset came, stays lit because it arrived a tick after it.</summary>
    [Fact]
    public void ACommittedReadShowsWhatAResetAndARequestDid()
    {
        const ulong button = 1, second = 2, memory = 3, count = 4, delay = 5, late = 6, request = 7;
        var network = new ActivationNetwork([Contact(button, Button), Contact(second, Second), Node(new(memory), ActivationNodeKind.Memory),
                Node(new(count), ActivationNodeKind.PulseCount) with { TargetCount = 3 }, Timer(delay, 0), Node(new(late), ActivationNodeKind.Memory),
                Node(new(request), ActivationNodeKind.PhysicalRequest) with
                    { RequestTarget = PhysicalRequestTarget.ForRetention(new(120)), RequestOperation = PhysicalRequestOperation.Release }],
            [Into(button, memory, PortRole.SetIn), Into(button, count), Into(button, delay), Into(delay, late, PortRole.SetIn),
                Into(second, memory, PortRole.ResetIn), Into(second, count, PortRole.ResetIn), Into(second, late, PortRole.ResetIn), Into(second, request)]);
        ActivationCheckpoint Tick(ActivationCheckpoint state, uint tick, params ContactTriggerRead[] strikes)
        {
            var next = ActivationTestTicks.Advance(network, Bench.Value, state, strikes, new(tick), []);
            network.ValidateRead(next, new(tick), network.Substeps, Bench.Value);
            return next;
        }
        void Refused(ActivationCheckpoint state, uint tick) =>
            Assert.Throws<ArgumentException>(() => network.ValidateRead(state, new(tick), network.Substeps, Bench.Value));

        var set = Tick(Tick(network.Admit([]), 1), 2, Strike(Button, 7));
        var reset = Tick(set, 3, Strike(Second, 11));
        Assert.Equal((ActivationPhase.Latched, 1u), (Latch(set, memory).Phase, network.Memory(set.Memory, new(count)).Count));
        Assert.Equal((ActivationPhase.Clear, 0u, ActivationPhase.Latched),
            (Latch(reset, memory).Phase, network.Memory(reset.Memory, new(count)).Count, Latch(reset, request).Phase));
        Refused(Forge(reset, set, memory), 3);
        Refused(reset with { Memory = set.Memory }, 3);
        Refused(Forge(reset, set, request), 3);
        Assert.Equal(ActivationPhase.Clear, Latch(Tick(reset, 4), request).Phase);

        // Boundary 2 is ordinal 8: the delay's pulse carries that date and arrives in tick 3.
        var together = Tick(Tick(Tick(network.Admit([]), 1), 2, Strike(Button, 7), Strike(Second, 8)), 3);
        Assert.Equal((ActivationPhase.Latched, Latch(together, second).Occurrence.Time),
            (Latch(together, late).Phase, Latch(together, late).Occurrence.Time));
    }

    /// <summary>A lamp on each kind of source, all of which have pulsed by tick 5. As produced the read is admitted; it is refused with
    /// the lamp lit and its source dark, with the source lit and its lamp dark, and with the lamp dated a tick before its source's first
    /// pulse. Failure excluded: a corrupt goal lamp that counts towards a solve, whatever drives it.</summary>
    [Theory]
    [InlineData(1ul)]
    [InlineData(2ul)]
    [InlineData(3ul)]
    [InlineData(4ul)]
    [InlineData(5ul)]
    [InlineData(6ul)]
    public void ALampAgreesWithItsSourceOfAnyKind(ulong source)
    {
        var aperture = Bench.Value.PassageSensors[0];
        const ulong driver = 7, lamp = 8;
        var network = new ActivationNetwork([Contact(1, Button), new(new(2), aperture.Frame, ActivationNodeKind.PassageSource, default, Passage: aperture.Id),
                Node(new(3), ActivationNodeKind.Oscillator) with { Supply = new(9), IntervalTicks = 2 }, Watching(4, 9), Timer(5, 1, TimerCompletionPolicy.Rearm),
                Node(new(6), ActivationNodeKind.PulseCount) with { TargetCount = 1 }, Contact(driver, Second), Node(new(lamp), ActivationNodeKind.StickyFirstInput)],
            [Into(driver, 5), Into(driver, 6), Into(source, lamp)]);
        var clear = network.Admit([]);
        var state = clear;
        for (uint tick = 1; tick <= 5; tick++)
            state = ActivationTestTicks.Advance(network, Bench.Value, state, tick == 3 ? [Strike(Button, 11), Strike(Second, 11)] : [], new(tick), [],
                tick == 3 ? [Pass(11, 1)] : [], ActivationTestTicks.Supply(network, tick >= 3));
        void Admit(ActivationCheckpoint read) => network.ValidateRead(read, new(5), network.Substeps, Bench.Value);
        string Refusal(ActivationCheckpoint read) => Assert.Throws<ArgumentException>(() => Admit(read)).Message;

        Admit(state);
        var lit = Latch(state, lamp);
        Assert.Equal((ActivationPhase.Latched, Latch(state, source).Occurrence), (lit.Phase, lit.Occurrence));
        var memory = Enumerable.Range(0, state.Memory.Count).Select(i => (state.Memory[i].Node.Value == source ? clear : state).Memory[i]);
        Assert.NotEmpty(Refusal(Forge(state, clear, source) with { Memory = new([.. memory]) }));
        Assert.Equal("Activation output was lost.", Refusal(Forge(state, clear, lamp)));
        var early = Enumerable.Range(0, state.Activations.Count).Select(i => state.Activations[i])
            .Select(row => row == lit ? row with { EventOrdinal = row.EventOrdinal - 4, CauseOrdinal = row.CauseOrdinal - 4 } : row);
        Assert.Equal("Activation target differs from its routed source.", Refusal(state with { Activations = new([.. early]) }));
    }

    /// <summary>States that look contradictory and are not: this machine commits each of them, and the read admits every tick. A level
    /// that stood when the machine was built lights no lamp. A count that a reset cleared leaves its lamp lit, and its next emission is
    /// later than the pulse the lamp holds. A memory is dark after a reset although its clock has pulsed, and then holds a later pulse
    /// than the clock's first. A request is spent, and a re-arming delay is ready again, while the switch that sent them stays pressed.
    /// Failure excluded: a sound machine that faults part-way through a Run.</summary>
    [Fact]
    public void ASourceMayDisagreeWithWhatItsPulseLeftBehind()
    {
        const ulong button = 1, second = 2, clock = 3, reset = 4, level = 5, count = 6, delay = 7, memory = 8, request = 9, dark = 10, counted = 11;
        var network = new ActivationNetwork([Contact(button, Button), Contact(second, Second),
                Node(new(clock), ActivationNodeKind.Oscillator) with { Supply = new(101), IntervalTicks = 3 }, Watching(reset, 102),
                Node(new(level), ActivationNodeKind.Threshold) with { Threshold = Threshold(ThresholdSense.AtOrAbove, 5f, 3f) },
                Node(new(count), ActivationNodeKind.PulseCount) with { TargetCount = 1 }, Timer(delay, 1, TimerCompletionPolicy.Rearm),
                Node(new(memory), ActivationNodeKind.Memory), Node(new(request), ActivationNodeKind.PhysicalRequest) with
                    { RequestTarget = PhysicalRequestTarget.ForRetention(new(120)), RequestOperation = PhysicalRequestOperation.Release },
                Node(new(dark), ActivationNodeKind.StickyFirstInput), Node(new(counted), ActivationNodeKind.StickyFirstInput)],
            [Into(button, count), Into(second, count), Into(reset, count, PortRole.ResetIn), Into(count, counted), Into(button, delay), Into(button, request),
                Into(level, dark), Into(clock, memory, PortRole.SetIn), Into(reset, memory, PortRole.ResetIn)]);
        var states = new List<ActivationCheckpoint> { network.Admit([new(new(level), 6f)]) };
        for (uint tick = 1; tick <= 6; tick++)
        {
            ContactTriggerRead[] strikes = tick switch { 2 => [Strike(Button, 7)], 5 => [Strike(Second, 19)], _ => [] };
            states.Add(ActivationTestTicks.Advance(network, Bench.Value, states[^1], strikes, new(tick), [],
                supply: new([new(new(101), true, true), new(new(102), tick >= 4, tick >= 4)]), observations: [new(new(level), 6f)]));
            network.ValidateRead(states[^1], new(tick), network.Substeps, Bench.Value);
        }
        bool Lit(int tick, ulong node) => Latch(states[tick], node).Phase == ActivationPhase.Latched;
        ActivationTime Held(int tick, ulong node) => Latch(states[tick], node).Occurrence.Time;

        Assert.Equal((true, false), (Lit(6, level), Lit(6, dark)));
        Assert.Equal((true, false), (Lit(2, request), Lit(3, request)));
        Assert.Equal((ActivationTimerPhase.Counting, ActivationTimerPhase.Ready), (states[2].Timers[0].Phase, states[4].Timers[0].Phase));
        Assert.Equal((true, false, true), (Lit(3, count), Lit(4, count), Lit(4, counted)));
        Assert.Equal((true, false, true), (Lit(3, memory), Lit(4, memory), Lit(4, clock)));
        Assert.True(Lit(5, count) && Held(5, counted) < Held(5, count));
        Assert.True(Lit(6, memory) && Held(6, memory) > Held(6, clock));
    }

    /// <summary>A switch struck inside tick 2 starts a chain of three zero delays, with a count of 1 between the first two. The first
    /// delay is due at boundary 2 and can only pulse in tick 3, so its pulse and the count's are dated one boundary back, and the second
    /// delay is still counting at the boundary it is due at. Every committed read is admitted, and each delay ends one tick after the
    /// last. Failure excluded: a real machine that faults because the read calls its late delay overdue.</summary>
    [Fact]
    public void AChainOfZeroDelaysStartedInsideATickIsAdmittedThroughout()
    {
        var network = new ActivationNetwork([Contact(1, Button), Timer(2, 0), Timer(3, 0), Timer(4, 0),
            Node(new(5), ActivationNodeKind.PulseCount) with { TargetCount = 1 }], [Into(1, 2), Into(2, 5), Into(5, 3), Into(3, 4)]);
        var state = network.Admit([]);
        var elapsed = new List<ulong>();
        for (uint tick = 1; tick <= 6; tick++)
        {
            state = ActivationTestTicks.Advance(network, Bench.Value, state, tick == 2 ? [Strike(Button, 7)] : [], new(tick), []);
            network.ValidateRead(state, new(tick), network.Substeps, Bench.Value);
            elapsed.Add((ulong)new ulong[] { 2, 3, 4 }.Count(node => Latch(state, node).Phase == ActivationPhase.Latched));
        }
        Assert.Equal([0, 0, 1, 2, 3, 3], elapsed);
    }

    /// <summary>Random networks of every pulse and level kind, wired at random and fed random strikes, topples, breaks, passages, supplies
    /// and scalars, produce only states the committed read admits. Failure excluded: a player's machine that faults on a state its own
    /// network reached, whatever the wiring, with resets and several sources in one tick.</summary>
    [Fact]
    public void NoStateANetworkReachesIsRefused()
    {
        var latched = new HashSet<ActivationNodeKind>(); var lamplit = new HashSet<ActivationOccurrenceKind>();
        var sensor = Bench.Value.OrientationSensors[0]; var observer = Bench.Value.IntegrityObservers[0];
        for (var seed = 1; seed <= 400; seed++)
        {
            var random = new Random(seed);
            var network = RandomNetwork(random);
            var state = network.Admit(Levels(network, random));
            ulong passages = 0; uint breaks = 0;
            var tile = new OrientationSensorRead(sensor.Id, sensor.Body, ColliderOf(sensor.Body), OrientationSensorPhase.Armed, 0, 0);
            network.ValidateRead(state, new(0), network.Substeps, Bench.Value);
            for (uint tick = 1; tick <= 60; tick++)
            {
                var start = (tick - 1) * network.Substeps;
                ContactTriggerRead[] strikes = [.. new[] { (Id: 1UL, Body: Button), (Id: 2UL, Body: Second) }
                    .Where(row => Latch(state, row.Id).Phase == ActivationPhase.Clear && random.Next(12) == 0)
                    .Select(row => Strike(row.Body, start + 1 + (uint)random.Next((int)network.Substeps)))];
                PassageSensorRead[] passes = [.. Enumerable.Range(1, (int)network.Substeps).Where(_ => random.Next(20) == 0)
                    .Select(step => Pass(start + (uint)step, ++passages))];
                if (tile.Phase == OrientationSensorPhase.Armed && random.Next(20) == 0)
                    tile = tile with { Phase = OrientationSensorPhase.Fired, EventOrdinal = start + 1 + (uint)random.Next((int)network.Substeps) };
                IntegrityOccurrenceRead[] broken = tick > 1 && random.Next(12) == 0
                    ? [new(observer.Id, Ball, ++breaks, start - (uint)random.Next((int)network.Substeps))] : [];
                state = ActivationTestTicks.Advance(network, Bench.Value, state, strikes, new(tick), [tile], passes,
                    new([.. new ulong[] { 101, 102 }.Select(id => (Id: id, On: random.Next(3) != 0)).Select(row => new SupplyOutput(new(row.Id), row.On, row.On))]),
                    Levels(network, random), broken);
                var refusal = Record.Exception(() => network.ValidateRead(state, new(tick), network.Substeps, Bench.Value));
                Assert.True(refusal is null, $"seed {seed}, tick {tick}: {refusal?.Message}");
                foreach (var node in network.Nodes)
                {
                    var latch = Latch(state, node.Id.Value);
                    if (latch.Phase != ActivationPhase.Latched) continue;
                    latched.Add(node.Kind);
                    if (node.Kind == ActivationNodeKind.StickyFirstInput) lamplit.Add(latch.Occurrence.Kind);
                }
            }
        }
        // Setup precondition: every kind drawn below was latched somewhere, and every kind that pulses, a threshold's crossing included, lit a lamp.
        Assert.Equal((13, 9), (latched.Count, lamplit.Count));
    }

    private static PassageSensorRead Pass(uint ordinal, ulong number)
    {
        var aperture = Bench.Value.PassageSensors[0];
        return new(aperture.Id, aperture.Frame, Ball, ColliderOf(Ball), PassageSensorPhase.Fired, ordinal, 0, new(2), new(number));
    }

    private static ObservationRead[] Levels(ActivationNetwork network, Random random) =>
        [.. network.Nodes.ToArray().Where(node => node.Threshold.HasValue).Select(node => new ObservationRead(node.Id, random.Next(8)))];

    /// <summary>Two switches, an aperture, a tile, an envelope and fourteen nodes of random kinds, joined by every one of sixty random
    /// wires the network admits. One threshold in two watches a scalar that only a tick measures.</summary>
    private static ActivationNetwork RandomNetwork(Random random)
    {
        var aperture = Bench.Value.PassageSensors[0]; var sensor = Bench.Value.OrientationSensors[0]; var observer = Bench.Value.IntegrityObservers[0];
        List<ActivationNodeDeclaration> nodes = [Contact(1, Button), Contact(2, Second),
            new(new(3), aperture.Frame, ActivationNodeKind.PassageSource, default, Passage: aperture.Id),
            new(new(4), sensor.Body, ActivationNodeKind.OrientationSource, default, Sensor: sensor.Id),
            new(new(5), observer.Owner, ActivationNodeKind.IntegritySource, default, Integrity: observer.Id)];
        for (ulong id = 6; id <= 19; id++)
            nodes.Add(random.Next(10) switch
            {
                0 or 1 => Timer(id, (uint)random.Next(4), random.Next(2) == 0 ? TimerCompletionPolicy.Latch : TimerCompletionPolicy.Rearm),
                2 => Node(new(id), ActivationNodeKind.PulseCount) with { TargetCount = 1 + (uint)random.Next(3) },
                3 => Node(new(id), ActivationNodeKind.Oscillator) with { Supply = new(101), IntervalTicks = 1 + (uint)random.Next(5) },
                4 => Watching(id, 102) with { Edge = (EdgePolarity)(1 + random.Next(3)) },
                5 => Node(new(id), ActivationNodeKind.Threshold) with
                {
                    Threshold = Threshold(ThresholdSense.AtOrAbove, 5f, 3f, random.Next(2) == 0 ? 1f : null, (uint)random.Next(3)) with
                        { Observation = random.Next(2) == 0 ? ScalarObservation.StoreFraction(new(7)) : ScalarObservation.ConsumerGrant(new(7)) }
                },
                6 => Node(new(id), ActivationNodeKind.PhysicalRequest) with
                    { RequestTarget = PhysicalRequestTarget.ForRetention(new(id)), RequestOperation = PhysicalRequestOperation.Release },
                7 => Node(new(id), ActivationNodeKind.Boolean) with { Operation = (LogicGateOperation)(1 + random.Next(3)), InputCount = 3 },
                8 => Node(new(id), ActivationNodeKind.Memory),
                _ => Node(new(id), ActivationNodeKind.StickyFirstInput)
            });
        List<ActivationEdge> edges = [];
        for (var wire = 0; wire < 60; wire++)
        {
            ActivationEdge drawn = new(new(1 + (ulong)random.Next(19)), new(6 + (ulong)random.Next(14)), random.Next(5) switch
                { 0 or 1 => PortRole.SetIn, 2 => PortRole.ResetIn, _ => PortRole.ActivationIn }, random.Next(4) == 0 ? random.Next(3) : 0);
            if (Record.Exception(() => new ActivationNetwork([.. nodes], [.. edges, drawn])) is null) edges.Add(drawn);
        }
        return new([.. nodes], [.. edges]);
    }

    /// <summary>A timer of 300 s, the longest Run, is admitted at every cadence and one tick more is refused. The cadences step 8, 4 and
    /// 2 physical steps a tick. Failure excluded: a bound counted in the wrong clock, which at 60 Hz admits a timer of 2,400 s that can
    /// never end.</summary>
    [Theory]
    [InlineData(8u, 18_000u)]
    [InlineData(4u, 36_000u)]
    [InlineData(2u, 72_000u)]
    public void ATimerLastsAtMostTheLongestRunAtEveryCadence(uint substeps, uint ticks)
    {
        _ = new ActivationNetwork([Timer(1, ticks)], [], substeps);
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([Timer(1, ticks + 1)], [], substeps));
    }

    // ---- declarations ----

    /// <summary>A threshold whose levels are out of order for its sense, whose scalar is unknown, or whose rule is undefined is refused
    /// with its reason. Failure excluded: a decoded scene whose level can both assert and release on one value.</summary>
    [Fact]
    public void AMalformedThresholdIsRefusedWithItsReason()
    {
        var sound = Threshold(ThresholdSense.AtOrAbove, 5f, 3f, 1f);
        _ = new ActivationNetwork([Watch(sound)], []);
        _ = new ActivationNetwork([Watch(sound with { Off = 5f, Rearm = 5f })], []);
        foreach (var (threshold, reason) in new[]
        {
            (sound with { Observation = default }, AdmissionRefusal.UndefinedThresholdObservation),
            (sound with { Observation = ScalarObservation.Decoded((ScalarObservationKind)99, 7) }, AdmissionRefusal.UndefinedThresholdObservation),
            (sound with { Observation = ScalarObservation.Decoded(ScalarObservationKind.GasPressure, 0) }, AdmissionRefusal.UndefinedThresholdObservation),
            (sound with { Sense = (ThresholdSense)99 }, AdmissionRefusal.UndefinedThresholdRule),
            (sound with { Crossing = (EdgePolarity)99 }, AdmissionRefusal.UndefinedThresholdRule),
            (sound with { Off = 5.1f }, AdmissionRefusal.ThresholdLevelsOutOfOrder),
            (sound with { Rearm = 3.1f }, AdmissionRefusal.ThresholdLevelsOutOfOrder),
            (sound with { Sense = ThresholdSense.AtOrBelow }, AdmissionRefusal.ThresholdLevelsOutOfOrder),
            (sound with { On = float.NaN }, AdmissionRefusal.ThresholdLevelsOutOfOrder),
            (sound with { Rearm = float.NegativeInfinity }, AdmissionRefusal.ThresholdLevelsOutOfOrder),
            (sound with { AssertHoldTicks = uint.MaxValue }, AdmissionRefusal.ThresholdHoldOutsideRange),
            (sound with { ReleaseHoldTicks = uint.MaxValue }, AdmissionRefusal.ThresholdHoldOutsideRange)
        })
            Assert.Equal(reason, Assert.Throws<AdmissionRefusedException>(() => new ActivationNetwork([Watch(threshold)], [])).Reason);
    }

    /// <summary>Edge and boolean nodes with an undefined member, a missing field or too few or too many inputs are refused, and so are a
    /// wire to an input the node lacks, a second wire to one input, a pulse wired to a level input, and a loop of boolean nodes. Failure
    /// excluded: a decoded scene the network cannot evaluate, or would evaluate in an order it does not have.</summary>
    [Fact]
    public void MalformedEdgeAndBooleanNodesAreRefused()
    {
        var edge = Node(Edge, ActivationNodeKind.Edge) with { Supply = new(9), Edge = EdgePolarity.Rising };
        var both = Node(Both, ActivationNodeKind.Boolean) with { Operation = LogicGateOperation.And, InputCount = 2 };
        var other = both with { Id = new(6) };
        var level = Watch(Threshold(ThresholdSense.AtOrAbove, 5f, 3f) with { Crossing = null });
        static ActivationEdge Into(int input) => new(Level, Both, PortRole.ActivationIn, input);
        _ = new ActivationNetwork([edge], []);
        _ = new ActivationNetwork([both with { InputCount = 256 }], []);
        _ = new ActivationNetwork([level, both], [Into(0), Into(1)]);
        foreach (var node in new[]
        {
            edge with { Edge = null }, edge with { Edge = (EdgePolarity)99 }, edge with { Supply = default }, edge with { InputCount = 2 },
            both with { Operation = null }, both with { Operation = (LogicGateOperation)99 }, both with { InputCount = 1 }, both with { InputCount = 257 },
            both with { Edge = EdgePolarity.Rising }
        })
            Assert.Throws<ArgumentException>(() => new ActivationNetwork([node], []));
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([level, both], [Into(2)]));
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([level, both], [Into(-1)]));
        Assert.Throws<ArgumentException>(() => new ActivationNetwork([edge, both], [new(Edge, Both, PortRole.ActivationIn, 0)]));
        Assert.Throws<SignalTopologyException>(() => new ActivationNetwork([level, both, other],
            [Into(0), new(other.Id, Both, PortRole.ActivationIn, 0)]));
        Assert.Equal(SignalTopologyRejection.InstantaneousCycle, Assert.Throws<SignalTopologyException>(() => new ActivationNetwork([both, other],
            [new(Both, other.Id, PortRole.ActivationIn), new(other.Id, Both, PortRole.ActivationIn)])).Reason);
    }
}
