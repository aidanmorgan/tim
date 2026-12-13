using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The <c>ContactWork</c> release's Kick pass (Physics Core §5.6 item 5; Multi-Domain §1, contact work and drive ledger; story
/// ENGINE-ROW-KERNEL, the release cases) through the solver kernel and L8 charge test interfaces on built tables: the landing
/// substep of a sphere on a static release, as L4 writes it (a touching contact normal row and the release's kick row along it), solved
/// by S's passes with the store's kick split and charged by L8. Zero gravity within the substep: the landing speed is written into the
/// substep-start velocity, as gravity would leave it. The drops, rises and cooldowns over a Run are this class's Run cases.</summary>
public sealed class ContactWorkKickTests
{
    private const float Step = 1f / 480f;
    private const float Gravity = 9.81f;
    private const float Threshold = .5f;
    private const ulong Floor = 1;

    private sealed record Landing(RowTable Table, RowBodyTable Bodies, LedgerPayers Payers, SubstepPasses Passes, SolverDiagnostics Diagnostics,
        int Store, float StartBalance);

    /// <summary>Spheres of mass m landing at speed √(2·g·drop) on their own static releases (restitution e, target v_t) paid by one
    /// store of <paramref name="balance"/> J and capacity <paramref name="capacity"/> J; each release's contact gap is
    /// <paramref name="gap"/> (touching at −s_slop).</summary>
    private static Landing Land(float balance, float capacity, (float Mass, float Drop, float Restitution, float Target)[] spheres,
        float gap = -ContactRowAssembly.SpeculativeSlop)
    {
        var table = new RowTable(); var bodies = new RowBodyTable(); var payers = new LedgerPayers();
        var store = payers.AddStore(balance, capacity);
        for (var i = 0; i < spheres.Length; i++)
        {
            var (mass, drop, restitution, target) = spheres[i];
            var body = (uint)(i + 1);
            var approach = MathF.Sqrt(2f * Gravity * drop);
            bodies.Add(body, 1f / mass, Quaternion.Identity, new(2.5f / (mass * .01f)), new(0f, -approach, 0f), Vector3.Zero,
                new(0f, -approach, 0f), Vector3.Zero);
            var pair = Floor << 32 | (10 + body);
            var speculative = gap + ContactRowAssembly.SpeculativeSlop > 0f;
            var normal = table.Add(new(RowFamily.ContactNormal, RowSourceTable.ContactPairs, 0, pair, 0, 0),
                new(RowSourceTable.ContactPairs, 0, pair, 0, 0), speculative ? RowSoftness.Speculative : RowSoftness.Soft,
                RowBoundKind.Fixed, RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick);
            table.AddEntry(body, Vector3.UnitY, Vector3.Zero);
            table.Error[normal] = gap; table.Lower[normal] = 0f;
            var s = gap + ContactRowAssembly.SpeculativeSlop;
            if (speculative) table.TargetPush[normal] = table.TargetRelax[normal] = table.TargetPostBounce[normal] = table.TargetKick[normal] = -s / Step;
            table.Restitution[normal] = restitution; table.BounceThreshold[normal] = Threshold; table.Approach[normal] = approach;
            var kick = table.Add(new(RowFamily.ContactWorkRelease, RowSourceTable.ContactWorks, body, pair, 0, 0),
                new(RowSourceTable.ContactWorks, body, pair, 0, 0), RowSoftness.Rigid, RowBoundKind.BudgetResolved, RowPasses.Kick);
            table.AddEntry(body, Vector3.UnitY, Vector3.Zero);
            table.TargetKick[kick] = target; table.Side[kick] = BudgetSide.Release; table.StorePayer[kick] = store;
            table.AddNormalRow(normal, 0f);
        }
        table.Sort();
        var budgets = new BudgetResolver();
        budgets.Resolve(table, payers, Step);
        var passes = new SubstepPasses();
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick(); diagnostics.BeginSubstep();
        passes.Push(table, bodies, Step, diagnostics);
        passes.Finish(table, bodies, Step, diagnostics, payers);
        budgets.Charge(table, bodies, passes.Impulse, payers, diagnostics);
        return new(table, bodies, payers, passes, diagnostics, store, balance);
    }

    private static float Bounce(float drop, float restitution) => restitution * MathF.Sqrt(2f * Gravity * drop);

