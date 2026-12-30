using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>
/// ENGINE-ROW-KERNEL acceptance (epics :4646, planning input (3), the research rigs K3b and K3c), transmissions on the row kernel: ratio
/// rows (non-catalogue <c>MechanicalTransmission</c>s) keep meshed gears in step while turning and while holding a heavy load, a belt
/// (a <c>DrivenSurface</c> on an unpowered drum) carries a box at its speed and is braked by it, and two drives coupled through one
/// ratio row resolve without a stopped solve. Every rig is non-catalogue and runs the production engine; each expected value is derived
/// from the declared rig.
/// </summary>
public sealed class TransmissionRowTests
{
    private const int TicksPerSecond = 120;
    private const float Gravity = 9.81f;

    // ---- the gear train (K3b) -------------------------------------------------------------------------------------------------

    /// <summary>The 1:4 train at default gravity: gears 1 and 2, 1 kg boxes of side 0.2 m on <c>Revolute</c>s to static axles at
    /// (0, 1.5, 0) m and (0.6, 1.5, 0) m, and a 64 kg arm, a 0.6 × 0.06 × 0.06 m box hinged at its end at (1.6, 1.5, 0) m, all about +z;
    /// ratio rows gear 1 → gear 2 and gear 2 → arm of −0.5 each (1:4 overall, the arm turning with gear 1). The arm's swept circle, 0.6 m
    /// about its axis, stays at x ≥ 1.0 m, clear of gear 2's corners at x ≤ 0.741 m. Gear 1 carries a revolute drive of 100 N·m rated at
    /// 2 rad/s (200.01 W) on a 300 W source, whose grant covers its request (a grant term of 200.01 W ÷ 2.0001 rad/s = 100 N·m, at the
    /// cap).</summary>
    private sealed record Train(LawWorld World, GpuBodyId Gear, GpuBodyId Arm, Vector3 Axis)
    {
        public LawBody Body(byte[] world, GpuBodyId body) => LawState.Read(World.Scene, world, body);
        /// <summary>The arm's free end: its centre plus its rotated half length.</summary>
        public Vector3 Tip(byte[] world)
        {
            var arm = Body(world, Arm);
            return arm.Position + Vector3.Transform(new(.3f, 0f, 0f), arm.Rotation);
        }
    }

