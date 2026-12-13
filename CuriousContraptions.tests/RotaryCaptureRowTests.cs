using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The rotary capture's row (Multi-Domain §4, one mechanism; story ENGINE-ROW-KERNEL row-source intake, the capture's bound,
/// payment and nozzle reaction) through the solver kernel test interface on built tables: the L2S record's consumer set through the
/// row-source override and L4's intake, the row's driving part recorded by L8 as the next substep's blade impulse, its pairing on the
/// nozzle, and its resisting part reacting into the hinge base. The capture of the story's rig: Ω = 4 rad/s, p = 0.5 m/rad,
/// b = p·R(p, 0) ÷ Ω = 0.25 N·m·s, so its standstill torque b·Ω is 1 N·m and its blade force at standstill 1 ÷ 0.5 = 2 N, the jet's.
/// Then the story's Run cases on the production engine (epics.md row-source intake): spin-up, store debit, power bound, a reversed
/// rotor, the cart's momentum, the root branch, cut-in, and an oblique source.</summary>
public sealed class RotaryCaptureRowTests
{
    private const float Step = 1f / 480f;
    private const float Target = 4f, Damping = .25f, Pitch = .5f;
    private const uint Declaration = 9, Rotor = 1, Base = 2, Nozzle = 3;
    /// <summary>The L1 slot of the capture's one driving source.</summary>
    private const int Source = 5;
    /// <summary>The story's speed and charge tolerance for the capture's cases (1 %): a blade force or reaction that differs from the
    /// jet's by a gameplay-visible amount differs by far more.</summary>
    private const float Relative = .01f;

    /// <summary>The capture's record on the rotor's z axis, against the hinge base when <paramref name="baseEntry"/>: Declared(0, b, Ω),
    /// bounded above at its standstill impulse b·Ω·h.</summary>
    private static RowSourceRecord Record(bool baseEntry) =>
        new(RowSourceStep.Airflow, Declaration, 0, baseEntry ? 2 : 1, Rotor, Vector3.Zero, Vector3.UnitZ, Base, Vector3.Zero, -Vector3.UnitZ,
            0f, 0f, Damping, Target, RowBoundKind.BudgetResolved, 0f, 0f, Damping * Target * Step, BoxSide.Upper);