    // A release adds only the impulse above its contact's bounce and is charged m_eff·v_t·(v_t − v_bounce) at the committed velocity
    // (failure excluded: a store paying more or less than its launch, or a launch short because the Kick cap ignored the work it was
    // paid for). (a) 1 kg, e = 0.5, landing from 0.5 m, target 6 m/s on a 50 J store: it leaves at 6 m/s (1 %) charged 26.6 J (1 %);
    // (b) 2 kg, e = 0.25, from 1.0 m, target 5 m/s: 5 m/s, 38.9 J. One Push, Relax, PostBounce and Kick call each (L6 invocations).
    [Theory]
    [InlineData(1f, .5f, .5f, 6f)]
    [InlineData(2f, 1f, .25f, 5f)]
    public void AReleaseAddsOnlyTheImpulseAboveItsBounceAndIsChargedItsLaunch(float mass, float drop, float restitution, float target)
    {
        var landing = Land(50f, 50f, [(mass, drop, restitution, target)]);
        var charge = mass * target * (target - Bounce(drop, restitution));
        Assert.Equal(target, landing.Bodies.Velocity[0].Y, target * .01f);
        Assert.Equal(charge, landing.StartBalance - landing.Payers.Amount[landing.Store], charge * .01f);
        Assert.Equal((1, 1, 1, 1), (landing.Diagnostics.Calls(0, SolverPass.Push), landing.Diagnostics.Calls(0, SolverPass.Relax),
            landing.Diagnostics.Calls(0, SolverPass.PostBounce), landing.Diagnostics.Calls(0, SolverPass.Kick)));
    }

    // A store holding less than the charge pays the partial kick λ_cap = balance/(v_t + ε_v) and keeps the rest (failure excluded: a
    // part-paid launch higher or lower than its balance buys, or a remainder lost). Case (a) on a 10 J store leaves at
    // v_bounce + λ_cap/m = 3.23 m/s (1 %), charged 5.39 J (2 %), the store keeping 4.61 J.
    [Fact]
    public void AStoreHoldingLessThanTheChargePaysAPartialKick()
    {
        var landing = Land(10f, 10f, [(1f, .5f, .5f, 6f)]);
        var cap = 10f / (6f + DriveLedger.DriveResidual);
        var speed = Bounce(.5f, .5f) + cap;
        Assert.Equal(speed, landing.Bodies.Velocity[0].Y, speed * .01f);
        Assert.Equal(10f - cap * speed, landing.Payers.Amount[landing.Store], cap * speed * .02f);
    }

    // Two releases on one 20 J store struck in the same substep by a 1 kg and a 2 kg sphere (e = 0.5, from 0.5 m, target 6 m/s), each
    // in its own island and restitution group, split the balance once by demand, 1 : 2, so both leave at 2.68 m/s (1 %) and the store
    // falls by 8.92 J (0.18 J) (failure excluded: one of two simultaneous launches favoured, or a store paying each island's launch as if
    // it had the whole balance, 4.90 and 3.23 m/s against 27.1 J).
    [Fact]
    public void TwoReleasesOnOneStoreSplitItsBalanceByDemand()
    {
        var landing = Land(20f, 20f, [(1f, .5f, .5f, 6f), (2f, .5f, .5f, 6f)]);
        var speed = Bounce(.5f, .5f) + 20f / 3f / (6f + DriveLedger.DriveResidual);
        Assert.Equal(speed, landing.Bodies.Velocity[0].Y, speed * .01f);
        Assert.Equal(speed, landing.Bodies.Velocity[1].Y, speed * .01f);
        var fall = speed * 20f / (6f + DriveLedger.DriveResidual);
        Assert.Equal(fall, 20f - landing.Payers.Amount[landing.Store], .18f);
    }

    // A release only adds speed (a one-sided row, bound [0, λ_cap]; Multi-Domain §1, contact work): a sphere whose bounce alone leaves it
    // faster than the target (e = 1 from 0.5 m, 3.13 m/s, against a 2 m/s target) leaves at its bounce (within 1 %) and nothing is
    // charged (failure excluded: a launcher slowing a ball or charging for a kick it did not give).
    [Fact]
    public void AReleaseNeverSlowsAContactAlreadyLeavingFasterThanItsTarget()
    {
        var landing = Land(50f, 50f, [(1f, .5f, 1f, 2f)]);
        Assert.Equal(Bounce(.5f, 1f), landing.Bodies.Velocity[0].Y, .01f * Bounce(.5f, 1f));
        Assert.Equal(50f, landing.Payers.Amount[landing.Store]);
    }

