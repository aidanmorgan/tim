using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>The rotary capture's runtime cases on its damper row (Multi-Domain §4, one mechanism; owner decision 24ae). The operating
/// region and the shared-store payment cases write their measured values beside their asserted outcomes to the test output
/// (ENGINE-ROW-KERNEL, open measurement of the RotaryAirflowRuntime figures; run log E45).</summary>
public sealed class RotaryAirflowRuntimeTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(1f, 12f, 9f, .6666667f, 6f)]
    [InlineData(-1f, 12f, 9f, .6666667f, 6f)]
    [InlineData(1f, 12f, 9f, 4f, 12f)]
    [InlineData(1f, 12f, 9f, .1f, .9f)]
    [InlineData(-1f, 1f, .75f, 4f, 3f)]
    [InlineData(1f, 1f, .75f, 4f, 3f)]
    public void PaidFiniteRotorApproachesItsSignedUnloadedOperatingRegion(float sign, float flow,
        float force, float response, float expected)
    {
        var (world, rotor) = Rotor(sign, flow, force, response);
        // The low-flow case has time constant I/(c*p²)=.245/(.75/9)=2.94 s.
        // Five time constants allow its intended gradual acceleration; observe one more second.
        var settleSeconds = flow == 1 ? 15 : 10;
        var result = world.Step((settleSeconds + 1) * world.TicksPerSecond, (tick, state) =>
        {
            if (tick == 1) Assert.InRange(sign * state[rotor].Angular.X, .001f, expected * .5f);
            if (tick >= settleSeconds * world.TicksPerSecond)
                Assert.InRange(sign * state[rotor].Angular.X, expected - .1f, expected + .1f);
        });
        // A .1 rad/s region means .07 m/s at a .7 m tip; it detects sign/response/cap errors without pinning trajectory.
        Assert.InRange(sign * result[rotor].Angular.X, expected - .1f, expected + .1f);
        var read = Assert.Single(PhysicsGpuAbi.ReadAirflow(result.World));
        output.WriteLine($"rotor (sign {sign}, flow {flow}, force {force}, response {response}) at {settleSeconds + 1} s: " +
            $"{sign * result[rotor].Angular.X:F4} rad/s (asserted {expected} ± 0.1), paid {read.Work.Value:F3} J, jet loss {read.JetLoss.Value:F3} J");
        Assert.True(read.Work.Value > 0);
        Assert.True(read.JetLoss.Value >= 0);
        var remaining = Assert.Single(PhysicsGpuAbi.ReadEnergyStores(result.World)).Energy.Value;
        Assert.True(remaining < 10000);
        // This finite fixture cannot receive more than the declared source's elapsed work allowance.
        Assert.InRange(read.Work.Value, 0, force * flow * (settleSeconds + 1));
    }

    [Theory]
    [InlineData(.049f, false)]
    [InlineData(.05f, true)]
    public void InclusiveCutInControlsActualTransfer(float force, bool active)
    {
        // Identity joint frames give an exactly aligned axis: the threshold is aligned rest force,
        // not nominal source force multiplied by a rounded quarter-turn quaternion.
        var scene = new LawScene(false);
        var nozzle = scene.StaticBox(new(0, 5, 0), new(.05f));
        var support = scene.StaticBox(new(0, 5, 2), new(.05f));
        var rotor = scene.Sphere(new(0, 5, 2), .05f, 1, LawMaterial.Domino, default, default, 0, 0);
        scene.DeclareMassFrame(rotor, new(.245f));
        scene.Own(rotor, support);
        var joint = scene.Revolute(support, rotor, ConstraintFrame.Identity, ConstraintFrame.Identity,
            -MathF.PI, MathF.PI, 0, travel: RevoluteTravel.Continuous);
        scene.RotaryCapture(support, support, joint, .6666667f,
            exclusions: [scene.ColliderOf(support), scene.ColliderOf(rotor)]);
        var store = scene.EnergyStore(nozzle, 10, 10);
        scene.Airflow(nozzle, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), force, axis: Vector3.UnitZ);
        var result = scene.Admit().Step(360);
        Assert.Equal(active, result[rotor].Angular.Z > .01f);
        Assert.Equal(active, Assert.Single(PhysicsGpuAbi.ReadAirflow(result.World)).Work.Value > 0);
    }

    [Fact]
    public void DisabledSourceCannotStartTheRotorOrSpendItsStore()
    {
        var (world, rotor) = Rotor(1, 12, 9, .6666667f, enabled: false);
        var result = world.Step(1200);
        Assert.Equal(Vector3.Zero, result[rotor].Angular);
        Assert.Equal(0, Assert.Single(PhysicsGpuAbi.ReadAirflow(result.World)).Work.Value);
        Assert.Equal(10000, Assert.Single(PhysicsGpuAbi.ReadEnergyStores(result.World)).Energy.Value);
    }

    [Fact]
    public void PassiveRotorAcceptsBackdriveAboveTargetCapAndCoastsWithoutSourceWork()
    {
        var (world, rotor) = Rotor(1, 12, 9, .6666667f, enabled: false, spin: 20);
        var result = world.Step(1200, (tick, state) =>
        {
            if (tick == 1) Assert.True(state[rotor].Angular.X > 12, "The unloaded target cap must not clamp external backdrive.");
        });
        // Default passive I/b=.245/.6 seconds; ten seconds is a generous coast guard.
        Assert.InRange(MathF.Abs(result[rotor].Angular.X), 0, .01f);
        Assert.Equal(0, Assert.Single(PhysicsGpuAbi.ReadAirflow(result.World)).Work.Value);
    }

    [Theory]
    [InlineData(0, 6f)]
    [InlineData(1, 4.5f)]
    [InlineData(4, 0f)]
    public void FourActualPoseSamplesLoseOnlyOccludedWeight(int blocked, float expected)
    {
        var scene = new LawScene(false);
        var nozzle = scene.StaticBox(new(0, 5, 0), new(.05f));
        // At x=3 the jet's radius is .62 m, enclosing all four .42 m samples.
        var support = scene.StaticBox(new(3, 5, 0), new(.05f));
        var rotor = AddRotor(scene, support, new(3, 5, 0));
        AirflowSample[] samples = [new(new(0, .42f, 0), .25f), new(new(0, -.42f, 0), .25f),
            new(new(0, 0, .42f), .25f), new(new(0, 0, -.42f), .25f)];
        scene.RotaryCapture(support, support, rotor.Joint, .6666667f, samples: samples,
            exclusions: [scene.ColliderOf(support), scene.ColliderOf(rotor.Body)]);
        if (blocked == 1) scene.StaticBox(new(1, 5.42f, 0), new(.05f, .1f, .1f));
        if (blocked == 4) scene.StaticBox(new(1, 5, 0), new(.05f, .6f, .6f));
        var store = scene.EnergyStore(nozzle, 10000, 10000);
        scene.Airflow(nozzle, new(ContinuousWorkInputKind.Store, store, default, default, 0, true));
        var result = scene.Admit().Step(1320, (tick, state) =>
        {
            if (tick >= 1200) Assert.InRange(state[rotor.Body].Angular.X, expected - .1f, expected + .1f);
        });
        Assert.Equal(blocked != 4, Assert.Single(PhysicsGpuAbi.ReadAirflow(result.World)).Work.Value > 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SharedFiniteStorePaysRotaryAndLinearBranchesRegardlessOfDeclarationOrder(bool reverse)
    {
        var scene = new LawScene(false);
        var nozzle = scene.StaticBox(new(0, 5, 0), new(.05f));
        var support = scene.StaticBox(new(2, 5.3f, 0), new(.05f));
        var rotor = AddRotor(scene, support, new(2, 5.3f, 0));
        scene.RotaryCapture(support, support, rotor.Joint, 1,
            exclusions: [scene.ColliderOf(support), scene.ColliderOf(rotor.Body)]);
        var cargo = scene.Sphere(new(2, 4.7f, 0), .05f, 1, LawMaterial.Domino, default, default, 0, 0);
        scene.AirflowTarget(cargo);
        var store = scene.EnergyStore(nozzle, .2f, .2f);
        scene.Airflow(nozzle, new(ContinuousWorkInputKind.Store, store, default, default, 0, true));
        if (reverse) scene.ReverseResourceDeclarations();
        var sawRotor = false;
        var result = scene.Admit().Step(240, (_, state) => sawRotor |= state[rotor.Body].Angular.X > .001f);
        Assert.True(sawRotor);
        Assert.True(result[cargo].Velocity.X > .001f);
        var paid = Assert.Single(PhysicsGpuAbi.ReadAirflow(result.World)).Work.Value;
        Assert.InRange(paid, .19f, .2f);
        Assert.InRange(Assert.Single(PhysicsGpuAbi.ReadEnergyStores(result.World)).Energy.Value, 0, .01f);
        Assert.InRange(MathF.Abs(result[rotor.Body].Angular.X), 0, .01f);
    }

    // A free nozzle blowing a capture on a free support (Multi-Domain §4, Reaction; §7 Store & Drive Ledgers): momentum and angular
    // momentum are kept, and at every tick the system's kinetic energy is at most what the store has paid (failure excluded: the
    // nozzle's recoil and the rotor's counter-push gaining energy no store paid, coordinator ruling E-2 of 11 December 2026). Unpowered,
    // the rotor's initial spin is shared with the support and nothing is paid.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FreeSupportAndNozzleReceiveConjugateReactions(bool powered)
    {
        var scene = new LawScene(false);
        var nozzle = scene.Sphere(new(0, 5, 0), .05f, 2, LawMaterial.Domino, default, default, 0, 0);
        var support = scene.Sphere(new(2, 5, 0), .05f, 2, LawMaterial.Domino, default, default, 0, 0);
        scene.DeclareMassFrame(support, new(.5f));
        var rotor = AddRotor(scene, support, new(2, 5, 0), powered ? 0 : 4);
        scene.RotaryCapture(support, support, rotor.Joint, .6666667f,
            exclusions: [scene.ColliderOf(support), scene.ColliderOf(rotor.Body)]);
        var store = scene.EnergyStore(nozzle, 100, 100);
        scene.Airflow(nozzle, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), enabled: powered);
        static float Kinetic(LawState state, GpuBodyId nozzle, GpuBodyId support, GpuBodyId rotor) =>
            state[nozzle].Velocity.LengthSquared() + state[support].Velocity.LengthSquared() + .5f * state[rotor].Velocity.LengthSquared() +
            .25f * state[support].Angular.LengthSquared() + .1225f * state[rotor].Angular.LengthSquared();
        var worst = float.NegativeInfinity;
        var result = scene.Admit().Step(12, (_, state) =>
        {
            var paid = 100f - Assert.Single(PhysicsGpuAbi.ReadEnergyStores(state.World)).Energy.Value;
            // failure: the nozzle's recoil and the support's counter-push gaining energy no store paid → up to 0.34 J above the debit
            // (the jet's declared 9 N force as reaction for 0.1 s on the 2 kg nozzle and on the 3 kg support and rotor); correct: at
            // most the debit within 0.005 J (the mechanical-work allowance, a 0.5 kg load raised 1 mm), which also holds the ledger
            // allowance Σ|λ|·ε_v (ε_v = 10⁻⁴ rad/s on the capture row, under 0.001 J here).
            worst = MathF.Max(worst, Kinetic(state, nozzle, support, rotor.Body) - (powered ? paid : .5f * .245f * 16) - .005f);
        });
        Assert.True(worst <= 0f, $"the system held {worst} J more than was paid and allowed");
        // Coaxial geometry has no orbital angular momentum. A .001 kg m²/s error would
        // visibly change this small rotor's speed by .004 rad/s; paired incidence must cancel.
        var angular = .5f * result[support].Angular.X + .245f * result[rotor.Body].Angular.X;
        Assert.InRange(angular - (powered ? 0 : .98f), -.001f, .001f);
        var momentum = 2 * result[nozzle].Velocity + 2 * result[support].Velocity + result[rotor.Body].Velocity;
        Assert.InRange(momentum.Length(), 0, .001f);
        var mechanical = result[nozzle].Velocity.LengthSquared() + result[support].Velocity.LengthSquared() +
            .5f * result[rotor.Body].Velocity.LengthSquared() + .25f * result[support].Angular.LengthSquared() +
            .1225f * result[rotor.Body].Angular.LengthSquared();
        var source = Assert.Single(PhysicsGpuAbi.ReadAirflow(result.World));
        if (powered)
        {
            Assert.True(result[rotor.Body].Angular.X > .1f);
            Assert.True(result[support].Angular.X < 0);
            // failure: recoil and counter-push energy no store paid → up to 0.34 J above the source's work (above); correct: the
            // bodies' kinetic energy alone, and with the jet's loss, at most the work within the 0.005 J mechanical-work allowance.
            Assert.InRange(mechanical, 0, source.Work.Value + .005f);
            Assert.InRange(mechanical + source.JetLoss.Value, 0, source.Work.Value + .005f);
        }
        else
        {
            Assert.True(result[support].Angular.X > 0);
            Assert.True(mechanical < .5f * .245f * 16);
            Assert.Equal(0, source.Work.Value);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MovingSourceOrOccluderResamplesExposureAtCommittedPose(bool movingOccluder)
    {
        var scene = new LawScene(false);
        var nozzle = movingOccluder ? scene.StaticBox(new(0, 5, 0), new(.05f)) :
            scene.Sphere(new(0, 5, .3f), .05f, 1000, LawMaterial.Domino, new(4, 0, 0), default, 0, 0);
        var support = scene.StaticBox(new(3, 5, 0), new(.05f));
        var rotor = AddRotor(scene, support, new(3, 5, 0));
        scene.RotaryCapture(support, support, rotor.Joint, .6666667f,
            exclusions: [scene.ColliderOf(support), scene.ColliderOf(rotor.Body)]);
        if (movingOccluder) scene.Box(new(1, 5, 0), new(.05f, .6f, .6f), 1, LawMaterial.Domino,
            velocity: new(0, 2, 0), gravity: 0);
        var store = scene.EnergyStore(nozzle, 10000, 10000);
        scene.Airflow(nozzle, new(ContinuousWorkInputKind.Store, store, default, default, 0, true));
        var startSpin = 0f;
        var stoppedWork = 0f;
        var result = scene.Admit().Step(1320, (tick, state) =>
        {
            if (tick == 12) startSpin = state[rotor.Body].Angular.X;
            if (tick == 1200) stoppedWork = Assert.Single(PhysicsGpuAbi.ReadAirflow(state.World)).Work.Value;
        });
        if (movingOccluder)
        {
            Assert.Equal(0, startSpin);
            Assert.InRange(result[rotor.Body].Angular.X, 5.9f, 6.1f);
        }
        else
        {
            Assert.True(startSpin > .1f);
            Assert.InRange(MathF.Abs(result[rotor.Body].Angular.X), 0, .01f);
            Assert.Equal(stoppedWork, Assert.Single(PhysicsGpuAbi.ReadAirflow(result.World)).Work.Value);
        }
    }

    // Two sources, 3 N and 6 N at 12 m/s, share one 12 J store and drive one capture (response 1 rad/s/N, pitch limit 0.4 m/rad) on
    // a 0.245 kg·m² rotor, loaded through a 1 : 1 coupling by a 0.02 kg·m² flywheel on a 0.4 N·m·s hinge damper (a capture's own
    // hinge admits no other damper or drive), so the coupled inertia I is 0.265 kg·m². Under owner decision 24ae the store pays only the
    // capture row's shaft work, λ·J·v_after: R(p, 0) = 9 N, Ω = 9 rad/s, R(0.4, 9) = 6.3 N > 0 so p = 0.4 and
    // b = p·R(p, 0)/Ω = 0.4 N·m·s; the rotor
    // settles at bΩ/(b + c) = 4.5 rad/s, where the row's shaft work is 8.1 W. The store pays the row's shaft power b·(Ω − ω)·ω and
    // the next substep's reaction pair ½(λ/p)²/m on the 1 kg rotor, whose hinge takes it (Multi-Domain §4, Reaction), 0.5 % of the
    // shaft work here; by 1.25 s the sources have paid the shaft work integrated over the rotor's committed speeds, about 8.8 J, and
    // the store reaches 1 % of its budget after about 1.6 s, where the replaced engine's u·impulse drain (108 W at rest) emptied it
    // within 0.12 s. Each source pays its own
    // part of the row's debit by its offer A_c,s·u_s, 1 : 2 while the balance covers both offers (at 1.25 s it holds about 3 J against
    // 0.225 J of offers per substep), the two summing to the store's debit (failure excluded: two sources
    // sharing one store and one capture each counting the store's whole part, E35). Then the jets, each limited to the balance left
    // over its flow speed, spend the last 1 % ever more weakly, so the rotor coasts down under its loads and the sources pay at most what
    // the store held.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoLoadedRotaryBranchesPayOnlyTheRowsShaftWorkFromOneStoreAndCoastAfterDepletion(bool reverse)
    {
        var scene = new LawScene(false);
        var nozzle = scene.StaticBox(new(0, 5, 0), new(.05f));
        var support = scene.StaticBox(new(3, 5, 0), new(.05f));
        var rotor = AddRotor(scene, support, new(3, 5, 0));
        var flywheel = scene.Sphere(new(3, 5, 1), .05f, 1, LawMaterial.Domino, default, default, 0, 0);
        scene.DeclareMassFrame(flywheel, new(.02f));
        scene.Own(flywheel, support);
        var alongX = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
        var load = scene.Revolute(support, flywheel, new(new(0, 0, 1), alongX), new(Vector3.Zero, alongX), -MathF.PI, MathF.PI, 0,
            travel: RevoluteTravel.Continuous);
        scene.RevoluteDamping(load, .4f);
        scene.Transmission(new(rotor.Joint), new(load), 1);
        scene.RotaryCapture(support, support, rotor.Joint, 1,
            exclusions: [scene.ColliderOf(support), scene.ColliderOf(rotor.Body)]);
        const float budget = 12;
        var store = scene.EnergyStore(nozzle, budget, budget);
        var ids = new Dictionary<float, AirflowSourceId>();
        foreach (var force in reverse ? new[] { 6f, 3f } : [3f, 6f])
            ids.Add(force, scene.Airflow(nozzle, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), force));
        // The row's shaft power at the rotor's committed speed ω, b·(Ω − ω)·ω (b = 0.4 N·m·s and Ω = 9 rad/s derived above), integrated
        // by the trapezoid over each tick's committed speed up to 1.25 s (tick 150), before the balance limits the jets.
        static float ShaftPower(float omega) => .4f * (9f - omega) * omega;
        var world = scene.Admit();
        LawState? depleted = null;
        var depletedTick = 0;
        var previousSpeed = 0f;
        var shaftWork = 0f;
        var speedAtCover = 0f;
        var covered = new Dictionary<AirflowSourceId, float>();
        var coast = world.Step(360, (tick, state) =>
        {
            var speed = state[rotor.Body].Angular.X;
            if (tick <= 150) shaftWork += .5f * (ShaftPower(previousSpeed) + ShaftPower(speed)) / 120f;
            previousSpeed = speed;
            if (tick == 150)
            {
                speedAtCover = speed;
                foreach (var read in PhysicsGpuAbi.ReadAirflow(state.World)) covered.Add(read.Id, read.Work.Value);
            }
            if (depleted is null && Assert.Single(PhysicsGpuAbi.ReadEnergyStores(state.World)).Balance.Available < budget / 100)
            {
                depleted = new(world.Scene, (byte[])state.World.Clone(), state.Interactions);
                depletedTick = tick;
            }
        });
        Assert.NotNull(depleted);
        // failure: the replaced engine's u·impulse drain (108 W at rest) → the store emptied within 0.12 s, over ten times the shaft
        // work; a doubled or halved draw → 2× or ½× it; correct: the sources' summed work at 1.25 s is the row's shaft work, about
        // 8.8 J, plus the reaction pair's 0.04 J (0.5 %), within 2 % (0.18 J, under half the 4.4 J gap to a halved draw).
        Assert.InRange(covered.Values.Sum(), .98f * shaftWork, 1.02f * shaftWork);
        // The reaction pair's own debit (Multi-Domain §4, Reaction). Each substep the store pays λ·J·v_after at the substep's end speed,
        // so its sum exceeds the trapezoid over the tick-end speeds by h/2 × the end power, ShaftPower(ω at 1.25 s) ÷ 960 ≈ 8.1 W ÷ 960
        // ≈ 8 mJ; what remains is the pair, Σ½(λ/p)²/m with λ/p = h·(Ω − ω) on the 1 kg rotor, ½h∫(Ω − ω)² dt ≈ 0.0435 J over 1.25 s
        // (Ω − ω falling from 9 to 4.6 rad/s with time constant I/(b + c) = 0.33 s). failure: the pair's debit dropped → ≈ 0; a pair
        // debited twice → ≈ 0.087 J; correct ≈ 0.0435 J; [0.02, 0.065] J sits inside both 0.022 J half-gaps.
        var pairDebit = covered.Values.Sum() - shaftWork - ShaftPower(speedAtCover) / 960f;
        Assert.InRange(pairDebit, .02f, .065f);
        // At 4.5 rad/s within the spin-up's last 5 %.
        Assert.InRange(depleted[rotor.Body].Angular.X, 4.5f * .95f, 4.5f);
        var sources = PhysicsGpuAbi.ReadAirflow(depleted.World);
        var paid = new Dictionary<AirflowSourceId, float>();
        for (var i = 0; i < sources.Length; i++) paid.Add(sources[i].Id, sources[i].Work.Value);
        var balance = Assert.Single(PhysicsGpuAbi.ReadEnergyStores(depleted.World)).Balance;
        output.WriteLine($"two branches (reverse {reverse}): depleted at tick {depletedTick}, rotor " +
            $"{depleted[rotor.Body].Angular.X:F4} rad/s (asserted 4.275–4.5), paid {paid.Values.Sum():F4} J of {budget - balance.Available:F4} J, " +
            $"at 1.25 s {covered.Values.Sum():F4} J against {shaftWork:F4} J of shaft work (asserted ± 2 %), " +
            $"split {covered[ids[6f]]:F4} : {covered[ids[3f]]:F4} J (asserted 2 : 1)");
        // 0.01 J is below 0.1 % of this 12 J budget; a source counting the other's part would add 4 J or 8 J.
        Assert.InRange(paid.Values.Sum(), budget - balance.Available - .01f, budget - balance.Available + .01f);
        // A source paying the other's part would move the split by more than 2 J at 1.25 s.
        Assert.InRange(covered[ids[6f]], 2 * covered[ids[3f]] - .01f, 2 * covered[ids[3f]] + .01f);
        var after = PhysicsGpuAbi.ReadAirflow(coast.World);
        var later = Enumerable.Range(0, after.Length).Sum(i => after[i].Work.Value - paid[after[i].Id]);
        Assert.InRange(later, 0, balance.Available + .01f);
        Assert.InRange(coast[rotor.Body].Angular.X, 0, depleted[rotor.Body].Angular.X);
    }

    private static (GpuBodyId Body, RevoluteConstraintId Joint) AddRotor(LawScene scene, GpuBodyId support,
        Vector3 position, float spin = 0)
    {
        var body = scene.Sphere(position, .05f, 1, LawMaterial.Domino, default, new(spin, 0, 0), 0, 0);
        scene.DeclareMassFrame(body, new(.245f));
        var frame = new ConstraintFrame(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2));
        scene.Own(body, support);
        var joint = scene.Revolute(support, body, frame, frame, -MathF.PI, MathF.PI, 0, travel: RevoluteTravel.Continuous);
        return (body, joint);
    }

    private static (LawWorld World, GpuBodyId Rotor) Rotor(float sign, float flow, float force,
        float response, bool enabled = true, float spin = 0)
    {
        var scene = new LawScene(false);
        var nozzle = scene.StaticBox(new(sign > 0 ? 0 : 4, 5, 0), new(.1f));
        var support = scene.StaticBox(new(2, 5, 0), new(.1f));
        var rotor = scene.Sphere(new(2, 5, 0), .1f, 1, LawMaterial.Domino, default, new(spin, 0, 0), 0, 0);
        scene.DeclareMassFrame(rotor, new(.245f));
        var frame = new ConstraintFrame(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2));
        scene.Own(rotor, support);
        var coordinate = scene.Revolute(support, rotor, frame, frame, -MathF.PI, MathF.PI, 0,
            travel: RevoluteTravel.Continuous);
        scene.RotaryCapture(support, support, coordinate, response,
            exclusions: [scene.ColliderOf(support), scene.ColliderOf(rotor)]);
        var store = scene.EnergyStore(nozzle, 10000, 10000);
        scene.Airflow(nozzle, new(ContinuousWorkInputKind.Store, store, default, default, 0, true),
            force, flow, enabled: enabled, axis: sign * Vector3.UnitX);
        return (scene.Admit(), rotor);
    }
}
