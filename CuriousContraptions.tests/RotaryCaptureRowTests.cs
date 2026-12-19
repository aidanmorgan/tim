using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The rotary capture's row (Multi-Domain §4, one mechanism; story ENGINE-ROW-KERNEL row-source intake, the capture's bound,
/// payment and nozzle reaction): a disabled source's jet on the production engine; then, through the solver kernel test interface on built
/// tables, the row's driving part recorded by L8 as the next substep's blade impulse, its pairing on the nozzle, and its resisting
/// part reacting into the hinge base. The capture of the story's rig: Ω = 4 rad/s, p = 0.5 m/rad,
/// b = p·R(p, 0) ÷ Ω = 0.25 N·m·s, so its standstill torque b·Ω is 1 N·m and its blade force at standstill 1 ÷ 0.5 = 2 N, the jet's.
/// Then the story's Run cases on the production engine (epics.md row-source intake): spin-up, store debit, power bound, a reversed
/// rotor, the cart's momentum (and, receding, its recoil bound by the row's unspent share), the root branch, cut-in, and an oblique
/// source.</summary>
public sealed class RotaryCaptureRowTests(ITestOutputHelper output)
{
    private const float Step = 1f / 480f;
    private const float Target = 4f, Damping = .25f, Pitch = .5f;
    private const uint Declaration = 9, Rotor = 1, Base = 2, Nozzle = 3;
    /// <summary>The L1 slot of the capture's one driving source.</summary>
    private const int Source = 5;
    /// <summary>The story's speed and charge tolerance for the capture's cases (1 %): a blade force or reaction that differs from the
    /// jet's by a gameplay-visible amount differs by far more.</summary>
    private const float Relative = .01f;
    /// <summary>The rigs' solid material, a literal (restitution 0.05, bounce threshold 0.1 m/s, friction 0.6, no rolling
    /// resistance), not a catalogue part's.</summary>
    private static readonly LawMaterial Solid = new(.05f, .1f, .6f, 0f);

    /// <summary>The capture's record on the rotor's z axis, against the hinge base when <paramref name="baseEntry"/>: Declared(0, b, Ω),
    /// bounded above at its standstill impulse b·Ω·h.</summary>
    private static RowSourceRecord Record(bool baseEntry) =>
        new(RowSourceStep.Airflow, Declaration, 0, baseEntry ? 2 : 1, Rotor, Vector3.Zero, Vector3.UnitZ, Base, Vector3.Zero, -Vector3.UnitZ,
            0f, 0f, Damping, Target, RowBoundKind.BudgetResolved, 0f, 0f, Damping * Target * Step, BoxSide.Upper);