    // A kick whose store fails the payable test is not admitted (Multi-Domain §1, contact work; failure excluded: f32 dust paying a kick).
    // Case (a) on a 10 J store holding 10 × 2⁻²⁰ J, below its 10 × 2⁻¹⁸ J minimum payable work: no Kick call, nothing charged, and the
    // sphere leaves at its 1.57 m/s bounce (1 %). Control: the same store full (10 J) kicks.
    [Theory]
    [InlineData(10f / 1048576f, 0)]
    [InlineData(10f, 1)]
    public void AReleaseOnADustStoreAddsNoKick(float balance, int kicks)
    {
        var landing = Land(balance, 10f, [(1f, .5f, .5f, 6f)]);
        Assert.Equal(kicks, landing.Diagnostics.Calls(0, SolverPass.Kick));
        if (kicks > 0) return;
        Assert.Equal(Bounce(.5f, .5f), landing.Bodies.Velocity[0].Y, Bounce(.5f, .5f) * .01f);
        Assert.Equal(balance, landing.Payers.Amount[landing.Store]);
    }

    // The inert set ends where f32 rounding does (Multi-Domain §1, inert store; a defined-interface invariant; failure excluded: a store
    // whose minimum payable work rounds to zero, so any balance passes, paying a kick, or a small store refused service). Case (a) on a
    // full store: capacity 0 and 2⁻¹³² J (whose 2⁻¹⁸ minimum payable work, 2⁻¹⁵⁰ J, rounds to 0, a tie to even) add no kick; 2⁻¹³¹ J
    // (minimum payable work 2⁻¹⁴⁹ J, the smallest positive f32) and 2⁻²⁰ J each add one Kick call.
    [Theory]
    [InlineData(true, 0, 0)]
    [InlineData(false, -132, 0)]
    [InlineData(false, -131, 1)]
    [InlineData(false, -20, 1)]
    public void AStoreIsInertExactlyWhenItsMinimumPayableWorkRoundsToZero(bool empty, int exponent, int kicks)
    {
        var capacity = empty ? 0f : MathF.ScaleB(1f, exponent);
        var landing = Land(capacity, capacity, [(1f, .5f, .5f, 6f)]);
        Assert.Equal(kicks, landing.Diagnostics.Calls(0, SolverPass.Kick));
    }

    // A release whose contact carried no Relax impulse expires (Physics Core §5.6 item 5; failure excluded: a launch from a contact
    // that never closed, or a store charged for one). The same sphere 10 mm above its release, closing at 3.13 m/s (6.5 mm in a
    // substep), does not touch it: no Kick call, nothing charged, the sphere's speed unchanged.
    [Fact]
    public void AReleaseOnAContactThatDidNotCloseExpires()
    {
        var landing = Land(50f, 50f, [(1f, .5f, .5f, 6f)], gap: .01f);
        Assert.Equal(0, landing.Diagnostics.Calls(0, SolverPass.Kick));
        Assert.Equal(50f, landing.Payers.Amount[landing.Store]);
        Assert.Equal(-MathF.Sqrt(2f * Gravity * .5f), landing.Bodies.Velocity[0].Y, 1e-4f);
    }

    // ---------- Run cases: drops onto a static release over a Run (gravity 9.81 m/s², no drag) ----------

    /// <summary>One sphere of radius 0.1 m dropped from rest <paramref name="drop"/> m onto its own static release (a box whose top is
    /// at y = 0, <paramref name="x"/> m along x; pair restitution <paramref name="restitution"/>, pair bounce threshold 0.5 m/s).</summary>
    private static (GpuBodyId Ball, GpuBodyId Owner) Drop(LawScene scene, float x, float mass, float drop, float restitution)
    {
        var owner = scene.StaticBox(new(x, -.1f, 0f), new(.2f, .1f, .2f), material: new LawMaterial(1f, Threshold, 0f, 0f));
        var ball = scene.Sphere(new(x, .1f + drop, 0f), .1f, mass, new LawMaterial(restitution, Threshold, 0f, 0f), Vector3.Zero,
            Vector3.Zero, 0f, -Gravity);
        return (ball, owner);
    }

    /// <summary>Each contact occurrence of a Run, once, with the tick it was committed in; the ball's height and vertical speed every
    /// tick.</summary>
    private static (List<(int Tick, ContactWorkOccurrence Occurrence)> Hits, List<float> Heights, List<float> Speeds, LawState End) Run(
        LawWorld world, GpuBodyId ball, int ticks)
    {
        var hits = new List<(int, ContactWorkOccurrence)>();
        var heights = new List<float>(); var speeds = new List<float>();
        var seen = new HashSet<(ulong, uint)>();
        var end = world.Step(ticks, (tick, state) =>
        {
            heights.Add(state[ball].Position.Y);
            speeds.Add(state[ball].Velocity.Y);
            foreach (var (key, occurrence) in state.Interactions.Works)
                if (occurrence.Sequence != 0 && seen.Add((key.Target.Value, occurrence.Sequence))) hits.Add((tick, occurrence));
        });
        return (hits, heights, speeds, end);
    }

