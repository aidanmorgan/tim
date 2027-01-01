using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>
/// ENGINE-ROW-KERNEL acceptance (epics :4611, :4612, :4653), the Run cases of the drive ledger (Multi-Domain §1, drive request and drive
/// ledger): a drive's tick grant bounds its work at every cadence, a stalled drive is not billed its bearing friction's nominal loss,
/// and its source's balance falls by the work it commits and is refilled by none of its braking. Every rig is non-catalogue and runs
/// the production engine; each expected value is derived from the declared rig below.
///
/// The rig: with zero gravity, a rotor of 0.1 kg·m² (a 5 kg box whose declared principal moments are 0.1 kg·m²) on a <c>Revolute</c> to a
/// static anchor, turned by a revolute velocity drive of torque cap τ_d = 20 N·m and maximum speed 10 rad/s, its request rated
/// τ_d × (10 + ε_v) rad/s = 200.002 W, fed by one non-catalogue source through PowerIn. A source rated P grants P × dt each tick, so
/// each 1/480 s substep's share is G_sub = P × 1/480 s at every cadence, and the drive row's cap at target v_t is
/// min(τ_d·h, G_sub ÷ (|v_t| + ε_v)): a torque of min(20 N·m, P ÷ (|v_t| + ε_v)).
/// </summary>
public sealed class DriveLedgerGrantTests
{
    private const float Inertia = .1f;
    private const float TorqueCap = 20f;
    private const float MaxSpeed = 10f;
    /// <summary>ε_v, the drive residual: 10⁻⁴ rad/s (Physics Core, Solver Annex box rows; Multi-Domain §1, drive ledger).</summary>
    private const float Epsilon = 1e-4f;
    private static readonly Vector3 Hinge = new(0f, 2f, 0f);

    private sealed record Rig(LawWorld World, GpuBodyId Rotor, RevoluteConstraintId Joint, GpuBodyId Battery)
    {
        public LawBody Body(byte[] world) => LawState.Read(World.Scene, world, Rotor);
        public RevoluteStateRead State(byte[] world) =>
            PhysicsGpuAbi.ReadRevoluteState(world, Array.FindIndex(World.Scene.Revolutes.ToArray(), joint => joint.Id == Joint));
        public float Angle(byte[] world)
        {
            var rotation = Body(world).Rotation;
            return 2f * MathF.Atan2(rotation.Z, rotation.W);
        }
        public ElectricalSourceRead Source(byte[] world)
        {
            var sources = PhysicsGpuAbi.ReadElectrical(world);
            return Enumerable.Range(0, sources.Count).Select(i => sources[i]).Single(read => read.Owner == Battery);
        }
    }

    /// <summary>The rotor on its own source rated <paramref name="power"/> W of <paramref name="capacity"/> J: continuous, or Limited to
    /// ±<paramref name="stop"/> rad (its upper stop that far ahead of the drive), with bearing friction <paramref name="friction"/> and, on
    /// Limited travel, an axial spring of <paramref name="stiffness"/> N·m/rad and <paramref name="damping"/> N·m·s/rad about the
    /// authored angle.</summary>
    private static Rig Rotor(SimulationCadence cadence, float power, float target = 10f, float? stop = null, float friction = 0f,
        float capacity = 1000f, float stiffness = 0f, float damping = 0f)
    {
        var scene = new LawScene(bench: false);
        var anchor = scene.StaticSphere(Hinge, .05f, Quaternion.Identity, LawMaterial.Bench);
        var battery = scene.StaticBox(Hinge + new Vector3(3f, 0f, 0f), new(.1f));
        var rotor = scene.Box(Hinge, new(.2f), 5f, LawMaterial.Bench, gravity: 0f);
        scene.DeclareMassFrame(rotor, new(Inertia));
        scene.Own(rotor, anchor);
        var joint = stop is { } limit
            ? scene.Revolute(anchor, rotor, ConstraintFrame.Identity, ConstraintFrame.Identity, -limit, limit, friction,
                stiffness: stiffness, damping: damping)
            : scene.Revolute(anchor, rotor, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, friction,
                travel: RevoluteTravel.Continuous);
        scene.RevoluteDrive(joint, target, TorqueCap, MaxSpeed);
        scene.Consumer(anchor, scene.Source(battery, power: power, capacity: capacity), SupplyConsumer.Revolute(joint));
        return new(scene.Admit(cadence), rotor, joint, battery);
    }

