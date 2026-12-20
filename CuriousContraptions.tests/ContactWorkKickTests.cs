using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The <c>ContactWork</c> release's Kick pass (Physics Core §5.6 item 5; Multi-Domain §1, contact work and drive ledger; story
/// ENGINE-ROW-KERNEL, the release cases) over Runs: spheres and a box dropped onto static releases and stepped by the production
/// engine, their occurrences, charges, store balances, leave speeds and rises read from the committed state, and the release and
/// contact normal rows each substep assembled read through the engine's row hook only as labelled setup preconditions (testing
/// guidance, setup preconditions). Each Run writes its key readings to the test output.</summary>
public sealed class ContactWorkKickTests(ITestOutputHelper output)
{
    private const float Step = 1f / 480f;
    private const float Gravity = 9.81f;
    private const float Threshold = .5f;

    private static float Bounce(float drop, float restitution) => restitution * MathF.Sqrt(2f * Gravity * drop);

    // ---------- Run cases: drops onto a static release over a Run (gravity 9.81 m/s², no drag) ----------

    /// <summary>One sphere of radius 0.1 m dropped from rest <paramref name="drop"/> m onto its own static release (a box whose top is
    /// at y = 0, <paramref name="x"/> m along x; pair restitution <paramref name="restitution"/>, pair bounce threshold 0.5 m/s), the
    /// owner declared first.</summary>
    private static (GpuBodyId Ball, GpuBodyId Owner) Drop(LawScene scene, float x, float mass, float drop, float restitution)
    {
        var owner = scene.StaticBox(new(x, -.1f, 0f), new(.2f, .1f, .2f), material: new LawMaterial(1f, Threshold, 0f, 0f));
        var ball = scene.Sphere(new(x, .1f + drop, 0f), .1f, mass, new LawMaterial(restitution, Threshold, 0f, 0f), Vector3.Zero,
            Vector3.Zero, 0f, -Gravity);
        return (ball, owner);
    }

    /// <summary><see cref="Drop"/> at x = 0 onto a dynamic owner instead: a box of the same extents, place and material, of
    /// <paramref name="ownerMass"/> kg and without gravity, the owner declared first.</summary>
    private static (GpuBodyId Ball, GpuBodyId Owner) DropOnAFreeOwner(LawScene scene, float ownerMass, float mass, float drop,
        float restitution)
    {
        var owner = scene.Box(new(0f, -.1f, 0f), new(.2f, .1f, .2f), ownerMass, new LawMaterial(1f, Threshold, 0f, 0f), gravity: 0f);
        var ball = scene.Sphere(new(0f, .1f + drop, 0f), .1f, mass, new LawMaterial(restitution, Threshold, 0f, 0f), Vector3.Zero,
            Vector3.Zero, 0f, -Gravity);
        return (ball, owner);
    }

    /// <summary>A Run preparation that installs, on the engine the Run steps, a row hook recording, for each row substep of that Run
    /// (counted from 0 over the Run, so substep s lies in tick s/4 + 1, a tick holding four substeps, and its events carry ordinal
    /// s + 1), the substep and collider pair of every <c>ContactWork</c> release row assembled and every contact normal row's substep,
    /// collider pair and approach speed.</summary>
    private static (Action<WorkshopPhysicsEngine> Prepare, List<(int Substep, ulong Pair)> Releases,
        List<(int Substep, ulong Pair, float Approach)> Normals) Recorded()
    {
        var releases = new List<(int, ulong)>();
        var normals = new List<(int, ulong, float)>();
        var substep = 0;
        return (engine => engine.RowAssembled = (_, table, _) =>
        {
            for (var r = 0; r < table.Count; r++)
            {
                if (table.Key[r].Family == RowFamily.ContactWorkRelease) releases.Add((substep, table.Key[r].Pair));
                else if (table.Key[r].Family == RowFamily.ContactNormal) normals.Add((substep, table.Key[r].Pair, table.Approach[r]));
            }
            substep++;
        }, releases, normals);
    }

    /// <summary>The canonical collider pair of two single-collider bodies, as the row hook's keys carry it.</summary>
    private static ulong PairOf(LawScene scene, LawWorld world, GpuBodyId a, GpuBodyId b) =>
        CanonicalRowOrder.Pair((uint)world.Scene.Layout.GetColliderSlot(scene.ColliderOf(a)),
            (uint)world.Scene.Layout.GetColliderSlot(scene.ColliderOf(b)));