    /// <summary>The ball's vertical speed right after the kick of <paramref name="hit"/>: the tick's committed speed plus the gravity of
    /// the substeps after the kick's (its event ordinal is the tick's source ordinal, 4·(tick − 1), plus its substep plus one).</summary>
    private static float KickSpeed((int Tick, ContactWorkOccurrence Occurrence) hit, List<float> speeds)
    {
        var substep = (int)hit.Occurrence.EventOrdinal - 4 * (hit.Tick - 1) - 1;
        return speeds[hit.Tick - 1] + Gravity * (3 - substep) * Step;
    }

    /// <summary>The highest centre height from index <paramref name="from"/> (the tick after a kick) until the ball falls 5 cm below
    /// it.</summary>
    private static float Apex(List<float> heights, int from)
    {
        var apex = float.NegativeInfinity;
        for (var i = from; i < heights.Count; i++)
        {
            apex = MathF.Max(apex, heights[i]);
            if (heights[i] < apex - .05f) break;
        }
        return apex;
    }

    /// <summary>The apex after the ball's first landing: from the first tick it is within 1 cm of its contact height.</summary>
    private static float ApexAfterLanding(List<float> heights) => Apex(heights, heights.FindIndex(height => height < .11f));

    // The release's charge and rise over a Run (epics.md, the ContactWork release cases (a) and (b)): (a) 1 kg, e = 0.5, from 0.5 m
    // (approach 3.13 m/s, bounce 1.57 m/s), target 6 m/s on a 50 J store: charged m·v_t·(v_t − v_bounce) = 26.6 J (within 1 %), and it
    // rises v_t²/2g = 1.83 m above its contact height (within 2 %); (b) 2 kg, e = 0.25, from 1.0 m, target 5 m/s: 38.9 J, 1.27 m. The
    // charge holds within 1 % because gravity in the closing substep moves the approach by at most g·h ≈ 0.02 m/s, under 0.07 J of either
    // charge (failure excluded: a store paying more or less than its launch, or a launch visibly short or long).
    [Theory]
    [InlineData(1f, .5f, .5f, 6f)]
    [InlineData(2f, 1f, .25f, 5f)]
    public void AReleaseOnARunChargesItsLaunchAndTheBallRisesToTheTarget(float mass, float drop, float restitution, float target)
    {
        var scene = new LawScene(false);
        var (ball, owner) = Drop(scene, 0f, mass, drop, restitution);
        scene.ContactWork(owner, new(BodyTargetKind.AllDynamic, default), target, 50f, .05f, ContactWorkDeclaration.MinimumCooldownPhysicalSteps);
        var (hits, heights, _, _) = Run(scene.Admit(), ball, 150);
        var (tick, first) = hits[0];
        var charge = mass * target * (target - Bounce(drop, restitution));
        Assert.Equal(ContactWorkEffect.Paid, first.Effect);
        Assert.Equal(charge, first.Debit.Value, .01f * charge);
        var rise = target * target / (2f * Gravity);
        Assert.Equal(rise, Apex(heights, tick) - .1f, .02f * rise);
    }