    // The capture's consumer set travels in its L2S record (Multi-Domain §4, Bound: L2S writes its effort limit and its consumer set,
    // one consumer per driving source; failure excluded: a capture turning its rotor while no source pays, or paid by the wrong source).
    // Two driving sources whose allocations carry 0.75 J and 0.25 J: the intake gives the row both consumers, L4 caps it at its
    // standstill impulse b·Ω·h and reserves its share λ_cap·(Ω + ε_v) from their payers 3 : 1. Control: the same record with no consumer
    // set has no payer: its cap is 0 on Ω's side, its resisting side stays open (a capture nobody pays still brakes; failure excluded:
    // an unpaid capture losing its brake and freewheeling) and it reserves nothing.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACapturesRecordCarriesItsConsumerSetIntoTheLedger(bool consumers)
    {
        var payers = new LedgerPayers();
        var first = payers.AddGrant(10f); var second = payers.AddGrant(10f);
        var intake = new RowSourceOverride();
        intake.Set(Record(false), consumers: consumers ? [new(first, .75f), new(second, .25f)] : null);
        var records = new List<RowSourceRecord>(); var column = new List<LedgerConsumer>();
        intake.Apply(0, records, column);
        var table = new RowTable();
        var bodies = new RowBodyTable();
        bodies.Add(Rotor, 1f, Quaternion.Identity, new(1f), Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        RowSourceAssembly.Add(table, bodies, Assert.Single(records), column.ToArray(), Step);
        new BudgetResolver().Resolve(table, payers, Step);
        Assert.NotEqual(RowPasses.None, table.PassMask[0]);
        if (!consumers)
        {
            Assert.Equal((float.NegativeInfinity, 0f, 0f), (table.Lower[0], table.Upper[0], payers.Reserved[first] + payers.Reserved[second]));
            return;
        }
        Assert.Equal(Damping * Target * Step, table.ImpulseCap[0], Damping * Target * Step * 1e-5f);
        Assert.Equal(table.ImpulseCap[0] * (Target + DriveLedger.DriveResidual), payers.Reserved[first] + payers.Reserved[second], 1e-9f);
        Assert.Equal(3f, payers.Reserved[first] / payers.Reserved[second], 3e-5f);
    }

    // Only the driving part is the jet's impulse, applied one substep late along the flow axis with its pair on the nozzle (Multi-Domain
    // §4, Reaction; failure excluded: a nozzle not reacting to the jet it delivers, a fan-on-a-cart gaining momentum from its own
    // jet, a rotor turned twice, by the row and by a blade force about its hinge, or a reaction in a Run's first substep). A rotor held
    // at 0 rad/s (inverse inertia 10⁻⁶ kg⁻¹·m⁻², the drive's hold) under the capture: its row pushes at its bound, 1 N·m × h, and L8
    // records the blade impulse 1 N·m × h ÷ p = 2 N × h; before that record (a Run's first substep) the blade impulse is 0, and a
    // substep whose capture emits no row records none. Applied over one branch whose flow axis is the hinge axis: the rotor is pushed
    // along the axis with 2 N × h and the nozzle back with as much, their summed momentum and moment zero, and the rotor's moment about
    // its hinge axis zero.
    [Fact]
    public void TheDrivingPartReactsOnTheNozzleInTheNextSubstep()
    {
        var reactions = new CaptureReactions();
        Assert.Equal(0f, reactions.BladeImpulse(Declaration));
        var (table, impulses, _) = Solve(rotorSpin: 0f, baseInverse: 0f);
        reactions.Emit(Declaration, Pitch, Target, [Source]);
        reactions.Commit(table, impulses, new float[table.Count]);
        var blade = reactions.BladeImpulse(Declaration);
        Assert.Equal(2f * Step, blade, 2f * Step * Relative);
        var branch = new CaptureBranch(Rotor, Vector3.Zero, Nozzle, new(0f, 0f, -1f), new(.3f, 0f, .05f), Vector3.UnitZ, 2f, Base, Vector3.UnitZ);
        var pairs = new BodyImpulse[3];
        Assert.Equal(3, CaptureReactions.Impulses(blade, Target, [branch], pairs));
        Assert.Equal((Rotor, Nozzle, Base), (pairs[0].Body, pairs[1].Body, pairs[2].Body));
        Assert.Equal(-blade, pairs[1].Translational.Z, blade * 1e-6f);
        Assert.Equal(Vector3.Zero, pairs[0].Translational + pairs[1].Translational);
        var moment = pairs[0].Moment + Vector3.Cross(branch.RotorCentre, pairs[0].Translational) + pairs[1].Moment +
            Vector3.Cross(branch.NozzleCentre, pairs[1].Translational) + pairs[2].Moment;
        Assert.True(moment.Length() <= blade * 1e-6f, $"net moment {moment}");
        Assert.Equal(0f, pairs[0].Moment.Z);
        Assert.Equal(Vector3.Zero, pairs[2].Moment);
        reactions.Commit(table, impulses, new float[table.Count]);
        Assert.Equal(0f, reactions.BladeImpulse(Declaration));
    }

    // The reaction pair's budget is the row's unspent reserved share (Multi-Domain §4, Reaction; coordinator ruling E-2 of
    // 11 December 2026; failure excluded: a nozzle's recoil spending energy no store paid). The held rotor's row at its bound
    // λ_cap = b·Ω·h reserves λ_cap·(Ω + ε_v) = (0.25 × 4 ÷ 480) × 4.0001 J from its one source; with 0.005 J debited the source's
    // unspent part is that less 0.005 J, recorded against its L1 slot for the next substep, and none once the row records nothing.
    [Fact]
    public void TheReactionPairsBudgetIsTheRowsUnspentReservedShare()
    {
        var reactions = new CaptureReactions();
        var (table, impulses, _) = Solve(rotorSpin: 0f, baseInverse: 0f);
        var debits = new float[table.Count];
        debits[0] = .005f;
        reactions.Emit(Declaration, Pitch, Target, [Source]);
        reactions.Commit(table, impulses, debits);
        var share = Assert.Single(reactions.Shares(Declaration).ToArray());
        var reserved = Damping * Target * Step * (Target + DriveLedger.DriveResidual);
        Assert.Equal(Source, share.Source);
        // f32 rounding of four products, 2⁻²⁰ of the reserved share: far below any energy a body could show.
        Assert.Equal(reserved - .005f, share.Unspent, reserved / (1 << 20));
        reactions.Commit(table, impulses, debits);
        Assert.Empty(reactions.Shares(Declaration).ToArray());
    }

    // The pair's scale is the largest s ∈ [0, 1] whose work K₁s + K₂s² stays within the budget (Multi-Domain §4, Reaction): from rest
    // (K₁ = 0, K₂ = 1 J) a 0.25 J budget gives s = 0.5; a 2 J budget admits the whole pair; a pair that brakes the bodies
    // (K₁ = −1 J, K₂ = 0.5 J, work −0.5 J at s = 1) needs no budget.
    [Theory]
    [InlineData(0f, 1f, .25f, .5f)]
    [InlineData(0f, 1f, 2f, 1f)]
    [InlineData(-1f, .5f, 0f, 1f)]
    public void TheReactionPairIsScaledToItsBudget(float k1, float k2, float budget, float scale) =>
        // The closed-form root in f32: 2⁻²⁰ relative is rounding, far below a visible change of a jet's push.
        Assert.Equal(scale, CaptureReactions.PairScale(k1, k2, budget), 1f / (1 << 20));

    // The resisting part reacts into the hinge base, never onto a nozzle (Multi-Domain §4, Reaction; failure excluded: a resisting
    // impulse reacted onto the nozzle, pulling a cart-mounted fan toward the windmill with 3.5 times its own jet force). The rotor held
    // at 18 rad/s, faster than Ω, on a free hinge base of inverse inertia 1 kg⁻¹·m⁻²: the row's impulse b·h·(Ω − 18) = −3.5 N·m × h is
    // all resisting, so L8 records no blade impulse and no branch is pushed, while the base turns with the reaction: +3.5 N·m × h of
    // angular momentum about the hinge axis.
    [Fact]
    public void TheResistingPartReactsIntoTheHingeBase()
    {
        var reactions = new CaptureReactions();
        var (table, impulses, bodies) = Solve(rotorSpin: 18f, baseInverse: 1f);
        Assert.True(impulses[0] < 0f, $"resisting λ {impulses[0]}");
        reactions.Emit(Declaration, Pitch, Target, [Source]);
        reactions.Commit(table, impulses, new float[table.Count]);
        Assert.Equal(0f, reactions.BladeImpulse(Declaration));
        var branch = new CaptureBranch(Rotor, Vector3.Zero, Nozzle, new(0f, 0f, -1f), new(.3f, 0f, .05f), Vector3.UnitZ, 2f, Base, Vector3.UnitZ);
        Assert.Equal(0, CaptureReactions.Impulses(reactions.BladeImpulse(Declaration), Target, [branch], new BodyImpulse[3]));
        Assert.Equal(3.5f * Step, bodies.Spin[bodies.IndexOf(Base)].Z, 3.5f * Step * Relative);
    }

    // The blade impulse is shared over the driving branches in proportion to their aligned standstill loads, and a branch whose load
    // points against Ω carries none (Multi-Domain §4, Reaction; failure excluded: a nozzle reacting more or less than its share of the
    // jet, or a branch blowing against the rotor pushed as if it drove it). Loads +3 N, +1 N and −2 N toward Ω > 0: the first two carry
    // 3 : 1 of the blade impulse, the third nothing. Toward Ω < 0 (control) only the third drives and carries all of it.
    [Theory]
    [InlineData(4f)]
    [InlineData(-4f)]
    public void TheBladeImpulseIsSharedByTheDrivingBranchesStandstillLoads(float target)
    {
        CaptureBranch Branch(uint nozzle, float load) =>
            new(Rotor, Vector3.Zero, nozzle, new(0f, 0f, -1f), Vector3.UnitX, Vector3.UnitZ, load, Base, Vector3.UnitZ);
        var pairs = new BodyImpulse[9];
        var count = CaptureReactions.Impulses(1f, target, [Branch(3, 3f), Branch(4, 1f), Branch(5, -2f)], pairs);
        var pushed = pairs.Take(count).Where(p => p.Body != Rotor && p.Body != Base).ToDictionary(p => p.Body, p => -p.Translational.Z);
        if (target > 0f)
        {
            Assert.Equal(6, count);
            Assert.Equal((.75f, .25f), (pushed[3], pushed[4]));
            Assert.False(pushed.ContainsKey(5));
            return;
        }
        Assert.Equal(3, count);
        Assert.Equal(1f, Assert.Single(pushed).Value);
    }

    // An oblique driving branch turns the rotor only through the capture row (Multi-Domain §4, Reaction; coordinator ruling of 11
    // December 2026; failure excluded: a Fan yawed against a Windmill whose cone covers its blades unequally spinning the rotor through
    // the blade impulse's moment about the hinge, a torque the drive ledger never charges). The Windmill's geometry: hinge axis x, its
    // ±y blade samples at (−0.12, ±0.42, 0) about the rotor's centre, a Fan yawed 30° about y (flow axis (cos 30°, 0, −sin 30°)) whose
    // cone loads the +y sample three times the −y one, so they share a 1 N·s blade impulse 3 : 1. Each sample's moment about x is
    // ∓0.42·sin 30° = ∓0.21 N·m per N·s, so the unpaid moment would be 0.75·(−0.21) + 0.25·0.21 = −0.105 N·m·s: none of it reaches
    // the rotor, the base takes all of it, and rotor, nozzle and base together still gain no momentum and no moment. Control: the same
    // shares on an aligned Fan (flow axis x) give the base nothing, since each sample's moment about x is zero.
    [Theory]
    [InlineData(30f, -.105f)]
    [InlineData(0f, 0f)]
    public void AnObliqueBranchsMomentAboutTheHingeReactsIntoTheBase(float yawDegrees, float baseMoment)
    {
        var yaw = yawDegrees * MathF.PI / 180f;
        var flow = new Vector3(MathF.Cos(yaw), 0f, -MathF.Sin(yaw));
        var nozzleCentre = new Vector3(-1.5f, .1f, .8f);
        CaptureBranch Branch(uint nozzle, float y, float load) =>
            new(Rotor, Vector3.Zero, nozzle, nozzleCentre, new(-.12f, y, 0f), flow, load * MathF.Cos(yaw), Base, Vector3.UnitX);
        var impulses = new BodyImpulse[6];
        var count = CaptureReactions.Impulses(1f, Target, [Branch(3, .42f, 3f), Branch(4, -.42f, 1f)], impulses);
        Assert.Equal(6, count);
        var rotorAxial = 0f; var baseAxial = 0f; var momentum = Vector3.Zero; var moment = Vector3.Zero;
        foreach (var impulse in impulses)
        {
            var centre = impulse.Body == Rotor || impulse.Body == Base ? Vector3.Zero : nozzleCentre;
            if (impulse.Body == Rotor) rotorAxial += impulse.Moment.X;
            if (impulse.Body == Base) baseAxial += impulse.Moment.X;
            momentum += impulse.Translational;
            moment += impulse.Moment + Vector3.Cross(centre, impulse.Translational);
        }
        // The moment's scale is the blade impulse times the sample radius, 0.42 N·m·s; 10⁻⁶ of it is rounding, far below a visible spin.
        Assert.Equal(0f, rotorAxial, 1e-6f);
        Assert.Equal(baseMoment, baseAxial, 1e-6f);
        Assert.True(momentum.Length() <= 1e-6f && moment.Length() <= 1e-6f, $"net momentum {momentum}, moment {moment}");
    }

    /// <summary>The story's 2 % Run tolerance on a speed or a store debit: a capture spinning up faster or slower than its damper, or
    /// billed other than its row's work, misses by far more.</summary>
    private const double Run = .02;

    private static readonly Quaternion AlongX = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);

