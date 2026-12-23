using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>Contact rows on any body pair (story ENGINE-CONTACT-OBSERVATIONS; Sensors §3; Multi-Domain §1, contact work). Each test
/// runs the production engine through scene admission and states the defect its assertions exclude. Expectations come from the
/// declared rule applied to the observed motion, never from a production constant.</summary>
public sealed class ContactObservationTests
{
    private const float BallRadius = .1f;
    private const float BlockHalfHeight = .1f;
    private const int TicksPerSecond = 120;
    private const int StepsPerTick = 4;

    /// <summary>A pair's restitution is the product of its colliders' (Physics Core §5.6 item 4), so a ball of restitution 0.5 on a
    /// block of restitution 1, with a 0.1 m/s bounce threshold, arriving at 3 m/s strikes again at 1.5, 0.75 and 0.375 m/s.</summary>
    private static readonly LawMaterial HalfBounce = new(.5f, .1f, .3f, 0f);
    private static readonly LawMaterial FullBounce = new(1f, .1f, .3f, 0f);

    /// <summary>One strike: the tick it falls in, so its event ordinals lie in [<see cref="FirstOrdinal"/>, <see cref="LastOrdinal"/>],
    /// and its approach, between the ball's speed at the start of that tick and that speed plus one tick of gravity.</summary>
    private readonly record struct Strike(int Tick, float SlowestApproach, float FastestApproach)
    {
        public uint FirstOrdinal => (uint)((Tick - 1) * StepsPerTick + 1);
        public uint LastOrdinal => (uint)(Tick * StepsPerTick);
    }

    private readonly record struct Hit(int Tick, ContactWorkEffect Effect, float Debit);

    /// <summary>A 1 kg ball dropped onto a static block, arriving at <paramref name="arrival"/>; with <paramref name="work"/>, the block
    /// owns a store-less work naming the ball.</summary>
    private static (LawWorld World, GpuBodyId Ball) Bounce(float arrival, bool work, float threshold, uint cooldown)
    {
        var scene = new LawScene(false);
        var block = scene.StaticBox(Vector3.Zero, new(.5f, BlockHalfHeight, .5f), material: FullBounce);
        var ball = scene.Sphere(new(0f, BlockHalfHeight + BallRadius + .001f, 0f), BallRadius, 1f, HalfBounce, new(0f, -arrival, 0f),
            default, 0f, LawScene.Gravity);
        if (work) scene.StorelessContactWork(block, new(BodyTargetKind.NamedBody, ball), threshold, cooldown);
        return (scene.Admit(), ball);
    }

    /// <summary>Steps <paramref name="world"/> for <paramref name="ticks"/>, recording each strike (the ball's vertical velocity turning
    /// from down to up within a tick), each new work occurrence on the ball and the ball's position at every tick.</summary>
    private static (List<Strike> Strikes, List<Hit> Hits, List<Vector3> Path, LawState Final) Observe(LawWorld world, GpuBodyId ball,
        int ticks)
    {
        var strikes = new List<Strike>(); var hits = new List<Hit>(); var path = new List<Vector3>();
        var previous = world.Initial(ball).Velocity.Y; var sequence = 0u;
        var gravityPerTick = -LawScene.Gravity / TicksPerSecond;
        var final = world.Step(ticks, (tick, state) =>
        {
            var body = state[ball];
            path.Add(body.Position);
            if (previous < 0f && body.Velocity.Y > 0f) strikes.Add(new(tick, -previous, -previous + gravityPerTick));
            previous = body.Velocity.Y;
            foreach (var occurrence in state.Interactions.Works.Values)
                if (occurrence.Target == ball && occurrence.Sequence != sequence)
                {
                    sequence = occurrence.Sequence;
                    hits.Add(new(tick, occurrence.Effect, occurrence.Debit.Value));
                }
        });
        return (strikes, hits, path, final);
    }

    /// <summary>The ticks of the strikes the repeating-hit rule publishes: each strike at or above <paramref name="threshold"/> whose
    /// start is at least <paramref name="cooldown"/> steps after the last published strike. A strike whose tick window straddles the
    /// threshold or the cooldown edge makes the scene unfit (a setup precondition), so the oracle never guesses inside one tick.</summary>
    private static (List<int> Published, int BlockedByCooldown) RepeatingHits(IEnumerable<Strike> strikes, float threshold, uint cooldown)
    {
        var published = new List<int>(); Strike? last = null; var blocked = 0;
        foreach (var strike in strikes)
        {
            if (strike.SlowestApproach < threshold && strike.FastestApproach >= threshold)
                throw new InvalidOperationException($"Setup precondition: the strike at tick {strike.Tick} sits at the threshold.");
            if (strike.FastestApproach < threshold) continue;
            if (last is { } previous)
            {
                if (strike.LastOrdinal < previous.FirstOrdinal + cooldown) { blocked++; continue; }
                if (strike.FirstOrdinal < previous.LastOrdinal + cooldown)
                    throw new InvalidOperationException($"Setup precondition: the strike at tick {strike.Tick} sits at the cooldown edge.");
            }
            published.Add(strike.Tick);
            last = strike;
        }
        return (published, blocked);
    }

    // C11 (story case: the repeating qualified hit). A store-less ContactWork (TargetSpeed 0, no store) publishes one Passive
    // occurrence, debit 0, per strike at or above its threshold whose start is at least its cooldown after the pair's last occurrence,
    // and changes no motion. The cooldown is 100 steps: at restitution 0.5 the strikes come 147, 73 and 37 steps apart, so the second
    // strike is outside the cooldown and the third (0.75 m/s, above the 0.5 m/s threshold) is inside it; 72 steps would put the third
    // strike one step from the edge. Failure excluded: a store-less work refused or publishing once only (the Balloon's once-per-Run
    // rule), an occurrence inside the cooldown or below the threshold, a Paid effect or debit with no store, or a release row that
    // kicks the ball (at the 1.5 m/s rebound a 0.1 m/s change moves the next apex 15 mm, far outside the 1 mm bound).
    [Fact]
    public void AStorelessWorkIsARepeatingQualifiedHit()
    {
        const float threshold = .5f; const uint cooldown = 100;
        var (world, ball) = Bounce(3f, work: true, threshold, cooldown);
        var (strikes, hits, path, final) = Observe(world, ball, 2 * TicksPerSecond);
        var (expected, blocked) = RepeatingHits(strikes, threshold, cooldown);
        if (expected.Count < 2 || blocked == 0)
            throw new InvalidOperationException("Setup precondition: the scene must repeat and meet the cooldown; strikes " +
                string.Join(", ", strikes));

        Assert.Equal(expected, hits.Select(hit => hit.Tick).ToList());
        Assert.All(hits, hit => Assert.Equal((ContactWorkEffect.Passive, 0f), (hit.Effect, hit.Debit)));
        Assert.Equal((uint)hits.Count, PhysicsGpuAbi.ReadContactWorks(final.World, final.Interactions)[0].OccurrenceCount);

        var (twin, twinBall) = Bounce(3f, work: false, threshold, cooldown);
        var (_, _, twinPath, _) = Observe(twin, twinBall, 2 * TicksPerSecond);
        for (var tick = 0; tick < path.Count; tick++)
            Assert.True((path[tick] - twinPath[tick]).Length() <= 1e-3f, $"tick {tick + 1}: {path[tick]} against {twinPath[tick]}");
    }

    // C11 control: every strike below the threshold publishes nothing (arrival 3 m/s, threshold 3.5 m/s: the fastest approach is at
    // most 3.09 m/s). Failure excluded: a store-less work that ignores its threshold.
    [Fact]
    public void AStorelessWorkBelowItsThresholdPublishesNothing()
    {
        var (world, ball) = Bounce(3f, work: true, threshold: 3.5f, cooldown: 100);
        var (strikes, hits, _, _) = Observe(world, ball, TicksPerSecond);
        if (strikes.Count == 0) throw new InvalidOperationException("Setup precondition: the ball strikes the block.");
        Assert.Empty(hits);
    }

    /// <summary>A material that keeps no rebound (pair restitution 0), so a strike's whole impulse is J = m v.</summary>
    private static readonly LawMaterial Dead = new(0f, .1f, .3f, 0f);

    /// <summary>D6: a touch ends 0.1 s (48 steps at 480 Hz) after its last touching step, at the next tick boundary.</summary>
    private const int TouchEndSteps = 48;

    /// <summary>One integrity occurrence: its number, the striking body and its event ordinal.</summary>
    private readonly record struct Occurrence(uint Number, GpuBodyId Other, uint Ordinal)
    {
        public int Tick => (int)((Ordinal - 1) / StepsPerTick) + 1;
    }

    /// <summary>Steps <paramref name="world"/>, recording each strike of <paramref name="striker"/> (a downward speed above 0.05 m/s at
    /// least halved within a tick), every new occurrence of the scene's first integrity observer, and the striker's position at every
    /// tick.</summary>
    private static (List<Occurrence> Occurrences, List<Strike> Strikes, List<Vector3> Path, LawState Final) ObserveIntegrity(
        LawWorld world, GpuBodyId striker, int ticks)
    {
        var occurrences = new List<Occurrence>(); var strikes = new List<Strike>(); var path = new List<Vector3>();
        var previous = world.Initial(striker).Velocity.Y; var seen = 0u;
        var gravityPerTick = -LawScene.Gravity / TicksPerSecond;
        var final = world.Step(ticks, (tick, state) =>
        {
            var body = state[striker];
            path.Add(body.Position);
            if (previous < -.05f && body.Velocity.Y > previous / 2f) strikes.Add(new(tick, -previous, -previous + gravityPerTick));
            previous = body.Velocity.Y;
            var newest = seen;
            foreach (var (key, pair) in state.Interactions.Integrity.OrderBy(entry => entry.Value.Number))
                if (pair.Number > seen)
                {
                    occurrences.Add(new(pair.Number, key.Other, pair.EventOrdinal));
                    newest = Math.Max(newest, pair.Number);
                }
            seen = newest;
        });
        return (occurrences, strikes, path, final);
    }