    /// <summary>Each contact occurrence of a Run, once, with the tick it was committed in; the ball's height and vertical speed every
    /// tick. <paramref name="prepare"/>, when given, sees the engine the Run steps before its first tick; <paramref name="velocities"/>,
    /// when given, receives the ball's committed velocity every tick.</summary>
    private static (List<(int Tick, ContactWorkOccurrence Occurrence)> Hits, List<float> Heights, List<float> Speeds, LawState End) Run(
        LawWorld world, GpuBodyId ball, int ticks, Action<WorkshopPhysicsEngine>? prepare = null, List<Vector3>? velocities = null)
    {
        var hits = new List<(int, ContactWorkOccurrence)>();
        var heights = new List<float>(); var speeds = new List<float>();
        var seen = new HashSet<(ulong, uint)>();
        var end = world.Step(ticks, (tick, state) =>
        {
            heights.Add(state[ball].Position.Y);
            speeds.Add(state[ball].Velocity.Y);
            velocities?.Add(state[ball].Velocity);
            foreach (var (key, occurrence) in state.Interactions.Works)
                if (occurrence.Sequence != 0 && seen.Add((key.Target.Value, occurrence.Sequence))) hits.Add((tick, occurrence));
        }, prepare: prepare);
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

    /// <summary>The store's balance at the end of a Run.</summary>
    private static float Balance(LawState end, EnergyStoreId store) =>
        Assert.Single(PhysicsGpuAbi.ReadEnergyStores(end.World), value => value.Id == store).Energy.Value;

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

    /// <summary>The rows of <see cref="AReleaseFiresOnlyOnItsOwnersContactWithATargetItAdmitsAtItsAdmissionSpeed"/>.</summary>
    public enum ReleaseCase { Admitted, ApproachBelowAdmission, OtherTarget, OtherOwner, MovingOwner }

    // A release fires only on its owner's contact with a target it admits, closing at or above its admission speed (Multi-Domain §1,
    // contact work; the owner may be static or dynamic, ENGINE-CONTACT-OBSERVATIONS D2). Case (a)'s drop (1 kg, e = 0.5, from 0.5 m onto
    // its static owner, target 6 m/s, 50 J store) closes at √(2g × 0.5 m) = 3.13 m/s, less up to g·h = 0.02 m/s taken at its closing
    // substep's start. A second, dynamic sphere rests without gravity 3 m away, and a second static box sits beneath it, 0.9 m clear of
    // it: neither touches anything. Rows:
    // - Admitted: the work on the static owner naming the ball, admission speed 3.0 m/s, below the 3.11 to 3.13 m/s approach. Predicted:
    //   one occurrence, Paid at tick 39, the ball leaving at its 6 m/s target (within 1 %; failure excluded: an admission test that
    //   refuses an approach above its speed, the ball leaving at its 1.57 m/s bounce).
    // - ApproachBelowAdmission: the same work with admission speed 3.5 m/s, above the approach. Predicted: no occurrence, the store full
    //   at exactly 50 J, and the ball rising on its bounce alone, (e·√(2g × 0.5 m))²/2g = 0.125 m (within 0.03 m).
    // - OtherTarget: the work on the static owner naming the resting sphere. OtherOwner: the work on the second static box, naming the
    //   ball. Each predicted as ApproachBelowAdmission.
    // - MovingOwner: the static owner is replaced by a dynamic 1000 kg box of the same extents and place, without gravity, carrying the
    //   work naming the ball with admission speed 3.5 m/s. The ball lands on it at the same 3.11 to 3.13 m/s (a contact normal row on
    //   the pair, read through the row hook as a setup precondition) and leaves at v·(e·M − m)/(M + m) = 1.56 m/s, the box recoiling at
    //   under 5 mm/s. Predicted: no occurrence, the store full, and a rise of 0.124 m (within 0.03 m).
    // Failures excluded by the three unkicked rows: a release on a slow touch, on a body the work does not target, or on another body's
    // contact, and by MovingOwner a dynamic owner's release that skips its admission speed, each kicking the ball to 6 m/s and rising
    // 1.83 m against 0.125 ± 0.03 m, with an occurrence and a debited store. A dynamic owner's admitted release is
    // ContactRowIndexTests' AWorkOwnedByAFreeBodyKicksTheStrikerAndRecoils.
    [Theory]
    [InlineData(ReleaseCase.Admitted)]
    [InlineData(ReleaseCase.ApproachBelowAdmission)]
    [InlineData(ReleaseCase.OtherTarget)]
    [InlineData(ReleaseCase.OtherOwner)]
    [InlineData(ReleaseCase.MovingOwner)]
    public void AReleaseFiresOnlyOnItsOwnersContactWithATargetItAdmitsAtItsAdmissionSpeed(ReleaseCase release)
    {
        const float mass = 1f, drop = .5f, restitution = .5f, target = 6f, store = 50f;
        var scene = new LawScene(false);
        var free = release == ReleaseCase.MovingOwner;
        const float freeMass = 1000f;
        var (ball, owner) = free ? DropOnAFreeOwner(scene, freeMass, mass, drop, restitution) : Drop(scene, 0f, mass, drop, restitution);
        var resting = scene.Sphere(new(3f, 1f, 0f), .1f, 1f, new LawMaterial(1f, Threshold, 0f, 0f), Vector3.Zero, Vector3.Zero, 0f, 0f);
        var elsewhere = scene.StaticBox(new(3f, -.1f, 0f), new(.2f, .1f, .2f), material: new LawMaterial(1f, Threshold, 0f, 0f));
        var work = scene.ContactWork(release == ReleaseCase.OtherOwner ? elsewhere : owner,
            new(BodyTargetKind.NamedBody, release == ReleaseCase.OtherTarget ? resting : ball), target, store,
            release is ReleaseCase.ApproachBelowAdmission or ReleaseCase.MovingOwner ? 3.5f : 3f,
            ContactWorkDeclaration.MinimumCooldownPhysicalSteps);
        var world = scene.Admit();
        var (prepare, _, normals) = Recorded();
        var (hits, heights, speeds, end) = Run(world, ball, 150, prepare);
        var balance = Balance(end, scene.StoreOf(work));
        output.WriteLine($"{release}: occurrences [{string.Join(", ", hits.Select(each => $"{each.Occurrence.Effect} at tick {each.Tick}"))}]; " +
            $"store {balance} J; apex after the landing {ApexAfterLanding(heights) - .1f} m");
        var pair = PairOf(scene, world, ball, owner);
        if (free && !normals.Any(row => row.Pair == pair && row.Approach > 3f && row.Approach < 3.5f))
            throw new InvalidOperationException("Setup precondition: the ball must land on its free owner between 3 and 3.5 m/s.");
        if (release != ReleaseCase.Admitted)
        {
            Assert.Empty(hits);
            Assert.Equal(store, balance);
            var approach = MathF.Sqrt(2f * Gravity * drop);
            var bounce = free ? approach * (restitution * freeMass - mass) / (freeMass + mass) : Bounce(drop, restitution);
            Assert.Equal(bounce * bounce / (2f * Gravity), ApexAfterLanding(heights) - .1f, .03f);
            return;
        }
        var (tick, hit) = Assert.Single(hits);
        Assert.Equal(ContactWorkEffect.Paid, hit.Effect);
        Assert.Equal(target, KickSpeed((tick, hit), speeds), .01f * target);
    }

    // A release only adds speed (Multi-Domain §1, contact work: a release's demand is v_t·m_eff·max(0, v_t − v_bounce), so a contact
    // already bouncing faster than its target takes no share of its store's balance and gets the cap λ_cap = 0,
    // BudgetResolver.ResolveKicks; the row adds no impulse, L8 charges λ·J·v_after = 0, and an occurrence with no debit is Passive,
    // WorkshopPhysicsEngine.RowLedger.cs:141). A 1 kg sphere of pair restitution 1 × 1 = 1 dropped 0.5 m onto its release, target
    // 2 m/s, 50 J store: predicted, it lands at √(2g × 0.5 m) = 3.13 m/s and bounces at 3.13 m/s, above the target (asserted first, the
    // precondition, from its recorded approach); over 150 ticks it lands twice (about ticks 39 and 116), each landing a Passive
    // occurrence with a debit of exactly 0, the store ends at exactly 50 J, and the ball leaves its first landing at its bounce,
    // e·v_approach (within 0.1 m/s). Failures excluded: a launcher slowing a ball to its target, leaving at 2 m/s, so 0.1 m/s sits well
    // inside half the 1.13 m/s gap; one adding its kick on top of the bounce, 5.13 m/s; and one charging for a kick it did not give, a
    // Paid occurrence and a debited store. One declaration order: the ball is the only dynamic body and its only pair is with the owner,
    // so the order cannot reach the outcome.
    [Fact]
    public void AReleaseNeverSlowsAContactAlreadyLeavingFasterThanItsTarget()
    {
        const float mass = 1f, drop = .5f, restitution = 1f, target = 2f, store = 50f;
        var scene = new LawScene(false);
        var (ball, owner) = Drop(scene, 0f, mass, drop, restitution);
        var work = scene.ContactWork(owner, new(BodyTargetKind.AllDynamic, default), target, store, .05f,
            ContactWorkDeclaration.MinimumCooldownPhysicalSteps);
        var (hits, _, speeds, end) = Run(scene.Admit(), ball, 150);
        Assert.NotEmpty(hits);
        var bounce = restitution * hits[0].Occurrence.ApproachSpeed.Value;
        var balance = Balance(end, scene.StoreOf(work));
        output.WriteLine($"landings {hits.Count} at ticks [{string.Join(", ", hits.Select(hit => hit.Tick))}]; bounce {bounce} m/s; " +
            $"leave {KickSpeed(hits[0], speeds)} m/s; store {balance} J");
        Assert.True(bounce > target, $"precondition: the bounce alone leaves at {bounce} m/s, not above the {target} m/s target");
        Assert.All(hits, hit => Assert.Equal((ContactWorkEffect.Passive, 0f), (hit.Occurrence.Effect, hit.Occurrence.Debit.Value)));
        Assert.Equal(store, balance);
        Assert.Equal(bounce, KickSpeed(hits[0], speeds), .1f);
    }

    // A release whose contact carried no impulse starts no occurrence, so the pair releases again later in the same tick
    // (ContactWorkReleases.Commit; failure excluded: a launcher that swallows its landing because an earlier, still-open touch of the
    // same pair in that tick took its once-a-tick release). Case (a)'s ball (1 kg, e = 0.5, target 6 m/s, 50 J store) dropped
    // 0.51017 m: its drop before 0-based substep n is g·h²·n(n + 1)/2, so substep 153 (tick 39's substep 1) opens 8.56 mm above the
    // release, inside the narrowphase margin that generates its point, 4 mm + 3.127 m/s · h = 10.51 mm (each substep's contacts,
    // WorkshopPhysicsEngine.GenerateContacts; every generated point closing at or above the 0.05 m/s admission speed is offered,
    // ContactRowAssembly.AssembleReleases), and beyond the s_slop + 6.56 mm it closes in that substep (no impulse); substep 154
    // (tick 39's substep 2) opens 2.0 mm above it and lands; substep 152 opens 15.1 mm above it, outside its 10.47 mm margin.
    // Predicted: release rows in substeps 153 and 154 only; one occurrence, Paid at tick 39, event ordinal 4 · 38 + 2 + 1 = 155; the ball
    // leaving at its 6 m/s target, charged m·v_t·(v_t − v_bounce) = 26.5 J, and rising v_t²/2g = 1.83 m. Asserted as behaviour, not as
    // those substeps: first the setup preconditions, read through the engine's row hook because no observable shows an offer that
    // expired (testing guidance, setup preconditions): at least two release rows, every one in the occurrence's tick, at least one in a
    // substep before the landing's (a zero-impulse offer shares the landing's tick); then one occurrence, Paid; the ball leaving at its
    // declared 6 m/s target (within 1 %); the debit the charge of that observed launch, m·v_leave·(v_leave − e·v_approach) with its
    // recorded approach (within 1 %, as case (a)); and the rise v_leave²/2g of that leave speed (within 2 %). Defects: a pair taken by
    // the substep-153 offer leaves the ball its 1.58 m/s bounce at the landing (no Paid occurrence, leave 1.58 against 6 ± 0.06 m/s, a
    // 0.13 m rise against 1.83 m); an occurrence committed for the zero-impulse substep reads Passive, not Paid. One declaration order:
    // the ball is the only dynamic body and its only pair is with the owner, so the order cannot reach the outcome.
    [Fact]
    public void AReleaseWhoseContactCarriedNoImpulseFiresAgainInTheSameTick()
    {
        const float mass = 1f, drop = .51017f, restitution = .5f, target = 6f;
        var scene = new LawScene(false);
        var (ball, owner) = Drop(scene, 0f, mass, drop, restitution);
        scene.ContactWork(owner, new(BodyTargetKind.AllDynamic, default), target, 50f, .05f, ContactWorkDeclaration.MinimumCooldownPhysicalSteps);
        var (prepare, releases, _) = Recorded();
        var (hits, heights, speeds, _) = Run(scene.Admit(), ball, 150, prepare);
        var releaseSubsteps = releases.ConvertAll(row => row.Substep);
        var (tick, hit) = Assert.Single(hits);
        var leave = KickSpeed((tick, hit), speeds);
        output.WriteLine($"release rows at substeps [{string.Join(", ", releaseSubsteps)}]; occurrence {hit.Effect} at tick {tick}, " +
            $"ordinal {hit.EventOrdinal}; approach {hit.ApproachSpeed.Value} m/s; leave {leave} m/s; debit {hit.Debit.Value} J; " +
            $"rise {Apex(heights, tick) - .1f} m");
        Assert.True(releaseSubsteps.Count >= 2, $"precondition: {releaseSubsteps.Count} release rows over the Run");
        Assert.True(releaseSubsteps.TrueForAll(substep => substep / 4 + 1 == tick),
            $"precondition: a release row outside the occurrence's tick {tick}");
        Assert.True(releaseSubsteps.Exists(substep => substep < (int)hit.EventOrdinal - 1),
            "precondition: no release offered in a substep before the landing's");
        Assert.Equal(ContactWorkEffect.Paid, hit.Effect);
        Assert.Equal(target, leave, .01f * target);
        var charge = mass * leave * (leave - restitution * hit.ApproachSpeed.Value);
        Assert.Equal(charge, hit.Debit.Value, .01f * charge);
        var rise = leave * leave / (2f * Gravity);
        Assert.Equal(rise, Apex(heights, tick) - .1f, .02f * rise);
    }

    // One release per pair per tick once its contact carried impulse (Multi-Domain §1, contact work: a work releases on a target at most
    // once a tick, ContactWorkReleases.TryRelease reading the tick's committed releases; the pair's cooldown is read from the committed
    // ledger only at the next tick's prologue, so within the tick this rule alone guards the pair). The kicked ball closes on the owner
    // again in the same tick: the owner is the two-collider release of AReleaseFiresWhenTheOwnersSecondColliderCarriesTheLanding (a
    // frictionless wall box with a floor box, top y = 0, as its second collider), and case (a)'s ball (1 kg, radius 0.1 m, e = 0.5,
    // μ = 0, dropped 0.5 m, target 6 m/s) drifts toward the wall at 2 m/s; the store holds 100 J, so a second kick would be fully
    // payable; cooldown 0.5 s. The ball starts 2 m/s × 153 h = 0.6375 m short of x = 0, so its centre reaches x = 0 at the start of
    // substep 153, where the wall's face stands 2 mm beyond its radius, a clearance under one substep's 4.17 mm drift. Predicted: the
    // landing on the floor in substep 152 (tick 39's substep 0: its drop before substep n is g·h²·n(n + 1)/2, 4.9 mm short of the floor
    // at substep 152, inside the 6.5 mm it closes in it), Paid, ordinal 153, the ball leaving at 6 m/s, charged m·v_t·(v_t − e·v_a) =
    // 26.7 J, the store keeping 73.3 J; the wall's point 6.2 mm away at substep 152, beyond the 4.4 mm (drift plus s_slop) it closes in
    // that substep, so carrying no impulse there; at substep 153 (tick 39's substep 1) that point, 2.0 mm away and closing at 2 m/s,
    // carries impulse and turns the ball back, to between −0.5 and −1.0 m/s (whether it bounces in that substep or the next). Asserted:
    // the setup preconditions, a contact normal row of the wall–ball pair closing at or above the work's 0.05 m/s admission speed in a
    // substep of the occurrence's tick after its landing substep (where the reader is offered the pair again; read through the engine's
    // row hook, since no observable shows that offer, testing guidance, setup preconditions), and the ball's committed x speed at the end
    // of that tick below half its 2 m/s drift (the wall carried impulse in that tick); then one occurrence over the Run, Paid; the ball
    // leaving at its 6 m/s target (within 1 %); the debit the charge of that observed launch, m·v_leave·(v_leave − e·v_approach) (within
    // 2 %, the story's charge tolerance); the store keeping its 100 J less that one debit (same tolerance, 0.53 J); and the ball's x speed
    // at most its 2 m/s drift (a passive frictionless wall adds no speed). Defect: a pair released again after its contact carried
    // impulse is admitted at substep 153 by the wall's impulse, which kicks the ball off the wall toward 6 m/s and charges about
    // m·6·(6 − 0.5 × 2) = 30 J more: the store near 43 J against 73.3 J (gap 30 J against 0.53 J), and the ball leaving the wall at
    // about 6 m/s against the 2 m/s bound (the bound 1 m/s above the predicted ≤ 1 m/s, inside half the 5 m/s gap). One declaration
    // order: the ball is the only dynamic body, and its slot changes neither the order of the owner's two colliders in the pair order nor
    // any split (one release on one store), so the order cannot reach the outcome.
    [Fact]
    public void APairReleasesOncePerTickThoughItsKickedTargetClosesOnTheOwnerAgain()
    {
        const float mass = 1f, drop = .5f, restitution = .5f, target = 6f, store = 100f, drift = 2f, clearance = .002f;
        var scene = new LawScene(false);
        var wall = new Vector3(.1f + clearance + .05f, .15f, 0f);
        var owner = scene.StaticBox(wall, new(.05f, .15f, .3f), material: new LawMaterial(1f, Threshold, 0f, 0f));
        scene.ChildCollider(owner, ColliderShapeKind.Box, new Vector3(0f, -.1f, 0f) - wall, 0f, new(.3f, .1f, .3f));
        var ball = scene.Sphere(new(-drift * 153f * Step, .1f + drop, 0f), .1f, mass, new LawMaterial(restitution, Threshold, 0f, 0f),
            new(drift, 0f, 0f), Vector3.Zero, 0f, -Gravity);
        var work = scene.ContactWork(owner, new(BodyTargetKind.AllDynamic, default), target, store, .05f, (uint)MathF.Round(.5f / Step));
        var world = scene.Admit();
        var (prepare, releases, normals) = Recorded();
        var velocities = new List<Vector3>();
        var (hits, _, speeds, end) = Run(world, ball, 60, prepare, velocities);
        var (tick, hit) = Assert.Single(hits);
        var landing = (int)hit.EventOrdinal - 1;
        var wallPair = PairOf(scene, world, owner, ball);
        var reclosing = normals.Where(row => row.Pair == wallPair && row.Substep > landing && row.Substep / 4 + 1 == tick).ToArray();
        var after = velocities[tick - 1].X;
        var leave = KickSpeed((tick, hit), speeds);
        var balance = Balance(end, scene.StoreOf(work));
        output.WriteLine($"release rows at substeps [{string.Join(", ", releases.Select(row => row.Substep))}]; occurrence {hit.Effect} " +
            $"at tick {tick}, ordinal {hit.EventOrdinal}; wall rows after the landing in its tick " +
            $"[{string.Join(", ", reclosing.Select(row => $"{row.Substep}: {row.Approach} m/s"))}]; x speed at the tick's end {after} m/s; " +
            $"approach {hit.ApproachSpeed.Value} m/s; leave {leave} m/s; debit {hit.Debit.Value} J; store {balance} J");
        Assert.True(Array.Exists(reclosing, row => row.Approach >= .05f),
            "precondition: no wall row closing at the admission speed after the landing in its tick");
        Assert.True(after < .5f * drift, $"precondition: the ball kept {after} m/s of its {drift} m/s drift through the occurrence's tick");
        Assert.Equal(ContactWorkEffect.Paid, hit.Effect);
        Assert.Equal(target, leave, .01f * target);
        var charge = mass * leave * (leave - restitution * hit.ApproachSpeed.Value);
        Assert.Equal(charge, hit.Debit.Value, .02f * charge);
        Assert.Equal(store - hit.Debit.Value, balance, .02f * charge);
        Assert.True(MathF.Abs(after) <= drift, $"the ball left the wall at {after} m/s, faster than its {drift} m/s drift");
    }

    // One release per pair however many points the pair has (Multi-Domain §1, contact work: a work releases on a target at most once a
    // tick, on its first point in the canonical pair order, and its one release row lists every normal row between the two bodies,
    // ContactRowAssembly.AssembleReleases; the kick acts along their loaded rows' share-weighted mean normal, SubstepPasses.AdmitKick).
    // A level, frictionless 1 kg box (half extents 0.1 × 0.05 × 0.1 m, e = 0.5, bounce threshold 0.5 m/s) dropped 0.5 m onto its static
    // release (case (a)'s owner, top y = 0, half extents 0.2 m in x and z, so the box's footprint lies well inside it), target 6 m/s,
    // 50 J store. Predicted: its four bottom corners give four points of one pair in the landing substep (substep 152, tick 39's
    // substep 0, as case (a)'s sphere), each closing at about 3.1 m/s; one release row in that substep; one occurrence, Paid; the kick
    // symmetric about the box's centre, so the box leaves level (no spin) at 6 m/s, charged m·v_t·(v_t − e·v_approach) = 26.7 J, the
    // store keeping 23.3 J, and the box rises v_t²/2g = 1.83 m above its 0.05 m contact height. Asserted: the setup precondition, at
    // least two contact normal rows closing at or above the work's 0.05 m/s admission speed in the occurrence's substep (the box touches
    // only its owner, so every such row is of that one pair; read through the engine's row hook, since no observable shows how many
    // points one landing closed, testing guidance, setup preconditions); one occurrence over the Run, Paid; the box leaving at its 6 m/s
    // target (within 1 %); the occurrence's debit the charge of that observed launch, m·v_leave·(v_leave − e·v_approach) (within 2 %,
    // the story's charge tolerance, 0.53 J); the store keeping its 50 J less that debit (same tolerance); and the rise v_leave²/2g
    // (within 2 %). Defect: a release on each of the pair's points releases four times in that substep; the four meet one target
    // together, so the box may still leave at 6 m/s and the store still lose about 26.7 J between them, but the occurrence carries one
    // release's debit (ContactWorkReleases.Commit reports one), a quarter of it, 6.7 J, for an even split: the debit misses the 26.7 J
    // charge by 20 J and the store falls 20 J more than the occurrence's debit, each against the 0.53 J tolerance. One declaration
    // order: the box is the only dynamic body and its only pair is with the owner, so the order cannot reach the outcome.
    [Fact]
    public void AFlatBoxLandingOnSeveralPointsOfOnePairReleasesOnce()
    {
        const float mass = 1f, drop = .5f, restitution = .5f, target = 6f, store = 50f, halfHeight = .05f;
        var scene = new LawScene(false);
        var owner = scene.StaticBox(new(0f, -.1f, 0f), new(.2f, .1f, .2f), material: new LawMaterial(1f, Threshold, 0f, 0f));
        var box = scene.Box(new(0f, halfHeight + drop, 0f), new(.1f, halfHeight, .1f), mass,
            new LawMaterial(restitution, Threshold, 0f, 0f), gravity: -Gravity);
        var work = scene.ContactWork(owner, new(BodyTargetKind.AllDynamic, default), target, store, .05f,
            ContactWorkDeclaration.MinimumCooldownPhysicalSteps);
        var (prepare, releases, normals) = Recorded();
        var (hits, heights, speeds, end) = Run(scene.Admit(), box, 150, prepare);
        var (tick, hit) = Assert.Single(hits);
        var landing = (int)hit.EventOrdinal - 1;
        var closing = normals.Count(row => row.Substep == landing && row.Approach >= .05f);
        var leave = KickSpeed((tick, hit), speeds);
        var balance = Balance(end, scene.StoreOf(work));
        var risen = Apex(heights, tick) - halfHeight;
        output.WriteLine($"release rows at substeps [{string.Join(", ", releases.Select(row => row.Substep))}]; closing normal rows in " +
            $"the landing substep {closing}; occurrence {hit.Effect} at tick {tick}, ordinal {hit.EventOrdinal}; approach " +
            $"{hit.ApproachSpeed.Value} m/s; leave {leave} m/s; debit {hit.Debit.Value} J; store {balance} J; rise {risen} m; spin at the " +
            $"end {end[box].Spin} rad/s");
        Assert.True(closing >= 2, $"precondition: {closing} closing normal rows in the landing substep");
        Assert.Equal(ContactWorkEffect.Paid, hit.Effect);
        Assert.Equal(target, leave, .01f * target);
        var charge = mass * leave * (leave - restitution * hit.ApproachSpeed.Value);
        Assert.Equal(charge, hit.Debit.Value, .02f * charge);
        Assert.Equal(store - hit.Debit.Value, balance, .02f * charge);
        var rise = leave * leave / (2f * Gravity);
        Assert.Equal(rise, risen, .02f * rise);
    }

    /// <summary>Case (a)'s sphere (1 kg, e = 0.5, from 0.5 m) dropped onto its static release, target 6 m/s, paid by a shared store of
    /// <paramref name="capacity"/> J holding <paramref name="balance"/> J that nothing charges, over 100 ticks: the first landing at
    /// about tick 39, a 1.57 m/s bounce's apex about 19 ticks later and its next landing about tick 77. Returns the first landing's
    /// occurrence, its rise above contact height after it and the store's balance at the end.</summary>
    private static (ContactWorkOccurrence First, float Rise, float Balance) LandOnStore(float capacity, float balance)
    {
        var scene = new LawScene(false);
        var (ball, owner) = Drop(scene, 0f, 1f, .5f, .5f);
        var store = scene.EnergyStore(owner, capacity, balance);
        scene.ContactWork(owner, new(BodyTargetKind.AllDynamic, default), 6f, 0f, .05f, ContactWorkDeclaration.MinimumCooldownPhysicalSteps,
            store);
        var (hits, heights, _, end) = Run(scene.Admit(), ball, 100);
        var (tick, first) = hits[0];
        return (first, Apex(heights, tick) - .1f, Balance(end, store));
    }

    // A kick whose store fails the payable test is not admitted (Multi-Domain §1, contact work), over a Run. Case (a)'s sphere on a 10 J
    // store holding 10 × 2⁻²⁰ J, below its 10 × 2⁻¹⁸ J minimum payable work: the landing is a Passive occurrence with no debit, the
    // balance ends exactly where it started, and the ball rises on its bounce alone, (e·v_approach)²/2g of its recorded approach, e the
    // pair restitution 0.5 × 1 = 0.5 (the product of the two materials', WorkshopConstraintSolver.cs:66); predicted from the drop, a
    // 3.13 m/s landing, a 1.57 m/s bounce and a 0.125 m rise (failure excluded: f32 dust paying a kick, the occurrence Paid and the store
    // debited; a refused kick that also lost the bounce rises 0 m, so ±0.03 m sits inside half the 0.125 m gap). Its control, the same
    // drop on a full 10 J store paying a partial kick, is the first landing of APartialKickKeepsTheRestAndTheCooldownDecidesTheNextKick.
    [Fact]
    public void AReleaseOnADustStoreAddsNoKick()
    {
        const float restitution = .5f, balance = 10f / 1048576f;
        var (first, rise, end) = LandOnStore(10f, balance);
        var bounce = restitution * first.ApproachSpeed.Value;
        Assert.Equal((ContactWorkEffect.Passive, 0f), (first.Effect, first.Debit.Value));
        Assert.Equal(balance, end);
        Assert.Equal(bounce * bounce / (2f * Gravity), rise, .03f);
    }

    // The inert set ends where f32 rounding does (Multi-Domain §1, inert store; a defined-interface invariant), over a Run of case (a)'s
    // drop on a full store. Capacity 0 and 2⁻¹³² J (whose 2⁻¹⁸ minimum payable work, 2⁻¹⁵⁰ J, rounds to 0, a tie to even) are inert:
    // the landing is a Passive occurrence with no debit and the balance ends unchanged (failure excluded: a store whose minimum payable
    // work rounds to zero, so any balance passes, paying a kick, its occurrence Paid and its balance debited). 2⁻¹³¹ J (minimum payable
    // work 2⁻¹⁴⁹ J, the smallest positive f32) and 2⁻²⁰ J each pay a kick: the landing is Paid and the balance ends below its capacity
    // (failure excluded: a small store refused service, Passive and full). Every row rises on its bounce alone, (e·v_approach)²/2g of its
    // recorded approach with the pair restitution 0.5, predicted 0.125 m (±0.03 m; a refusal that also lost the bounce rises 0 m): these
    // stores buy under 10⁻⁵ m/s, so the occurrence and the balance, not the motion, tell the rows apart.
    [Theory]
    [InlineData(true, 0, false)]
    [InlineData(false, -132, false)]
    [InlineData(false, -131, true)]
    [InlineData(false, -20, true)]
    public void AStoreIsInertExactlyWhenItsMinimumPayableWorkRoundsToZero(bool empty, int exponent, bool kicked)
    {
        const float restitution = .5f;
        var capacity = empty ? 0f : MathF.ScaleB(1f, exponent);
        var (first, rise, end) = LandOnStore(capacity, capacity);
        var bounce = restitution * first.ApproachSpeed.Value;
        Assert.Equal(bounce * bounce / (2f * Gravity), rise, .03f);
        if (kicked)
        {
            Assert.Equal(ContactWorkEffect.Paid, first.Effect);
            Assert.True(end < capacity, $"the store kept its whole {capacity} J");
            return;
        }
        Assert.Equal((ContactWorkEffect.Passive, 0f), (first.Effect, first.Debit.Value));
        Assert.Equal(capacity, end);
    }

    // A store holding less than the charge pays the partial kick and keeps the rest, and the cooldown decides whether the next landing
    // is kicked (epics.md, the partial-kick case; Multi-Domain §1, contact work and drive ledger: a partial kick is the impulse
    // λ_cap = E/(|v_t| + ε_v) its store's balance buys at the target, acting on top of the contacts' own bounce and "charged by the
    // same rule" as a full kick, whose one charge is λ·J·v_after = m_eff·v_t·(v_t − v_bounce)). Derived from that rule, not quoted: a
    // partial kick leaves at v_leave = v_bounce + λ_cap/m_eff instead of v_t, so its charge λ_cap·v_leave is
    // m_eff·v_leave·(v_leave − v_bounce). Asserted as two relations on each kick's observed launch, debit and balance, each within 2 %,
    // the story's charge tolerance:
    // - the impulse relation: debit × v_t ÷ v_leave reads the balance the kick was bought from, so the kick spent λ_cap;
    // - the charge relation: the debit is m·v_leave·(v_leave − e·v_approach) with the recorded approach, so the kick added to the bounce.
    // Case (a), a 10 J store, leaves below its 6 m/s target and the store keeps the rest. Predicted: approach √(2 g × 0.5 m) = 3.13 m/s,
    // v_bounce 1.57 m/s, impulse 10 J ÷ 6 m/s = 1.67 N·s, leave 3.23 m/s, and debit and charge relation both 3.23 × 1.67 = 5.39 J. With a
    // 0.1 s cooldown, under its 0.66 s flight, its next landing (approach the first launch, within 2·g·h) is kicked from the remainder by
    // the same two relations, the impulse relation reading the 4.61 J the store kept. Predicted: v_bounce 1.62 m/s, impulse 4.61 J ÷
    // 6 m/s = 0.77 N·s, leave 2.39 m/s, and debit and charge relation both 2.385 × 0.768 ≈ 1.83 J. The store ends at its 10 J less the two
    // debits (2.78 J). Each kick's speed is the committed speed of its tick plus the gravity of the substeps after it. With a 1 s
    // cooldown the next landing falls inside it: no occurrence, and the store keeps its 10 J less the one debit.
    // Failures excluded:
    // - a part-paid launch higher or lower than its balance buys: a kick taking the whole 10 J reads 10 × 6 ÷ 3.2 ≈ 18.6 J, one buying
    //   half reads 5 J;
    // - a kick that replaces the bounce instead of adding to it, which spends λ_cap and so passes the impulse relation: it leaves at
    //   λ_cap ÷ m = 1.67 m/s, debited 2.78 J against a charge relation of 0.17 J;
    // - a payable test refusing the payable 10 J store (the control of AReleaseOnADustStoreAddsNoKick): a Passive landing with no debit,
    //   leaving at its bounce, failing the impulse relation (0 against 10 J);
    // - a remainder lost, or a kick paid inside its cooldown.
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
        var firstLeave = KickSpeed(hits[0], speeds);
        var firstDebit = hits[0].Occurrence.Debit.Value;
        var balance = Balance(end, scene.StoreOf(work));
        output.WriteLine($"first: leave {firstLeave} m/s, debit {firstDebit} J; {hits.Count} occurrences; store {balance} J");
        Assert.True(firstLeave < .9f * target, $"the 10 J store launched the ball at {firstLeave} m/s, not partially");
        Assert.Equal(store, firstDebit * target / firstLeave, .02f * store);
        var firstCharge = mass * firstLeave * (firstLeave - restitution * hits[0].Occurrence.ApproachSpeed.Value);
        output.WriteLine($"first: charge relation {firstCharge} J at approach {hits[0].Occurrence.ApproachSpeed.Value} m/s");
        Assert.Equal(firstCharge, firstDebit, .02f * firstCharge);
        if (!kickedAgain)
        {
            Assert.Single(hits);
            Assert.Equal(store - firstDebit, balance, .02f * firstDebit);
            return;
        }
        Assert.Equal(2, hits.Count);
        // The ballistic return arrives at the launch speed; each recorded approach is taken at its closing substep's start, before that
        // substep's gravity (Physics Core §5.6 item 4), so the first launch and the second approach each sit up to g·h below the
        // analytic value: within 2·g·h.
        Assert.Equal(firstLeave, hits[1].Occurrence.ApproachSpeed.Value, 2f * Gravity * Step);
        var secondLeave = KickSpeed(hits[1], speeds);
        var secondDebit = hits[1].Occurrence.Debit.Value;
        output.WriteLine($"second: leave {secondLeave} m/s, debit {secondDebit} J");
        Assert.Equal(store - firstDebit, secondDebit * target / secondLeave, .02f * (store - firstDebit));
        var secondCharge = mass * secondLeave * (secondLeave - restitution * hits[1].Occurrence.ApproachSpeed.Value);
        output.WriteLine($"second: charge relation {secondCharge} J at approach {hits[1].Occurrence.ApproachSpeed.Value} m/s");
        Assert.Equal(secondCharge, secondDebit, .02f * secondCharge);
        Assert.Equal(store - firstDebit - secondDebit, balance, .02f * (firstDebit + secondDebit));
    }

