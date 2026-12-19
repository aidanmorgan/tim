using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

public sealed partial class AirflowRuntimeTests
{
    private const double Substep = 1.0 / 480;

    /// <summary>A shaft-paid input on <paramref name="coordinate"/> for a <c>LawScene.Airflow</c> source of <paramref name="force"/> N
    /// at <paramref name="speed"/> m/s, rated by coordinator ruling R2's rule (the Fan's declaration): P_shaft is the jet's power rating,
    /// force × speed (LawScene's MaximumPower), and τ_max = P_shaft / ω_r with ω_r = 6 rad/s, so the shaft delivers the jet's rated power
    /// from ω_r up.</summary>
    private static ContinuousWorkInput Shaft(RevoluteConstraintId coordinate, float force, float speed, bool connected = true) =>
        new(ContinuousWorkInputKind.Coordinate, default, default, coordinate, 1, connected)
            { ShaftTorque = force * speed / 6f, ShaftPower = force * speed };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DeclaredElasticCoordinateFundsContinuousWorkWithoutAnInstantaneousDrive(bool charged)
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0, 5, 0), new(.1f));
        var rotor = scene.Sphere(new(0, 5, 0), .1f, 1, LawMaterial.Domino, default, default, 0, 0);
        scene.DeclareMassFrame(rotor, new(.02f));
        scene.Own(rotor, frame);
        var coordinate = scene.Revolute(frame, rotor, ConstraintFrame.Identity,
            new(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -.5f)), -MathF.PI, MathF.PI, 0);
        scene.RevoluteSpring(coordinate, charged ? .4f : 0);
        var cargo = scene.Sphere(new(1, 5, 0), .1f, 1, LawMaterial.Domino, default, default, 0, 0);
        // P_shaft = 0.24 W and τ_max = 0.04 N·m: the spring's 0.2 N·m at 0.5 rad turns the shaft against its row.
        scene.Airflow(frame, Shaft(coordinate, .02f, 12), .02f, 12, exclusions: [scene.ColliderOf(rotor)]);
        scene.AirflowTarget(cargo);
        var result = scene.Admit().Step(120);
        var work = Assert.Single(PhysicsGpuAbi.ReadAirflow(result.World)).Work.Value;
        if (charged)
        {
            Assert.True(work > 0, "The ordinary integrated spring must be able to pay a positive airflow load.");
            Assert.True(result[cargo].Velocity.X > 0);
            // The initially stationary spring contains ½ × 0.4 N·m/rad × (0.5 rad)² = 0.05 J and no external drive exists, so cumulative
            // source work stays inside that finite budget. failure: the jet paid as if freely driven at its 0.24 W rating for the 1 s Run →
            // 0.24 J; correct ≤ 0.05 J (0.5 mJ allowance).
            Assert.InRange(work, 0, .0505f);
        }
        else
        {
            Assert.Equal(0f, work);
            Assert.Equal(Vector3.Zero, result[cargo].Velocity);
            Assert.Equal(Vector3.Zero, result[rotor].Angular);
        }
    }


    [Theory]
    [InlineData(1f, 9f, 1f, 10f, true)]
    [InlineData(2f, 9f, 1f, 10f, true)]
    [InlineData(1f, 0f, 1f, 10f, false)]
    [InlineData(1f, 9f, 0f, 10f, false)]
    [InlineData(1f, 9f, 1f, 0f, false)]
    public void FiniteConeTransfersRatedForceAccordingToMass(float mass, float force, float pressure, float energy, bool moves)
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0, 5, 0), new(.1f));
        var cargo = scene.Sphere(new(1, 5, 0), .1f, mass, LawMaterial.Domino, default, default, 0, 0);
        var store = scene.EnergyStore(frame, 10, energy);
        scene.Airflow(frame, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), force, pressure: pressure);
        scene.AirflowTarget(cargo);
        var world = scene.Admit();
        var final = world.Step(1);
        var read = Assert.Single(PhysicsGpuAbi.ReadAirflow(final.World));
        if (!moves)
        {
            Assert.Equal(Vector3.Zero, final[cargo].Velocity);
            Assert.Equal(0f, read.Work.Value);
            return;
        }
        // Over 1/120 s, v cannot exceed F*t/m. At that upper speed slip remains above
        // 99% for these fixtures, so this independent bracket detects lost force or wrong mass.
        var upper = force / mass / 120f;
        Assert.InRange(final[cargo].Velocity.X, upper * .99f, upper);
        var paidMomentum = read.Work.Value / 12f;
        Assert.InRange(mass * final[cargo].Velocity.X - paidMomentum, -.0001f, .0001f);
        // 0.1 mN s allows ordinary accumulation, below 1% of the smaller expected impulse.
        Assert.True(PhysicsGpuAbi.ReadEnergyStores(final.World)[0].Balance.CompareTo(energy) < 0);
        Assert.True(read.JetLoss.Value > 0);
        Assert.Equal(Vector3.Zero, final[cargo].Angular);
    }

    [Fact]
    public void DifferentFlowSpeedsShareOneFiniteStoreInJoules()
    {
        var scene = new LawScene(false);
        var firstFrame = scene.StaticBox(new(0, 3, 0), new(.1f));
        var secondFrame = scene.StaticBox(new(0, 7, 0), new(.1f));
        var first = scene.Sphere(new(1, 3, 0), .1f, 1, LawMaterial.Domino, default, default, 0, 0);
        var second = scene.Sphere(new(1, 7, 0), .1f, 2, LawMaterial.Domino, default, default, 0, 0);
        var store = scene.EnergyStore(firstFrame, .08f, .08f);
        var input = new ContinuousWorkInput(ContinuousWorkInputKind.Store, store, default, default, 0, true);
        var firstFlow = scene.Airflow(firstFrame, input, 4.8f, 4);
        var secondFlow = scene.Airflow(secondFrame, input, 4.8f, 8);
        scene.AirflowTarget(first); scene.AirflowTarget(second);
        var result = scene.Admit().Step(1);
        // The jets' demands for one 1/480 s substep, 4.8 N × 4 m/s × h = 0.04 J and 4.8 N × 8 m/s × h = 0.08 J, share the 0.08 J store.
        var flows = PhysicsGpuAbi.ReadAirflow(result.World).ToDictionary(row => row.Id);
        var (firstWork, secondWork) = (flows[firstFlow].Work.Value, flows[secondFlow].Work.Value);
        // failure: each jet paid its whole request → 0.12 J; correct: the whole 0.08 J store; ±0.01 J inside the 0.02 J half-gap.
        Assert.InRange(firstWork + secondWork, .07f, .09f);
        // failure: declaration-order service or an equal split → a second-to-first ratio of 1; correct 2, the request ratio; [1.5, 2.5]
        // sits inside the 0.5 half-gap.
        Assert.InRange(secondWork, 1.5f * firstWork, 2.5f * firstWork);
        // Each cargo's momentum is its jet's work over the flow speed, m·v·u = W (1 kg at 4 m/s, 2 kg at 8 m/s). failure: work paid with
        // no impulse delivered → a gap of the whole work, at least 0.027 J; correct 0; ±1e-3 J.
        Assert.InRange(1f * result[first].Velocity.X * 4f - firstWork, -1e-3f, 1e-3f);
        Assert.InRange(2f * result[second].Velocity.X * 8f - secondWork, -1e-3f, 1e-3f);
        // failure: the store not debited for the work it paid → 0.08 J left; correct 0; [0, 0.01] J.
        Assert.InRange(PhysicsGpuAbi.ReadEnergyStores(result.World)[0].Energy.Value, 0, .01f);
    }

    // Two shaft-paid sources, 4.2 N at 4 m/s and 2.1 N at 8 m/s (16.8 W each, so τ_max = 2.8 N·m each), both paid by one 0.02 kg·m²
    // rotor at 4 rad/s, or each by its own such rotor with the two coupled 1:1. Each source's shaft row brakes its coordinate by its
    // τ_max (below ω_r = 6 rad/s the torque term binds), so the rotors decelerate as one inertia I (0.02 kg·m² shared, 0.04 coupled)
    // under 5.6 N·m, and each source is paid half of what the rows absorb, one substep late (24ae), never energy the other source's
    // row absorbed (failure excluded: a source copying the other's allowance, or energy appearing beyond the rotors' kinetic loss).
    // Over 0.5 s at 240 Hz (240 substeps) the rotors stop; the sources' summed work is what the rows absorbed, within the rotors'
    // kinetic loss (0.16 J shared, 0.32 J coupled), and the cargo (1 kg) gains each source's work over its flow speed.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MultipleSourcesPayOneCoordinateOrCoupledCoordinatesWithoutCopyingEnergy(bool sharedCoordinate)
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0, 5, 0), new(.1f));
        var rotor = scene.Sphere(new(0, 5, 0), .1f, 1, LawMaterial.Domino, default, new(0, 0, 4), 0, 0);
        scene.DeclareMassFrame(rotor, new(.02f));
        scene.Own(rotor, frame);
        var first = scene.Revolute(frame, rotor, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0,
            travel: RevoluteTravel.Continuous);
        var otherRotor = rotor;
        var second = first;
        if (!sharedCoordinate)
        {
            otherRotor = scene.Sphere(new(0, 5, 1), .1f, 1, LawMaterial.Domino, default, new(0, 0, 4), 0, 0);
            scene.DeclareMassFrame(otherRotor, new(.02f));
            scene.Own(otherRotor, frame);
            second = scene.Revolute(frame, otherRotor, new(new(0, 0, 1), Quaternion.Identity), ConstraintFrame.Identity,
                -MathF.PI, MathF.PI, 0, travel: RevoluteTravel.Continuous);
            scene.Transmission(new(first), new(second), 1);
        }
        var cargo = scene.Sphere(new(1, 5, 0), .1f, 1, LawMaterial.Domino, default, default, 0, 0);
        GpuColliderId[] internalColliders = sharedCoordinate ? [scene.ColliderOf(rotor)] : [scene.ColliderOf(rotor), scene.ColliderOf(otherRotor)];
        var slowJet = scene.Airflow(frame, Shaft(first, 4.2f, 4), 4.2f, 4, exclusions: internalColliders);
        var fastJet = scene.Airflow(frame, Shaft(second, 2.1f, 8), 2.1f, 8, exclusions: internalColliders);
        scene.AirflowTarget(cargo);
        var result = scene.Admit(SimulationCadence.Hz240).Step(120);
        var flows = PhysicsGpuAbi.ReadAirflow(result.World).ToDictionary(row => row.Id);
        // Each allowance is at most 2.8 N·m × 3.42 rad/s × h = 20 mJ, within either jet's F·h·u = 35 mJ, and the 1 kg cargo, below
        // 0.06 m/s, keeps its demand above 99 % of F·h.
        var (slowWork, fastWork) = ((double)flows[slowJet].Work.Value, (double)flows[fastJet].Work.Value);
        // The rotors' kinetic energy, ½ × 0.02 kg·m² × (4 rad/s)² = 0.16 J per rotor, bounds what the rows can pay (no gain). failure:
        // a source copying the other's allowance → about 0.27 J shared, 0.59 J coupled; correct: what the rows absorb, 5.6 N·m × h ×
        // Σω_after as they stop the rotors in 7 substeps (shared, 0.583 rad/s each) or 13 (coupled, 0.292 rad/s each), ≈ 0.137 J
        // shared and ≈ 0.297 J coupled. The lower bounds exclude allowances spent in only one substep of each 240 Hz tick, ≈ 0.079 J
        // shared and ≈ 0.16 J coupled: 0.11 J and 0.23 J sit inside those half-gaps. The upper bounds exclude the stopping substep
        // paid its bound × ω_before (5.6 N·m × h = 0.01167 N·m·s at 0.5 rad/s shared, 0.208 rad/s coupled), ≈ 0.1429 J shared
        // (+5.8 mJ) and ≈ 0.2994 J coupled (+2.4 mJ), against correct ≈ 0.1371 J and ≈ 0.2970 J: 0.139 J and 0.2982 J sit inside the
        // 2.9 mJ and 1.2 mJ half-gaps, and below the kinetic bound.
        var (lower, upper) = sharedCoordinate ? (.11, .139) : (.23, .2982);
        Assert.InRange(slowWork + fastWork, lower, upper);
        // The two rows' equal 2.8 N·m bounds absorb equally. failure: one source starved → a gap of ≈ 0.07 J (the other keeping only
        // its half) to ≈ 0.14 J (the other taking all); correct 0; ±0.01 J.
        Assert.InRange(slowWork - fastWork, -.01, .01);
        // The 1 kg cargo gains each source's work over its flow speed. failure: one jet's work paid with no impulse → at least
        // 0.069 J ÷ 8 m/s = 0.0086 m/s; correct 0; ±2.5e-4 m/s (1 mJ over the 4 m/s jet).
        Assert.InRange(result[cargo].Velocity.X - (slowWork / 4 + fastWork / 8), -.00025, .00025);
        // A rotor left turning after its rows could stop it would keep paying; 0.01 rad/s is below one substep's 0.29 rad/s braking.
        Assert.InRange(result[rotor].Angular.Z, -.01f, .01f);
        Assert.InRange(result[otherRotor].Angular.Z, -.01f, .01f);
    }

    // One 2.8 N jet at 12 m/s (33.6 W, τ_max = 5.6 N·m) paid by a 0.02 kg·m² rotor spinning at 4 rad/s (0.16 J), its only load. The
    // shaft-paid row brakes the rotor by 5.6 N·m (280 rad/s², 0.58 rad/s per substep) and the jet in substep k spends what the row
    // absorbed in substep k − 1 (24ae): one 240 Hz tick (two substeps) pays the first substep's absorption, and over 0.5 s the rotor
    // stops in its seventh substep, the jet having spent everything its shaft absorbed, less than the rotor's 0.16 J (failure excluded:
    // a jet paid from free drive work, or one paid before its shaft turned). Each allowance, at most 40 mJ, is within the jet's
    // F·h·u = 70 mJ and the 1 kg cargo's demand. Controls: a rotor at rest pays nothing; an unconnected shaft pays nothing and keeps its
    // spin.
    [Theory]
    [InlineData(4f, true, true)]
    [InlineData(0f, true, false)]
    [InlineData(4f, false, false)]
    public void CoordinateLoadPaysFromFiniteRotorEnergy(float initialRate, bool connected, bool moves)
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0, 5, 0), new(.1f));
        var rotor = scene.Sphere(new(0, 5, 0), .1f, 1, LawMaterial.Domino, default, new(0, 0, initialRate), 0, 0);
        scene.DeclareMassFrame(rotor, new(.02f));
        scene.Own(rotor, frame);
        var coordinate = scene.Revolute(frame, rotor, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0,
            travel: RevoluteTravel.Continuous);
        var cargo = scene.Sphere(new(1, 5, 0), .1f, 1, LawMaterial.Domino, default, default, 0, 0);
        scene.Airflow(frame, Shaft(coordinate, 2.8f, 12, connected), 2.8f, 12, exclusions: [scene.ColliderOf(rotor)]);
        scene.AirflowTarget(cargo);
        var world = scene.Admit(SimulationCadence.Hz240);
        var result = world.Step(1);
        var flow = Assert.Single(PhysicsGpuAbi.ReadAirflow(result.World));
        if (!moves)
        {
            Assert.Equal(0f, flow.Work.Value);
            Assert.Equal(Vector3.Zero, result[cargo].Velocity);
            Assert.InRange(result[rotor].Angular.Z, initialRate - .0001f, initialRate + .0001f);
            return;
        }
        // The jet spends, one substep late (24ae), what its shaft row absorbed: in the first 1/480 s substep the row brakes the rotor
        // by 5.6 N·m × h ÷ 0.02 kg·m² = 0.583 rad/s and absorbs 5.6 N·m × h × 3.417 rad/s ≈ 0.040 J. failure: paid in the substep its
        // shaft absorbs → 0.073 J; paid at its rating, 33.6 W ÷ 240 Hz → 0.14 J; correct ≈ 0.040 J; ±0.016 J inside the 0.033 J
        // half-gap.
        var paid = flow.Work.Value;
        Assert.InRange(paid, .024f, .056f);
        // The 1 kg cargo gains the work over the 12 m/s flow speed, m·v·u = W. failure: work paid with no impulse → 0.04 J; correct 0;
        // ±1e-3 J.
        Assert.InRange(12f * result[cargo].Velocity.X - paid, -1e-3f, 1e-3f);
        // Two substeps of 0.58 rad/s braking; 0.01 rad/s excludes a missing or doubled substep.
        Assert.InRange(result[rotor].Angular.Z, 4 - 2 * 5.6 * Substep / .02 - .01, 4 - 2 * 5.6 * Substep / .02 + .01);
        var angle = 2 * MathF.Atan2(result[rotor].Rotation.Z, result[rotor].Rotation.W);
        Assert.True(angle > 0, "Payable forward rotation must advance the actual coordinate.");
        var exhausted = world.Step(120);
        var totalPaid = Assert.Single(PhysicsGpuAbi.ReadAirflow(exhausted.World)).Work.Value;
        // The rotor's ½ × 0.02 kg·m² × (4 rad/s)² = 0.16 J bounds what its row can pay (no gain; a jet paid from free drive work passes
        // it within two ticks). The row stops the rotor in its seventh substep, having absorbed 5.6 N·m × h × Σω_after ≈ 0.137 J, all
        // of which the jet spends. failure: the allowance spent in only one substep of each 240 Hz tick → ≈ 0.079 J; correct ≈ 0.137 J;
        // 0.11 J sits inside the 0.029 J half-gap. failure: the stopping substep paid its bound × ω_before, 5.6 N·m × h × 0.5 rad/s =
        // 5.8 mJ → ≈ 0.1429 J; correct ≈ 0.1371 J; 0.139 J sits inside the 2.9 mJ half-gap.
        Assert.InRange(totalPaid, .11f, .139f);
        Assert.InRange(exhausted[rotor].Angular.Z, -.01f, .01f);
        // failure: work paid with no impulse → a gap of the whole unmatched work; correct 0; ±1e-3 J.
        Assert.InRange(12f * exhausted[cargo].Velocity.X - totalPaid, -1e-3f, 1e-3f);
    }

    [Theory]
    [InlineData(.0001f, 14400f, true)]
    [InlineData(0f, 14400f, false)]
    [InlineData(.0001f, 0f, false)]
    public void SmallContinuousPaymentsDoNotMateriallyShortenFiniteOperation(float force, float initial, bool payable)
    {
        var scene = new LawScene(false);
        var frame = scene.StaticBox(new(0, 5, 0), new(.1f));
        var cargo = scene.Sphere(new(1, 5, 0), .1f, 1, LawMaterial.Domino, default, default, 0, 0);
        var store = scene.EnergyStore(frame, 14400, initial);
        scene.Airflow(frame, new(ContinuousWorkInputKind.Store, store, default, default, 0, true), force, 12);
        scene.AirflowTarget(cargo);
        double accepted = 0;
        var result = scene.Admit().Step(1200, (_, state) =>
            accepted += Assert.Single(PhysicsGpuAbi.ReadEnergyStores(state.World)).CommitReleased.Value);
        var balance = Assert.Single(PhysicsGpuAbi.ReadEnergyStores(result.World)).Balance;
        var depletion = initial - (double)balance.Bulk - balance.Remainder;
        if (!payable)
        {
            Assert.Equal(0, accepted);
            Assert.Equal(0, depletion);
            Assert.Equal(Vector3.Zero, result[cargo].Velocity);
            return;
        }
        // Ten seconds requests at most .012 J; 1% loss would materially shorten finite operation.
        // The former whole-ULP debit wastes roughly 4.7 J and fails this independent budget.
        Assert.InRange(accepted, .0118, .01201);
        Assert.InRange(depletion - accepted, 0, .00012);
        Assert.True(result[cargo].Position.X > 1.004f); // Authored force implies about 5 mm travel.
        Assert.True(result[cargo].Velocity.X > .0009f);
    }
}