    // A store holding less than the charge pays the partial kick and keeps the rest, and the cooldown decides whether the next landing
    // is kicked (epics.md, the partial-kick case): case (a) on a 10 J store leaves at v_bounce + λ_cap/m = 3.23 m/s (within 1 %),
    // charged 5.39 J (2 %), the store keeping 4.61 J (within 0.11 J, the charge's 2 %). With a 0.1 s cooldown, under its 0.66 s flight,
    // its next landing (approach 3.23 m/s, within 1 %) is kicked from the remainder by the same rule (ContactKick from its recorded
    // approach), to 2.39 m/s, charged 1.83 J, leaving 2.78 J (within 0.15 J, the two charges' tolerances summed). Each kick's speed is the
    // committed speed of its tick plus the gravity of the substeps after it. With a 1 s cooldown the next landing falls inside it: no occurrence and
    // no charge, the ball bouncing at e·3.23 m/s (failure excluded: a part-paid launch higher or lower than its balance buys, a remainder
    // lost, or a kick paid inside its cooldown).
    [Theory]
    [InlineData(.1f, true)]
    [InlineData(1f, false)]
    public void APartialKickKeepsTheRestAndTheCooldownDecidesTheNextKick(float cooldownSeconds, bool kickedAgain)
    {
        const float mass = 1f, drop = .5f, restitution = .5f, target = 6f, store = 10f;
        var scene = new LawScene(false);
        var (ball, owner) = Drop(scene, 0f, mass, drop, restitution);
        var work = scene.ContactWork(owner, new(BodyTargetKind.AllDynamic, default), target, store, .05f, (uint)MathF.Round(cooldownSeconds / Step));
        var world = scene.Admit();
        // 150 ticks: the first landing at tick 39, the second about 0.66 s later (tick 118) and its kick's apex about 0.24 s after that;
        // a third landing (after the 2.39 m/s kick, or the 1.6 m/s bounce) comes after tick 150.
        var (hits, _, speeds, end) = Run(world, ball, 150);
        var first = ContactKick.Of(mass, restitution, MathF.Sqrt(2f * Gravity * drop), target, store);
        Assert.True(first.Partial);
        Assert.Equal(first.Debit, hits[0].Occurrence.Debit.Value, .02f * first.Charge);
        Assert.Equal(first.Speed, KickSpeed(hits[0], speeds), .01f * first.Speed);
        var balance = Assert.Single(PhysicsGpuAbi.ReadEnergyStores(end.World), value => value.Id == scene.StoreOf(work)).Energy.Value;
        if (!kickedAgain)
        {
            Assert.Single(hits);
            Assert.Equal(store - first.Debit, balance, .02f * first.Charge);
            return;
        }
        Assert.Equal(2, hits.Count);
        // The ballistic return arrives at the launch speed; each recorded approach is taken at its closing substep's start, before that
        // substep's gravity (Physics Core §5.6 item 4), so the first launch and the second approach each sit up to g·h below the
        // analytic value: within 2·g·h.
        Assert.Equal(first.Speed, hits[1].Occurrence.ApproachSpeed.Value, 2f * Gravity * Step);
        var second = ContactKick.Of(mass, restitution, hits[1].Occurrence.ApproachSpeed.Value, target, store - hits[0].Occurrence.Debit.Value);
        Assert.Equal(second.Debit, hits[1].Occurrence.Debit.Value, .02f * second.Charge);
        Assert.Equal(second.Speed, KickSpeed(hits[1], speeds), .01f * second.Speed);
        Assert.Equal(store - first.Debit - second.Debit, balance, .02f * (first.Charge + second.Charge));
    }

    // Two releases on one 20 J store struck in the same substep by a 1 kg and a 2 kg sphere (e = 0.5, both from 0.5 m, target 6 m/s),
    // on separate static owners 1 m apart, so in different islands and restitution groups: the balance is split once by demand, 1 : 2, so
    // both rise as from 2.68 m/s (within 2 %) and the store falls by 8.92 J (within 0.18 J) (failure excluded: a shared store paying two
    // islands' launches as if each had it alone, 4.90 and 3.23 m/s against 27.1 J).
    [Fact]
    public void TwoReleasesOnOneStoreSplitItsBalanceByDemandOverARun()
    {
        var scene = new LawScene(false);
        var (light, lightOwner) = Drop(scene, 0f, 1f, .5f, .5f);
        var (heavy, heavyOwner) = Drop(scene, 1f, 2f, .5f, .5f);
        var first = scene.ContactWork(lightOwner, new(BodyTargetKind.NamedBody, light), 6f, 20f, .05f, ContactWorkDeclaration.MinimumCooldownPhysicalSteps);
        scene.ContactWork(heavyOwner, new(BodyTargetKind.NamedBody, heavy), 6f, 20f, .05f, ContactWorkDeclaration.MinimumCooldownPhysicalSteps,
            scene.StoreOf(first));
        var world = scene.Admit();
        var lightHeights = new List<float>(); var heavyHeights = new List<float>();
        var end = world.Step(90, (_, state) => { lightHeights.Add(state[light].Position.Y); heavyHeights.Add(state[heavy].Position.Y); });
        var speed = Bounce(.5f, .5f) + 20f / 3f / (6f + DriveLedger.DriveResidual);
        var rise = speed * speed / (2f * Gravity);
        Assert.Equal(rise, ApexAfterLanding(lightHeights) - .1f, .02f * rise);
        Assert.Equal(rise, ApexAfterLanding(heavyHeights) - .1f, .02f * rise);
        var fall = speed * 20f / (6f + DriveLedger.DriveResidual);
        Assert.Equal(20f - fall, Assert.Single(PhysicsGpuAbi.ReadEnergyStores(end.World)).Energy.Value, .18f);
    }