    // Two releases on one 20 J store, target 6 m/s, landed on by a 1 kg and a 2 kg sphere (e = 0.5) on separate static owners 1 m apart,
    // so in different islands and restitution groups; the store's split is resolved once for both (Multi-Domain §1, drive ledger), and
    // only among the releases that close in the substep (a release offered on a point inside its speculative margin that carries no
    // Relax impulse expires and claims nothing, SubstepPasses.AdmitKick). Each kick is checked by the two relations of
    // APartialKickKeepsTheRestAndTheCooldownDecidesTheNextKick, within 2 %, the story's charge tolerance: the charge relation, debit =
    // m·v_leave·(v_leave − e·v_approach) with its recorded approach (the kick added to the bounce), and the impulse relation, debit ×
    // v_t ÷ v_leave the balance its kick was bought from; and the store ends at its 20 J less the two debits (within 2 % of their sum).
    // - Simultaneous: both dropped 0.5 m, so both close in substep 152 (tick 39's substep 0). The balance is split by demand, 1 : 2,
    //   so both leave at 1.57 + 20 J ÷ 6 m/s ÷ 3 kg = 2.68 m/s and the store falls 8.92 J. Asserted: the two leave speeds equal (within
    //   2 % of 2.68 m/s, 0.054 m/s) and the two kicks bought from the whole 20 J between them (impulse relations summed, within 0.4 J).
    //   Failure excluded: a shared store paying two islands' launches as if each had it alone, 4.90 and 3.23 m/s (a 1.67 m/s gap), the
    //   two impulse relations summing to 40 J.
    // - Delayed: the 1 kg sphere dropped 0.503658 m. Its drop before 0-based substep n is g·h²·n(n + 1)/2, so substep 152 opens 8.56 mm
    //   above its owner, inside the narrowphase margin that generates its point, 4 mm + 3.107 m/s · h = 10.47 mm, closing at about
    //   3.1 m/s, above the 0.05 m/s admission speed (so the release is offered on it), and beyond the s_slop + 3.13 m/s · h ≈ 6.7 mm it
    //   closes in a substep (no impulse); substep 153 opens 2.05 mm above it and lands (substep 151 opens 15.0 mm above it, outside its
    //   margin). Asserted first, the setup preconditions, read through the engine's row hook because no observable shows an offer that
    //   expired (testing guidance, setup preconditions): a release row on the 1 kg sphere's pair in the 2 kg sphere's landing substep,
    //   and the 1 kg sphere's occurrence later than the 2 kg sphere's. Predicted: the 2 kg sphere's kick, Paid at ordinal 153, has the
    //   whole balance as its share, λ_cap = 20 J ÷ 6 m/s = 3.33 N·s, so it leaves at 1.57 + 3.33 ÷ 2 = 3.23 m/s, charged 10.8 J, its
    //   impulse relation reading 20 J (within 0.4 J), leaving 9.22 J; the 1 kg sphere's, Paid at ordinal 154, is bought from that
    //   remainder, λ_cap = 9.22 ÷ 6 = 1.54 N·s, leaving at about 3.10 m/s, charged 4.77 J, its impulse relation reading 20 J less the
    //   2 kg sphere's debit (within 2 % of it, 0.18 J); the store ends at about 4.45 J. Failure excluded: a release that never closed
    //   claiming its demand share of the substep's split, which short-changes the 2 kg sphere to 2.22 N·s, leaving at 2.68 m/s, debited
    //   5.95 J, its impulse relation reading 13.3 J against 20 ± 0.4 J.
    // Run in forward and reverse declaration order (epics :4651): the two releases share one store, so their order could reach its
    // split. Forward, the 1 kg sphere's owner and sphere are declared before the 2 kg sphere's, and the 1 kg sphere's work, declared
    // first, creates the store the other shares; reversed, the 2 kg sphere's bodies and then its work come first, its work creating the
    // store. Predicted: the same readings in both orders (failure excluded: a split that follows declaration order, such as the first
    // declared release taking the whole balance).
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void TwoReleasesOnOneStoreSplitItsBalanceAmongTheReleasesThatClose(bool delayed, bool reversed)
    {
        const float restitution = .5f, target = 6f, store = 20f;
        var scene = new LawScene(false);
        GpuBodyId light = default, lightOwner = default, heavy = default, heavyOwner = default;
        LawScene.InOrder(reversed,
            () => (light, lightOwner) = Drop(scene, 0f, 1f, delayed ? .503658f : .5f, restitution),
            () => (heavy, heavyOwner) = Drop(scene, 1f, 2f, .5f, restitution));
        EnergyStoreId? shared = null;
        void Work(GpuBodyId owner, GpuBodyId ball)
        {
            var work = scene.ContactWork(owner, new(BodyTargetKind.NamedBody, ball), target, store, .05f,
                ContactWorkDeclaration.MinimumCooldownPhysicalSteps, shared);
            shared ??= scene.StoreOf(work);
        }
        LawScene.InOrder(reversed, () => Work(lightOwner, light), () => Work(heavyOwner, heavy));
        var world = scene.Admit();
        var (prepare, releases, _) = Recorded();
        (GpuBodyId Body, float Mass)[] balls = [(light, 1f), (heavy, 2f)];
        var speeds = new[] { new List<float>(), new List<float>() };
        var hits = new[] { new List<(int Tick, ContactWorkOccurrence Occurrence)>(), new List<(int Tick, ContactWorkOccurrence Occurrence)>() };
        var seen = new HashSet<(ulong, uint)>();
        // 60 ticks: both landings at tick 39; neither sphere lands again before tick 100.
        var end = world.Step(60, (tick, state) =>
        {
            for (var i = 0; i < balls.Length; i++) speeds[i].Add(state[balls[i].Body].Velocity.Y);
            foreach (var (key, occurrence) in state.Interactions.Works)
                if (occurrence.Sequence != 0 && seen.Add((key.Target.Value, occurrence.Sequence)))
                    hits[key.Target == light ? 0 : 1].Add((tick, occurrence));
        }, prepare: prepare);
        var kicks = new (int Tick, ContactWorkOccurrence Occurrence, float Leave, float Bought)[2];
        for (var i = 0; i < balls.Length; i++)
        {
            var hit = Assert.Single(hits[i]);
            var leave = KickSpeed(hit, speeds[i]);
            kicks[i] = (hit.Tick, hit.Occurrence, leave, hit.Occurrence.Debit.Value * target / leave);
        }
        var balance = Assert.Single(PhysicsGpuAbi.ReadEnergyStores(end.World)).Energy.Value;
        var lightPair = PairOf(scene, world, lightOwner, light);
        var heavyLanding = (int)kicks[1].Occurrence.EventOrdinal - 1;
        output.WriteLine($"{(delayed ? "delayed" : "simultaneous")}{(reversed ? ", reversed" : "")}: " + string.Join("; ", kicks.Select((kick, i) =>
            $"{balls[i].Mass} kg {kick.Occurrence.Effect} at ordinal {kick.Occurrence.EventOrdinal}, approach " +
            $"{kick.Occurrence.ApproachSpeed.Value} m/s, leave {kick.Leave} m/s, debit {kick.Occurrence.Debit.Value} J, bought from " +
            $"{kick.Bought} J")) + $"; 1 kg release rows at substeps [{string.Join(", ", releases.Where(row => row.Pair == lightPair)
                .Select(row => row.Substep))}]; store {balance} J");
        if (delayed)
        {
            Assert.True(releases.Exists(row => row.Substep == heavyLanding && row.Pair == lightPair),
                "precondition: the 1 kg sphere's release was not offered in the 2 kg sphere's landing substep");
            Assert.True(kicks[0].Occurrence.EventOrdinal > kicks[1].Occurrence.EventOrdinal,
                "precondition: the 1 kg sphere's kick is not later than the 2 kg sphere's");
        }
        else
            Assert.True(kicks[0].Occurrence.EventOrdinal == kicks[1].Occurrence.EventOrdinal,
                "precondition: the two spheres were not kicked in one substep");
        var debits = 0f;
        for (var i = 0; i < balls.Length; i++)
        {
            var (_, occurrence, leave, _) = kicks[i];
            Assert.Equal(ContactWorkEffect.Paid, occurrence.Effect);
            var charge = balls[i].Mass * leave * (leave - restitution * occurrence.ApproachSpeed.Value);
            Assert.Equal(charge, occurrence.Debit.Value, .02f * charge);
            debits += occurrence.Debit.Value;
        }
        Assert.Equal(store - debits, balance, .02f * debits);
        if (!delayed)
        {
            Assert.Equal(kicks[1].Leave, kicks[0].Leave, .02f * kicks[1].Leave);
            Assert.Equal(store, kicks[0].Bought + kicks[1].Bought, .02f * store);
            return;
        }
        Assert.Equal(store, kicks[1].Bought, .02f * store);
        var remainder = store - kicks[1].Occurrence.Debit.Value;
        Assert.Equal(remainder, kicks[0].Bought, .02f * remainder);
    }

    // Two works on one static owner whose targets overlap (one admits every dynamic body, the other names the ball), each on its own
    // store, target 6 m/s: each work releases at most once per target per tick, independently, so the landing is an occurrence of both
    // (Multi-Domain §1, contact work). Their two release rows share the landing's normal rows, so the Kick pass meets the one target
    // together, the ball (1 kg dropped 0.5 m, e = 0.5) leaving at the higher target. Two releases on one owner–target pair in one
    // substep split the kick in proportion to their caps λ_cap = E ÷ (v_t + ε_v) (Multi-Domain §1, contact work), so each spends the same
    // fraction of its cap. Asserted as relations on the observed launch, not as recomputed shares (testing guidance rule 3), each the
    // same in both declaration orders:
    // - both occurrences in one tick; the ball leaving at 6 m/s (within 1 %) and rising v_t²/2g = 1.83 m (within 2 %, as the single
    //   release);
    // - conservation: the two debits sum to the charge of that observed launch, m·v_leave·(v_leave − e·v_approach) with its recorded
    //   approach (within 2 %, the story's charge tolerance; predicted 26.6 J), and each store falls by its own occurrence's debit (within
    //   2 % of that debit, so a store never debited for its occurrence, even the 2 J store's 1.02 J, fails);
    // - the split: each work's impulse, its debit ÷ v_leave (its charge is λ·J·v_after, J·v_after the observed launch), over its cap
    //   E ÷ v_t from its declared balance and target (ε_v = 10⁻⁴ m/s, Solver Annex, is 0.002 % of v_t and dropped), the two fractions
    //   within 2 % of each other.
    // Predicted (impulse 26.6 J ÷ 6 m/s = 4.43 N·s in all): two full 50 J stores at 6 m/s, caps 8.33 N·s each, 13.3 J each (fraction
    // 0.27); the second store 2 J, caps 8.33 and 0.33 N·s, 25.6 J and 1.02 J (fraction 0.51 each); the second work's target 4 m/s on
    // 50 J, caps 8.33 and 12.5 N·s, 10.6 J and 16.0 J (fraction 0.21 each). Failures excluded: the second work on an owner never
    // releasing because the first covered the contact (1 occurrence); two works each launching as if alone (about 53 J against the
    // 26.6 J charge); the split following the solve's rank order, one work paying the whole kick (fractions 0.53 and 0 with two 50 J
    // stores; 1.0 and 0.49, or 0.53 and 0, with the 2 J store, which depending on declaration order); and an equal split whatever the
    // caps, or one by the balances E (fractions 0.27 and 0.18 with the 4 m/s target, apart by 33 % of the larger). The nearest, 33 %,
    // puts 2 % inside half of it.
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
            ContactWorkDeclaration.MinimumCooldownPhysicalSteps), each.Store, each.Target)).ToArray();
        var occurrences = new Dictionary<GpuContactWorkId, (int Tick, ContactWorkOccurrence Occurrence)>();
        var heights = new List<float>(); var speeds = new List<float>();
        var end = scene.Admit().Step(150, (tick, state) =>
        {
            heights.Add(state[ball].Position.Y);
            speeds.Add(state[ball].Velocity.Y);
            foreach (var (key, occurrence) in state.Interactions.Works)
                if (occurrence.Sequence == 1) occurrences.TryAdd(key.Policy, (tick, occurrence));
        });
        Assert.Equal(2, occurrences.Count);
        var (tick, landing) = occurrences.Values.First();
        Assert.Equal(tick, occurrences.Values.Last().Tick);
        var leave = KickSpeed((tick, landing), speeds);
        var stores = PhysicsGpuAbi.ReadEnergyStores(end.World);
        var debits = works.Select(each => occurrences[each.Work].Occurrence.Debit.Value).ToArray();
        var spent = works.Select(each => each.Store - stores.Single(value => value.Id == scene.StoreOf(each.Work)).Energy.Value).ToArray();
        var fractions = works.Select((each, i) => debits[i] / leave / (each.Store / each.Target)).ToArray();
        var charge = mass * leave * (leave - restitution * landing.ApproachSpeed.Value);
        output.WriteLine($"leave {leave} m/s at approach {landing.ApproachSpeed.Value} m/s, charge {charge} J; " + string.Join("; ",
            works.Select((each, i) => $"{each.Store} J at {each.Target} m/s: debit {debits[i]} J, spent {spent[i]} J, fraction {fractions[i]}")));
        Assert.Equal(target, leave, .01f * target);
        Assert.Equal(charge, debits.Sum(), .02f * charge);
        for (var i = 0; i < works.Length; i++) Assert.Equal(debits[i], spent[i], .02f * debits[i]);
        Assert.Equal(fractions[0], fractions[1], .02f * MathF.Max(fractions[0], fractions[1]));
        var rise = target * target / (2f * Gravity);
        Assert.Equal(rise, Apex(heights, tick) - .1f, .02f * rise);
    }

    // Two owners kicking one target (Multi-Domain §1, contact work: kicks from different owners on one target each keep their own). A
    // 1 kg ball dropped 0.5 m (e = 0.5) into a groove of two static owners whose faces meet at 90° (normals (±1, 1)/√2, μ = 0), each
    // owner's work naming the ball, target 6 m/s, on its own store, 50 J and 40 J. The ball lands on both faces in one substep, and each
    // release's row lists only its own owner's normal row, so the Kick pass meets both targets: v·n = 6 m/s on each face, the ball
    // leaving straight up at 6 m/s ÷ cos 45° = 8.49 m/s, each release's impulse λ = m·(8.49 m/s − v_bounce) ÷ (2 cos 45°) = 4.89 N·s
    // (v_bounce = e·√(2gh) = 1.57 m/s, the bounce off both faces), under both caps (8.33 and 6.67 N·s), and each store charged its own
    // λ·J·v_after = λ·v_t = 29.4 J (within 2 %, the story's charge tolerance), in its store and its occurrence, so the total charge is the
    // two releases' delivered work, 58.7 J; the ball rises (8.49 m/s)²/2g = 3.67 m (within 2 %). Failure excluded: the two kicks split
    // as if they shared one owner–target pair, by their caps 5 : 4, 32.6 J and 26.1 J, the wrong store paying the larger part; or one
    // owner's kick lost, a lower launch. Run in forward and reverse declaration order (epics :4651): the two releases act on one ball in
    // one substep, so they share its restitution group and the order could reach their impulses. Reversed, the right face is declared
    // before the left and its work first; predicted the same readings in both orders (failure excluded: one release's impulse
    // depending on which is solved first, the first-declared store paying more).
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
        LawScene.InOrder(reversed, () => left = Face(1f), () => right = Face(-1f));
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

    // A release belongs to its owner body, not to one of its colliders (Multi-Domain §1, contact work; the coordinator's C2f ruling 2):
    // a part is one body and the player sees the launcher, not its collider decomposition, so a collider beside the one the ball lands
    // on must not swallow the kick. The owner is a frictionless wall box, declared first and so first in the canonical pair order, standing
    // on a floor box, its second collider, whose top is y = 0. The ball drops 0.5 m drifting toward the wall at 0.2 m/s and lands on the
    // floor 3 mm short of it. Before the landing the release is offered and expires: in every substep in which the wall's point lies
    // inside the narrowphase margin that generates it, 4 mm + |v|·h (WorkshopPhysicsEngine.cs:1033), about 10.5 mm at the landing's
    // 3.14 m/s, which the ball's approach to the wall at 0.42 mm a substep toward its 3 mm landing clearance gives for over a dozen
    // substeps, that point closes at 0.2 m/s, above the 0.05 m/s admission speed, so L1 offers the release on it; but no contact between
    // the owner and the ball has closed in that substep (the wall's gap is still at least 3 mm; the floor's point, once generated, is
    // still farther than the s_slop + 3.13 m/s · h ≈ 6.7 mm it closes in a substep), so none carries a Relax impulse, the release
    // expires (SubstepPasses.cs:182, its caller masking the row at :140), charges nothing and starts no occurrence
    // (ContactWorkReleases.Commit marks only a pair whose point carried impulse); that such an expired offer leaves the pair's
    // once-a-tick release free within its tick is observed by AReleaseWhoseContactCarriedNoImpulseFiresAgainInTheSameTick. In the
    // landing substep the floor's point carries the impulse, so the release is admitted on it, though the wall's point is still open.
    // (Two overlapping boxes cannot stage it: L3 removes a recessed box's top face as an internal feature.) Case (a) of the release
    // cases (1 kg, e = 0.5, from 0.5 m, target 6 m/s, 50 J store): asserted first, the precondition that at least one release row was
    // offered in a substep before the occurrence's (read through the engine's row hook; predicted over a dozen); then the kick fires
    // once and reports the floor collider, leaves at its 6 m/s target (within 1 %), is debited the charge of that observed launch,
    // m·v_leave·(v_leave − e·v_approach) with its recorded approach (Multi-Domain §1, contact work: the one charge λ·J·v_after is
    // m_eff·v_t·(v_t − v_bounce); within 2 %, the story's charge tolerance; predicted 26.5 J),
    // leaves the store its balance less that one debit (same tolerance) and lifts the ball v_t²/2g = 1.83 m (within 2 %). Failures
    // excluded: a kick charged twice, once per collider (53 J); a release whose contacts had not closed paying a kick or starting
    // an occurrence before the landing (a second occurrence, or one on the wall's collider, the store debited more than one launch, the
    // ball launched off the wall); a launcher that only bounces the ball. The frictionless wall the rising ball then meets pushes it
    // only along x, and inside the work's 0.5 s cooldown. Its control, a release whose owner the ball never touches, is the OtherOwner
    // row of the static-owner Theory above. One declaration order: the ball is the only dynamic body, and its slot changes neither the
    // order of the owner's two colliders in the pair order nor any split (one release on one store), so the order cannot reach the
    // outcome.
    [Fact]
    public void AReleaseFiresWhenTheOwnersSecondColliderCarriesTheLanding()
    {
        const float mass = 1f, drop = .5f, restitution = .5f, target = 6f, store = 50f, drift = .2f, clearance = .003f;
        var scene = new LawScene(false);
        // The wall's face: the ball's centre at landing, drift · √(2·drop/g) along x, plus its radius and the clearance.
        var face = drift * MathF.Sqrt(2f * drop / Gravity) + .1f + clearance;
        var wall = new Vector3(face + .05f, .15f, 0f);
        var owner = scene.StaticBox(wall, new(.05f, .15f, .3f), material: new LawMaterial(1f, Threshold, 0f, 0f));
        var floor = scene.ChildCollider(owner, ColliderShapeKind.Box, new Vector3(0f, -.1f, 0f) - wall, 0f, new(.3f, .1f, .3f));
        var ball = scene.Sphere(new(0f, .1f + drop, 0f), .1f, mass, new LawMaterial(restitution, Threshold, 0f, 0f),
            new(drift, 0f, 0f), Vector3.Zero, 0f, -Gravity);
        var work = scene.ContactWork(owner, new(BodyTargetKind.AllDynamic, default), target, store, .05f,
            (uint)MathF.Round(.5f / Step));
        var world = scene.Admit();
        // 150 ticks: the landing at about tick 39 and the kick's apex 0.61 s (73 ticks) later, before the ball returns (1.22 s of flight).
        var (prepare, releases, _) = Recorded();
        var (hits, heights, speeds, end) = Run(world, ball, 150, prepare);
        var balance = Balance(end, scene.StoreOf(work));
        output.WriteLine($"release rows at substeps [{string.Join(", ", releases.Select(row => row.Substep))}]; occurrences " +
            $"[{string.Join(", ", hits.Select(each => $"{each.Occurrence.Effect} at tick {each.Tick}, ordinal {each.Occurrence.EventOrdinal}, " +
                $"debit {each.Occurrence.Debit.Value} J"))}]; store {balance} J");
        var (tick, hit) = Assert.Single(hits);
        Assert.True(releases.Exists(row => row.Substep < (int)hit.EventOrdinal - 1),
            "precondition: no release offered in a substep before the landing's");
        Assert.Equal((ContactWorkEffect.Paid, world.Scene.Layout.GetColliderSlot(floor)), (hit.Effect, (int)hit.Collider.Value));
        var leave = KickSpeed((tick, hit), speeds);
        Assert.Equal(target, leave, .01f * target);
        var charge = mass * leave * (leave - restitution * hit.ApproachSpeed.Value);
        Assert.Equal(charge, hit.Debit.Value, .02f * charge);
        Assert.Equal(store - hit.Debit.Value, balance, .02f * charge);
        var rise = target * target / (2f * Gravity);
        Assert.Equal(rise, Apex(heights, tick) - .1f, .02f * rise);
    }
}
