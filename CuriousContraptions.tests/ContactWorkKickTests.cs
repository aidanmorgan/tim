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

    /// <summary>ε_v = 10⁻⁴ m/s, the drive residual of a release's cap λ_cap = E ÷ (v_t + ε_v) (Multi-Domain §1, drive ledger; Physics
    /// Core, Solver Annex box rows).</summary>
    private const float DriveResidual = 1e-4f;

    private static float Bounce(float drop, float restitution) => restitution * MathF.Sqrt(2f * Gravity * drop);

    // ---------- Run cases: drops onto a static release over a Run (gravity 9.81 m/s², no drag) ----------

    /// <summary>One sphere of radius 0.1 m dropped from rest <paramref name="drop"/> m onto its own static release (a box whose top is
    /// at y = 0, <paramref name="x"/> m along x; pair restitution <paramref name="restitution"/>, pair bounce threshold 0.5 m/s), the
    /// owner declared first, or the ball first when <paramref name="ballFirst"/> (the reversed body declaration order).</summary>
    private static (GpuBodyId Ball, GpuBodyId Owner) Drop(LawScene scene, float x, float mass, float drop, float restitution,
        bool ballFirst = false)
    {
        GpuBodyId Ball() => scene.Sphere(new(x, .1f + drop, 0f), .1f, mass, new LawMaterial(restitution, Threshold, 0f, 0f), Vector3.Zero,
            Vector3.Zero, 0f, -Gravity);
        var ball = ballFirst ? Ball() : default;
        var owner = scene.StaticBox(new(x, -.1f, 0f), new(.2f, .1f, .2f), material: new LawMaterial(1f, Threshold, 0f, 0f));
        if (!ballFirst) ball = Ball();
        return (ball, owner);
    }

    /// <summary>An engine whose row hook records, for each row substep of the Run it steps (counted from 0 over the Run, so substep s
    /// lies in tick s/4 + 1, a tick holding four substeps, and its events carry ordinal s + 1), the substep of every
    /// <c>ContactWork</c> release row assembled and every contact normal row's substep, collider pair and approach speed.</summary>
    private static (WorkshopPhysicsEngine Engine, List<int> Releases, List<(int Substep, ulong Pair, float Approach)> Normals) Recorded()
    {
        var engine = new WorkshopPhysicsEngine();
        var releases = new List<int>();
        var normals = new List<(int, ulong, float)>();
        var substep = 0;
        engine.RowAssembled = (_, table, _) =>
        {
            for (var r = 0; r < table.Count; r++)
            {
                if (table.Key[r].Family == RowFamily.ContactWorkRelease) releases.Add(substep);
                else if (table.Key[r].Family == RowFamily.ContactNormal) normals.Add((substep, table.Key[r].Pair, table.Approach[r]));
            }
            substep++;
        };
        return (engine, releases, normals);
    }

    /// <summary>Each contact occurrence of a Run, once, with the tick it was committed in; the ball's height and vertical speed every
    /// tick. <paramref name="engine"/>, when given, is the engine the Run steps; <paramref name="velocities"/>, when given, receives the
    /// ball's committed velocity every tick.</summary>
    private static (List<(int Tick, ContactWorkOccurrence Occurrence)> Hits, List<float> Heights, List<float> Speeds, LawState End) Run(
        LawWorld world, GpuBodyId ball, int ticks, WorkshopPhysicsEngine? engine = null, List<Vector3>? velocities = null)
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
        }, engine: engine);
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

    // A release only adds speed (Multi-Domain §1, contact work: a release's demand is v_t·m_eff·max(0, v_t − v_bounce), so a contact
    // already bouncing faster than its target takes no share of its store's balance and gets the cap λ_cap = 0,
    // BudgetResolver.ResolveKicks; the row adds no impulse, L8 charges λ·J·v_after = 0, and an occurrence with no debit is Passive,
    // WorkshopPhysicsEngine.RowLedger.cs:141). A 1 kg sphere of pair restitution 1 × 1 = 1 dropped 0.5 m onto its release, target
    // 2 m/s, 50 J store: predicted, it lands at √(2g × 0.5 m) = 3.13 m/s and bounces at 3.13 m/s, above the target (asserted first, the
    // precondition, from its recorded approach); over 150 ticks it lands twice (about ticks 39 and 116), each landing a Passive
    // occurrence with a debit of exactly 0, the store ends at exactly 50 J, and the ball leaves its first landing at its bounce,
    // e·v_approach (within 0.1 m/s). Failures excluded: a launcher slowing a ball to its target, leaving at 2 m/s, so 0.1 m/s sits well
    // inside half the 1.13 m/s gap; one adding its kick on top of the bounce, 5.13 m/s; and one charging for a kick it did not give, a
    // Paid occurrence and a debited store. Both body declaration orders (the prediction depends only on the geometry).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AReleaseNeverSlowsAContactAlreadyLeavingFasterThanItsTarget(bool ballFirst)
    {
        const float mass = 1f, drop = .5f, restitution = 1f, target = 2f, store = 50f;
        var scene = new LawScene(false);
        var (ball, owner) = Drop(scene, 0f, mass, drop, restitution, ballFirst);
        var work = scene.ContactWork(owner, new(BodyTargetKind.AllDynamic, default), target, store, .05f,
            ContactWorkDeclaration.MinimumCooldownPhysicalSteps);
        var (hits, _, speeds, end) = Run(scene.Admit(), ball, 150);
        Assert.NotEmpty(hits);
        var bounce = restitution * hits[0].Occurrence.ApproachSpeed.Value;
        var balance = Assert.Single(PhysicsGpuAbi.ReadEnergyStores(end.World), value => value.Id == scene.StoreOf(work)).Energy.Value;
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
    // Predicted, in both body declaration orders (the prediction depends only on the geometry): release rows in substeps 153 and 154
    // only; one occurrence, Paid at tick 39, event ordinal 4 · 38 + 2 + 1 = 155; the ball leaving at its 6 m/s target, charged
    // m·v_t·(v_t − v_bounce) = 26.5 J, and rising v_t²/2g = 1.83 m. Asserted as behaviour, not as those substeps: first the setup
    // preconditions, read through the engine's row hook because no observable shows an offer that expired (testing guidance, setup
    // preconditions): at least two release rows, every one in the occurrence's tick, at least one in a substep before the landing's
    // (a zero-impulse offer shares the landing's tick); then one occurrence, Paid; the ball leaving at its declared 6 m/s target (within
    // 1 %); the debit the charge of that observed launch, m·v_leave·(v_leave − e·v_approach) with its recorded approach (within 1 %, as
    // case (a)); and the rise v_leave²/2g of that leave speed (within 2 %). Defects: a pair taken by the substep-153 offer leaves the
    // ball its 1.58 m/s bounce at the landing (no Paid occurrence, leave 1.58 against 6 ± 0.06 m/s, a 0.13 m rise against 1.83 m); an
    // occurrence committed for the zero-impulse substep reads Passive, not Paid.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AReleaseWhoseContactCarriedNoImpulseFiresAgainInTheSameTick(bool ballFirst)
    {
        const float mass = 1f, drop = .51017f, restitution = .5f, target = 6f;
        var scene = new LawScene(false);
        var (ball, owner) = Drop(scene, 0f, mass, drop, restitution, ballFirst);
        scene.ContactWork(owner, new(BodyTargetKind.AllDynamic, default), target, 50f, .05f, ContactWorkDeclaration.MinimumCooldownPhysicalSteps);
        var (engine, releaseSubsteps, _) = Recorded();
        var (hits, heights, speeds, _) = Run(scene.Admit(), ball, 150, engine);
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
    // carries impulse and turns the ball back, to between −0.5 and −1.0 m/s (whether it bounces in that substep or the next). Asserted, in
    // both body declaration orders: the setup preconditions, a contact normal row of the wall–ball pair closing at or above the work's
    // 0.05 m/s admission speed in a substep of the occurrence's tick after its landing substep (where the reader is offered the pair
    // again; read through the engine's row hook, since no observable shows that offer, testing guidance, setup preconditions), and the
    // ball's committed x speed at the end of that tick below half its 2 m/s drift (the wall carried impulse in that tick); then one
    // occurrence over the Run, Paid; the ball leaving at its 6 m/s target (within 1 %); the debit the charge of that observed launch,
    // m·v_leave·(v_leave − e·v_approach) (within 2 %, the story's charge tolerance); the store keeping its 100 J less that one debit
    // (same tolerance, 0.53 J); and the ball's x speed at most its 2 m/s drift (a passive frictionless wall adds no speed). Defect: a
    // pair released again after its contact carried impulse is admitted at substep 153 by the wall's impulse, which kicks the ball off
    // the wall toward 6 m/s and charges about m·6·(6 − 0.5 × 2) = 30 J more: the store near 43 J against 73.3 J (gap 30 J against
    // 0.53 J), and the ball leaving the wall at about 6 m/s against the 2 m/s bound (the bound 1 m/s above the predicted ≤ 1 m/s, inside
    // half the 5 m/s gap).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APairReleasesOncePerTickThoughItsKickedTargetClosesOnTheOwnerAgain(bool ballFirst)
    {
        const float mass = 1f, drop = .5f, restitution = .5f, target = 6f, store = 100f, drift = 2f, clearance = .002f;
        var scene = new LawScene(false);
        GpuBodyId Ball() => scene.Sphere(new(-drift * 153f * Step, .1f + drop, 0f), .1f, mass, new LawMaterial(restitution, Threshold, 0f, 0f),
            new(drift, 0f, 0f), Vector3.Zero, 0f, -Gravity);
        var ball = ballFirst ? Ball() : default;
        var wall = new Vector3(.1f + clearance + .05f, .15f, 0f);
        var owner = scene.StaticBox(wall, new(.05f, .15f, .3f), material: new LawMaterial(1f, Threshold, 0f, 0f));
        scene.ChildCollider(owner, ColliderShapeKind.Box, new Vector3(0f, -.1f, 0f) - wall, 0f, new(.3f, .1f, .3f));
        if (!ballFirst) ball = Ball();
        var work = scene.ContactWork(owner, new(BodyTargetKind.AllDynamic, default), target, store, .05f, (uint)MathF.Round(.5f / Step));
        var world = scene.Admit();
        var (engine, releases, normals) = Recorded();
        var velocities = new List<Vector3>();
        var (hits, _, speeds, end) = Run(world, ball, 60, engine, velocities);
        var (tick, hit) = Assert.Single(hits);
        var landing = (int)hit.EventOrdinal - 1;
        var layout = world.Scene.Layout;
        var wallPair = CanonicalRowOrder.Pair((uint)layout.GetColliderSlot(scene.ColliderOf(owner)),
            (uint)layout.GetColliderSlot(scene.ColliderOf(ball)));
        var reclosing = normals.Where(row => row.Pair == wallPair && row.Substep > landing && row.Substep / 4 + 1 == tick).ToArray();
        var after = velocities[tick - 1].X;
        var leave = KickSpeed((tick, hit), speeds);
        var balance = Assert.Single(PhysicsGpuAbi.ReadEnergyStores(end.World), value => value.Id == scene.StoreOf(work)).Energy.Value;
        output.WriteLine($"release rows at substeps [{string.Join(", ", releases)}]; occurrence {hit.Effect} at tick {tick}, ordinal " +
            $"{hit.EventOrdinal}; wall rows after the landing in its tick " +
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
    // store keeping 23.3 J, and the box rises v_t²/2g = 1.83 m above its 0.05 m contact height. Asserted, in both body declaration
    // orders: the setup precondition, at least two contact normal rows closing at or above the work's 0.05 m/s admission speed in the
    // occurrence's substep (the box touches only its owner, so every such row is of that one pair; read through the engine's row hook,
    // since no observable shows how many points one landing closed, testing guidance, setup preconditions); one occurrence over the
    // Run, Paid; the box leaving at its 6 m/s target (within 1 %); the occurrence's debit the charge of that observed launch,
    // m·v_leave·(v_leave − e·v_approach) (within 2 %, the story's charge tolerance, 0.53 J); the store keeping its 50 J less that debit
    // (same tolerance); and the rise v_leave²/2g (within 2 %). Defect: a release on each of the pair's points releases four times in
    // that substep; the four meet one target together, so the box may still leave at 6 m/s and the store still lose about 26.7 J
    // between them, but the occurrence carries one release's debit (ContactWorkReleases.Commit reports one), a quarter of it, 6.7 J,
    // for an even split: the debit misses the 26.7 J charge by 20 J and the store falls 20 J more than the occurrence's debit, each
    // against the 0.53 J tolerance.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFlatBoxLandingOnSeveralPointsOfOnePairReleasesOnce(bool boxFirst)
    {
        const float mass = 1f, drop = .5f, restitution = .5f, target = 6f, store = 50f, halfHeight = .05f;
        var scene = new LawScene(false);
        GpuBodyId Box() => scene.Box(new(0f, halfHeight + drop, 0f), new(.1f, halfHeight, .1f), mass,
            new LawMaterial(restitution, Threshold, 0f, 0f), gravity: -Gravity);
        var box = boxFirst ? Box() : default;
        var owner = scene.StaticBox(new(0f, -.1f, 0f), new(.2f, .1f, .2f), material: new LawMaterial(1f, Threshold, 0f, 0f));
        if (!boxFirst) box = Box();
        var work = scene.ContactWork(owner, new(BodyTargetKind.AllDynamic, default), target, store, .05f,
            ContactWorkDeclaration.MinimumCooldownPhysicalSteps);
        var (engine, releases, normals) = Recorded();
        var (hits, heights, speeds, end) = Run(scene.Admit(), box, 150, engine);
        var (tick, hit) = Assert.Single(hits);
        var landing = (int)hit.EventOrdinal - 1;
        var closing = normals.Count(row => row.Substep == landing && row.Approach >= .05f);
        var leave = KickSpeed((tick, hit), speeds);
        var balance = Assert.Single(PhysicsGpuAbi.ReadEnergyStores(end.World), value => value.Id == scene.StoreOf(work)).Energy.Value;
        var risen = Apex(heights, tick) - halfHeight;
        output.WriteLine($"release rows at substeps [{string.Join(", ", releases)}]; closing normal rows in the landing substep " +
            $"{closing}; occurrence {hit.Effect} at tick {tick}, ordinal {hit.EventOrdinal}; approach {hit.ApproachSpeed.Value} m/s; " +
            $"leave {leave} m/s; debit {hit.Debit.Value} J; store {balance} J; rise {risen} m; spin at the end {end[box].Spin} rad/s");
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
    /// about tick 39, a 1.57 m/s bounce's apex about 19 ticks later and its next landing about tick 77, a 3.23 m/s partial kick's apex
    /// about tick 79 and its next landing after tick 100. Returns the first landing's occurrence, the ball's speed leaving it
    /// (<see cref="KickSpeed"/>), its rise above contact height after it and the store's balance at the end.</summary>
    private static (ContactWorkOccurrence First, float Leave, float Rise, float Balance) LandOnStore(float capacity, float balance)
    {
        var scene = new LawScene(false);
        var (ball, owner) = Drop(scene, 0f, 1f, .5f, .5f);
        var store = scene.EnergyStore(owner, capacity, balance);
        scene.ContactWork(owner, new(BodyTargetKind.AllDynamic, default), 6f, 0f, .05f, ContactWorkDeclaration.MinimumCooldownPhysicalSteps,
            store);
        var (hits, heights, speeds, end) = Run(scene.Admit(), ball, 100);
        var (tick, first) = hits[0];
        return (first, KickSpeed(hits[0], speeds), Apex(heights, tick) - .1f,
            Assert.Single(PhysicsGpuAbi.ReadEnergyStores(end.World), value => value.Id == store).Energy.Value);
    }

    // A kick whose store fails the payable test is not admitted (Multi-Domain §1, contact work), over a Run. Case (a)'s sphere on a 10 J
    // store holding 10 × 2⁻²⁰ J, below its 10 × 2⁻¹⁸ J minimum payable work: the landing is a Passive occurrence with no debit, the
    // balance ends exactly where it started, and the ball rises on its bounce alone, (e·v_approach)²/2g of its recorded approach, e the
    // pair restitution 0.5 × 1 = 0.5 (the product of the two materials', WorkshopConstraintSolver.cs:66); predicted from the drop, a
    // 3.13 m/s landing, a 1.57 m/s bounce and a 0.125 m rise (failure excluded: f32 dust paying a kick, the occurrence Paid and the store
    // debited; a refused kick that also lost the bounce rises 0 m, so ±0.03 m sits inside half the 0.125 m gap). Control, the same store
    // full (10 J), predicted to pay a partial kick λ_cap = 10 J ÷ (6 + 10⁻⁴) m/s = 1.67 N·s, leaving at 1.57 + 1.67 = 3.23 m/s, charged
    // 1.67 N·s × 3.23 m/s = 5.39 J, the store keeping 4.61 J and the ball rising 0.533 m: the landing is Paid; the ball leaves faster
    // than its bounce by more than half that 1.67 m/s kick; the debit is the charge of the observed launch, m·v_leave·(v_leave −
    // e·v_approach) (±0.11 J, the story's 2 % of 5.39 J); the store keeps its balance less that debit (±0.11 J); and the ball rises
    // v_leave²/2g (±0.03 m). Failures excluded: a payable test refusing a payable store, which leaves the sphere at its bounce, 1.67 m/s
    // slower and 0.41 m lower, nothing charged; a store paying more or less than its launch, or losing its 4.61 J remainder.
    [Theory]
    [InlineData(10f / 1048576f, false)]
    [InlineData(10f, true)]
    public void AReleaseOnADustStoreAddsNoKick(float balance, bool kicked)
    {
        const float mass = 1f, restitution = .5f;
        var (first, leave, rise, end) = LandOnStore(10f, balance);
        var bounce = restitution * first.ApproachSpeed.Value;
        if (kicked)
        {
            Assert.Equal(ContactWorkEffect.Paid, first.Effect);
            Assert.True(leave - bounce > .83f, $"the kick added only {leave - bounce} m/s to the {bounce} m/s bounce");
            Assert.Equal(mass * leave * (leave - bounce), first.Debit.Value, .11f);
            Assert.Equal(balance - first.Debit.Value, end, .11f);
            Assert.Equal(leave * leave / (2f * Gravity), rise, .03f);
            return;
        }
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
        var (first, _, rise, end) = LandOnStore(capacity, capacity);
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
        var balance = Assert.Single(PhysicsGpuAbi.ReadEnergyStores(end.World), value => value.Id == scene.StoreOf(work)).Energy.Value;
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

    // Two releases on one 20 J store struck in the same substep by a 1 kg and a 2 kg sphere (e = 0.5, both from 0.5 m, target 6 m/s),
    // on separate static owners 1 m apart, so in different islands and restitution groups: the balance is split once by demand, 1 : 2, so
    // both rise as from 2.68 m/s (within 2 %) and the store falls by 8.92 J (within 0.18 J) (failure excluded: a shared store paying two
    // islands' launches as if each had it alone, 4.90 and 3.23 m/s against 27.1 J). ε_v = 10⁻⁴ m/s (Solver Annex box rows).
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
        var speed = Bounce(.5f, .5f) + 20f / 3f / (6f + 1e-4f);
        var rise = speed * speed / (2f * Gravity);
        Assert.Equal(rise, ApexAfterLanding(lightHeights) - .1f, .02f * rise);
        Assert.Equal(rise, ApexAfterLanding(heavyHeights) - .1f, .02f * rise);
        var fall = speed * 20f / (6f + 1e-4f);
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
            ContactWorkDeclaration.MinimumCooldownPhysicalSteps), each.Store, Cap: each.Store / (each.Target + DriveResidual)))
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
    // only along x, and inside the work's 0.5 s cooldown. Both body declaration orders. Control: the ball dropped 1 m along −x, clear
    // of the floor's 0.3 m half-width by more than its 0.1 m radius, touches neither collider: no occurrence, the store full.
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
        var (engine, releases, _) = Recorded();
        var (hits, heights, speeds, end) = Run(world, ball, 150, engine);
        var balance = Assert.Single(PhysicsGpuAbi.ReadEnergyStores(end.World), value => value.Id == scene.StoreOf(work)).Energy.Value;
        output.WriteLine($"release rows at substeps [{string.Join(", ", releases)}]; occurrences " +
            $"[{string.Join(", ", hits.Select(each => $"{each.Occurrence.Effect} at tick {each.Tick}, ordinal {each.Occurrence.EventOrdinal}, " +
                $"debit {each.Occurrence.Debit.Value} J"))}]; store {balance} J");
        if (!onTheOwner)
        {
            Assert.Empty(hits);
            Assert.Equal(store, balance);
            return;
        }
        var (tick, hit) = Assert.Single(hits);
        Assert.True(releases.Exists(substep => substep < (int)hit.EventOrdinal - 1),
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