    private static Train GearTrain(float target, bool hanging, bool reversed)
    {
        var scene = new LawScene(bench: false);
        var axis = new Vector3(1.6f, 1.5f, 0f);
        RevoluteConstraintId Hinge(GpuBodyId anchor, GpuBodyId body, Vector3 local) =>
            scene.Revolute(anchor, body, ConstraintFrame.Identity, new(local, Quaternion.Identity), -MathF.PI, MathF.PI, 0f,
                travel: RevoluteTravel.Continuous);
        GpuBodyId axle1 = default, axle2 = default, axle3 = default, battery = default, gear1 = default, gear2 = default, arm = default;
        var down = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f);
        LawScene.InOrder(reversed,
            () => axle1 = scene.StaticSphere(new(0f, 1.5f, 0f), .05f, Quaternion.Identity, LawMaterial.Bench),
            () => axle2 = scene.StaticSphere(new(.6f, 1.5f, 0f), .05f, Quaternion.Identity, LawMaterial.Bench),
            () => axle3 = scene.StaticSphere(axis, .05f, Quaternion.Identity, LawMaterial.Bench),
            () => battery = scene.StaticBox(new(0f, 1.5f, -4f), new(.1f)),
            () => gear1 = scene.Box(new(0f, 1.5f, 0f), new(.1f), 1f, LawMaterial.Domino),
            () => gear2 = scene.Box(new(.6f, 1.5f, 0f), new(.1f), 1f, LawMaterial.Domino),
            () => arm = hanging
                ? scene.Box(axis + new Vector3(0f, -.3f, 0f), new(.3f, .03f, .03f), 64f, LawMaterial.Domino, down)
                : scene.Box(axis + new Vector3(.3f, 0f, 0f), new(.3f, .03f, .03f), 64f, LawMaterial.Domino));
        foreach (var (anchor, body) in new[] { (axle1, gear1), (axle2, gear2), (axle3, arm) }) scene.Own(body, anchor);
        RevoluteConstraintId first = default, second = default, load = default;
        LawScene.InOrder(reversed,
            () => first = Hinge(axle1, gear1, Vector3.Zero),
            () => second = Hinge(axle2, gear2, Vector3.Zero),
            () => load = Hinge(axle3, arm, new(-.3f, 0f, 0f)));
        LawScene.InOrder(reversed,
            () => scene.Transmission(new(first), new(second), -.5f),
            () => scene.Transmission(new(second), new(load), -.5f));
        scene.RevoluteDrive(first, target, 100f, 2f);
        scene.Consumer(axle1, scene.Source(battery, power: 300f), SupplyConsumer.Revolute(first));
        return new(scene.Admit(), gear1, arm, axis);
    }

    // Turning. The arm starts hanging (pointing −y from its axis) and gear 1's drive turns toward +2 rad/s, so the arm swings up toward
    // +x, away from gear 2. At every tick from 0.25 s to 2 s |ω_arm ÷ ω₁ − 0.25| ≤ 1 % of 0.25 (failure: meshed gears visibly out of
    // step: over the arm's 0.9 rad of travel in that window a 1 % ratio error moves its tip 0.6 m × 0.9 rad × 1 % = 5 mm off its geared
    // position, the art-against-collider offset §7 already treats as invisible, so a larger error shows), and ω₁ at 1 s is within 2 % of
    // 2 rad/s (failure: a drive below its 100 N·m cap, here carrying at most 64 kg × 9.81 m/s² × 0.3 m × 0.25 = 47 N·m, failing to hold
    // its commanded speed under the load).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AGearedTrainTurnsItsLoadWithItsRatio(bool reversed)
    {
        var train = GearTrain(2f, hanging: true, reversed);
        var spinAtOneSecond = 0f;
        train.World.Step(2 * TicksPerSecond, (tick, state) =>
        {
            var gear = train.Body(state.World, train.Gear).Angular.Z;
            if (tick == TicksPerSecond) spinAtOneSecond = gear;
            if (tick < TicksPerSecond / 4) return;
            var ratio = train.Body(state.World, train.Arm).Angular.Z / gear;
            Assert.True(MathF.Abs(ratio - .25f) <= .01f * .25f, $"tick {tick}: the arm turns at {ratio:F5} of gear 1's speed; the train's ratio is 0.25");
        }, supplied: true);
        Assert.True(MathF.Abs(spinAtOneSecond - 2f) <= .02f * 2f, $"Gear 1 spins at {spinAtOneSecond:F4} rad/s at 1 s; its drive commands 2 rad/s");
    }

    // Holding. The arm starts horizontal at rest pointing +x, its 64 kg × 9.81 m/s² × 0.3 m = 188 N·m about its axis needing 47 N·m at
    // gear 1, under the 100 N·m cap, and the drive holds at target 0. The arm comes to rest (its tip slower than 0.01 m/s, the rest speed
    // of a held head) within a 12 s stall guard, and its tip then drifts at most 0.5 mm over the next 10 s (failure: a geared hold
    // letting its load sag, Joint Rest Error's 0.5 mm); the ratio holds within 1 % whenever |ω₁| > 0.05 rad/s (the turning case's
    // failure).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AGearedTrainHoldsItsHeavyLoadAtRest(bool reversed)
    {
        const int guard = 12 * TicksPerSecond, hold = 10 * TicksPerSecond;
        var train = GearTrain(0f, hanging: false, reversed);
        var tips = new List<(Vector3 Tip, float Speed)>();
        train.World.Step(guard + hold, (tick, state) =>
        {
            var gear = train.Body(state.World, train.Gear).Angular.Z;
            var arm = train.Body(state.World, train.Arm).Angular.Z;
            if (MathF.Abs(gear) > .05f)
                Assert.True(MathF.Abs(arm / gear - .25f) <= .01f * .25f, $"tick {tick}: the arm turns at {arm / gear:F5} of gear 1's speed");
            tips.Add((train.Tip(state.World), MathF.Abs(arm) * .6f));
        }, supplied: true);
        var rest = tips.FindIndex(sample => sample.Speed < .01f);
        Assert.True(rest >= 0 && rest < guard, $"The held arm did not come to rest within the 12 s guard (first rest tick {rest + 1})");
        var drift = tips.Skip(rest).Take(hold + 1).Max(sample => Vector3.Distance(sample.Tip, tips[rest].Tip));
        Assert.True(drift <= 5e-4f, $"The held arm's tip drifted {drift * 1000f:F3} mm over the 10 s after it came to rest");
    }

    // ---- the belt (K3c) -------------------------------------------------------------------------------------------------------

    /// <summary>The 15° belt: a static carrier box of 0.2 × 4 × 1 m turned 75° about z, so its +x face, the belt, is an incline of 15°
    /// whose upward direction is the carrier's local +y; a <c>DrivenSurface</c> on that face along local +y with travel 0.05 m per radian
    /// of an unpowered drum, a 1 kg sphere of radius 0.1 m with declared principal moments 1 kg·m², on a frictionless <c>Revolute</c> to the
    /// carrier with no drive, started at 10 rad/s (belt 0.5 m/s). With <paramref name="box"/>, a 1 kg box of side 0.2 m rests on the face,
    /// pair μ = 0.8 and e = 0.</summary>
    private static (LawWorld World, GpuBodyId Drum, GpuBodyId? Box, Vector3 Up) Belt(bool box, bool reversed)
    {
        var scene = new LawScene(bench: false);
        var tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 75f * MathF.PI / 180f);
        var grip = new LawMaterial(0f, .1f, .8f, 0f);
        var centre = new Vector3(0f, 2f, 0f);
        var normal = Vector3.Transform(Vector3.UnitX, tilt);
        var up = Vector3.Transform(Vector3.UnitY, tilt);
        var drumAt = new Vector3(0f, -3f, 0f);
        GpuBodyId carrier = default, drum = default;
        GpuBodyId? load = null;
        LawScene.InOrder(reversed,
            () => carrier = scene.StaticBox(centre, new(.1f, 2f, .5f), tilt, grip),
            () => load = box ? scene.Box(centre + .2f * normal, new(.1f), 1f, grip, tilt) : null,
            () => drum = scene.Sphere(drumAt, .1f, 1f, grip, Vector3.Zero, new(0f, 0f, 10f), 0f, 0f));
        scene.DeclareMassFrame(drum, new(1f));
        var shaft = scene.Revolute(carrier, drum, new(Vector3.Transform(drumAt - centre, Quaternion.Conjugate(tilt)), Quaternion.Conjugate(tilt)),
            ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0f, travel: RevoluteTravel.Continuous);
        scene.DrivenSurface(carrier, shaft, Vector3.UnitY, .05f);
        return (scene.Admit(), drum, load, up);
    }

    // The belt carries its box at its speed and the box brakes the drum. The belt brings the box to speed within about 0.1 s (net
    // 0.8 × 9.81 × cos 15° − 9.81 × sin 15° = 5.0 m/s² up the incline). Over 3 s: the box's speed up the incline at 2 s is positive and
    // within 2 % of 0.05 m × ω_drum(2 s) (failure: a carried box visibly sliding on its belt; 2 % of 0.5 m/s is 1 cm/s, a centimetre of
    // slip each second); the drum's Δω over [1 s, 3 s] is within 5 % of −m·g·sin 15° × 0.05 m × 2 s ÷ 1 kg·m² = −0.254 rad/s (failure: a
    // belt load not braking its drum, or braking it by more than its weight up the incline); and the drum's kinetic-energy loss over the
    // 3 s is at least the box's mechanical-energy gain (failure: a belt creating energy, Island Energy).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABeltCarriesItsBoxAtItsSpeedAndTheBoxBrakesItsDrum(bool reversed)
    {
        var (world, drum, load, up) = Belt(box: true, reversed);
        var box = load!.Value;
        var initial = world.Initial(box);
        float spinAtOne = 0f, spinAtTwo = 0f, boxAtTwo = 0f;
        var final = world.Step(3 * TicksPerSecond, (tick, state) =>
        {
            if (tick == TicksPerSecond) spinAtOne = state[drum].Angular.Z;
            if (tick != 2 * TicksPerSecond) return;
            spinAtTwo = state[drum].Angular.Z;
            boxAtTwo = Vector3.Dot(state[box].Velocity, up);
        });
        var belt = .05f * spinAtTwo;
        Assert.True(boxAtTwo > 0f && MathF.Abs(boxAtTwo - belt) <= .02f * belt,
            $"At 2 s the box moves {boxAtTwo:F4} m/s up the incline; the belt moves {belt:F4} m/s");
        var expected = -1f * Gravity * MathF.Sin(15f * MathF.PI / 180f) * .05f * 2f / 1f;
        var change = final[drum].Angular.Z - spinAtOne;
        Assert.True(MathF.Abs(change - expected) <= .05f * MathF.Abs(expected),
            $"Over [1 s, 3 s] the drum's spin changed by {change:F4} rad/s; the box's weight up the incline gives {expected:F4} rad/s");
        var drumLoss = .5f * 1f * (100f - final[drum].Angular.LengthSquared());
        var boxGain = .5f * 1f * final[box].Velocity.LengthSquared() + 1f * Gravity * (final[box].Position.Y - initial.Position.Y);
        Assert.True(drumLoss >= boxGain, $"The drum lost {drumLoss:F4} J while the box gained {boxGain:F4} J");
    }

    // Control: the drum with no box on its belt changes its speed over [1 s, 3 s] by less than 0.127 rad/s, half the box's 0.254 rad/s
    // of drag, the loosest bound that still tells a loaded drum from an unloaded one (failure: a drum braked with nothing on its belt).
    // The drum is the scene's one dynamic body, so declaration order cannot reach the outcome and the control runs in one order.
    [Fact]
    public void AnUnloadedBeltDoesNotBrakeItsDrum()
    {
        var (world, drum, _, _) = Belt(box: false, reversed: false);
        var spinAtOne = 0f;
        var final = world.Step(3 * TicksPerSecond, (tick, state) => { if (tick == TicksPerSecond) spinAtOne = state[drum].Angular.Z; });
        var change = final[drum].Angular.Z - spinAtOne;
        Assert.True(MathF.Abs(change) < .127f, $"Over [1 s, 3 s] the unloaded drum's spin changed by {change:F4} rad/s");
    }

    // ---- coupled drives ---------------------------------------------------------------------------------------------------------

    // Two drives coupled through one ratio row (Solver Annex, redundant rows: a dependent box row with an inconsistent target saturates
    // on the side of its model slack). With zero gravity two rotors of 0.1 kg·m² on frictionless continuous Revolutes are joined by a
    // bilateral ratio row of 1; A's drive targets 5 rad/s with 10 N·m (rated at 5 rad/s), B's 3 rad/s with 2 N·m (rated at 3 rad/s), each
    // on its own 300 W source, which covers its request, so each drive's grant term meets its cap. The stronger holds its speed: after 1 s
    // both rotors turn at 5 rad/s within 2 %, and B's drive row sits at its bound, braking at τ_B = 2 N·m, A carrying it (observed as A's
    // committed drive work); and every solve of the Run converges (the solver diagnostics read counts no stop; failure: coupled drives jittering
    // because a solve ended by the stop rule). The speed band also excludes a solve accepted on an error measured as a share of its rows'
    // bounds: a drive's bound of 10 N·m × 1/480 s is narrow, and that solve left the rotors at 4.58 rad/s.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoDrivesCoupledThroughOneRatioRowResolveWithoutAStop(bool reversed)
    {
        var scene = new LawScene(bench: false);
        var rotors = new GpuBodyId[2];
        var joints = new RevoluteConstraintId[2];
        float[] targets = [5f, 3f], torques = [10f, 2f];
        // Reversed, rotor B and everything it declares (anchor, battery, joint, drive, source) come first.
        foreach (var i in reversed ? new[] { 1, 0 } : new[] { 0, 1 })
        {
            var at = new Vector3(3f * i, 2f, 0f);
            var anchor = scene.StaticSphere(at, .05f, Quaternion.Identity, LawMaterial.Bench);
            var battery = scene.StaticBox(at + new Vector3(0f, 0f, -3f), new(.1f));
            rotors[i] = scene.Box(at, new(.2f), 5f, LawMaterial.Bench, gravity: 0f);
            scene.DeclareMassFrame(rotors[i], new(.1f));
            scene.Own(rotors[i], anchor);
            joints[i] = scene.Revolute(anchor, rotors[i], ConstraintFrame.Identity, ConstraintFrame.Identity, -MathF.PI, MathF.PI, 0f,
                travel: RevoluteTravel.Continuous);
            scene.RevoluteDrive(joints[i], targets[i], torques[i], targets[i]);
            scene.Consumer(anchor, scene.Source(battery, power: 300f), SupplyConsumer.Revolute(joints[i]));
        }
        scene.Transmission(new(joints[0]), new(joints[1]), 1f);
        var world = scene.Admit();
        WorkshopPhysicsEngine engine = null!;
        var strong =Array.FindIndex(world.Scene.Revolutes.ToArray(), joint => joint.Id == joints[0]);
        var stops = 0;
        var workAtHalf = 0f;
        var final = world.Step(TicksPerSecond, (tick, state) =>
        {
            for (var s = 0; s < engine.RowDiagnostics.Substeps; s++) stops += engine.RowDiagnostics.WorkCapStops(s) + engine.RowDiagnostics.CertificateStops(s);
            if (tick == TicksPerSecond / 2) workAtHalf = PhysicsGpuAbi.ReadRevoluteState(state.World, strong).Work;
        }, supplied: true, prepare: e => engine = e);
        Assert.Equal(0, stops);
        foreach (var rotor in rotors)
        {
            var spin = final[rotor].Angular.Z;
            Assert.True(MathF.Abs(spin - 5f) <= .02f * 5f, $"A coupled rotor turns at {spin:F4} rad/s; the stronger drive holds 5 rad/s");
        }
        // B's drive row at its bound, observed as the work A does to carry it (the box-row bound): spun up by 0.125 s (A's 10 N·m less
        // B's 2 N·m on the two rotors' 0.2 kg·m², 40 rad/s²), A then supplies exactly B's braking torque at 5 rad/s, so its committed drive
        // work over [0.5 s, 1 s] is 2 N·m × 5 rad/s × 0.5 s = 5.0 J. Failure: B's row past its bound; a bound applied per tick instead of
        // per substep (4 × 2 N·m × 1/480 s) gives 20 J, a row braking a fifth past its bound 6.0 J, and a row driving on the wrong side of
        // its slack instead of braking leaves A no work to do, 0 J. ±0.5 J lies inside half the nearest gap (1.0 J); the rotors' own 2 %
        // speed band moves the work by at most 0.1 J.
        var work = PhysicsGpuAbi.ReadRevoluteState(final.World, strong).Work - workAtHalf;
        Assert.True(MathF.Abs(work - 5f) <= .5f, $"A's drive did {work:F4} J over [0.5 s, 1 s] carrying B's braking; B's 2 N·m bound gives 5.0 J");
    }
}