    /// <summary>A rotor of axial inertia <paramref name="inertia"/> kg·m² on a continuous hinge along x (or, <paramref name="alongZ"/>,
    /// along z with identity frames, an exactly representable axis) at (2, 5, 0) m, owned by a static support, under a capture
    /// (p_max = 0.5 m/rad) whose samples are <paramref name="samples"/> (default: one of weight 1 at the rotor's centre). The 10 kg rotor
    /// mass keeps the reaction pair's work, ½(λ/p)²/m per substep, below 1 µJ.</summary>
    private static (GpuBodyId Rotor, RevoluteConstraintId Hinge, GpuBodyId Support) CaptureRotor(LawScene scene, float response,
        float maximumRate, float inertia, float cutIn, float spin, AirflowSample[]? samples = null, bool alongZ = false)
    {
        var support = scene.StaticBox(new(2, 5, 0), new(.05f));
        var rotor = scene.Sphere(new(2, 5, 0), .05f, 10, LawMaterial.Domino, default, alongZ ? new(0, 0, spin) : new(spin, 0, 0), 0, 0);
        scene.DeclareMassFrame(rotor, new(inertia));
        scene.Own(rotor, support);
        var frame = alongZ ? Quaternion.Identity : AlongX;
        var hinge = scene.Revolute(support, rotor, new(Vector3.Zero, frame), new(Vector3.Zero, frame), -MathF.PI, MathF.PI, 0,
            travel: RevoluteTravel.Continuous);
        scene.RotaryCapture(support, support, hinge, response, Pitch, cutIn, maximumRate, samples,
            [scene.ColliderOf(support), scene.ColliderOf(rotor)]);
        return (rotor, hinge, support);
    }