    /// <summary>A 1 kg ball of <paramref name="ballMaterial"/> dropped onto a static block of <paramref name="blockMaterial"/>, arriving
    /// at <paramref name="arrival"/>; with <paramref name="threshold"/>, the block owns a store-less integrity observer on its body,
    /// publishing as <paramref name="repeat"/> says.</summary>
    private static (LawWorld World, GpuBodyId Ball) Drop(float arrival, float? threshold, float minimumApproach, IntegrityRepeat repeat,
        LawMaterial ballMaterial, LawMaterial blockMaterial, float strikerConcentration = 1f, float observerConcentration = 1f)
    {
        var scene = new LawScene(false);
        var block = scene.StaticBox(Vector3.Zero, new(.5f, BlockHalfHeight, .5f), material: blockMaterial);
        var ball = scene.Sphere(new(0f, BlockHalfHeight + BallRadius + .001f, 0f), BallRadius, 1f, ballMaterial, new(0f, -arrival, 0f),
            default, 0f, LawScene.Gravity);
        scene.Concentrate(scene.ColliderOf(ball), strikerConcentration);
        scene.Concentrate(scene.ColliderOf(block), observerConcentration);
        if (threshold is { } value) scene.IntegrityObserver(block, value, minimumApproach, repeat);
        return (scene.Admit(), ball);
    }

    private static Strike FirstStrike(List<Strike> strikes) =>
        strikes.Count > 0 ? strikes[0] : throw new InvalidOperationException("Setup precondition: the ball strikes the block.");

    /// <summary>A static slab (the Wall, sized by its instance) owning a store-less integrity observer of <paramref name="threshold"/>
    /// N·s and minimum approach 0.5 m/s, publishing as <paramref name="repeat"/> says, whose <c>Integrity</c> signal node drives its
    /// ActivationOut port (D4).</summary>
    private static BundleEntry IntegrityBlock(IntegrityRepeat repeat = IntegrityRepeat.EveryStrike, float threshold = .5f)
    {
        var template = TestBundle.Entry(new("wall"));
        var outlet = Assert.Single(TestBundle.Entry(new("ball_detector")).Ports, port => port.Id == new PortId("ActivationOut"));
        return template with
        {
            Metadata = template.Metadata with { Id = "integrity_block" },
            Domains = [.. template.Domains.Append(SimulationDomain.Signal).Distinct()],
            Ports = [outlet with { LocalPosition = new(0f, .1f, 0f) }],
            Events = [new(SimulationEventKind.IntegrityBroken, Integrity: new(1))],
            Signal = new([new SignalIntegrityDescriptor(new("signal"), new(1))], [],
                [new(new PortId("ActivationOut"), new(new("signal"), SignalTerminal.Output))]),
            Mechanical = template.Mechanical! with
            {
                IntegrityObservers = [new(new(1), new(0), ContactOwnerForm.Body, [], null, MechanicalValue.Fixed(threshold),
                    MechanicalValue.Fixed(.5f), repeat)]
            }
        };
    }

