using System.Numerics;
using CuriousContraptions.Abstractions;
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

    public enum ContactRowAdmissionCase
    {
        StorelessWorkAtTargetSpeedZero,
        StorelessWorkAboveTargetSpeedZero,
        PaidWorkAboveTargetSpeedZero,
    }

    private static ContactWorkDeclaration Work(EnergyStoreId? store, float targetSpeed) => new(new(1), new(2),
        new(BodyTargetKind.AllDynamic, default), new(targetSpeed), store, new(.05f), ContactWorkDeclaration.MinimumCooldownPhysicalSteps);

    // C12 (admission). Each case is admitted or refused with its typed reason; the boundary value of each rule sits beside its refusal.
    // Failure excluded: a store-less work that could release speed it never pays for (the smallest positive target admitted), or a
    // store-less hit refused at TargetSpeed 0.
    [Theory]
    [InlineData(ContactRowAdmissionCase.StorelessWorkAtTargetSpeedZero, null)]
    [InlineData(ContactRowAdmissionCase.StorelessWorkAboveTargetSpeedZero, AdmissionRefusal.StorelessWorkWithTargetSpeed)]
    [InlineData(ContactRowAdmissionCase.PaidWorkAboveTargetSpeedZero, null)]
    public void ContactRowAdmissionAcceptsAnyOwnerAndRefusesInvalidValues(ContactRowAdmissionCase admission, AdmissionRefusal? refusal)
    {
        Action admit = admission switch
        {
            ContactRowAdmissionCase.StorelessWorkAtTargetSpeedZero => () => Work(null, 0f).Validate(),
            ContactRowAdmissionCase.StorelessWorkAboveTargetSpeedZero => () => Work(null, float.Epsilon).Validate(),
            ContactRowAdmissionCase.PaidWorkAboveTargetSpeedZero => () => Work(new(3), float.Epsilon).Validate(),
            _ => throw new ArgumentOutOfRangeException(nameof(admission)),
        };
        if (refusal is { } reason) Assert.Equal(reason, Assert.Throws<AdmissionRefusedException>(admit).Reason);
        else admit();
    }
}
