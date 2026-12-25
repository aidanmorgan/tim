using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>The shaft-paid jet (Multi-Domain §4, Airflow source; story ENGINE-ROW-KERNEL, the shaft-paid jet allowance and its expiry;
/// coordinator ruling R2) on Runs: the jet's resisting row on its paying coordinate is bounded by min(τ_max, P_shaft/|ω|)·h, its
/// committed work is the next substep's allowance E_shaft, and the jet's substep limit is min(F, P/u, E_shaft/(u·Δt))·Δt. A default
/// Motor driving a Shaft-mode Fan blows the electric twin's jet at its rated speed and stops blowing when its shaft stops; the plate
/// rig's jet spends in each substep only what its shaft absorbed in the previous one, and the allowance expires. The torque-limited
/// branch below the rated speed is <c>AirflowRuntimeTests.CoordinateLoadPaysFromFiniteRotorEnergy</c>'s Run, and a shaft turned
/// backward paying is <c>FanIntegrationTests.MotorLinkUsesDeclaredInputSenseAndActualShaftTravel</c>'s.</summary>
public sealed class ShaftPaidJetAllowanceTests(ITestOutputHelper output)
{
    private const float Force = 9f, Flow = 12f;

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
                Connections = new([new(battery.Id, new PortId("Supply"), motor.Id, new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
                    new(motor.Id, new PortId("Drive"), new(1), new PortId("DriveIn"), WorkshopConnectionDomain.Mechanical)])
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
    // 5 N cap). The plate's momentum along the axis, read from the committed ticks: after the first tick (four substeps, the first with
    // no allowance) 3 × 4.17 mN·s = 12.5 mN·s within 2.0 mN·s, under half of one allowance (failure: a same-substep allowance, four
    // spent, 16.7 mN·s; that defect reaches only 0.200 N·s after 12 ticks, so this first-tick check, not the band below, excludes it);
    // after 12 ticks (48 substeps, 0.1 s) 47 × 4.17 mN·s = 0.196 N·s, each side of its band halfway to the defect on that side: above,
    // a jet spending power its shaft did not deliver, 48 × 8.33 mN·s = 0.400 N·s at its 20 W rating (bound 0.298 N·s); below, an
    // allowance lost every other substep, 24 × 4.17 mN·s = 0.100 N·s (bound 0.148 N·s). The rotor's kinetic energy is then
    // 5.0 J − 48 × 20.8 mJ = 4.0 J, its band again halfway to each side's defect: above, a jet paid without drawing on its shaft,
    // the rotor keeping its 5.0 J (bound 4.5 J); below, a shaft row bound by its 2 N·m torque alone instead of min(τ, P/|ω|), which
    // slows the 0.1 kg·m² rotor at 20 rad/s² to 8 rad/s, 3.2 J (bound 3.6 J).
    //
    // The expiry: the same rig with a 0.6 × 0.6 × 0.02 m plate whose near face starts 1.05 m from the nozzle, outside the 1.0 m reach,
    // moving toward it at 0.5 m/s, so it enters the reach after 0.1 s (48 substeps) while the shaft has absorbed about 1.0 J that no
    // receiver took; inside the reach the cone's radius, at most 0.25 m, lies inside its 0.3 m half-width, and its demand is about
    // (5 N ÷ 5 m/s) × 5.5 m/s = 5.5 N. Over the six ticks after the first 13 (substeps 52 to 76, 0.108 s to 0.158 s) its momentum along
    // the axis rises by 24 × 4.16 mN·s = 0.0997 N·s, one previous-substep allowance spent in each, the rotor at 8.27 rad/s after
    // tick 19, above 5 rad/s (precondition: its shaft row is still power-bound, absorbing 20.8 mJ a substep); each side of its band is
    // halfway to the defect on that side: above, an allowance kept past its substep, which banks about 1.0 J while nothing is in the
    // cone and is then capped only by the jet's 20 W rating, 4 N under the 5.5 N demand, 24 × 8.33 mN·s = 0.200 N·s (bound
    // 0.150 N·s); below, an allowance lost every other substep, 12 × 4.16 mN·s = 0.050 N·s (bound 0.075 N·s). Declaration order
    // cannot reach either outcome: the jet has one source paid by one shaft and one receiver, and the rotor and the plate are each the
    // only dynamic body of its own island.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AShaftPaidJetSpendsOnlyItsShaftsPreviousSubstepAndItsAllowanceExpires(bool expiry)
    {
        const float inertia = .1f, startSpin = 10f, plateMass = 1f;
        var scene = new LawScene(bench: false);
        var free = new LawMaterial(0f, .1f, 0f, 0f);
        var alongX = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f); // a prismatic's slide axis, local y, onto +x
        var half = expiry ? new Vector3(.01f, .3f, .3f) : new Vector3(.01f, .25f, .25f);
        var plateAt = new Vector3((expiry ? 1.05f : .5f) + half.X, 0f, 0f);
        var anchorAt = new Vector3(0f, -3f, 0f);
        var nozzle = scene.StaticBox(Vector3.Zero, new(.05f), material: free);
        var rotor = scene.Sphere(Vector3.Zero, .04f, 1f, free, Vector3.Zero, new(0f, 0f, startSpin), 0f, 0f);
        var anchor = scene.StaticBox(anchorAt, new(.1f), material: free);
        var plate = scene.Box(plateAt, half, plateMass, free, velocity: expiry ? new(-.5f, 0f, 0f) : Vector3.Zero, gravity: 0f);
        scene.DeclareMassFrame(rotor, new(inertia));
        scene.Own(rotor, nozzle);
        var shaft = scene.Revolute(nozzle, rotor, ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0f,
            travel: RevoluteTravel.Continuous);
        scene.Prismatic(anchor, plate, new(plateAt - anchorAt, alongX), new(Vector3.Zero, alongX), -2f, 2f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.ShapedShaftAirflow(nozzle, shaft, 2f, 10f, Vector3.UnitX, reach: 1f, outletRadius: .05f, terminalRadius: .25f, flowSpeed: 5f,
            maximumForce: 5f, maximumPower: 20f, scene.ColliderOf(rotor));
        scene.AirflowTarget(plate, new(new(-half.X, .05f, .05f), .25f), new(new(-half.X, .05f, -.05f), .25f),
            new(new(-half.X, -.05f, .05f), .25f), new(new(-half.X, -.05f, -.05f), .25f));
        var world = scene.Admit();
        var momentum = new float[20];
        var rotorSpin = new float[20];
        world.Step(19, (tick, state) =>
        {
            momentum[tick] = plateMass * state[plate].Velocity.X;
            rotorSpin[tick] = state[rotor].Angular.Z;
        });
        if (!expiry)
        {
            var kinetic = .5f * inertia * rotorSpin[12] * rotorSpin[12];
            output.WriteLine($"plate: momentum {momentum[1]:E4} N·s after 1 tick, {momentum[12]:F5} N·s after 12; rotor {kinetic:F4} J at 12 ticks");
            Assert.InRange(momentum[1], .0105f, .0145f);
            Assert.InRange(momentum[12], .148f, .298f);
            Assert.InRange(kinetic, 3.6f, 4.5f);
            return;
        }
        var rise = momentum[19] - momentum[13];
        output.WriteLine($"expiry: momentum {momentum[13]:F5} → {momentum[19]:F5} N·s over ticks 13–19, a rise of {rise:F5} N·s; " +
            $"rotor at {rotorSpin[19]:F3} rad/s after 19 ticks");
        Assert.True(rotorSpin[19] > 5f, $"precondition: the rotor turns at {rotorSpin[19]:F3} rad/s, not above 5 rad/s");
        Assert.InRange(rise, .075f, .150f);
    }
}

internal sealed partial class LawScene
{
    /// <summary>An airflow source on <paramref name="frame"/> at its origin with every cone and work value declared, paid through the
    /// Revolute coordinate <paramref name="shaft"/> rated <paramref name="shaftTorque"/> N·m and <paramref name="shaftPower"/> W
    /// (Multi-Domain §4, Airflow source), pressure scale 1; <paramref name="exclusions"/> join the frame's own collider.</summary>
    public AirflowSourceId ShapedShaftAirflow(GpuBodyId frame, RevoluteConstraintId shaft, float shaftTorque, float shaftPower,
        Vector3 axis, float reach, float outletRadius, float terminalRadius, float flowSpeed, float maximumForce, float maximumPower,
        params GpuColliderId[] exclusions)
    {
        var id = new AirflowSourceId(_next++);
        _airflowSources.Add(new(id, frame, frame, Vector3.Zero, axis, reach, outletRadius, terminalRadius, flowSpeed, maximumForce, maximumPower, 1f,
            [ColliderOf(frame), .. exclusions],
            new(ContinuousWorkInputKind.Coordinate, default, default, shaft, 1, true) { ShaftTorque = shaftTorque, ShaftPower = shaftPower }));
        return id;
    }
}