    /// <summary>A Bowling ball (4 kg) falls about 0.3 m onto the integrity block, so its strike carries about 10 N·s, at least twenty
    /// times the threshold in any one step; a Lamp stands clear of both, wired to the block's ActivationOut or not. Steps 2 s and
    /// returns the observer's records, the first tick the Lamp was latched (0 if never) and its latched input.</summary>
    private static async Task<(SimulationEventRecord[] Broken, int LampTick, ActivationLatch Lamp, ulong Node)> StrikeWithLamp(bool wired)
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        var entry = IntegrityBlock();
        using var physics = DeclaredPhysics.Scoped([entry]);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(new PartId("integrity_block"), entry.Ports)]));
        Assert.Empty(BundleValidator.Validate([new("integrity_block", entry)]));
        var scene = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new("integrity_block"), new(1), 0f, 1f, 0f, 0, 0, 0, 1,
                    new([new(new("width"), 1), new(new("height"), .4f), new(new("thickness"), 1)])),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new("bowling"), new(2), 0f, 1.4f + .14f + .3f, 0f, 0, 0, 0, 1),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new("lamp"), new(3), 3f, 1f, 0f, 0, 0, 0, 1)),
            Connections: wired
                ? new(new WorkshopConnection(new(1), new PortId("ActivationOut"), new(3), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation))
                : new());
        await harness.Require(WorkshopCommandKind.Construct, scene);
        await harness.Run();
        var node = harness.Construction.Instances.Identities[new(1)].Signals[new("signal")].Node.Value;
        var lampTick = 0; ActivationLatch lamp = default;
        for (var tick = 1; tick <= 2 * TicksPerSecond; tick++)
        {
            await harness.Advance(1);
            var row = Enumerable.Range(0, harness.Committed.Activations.Count).Select(i => harness.Committed.Activations[i])
                .Single(latch => latch.Owner.Value == 3);
            if (lampTick == 0 && row.Phase == ActivationPhase.Latched) (lampTick, lamp) = (tick, row);
        }
        return ([.. harness.Of(SimulationEventKind.IntegrityBroken)], lampTick, lamp, node);
    }

    // C6 (story case 4: a store-less observer). A 1 kg ball strikes a static block at 3 m/s with no rebound, so J = 3 N·s; the largest
    // one-step share of a strike's impulse was measured at 0.81 J (run log E3), inside [J/2, J]. At 0.4 J the observer publishes
    // exactly one occurrence, naming the ball, inside the strike's tick, keeps Broken with that occurrence's time, and moves nothing:
    // the ball's path stays within 1 mm of the same scene without the observer. Through the device, the observer's Integrity node
    // signals: a Lamp wired to it latches in the tick after the first occurrence's tick (Sensors §3 next-tick read), its input naming
    // the node, the striking ball and that occurrence's substep, at that tick's boundary. Failure excluded: a store-less observer
    // refused or silent, a duplicate occurrence for one strike, an observer that pushes on its bodies, an occurrence timed outside its
    // strike, a pulse read in the occurrence's own tick (a same-tick loop) or later than the next, and a pulse naming another cause.
    [Fact]
    public async Task AStorelessObserverPublishesAndSignalsAndChangesNothingElse()
    {
        const float arrival = 3f; const float impulse = 1f * arrival;
        var (world, ball) = Drop(arrival, .4f * impulse, .1f, IntegrityRepeat.EveryStrike, Dead, Dead);
        var (occurrences, strikes, path, final) = ObserveIntegrity(world, ball, 2 * TicksPerSecond);
        var strike = FirstStrike(strikes);

        var occurrence = Assert.Single(occurrences);
        Assert.Equal((1u, ball), (occurrence.Number, occurrence.Other));
        Assert.InRange(occurrence.Ordinal, strike.FirstOrdinal, strike.LastOrdinal);
        var read = Assert.Single(PhysicsGpuAbi.ReadIntegrity(final.World));
        Assert.Equal((IntegrityPhase.Broken, occurrence.Ordinal, 1u), (read.Phase, read.Ordinal, read.OccurrenceCount));

        var (twin, twinBall) = Drop(arrival, null, .1f, IntegrityRepeat.EveryStrike, Dead, Dead);
        var (_, _, twinPath, _) = ObserveIntegrity(twin, twinBall, 2 * TicksPerSecond);
        for (var tick = 0; tick < path.Count; tick++)
            Assert.True((path[tick] - twinPath[tick]).Length() <= 1e-3f, $"tick {tick + 1}: {path[tick]} against {twinPath[tick]}");

        var (broken, lampTick, lamp, node) = await StrikeWithLamp(wired: true);
        if (broken.Length == 0) throw new InvalidOperationException("Setup precondition: the Bowling ball breaks the observer.");
        var first = broken[0];
        Assert.Equal((1u, 2UL), (first.Count, first.Other));
        Assert.Equal((int)first.Tick + 1, lampTick);
        Assert.Equal((ActivationOccurrenceKind.Integrity, node, (uint)lampTick * StepsPerTick, 0f),
            (lamp.Kind, lamp.Emitter.Value, lamp.EventOrdinal, lamp.EventPhase));
        Assert.Equal((2UL, first.Ordinal, ActivationCauseKind.Physical), (lamp.Body.Value, lamp.CauseOrdinal, lamp.CauseKind));
    }

    // C6 control (unwired). The same strike with the Lamp unwired publishes the observer's occurrence but lights nothing for 2 s.
    // Failure excluded: a pulse that reaches an input it is not connected to.
    [Fact]
    public async Task AnUnwiredIntegrityNodeLightsNoLamp()
    {
        var (broken, lampTick, _, _) = await StrikeWithLamp(wired: false);
        if (broken.Length == 0) throw new InvalidOperationException("Setup precondition: the Bowling ball breaks the observer.");
        Assert.Equal(0, lampTick);
    }

    public enum StrikerPair { LightThenHeavy, Equal, EqualMirrored }

    /// <summary>Two Tennis balls (radius 0.25 m) fall side by side onto a 2 × 0.4 × 1 m integrity block whose whole-body observer
    /// (0.02 N·s) publishes as <paramref name="repeat"/> says: instance 2 at x = −0.5 m (1 kg for <see cref="StrikerPair.LightThenHeavy"/>,
    /// 4 kg otherwise) and instance 3 at x = +0.5 m (4 kg), the two places swapped for <see cref="StrikerPair.EqualMirrored"/>, each
    /// released at rest with its lowest point 0.3 m above the block, so both arrive at about 2.4 m/s in the same substep, their contacts
    /// alike but for mass. Steps 2 s through the device, which validates every committed read, and returns the observer's records,
    /// ordered by occurrence number, and its committed read.</summary>
    private static async Task<(SimulationEventRecord[] Broken, IntegrityRead Read)> TwoBallsStrike(IntegrityRepeat repeat, StrikerPair pair)
    {
        const float surface = 1.4f, drop = .3f, radius = .25f, heavy = 4f;
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        var entry = IntegrityBlock(repeat, .02f);
        using var physics = DeclaredPhysics.Scoped([entry]);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(new PartId("integrity_block"), entry.Ports)]));
        // The Tennis ball's declared defaults (bounce 0.85, buoyancy 0, drag 0.04 /s) with the case's mass.
        WorkshopGenericInstance Ball(ulong instance, float x, float mass) => WorkshopInput.Generic(RuntimeTestServices.Bundle, new("tennis"),
            new(instance), x, surface + radius + drop, 0f, 0, 0, 0, 1, new([new(new("mass"), mass), new(new("bounce"), .85f),
                new(new("radius"), radius), new(new("buoyancy"), 0f), new(new("drag"), .04f)]));
        var scene = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new("integrity_block"), new(1), 0f, 1f, 0f, 0, 0, 0, 1,
                    new([new(new("width"), 2), new(new("height"), .4f), new(new("thickness"), 1)])),
                Ball(2, pair == StrikerPair.EqualMirrored ? .5f : -.5f, pair == StrikerPair.LightThenHeavy ? 1f : heavy),
                Ball(3, pair == StrikerPair.EqualMirrored ? -.5f : .5f, heavy)),
            Connections: new());
        await harness.Require(WorkshopCommandKind.Construct, scene);
        await harness.Run();
        await harness.Advance(2 * TicksPerSecond);
        return ([.. harness.Of(SimulationEventKind.IntegrityBroken).OrderBy(record => record.Count)],
            harness.Committed.IntegrityObservers[0]);
    }

    // N1 (coordinator ruling, 20 December 2026): a Once observer struck over its threshold by two bodies in one substep publishes one
    // occurrence. Two balls fall 0.3 m side by side onto a 0.02 N·s Once observer and both exceed it in the same substep (setup
    // precondition, from the EveryStrike twin of the same scene: its first two occurrences share one ordinal). Predicted:
    // - LightThenHeavy: the 1 kg ball (instance 2) and the 4 kg ball (instance 3) strike alike at the same speed, so the heavy ball's
    //   measure is about four times the light one's: it ruptures the observer, though its identity is the higher;
    // - Equal and EqualMirrored: equal balls at equal heights give equal measures, so the lower identity, instance 2, ruptures it on
    //   whichever side it falls. The mirrored placement shows the tie is exact: a measure larger by any margin on one side would make
    //   the winner follow the side, and one of the two rows would name instance 3.
    // Either way: exactly one IntegrityBroken, count 1, in the twin's strike substep; the committed read Broken with count 1; and 2 s
    // of device Advance without a read fault. Failure excluded: a Once observer publishing twice in one substep (the reader faults on
    // count 2), a winner chosen by identity alone (the light ball in the first row), and a tie broken by anything but the lowest
    // identity, such as position or the last measure (instance 3 in one of the tie rows).
    [Theory]
    [InlineData(StrikerPair.LightThenHeavy, 3UL)]
    [InlineData(StrikerPair.Equal, 2UL)]
    [InlineData(StrikerPair.EqualMirrored, 2UL)]
    public async Task AOnceObserverStruckByTwoBodiesInOneSubstepPublishesOnceForTheStrongest(StrikerPair pair, ulong winner)
    {
        var (twin, _) = await TwoBallsStrike(IntegrityRepeat.EveryStrike, pair);
        if (twin.Length < 2 || twin[0].Ordinal != twin[1].Ordinal)
            throw new InvalidOperationException("Setup precondition: both balls exceed the threshold in one substep.");
        var (broken, read) = await TwoBallsStrike(IntegrityRepeat.Once, pair);
        var occurrence = Assert.Single(broken);
        Assert.Equal((1u, winner, twin[0].Ordinal), (occurrence.Count, occurrence.Other, occurrence.Ordinal));
        Assert.Equal((IntegrityPhase.Broken, 1u), (read.Phase, read.OccurrenceCount));
    }

    // N1 control: the same two strikes on an EveryStrike observer publish both bodies' occurrences in that substep, numbered in
    // ascending identity. Failure excluded: the Once winner rule applied to an observer that counts every strike.
    [Fact]
    public async Task AnEveryStrikeObserverStruckByTwoBodiesInOneSubstepPublishesBoth()
    {
        var (broken, _) = await TwoBallsStrike(IntegrityRepeat.EveryStrike, StrikerPair.LightThenHeavy);
        if (broken.Length == 0) throw new InvalidOperationException("Setup precondition: the balls break the observer.");
        Assert.Equal([(1u, 2UL), (2u, 3UL)],
            broken.Where(record => record.Ordinal == broken[0].Ordinal).Select(record => (record.Count, record.Other)));
    }

    public enum PulseResponse { FirstRead, SecondRead, FirstReadPlusOneSecond, HoldsFromFirstRead }

    // C6 / D4 (repeat pulses, device, every catalogue activation input). Two Bowling balls fall onto the store-less observer, 0.3 m and
    // 1.0 m, so they strike in different ticks (about 0.25 s and 0.45 s). The observer publishes occurrence 1 for the first ball and 2
    // for the second, and its Integrity node drives one consumer placed well clear of the strike. The device validates every committed
    // read, so 2 s of Advance without a fault shows both pulses pass the read proof through that consumer. Each consumer's first
    // latched row, at a tick boundary, lands where its declared behaviour puts it: a Lamp, a Latch set and the Fan, Cannon and Wound
    // Spring requests at the first read (the first occurrence's tick + 1), a Counter of target 2 at the second read, and a 1 s Delay at
    // the first read + 120 ticks. A Hold Timer (2 s window, rearming, no elapsed signal) latches no row; its window starts counting at
    // the first read and the busy timer ignores the second pulse, so its start stays put. Failure excluded: a second strike that never
    // pulses, a counter that fires on the first, a timer that restarts on the second pulse, and a pulse proof that faults the Run once a
    // wired observer is struck twice.
    [Theory]
    [InlineData("lamp", "ActivationIn", PulseResponse.FirstRead)]
    [InlineData("counter", "ActivationIn", PulseResponse.SecondRead)]
    [InlineData("delay", "ActivationIn", PulseResponse.FirstReadPlusOneSecond)]
    [InlineData("hold_timer", "ActivationIn", PulseResponse.HoldsFromFirstRead)]
    [InlineData("latch", "SetIn", PulseResponse.FirstRead)]
    [InlineData("fan", "ActivationIn", PulseResponse.FirstRead)]
    [InlineData("cannon", "ActivationIn", PulseResponse.FirstRead)]
    [InlineData("wound_spring", "ActivationIn", PulseResponse.FirstRead)]
    public Task EveryActivationInputAcceptsRepeatedIntegrityPulses(string consumer, string input, PulseResponse expected) =>
        StrikeTwiceInto(consumer, input, expected, together: false);

    // C6 / D4 (two pulses at one boundary). The same consumers with both balls dropped 0.3 m, so both strikes land in one tick and the
    // observer's two occurrences reach the next read together, in number order. Every consumer responds at that first read as above,
    // except that the Counter of target 2 now counts both pulses in it and latches there too. Failure excluded: a second same-boundary
    // pulse from one emitter that faults a first-input race, a joint-timer check or a counter crossing.
    [Theory]
    [InlineData("lamp", "ActivationIn", PulseResponse.FirstRead)]
    [InlineData("counter", "ActivationIn", PulseResponse.SecondRead)]
    [InlineData("delay", "ActivationIn", PulseResponse.FirstReadPlusOneSecond)]
    [InlineData("hold_timer", "ActivationIn", PulseResponse.HoldsFromFirstRead)]
    [InlineData("latch", "SetIn", PulseResponse.FirstRead)]
    [InlineData("fan", "ActivationIn", PulseResponse.FirstRead)]
    [InlineData("cannon", "ActivationIn", PulseResponse.FirstRead)]
    [InlineData("wound_spring", "ActivationIn", PulseResponse.FirstRead)]
    public Task EveryActivationInputAcceptsTwoIntegrityPulsesInOneRead(string consumer, string input, PulseResponse expected) =>
        StrikeTwiceInto(consumer, input, expected, together: true);

    private static async Task StrikeTwiceInto(string consumer, string input, PulseResponse expected, bool together)
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        var entry = IntegrityBlock();
        using var physics = DeclaredPhysics.Scoped([entry]);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(new PartId("integrity_block"), entry.Ports)]));
        var inputPort = input switch
        {
            "ActivationIn" => new PortId("ActivationIn"),
            "SetIn" => new PortId("SetIn"),
            _ => throw new ArgumentOutOfRangeException(nameof(input), input, "Undefined input port."),
        };
        InstanceParameterCollection? parameters = consumer == "counter" ? new([new(new("target_count"), 2)]) : null;
        await harness.Require(WorkshopCommandKind.Construct, new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new("integrity_block"), new(1), 0f, 1f, 0f, 0, 0, 0, 1,
                    new([new(new("width"), 1), new(new("height"), .4f), new(new("thickness"), 1)])),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new("bowling"), new(2), -.35f, 1.4f + .14f + .3f, 0f, 0, 0, 0, 1),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new("bowling"), new(3), .35f, 1.4f + .14f + (together ? .3f : 1f), 0f, 0, 0, 0, 1),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new(consumer), new(4), 8f, 1f, 8f, 0, 0, 0, 1, parameters)),
            Connections: new(new WorkshopConnection(new(1), new PortId("ActivationOut"), new(4), inputPort, WorkshopConnectionDomain.Activation))));
        await harness.Run();
        ActivationTimerState Timer(WorkshopRead read) => Enumerable.Range(0, read.Timers.Count).Select(i => read.Timers[i])
            .Single(row => row.Node == SignalTestNodes.Only(read.Activations, new(4)));
        var latchedTick = 0; ActivationLatch latched = default;
        var countingTick = 0; ActivationTimerState started = default;
        for (var tick = 1; tick <= 2 * TicksPerSecond; tick++)
        {
            await harness.Advance(1);
            var rows = Enumerable.Range(0, harness.Committed.Activations.Count).Select(i => harness.Committed.Activations[i])
                .Where(latch => latch.Owner.Value == 4 && latch.Phase == ActivationPhase.Latched).ToArray();
            if (latchedTick == 0 && rows.Length != 0) (latchedTick, latched) = (tick, rows[0]);
            if (expected != PulseResponse.HoldsFromFirstRead || countingTick != 0) continue;
            var timer = Timer(harness.Committed);
            if (timer.Phase == ActivationTimerPhase.Counting) (countingTick, started) = (tick, timer);
        }
        // Numbers run 1..n and name both balls; a rebound that re-arms its pair (D6) may add later numbers, and records sharing a
        // substep are sequenced by body, so the predictions key on occurrence numbers, not on balls or record order.
        var broken = harness.Of(SimulationEventKind.IntegrityBroken).OrderBy(record => record.Count).ToArray();
        if (broken.Length < 2) throw new InvalidOperationException("Setup precondition: both balls break the observer.");
        Assert.Equal(Enumerable.Range(1, broken.Length).Select(number => (uint)number), broken.Select(record => record.Count));
        Assert.Equal([2UL, 3UL], broken.Select(record => record.Other).Distinct().Order());
        if ((broken[1].Tick == broken[0].Tick) != together)
            throw new InvalidOperationException($"Setup precondition: the balls strike {(together ? "in one tick" : "in different ticks")}.");
        if (expected == PulseResponse.HoldsFromFirstRead)
        {
            var final = Timer(harness.Committed);
            Assert.Equal(((int)broken[0].Tick + 1, 2UL * TicksPerSecond), (countingTick, started.DueTick - started.StartedTick));
            Assert.Equal((ActivationTimerPhase.Counting, started.StartedTick), (final.Phase, final.StartedTick));
            Assert.Equal(0, latchedTick);
            return;
        }
        var predicted = expected switch
        {
            PulseResponse.FirstRead => (int)broken[0].Tick + 1,
            PulseResponse.SecondRead => (int)broken[1].Tick + 1,
            PulseResponse.FirstReadPlusOneSecond => (int)broken[0].Tick + 1 + TicksPerSecond,
            _ => throw new ArgumentOutOfRangeException(nameof(expected), expected, "Undefined response."),
        };
        Assert.Equal(predicted, latchedTick);
        Assert.Equal((uint)latchedTick * StepsPerTick, latched.EventOrdinal);
        // Two causes share this boundary only when the strikes share a tick: the Lamp's first input is occurrence 1's.
        if (together && consumer == "lamp")
            Assert.Equal((broken[0].Other, broken[0].Ordinal), (latched.Body.Value, latched.CauseOrdinal));
    }

    public enum CounterRace { CountedOnly, DirectAndCounted, TwoCounters }

    // R12 (counter path classification for a repeating boundary-timed source). One integrity pulse (occurrence 1, substep 3) reaches
    // a Lamp at tick 2's boundary through a Counter of target 1, and the read proof must classify each path to the Lamp:
    // - counted only (control): the Lamp's one input is the Counter's threshold, so it latches that threshold;
    // - direct and counted: the pulse also reaches the Lamp directly; it is the threshold's required predecessor (its path runs
    //   through the Counter's input), so the Lamp latches the pulse itself;
    // - two counters: the pulse feeds two Counters of target 1 that both reach the Lamp; neither threshold descends from the other
    //   (each Counter's input bypasses the other), so either may win, and the Lamp latches one of the two thresholds.
    // Every case's checkpoint passes read validation, all at substep 8 with the pulse's cause. Failure excluded: a pulse that loses
    // the race to a threshold derived from it, a parallel threshold taken as another's predecessor (a read the proof refuses), and an
    // integrity path the proof cannot trace (a faulted read).
    [Theory]
    [InlineData(CounterRace.CountedOnly)]
    [InlineData(CounterRace.DirectAndCounted)]
    [InlineData(CounterRace.TwoCounters)]
    public async Task ALampRacesAnIntegrityPulseAgainstCountsOfIt(CounterRace race)
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        var entry = IntegrityBlock();
        using var physics = DeclaredPhysics.Scoped([entry]);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(new PartId("integrity_block"), entry.Ports)]));
        WorkshopGenericInstance Counter(ulong id, float x) => WorkshopInput.Generic(RuntimeTestServices.Bundle, new("counter"), new(id),
            x, 1f, 0f, 0, 0, 0, 1, new([new(new("target_count"), 1)]));
        WorkshopConnection Wire(ulong from, ulong to) =>
            new(new(from), new PortId("ActivationOut"), new(to), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation);
        IWorkshopInstance[] parts = [
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new("integrity_block"), new(1), 0f, 1f, 0f, 0, 0, 0, 1,
                new([new(new("width"), 1), new(new("height"), .4f), new(new("thickness"), 1)])),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new("bowling"), new(2), 0f, 3f, 0f, 0, 0, 0, 1),
            Counter(3, 3f),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new("lamp"), new(4), 6f, 1f, 0f, 0, 0, 0, 1)];
        WorkshopConnection[] wires = race switch
        {
            CounterRace.CountedOnly => [Wire(1, 3), Wire(3, 4)],
            CounterRace.DirectAndCounted => [Wire(1, 3), Wire(3, 4), Wire(1, 4)],
            CounterRace.TwoCounters => [Wire(1, 3), Wire(3, 4), Wire(1, 5), Wire(5, 4)],
            _ => throw new ArgumentOutOfRangeException(nameof(race), race, "Undefined race."),
        };
        if (race == CounterRace.TwoCounters) parts = [.. parts, Counter(5, 3f + 1.5f)];
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(parts), Connections: new(wires));
        var compiled = CompiledSceneFixture.Compile(construction);
        var (network, scene) = (compiled.Activation, compiled.Physics);
        var observer = construction.Instances.Identities[new(1)].IntegrityObservers[new(1)];
        var node = construction.Instances.Identities[new(1)].Signals[new("signal")].Node;
        ActivationLatch Row(ActivationCheckpoint state, ulong owner) =>
            Enumerable.Range(0, state.Activations.Count).Select(i => state.Activations[i]).Single(latch => latch.Owner.Value == owner &&
                (owner != 1 || latch.Node == node));

        var clear = new ActivationCheckpoint(network.Clear(), network.ClearTimers(), network.ClearMemory());
        var read = ActivationTestTicks.Advance(network, scene, clear, [], new(2), [], integrity: [new(observer, new(2), 1, 3)]);
        network.ValidateRead(read, new(2), StepsPerTick, scene);

        var lamp = Row(read, 4);
        Assert.Equal((ActivationPhase.Latched, 8u, 3u), (lamp.Phase, lamp.EventOrdinal, lamp.CauseOrdinal));
        switch (race)
        {
            case CounterRace.CountedOnly:
                Assert.Equal((ActivationOccurrenceKind.ThresholdReached, Row(read, 3).Node), (lamp.Kind, lamp.Emitter));
                break;
            case CounterRace.DirectAndCounted:
                Assert.Equal((ActivationOccurrenceKind.Integrity, node), (lamp.Kind, lamp.Emitter));
                break;
            case CounterRace.TwoCounters:
                Assert.Equal(ActivationOccurrenceKind.ThresholdReached, lamp.Kind);
                Assert.Contains(lamp.Emitter, new[] { Row(read, 3).Node, Row(read, 5).Node });
                break;
        }
    }

    public enum PulseReadCase { Next, Gapped, Repeated, CurrentTick }

    // C6 / D4 (repeat pulses, network level). The integrity block's node drives a Counter of target 2. The network reads occurrence 1
    // (substep 3) at tick 2 and occurrence 2 (substep 11) at tick 4: the node pulses each at its read tick's boundary, keeps its first
    // pulse latched and counts two, the Counter reaches its target at tick 4's boundary (substep 16), and every checkpoint passes read
    // validation. At tick 4 a gapped number (3), a repeated number (1) or an occurrence inside tick 4 itself is refused. Failure
    // excluded: a second occurrence that never pulses (a once-only source), a pulse proof that faults the read after two pulses, and a
    // stale, gapped or same-tick read admitted.
    [Theory]
    [InlineData(PulseReadCase.Next, null)]
    [InlineData(PulseReadCase.Gapped, "Stale or gapped integrity occurrence.")]
    [InlineData(PulseReadCase.Repeated, "Stale or gapped integrity occurrence.")]
    [InlineData(PulseReadCase.CurrentTick, "Integrity occurrence is not the previous tick's.")]
    public async Task IntegrityPulsesCountEachOccurrenceAndRefuseStaleReads(PulseReadCase read, string? refusal)
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        var entry = IntegrityBlock();
        using var physics = DeclaredPhysics.Scoped([entry]);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(new PartId("integrity_block"), entry.Ports)]));
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new("integrity_block"), new(1), 0f, 1f, 0f, 0, 0, 0, 1,
                    new([new(new("width"), 1), new(new("height"), .4f), new(new("thickness"), 1)])),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new("bowling"), new(2), 0f, 3f, 0f, 0, 0, 0, 1),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new("counter"), new(3), 3f, 1f, 0f, 0, 0, 0, 1,
                    new([new(new("target_count"), 2)]))),
            Connections: new(new WorkshopConnection(new(1), new PortId("ActivationOut"), new(3), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation)));
        var compiled = CompiledSceneFixture.Compile(construction);
        var (network, scene) = (compiled.Activation, compiled.Physics);
        var observer = construction.Instances.Identities[new(1)].IntegrityObservers[new(1)];
        var node = construction.Instances.Identities[new(1)].Signals[new("signal")].Node;
        var ball = new GpuBodyId(2);
        ActivationLatch Row(ActivationCheckpoint state, ulong owner) =>
            Enumerable.Range(0, state.Activations.Count).Select(i => state.Activations[i]).Single(latch => latch.Owner.Value == owner &&
                (owner != 1 || latch.Node == node));

        var clear = new ActivationCheckpoint(network.Clear(), network.ClearTimers(), network.ClearMemory());
        var second = ActivationTestTicks.Advance(network, scene, clear, [], new(2), [], integrity: [new(observer, ball, 1, 3)]);
        network.ValidateRead(second, new(2), StepsPerTick, scene);
        var third = ActivationTestTicks.Advance(network, scene, second, [], new(3), []);
        network.ValidateRead(third, new(3), StepsPerTick, scene);
        IntegrityOccurrenceRead fourthRead = read switch
        {
            PulseReadCase.Next => new(observer, ball, 2, 11),
            PulseReadCase.Gapped => new(observer, ball, 3, 11),
            PulseReadCase.Repeated => new(observer, ball, 1, 11),
            PulseReadCase.CurrentTick => new(observer, ball, 2, 14),
            _ => throw new ArgumentOutOfRangeException(nameof(read), read, "Undefined read case."),
        };
        if (refusal is { } reason)
        {
            Assert.Equal(reason, Assert.Throws<ArgumentException>(() =>
                ActivationTestTicks.Advance(network, scene, third, [], new(4), [], integrity: [fourthRead])).Message);
            return;
        }
        var fourth = ActivationTestTicks.Advance(network, scene, third, [], new(4), [], integrity: [fourthRead]);
        network.ValidateRead(fourth, new(4), StepsPerTick, scene);

        var source = Row(fourth, 1);
        Assert.Equal((ActivationPhase.Latched, ActivationOccurrenceKind.Integrity, 8u, 3u),
            (source.Phase, source.Kind, source.EventOrdinal, source.CauseOrdinal));
        Assert.Equal(2u, network.Memory(fourth.Memory, node).Count);
        Assert.Equal(ActivationPhase.Clear, Row(third, 3).Phase);
        var counter = Row(fourth, 3);
        Assert.Equal((ActivationPhase.Latched, 16u), (counter.Phase, counter.EventOrdinal));
    }

    public enum PulseDateCase { AsRead, BeforeTheFirst }

    // C6 / D4 (blind review F3). The integrity block's node drives a Lamp directly; the network reads occurrences 1, 2 and 3 at ticks
    // 2, 4 and 6, so the source has three pulses (substeps 8, 16 and 24) and the Lamp latched the first, at substep 8. The checkpoint as
    // read passes read validation; the same checkpoint with the Lamp's pulse dated substep 4, before the source's first pulse, is
    // refused. With three pulses the source's count alone would admit a pulse between its first and latest, so the date is what
    // refuses it. The refusal is observable through the read proof, whose source-latch check also orders an input after the first, so
    // this case pins the refusal and does not isolate IntegrityCanHaveEmitted's own date check. Failure excluded: a downstream latch
    // citing an integrity pulse earlier than any the source emitted admitted as lawful.
    [Theory]
    [InlineData(PulseDateCase.AsRead, false)]
    [InlineData(PulseDateCase.BeforeTheFirst, true)]
    public async Task APulseDatedBeforeTheSourcesFirstIsRefused(PulseDateCase date, bool refused)
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default());
        var entry = IntegrityBlock();
        using var physics = DeclaredPhysics.Scoped([entry]);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(new PartId("integrity_block"), entry.Ports)]));
        var construction = new WorkshopConstruction(new(2), WorkshopCadenceSettings.Default(), new(
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new("integrity_block"), new(1), 0f, 1f, 0f, 0, 0, 0, 1,
                    new([new(new("width"), 1), new(new("height"), .4f), new(new("thickness"), 1)])),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new("bowling"), new(2), 0f, 3f, 0f, 0, 0, 0, 1),
                WorkshopInput.Generic(RuntimeTestServices.Bundle, new("lamp"), new(4), 6f, 1f, 0f, 0, 0, 0, 1)),
            Connections: new(new WorkshopConnection(new(1), new PortId("ActivationOut"), new(4), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation)));
        var compiled = CompiledSceneFixture.Compile(construction);
        var (network, scene) = (compiled.Activation, compiled.Physics);
        var observer = construction.Instances.Identities[new(1)].IntegrityObservers[new(1)];
        var node = construction.Instances.Identities[new(1)].Signals[new("signal")].Node;
        var ball = new GpuBodyId(2);
        var state = new ActivationCheckpoint(network.Clear(), network.ClearTimers(), network.ClearMemory());
        for (var tick = 2u; tick <= 6u; tick++)
        {
            IntegrityOccurrenceRead[] reads = tick % 2 == 0 ? [new(observer, ball, tick / 2, 4 * (tick - 1) - 1)] : [];
            state = ActivationTestTicks.Advance(network, scene, state, [], new(tick), [], integrity: reads);
            network.ValidateRead(state, new(tick), StepsPerTick, scene);
        }
        Assert.Equal(3u, network.Memory(state.Memory, node).Count);
        var latches = Enumerable.Range(0, state.Activations.Count).Select(i => state.Activations[i]).ToArray();
        var lamp = Array.FindIndex(latches, latch => latch.Owner.Value == 4);
        Assert.Equal((ActivationPhase.Latched, ActivationOccurrenceKind.Integrity, 8u), (latches[lamp].Phase, latches[lamp].Kind, latches[lamp].EventOrdinal));
        if (date == PulseDateCase.BeforeTheFirst) latches[lamp] = latches[lamp] with { EventOrdinal = 4 };
        var checkpoint = state with { Activations = new(latches) };
        if (refused) Assert.Throws<ArgumentException>(() => network.ValidateRead(checkpoint, new(6), StepsPerTick, scene));
        else network.ValidateRead(checkpoint, new(6), StepsPerTick, scene);
    }

    // C6 (node admission). An Integrity node is admitted naming its element's own observer and refused naming an observer the element
    // does not declare. Failure excluded: a node bound to no observer (a lamp that can never light) admitted silently.
    [Theory]
    [InlineData(1u, false)]
    [InlineData(2u, true)]
    public void AnIntegrityNodeMustNameItsOwnObserver(uint observation, bool refused)
    {
        var entry = IntegrityBlock();
        entry = entry with { Signal = entry.Signal! with { Nodes = [new SignalIntegrityDescriptor(new("signal"), new(observation))] } };
        var errors = BundleValidator.Validate([new("integrity_block", entry)]);
        Assert.Equal(refused, errors.Any(error => error.Code == BundleErrorCode.OutOfRange &&
            error.Detail == "integrity_block.Signal.Integrity"));
        if (!refused) Assert.Empty(errors);
    }

    // C6 control: above the whole impulse (1.1 J) no step's share can exceed the threshold. Failure excluded: a threshold ignored.
    [Fact]
    public void AStorelessObserverAboveTheWholeImpulsePublishesNothing()
    {
        const float arrival = 3f;
        var (world, ball) = Drop(arrival, 1.1f * arrival, .1f, IntegrityRepeat.EveryStrike, Dead, Dead);
        var (occurrences, strikes, _, final) = ObserveIntegrity(world, ball, TicksPerSecond);
        FirstStrike(strikes);
        Assert.Empty(occurrences);
        Assert.Equal(IntegrityPhase.Intact, PhysicsGpuAbi.ReadIntegrity(final.World)[0].Phase);
    }

    public enum ConcentrationCase { BluntStriker, SharpStriker, SharpObserver }

    // C7 (story case 3: stress concentration). Two strikers identical but for their collider's concentration, 1 or 3. The largest
    // one-step share s of J lies in [J/2, J] (E3), so a blunt striker measures s ≤ J and a sharp one 3s in [1.5 J, 3 J]. At 1.25 J only
    // the sharp striker publishes; at 3.3 J neither does. A concentration on the observer's own collider scales nothing. Failure
    // excluded: concentration ignored (no publication at 1.25 J), taken from the observer's collider (SharpObserver publishes), or
    // applied twice (publication at 3.3 J).
    [Theory]
    [InlineData(ConcentrationCase.BluntStriker, 1.25f, false)]
    [InlineData(ConcentrationCase.SharpStriker, 1.25f, true)]
    [InlineData(ConcentrationCase.SharpObserver, 1.25f, false)]
    [InlineData(ConcentrationCase.BluntStriker, 3.3f, false)]
    [InlineData(ConcentrationCase.SharpStriker, 3.3f, false)]
    public void StressConcentrationScalesOnlyTheOtherCollidersMeasure(ConcentrationCase concentration, float fraction, bool publishes)
    {
        const float arrival = 3f;
        var (world, ball) = Drop(arrival, fraction * arrival, .1f, IntegrityRepeat.EveryStrike, Dead, Dead,
            strikerConcentration: concentration == ConcentrationCase.SharpStriker ? 3f : 1f,
            observerConcentration: concentration == ConcentrationCase.SharpObserver ? 3f : 1f);
        var (occurrences, strikes, _, _) = ObserveIntegrity(world, ball, TicksPerSecond);
        FirstStrike(strikes);
        Assert.Equal(publishes, occurrences.Count > 0);
    }

    // C7b (D7). A 1 kg striker of two spheres either side of its centre of mass lands level on the observer, so both touch in the same
    // step, with the sharp sphere (concentration 3) declared first or second. The measure is the body-pair total times 3 whichever
    // sphere the solver gave the larger share, so both orders publish one occurrence in the same step at 1.25 J (3 × J/2 = 1.5 J at
    // least). Failure excluded: a per-collider measure that follows the solver's split, so publication or its time depends on
    // declaration order.
    [Fact]
    public void ATwoColliderStrikerPublishesTheSameInEitherDeclarationOrder()
    {
        const float arrival = 3f;
        uint Publish(bool sharpFirst)
        {
            var scene = new LawScene(false);
            var block = scene.StaticBox(Vector3.Zero, new(.5f, BlockHalfHeight, .5f), material: Dead);
            var striker = scene.Sphere(new(0f, BlockHalfHeight + BallRadius + .001f, 0f), BallRadius, 1f, Dead, new(0f, -arrival, 0f),
                default, 0f, LawScene.Gravity, colliderOffset: new(-.1f, 0f, 0f));
            var second = scene.ChildCollider(striker, ColliderShapeKind.Sphere, new(.1f, 0f, 0f), BallRadius);
            scene.Concentrate(sharpFirst ? scene.ColliderOf(striker) : second, 3f);
            scene.IntegrityObserver(block, 1.25f * arrival, .1f, IntegrityRepeat.EveryStrike);
            var (occurrences, _, _, _) = ObserveIntegrity(scene.Admit(), striker, TicksPerSecond / 2);
            return Assert.Single(occurrences).Ordinal;
        }
        Assert.Equal(Publish(sharpFirst: true), Publish(sharpFirst: false));
    }

    public enum TipHeight { ThreeMillimetresUp, Flush }

    // C7c (D7, blind review F1). The C7b striker (1 kg, two blunt spheres either side of its centre of mass, arriving level at 3 m/s
    // with no rebound) also carries a sharp tip, a 0.05 m sphere of concentration 3 at its centre, whose bottom sits 3 mm above the
    // blunt spheres' (or flush with them). Every collider enters the strike's substep 1 mm from the block, so the blow lands in a
    // speculative substep. The observer's threshold is 1.25 J (J = 3 N·s). Predicted:
    // - ThreeMillimetresUp: the blunt spheres stop the body level, so the tip never closes its gap. Asserted from the row hook as the
    //   setup precondition: the tip has a normal row in the strike's substep (the blunt spheres' rows approaching faster than 1 m/s),
    //   and from that substep on its gap never falls below 2 mm. Not touching and carrying no impulse, it lends no concentration: the
    //   measure is at most J = 3 N·s, unscaled, so nothing publishes;
    // - Flush: the tip closes its gap with the blunt spheres by the strike substep's end, so it touches whatever share the solver's
    //   order gave it, and the body total (at least J/2 in its largest substep, E3) scales by 3, at least 4.5 N·s against the 3.75 N·s
    //   threshold: one occurrence.
    // Failure excluded: an approaching, untouched sharp collider scaling the blow (at least 4.5 N·s, a publication in the first row),
    // and a touching sharp collider ignored because the solver gave it no share (at most 3 N·s, none in the second; C7b excludes the
    // same defect as declaration-order dependence).
    [Theory]
    [InlineData(TipHeight.ThreeMillimetresUp, 0u)]
    [InlineData(TipHeight.Flush, 1u)]
    public void ASharpTipThatOnlyApproachesLendsNoConcentration(TipHeight height, uint occurrences)
    {
        const float arrival = 3f, tipRadius = .05f, lift = .003f;
        var scene = new LawScene(false);
        var block = scene.StaticBox(Vector3.Zero, new(.5f, BlockHalfHeight, .5f), material: Dead);
        var striker = scene.Sphere(new(0f, BlockHalfHeight + BallRadius + .001f, 0f), BallRadius, 1f, Dead, new(0f, -arrival, 0f),
            default, 0f, LawScene.Gravity, colliderOffset: new(-.1f, 0f, 0f));
        scene.ChildCollider(striker, ColliderShapeKind.Sphere, new(.1f, 0f, 0f), BallRadius);
        var tip = scene.ChildCollider(striker, ColliderShapeKind.Sphere,
            new(0f, tipRadius - BallRadius + (height == TipHeight.ThreeMillimetresUp ? lift : 0f), 0f), tipRadius);
        scene.Concentrate(tip, 3f);
        scene.IntegrityObserver(block, 1.25f * arrival, .1f, IntegrityRepeat.EveryStrike);
        var world = scene.Admit();
        var layout = world.Scene.Layout;
        var blockSlot = (uint)layout.GetColliderSlot(scene.ColliderOf(block));
        var tipPair = CuriousContraptions.Simulation.Rows.CanonicalRowOrder.Pair((uint)layout.GetColliderSlot(tip), blockSlot);
        var bluntPair = CuriousContraptions.Simulation.Rows.CanonicalRowOrder.Pair(
            (uint)layout.GetColliderSlot(scene.ColliderOf(striker)), blockSlot);
        var (struck, tipAtStrike, closestTipAfterStrike) = (false, false, float.MaxValue);
        var final = world.Step(TicksPerSecond / 2, prepare: engine => engine.RowAssembled = (_, table, _) =>
        {
            var striking = false; var tipRow = false; var tipGap = float.MaxValue;
            for (var r = 0; r < table.Count; r++)
            {
                if (table.Key[r].Family != CuriousContraptions.Simulation.Rows.RowFamily.ContactNormal) continue;
                if (table.Key[r].Pair == bluntPair && table.Approach[r] > 1f) striking = true;
                if (table.Key[r].Pair == tipPair) (tipRow, tipGap) = (true, MathF.Min(tipGap, table.Error[r]));
            }
            tipAtStrike |= striking && tipRow;
            struck |= striking;
            if (struck) closestTipAfterStrike = MathF.Min(closestTipAfterStrike, tipGap);
        });
        if (height == TipHeight.ThreeMillimetresUp)
            Assert.True(tipAtStrike && closestTipAfterStrike >= .002f,
                $"Setup precondition: the tip is a point of the strike and stays open (closest {closestTipAfterStrike} m).");
        Assert.Equal(occurrences, PhysicsGpuAbi.ReadIntegrity(final.World)[0].OccurrenceCount);
    }

    public enum OwnerFormCase { SetStruckOnMember, SetStruckOffSet, BodyStruckAnywhere }

    // C8 (owner forms). A floating 1000 kg dynamic owner of three box colliders, one at its centre and one either side; a 1 kg ball
    // strikes the +x or -x collider at 3 m/s with no rebound. Against so heavy an owner J is within 1 % of 3 N·s, so the largest
    // one-step share is at least 1.5 N·s, above the 1 N·s threshold. An observer on the set {centre, +x} publishes for the +x collider
    // and not for -x; one on the whole body publishes for either. The side colliders are declared +x first and then -x first; both
    // orders publish the same occurrences at the same ordinal. Failure excluded: a set observer that sees its body's other colliders,
    // a body observer that misses one, or a set resolved by declaration slot instead of by collider (the reversed order would then
    // observe the -x collider).
    [Theory]
    [InlineData(OwnerFormCase.SetStruckOnMember, true)]
    [InlineData(OwnerFormCase.SetStruckOffSet, false)]
    [InlineData(OwnerFormCase.BodyStruckAnywhere, true)]
    public void ObserverOwnerFormsSelectTheirStrikes(OwnerFormCase form, bool publishes)
    {
        List<uint> Publish(bool reversed)
        {
            var scene = new LawScene(false);
            var owner = scene.Box(Vector3.Zero, new(.1f, .1f, .1f), 1000f, Dead, gravity: 0f);
            GpuColliderId Side(float x) => scene.ChildCollider(owner, ColliderShapeKind.Box, new(x, 0f, 0f), 0f, new(.1f, .1f, .1f));
            var member = reversed ? default : Side(.25f);
            _ = Side(-.25f);
            if (reversed) member = Side(.25f);
            var struck = form == OwnerFormCase.SetStruckOnMember ? .25f : -.25f;
            var ball = scene.Sphere(new(struck, .1f + BallRadius + .001f, 0f), BallRadius, 1f, Dead, new(0f, -3f, 0f), default, 0f, 0f);
            if (form == OwnerFormCase.BodyStruckAnywhere) scene.IntegrityObserver(owner, 1f, .1f, IntegrityRepeat.EveryStrike);
            else scene.IntegrityObserver(owner, 1f, .1f, IntegrityRepeat.EveryStrike, scene.ColliderOf(owner), member);
            var (occurrences, strikes, _, _) = ObserveIntegrity(scene.Admit(), ball, TicksPerSecond / 2);
            FirstStrike(strikes);
            return [.. occurrences.Select(o => o.Ordinal)];
        }
        var forward = Publish(reversed: false);
        Assert.Equal(publishes, forward.Count > 0);
        Assert.Equal(forward, Publish(reversed: true));
    }

    // C8 (c) (bound thresholds). A wall element declares two whole-body observers whose thresholds are bound to its parameters "first"
    // and "second"; a 4 kg bowling ball falls 1 m onto it (J over 15 N·s). With one parameter at 0.01 N·s and the other at 1000 N·s, only
    // the observer bound to the small value publishes, and swapping the values swaps the observers. The observers are declared in
    // order and reversed; identities follow the local identities, so observer 1 is always the lower compiled identity and always reads
    // "first". Failure excluded: a threshold read from the parameter default or from the other observer's binding, or a binding that
    // follows declaration order.
    [Theory]
    [InlineData(.01f, 1000f, false)]
    [InlineData(1000f, .01f, false)]
    [InlineData(.01f, 1000f, true)]
    [InlineData(1000f, .01f, true)]
    public void BoundThresholdsSelectEachObserversStrikes(float first, float second, bool reversed)
    {
        var template = TestBundle.Entry(new("wall"));
        ContactIntegrityDescriptor[] observers = [
            new(new(1), new(0), ContactOwnerForm.Body, [], null, MechanicalValue.FromParameter("first"), MechanicalValue.Fixed(.1f),
                IntegrityRepeat.EveryStrike),
            new(new(2), new(0), ContactOwnerForm.Body, [], null, MechanicalValue.FromParameter("second"), MechanicalValue.Fixed(.1f),
                IntegrityRepeat.EveryStrike)];
        var entry = template with
        {
            Metadata = template.Metadata with
            {
                Id = "observed_wall",
                Parameters = [.. template.Metadata.Parameters,
                    new("first", ParameterUnit.NewtonSecond, ParameterKind.Real, 0f, 1000f, 1f, []),
                    new("second", ParameterUnit.NewtonSecond, ParameterKind.Real, 0f, 1000f, 1f, [])]
            },
            Events = [new(SimulationEventKind.IntegrityBroken, Integrity: new(1)), new(SimulationEventKind.IntegrityBroken, Integrity: new(2))],
            Mechanical = template.Mechanical! with { IntegrityObservers = reversed ? [.. observers.Reverse()] : observers }
        };
        Assert.Empty(BundleValidator.Validate([new("unfamiliar", entry)]));
        using var scope = DeclaredPhysics.Scoped(BundleSchema.Read(BundleSchema.WriteEntries([entry])).Elements);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(new PartId(entry.Metadata.Id), entry.Ports)]));
        var wall = WorkshopInput.Generic(RuntimeTestServices.Bundle, new(entry.Metadata.Id), new(1), 0, 0, 0, 0, 0, 0, 1,
            new([new(new("width"), 3), new(new("height"), .4f), new(new("thickness"), 2), new(new("first"), first),
                new(new("second"), second)]));
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("bowling"), new(2), 0, 1.5f, 0, 0, 0, 0, 1);
        var compiled = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
            TennisBallTests.Scene(wall, ball), new(1, 2));
        var thresholds = compiled.IntegrityObservers.ToArray().ToDictionary(o => o.Id, o => o.Threshold);
        Assert.Equal(new[] { first, second }, thresholds.OrderBy(pair => pair.Key.Value).Select(pair => pair.Value));

        var admitted = PhysicsGpuAbi.Admission(compiled, new(1),
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        var state = new LawWorld(compiled, admitted, SimulationCadence.Hz120).Step(TicksPerSecond);
        Assert.All(PhysicsGpuAbi.ReadIntegrity(state.World).ToArray(),
            read => Assert.Equal(thresholds[read.Id] < 1f, read.OccurrenceCount > 0));
    }

    public enum RepeatRecordCase { AsCompiled, SecondOccurrence, UndefinedRepeat }

    // C12 (repeat boundary). A wall element declares one integrity observer of each repeat; the repeat survives the bundle's JSON, the
    // compiler, the compiled scene's wire round trip and the ABI record unchanged. The world reader then refuses a record whose repeat
    // is undefined, and a Once record that has published a second occurrence, while an EveryStrike record with two occurrences reads.
    // Failure excluded: a repeat dropped or defaulted at any boundary (a Balloon that bursts again, or a repeating observer that falls
    // silent after its first hit), or a forged record that breaks the once-a-Run rule read as lawful.
    [Theory]
    [InlineData(IntegrityRepeat.Once, RepeatRecordCase.AsCompiled, false)]
    [InlineData(IntegrityRepeat.EveryStrike, RepeatRecordCase.AsCompiled, false)]
    [InlineData(IntegrityRepeat.Once, RepeatRecordCase.SecondOccurrence, true)]
    [InlineData(IntegrityRepeat.EveryStrike, RepeatRecordCase.SecondOccurrence, false)]
    [InlineData(IntegrityRepeat.EveryStrike, RepeatRecordCase.UndefinedRepeat, true)]
    public void ARepeatSurvivesEveryBoundaryAndTheReaderHoldsItsRule(IntegrityRepeat repeat, RepeatRecordCase record, bool refused)
    {
        var template = TestBundle.Entry(new("wall"));
        var entry = template with
        {
            Metadata = template.Metadata with { Id = "observed_wall" },
            Events = [new(SimulationEventKind.IntegrityBroken, Integrity: new(1))],
            Mechanical = template.Mechanical! with
            {
                IntegrityObservers = [new(new(1), new(0), ContactOwnerForm.Body, [], null, MechanicalValue.Fixed(1f),
                    MechanicalValue.Fixed(.1f), repeat)]
            }
        };
        Assert.Empty(BundleValidator.Validate([new("observed_wall", entry)]));
        using var scope = DeclaredPhysics.Scoped(BundleSchema.Read(BundleSchema.WriteEntries([entry])).Elements);
        using var ports = DeclaredPorts.Scoped(TestBundle.Ports.Extend([(new PartId(entry.Metadata.Id), entry.Ports)]));
        var wall = WorkshopInput.Generic(RuntimeTestServices.Bundle, new(entry.Metadata.Id), new(1), 0, 0, 0, 0, 0, 0, 1,
            new([new(new("width"), 3), new(new("height"), .4f), new(new("thickness"), 2)]));
        var scene = WorkshopSceneCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, TennisBallTests.Scene(wall),
            new(101, 206), new(7));
        Assert.Equal(repeat, Assert.Single(scene.Physics.IntegrityObservers.ToArray()).Repeat);
        var builder = new Google.FlatBuffers.FlatBufferBuilder(1024);
        builder.Finish(WorkshopWireFlatBuffers.EncodeCompiledScene(builder, scene).Value);
        var decoded = WorkshopWireFlatBuffers.DecodeCompiledScene(CuriousContraptions.Wire.CompiledSceneRecord.GetRootAsCompiledSceneRecord(
            new Google.FlatBuffers.ByteBuffer(builder.SizedByteArray())));
        Assert.Equal(repeat, Assert.Single(decoded.Physics.IntegrityObservers.ToArray()).Repeat);

        var world = PhysicsGpuAbi.Admission(decoded.Physics, new(1),
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        var row = world.AsSpan(PhysicsGpuAbi.Layout(world).IntegrityObserverOffset(0), PhysicsGpuAbi.IntegrityObserverBytes);
        Assert.Equal((uint)repeat, System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(row[PhysicsGpuAbi.IntegrityRepeatOffset..]));
        if (record != RepeatRecordCase.AsCompiled)
        {
            // A lawful Broken record (phase Broken, first ordinal 5, phase 0), then the case's forgery.
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(row[PhysicsGpuAbi.IntegrityPhaseOffset..], (uint)IntegrityPhase.Broken);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(row[PhysicsGpuAbi.IntegrityOrdinalOffset..], 5);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(row[PhysicsGpuAbi.IntegrityCountOffset..],
                record == RepeatRecordCase.SecondOccurrence ? 2u : 1u);
            if (record == RepeatRecordCase.UndefinedRepeat)
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(row[PhysicsGpuAbi.IntegrityRepeatOffset..], 0);
        }
        if (refused) Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadIntegrity(world));
        else Assert.Equal(record == RepeatRecordCase.SecondOccurrence ? 2u : 0u, Assert.Single(PhysicsGpuAbi.ReadIntegrity(world)).OccurrenceCount);
    }

    /// <summary>The ticks of the strikes the re-arm rule publishes: a strike faster than <paramref name="minimumApproach"/> publishes when
    /// it is the first, or when the touch of the strike before it ended first (D6). Counting each strike as one tick of touching, a gap
    /// of at least <see cref="TouchEndSteps"/> plus two ticks (the touch's own length and the tick-boundary rounding) has surely ended
    /// the touch, and a span under <see cref="TouchEndSteps"/> surely has not; a strike between the two, or whose approach window
    /// straddles the minimum, makes the scene unfit (a setup precondition).</summary>
    private static (List<int> Published, int HeldByTouch) ReArmedStrikes(IEnumerable<Strike> strikes, float minimumApproach)
    {
        var published = new List<int>(); Strike? last = null; var held = 0;
        foreach (var strike in strikes)
        {
            if (strike.SlowestApproach <= minimumApproach && strike.FastestApproach > minimumApproach)
                throw new InvalidOperationException($"Setup precondition: the strike at tick {strike.Tick} sits at the minimum approach.");
            var armed = true;
            if (last is { } previous)
            {
                if (strike.LastOrdinal - previous.FirstOrdinal < TouchEndSteps) armed = false;
                else if (strike.FirstOrdinal - previous.LastOrdinal < TouchEndSteps + 2 * StepsPerTick)
                    throw new InvalidOperationException($"Setup precondition: the strike at tick {strike.Tick} sits at the touch end.");
            }
            if (strike.SlowestApproach > minimumApproach)
            {
                if (armed) published.Add(strike.Tick); else held++;
            }
            last = strike;
        }
        return (published, held);
    }

    // C9 (re-arm). A 1 kg ball of restitution 0.5 on a block of restitution 1 (pair restitution 0.5) arrives at 3 m/s and strikes again
    // at about 1.5, 0.75, 0.375 and 0.19 m/s, with airtimes of about 0.31, 0.15, 0.08 and 0.04 s; the oracle reads the strikes from the
    // motion. An EveryStrike observer publishes every qualifying strike when the touch before it has ended, and phase is Broken from
    // occurrence 1, whose time the observer keeps; the ball then rests on the block for over 2 s. A Once observer on the same scene
    // publishes only the first.
    //   Spec scene: minimum approach 1 m/s and threshold 0.2 J1 (J1 = m (1 + e) v = 4.5 N·s, so 0.9 N·s); the second strike's impulse,
    //   2.25 N·s, has a largest step share of at least 1.125 N·s (E3). Occurrences 1 and 2, none for the 0.75 m/s strike.
    //   Held strike: this case isolates the touch-end rule, so the minimum approach sits at the oracle's strike-detection floor
    //   (0.05 m/s): every recorded strike qualifies on approach and the oracle's straddle guard cannot apply by construction. The
    //   threshold, 0.05 N·s, sits above resting contact (m g dt = 0.02 N·s a step, at no approach). The first three strikes publish;
    //   the fourth and later come under 0.1 s after the strike before them, inside the touch end, so they do not.
    //   Once control: the spec scene with a Once observer publishes occurrence 1 at the first strike and nothing for the second.
    // Failure excluded: an EveryStrike observer publishing once a Run, a Once observer publishing again, a re-arm on any separation
    // (an occurrence for the held strike), a re-arm on solver hops while resting (later occurrences), or a first occurrence overwritten
    // by a later one.
    [Theory]
    [InlineData(IntegrityRepeat.EveryStrike, 1f, .2f * 1f * (1f + .5f) * 3f, false)]
    [InlineData(IntegrityRepeat.EveryStrike, .05f, .05f, true)]
    [InlineData(IntegrityRepeat.Once, 1f, .2f * 1f * (1f + .5f) * 3f, false)]
    public void ASeparateStrikePublishesAgainAndRestingContactNever(IntegrityRepeat repeat, float minimumApproach, float threshold, bool holdsAStrike)
    {
        var (world, ball) = Drop(3f, threshold, minimumApproach, repeat, HalfBounce, FullBounce);
        var (occurrences, strikes, _, final) = ObserveIntegrity(world, ball, 3 * TicksPerSecond);
        var (reArmed, held) = ReArmedStrikes(strikes, minimumApproach);
        if (reArmed.Count < 2 || held > 0 != holdsAStrike)
            throw new InvalidOperationException("Setup precondition: the scene must re-arm" + (holdsAStrike ? " and hold a strike" : "") +
                "; strikes " + string.Join(", ", strikes));
        var expected = repeat == IntegrityRepeat.Once ? reArmed.Take(1).ToList() : reArmed;

        Assert.Equal(expected, occurrences.Select(o => o.Tick).ToList());
        Assert.Equal(Enumerable.Range(1, expected.Count).Select(n => (uint)n), occurrences.Select(o => o.Number));
        Assert.All(occurrences, o => Assert.Equal(ball, o.Other));
        var read = PhysicsGpuAbi.ReadIntegrity(final.World)[0];
        Assert.Equal((IntegrityPhase.Broken, occurrences[0].Ordinal, (uint)expected.Count),
            (read.Phase, read.Ordinal, read.OccurrenceCount));
    }

    public enum ContactRowAdmissionCase
    {
        StorelessWorkAtTargetSpeedZero,
        StorelessWorkAboveTargetSpeedZero,
        PaidWorkAboveTargetSpeedZero,
        TriggerOnADynamicOwner,
        WorkOnADynamicOwner,
        LoadRowOnADynamicFrame,
        IntegrityRepeatOnce,
        IntegrityRepeatUndefined,
    }

    private static ContactWorkDeclaration Work(EnergyStoreId? store, float targetSpeed) => new(new(1), new(2),
        new(BodyTargetKind.AllDynamic, default), new(targetSpeed), store, new(.05f), ContactWorkDeclaration.MinimumCooldownPhysicalSteps);

    /// <summary>A world whose only contact row is declared on a dynamic 1 kg box resting on a static floor, admitted through the
    /// world reader and the scene declaration.</summary>
    private static void AdmitOnADynamicOwner(ContactRowAdmissionCase admission)
    {
        var scene = new LawScene(false);
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        scene.StaticBox(new(0f, -.5f, 0f), new(2f, .5f, 2f), material: material);
        var half = new Vector3(.2f);
        var owner = scene.Box(new(0f, half.Y, 0f), half, 1f, material);
        var everyDynamic = new BodyTargetSet(BodyTargetKind.AllDynamic, default);
        _ = admission switch
        {
            ContactRowAdmissionCase.TriggerOnADynamicOwner => (object)scene.Trigger(owner, everyDynamic, 1f),
            ContactRowAdmissionCase.WorkOnADynamicOwner => scene.ContactWork(owner, everyDynamic, 1f, 10f, .5f,
                ContactWorkDeclaration.MinimumCooldownPhysicalSteps),
            _ => scene.ContactLoad(owner, half, 1f),
        };
        scene.Admit();
    }

    // C12 (admission). Each case is admitted or refused with its typed reason; the boundary value of each rule sits beside its refusal.
    // A trigger, a store-paid work and a load row on a dynamic owner are admitted by the world reader and the scene declaration (the
    // bundle boundary: ContactRowIndexTests.AContactRowOnADynamicBodyIsAdmittedAtTheBundle). Failure excluded: a store-less work that
    // could release speed it never pays for (the smallest positive target admitted), a store-less hit refused at TargetSpeed 0, and a
    // static-owner refusal left at either reader, or an integrity observer of undefined repeat admitted (whether it publishes again
    // would be unknown).
    [Theory]
    [InlineData(ContactRowAdmissionCase.StorelessWorkAtTargetSpeedZero, null)]
    [InlineData(ContactRowAdmissionCase.StorelessWorkAboveTargetSpeedZero, AdmissionRefusal.StorelessWorkWithTargetSpeed)]
    [InlineData(ContactRowAdmissionCase.PaidWorkAboveTargetSpeedZero, null)]
    [InlineData(ContactRowAdmissionCase.TriggerOnADynamicOwner, null)]
    [InlineData(ContactRowAdmissionCase.WorkOnADynamicOwner, null)]
    [InlineData(ContactRowAdmissionCase.LoadRowOnADynamicFrame, null)]
    [InlineData(ContactRowAdmissionCase.IntegrityRepeatOnce, null)]
    [InlineData(ContactRowAdmissionCase.IntegrityRepeatUndefined, AdmissionRefusal.UndefinedIntegrityRepeat)]
    public void ContactRowAdmissionAcceptsAnyOwnerAndRefusesInvalidValues(ContactRowAdmissionCase admission, AdmissionRefusal? refusal)
    {
        Action admit = admission switch
        {
            ContactRowAdmissionCase.StorelessWorkAtTargetSpeedZero => () => Work(null, 0f).Validate(),
            ContactRowAdmissionCase.StorelessWorkAboveTargetSpeedZero => () => Work(null, float.Epsilon).Validate(),
            ContactRowAdmissionCase.PaidWorkAboveTargetSpeedZero => () => Work(new(3), float.Epsilon).Validate(),
            ContactRowAdmissionCase.TriggerOnADynamicOwner or ContactRowAdmissionCase.WorkOnADynamicOwner
                or ContactRowAdmissionCase.LoadRowOnADynamicFrame => () => AdmitOnADynamicOwner(admission),
            ContactRowAdmissionCase.IntegrityRepeatOnce => () =>
                new ContactIntegrityDeclaration(new(1), new(2), [new(3)], null, 1f, .1f, IntegrityRepeat.Once).Validate(),
            ContactRowAdmissionCase.IntegrityRepeatUndefined => () =>
                new ContactIntegrityDeclaration(new(1), new(2), [new(3)], null, 1f, .1f, (IntegrityRepeat)3).Validate(),
            _ => throw new ArgumentOutOfRangeException(nameof(admission)),
        };
        if (refusal is { } reason) Assert.Equal(reason, Assert.Throws<AdmissionRefusedException>(admit).Reason);
        else admit();
    }

    public enum ObserverBundleCase
    {
        StorelessBodyObserver,
        StorelessSetObserver,
        EmptySet,
        ForeignCollider,
        RepeatedCollider,
        BodyFormListingColliders,
        UndefinedForm,
        StressConcentrationOne,
        StressConcentrationBelowOne,
        NonFiniteStressConcentration,
        UndefinedRepeat,
    }

    // C12 (bundle boundary). A wall element (one body, one collider) declares one integrity observer, or a collider stress
    // concentration; each case is admitted, refused with its typed reason, or refused as out of range or undefined, and the validator
    // returns its errors rather than throwing. Failure excluded: a store-less observer refused, a malformed owner form or repeat
    // admitted or crashing validation, or a concentration below 1 admitted (it would weaken the struck body instead of concentrating
    // stress).
    [Theory]
    [InlineData(ObserverBundleCase.StorelessBodyObserver, null, null)]
    [InlineData(ObserverBundleCase.StorelessSetObserver, null, null)]
    [InlineData(ObserverBundleCase.EmptySet, BundleErrorCode.AdmissionRefused, AdmissionRefusal.EmptyContactColliderSet)]
    [InlineData(ObserverBundleCase.ForeignCollider, BundleErrorCode.AdmissionRefused, AdmissionRefusal.ContactColliderOutsideOwner)]
    [InlineData(ObserverBundleCase.RepeatedCollider, BundleErrorCode.OutOfRange, null)]
    [InlineData(ObserverBundleCase.BodyFormListingColliders, BundleErrorCode.OutOfRange, null)]
    [InlineData(ObserverBundleCase.UndefinedForm, BundleErrorCode.UndefinedEnum, null)]
    [InlineData(ObserverBundleCase.StressConcentrationOne, null, null)]
    [InlineData(ObserverBundleCase.StressConcentrationBelowOne, BundleErrorCode.AdmissionRefused, AdmissionRefusal.StressConcentrationBelowOne)]
    [InlineData(ObserverBundleCase.NonFiniteStressConcentration, BundleErrorCode.AdmissionRefused, AdmissionRefusal.NonFiniteStressConcentration)]
    [InlineData(ObserverBundleCase.UndefinedRepeat, BundleErrorCode.UndefinedEnum, null)]
    public void ObserverBundleAdmissionReturnsTypedErrors(ObserverBundleCase admission, BundleErrorCode? code, AdmissionRefusal? refusal)
    {
        var repeat = admission == ObserverBundleCase.UndefinedRepeat ? (IntegrityRepeat)0 : IntegrityRepeat.Once;
        ContactIntegrityDescriptor Observer(ContactOwnerForm form, params int[] colliders) => new(new(1), new(0), form,
            [.. colliders.Select(c => new BodyColliderIndex(c))], null, MechanicalValue.Fixed(1f), MechanicalValue.Fixed(.1f), repeat);
        var observer = admission switch
        {
            ObserverBundleCase.StorelessSetObserver => Observer(ContactOwnerForm.Colliders, 0),
            ObserverBundleCase.EmptySet => Observer(ContactOwnerForm.Colliders),
            ObserverBundleCase.ForeignCollider => Observer(ContactOwnerForm.Colliders, 1),
            ObserverBundleCase.RepeatedCollider => Observer(ContactOwnerForm.Colliders, 0, 0),
            ObserverBundleCase.BodyFormListingColliders => Observer(ContactOwnerForm.Body, 0),
            ObserverBundleCase.UndefinedForm => Observer((ContactOwnerForm)3, 0),
            _ => Observer(ContactOwnerForm.Body),
        };
        var concentration = admission switch
        {
            ObserverBundleCase.StressConcentrationBelowOne => .99f,
            ObserverBundleCase.NonFiniteStressConcentration => float.NaN,
            _ => 1f,
        };
        var template = TestBundle.Entry(new("wall"));
        var entry = template with
        {
            Metadata = template.Metadata with { Id = "observed_wall" },
            Colliders = [template.Colliders[0] with { StressConcentration = concentration }],
            Events = [new(SimulationEventKind.IntegrityBroken, Integrity: new(1))],
            Mechanical = template.Mechanical! with { IntegrityObservers = [observer] }
        };
        var errors = BundleValidator.Validate([new("observed_wall", entry)]);
        if (code is not { } expected) Assert.Empty(errors);
        else Assert.Contains(errors, error => error.Code == expected && error.Refusal == refusal);
    }
}
