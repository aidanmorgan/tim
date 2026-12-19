using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>The shaft-paid jet (Multi-Domain §4, Airflow source; story ENGINE-ROW-KERNEL, the shaft-paid jet allowance and its expiry;
/// coordinator ruling R2) through the solver kernel and L8 charge test interfaces on a built shaft: L4's resisting row on the paying
/// coordinate bounded by min(τ_max, P_shaft/|ω|)·h (<see cref="CouplingRowAssembly.ShaftPaidRow"/>), its committed work recorded at L8
/// as the next substep's allowance E_shaft (<see cref="ShaftAllowances"/>), and the jet's substep limit min(F, P/u, E/(u·Δt))·Δt
/// (<see cref="AirflowStep.GrantedLimit"/>). The ratings are the Fan's at its default 9 N: P_shaft = 108 W at ω_r = 6 rad/s, so
/// τ_max = 18 N·m, and the jet's F = 9 N, u = 12 m/s, P = 108 W. Then the Run: a default Motor driving a Shaft-mode Fan on the
/// production engine.</summary>
public sealed class ShaftPaidJetAllowanceTests(ITestOutputHelper output)
{
    private const float Step = 1f / 480f;
    private const float Force = 9f, Flow = 12f, Power = 108f, ShaftTorque = 18f, ShaftPower = 108f;
    /// <summary>The story's 1 % jet tolerance: a jet that differs from its electric-mode twin by a gameplay-visible amount differs by
    /// far more, and the torque-limited case is half of it.</summary>
    private const float Relative = .01f;

    /// <summary>One substep of the shaft-paid row on a rotor spinning at <paramref name="spin"/> rad/s about its hinge, held by an
    /// inverse inertia of 10⁻⁶ kg⁻¹·m⁻² (a shaft its drive holds at speed), recorded into <paramref name="allowances"/> as source 0;
    /// returns the row's committed work (J).</summary>
    private static float ShaftSubstep(float spin, ShaftAllowances allowances)
    {
        var hingeBase = new SimBody { Motion = RigidMotionKind.Static, Qw = 1, Principal = Quaternion.Identity, BodySlot = 0 };
        var rotor = new SimBody { Motion = RigidMotionKind.Dynamic, Mass = 1, InvMass = 1, Qw = 1, Principal = Quaternion.Identity,
            InvI = new(1e-6f), Wz = spin, BodySlot = 1 };
        WorkshopCollisionKernels.UpdateDynamicFrame(rotor);
        var shaft = new SimRevoluteJoint { A = hingeBase, B = rotor, Qa = Quaternion.Identity, Qb = Quaternion.Identity };
        var table = new RowTable(); var bodies = new RowBodyTable();
        bodies.Add(1, 1f, Quaternion.Identity, new(1e-6f), Vector3.Zero, new(0f, 0f, spin), Vector3.Zero, new(0f, 0f, spin));
        CouplingRowAssembly.ShaftPaidRow(table, shaft, 0, ShaftTorque, ShaftPower, Step);
        table.Sort();
        var passes = new SubstepPasses();
        var diagnostics = new SolverDiagnostics();
        diagnostics.BeginTick(); diagnostics.BeginSubstep();
        var payers = new LedgerPayers();
        passes.Push(table, bodies, Step, diagnostics);
        passes.Finish(table, bodies, Step, diagnostics, payers);
        var work = BudgetResolver.Work(table, bodies, passes.Impulse, 0);
        allowances.Record(0, work);
        allowances.EndSubstep();
        return work;
    }

    /// <summary>The jet's force (N) on an allowance of <paramref name="payable"/> J.</summary>
    private static float Jet(float payable) => AirflowStep.GrantedLimit(Force, Flow, Power, payable, Step) / Step;

    // At its rated shaft speed the shaft-paid jet is the electric jet; below it the jet is torque-limited, in proportion to the shaft's
    // speed; above it, power-limited at the electric jet (coordinator ruling R2; failure excluded: a Motor-driven Fan weaker than its
    // electric twin at its rated speed, a jet paid more than its shaft delivered, or one stronger than its power rating). Shaft at
    // 6 rad/s: 18 N·m × 6 rad/s × h absorbed, a 9 N jet, equal to the electric mode's 9 N from its grant share P·h; at 3 rad/s:
    // 4.5 N; at 12 and 24 rad/s: τ = P_shaft/|ω|, 108 W × h absorbed, 9 N.
    [Theory]
    [InlineData(6f, 9f)]
    [InlineData(3f, 4.5f)]
    [InlineData(12f, 9f)]
    [InlineData(24f, 9f)]
    public void TheShaftPaysTheElectricJetFromItsRatedSpeedAndATorqueLimitedJetBelowIt(float spin, float jet)
    {
        var allowances = new ShaftAllowances();
        var work = ShaftSubstep(spin, allowances);
        Assert.True(work < 0f, $"the shaft row absorbed {-work} J");
        var absorbed = MathF.Min(ShaftTorque, ShaftPower / spin) * spin * Step;
        Assert.Equal(absorbed, allowances.Allowance(0), absorbed * Relative);
        Assert.Equal(jet, Jet(allowances.Allowance(0)), jet * Relative);
        var electric = Jet(Power * Step);
        Assert.Equal(Force, electric, Force * Relative);
        if (spin >= ShaftPower / ShaftTorque) Assert.Equal(electric, Jet(allowances.Allowance(0)), electric * Relative);
    }

    // The jet spends only work its shaft already delivered: the allowance is 0 in a Run's first substep, holds the last substep's
    // absorbed work for exactly one substep and then expires, and a shaft turned backward pays the same (failure excluded: a jet before
    // its shaft turned, or one substep's shaft work paying two). Before any record: 0; after a substep at 6 rad/s: 108 W × h; after a
    // substep with no record: 0; after a substep at −6 rad/s: 108 W × h again.
    [Fact]
    public void TheAllowanceIsZeroFirstCarriesOneSubstepAndThenExpires()
    {
        var allowances = new ShaftAllowances();
        Assert.Equal(0f, allowances.Allowance(0));
        ShaftSubstep(6f, allowances);
        Assert.Equal(ShaftPower * Step, allowances.Allowance(0), ShaftPower * Step * Relative);
        allowances.EndSubstep();
        Assert.Equal(0f, allowances.Allowance(0));
        Assert.Equal(0f, Jet(allowances.Allowance(0)));
        ShaftSubstep(-6f, allowances);
        Assert.Equal(ShaftPower * Step, allowances.Allowance(0), ShaftPower * Step * Relative);
    }

    // Clear, at the engine's Reset, forgets a kept allowance too (failure excluded: a Run's first substep blowing a jet on shaft work
    // kept from before the engine's Reset). An allowance at 6 rad/s kept, then Clear, then Discard (which rebuilds the live allowances
    // from the kept copy): 0, so the kept copy went. The live half is a Run's: AShaftPaidJetSpendsOnlyItsShaftsPreviousSubstepAndItsAllowanceExpires
    // resets its engine after 19 ticks and the plate's next first tick matches a fresh engine's. The kept half: the only production
    // caller of Clear is transport Initialize on a fresh engine (BrowserGpuTransport.cs:29; Reset re-admits and the transport installs
    // the admission's fresh engine, :52, :112), and the law harness, which resets a reused engine, never keeps. Keep and Discard are the
    // Runs': DeviceDiscardRetryTests' Windmill rig observes a discarded allowance reaching its retry (phase 1) and a committed driven
    // tick's allowance lost by a no-op Keep (phase 5).
    [Fact]
    public void ClearForgetsAKeptAllowance()
    {
        var allowances = new ShaftAllowances();
        ShaftSubstep(6f, allowances);
        allowances.Keep();
        allowances.Clear();
        allowances.Discard();
        Assert.Equal(0f, allowances.Allowance(0));
    }

    // The Run (story ENGINE-ROW-KERNEL, the shaft-paid jet allowance and its expiry; coordinator ruling R2; owner decision 24ah): the
    // default Battery powers a default Motor (6 rad/s, 20 N·m) whose Drive turns a Shaft-mode Fan (9 N) blowing a 4 kg ball (no drag,
    // buoyancy cancelling gravity). The Motor holds its 6 rad/s (its 2 % envelope) against the shaft row's min(18, 108/6) = 18 N·m, so
    // the shaft absorbs 108 W·h each substep and the jet's allowance pays min(F, P/u, E_shaft/(u·h)) = 9 N, the electric mode's jet; the
    // ball's slip lowers its demand by v/u, so over 0.2 s from tick 24 the ball gains between 9 N × (1 − v_end/12) (less the speed
    // envelope's 2 %) and 9 N, where the replaced solver gave 2.17 N (failure excluded: a Motor-driven Fan weaker than its electric twin
    // at its rated speed, or a jet stronger than its rating). With the battery disabled the Motor's drive row stops, the shaft row
    // brakes the rotors to rest within 0.1 s, and once the shaft absorbs nothing the allowance expires: the jet's work stays fixed over
    // the next 0.1 s (failure excluded: a jet blowing on an allowance its shaft never delivered).
    //
    // Run in forward and reverse declaration order (epics :4651): reversed, the battery, Motor, ball and Fan are placed in the
    // opposite order; the jet, the Motor's speed and the expiry are the same.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMotorDrivenShaftFanBlowsItsRatedJetAndStopsWhenItsShaftStops(bool reversed)
    {
        var motor = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("motor"), new(3), -3, 5, 0, 0, 0, 0, 1,
            new([new(new("speed"), 6), new(new("torque"), 20)]));
        var battery = PlacedParts.Battery(new(4), -6, 5, 0);
        var ball = TennisBallTests.Ball(id: 2, x: 2, y: 5, mass: 4, drag: 0, buoyancy: 9.81f);
        IWorkshopInstance[] parts = [FanIntegrationTests.Fan(FanIntegrationTests.Supply.Shaft), ball, motor, battery];
        if (reversed) Array.Reverse(parts);
        await using var h = await WorkshopIntegrationHarness.Running(
            TennisBallTests.Scene(parts) with
            {
                Connections = new([new(battery.Id, PortId.Supply, motor.Id, PortId.PowerIn, WorkshopConnectionDomain.Electrical),
                    new(motor.Id, PortId.Drive, new(1), PortId.DriveIn, WorkshopConnectionDomain.Mechanical)])
            });
        float Speed()
        {
            Assert.True(h.Committed.Bodies.TryGet(new(2), out var read));
            return read.Body.Velocity.X;
        }
        float Shaft() => Assert.Single(h.Committed.Presentation.Actuators.ToArray(), row =>
            row.Drive.RevoluteJoint == h.Construction.Instances.Identities[new(1)].Hinges[0].Joint).Speed;
        await h.Advance(24);
        var before = Speed();
        await h.Advance(24);
        var jet = 4f * (Speed() - before) / .2f;
        Assert.InRange(MathF.Abs(Shaft()), 6f * .98f, 6f * 1.02f);
        Assert.InRange(jet, Force * (1f - Speed() / Flow) * .98f, Force);
        await h.Require(WorkshopCommandKind.ConfigureRunControl,
            runControl: h.RunControl(battery.Id, RunControlLane.SourceEnable, RunControlValue.Of(ElectricalEnable.Disabled)));
        await h.Advance(12);
        Assert.InRange(Shaft(), -.01f, .01f);
        var stopped = h.Committed.Airflow[0].Work.Value;
        await h.Advance(12);
        Assert.Equal(stopped, h.Committed.Airflow[0].Work.Value);
    }

    // The shaft-paid jet's plate rig on a Run (epics :4611, the shaft-paid jet spends in each substep only the energy its shaft row
    // absorbed in the previous substep, and its allowance expires). Zero gravity on every body. A non-catalogue airflow source on a
    // static nozzle along +x (flow speed u = 5 m/s, maximum force 5 N, maximum power 20 W, reach 1.0 m, terminal radius 0.25 m, pressure
    // scale 1, no other supply), paid through a frictionless continuous Revolute shaft (shaft torque 2 N·m, shaft power 10 W) turning a
    // free rotor of 0.1 kg·m² started at 10 rad/s (5.0 J). The receiver is a 1 kg plate (a box of 0.5 × 0.5 × 0.02 m) on a μ = 0
    // prismatic guide along the jet's axis, its face normal to the axis and centred on it 0.5 m from the nozzle, where the cone's radius
    // is 0.25 m × 0.5 ÷ 1.0 = 0.125 m; its four receiver samples, 0.05 m off the axis on each side, lie inside that cone (w = 1, weights
    // 0.25 each) on the plate's near face, the face the story measures the plate's distance by and the surface the jet strikes: the
    // receiver law samples the flow where it meets the receiver (Multi-Domain §4, airflow receiver: the sample velocity relative to the
    // nozzle along the flow axis, its weight by a segment cast from the nozzle), so a sample on the plate's centre plane, 0.01 m behind the
    // face, would let the jet reach the plate only once its centre entered the reach (in the expiry case below, 0.01 m ÷ 0.5 m/s, about 10
    // substeps after its face, as a first build with centre-plane samples showed; run log E46), so its demand
    // (5 N ÷ 5 m/s) × (5 m/s − v) stays above 4.8 N while it is slower than 0.2 m/s. The shaft row, at its
    // bound min(2 N·m, 10 W ÷ 10 rad/s) × 1/480 s, absorbs 10 W × 1/480 s = 20.8 mJ a substep while the rotor stays above 5 rad/s, so
    // the nozzle's grantedLimit in the next substep is 20.8 mJ ÷ 5 m/s = 4.17 mN·s (2.0 N, under the 4 N of its 20 W rating and its
    // 5 N cap). The plate's momentum along the axis, read per substep through the Run's own engine.RowAssembled (each substep's
    // start velocity, the committed velocity after the substep before): below 4 × 10⁻⁵ N·s after the first substep (1 % of one
    // substep's allowance; a same-substep allowance would give 4.17 mN·s there), at least 4.1 mN·s after the second, and
    // 47 × 4.17 mN·s = 0.196 N·s within 2 % (0.192 to 0.200 N·s) after the first 48 (0.1 s), when the rotor's kinetic energy is
    // 5.0 J − 48 × 20.8 mJ = 4.0 J within 2 % (failure: above the band, a jet spending power its shaft did not deliver, 48 × 8.33 mN·s =
    // 0.400 N·s at its 20 W rating; below it, about 0.1 N·s with an allowance halved or lost every other substep; a plate moving in the
    // first substep, a same-substep allowance).
    //
    // The expiry: the same rig with a 0.6 × 0.6 × 0.02 m plate whose near face starts 1.05 m from the nozzle, outside the 1.0 m reach,
    // moving toward it at 0.5 m/s, so it enters the reach after 0.1 s (48 substeps) while the shaft has absorbed about 1.0 J that no
    // receiver took; inside the reach the cone's radius, at most 0.25 m, lies inside its 0.3 m half-width, and its demand is about
    // (5 N ÷ 5 m/s) × 5.5 m/s = 5.5 N. Over the 24 substeps after the first 50 (0.104 s to 0.154 s) its momentum along the axis rises by
    // 24 × 4.16 mN·s = 0.0997 N·s within 2 % (0.0977 to 0.1017 N·s), one previous-substep allowance spent in each, the rotor still
    // above 8.3 rad/s after substep 74 (precondition: its shaft row still absorbs 20.8 mJ a substep) (failure: an allowance kept past its substep, which
    // banks about 1.0 J while nothing is in the cone and is then capped only by the jet's 20 W rating, 4 N under the 5.5 N demand,
    // 24 × 8.33 mN·s = 0.200 N·s). Each case runs in forward and reverse declaration order of its bodies and joints (epics :4651).
    //
    // Reset forgets the live allowance (the first case): after its 19 ticks the same world is stepped again on the same engine, whose
    // Reset (LawWorld.Step) must forget the allowance its shaft row recorded last, and the plate's velocity after that Run's first tick
    // matches a fresh engine's within the Untouched Motion bound, 10⁻³ m/s. The law harness never keeps, so this observes the live
    // allowance only; the kept copy's Clear is ClearForgetsAKeptAllowance's. Prediction: after 19 ticks (76 substeps) the rotor holds
    // 5.0 J − 76 × 20.8 mJ = 3.42 J, 8.27 rad/s, so its shaft row is still at its 10 W bound and its last substep left a 20.8 mJ
    // allowance (control: the rotor above 5 rad/s, the speed below which the row turns torque-limited). Carried into the next Run's
    // first substep it would pay min(5 N, 20 W ÷ 5 m/s, 20.8 mJ ÷ (5 m/s × h)) = 2.0 N against the resting plate's 5 N demand, so the
    // plate would end that tick 4.17 × 10⁻³ m/s faster than a fresh engine's (four allowances spent where a fresh Run spends three,
    // 1.67 against 1.25 × 10⁻² m/s) (failure: a Reset that keeps the live allowance, gap 4.17 × 10⁻³ m/s, over twice the bound).
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AShaftPaidJetSpendsOnlyItsShaftsPreviousSubstepAndItsAllowanceExpires(bool expiry, bool reversed)
    {
        const float inertia = .1f, startSpin = 10f, plateMass = 1f;
        var scene = new LawScene(bench: false);
        var free = new LawMaterial(0f, .1f, 0f, 0f);
        var alongX = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f); // a prismatic's slide axis, local y, onto +x
        var half = expiry ? new Vector3(.01f, .3f, .3f) : new Vector3(.01f, .25f, .25f);
        var plateAt = new Vector3((expiry ? 1.05f : .5f) + half.X, 0f, 0f);
        var anchorAt = new Vector3(0f, -3f, 0f);
        GpuBodyId nozzle = default, rotor = default, anchor = default, plate = default;
        LawScene.InOrder(reversed,
            () => nozzle = scene.StaticBox(Vector3.Zero, new(.05f), material: free),
            () => rotor = scene.Sphere(Vector3.Zero, .04f, 1f, free, Vector3.Zero, new(0f, 0f, startSpin), 0f, 0f),
            () => anchor = scene.StaticBox(anchorAt, new(.1f), material: free),
            () => plate = scene.Box(plateAt, half, plateMass, free, velocity: expiry ? new(-.5f, 0f, 0f) : Vector3.Zero, gravity: 0f));
        scene.DeclareMassFrame(rotor, new(inertia));
        scene.Own(rotor, nozzle);
        RevoluteConstraintId shaft = default;
        LawScene.InOrder(reversed,
            () => shaft = scene.Revolute(nozzle, rotor, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0f,
                travel: RevoluteTravel.Continuous),
            () => scene.Prismatic(anchor, plate, new(plateAt - anchorAt, alongX), new(Vector3.Zero, alongX), -2f, 2f, 0f, 0f,
                ConnectedCollision.Disabled));
        scene.ShapedShaftAirflow(nozzle, shaft, 2f, 10f, Vector3.UnitX, reach: 1f, terminalRadius: .25f, flowSpeed: 5f,
            maximumForce: 5f, maximumPower: 20f, scene.ColliderOf(rotor));
        scene.AirflowTarget(plate, new(new(-half.X, .05f, .05f), .25f), new(new(-half.X, .05f, -.05f), .25f),
            new(new(-half.X, -.05f, .05f), .25f), new(new(-half.X, -.05f, -.05f), .25f));
        var world = scene.Admit();
        var slot = world.Scene.Layout.BodySlots[plate];
        var rotorSlot = world.Scene.Layout.BodySlots[rotor];
        var engine = new WorkshopPhysicsEngine();
        var momentum = new List<float>();
        var rotorSpin = new List<float>();
        engine.RowAssembled = (_, _, _) =>
        {
            momentum.Add(plateMass * engine.CapturedSources.DynamicBodies.Single(body => body.BodySlot == slot).V0.X);
            rotorSpin.Add(engine.CapturedSources.DynamicBodies.Single(body => body.BodySlot == rotorSlot).W0.Z);
        };
        var ended = world.Step(19, engine: engine);
        if (!expiry)
        {
            var kinetic = .5f * inertia * rotorSpin[48] * rotorSpin[48];
            output.WriteLine($"plate (reversed {reversed}): momentum {momentum[1]:E3} N·s after 1 substep, {momentum[2]:E4} N·s after 2, " +
                $"{momentum[48]:F5} N·s after 48; rotor {kinetic:F4} J at 48 substeps");
            Assert.True(momentum[1] < 4e-5f, $"the plate moved {momentum[1]:E3} N·s in the first substep; the jet has no allowance there");
            Assert.True(momentum[2] >= 4.1e-3f, $"the plate holds {momentum[2]:E4} N·s after the second substep; one allowance is 4.17 mN·s");
            Assert.InRange(momentum[48], .192f, .200f);
            Assert.InRange(kinetic, 4f * .98f, 4f * 1.02f);
            var reset = world.Step(1, engine: engine)[plate].Velocity;
            var fresh = world.Step(1)[plate].Velocity;
            var gap = (reset - fresh).Length();
            output.WriteLine($"reset (reversed {reversed}): rotor {ended[rotor].Angular.Z:F3} rad/s before Reset; plate {reset.X:E4} m/s " +
                $"after the reused engine's first tick, {fresh.X:E4} m/s after a fresh engine's, gap {gap:E3} m/s");
            Assert.True(ended[rotor].Angular.Z > 5f,
                $"control: the rotor turns at {ended[rotor].Angular.Z} rad/s before Reset, predicted 8.27 rad/s, so its last allowance is below 20.8 mJ");
            Assert.True(gap <= 1e-3f, $"after Reset the plate's first tick differs from a fresh engine's by {gap:E3} m/s (bound 1.0E-003); " +
                "defect: the live allowance kept through Reset pays a 2.0 N jet in the first substep, 4.17E-003 m/s; correct: the fresh engine's");
            return;
        }
        var rise = momentum[74] - momentum[50];
        output.WriteLine($"expiry (reversed {reversed}): momentum {momentum[50]:F5} → {momentum[74]:F5} N·s over substeps 50–74, " +
            $"a rise of {rise:F5} N·s; rotor at {rotorSpin[74]:F3} rad/s after 74 substeps");
        Assert.True(rotorSpin[74] > 8.3f, $"precondition: the rotor turns at {rotorSpin[74]:F3} rad/s, not above 8.3 rad/s");
        Assert.InRange(rise, .0977f, .1017f);
    }
}

internal sealed partial class LawScene
{
    /// <summary>An airflow source on <paramref name="frame"/> at its origin with every cone and work value declared, paid through the
    /// Revolute coordinate <paramref name="shaft"/> rated <paramref name="shaftTorque"/> N·m and <paramref name="shaftPower"/> W
    /// (Multi-Domain §4, Airflow source), pressure scale 1; <paramref name="exclusions"/> join the frame's own collider.</summary>
    public AirflowSourceId ShapedShaftAirflow(GpuBodyId frame, RevoluteConstraintId shaft, float shaftTorque, float shaftPower,
        Vector3 axis, float reach, float terminalRadius, float flowSpeed, float maximumForce, float maximumPower,
        params GpuColliderId[] exclusions)
    {
        var id = new AirflowSourceId(_next++);
        _airflowSources.Add(new(id, frame, frame, Vector3.Zero, axis, reach, terminalRadius, flowSpeed, maximumForce, maximumPower, 1f,
            [ColliderOf(frame), .. exclusions],
            new(ContinuousWorkInputKind.Coordinate, default, default, shaft, 1, true) { ShaftTorque = shaftTorque, ShaftPower = shaftPower }));
        return id;
    }
}
