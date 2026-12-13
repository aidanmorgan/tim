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

    /// <summary>The shaft-paid row's law (Multi-Domain §4) on a free rotor of inertia <paramref name="inertia"/> kg·m² spinning at
    /// <paramref name="omega"/> rad/s, the only load on it, over <paramref name="substeps"/> substeps of 1/480 s: each substep the row is
    /// a box ±min(τ_max, P_shaft/|ω|)·h with target 0, ω at substep start. When its bound can stop the rotor (I·ω ≤ bound) it does, so
    /// v_after = 0 and it absorbs nothing; otherwise it takes its bound, ω_after = ω − bound/I, and absorbs bound·ω_after, the negative
    /// of its L8 charge λ·J·v_after. Returns each substep's absorbed energy E_shaft (J).</summary>
    private static double[] ShaftBrake(double omega, double inertia, double torque, double power, int substeps)
    {
        var absorbed = new double[substeps];
        for (var k = 0; k < substeps && omega > 0; k++)
        {
            var bound = Math.Min(torque, power / omega) * Substep;
            if (inertia * omega <= bound) break;
            omega -= bound / inertia;
            absorbed[k] = bound * omega;
        }
        return absorbed;
    }

    /// <summary>The jet's paid work (J) after <paramref name="substeps"/> substeps of a Run on a shaft that absorbed
    /// <paramref name="absorbed"/>: the jet in substep k spends at most what its shaft absorbed in substep k − 1 (owner decision 24ae's
    /// shaft-paid row; Multi-Domain §4), nothing in the Run's first substep, so it is the absorption of every substep but the last,
    /// whenever each allowance is within the jet's force and power terms and its receiver's demand (checked by each caller).</summary>
    private static double JetWork(double[] absorbed, int substeps) => absorbed.Take(substeps - 1).Sum();

    /// <summary>1 mJ, under 1 % of the 0.16 J a 0.02 kg·m² rotor holds at 4 rad/s: it excludes a jet paid from energy its shaft never
    /// absorbed (the stopping substep alone leaves at least 2 mJ unabsorbed in these rigs) and a dropped allowance (at least 4 mJ per
    /// substep while the rotor turns).</summary>
    private const double Joule = .001;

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
            // The initially stationary spring contains 1/2 * .4 * .5² = .05 J.
            // No external drive exists; cumulative source work must remain inside that finite budget.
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
        scene.Airflow(firstFrame, input, 4.8f, 4);
        scene.Airflow(secondFrame, input, 4.8f, 8);
        scene.AirflowTarget(first); scene.AirflowTarget(second);
        var result = scene.Admit().Step(1);
        // Demands .04/.08 J share .08 J, so both accepted impulses are .006666... N s.
        var flows = PhysicsGpuAbi.ReadAirflow(result.World);
        Assert.InRange(flows[0].Work.Value, .02666f, .02668f);
        Assert.InRange(flows[1].Work.Value, .05332f, .05335f);
        Assert.InRange(result[first].Velocity.X, .00666f, .00668f);
        Assert.InRange(result[second].Velocity.X, .00333f, .00334f);
        Assert.InRange(PhysicsGpuAbi.ReadEnergyStores(result.World)[0].Energy.Value, 0, .000001f);
    }

    // Two shaft-paid sources, 4.2 N at 4 m/s and 2.1 N at 8 m/s (16.8 W each, so τ_max = 2.8 N·m each), both paid by one 0.02 kg·m²
    // rotor at 4 rad/s, or each by its own such rotor with the two coupled 1:1. Each source's shaft row brakes its coordinate by its
    // τ_max (below ω_r = 6 rad/s the torque term binds), so the rotors decelerate as one inertia I (0.02 kg·m² shared, 0.04 coupled)
    // under 5.6 N·m, and each source is paid half of what the rows absorb, one substep late (24ae), never energy the other source's
    // row absorbed (failure excluded: a source copying the other's allowance, or energy appearing beyond the rotors' kinetic loss).
    // Over 0.5 s at 240 Hz (240 substeps) the rotors stop; the sources' summed work is ShaftBrake's absorption, within the rotors'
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
        scene.Airflow(frame, Shaft(first, 4.2f, 4), 4.2f, 4, exclusions: internalColliders);
        scene.Airflow(frame, Shaft(second, 2.1f, 8), 2.1f, 8, exclusions: internalColliders);
        scene.AirflowTarget(cargo);
        var result = scene.Admit(SimulationCadence.Hz240).Step(120);
        var flows = PhysicsGpuAbi.ReadAirflow(result.World);
        // Each allowance is at most 2.8 N·m × 3.42 rad/s × h = 20 mJ, within either jet's F·h·u = 35 mJ, and the 1 kg cargo, below
        // 0.06 m/s, keeps its demand above 99 % of F·h.
        var inertia = sharedCoordinate ? .02 : .04;
        var absorbed = ShaftBrake(4, inertia, 5.6, 33.6, 240);
        var expected = JetWork(absorbed, 240);
        Assert.InRange(flows.Sum(flow => (double)flow.Work.Value), expected - Joule, expected + Joule);
        foreach (var flow in flows) Assert.InRange((double)flow.Work.Value, expected / 2 - Joule, expected / 2 + Joule);
        Assert.True(expected < .16 * inertia / .02, "The rotors' kinetic energy bounds what their shaft rows can pay.");
        // 1 mJ over a 4 m/s jet is 0.25 mN·s on the 1 kg cargo.
        Assert.InRange(result[cargo].Velocity.X, expected / 2 / 4 + expected / 2 / 8 - .00025, expected / 2 / 4 + expected / 2 / 8 + .00025);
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
        var absorbed = ShaftBrake(initialRate, .02, 5.6, 33.6, 240);
        Assert.InRange(flow.Work.Value, JetWork(absorbed, 2) - Joule, JetWork(absorbed, 2) + Joule);
        // 1 mJ over the 12 m/s jet is 0.08 mN·s on the 1 kg cargo.
        Assert.InRange(result[cargo].Velocity.X, JetWork(absorbed, 2) / 12 - .0001, JetWork(absorbed, 2) / 12 + .0001);
        // Two substeps of 0.58 rad/s braking; 0.01 rad/s excludes a missing or doubled substep.
        Assert.InRange(result[rotor].Angular.Z, 4 - 2 * 5.6 * Substep / .02 - .01, 4 - 2 * 5.6 * Substep / .02 + .01);
        var angle = 2 * MathF.Atan2(result[rotor].Rotation.Z, result[rotor].Rotation.W);
        Assert.True(angle > 0, "Payable forward rotation must advance the actual coordinate.");
        var exhausted = world.Step(120);
        var totalPaid = Assert.Single(PhysicsGpuAbi.ReadAirflow(exhausted.World)).Work.Value;
        var expected = JetWork(absorbed, 240);
        Assert.InRange(totalPaid, expected - Joule, expected + Joule);
        Assert.True(expected < .16, "The rotor's 0.16 J bounds what its shaft row can pay.");
        Assert.InRange(exhausted[rotor].Angular.Z, -.01f, .01f);
        Assert.InRange(exhausted[cargo].Velocity.X, expected / 12 - .0001, expected / 12 + .0001);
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