    // Two works on one static owner whose targets overlap (one admits every dynamic body, the other names the ball), each on its own
    // store, target 6 m/s: each work releases at most once per target per tick, independently, so the landing is an occurrence of both
    // (Multi-Domain §1, contact work). Their two release rows share the landing's normal rows, so the Kick pass meets the one target
    // together: the ball, 1 kg dropped 0.5 m with e = 0.5, leaves at 6 m/s and rises v_t²/2g = 1.83 m above its contact height (within
    // 2 %, as the single release), and the two stores are charged m·v_t·(v_t − v_bounce) = 26.6 J between them (within 1 %). Two releases
    // on one owner–target pair in one substep split the kick in proportion to their caps λ_cap = E ÷ (v_t + ε_v) (Multi-Domain §1, contact
    // work), so each work is charged 26.6 J × E ÷ ΣE in its store and its occurrence (within 2 %, the story's charge tolerance): with two
    // full 50 J stores, half each, 13.3 J; with the second store 2 J, whose λ_cap (0.33 N·s) lies below an equal half of the 4.43 N·s
    // kick, 25.6 J and 1.02 J. Declared in either order (failure excluded: the second work on an owner never releasing because the first
    // covered the contact, 1 occurrence; two works each launching as if alone, about 53 J; the split following the solve's rank order,
    // one work paying 26.7 J and the other nothing, which work depending on declaration order; or an equal split whatever the caps,
    // 13.3 J from a 2 J store). Two different target speeds, both stores 50 J, the second work's target 4 m/s: the kick meets the higher
    // target, so the ball leaves at 6 m/s and the two are charged 26.6 J between them, split by λ_cap = E ÷ (v_t + ε_v), 8.33 and
    // 12.5 N·s, so 10.6 J and 16.0 J (within 2 %), where a split by the balances E would charge 13.3 J each (failure excluded: a split
    // that reads the balances and not the caps the drive ledger gives the rows).
    [Theory]
    [InlineData(false, 50f, 6f)]
    [InlineData(true, 50f, 6f)]
    [InlineData(false, 2f, 6f)]
    [InlineData(true, 2f, 6f)]
    [InlineData(false, 50f, 4f)]
    [InlineData(true, 50f, 4f)]
    public void TwoWorksOnOneOwnerWithOverlappingTargetsBothRelease(bool reversed, float secondStore, float secondTarget)
    {
        const float mass = 1f, drop = .5f, restitution = .5f, target = 6f;
        var scene = new LawScene(false);
        var (ball, owner) = Drop(scene, 0f, mass, drop, restitution);
        (BodyTargetSet Targets, float Store, float Target)[] declared =
            [(new(BodyTargetKind.AllDynamic, default), 50f, target), (new(BodyTargetKind.NamedBody, ball), secondStore, secondTarget)];
        if (reversed) Array.Reverse(declared);
        var works = declared.Select(each => (Work: scene.ContactWork(owner, each.Targets, each.Target, each.Store, .05f,
            ContactWorkDeclaration.MinimumCooldownPhysicalSteps), each.Store, Cap: each.Store / (each.Target + DriveLedger.DriveResidual)))
            .ToArray();
        var occurrences = new Dictionary<GpuContactWorkId, (int Tick, ContactWorkOccurrence Occurrence)>();
        var heights = new List<float>();
        var end = scene.Admit().Step(150, (tick, state) =>
        {
            heights.Add(state[ball].Position.Y);
            foreach (var (key, occurrence) in state.Interactions.Works)
                if (occurrence.Sequence == 1) occurrences.TryAdd(key.Policy, (tick, occurrence));
        });
        Assert.Equal(2, occurrences.Count);
        Assert.Equal(occurrences.Values.First().Tick, occurrences.Values.Last().Tick);
        var charge = mass * target * (target - Bounce(drop, restitution));
        var stores = PhysicsGpuAbi.ReadEnergyStores(end.World);
        var total = works.Sum(each => each.Cap);
        var paid = 0f;
        foreach (var (work, store, cap) in works)
        {
            var share = charge * cap / total;
            var spent = store - stores.Single(value => value.Id == scene.StoreOf(work)).Energy.Value;
            paid += spent;
            Assert.Equal(share, spent, .02f * share);
            Assert.Equal(share, occurrences[work].Occurrence.Debit.Value, .02f * share);
        }
        Assert.Equal(charge, paid, .01f * charge);
        var rise = target * target / (2f * Gravity);
        Assert.Equal(rise, Apex(heights, occurrences.Values.First().Tick) - .1f, .02f * rise);
    }