    /// <summary>The story's rig: a static nozzle 2 m from the rotor blowing along its hinge axis, +x (or +z, <paramref name="alongZ"/>)
    /// (flow speed 5 m/s, <paramref name="force"/> N, <paramref name="power"/> W) from a full 100 J store at the capture's one sample
    /// (weight 1, conductance F/u, alignment 1).</summary>
    private static (LawWorld World, GpuBodyId Rotor) CaptureRig(float force = 2f, float power = 20f, float response = 2f,
        float maximumRate = 10f, float inertia = .1f, float spin = 0f, bool alongZ = false)
    {
        var scene = new LawScene(false);
        var nozzle = scene.StaticBox(alongZ ? new(2, 5, -2) : new(0, 5, 0), new(.05f));
        var (rotor, _, _) = CaptureRotor(scene, response, maximumRate, inertia, 1f, spin, alongZ: alongZ);
        var store = scene.EnergyStore(nozzle, 100, 100);
        scene.Airflow(nozzle, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), force, 5,
            axis: alongZ ? Vector3.UnitZ : Vector3.UnitX, power: power);
        return (scene.Admit(), rotor);
    }

    private static double Debit(LawState state) => 100 - (double)Assert.Single(PhysicsGpuAbi.ReadEnergyStores(state.World)).Balance.Available;

    /// <summary>Steps <paramref name="world"/> <paramref name="ticks"/> ticks at 120 Hz: the rotor's spin about its hinge axis, x (or z,
    /// <paramref name="alongZ"/>), at 0.4 s (tick 48), its fastest spin and the final state.</summary>
    private static (float At, float Fastest, LawState Final) Spin(LawWorld world, GpuBodyId rotor, int ticks, bool alongZ = false)
    {
        var fastest = float.NegativeInfinity;
        var at = 0f;
        var final = world.Step(ticks, (tick, state) =>
        {
            var spin = alongZ ? state[rotor].Angular.Z : state[rotor].Angular.X;
            fastest = MathF.Max(fastest, spin);
            if (tick == 48) at = spin;
        });
        return (at, fastest, final);
    }

    // Spin-up, store debit and power bound (story row-source intake): Ω = g·R₀, p = p_max and b = p·R₀ ÷ Ω = 0.25 N·m·s, so from rest
    // the rotor turns up as Ω·(1 − e^(−b·t/I)), Ω·(1 − e^(−1)) at I/b = 0.4 s, never above Ω (+ ε_v, the kernel residual), and by 2 s
    // the store is debited the row's work, ½·I·(Ω·(1 − e^(−5)))² + h·b·Ω²/4 (the charge's excess over each substep's kinetic gain),
    // and nothing else. 20 W: R₀ = 2 N, Ω = 4 rad/s, 2.53 rad/s and 0.791 J. 6 W: the allocation is scaled to 6 W ÷ 5 m/s = 1.2 N,
    // Ω = 2.4 rad/s, 1.52 rad/s and 0.285 J (failure excluded: a capture taking more than its source's power allows, or a store
    // debited the jet's output at flow speed, u·R, about 13.6 J by 2 s).
    [Theory]
    [InlineData(20f, 4f)]
    [InlineData(6f, 2.4f)]
    public void FromRestTheRowSpinsTheRotorUpAndTheStorePaysItsWork(float power, float target)
    {
        var (world, rotor) = CaptureRig(power: power);
        const double inertia = .1, b = .25, h = 1.0 / 480;
        var at = target * (1 - Math.Exp(-1));
        var final = target * (1 - Math.Exp(-5));
        var debit = .5 * inertia * final * final + h * b * target * target / 4;
        var (spun, fastest, result) = Spin(world, rotor, 240);
        Assert.InRange(spun, at * (1 - Run), at * (1 + Run));
        Assert.InRange(fastest, 0f, target + 1e-4f);
        Assert.InRange(Debit(result), debit * (1 - Run), debit * (1 + Run));
    }

    // Bound (story row-source intake): a rotor started at −2 rad/s, turned backward against the jet, where the damper alone would
    // push with b·(Ω − ω) = 1.5 N·m, is pushed at the row's bound, its standstill torque 1 N·m: −2 + (1 N·m ÷ 0.1 kg·m²) × 0.1 s =
    // −1.0 rad/s at 0.1 s (within 0.1 rad/s; the unbounded damper gives −0.67 rad/s), and the store pays nothing for the row while
    // the rotor turns backward, its charge being negative; only the reaction pair's work, under 0.1 mJ, is charged (failure excluded: a
    // resisting row billed to its source, about 0.15 J here, or a blade force above the jet's allocation).
    [Fact]
    public void ABackwardRotorIsPushedAtTheStandstillTorqueAndBillsNothing()
    {
        var (world, rotor) = CaptureRig(spin: -2f);
        var result = world.Step(12);
        Assert.InRange(result[rotor].Angular.X, -1.1f, -.9f);
        Assert.InRange(Debit(result), 0, 1e-4);
    }

    // Root branch (story row-source intake): g = 10 rad/s/N and Ω_max = 20 rad/s on 0.01 kg·m² give Ω = 20 rad/s, where the branch at
    // p_max no longer pushes, so p is the root 5 ÷ 20 = 0.25 m/rad and b = 0.25 × 2 ÷ 20 = 0.025 N·m·s: 20·(1 − e^(−1)) = 12.6 rad/s
    // at 0.4 s, never above 20 rad/s, and ½ × 0.01 × (20·(1 − e^(−5)))² + h·b·20²/4 = 1.98 J by 2 s (failure excluded: a capture above
    // cut-in left undriven on the root branch).
    [Fact]
    public void OnTheRootBranchTheRowStillDrivesTheRotor()
    {
        var (world, rotor) = CaptureRig(response: 10f, maximumRate: 20f, inertia: .01f);
        const double h = 1.0 / 480;
        var at = 20 * (1 - Math.Exp(-1));
        var final = 20 * (1 - Math.Exp(-5));
        var debit = .5 * .01 * final * final + h * .025 * 400 / 4;
        var (spun, fastest, result) = Spin(world, rotor, 240);
        Assert.InRange(spun, at * (1 - Run), at * (1 + Run));
        Assert.InRange(fastest, 0f, 20f + 1e-4f);
        Assert.InRange(Debit(result), debit * (1 - Run), debit * (1 + Run));
    }

    // Cut-in (story row-source intake): a 0.5 N source (R₀ = 0.5 N, below F_cut = 1 N) leaves only the passive damper
    // Declared(0, p_max ÷ g = 0.25 N·m·s, 0), so a rotor spun to 2 rad/s slows as 2·e^(−2.5·t), 0.736 rad/s at 0.4 s, never driven,
    // and the store pays nothing. At exactly 1 N (R₀ = F_cut) the capture drives the rotor from rest toward Ω = 2 rad/s with
    // b = 0.25 N·m·s, 2·(1 − e^(−1)) = 1.26 rad/s at 0.4 s; at 0.99 N it stays at rest and pays nothing (failure excluded: a windmill
    // capturing below its cut-in force, or not at it). The rig's hinge and flow are along z with identity frames, an exactly
    // representable axis, so R₀ is the aligned rest force itself, not one rounded by a quarter-turn quaternion's alignment.
    [Theory]
    [InlineData(.5f, 2f, .7358f)]
    [InlineData(1f, 0f, 1.2642f)]
    [InlineData(.99f, 0f, 0f)]
    public void TheCaptureDrivesFromItsCutInForceAndOnlyDampsBelowIt(float force, float spin, float at)
    {
        var (world, rotor) = CaptureRig(force: force, spin: spin, alongZ: true);
        var (spun, fastest, result) = Spin(world, rotor, 48, alongZ: true);
        Assert.InRange(spun, at * (1 - (float)Run), at * (1 + (float)Run));
        if (force < 1f)
        {
            Assert.InRange(fastest, 0f, spin);
            Assert.Equal(0, Debit(result));
        }
        else Assert.True(Debit(result) > 0);
    }

    // Nozzle reaction (story row-source intake): the same source on a free 100 kg cart on a frictionless guide along its flow axis
    // (the delivered ABI applies no ambient reaction), the capture's rotor held through a 1 : 1 coupling by a drive (10 N·m, maximum
    // 20 rad/s, on a 300 W source; a capture's own hinge admits no drive). Held at 0 rad/s, the row's driving part b·Ω·h = 1 N·m × h
    // pushes the blades with 2 N, the jet's whole force, so after 1 s the cart's momentum away from the windmill is 2 N·s less one
    // substep's lag (4.2 mN·s) and the 0.2 % loss of demand as the cart recedes, 1.99 N·s (within 2 %). Held at 18 rad/s, faster than
    // Ω, the row's impulse 0.25 × (4 − 18) N·m × h is all resisting and reacts into the hinge base, so the cart's momentum stays within
    // 0.02 N·s, 1 % of its jet's (failure excluded: a resisting impulse pulling the fan toward the windmill with 7 N, or a nozzle not
    // reacting to the jet it delivers).
    [Theory]
    [InlineData(0f, -1.99f, .04f)]
    [InlineData(18f, 0f, .02f)]
    public void ACartMountedSourceRecoilsOnlyFromTheRowsDrivingPart(float held, float momentum, float tolerance)
    {
        var scene = new LawScene(false);
        var anchor = scene.StaticBox(new(0, 5, -1), new(.05f));
        var cart = scene.Box(new(0, 5, 0), new(.1f), 100, LawMaterial.Domino, gravity: 0);
        var guide = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2);
        scene.Prismatic(anchor, cart, new(new(0, 0, 1), guide), new(Vector3.Zero, guide), -10, 10, 0, 0, ConnectedCollision.Disabled);
        var (_, hinge, support) = CaptureRotor(scene, 2f, 10f, .1f, 1f, held);
        var driver = scene.Sphere(new(2, 5, 1), .05f, 10, LawMaterial.Domino, default, new(held, 0, 0), 0, 0);
        scene.DeclareMassFrame(driver, new(.1f));
        scene.Own(driver, support);
        var driven = scene.Revolute(support, driver, new(new(0, 0, 1), AlongX), new(Vector3.Zero, AlongX), -MathF.PI, MathF.PI, 0,
            travel: RevoluteTravel.Continuous);
        scene.Transmission(new(hinge), new(driven), 1);
        scene.RevoluteDrive(driven, held, 10, 20);
        scene.Consumer(support, scene.LimitedSource(scene.StaticBox(new(-3, 5, 3), new(.1f)), 1e6f, 300f), SupplyConsumer.Revolute(driven));
        var store = scene.EnergyStore(cart, 100, 100);
        scene.Airflow(cart, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), 2, 5);
        var result = scene.Admit().Step(120, supplied: true);
        Assert.InRange(100 * result[cart].Velocity.X, momentum - tolerance, momentum + tolerance);
    }

    // An oblique source turns the rotor only through the capture row (Multi-Domain §4, Reaction; coordinator ruling of 11 December
    // 2026). A capture with two blade samples at (−0.12, ±0.42, 0) m (weight 0.5 each) on the story's rotor, under the story's source
    // yawed 30° about y (flow axis (cos 30°, 0, −sin 30°)) through the +y sample, 2 m from it: its cone (radius 0.4 m there) misses the
    // −y sample, 0.84 m off its axis, so the blades are covered unequally. The one branch's aligned load is cos 30° × 0.2 N·s/m × 5 m/s
    // = 0.866 N = R₀, Ω = 2 × 0.866 = 1.732 rad/s, p = p_max (the branch still pushes there) and b = 0.5 × 0.866 ÷ 1.732 = 0.25 N·m·s:
    // the rotor reaches 1.732·(1 − e^(−1)) = 1.095 rad/s at 0.4 s. Were the blade impulse's moment about the hinge, 0.42 × sin 30° =
    // 0.21 N·m per N·s against Ω, to reach the rotor, the net torque would be 0.58·b·(Ω − ω) and the rotor would reach 0.76 rad/s
    // (failure excluded: a torque the drive ledger never charges). Control: the same source aligned with the hinge (flow axis x)
    // through the same sample: R₀ = 1 N, Ω = 2 rad/s, b = 0.25 N·m·s, 1.264 rad/s at 0.4 s.
    [Theory]
    [InlineData(30f, 1.0948f)]
    [InlineData(0f, 1.2642f)]
    public void AnObliqueSourceTurnsTheRotorOnlyThroughTheRow(float yawDegrees, float at)
    {
        var yaw = yawDegrees * MathF.PI / 180f;
        var axis = new Vector3(MathF.Cos(yaw), 0, -MathF.Sin(yaw));
        var scene = new LawScene(false);
        var nozzle = scene.StaticBox(new Vector3(2 - .12f, 5.42f, 0) - 2 * axis, new(.05f));
        var (rotor, _, _) = CaptureRotor(scene, 2f, 10f, .1f, .1f, 0f, [new(new(-.12f, .42f, 0), .5f), new(new(-.12f, -.42f, 0), .5f)]);
        var store = scene.EnergyStore(nozzle, 100, 100);
        scene.Airflow(nozzle, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), 2, 5, axis: axis);
        var spun = scene.Admit().Step(48)[rotor].Angular.X;
        Assert.InRange(spun, at * (1 - (float)Run), at * (1 + (float)Run));
    }

    /// <summary>One substep of the capture's row on the rotor at <paramref name="rotorSpin"/> (inverse inertia 10⁻⁶, a held rotor) against
    /// a hinge base of inverse inertia <paramref name="baseInverse"/> (0: static), paid from an ample grant.</summary>
    // A capture whose target rate changes sign between substeps while its row is at its cap (a rotor reversed by its flow): its saved
    // bound side names the side that is now open, an infinite bound. The row enters free and meets its new cap, so the island is solved
    // (failure excluded: the infinite bound making the solve non-finite, discarding the whole island and its contacts and joints for the
    // substep). The rotor (1 kg·m²) turns at 2 rad/s against Ω in each substep, so the damper's free impulse b·(|Ω| + 2)·h passes its
    // cap b·|Ω|·h and the row ends at its bound on Ω's side, first upward, then downward.
    [Fact]
    public void ACaptureWhoseTargetFlipsSignAtItsCapIsSolvedOnItsNewSide()
    {
        var passes = new SubstepPasses();
        (RowStatus Status, float Impulse) Substep(float target)
        {
            var payers = new LedgerPayers();
            var grant = payers.AddGrant(10f);
            var table = new RowTable(); var bodies = new RowBodyTable();
            var against = new Vector3(0f, 0f, -2f * MathF.Sign(target));
            bodies.Add(Rotor, 1f, Quaternion.Identity, new(1f), Vector3.Zero, against, Vector3.Zero, against);
            RowSourceAssembly.Add(table, bodies, Record(false) with
            {
                TargetSpeed = target, EffortLimit = Damping * MathF.Abs(target) * Step,
                BoundSide = target > 0f ? BoxSide.Upper : BoxSide.Lower, ConsumerCount = 1,
            }, [new(grant, 10f)], Step);
            table.Sort();
            new BudgetResolver().Resolve(table, payers, Step);
            var diagnostics = new SolverDiagnostics();
            diagnostics.BeginTick(); diagnostics.BeginSubstep();
            passes.Push(table, bodies, Step, diagnostics);
            passes.Finish(table, bodies, Step, diagnostics, payers);
            return (passes.Status[0], passes.Impulse[0]);
        }
        var cap = Damping * Target * Step;
        Assert.Equal((RowStatus.AtUpperBound, cap), Substep(Target), new CapComparer(cap));
        Assert.Equal((RowStatus.AtLowerBound, -cap), Substep(-Target), new CapComparer(cap));
    }

    /// <summary>Compares a row's status exactly and its impulse within 10⁻⁵ of its cap (the f32 rounding of a one-row solve).</summary>
    private sealed class CapComparer(float cap) : IEqualityComparer<(RowStatus Status, float Impulse)>
    {
        public bool Equals((RowStatus Status, float Impulse) a, (RowStatus Status, float Impulse) b) =>
            a.Status == b.Status && MathF.Abs(a.Impulse - b.Impulse) <= 1e-5f * cap;

        public int GetHashCode((RowStatus Status, float Impulse) value) => value.Status.GetHashCode();
    }

    private static (RowTable Table, float[] Impulses, RowBodyTable Bodies) Solve(float rotorSpin, float baseInverse)
    {
        var payers = new LedgerPayers();
        var grant = payers.AddGrant(10f);
        var table = new RowTable(); var bodies = new RowBodyTable();
        bodies.Add(Rotor, 1f, Quaternion.Identity, new(1e-6f), Vector3.Zero, new(0f, 0f, rotorSpin), Vector3.Zero, new(0f, 0f, rotorSpin));
        var dynamicBase = baseInverse > 0f;
        if (dynamicBase)
            bodies.Add(Base, 1f, Quaternion.Identity, new(baseInverse), Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        RowSourceAssembly.Add(table, bodies, Record(dynamicBase) with { ConsumerCount = 1 }, [new(grant, 10f)], Step);
        table.Sort();
        var budgets = new BudgetResolver();
        budgets.Resolve(table, payers, Step);
        var passes = new SubstepPasses();
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick(); diagnostics.BeginSubstep();
        passes.Push(table, bodies, Step, diagnostics);
        passes.Finish(table, bodies, Step, diagnostics, payers);
        budgets.Charge(table, bodies, passes.Impulse, payers, diagnostics);
        return (table, passes.Impulse.ToArray(), bodies);
    }
}