    // A jet with no payable source delivers no flow, so its capture's rotor stays at rest and the switched-off source bills nothing
    // (Multi-Domain §1, drive ledger; owner ruling of 17 December 2026, "Swap for reachable Run", replacing the built no-consumer
    // record). The story's rig with its jet fed by a battery (100 W, 1000 J) through a supply route instead of a store, the battery
    // switched off. Prediction: over 0.4 s the rotor stays at 0 rad/s, within 0.02 rad/s (Untouched Motion's 10⁻³ m/s at the 0.05 m
    // rotor's surface), and the battery is debited 0 J in every tick and still holds its 1000 J (failures excluded: flow granted to a
    // jet with no payable source, its capture turning the rotor up to 2.53 rad/s by 0.4 s as the paid control does; a disabled source
    // billed, any debit above 0). With no flow the capture emits no driving source, so this Run does not reach the capture's
    // consumer-set rule; the built record's no-consumer defects were removed on the owner's ruling (run log E13). Control, the same rig
    // switched on: the jet, 2 N at 5 m/s rated 10 W, allocates its whole 2 N (R₀ = 2 N, Ω = 4 rad/s, b = 0.25 N·m·s), so the rotor
    // turns up as 4·(1 − e^(−1)) = 2.53 rad/s at 0.4 s, asserted above half that, and the battery pays the rotor's kinetic energy,
    // ½ × 0.1 kg·m² × (2.53 rad/s)² = 0.320 J (plus h·b·Ω²/4, 2 mJ), within 2 % (failure excluded: the jet's output billed at flow
    // speed, u·R·t = 4 J). reversed declares the bodies in the opposite order: the battery, the rotor, its support, then the nozzle.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADisabledSourcesJetDrivesNothingAndBillsNothing(bool reversed)
    {
        var unpaid = BatteryCapture(reversed, ElectricalEnable.Disabled);
        output.WriteLine($"unpaid: |ω| ≤ {unpaid.Fastest:E3} rad/s, largest debit {unpaid.LargestDebit:E3} J, balance {unpaid.Balance} J");
        Assert.True(unpaid.Fastest <= .02f, $"the disabled source's jet turned the rotor to {unpaid.Fastest:F4} rad/s");
        Assert.Equal(0f, unpaid.LargestDebit);
        Assert.Equal(1000d, unpaid.Balance);
        var paid = BatteryCapture(reversed, ElectricalEnable.Enabled);
        output.WriteLine($"paid: ω {paid.Final:F4} rad/s, kinetic {paid.Kinetic:F4} J, debited {paid.Debited:F4} J");
        Assert.True(paid.Final > .5f * 2.53f, $"control: the paid capture turned its rotor to only {paid.Final:F4} rad/s");
        Assert.True(Math.Abs(paid.Debited - paid.Kinetic) <= .02 * paid.Kinetic,
            $"control: the battery paid {paid.Debited:F4} J for {paid.Kinetic:F4} J of rotor kinetic energy");
    }

    /// <summary>The story's rig with its jet fed by a battery through a supply route (<see cref="LawScene.ElectricalAirflow"/>: a static
    /// nozzle at (0, 5, 0) m blowing +x, 2 N at 5 m/s, rated 10 W, from a 100 W, 1000 J source on a static battery, authored
    /// <paramref name="enabled"/>), stepped 48 ticks (0.4 s): the rotor's largest |ω| and final spin about its hinge axis, its
    /// final axial kinetic energy, and the battery's largest tick debit, total debit and final balance. <paramref name="reversed"/>
    /// declares the bodies in the opposite order: the battery, the rotor, its support, then the nozzle.</summary>
    private static (float Fastest, float Final, double Kinetic, float LargestDebit, double Debited, double Balance) BatteryCapture(
        bool reversed, ElectricalEnable enabled)
    {
        var scene = new LawScene(false);
        GpuBodyId battery = default, nozzle = default, rotor = default;
        LawScene.InOrder(reversed,
            () => nozzle = scene.StaticBox(new(0, 5, 0), new(.05f)),
            () => rotor = CaptureRotor(scene, 2f, 10f, .1f, 1f, 0f, reversed: reversed).Rotor,
            () => battery = scene.StaticBox(new(-3, 5, 3), new(.1f)));
        scene.ElectricalAirflow(nozzle, scene.Source(battery, enabled), 2f, 5f);
        var (fastest, largest, debited, balance) = (0f, 0f, 0d, 0d);
        // Stepped with no source held, so the battery keeps its authored enable.
        var final = scene.Admit().Step(48, (_, state) =>
        {
            fastest = MathF.Max(fastest, MathF.Abs(state[rotor].Angular.X));
            var sources = PhysicsGpuAbi.ReadElectrical(state.World);
            var read = Enumerable.Range(0, sources.Count).Select(i => sources[i]).Single(source => source.Owner == battery);
            largest = MathF.Max(largest, read.Debit.Value);
            debited += read.Debit.Value;
            balance = read.Balance.Bulk + (double)read.Balance.Remainder;
        }, supplied: true);
        var spin = final[rotor].Angular.X;
        return (fastest, spin, .5 * .1 * spin * spin, largest, debited, balance);
    }