    // Two owners kicking one target (Multi-Domain §1, contact work: kicks from different owners on one target each keep their own). A
    // 1 kg ball dropped 0.5 m (e = 0.5) into a groove of two static owners whose faces meet at 90° (normals (±1, 1)/√2, μ = 0), each
    // owner's work naming the ball, target 6 m/s, on its own store, 50 J and 40 J. The ball lands on both faces in one substep, and each
    // release's row lists only its own owner's normal row, so the Kick pass meets both targets: v·n = 6 m/s on each face, the ball
    // leaving straight up at 6 m/s ÷ cos 45° = 8.49 m/s, each release's impulse λ = m·(8.49 m/s − v_bounce) ÷ (2 cos 45°) = 4.89 N·s
    // (v_bounce = e·√(2gh) = 1.57 m/s, the bounce off both faces), under both caps (8.33 and 6.67 N·s), and each store charged its own
    // λ·J·v_after = λ·v_t = 29.4 J (within 2 %, the story's charge tolerance), in its store and its occurrence, so the total charge is the
    // two releases' delivered work, 58.7 J; the ball rises (8.49 m/s)²/2g = 3.67 m (within 2 %). Both declaration orders (failure
    // excluded: the two kicks split as if they shared one owner–target pair, by their caps 5 : 4, 32.6 J and 26.1 J, the wrong store
    // paying the larger part; or one owner's kick lost, a lower launch).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoOwnersKickingOneTargetEachKeepTheirOwnImpulseAndCharge(bool reversed)
    {
        const float mass = 1f, drop = .5f, restitution = .5f, target = 6f;
        var c = MathF.Sqrt(.5f);
        var scene = new LawScene(false);
        GpuBodyId Face(float side) => scene.StaticBox(new(-side * (.25f + .1f * c), .25f - .1f * c, 0f), new(.5f, .1f, .3f),
            Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -side * MathF.PI / 4f), new LawMaterial(1f, Threshold, 0f, 0f));
        GpuBodyId left = default, right = default;
        if (reversed) { right = Face(-1f); left = Face(1f); } else { left = Face(1f); right = Face(-1f); }
        var ball = scene.Sphere(new(0f, .1f / c + drop, 0f), .1f, mass, new LawMaterial(restitution, Threshold, 0f, 0f), Vector3.Zero,
            Vector3.Zero, 0f, -Gravity);
        (GpuBodyId Owner, float Store)[] declared = [(left, 50f), (right, 40f)];
        if (reversed) Array.Reverse(declared);
        var works = declared.Select(each => (Work: scene.ContactWork(each.Owner, new(BodyTargetKind.NamedBody, ball), target, each.Store, .05f,
            ContactWorkDeclaration.MinimumCooldownPhysicalSteps), each.Store)).ToArray();
        var occurrences = new Dictionary<GpuContactWorkId, (int Tick, ContactWorkOccurrence Occurrence)>();
        var heights = new List<float>();
        var end = scene.Admit().Step(150, (tick, state) =>
        {
            heights.Add(state[ball].Position.Y);
            foreach (var (key, occurrence) in state.Interactions.Works)
                if (occurrence.Sequence == 1) occurrences.TryAdd(key.Policy, (tick, occurrence));
        });
        Assert.Equal(2, occurrences.Count);
        Assert.Equal(occurrences.Values.First().Tick, occurrences.Values.Last().Tick);
        var launch = target / c;
        var perOwner = mass * (launch - Bounce(drop, restitution)) / (2f * c) * target;
        var stores = PhysicsGpuAbi.ReadEnergyStores(end.World);
        var paid = 0f;
        foreach (var (work, store) in works)
        {
            var spent = store - stores.Single(value => value.Id == scene.StoreOf(work)).Energy.Value;
            paid += spent;
            Assert.Equal(perOwner, spent, .02f * perOwner);
            Assert.Equal(perOwner, occurrences[work].Occurrence.Debit.Value, .02f * perOwner);
        }
        Assert.Equal(2f * perOwner, paid, .02f * 2f * perOwner);
        var rise = launch * launch / (2f * Gravity);
        Assert.Equal(rise, Apex(heights, occurrences.Values.First().Tick) - .1f / c, .02f * rise);
    }

    // The release's owner is static (the ContactWork static-owner ruling, E35: an owner on a moving body releases nothing): a release
    // declared on a dynamic owner is refused at admission, while the same declaration on the static owner launches the dropped sphere
    // (failure excluded: a moving part paying kicks as if it were a fixed launcher).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AReleaseNeedsAStaticOwner(bool movingOwner)
    {
        var scene = new LawScene(false);
        var (ball, owner) = Drop(scene, 0f, 1f, .5f, .5f);
        var mover = scene.Sphere(new(3f, 1f, 0f), .1f, 1f, new LawMaterial(1f, Threshold, 0f, 0f), Vector3.Zero, Vector3.Zero, 0f, 0f);
        scene.ContactWork(movingOwner ? mover : owner, new(BodyTargetKind.NamedBody, ball), 6f, 50f, .05f,
            ContactWorkDeclaration.MinimumCooldownPhysicalSteps);
        if (movingOwner)
        {
            Assert.ThrowsAny<ArgumentException>(() => scene.Admit());
            return;
        }
        var (hits, _, _, _) = Run(scene.Admit(), ball, 60);
        Assert.Equal(ContactWorkEffect.Paid, hits[0].Occurrence.Effect);
    }

    // A release belongs to its owner body, not to one of its colliders (Multi-Domain §1, contact work; the coordinator's C2f ruling 2):
    // a part is one body and the player sees the launcher, not its collider decomposition, so a collider beside the one the ball lands
    // on must not swallow the kick. The owner is a frictionless wall box, declared first and so first in the canonical pair order, standing
    // on a floor box, its second collider, whose top is y = 0. The ball drops 0.5 m drifting toward the wall at 0.2 m/s and lands on the
    // floor 3 mm short of it. "Only the second is loaded" is geometric: in the landing substep both colliders are within the speculative
    // margin (s_slop + 3.13 m/s · h ≈ 6.7 mm) and the wall's point closes at 0.2 m/s, above the 0.05 m/s admission speed, so L1's
    // release is offered on the wall's point first; that point closes 0.42 mm a substep and is still open when the floor stops the ball.
    // (Two overlapping boxes cannot stage it: L3 removes a recessed box's top face as an internal feature.) Case (a) of the release
    // cases (1 kg, e = 0.5, from 0.5 m, target 6 m/s, 50 J store): the kick fires once, reports the floor collider, is charged one
    // release's ContactKick from its recorded approach (within 2 %, the story's charge tolerance; failure excluded: a kick charged twice,
    // once per collider), leaves the store the rest (same tolerance) and lifts the ball v_t²/2g = 1.83 m (within 2 %; failure excluded:
    // a launcher that only bounces the ball; the frictionless wall the rising ball then meets pushes it only along x, and inside the
    // work's 0.5 s cooldown). Both body declaration orders. Control: the ball dropped 1 m along −x, clear of the floor's 0.3 m half-width
    // by more than its 0.1 m radius, touches neither collider: no occurrence, the store full.
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public void AReleaseFiresWhenTheOwnersSecondColliderCarriesTheLanding(bool ballFirst, bool onTheOwner)
    {
        const float mass = 1f, drop = .5f, restitution = .5f, target = 6f, store = 50f, drift = .2f, clearance = .003f;
        var scene = new LawScene(false);
        var x = onTheOwner ? 0f : -1f;
        GpuBodyId Ball() => scene.Sphere(new(x, .1f + drop, 0f), .1f, mass, new LawMaterial(restitution, Threshold, 0f, 0f),
            new(drift, 0f, 0f), Vector3.Zero, 0f, -Gravity);
        var ball = ballFirst ? Ball() : default;
        // The wall's face: the ball's centre at landing, drift · √(2·drop/g) along x, plus its radius and the clearance.
        var face = drift * MathF.Sqrt(2f * drop / Gravity) + .1f + clearance;
        var wall = new Vector3(face + .05f, .15f, 0f);
        var owner = scene.StaticBox(wall, new(.05f, .15f, .3f), material: new LawMaterial(1f, Threshold, 0f, 0f));
        var floor = scene.ChildCollider(owner, ColliderShapeKind.Box, new Vector3(0f, -.1f, 0f) - wall, 0f, new(.3f, .1f, .3f));
        if (!ballFirst) ball = Ball();
        var work = scene.ContactWork(owner, new(BodyTargetKind.AllDynamic, default), target, store, .05f,
            (uint)MathF.Round(.5f / Step));
        var world = scene.Admit();
        // 150 ticks: the landing at about tick 39 and the kick's apex 0.61 s (73 ticks) later, before the ball returns (1.22 s of flight).
        var (hits, heights, _, end) = Run(world, ball, 150);
        var balance = Assert.Single(PhysicsGpuAbi.ReadEnergyStores(end.World), value => value.Id == scene.StoreOf(work)).Energy.Value;
        if (!onTheOwner)
        {
            Assert.Empty(hits);
            Assert.Equal(store, balance);
            return;
        }
        var (tick, hit) = Assert.Single(hits);
        Assert.Equal((ContactWorkEffect.Paid, world.Scene.Layout.GetColliderSlot(floor)), (hit.Effect, (int)hit.Collider.Value));
        var expected = ContactKick.Of(mass, restitution, hit.ApproachSpeed.Value, target, store, Threshold);
        Assert.False(expected.Partial);
        Assert.Equal(expected.Debit, hit.Debit.Value, .02f * expected.Charge);
        Assert.Equal(store - expected.Debit, balance, .02f * expected.Charge);
        var rise = target * target / (2f * Gravity);
        Assert.Equal(rise, Apex(heights, tick) - .1f, .02f * rise);
    }
}
