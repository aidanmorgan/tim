using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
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
        ActivationEdge Into(int input) => new(Level, Both, PortRole.ActivationIn, input);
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