    // Only the driving part is the jet's impulse, applied one substep late along the flow axis with its pair on the nozzle (Multi-Domain
    // §4, Reaction; failure excluded: a nozzle not reacting to the jet it delivers, a fan-on-a-cart gaining momentum from its own
    // jet, a rotor turned twice, by the row and by a blade force about its hinge, or a reaction in a Run's first substep). A rotor held
    // at 0 rad/s (inverse inertia 10⁻⁶ kg⁻¹·m⁻², the drive's hold) under the capture: its row pushes at its bound, 1 N·m × h, and L8
    // records the blade impulse 1 N·m × h ÷ p = 2 N × h; before that record (a Run's first substep) the blade impulse is 0, and a
    // substep whose capture emits no row records none. Applied over one branch whose flow axis is the hinge axis: the rotor is pushed
    // along the axis with 2 N × h and the nozzle back with as much, their summed momentum and moment zero, and the rotor's moment about
    // its hinge axis zero. Tolerances: the nozzle's push within 1 % of the blade impulse (a nozzle not reacting misses by all of it);
    // the net moment within 0.01 m × the blade impulse (the blade impulse applied at the 0.3 m sample without its balancing moment
    // leaves 0.3 m × the blade impulse, so 0.01 m sits well inside half of it).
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
        Assert.Equal(-blade, pairs[1].Translational.Z, blade * Relative);
        Assert.Equal(Vector3.Zero, pairs[0].Translational + pairs[1].Translational);
        var moment = pairs[0].Moment + Vector3.Cross(branch.RotorCentre, pairs[0].Translational) + pairs[1].Moment +
            Vector3.Cross(branch.NozzleCentre, pairs[1].Translational) + pairs[2].Moment;
        Assert.True(moment.Length() <= blade * .01f, $"net moment {moment}");
        Assert.Equal(0f, pairs[0].Moment.Z);
        Assert.Equal(Vector3.Zero, pairs[2].Moment);
        reactions.Commit(table, impulses, new float[table.Count]);
        Assert.Equal(0f, reactions.BladeImpulse(Declaration));
    }

    // The pair's scale is the largest s ∈ [0, 1] whose work K₁s + K₂s² stays within the budget (Multi-Domain §4, Reaction): from rest
    // (K₁ = 0, K₂ = 1 J) a 0.25 J budget gives s = 0.5; a 2 J budget admits the whole pair; a pair that brakes the bodies
    // (K₁ = −1 J, K₂ = 0.5 J, work −0.5 J at s = 1) needs no budget.
    [Theory]
    [InlineData(0f, 1f, .25f, .5f)]
    [InlineData(0f, 1f, 2f, 1f)]
    [InlineData(-1f, .5f, 0f, 1f)]
    public void TheReactionPairIsScaledToItsBudget(float k1, float k2, float budget, float scale) =>
        // The nearest failure (the whole pair where half is due, or half where the whole is due) misses by 0.5; ±0.01 sits well
        // inside half of it, and a jet's push 1 % off is not visible.
        Assert.Equal(scale, CaptureReactions.PairScale(k1, k2, budget), .01f);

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
        // ±0.01 N·m·s (and N·s): the nearest failure, the unpaid −0.105 N·m·s moment reaching the rotor or missing the base, misses by
        // 0.105 N·m·s, and a nozzle not reacting leaves 1 N·s of momentum; 0.01 sits well inside half of either.
        Assert.Equal(0f, rotorAxial, .01f);
        Assert.Equal(baseMoment, baseAxial, .01f);
        Assert.True(momentum.Length() <= .01f && moment.Length() <= .01f, $"net momentum {momentum}, moment {moment}");
    }

    /// <summary>The story's 2 % Run tolerance on a speed or a store debit: a capture spinning up faster or slower than its damper, or
    /// billed other than its row's work, misses by far more.</summary>
    private const double Run = .02;

    private static readonly Quaternion AlongX = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);

    /// <summary>A rotor of axial inertia <paramref name="inertia"/> kg·m² on a continuous hinge along x (or, <paramref name="alongZ"/>,
    /// along z with identity frames, an exactly representable axis) at (2, 5, 0) m, owned by a static support, under a capture
    /// (p_max = 0.5 m/rad) whose samples are <paramref name="samples"/> (default: one of weight 1 at the rotor's centre). The 10 kg rotor
    /// mass keeps the reaction pair's work, ½(λ/p)²/m per substep, below 1 µJ. <paramref name="reversed"/> declares the rotor before its
    /// support.</summary>
    private static (GpuBodyId Rotor, RevoluteConstraintId Hinge, GpuBodyId Support) CaptureRotor(LawScene scene, float response,
        float maximumRate, float inertia, float cutIn, float spin, AirflowSample[]? samples = null, bool alongZ = false,
        bool reversed = false)
    {
        GpuBodyId Rotor() =>
            scene.Sphere(new(2, 5, 0), .05f, 10, Solid, default, alongZ ? new(0, 0, spin) : new(spin, 0, 0), 0, 0);
        // Reversed, the rotor is declared before its support, so it takes the lower body handle.
        var first = reversed ? Rotor() : default;
        var support = scene.StaticBox(new(2, 5, 0), new(.05f));
        var rotor = reversed ? first : Rotor();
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

    /// <summary>The root-branch rotor (g = 10 rad/s/N, Ω_max = 20 rad/s, 0.01 kg·m²) under the story's source (flow speed 5 m/s, 2 N,
    /// 20 W, from a full 100 J store) on a free 100 kg nozzle box without gravity 2 m on the rotor's +x side, blowing along −x
    /// (alignment −1, a negative target) while it moves toward the rotor at 2.5 m/s. <paramref name="reversed"/>: the rotor, before its
    /// support, then the nozzle (forward: the nozzle, then the support and the rotor).</summary>
    private static (LawWorld World, GpuBodyId Rotor) ApproachingNozzleRig(bool reversed)
    {
        var scene = new LawScene(false);
        GpuBodyId Nozzle() => scene.Box(new(4, 5, 0), new(.05f), 100, Solid, velocity: new(-2.5f, 0, 0), gravity: 0);
        var first = reversed ? default : Nozzle();
        var (rotor, _, _) = CaptureRotor(scene, 10f, 20f, .01f, 1f, 0f, reversed: reversed);
        var nozzle = reversed ? Nozzle() : first;
        var store = scene.EnergyStore(nozzle, 100, 100);
        scene.Airflow(nozzle, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), 2f, 5, axis: -Vector3.UnitX, power: 20f);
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

    // An approaching nozzle's row, its energy term binding toward a negative target (T6, test-quality-cleanup A): the row's cap is
    // λ_cap = min(b·|Ω|·h, E_c ÷ (|Ω| + ε_v)) (Multi-Domain §4, one mechanism; ε_v = 10⁻⁴ rad/s, Solver Annex) on Ω's side. The nozzle
    // now blows along −x from the rotor's +x side (Ω negative) while it closes at 2.5 m/s, so the jet meets the blades at a slip of
    // 7.5 m/s: its 3 N demand is held to its 2 N rating (allocation 2 N × h, conductance scaled to 2/7.5 N·s/m), R₀ = −2 N, Ω = −20 rad/s
    // (Ω_max), the root pitch 7.5 ÷ 20 = 0.375 m/rad and b = 0.375 × 2 ÷ 20 = 0.0375 N·m·s, a standstill torque of 0.75 N·m; the
    // allocation carries E_c = 2 N × h × 5 m/s a substep, so the energy term is 10 W ÷ 20.0001 rad/s = 0.50 N·m, which binds while the
    // damper would push harder (|ω| below 6.67 rad/s). From rest the 0.01 kg·m² rotor turns toward Ω (negative). The energy term binds
    // in every substep of the 0.1 s window (|ω| stays below 6.67 rad/s), so the rotor's angular momentum after 0.1 s equals the energy
    // term's allowance, the allocation's 2 N × 5 m/s over the declared Ω_max = 20 rad/s for 0.1 s, 0.05 N·m·s (predicted 48 substeps of
    // 10 W × h ÷ 20.0001 rad/s, 0.049999 N·m·s, −5.0 rad/s), within the story's 2 % Run tolerance on each side. Failures, each against
    // the 0.05 N·m·s allowance: the cap without its allocation term, or a bound on the positive side leaving the row free toward Ω: the
    // damper alone turns the rotor at −20 × (1 − e^(−0.0375 × 0.1 ÷ 0.01)) = −6.25 rad/s, 0.0625 N·m·s, 25 % above; an under-paid
    // row whose energy term reads the conductance's force at flow speed, 2/7.5 N·s/m × 5 m/s = 1.33 N, not its 2 N allocation, carries
    // E_c = 1.33 N × h × 5 m/s and turns the rotor to 0.0333 N·m·s, 33 % below; one paid half its allocation, 0.025 N·m·s, 50 % below;
    // an unpaid row leaves the rotor at rest. The smallest gap, 25 %, puts 2 % inside half of it. (With a static nozzle the slip is the
    // flow speed and the two terms coincide on the root branch.) Both declaration orders (epics.md ENGINE-ROW-KERNEL, declaration-order
    // variations): reversed, the rotor, before its support, then the nozzle; predicted the same reading, the row's bound depending on
    // no handle.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnApproachingNozzlesRowIsBoundByItsEnergyTermTowardANegativeTarget(bool reversed)
    {
        const float rating = 2f, flow = 5f, seconds = .1f, maximumRate = 20f, inertia = .01f;
        var allowed = rating * flow * seconds / maximumRate;
        var (world, rotor) = ApproachingNozzleRig(reversed);
        var spin = world.Step(12)[rotor].Angular.X;
        output.WriteLine($"spin {spin} rad/s, angular momentum {inertia * -spin} N·m·s against the allowance {allowed} N·m·s");
        Assert.True(spin < 0f, $"the rotor turns at {spin} rad/s, not toward its negative target");
        Assert.InRange(inertia * -spin, allowed * (1 - (float)Run), allowed * (1 + (float)Run));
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
    public void ACartMountedSourceRecoilsOnlyFromTheRowsDrivingPart(float held, float momentum, float tolerance) =>
        Assert.InRange(CartRecoil(held, 0f, 1f, 120), momentum - tolerance, momentum + tolerance);

    // The reaction pair's budget is the row's unspent reserved share (Multi-Domain §4, Reaction; coordinator ruling E-2 of 11 December
    // 2026; failure excluded: a nozzle's recoil spending energy no store paid, or the energy the row already spent on the rotor). The
    // cart rig above, its cart receding from the windmill at 3 m/s, so the jet meets the blades at a slip of 2 m/s: R₀ = 2 N ÷ 5 m/s ×
    // 2 m/s = 0.8 N (the capture's cut-in lowered to 0.5 N, below it), Ω = 2 rad/s/N × 0.8 N = 1.6 rad/s, p = 0.5 m/rad and b = 0.25
    // N·m·s. The pair's work on the receding cart, its blade impulse times 3 m/s, exceeds its budget, so the budget sets the recoil:
    // a substep's pair adds its budget to the cart's kinetic energy, budget ÷ 3 m/s of momentum away from the windmill. Control, the
    // rotor held at 0 rad/s: the row spends nothing on the rotor, so the budget is its whole reserved share, b·Ω²·h (0.64 W), and after
    // 0.75 s the cart has gained 0.64 W ÷ 3 m/s × 0.75 s = 0.16 N·s (less one substep's lag), asserted within 10 % (an unbounded pair
    // pushes with its whole 0.8 N blade force, 0.6 N·s). Held at Ω/2 = 0.8 rad/s the row spends b·(Ω − ω)·ω = 0.16 W on the rotor, so
    // the budget is 0.48 W and the recoil 0.12 N·s, 0.75 of the control's. Failure: a budget that does not take off the row's debit
    // reads 1.0 of the control's; an unbounded pair, its 0.4 N blade force against the control's 0.8 N, 0.5; ±0.1 sits inside half
    // the nearer 0.25 gap. The 2.25 m the cart travels keeps the rotor within the jet's 5 m reach.
    [Fact]
    public void ARecedingCartsRecoilIsBoundByTheRowsUnspentShare()
    {
        var control = CartRecoil(0f, -3f, .5f, 90);
        var halfway = CartRecoil(.8f, -3f, .5f, 90);
        output.WriteLine($"recoil held at 0 rad/s {control} N·s; at 0.8 rad/s {halfway} N·s; ratio {halfway / control}");
        Assert.InRange(control, -.176f, -.144f);
        Assert.InRange(halfway / control, .65f, .85f);
    }

    /// <summary>The story's source on a free 100 kg cart (no gravity) on a frictionless guide along its flow axis, +x, started at
    /// <paramref name="cartSpeed"/> m/s along x, 2 m from a capture's rotor (cut-in <paramref name="cutIn"/> N) held at
    /// <paramref name="held"/> rad/s through a 1 : 1 coupling by a drive (10 N·m, maximum 20 rad/s, on a 300 W source; a capture's own
    /// hinge admits no drive): the cart's momentum change along x after <paramref name="ticks"/> ticks (N·s).</summary>
    private static float CartRecoil(float held, float cartSpeed, float cutIn, int ticks)
    {
        var scene = new LawScene(false);
        var anchor = scene.StaticBox(new(0, 5, -1), new(.05f));
        var cart = scene.Box(new(0, 5, 0), new(.1f), 100, Solid, velocity: new(cartSpeed, 0, 0), gravity: 0);
        var guide = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2);
        scene.Prismatic(anchor, cart, new(new(0, 0, 1), guide), new(Vector3.Zero, guide), -10, 10, 0, 0, ConnectedCollision.Disabled);
        var (_, hinge, support) = CaptureRotor(scene, 2f, 10f, .1f, cutIn, held);
        var driver = scene.Sphere(new(2, 5, 1), .05f, 10, Solid, default, new(held, 0, 0), 0, 0);
        scene.DeclareMassFrame(driver, new(.1f));
        scene.Own(driver, support);
        var driven = scene.Revolute(support, driver, new(new(0, 0, 1), AlongX), new(Vector3.Zero, AlongX), -MathF.PI, MathF.PI, 0,
            travel: RevoluteTravel.Continuous);
        scene.Transmission(new(hinge), new(driven), 1);
        scene.RevoluteDrive(driven, held, 10, 20);
        scene.Consumer(support, scene.LimitedSource(scene.StaticBox(new(-3, 5, 3), new(.1f)), 1e6f, 300f), SupplyConsumer.Revolute(driven));
        var store = scene.EnergyStore(cart, 100, 100);
        scene.Airflow(cart, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), 2, 5);
        var result = scene.Admit().Step(ticks, supplied: true);
        return 100 * (result[cart].Velocity.X - cartSpeed);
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

    // A capture's reserved share is reserved from its driving sources' stores in proportion to their offers, and another consumer of
    // one of those stores is paid only what that reservation leaves (Multi-Domain §4, Bound and Payment; Multi-Domain §1, drive ledger:
    // the capture reserves at L4, a ContactWork kick splits its store's unreserved balance at L7; B4, test-quality-cleanup A). The rig
    // (KickBesideACapture) is run twice: offers 3 : 1 (18 N on the large store, 6 N on the small) and a control with offers 1 : 1 (12 N
    // each), the same 24 N in all, so the capture's reserved share is the same in both and only its split moves. Each Run reads the
    // ball's launch off the release, a partial kick (below its 2 m/s target) that spends what the small store has left after the
    // capture's reservation. Asserted: the 3 : 1 kick is partial (precondition); the 3 : 1 Run launches the ball faster than the 1 : 1
    // control by the predicted 0.625 m/s, within 0.07 m/s (a relation against the control Run, so the contact's closing speed and
    // gravity, the same in both, cancel); and in the 3 : 1 Run the small store pays its kick's observed debit while the large one pays a
    // small fraction of it (relations). Both declaration orders (epics.md
    // ENGINE-ROW-KERNEL, declaration-order variations): reversed, the ball, the rotor before its support, the nozzle, then the small
    // store and its source before the large ones (forward: the nozzle, the support and rotor, the large store, the small store, their
    // sources in that order, the ball), so every handle's order is reversed; predicted the same readings, since the kick reads only the
    // small store and the reservation splits by offer, not by store or source handle.
    //
    // Prediction: in both Runs R₀ = 24 N, Ω = 8 rad/s, the branches still push at p_max (slip 5 − 0.5 × 8 = 1 m/s), b = 0.5 × 24 ÷ 8 =
    // 1.5 N·m·s; the offers A·u total 24 N × h × 5 m/s = 0.25 J (each source's request fits its store), and the cap
    // min(b·Ω·h, E ÷ (Ω + ε_v)) = min(0.025, 0.03125) N·m·s is standstill-bound, so the capture reserves 0.025 × 8.0001 = 0.2 J. The
    // 0.04 kg ball touches the release closing at 1 m/s and lands in the first substep with no bounce (pair restitution 0 × 1); its
    // speculative contact row (target −s/h, s = 0 + s_slop = 0.2 mm, Physics Core, row classes) lets it close at 0.096 m/s in that
    // substep. 3 : 1: the small store reserves 0.05 J and keeps 0.10 J, under the kick's 2 × 0.04 × 2 = 0.16 J demand, so λ = 0.05 N·s,
    // v_after = 0.05 ÷ 0.04 − 0.096 = 1.154 m/s, debit 0.0577 J. 1 : 1: it reserves 0.10 J and keeps 0.05 J: λ = 0.025 N·s,
    // v_after = 0.529 m/s, debit 0.0132 J. Launch difference 1.154 − 0.529 = 0.625 m/s, the 0.05 J the control reserves beyond the
    // 3 : 1 Run's bought at the 2 m/s target by the 0.04 kg ball. In the 3 : 1 Run's landing tick the large store pays only its part
    // of the capture's work (the 1000 kg·m² rotor reaches 10⁻⁴ rad/s, under 10 µJ) and of the reaction pair's (from the second
    // substep ½ × (0.025 ÷ 0.5)² ÷ 10 = 0.125 mJ a substep, under 0.4 mJ in all), under 1 % of the kick's 57.7 mJ.
    //
    // Failure: a reservation split 1 : 1 whatever the offers, or no reservation at all, launches the two Runs alike, difference 0 (the
    // 3 : 1 kick then rises 1.4 cm, not 6.8 cm). A capture reserving the energy its offers carry, A·u = 0.25 J (as a linear receiver's
    // allocation is reserved), in place of λ_cap·(Ω + ε_v) = 0.2 J reserves 0.0625 J and 0.125 J from the small store, launching at
    // 0.998 and 0.216 m/s, difference 0.781 m/s; a reservation of λ_cap alone, 0.025 J in all, launches at 1.701 and 1.623 m/s,
    // difference 0.078 m/s. The nearest, 0.156 m/s from the predicted 0.625 m/s, puts ±0.07 m/s inside half of it. The small store's
    // debit matches its kick's within 2 mJ
    // (the pair's 0.4 mJ and the story's 2 % of the kick), and the large store's stays under 5 % of it; a kick paid from the large store
    // debits it the kick's 57.7 mJ and the small one nothing, failing both debit relations. The store debits alone cannot show a 1 : 1
    // reservation, since L8 splits the capture's debit by offer whatever was reserved, and every other consumer of a store (a second
    // jet's share, a linear receiver's allocation, the reaction pair) draws on it in L2S, before the capture reserves: the kick is the
    // consumer that reads the store after L4.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACapturesSmallerStoreKeepsForAKickOnlyWhatItsOfferDoesNotReserve(bool reversed)
    {
        const float target = 2f;
        var offered = KickBesideACapture(18f, 6f, reversed);
        var even = KickBesideACapture(12f, 12f, reversed);
        foreach (var (name, run) in new[] { ("3 : 1", offered), ("1 : 1", even) })
            output.WriteLine($"{name}: launch {run.Launch} m/s, kick debit {run.Kick.Debit.Value} J, " +
                $"store debits large {run.LargeDebit} J, small {run.SmallDebit} J");
        Assert.True(offered.Launch < target, $"precondition: the 3 : 1 kick launched the ball at {offered.Launch} m/s, not partially");
        Assert.Equal(.625f, offered.Launch - even.Launch, .07f);
        Assert.Equal(offered.Kick.Debit.Value, offered.SmallDebit, .002f);
        Assert.True(offered.LargeDebit < .05f * offered.SmallDebit,
            $"the large store paid {offered.LargeDebit} J beside the small store's {offered.SmallDebit} J");
    }

    /// <summary>The small store's balance in <see cref="KickBesideACapture"/> (J).</summary>
    private const float SmallBalance = .15f;

    /// <summary>B4's rig: one static nozzle box carries two sources blowing +x at the capture's one sample 2 m away at 5 m/s,
    /// <paramref name="largeForce"/> N from a 100 J store and <paramref name="smallForce"/> N from a store of capacity 1 J holding
    /// <see cref="SmallBalance"/>; its top is a ContactWork release (target 2 m/s) paid by the small store. The rotor (10 kg,
    /// 1000 kg·m², g = 1 rad/s/N, Ω_max = 8 rad/s, p_max = 0.5 m/rad) is heavy so that neither its work nor the reaction pair's drains
    /// the stores before the landing. A 0.04 kg ball (restitution 0) starts touching the release, closing at 1 m/s. Returns, after the
    /// first tick, its one kick (Paid in that tick), the ball's speed just after it (the tick's committed speed plus the gravity of the
    /// substeps after the kick's) and each store's debit. Declared forward as the nozzle with the large store and its source then the
    /// small ones, the rotor's support then the rotor, then the ball; <paramref name="reversed"/> is the reverse, the nozzle still
    /// before the stores it owns: the ball, the rotor before its support, the nozzle, then the small store and its source before the
    /// large ones.</summary>
    private static (ContactWorkOccurrence Kick, float Launch, float LargeDebit, float SmallDebit) KickBesideACapture(float largeForce,
        float smallForce, bool reversed)
    {
        var scene = new LawScene(false);
        GpuBodyId ball = default, nozzle = default;
        EnergyStoreId large = default, small = default;
        EnergyStoreId StoreAndJet(float capacity, float balance, float force)
        {
            var store = scene.EnergyStore(nozzle, capacity, balance);
            scene.Airflow(nozzle, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), force, 5);
            return store;
        }
        LawScene.InOrder(reversed,
            () =>
            {
                nozzle = scene.StaticBox(new(0, 5, 0), new(.1f, .05f, .1f), material: new LawMaterial(1f, .5f, 0f, 0f));
                LawScene.InOrder(reversed,
                    () => large = StoreAndJet(100, 100, largeForce),
                    () => small = StoreAndJet(1, SmallBalance, smallForce));
            },
            () => CaptureRotor(scene, 1f, 8f, 1000f, 1f, 0f, reversed: reversed),
            () => ball = scene.Sphere(new(0, 5.1f, 0), .05f, .04f, new LawMaterial(0f, .5f, 0f, 0f), new(0, -1, 0), Vector3.Zero, 0f,
                -9.81f));
        scene.ContactWork(nozzle, new(BodyTargetKind.NamedBody, ball), 2f, 0f, .05f, ContactWorkDeclaration.MinimumCooldownPhysicalSteps,
            small);
        var end = scene.Admit().Step(1);
        var kicks = new List<ContactWorkOccurrence>();
        foreach (var (_, occurrence) in end.Interactions.Works)
            if (occurrence.Sequence != 0) kicks.Add(occurrence);
        var kick = Assert.Single(kicks);
        Assert.Equal(ContactWorkEffect.Paid, kick.Effect);
        var substep = (int)kick.EventOrdinal - 1;
        var stores = PhysicsGpuAbi.ReadEnergyStores(end.World);
        return (kick, end[ball].Velocity.Y + 9.81f * (3 - substep) * Step,
            100f - stores.Single(value => value.Id == large).Energy.Value, SmallBalance - stores.Single(value => value.Id == small).Energy.Value);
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