    private static int Hertz(SimulationCadence cadence) => cadence switch
    {
        SimulationCadence.Hz60 => 60, SimulationCadence.Hz120 => 120, SimulationCadence.Hz240 => 240,
        _ => throw new ArgumentOutOfRangeException(nameof(cadence)),
    };

    /// <summary>The shortfall the solver diagnostics read reports for the tick just run (planning input (19)).</summary>
    private static float Shortfall(WorkshopPhysicsEngine engine)
    {
        var joules = 0f;
        foreach (var record in engine.RowDiagnostics.Shortfalls) joules += record.Joules;
        return joules;
    }

    // :4611, rig (a). On a 10 W source the grant, 10 W × dt (0.167, 0.083 and 0.042 J at 60, 120 and 240 Hz), is a twentieth of the
    // request, so the drive turns the free rotor on its grant term, 10 W ÷ (10 + ε_v) rad/s = 1.0 N·m, under its 20 N·m cap, at every
    // cadence: from rest it reaches 1.0 N·m ÷ 0.1 kg·m² × 0.5 s = 5.0 rad/s at 0.5 s, within 1 % (failure: a drive stronger or weaker by
    // the Run's cadence; the replaced fixed 1/120 s phase gives 2.5 rad/s at 60 Hz and 10 rad/s at 240 Hz, so ±0.05 rad/s sits well inside
    // half the 2.5 rad/s gap). Each tick's work stays within its 10 W × dt grant plus any shortfall the solver diagnostics read reports
    // for the tick (a moving drive has no ledger allowance).
    //
    // Control, under its grant: the same drive on a 300 W source, whose grant covers the 200.002 W request, so the grant term,
    // 200.002 W ÷ 10.0001 rad/s = 20 N·m, meets the cap and the drive is bound by its 20 N·m: from rest the rotor spins at
    // 20 N·m ÷ 0.1 kg·m² × 1/60 s = 3.33 rad/s at 1/60 s, within 1 %, at the same cadence (failure: a drive weaker under an ample supply
    // at some cadence; the fixed 1/120 s phase halves the 60 Hz substep share to a 10 N·m grant term, 1.67 rad/s at 1/60 s, a gap of
    // 1.67 rad/s against the ±0.033 rad/s tolerance). It catches what the scarce case cannot, whose drive never reaches its cap: a
    // drive held below τ_d when its grant covers its request, or a missing τ_d cap, the 300 W grant term alone giving 30 N·m and
    // 5.0 rad/s at 1/60 s.
    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz120)]
    [InlineData(SimulationCadence.Hz240)]
    public void AGrantBoundDriveTurnsItsRotorOnItsGrantTermAtEveryCadence(SimulationCadence cadence)
    {
        const float power = 10f;
        var rig = Rotor(cadence, power);
        var hertz = Hertz(cadence);
        WorkshopPhysicsEngine engine = null!;
        var previous = 0f;
        var final = rig.World.Step(hertz / 2, (tick, state) =>
        {
            var work = rig.State(state.World).Work;
            var grant = power / hertz;
            Assert.True(work - previous <= grant + Shortfall(engine),
                $"{hertz} Hz tick {tick}: the drive did {work - previous:E4} J against its {grant:E4} J grant");
            previous = work;
        }, supplied: true, prepare: e => engine = e);
        var expected = power / (MaxSpeed + Epsilon) / Inertia * .5f;
        var spin = rig.Body(final.World).Angular.Z;
        Assert.True(MathF.Abs(spin - expected) <= .01f * expected, $"{hertz} Hz: the rotor spins at {spin:F4} rad/s at 0.5 s; expected {expected:F4}");

        var ample = Rotor(cadence, 300f);
        const float capped = 20f / .1f / 60f;
        var cappedSpin = ample.Body(ample.World.Step(hertz / 60, supplied: true).World).Angular.Z;
        Assert.True(MathF.Abs(cappedSpin - capped) <= .01f * capped,
            $"control, {hertz} Hz: on an ample 300 W source the rotor spins at {cappedSpin:F4} rad/s at 1/60 s; its 20 N·m cap gives {capped:F4}");
    }

    // :4611, rig (b). The same drive on its 10 W source, held by the hinge's axial spring k = 2 N·m/rad with damping c = 1 N·m·s/rad
    // (overdamped for 0.1 kg·m², slowest mode about 0.36 s; Limited travel ±1.5 rad, beyond every predicted angle). Stalled against the
    // spring, its row stays at its grant-term cap, the rated 10 W ÷ (10 + ε_v) rad/s, in every substep at every cadence, so at 3 s the
    // spring holds the rotor against that torque: asserted as the relation k·θ·(ω_t + ε_v) = 10 W, the spring's held torque times the
    // target speed equal to the source's rated power, within 1 W (predicted 1.0 N·m ÷ 2 N·m/rad = 0.50 rad). Failure: the replaced fixed
    // 1/120 s phase pushes with 0.5 N·m at 60 Hz (5 W) and 2.0 N·m at 240 Hz (20 W); ±1 W sits inside half the nearest 5 W gap.
    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz120)]
    [InlineData(SimulationCadence.Hz240)]
    public void AStalledGrantBoundDrivePushesWithItsGrantTermAtEveryCadence(SimulationCadence cadence)
    {
        const float power = 10f, stiffness = 2f;
        var rig = Rotor(cadence, power, stop: 1.5f, stiffness: stiffness, damping: 1f);
        var hertz = Hertz(cadence);
        var angle = rig.Angle(rig.World.Step(hertz * 3, supplied: true).World);
        var held = stiffness * angle * (MaxSpeed + Epsilon);
        Assert.True(MathF.Abs(held - power) <= .1f * power,
            $"{hertz} Hz: the stalled drive holds its rotor at {angle:F4} rad on the {stiffness} N·m/rad spring, k·θ·ω_t = {held:F3} W against the rated {power} W");
    }

    // :4612, under the stalled-work tolerance (testing guidance). The rotor's Revolute declares a bearing friction τ_f = 0.5 N·m; the drive,
    // 20 N·m at 6 rad/s on a 200 W source (grant 1.667 J a tick, G_sub = 0.417 J, a grant term of 0.417 J ÷ 6.0001 rad/s = 0.0694
    // N·m·s per substep above τ_d·h = 0.0417 N·m·s, so its cap binds), pushes it against a stop 0.5 rad ahead. The stall observable: the
    // first tick t₀ within a 2 s guard after which the hinge stays within b = 0.01 rad of its stop for the 0.25 s settle and the 1 s
    // window. Over the window (b asserted on every tick) the drive's committed work grows by under max(1 % of 20 N·m × 6 rad/s × 1 s,
    // 20 N·m × 0.01 rad) = 1.2 J, below the friction's nominal τ_f·ω_t·t = 0.5 N·m × 6 rad/s × 1 s = 3 J (failure: friction's nominal loss
    // billed to a stalled drive).
    [Fact]
    public void AStalledDriveIsNotBilledItsBearingFrictionsNominalLoss()
    {
        const float stop = .5f, held = .01f, friction = .5f, target = 6f;
        const int guard = 240, settle = 30, window = 120;
        var rig = Rotor(SimulationCadence.Hz120, 200f, target, stop, friction);
        var samples = new List<(float Angle, float Work)>();
        rig.World.Step(guard + settle + window, (_, state) => samples.Add((rig.Angle(state.World), rig.State(state.World).Work)), supplied: true);

        static bool Held((float Angle, float Work) sample) => MathF.Abs(sample.Angle - stop) <= held;
        var start = Enumerable.Range(0, guard).FirstOrDefault(t => samples.Skip(t).Take(settle + window + 1).All(Held), -1);
        Assert.True(start >= 0, $"The rotor did not stay within {held} rad of its stop from any tick of the 2 s guard");
        var windowed = samples.Skip(start + settle).Take(window + 1).ToArray();
        Assert.All(windowed, sample => Assert.True(Held(sample), $"the stalled rotor is at {sample.Angle:F4} rad, its stop at {stop}"));
        var growth = windowed[^1].Work - windowed[0].Work;
        var tolerance = MathF.Max(.01f * TorqueCap * target * 1f, TorqueCap * held);
        Assert.True(growth < tolerance, $"Held for 1 s the drive's work grew by {growth:F4} J; the tolerance is {tolerance:F4} J");
        Assert.True(tolerance < friction * target * 1f, "guard: the tolerance is below the bearing's nominal loss");
    }

    // :4653. The source's balance falls by the drive's committed positive work and by nothing else. Rig (a) at 120 Hz on its 10 W, 1000 J
    // source: half a second driven toward +10 rad/s (spinning up to 5 rad/s), then half a second toward −10 rad/s, which first brakes the
    // rotor at 1.0 N·m (to rest at 0.5 s). On every tick the source's debit lies within 5 mJ of the drive's committed positive work of
    // the tick (its tick work), the moving drive having no ledger allowance and the shortfall the diagnostics report closing any
    // difference below it (failure: a source billed its grant, 10 W × 1/120 s = 83 mJ, or the drive's work at its target speed, again
    // 83 mJ, against at most 42 mJ of work in a tick of the spin-up: a gap of at least 42 mJ, so 5 mJ sits inside half of it). Its
    // represented balance is the 1000 J less the summed debits within 1 mJ (failure: a debit not applied to the balance, over the
    // spin-up's 1.25 J). While braking (the target negative and the rotor still turning forward at the tick's end) the debit is exactly
    // 0 and the balance does not rise (failure: braking billed, up to 42 mJ a tick, or refilling the source).
    [Fact]
    public void ASourcesBalanceFallsByTheDrivesCommittedWorkAndBrakingRefillsNothing()
    {
        const float power = 10f, capacity = 1000f, joules = .005f;
        var rig = Rotor(SimulationCadence.Hz120, power, capacity: capacity);
        var engine = new WorkshopPhysicsEngine();
        var source = (byte[])rig.World.Admitted.Clone();
        var candidate = new byte[source.Length];
        var interactions = PhysicsInteractionSnapshot.Empty;
        var (previousWork, previousBalance, accepted, braked) = (0f, (double)capacity, 0d, 0);
        for (var tick = 1; tick <= 120; tick++)
        {
            var target = tick <= 60 ? 10f : -10f;
            interactions = engine.Advance(source, candidate, rig.World.Inputs(source, HeldControls.None) with { DriveTarget = [target] }, interactions);
            (source, candidate) = (candidate, source);
            var work = rig.State(source).Work;
            var read = rig.Source(source);
            var balance = read.Balance.Bulk + (double)read.Balance.Remainder;
            var tickWork = work - previousWork;
            Assert.True(read.Debit.Value <= tickWork + joules && read.Debit.Value >= tickWork - Shortfall(engine) - joules,
                $"tick {tick}: the source was debited {read.Debit.Value:E5} J for {tickWork:E5} J of committed drive work");
            accepted += read.Debit.Value;
            Assert.InRange(capacity - balance - accepted, -.001, .001);
            if (target < 0f && rig.Body(source).Angular.Z > .01f)
            {
                braked++;
                Assert.True(read.Debit.Value == 0f && balance <= previousBalance,
                    $"tick {tick}: braking debited {read.Debit.Value} J and moved the balance from {previousBalance} to {balance} J");
            }
            (previousWork, previousBalance) = (work, balance);
        }
        Assert.True(braked > 40, $"guard: the rotor braked over {braked} ticks");
        // The spin-up to 5 rad/s holds ½ × 0.1 kg·m² × (5 rad/s)² = 1.25 J, which the source must have paid (2 % for the spin's 1 %).
        Assert.True(accepted >= .98f * .5f * Inertia * 25f, $"guard: the spin-up was paid, {accepted:F4} J");
    }

    // :4653, the store clamps at zero. The same drive on a 10 W source holding only 0.5 J: each tick's grant is min(10 W × dt, balance),
    // so the source is never debited past its balance and never reads below zero, and the rotor's kinetic energy stays within the
    // 0.5 J the source held plus any reported shortfall, within 0.05 J (failure: a drive still pushing on a drained supply turns the
    // rotor to 10 rad/s within its first second, 5 J; a source still granting 10 W × dt, 83 mJ, once drained is debited past its
    // balance by up to that, so 1 mJ of debit beyond the balance sits inside half of it).
    [Fact]
    public void AnEmptyingSourceIsNeverOverdrawn()
    {
        const float power = 10f, capacity = .5f;
        var rig = Rotor(SimulationCadence.Hz120, power, capacity: capacity);
        WorkshopPhysicsEngine engine = null!;
        var previous = (double)capacity;
        var shortfall = 0f;
        var final = rig.World.Step(240, (tick, state) =>
        {
            var read = rig.Source(state.World);
            var balance = read.Balance.Bulk + (double)read.Balance.Remainder;
            Assert.True(read.Remaining.Value >= 0f && balance >= 0d && read.Debit.Value <= previous + 1e-3,
                $"tick {tick}: debited {read.Debit.Value} J from {previous} J, leaving {balance} J");
            shortfall += Shortfall(engine);
            previous = balance;
        }, supplied: true, prepare: e => engine = e);
        var kinetic = .5f * Inertia * rig.Body(final.World).Angular.LengthSquared();
        Assert.True(kinetic <= capacity + shortfall + .05f, $"the rotor holds {kinetic:F4} J from a {capacity} J source");
    }
}
