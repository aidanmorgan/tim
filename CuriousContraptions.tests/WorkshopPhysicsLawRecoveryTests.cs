using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

public enum RecoveryShape { Sphere, Box, Cylinder }

public sealed class WorkshopPhysicsLawRecoveryTests
{
    private const float Radius = .2f;
    private const float Depth = .007f;
    private const float G = 9.81f;
    private const float Slop = .0002f;
    /// <summary>The push cap v_push (Physics Core §7 Push-Out Speed; §5.5 row laws), m/s: a `Soft` row's Push target never exceeds it,
    /// and Push velocities are discarded, so recovery raises a body by at most v_push per second of Push and commits no speed.</summary>
    private const double PushCap = .15;
    /// <summary>The contact normal row's Push gain per substep (Physics Core §5.5 `Soft(60 Hz, ζ = 10)`): β = hω/(2ζ + hω), h = 1/480 s,
    /// ω = 2π·60 rad/s, so β = 0.0378; the row's Push target is β·(d − s_slop)/h under the push cap, d the depth.</summary>
    private static readonly double Beta = 2 * Math.PI * 60 / 480 / (20 + 2 * Math.PI * 60 / 480);
    /// <summary>Physics Core §7 Resting Penetration, δ_rest = 1/512 m.</summary>
    private const float RestingDepth = 1f / 512;

    public static TheoryData<SimulationCadence, RecoveryShape, float> LoadedCases()
    {
        var cases = new TheoryData<SimulationCadence, RecoveryShape, float>();
        foreach (var cadence in Enum.GetValues<SimulationCadence>())
        foreach (var shape in Enum.GetValues<RecoveryShape>())
        foreach (var friction in new[] { 0f, .5f })
            cases.Add(cadence, shape, friction);
        return cases;
    }

    [Theory]
    [MemberData(nameof(LoadedCases))]
    public void DeepContactsRecoverAtMostThePushCapPerTickAndRestAtTheirSeat(
        SimulationCadence cadence, RecoveryShape shape, float friction)
    {
        var scene = new LawScene(bench: false);
        var material = new LawMaterial(0f, .1f, friction, 0f);
        scene.StaticBox(new(0f, -.1f, 0f), new(1f, .1f, 1f), material: material);
        var position = new Vector3(0f, Radius - Depth, 0f);
        var body = shape switch
        {
            RecoveryShape.Sphere => scene.Sphere(position, Radius, 1f, material, default, default, 0f, -G),
            RecoveryShape.Box => scene.Box(position, new(Radius), 1f, material),
            RecoveryShape.Cylinder => scene.Cylinder(position, Radius, Radius, 1f, material),
            _ => throw new ArgumentOutOfRangeException(nameof(shape)),
        };
        var world = scene.Admit(cadence);
        var previousEnergy = Energy(world.Initial(body), shape);
        var previousHeight = world.Initial(body).Position.Y;
        var quarterSecond = world.Initial(body);
        // Physics Core §5.5 (NOLEAK) and §7 Push-Out Speed: each substep's Push moves the body by h·min(β(d − s_slop)/h, v_push),
        // β = 0.0378, and Relax, unbiased from the substep-start velocity, leaves it at rest; from 7 mm the first substep rises
        // β·6.8 mm = 0.26 mm (under v_push·h = 0.31 mm), so the depth above s_slop decays by (1 − β) per substep: under 1 µm above
        // s_slop after 0.5 s (480 Hz substeps at every cadence). A tick therefore rises at most v_push·T, gains at most m·g·v_push·T of
        // potential energy and commits no speed, and the body ends at its seat less s_slop, within Resting Penetration's δ_rest.
        var final = world.Step(2 * world.TicksPerSecond, (tick, state) =>
        {
            var current = state[body];
            Assert.True(current.Finite);
            var energy = Energy(current, shape);
            Assert.True(energy - previousEnergy <= G * (PushCap / world.TicksPerSecond + 1e-6),
                $"tick {tick}: energy rise {energy - previousEnergy} J exceeds the push cap's m·g·v_push·T");
            previousEnergy = energy;
            // At .2 m, each coordinate ulp is 2^-26 m. Eight substeps at 60 Hz plus
            // commit/subtraction rounding fit within 1 um; this does not enlarge the energy bound.
            Assert.True(current.Position.Y - previousHeight <= PushCap / world.TicksPerSecond + 1e-6,
                $"tick {tick}: upward recovery exceeds the push cap");
            previousHeight = current.Position.Y;
            // No launch: recovery never lifts the body above its geometric seat (Push-Out Speed: the cap's speed is never committed).
            Assert.InRange(current.Position.Y, Radius - Depth - 1e-6f, Radius + 1e-6f);
            if (tick == world.TicksPerSecond / 4) quarterSecond = current;
            // The derived settling (under 0.5 s) precedes this final full second; rest is an interval, not just the endpoint sample.
            if (tick >= world.TicksPerSecond)
            {
                Assert.InRange(current.Position.Y, Radius - RestingDepth, Radius + 1e-6f);
                Assert.True(current.Speed < .002f && current.Spin < .01f, "Recovery must remain at rest.");
            }
        })[body];
        Assert.True(quarterSecond.Position.Y >= position.Y + .001f, "Recovery must progress within .25 s.");
        Assert.InRange(final.Position.Y, Radius - RestingDepth, Radius + 1e-6f);
        Assert.True(final.Speed < .002f && final.Spin < .01f, "Recovery must end at rest.");
    }

    private static double Energy(LawBody body, RecoveryShape shape)
    {
        // Host-side oracle only: sum the committed f32 states in double so rounding a ~2 J
        // total cannot hide a small breach of the 1.962 mJ energy-rise limit.
        const double r = Radius;
        var transverse = shape switch
        {
            RecoveryShape.Sphere => 2 * r * r / 5,
            RecoveryShape.Box => 2 * r * r / 3,
            RecoveryShape.Cylinder => 7 * r * r / 12,
            _ => throw new ArgumentOutOfRangeException(nameof(shape)),
        };
        var axial = shape == RecoveryShape.Cylinder ? r * r / 2 : transverse;
        var angular = Vector3.Transform(body.Angular, Quaternion.Conjugate(body.Rotation));
        static double Square(float value) => (double)value * value;
        return (double)G * body.Position.Y +
            .5 * (Square(body.Velocity.X) + Square(body.Velocity.Y) + Square(body.Velocity.Z)) +
            .5 * (transverse * (Square(angular.X) + Square(angular.Z)) + axial * Square(angular.Y));
    }

    public static TheoryData<SimulationCadence, float> PairCases()
    {
        var cases = new TheoryData<SimulationCadence, float>();
        foreach (var cadence in Enum.GetValues<SimulationCadence>())
        foreach (var friction in new[] { 0f, .5f })
            cases.Add(cadence, friction);
        return cases;
    }

    // A dynamic support cannot be authored 7 mm inside its partner (admission refuses it, story initial-overlap-refusal); the same
    // recovery between two moving bodies is AnOverlapBetweenTwoMovingBodiesSeparatesAtThePhysicalRateAndKeepsTheirCentreOfMass, from
    // a committed overlap.
    [Theory]
    [MemberData(nameof(PairCases))]
    public void ObliqueSinglePointRecoveryFromAStaticSupportSeparatesAtThePhysicalRate(SimulationCadence cadence, float friction)
    {
        var scene = new LawScene(bench: false);
        var material = new LawMaterial(0f, .1f, friction, 0f);
        // A 3-4-5 direction gives an oblique central normal on both spheres (no torque arm).
        // The existing tilted-cap/rim gates and exact friction case 179 cover angular leverage.
        var normal = new Vector3(.6f, .8f, 0f);
        var support = scene.StaticSphere(default, Radius, Quaternion.Identity, material);
        var body = scene.Sphere(normal * (2f * Radius - Depth), Radius, 1f, material, default, default, 0f, 0f);
        var world = scene.Admit(cadence);
        // A push along a wrong normal (world up for this 3-4-5 one) moves the body sideways by 0.6 of the 6.8 mm recovery, 4.1 mm;
        // 1 mm is under half of it.
        const float drift = .001f;
        var previousDistance = 2f * Radius - Depth;
        var quarterDistance = previousDistance;
        var final = world.Step(2 * world.TicksPerSecond, (tick, state) =>
        {
            var a = state[body]; var b = state[support];
            var separation = a.Position - b.Position;
            var distance = separation.Length();
            Assert.True(distance - previousDistance <= OpeningBound(world), $"tick {tick}: the pair opened faster than the push cap");
            Assert.True(Vector3.Cross(separation, normal).Length() < drift, "No lateral displacement.");
            // Relaxation removes the recovery's velocity, sideways included: a push that commits its speed leaves up to v_push
            // (0.15 m/s), and 2 mm/s is far under it.
            Assert.True(a.Speed < .002f && b.Speed < .002f, "Unbiased relaxation removes recovery velocity.");
            // A central normal gives no torque. A tangential impulse at the 0.5 friction, mu * m * v_push at arm r over I = 2 m r^2 / 5,
            // would spin the ball at 0.94 rad/s; the 0.02 rad/s sleep threshold (Physics Core §5.3) is far under it, and a ball spinning
            // above it never comes to rest.
            Assert.True(a.Spin < .02 && b.Spin < .02, "Central recovery must not invent spin.");
            // Both unit-mass solid spheres: I=2*m*r^2/5. Gravity is zero, so energy is all kinetic.
            var kinetic = .5 * (a.Speed * a.Speed + b.Speed * b.Speed) +
                Radius * (double)Radius / 5 * (a.Spin * a.Spin + b.Spin * b.Spin);
            Assert.True(kinetic <= G * (double)Slop, "Combined kinetic energy stays in the existing contact envelope.");
            Assert.Equal(Vector3.Zero, b.Position);
            previousDistance = distance;
            if (tick == world.TicksPerSecond / 4) quarterDistance = distance;
        });
        Assert.True(quarterDistance > 2f * Radius - Depth + .001f);
        Assert.InRange(Vector3.Distance(final[body].Position, final[support].Position), 2f * Radius - SeatBand, 2f * Radius + SeatBand);
    }

    /// <summary>The seat band of a recovered pair, 0.5 mm either side of the touching distance. Recovery leaves the contact s_slop
    /// (0.2 mm) deep and opens it no further (Physics Core §5.5). The band excludes the defects, which are millimetres or more: a pair
    /// left buried keeps its overlap (6.8 mm and more here); one pushed the wrong way ends a diameter off; one launched by a push that
    /// commits its speed drifts away at up to v_push (0.15 m/s), centimetres over the Run.</summary>
    private const float SeatBand = .0005f;

    /// <summary>The per-tick bound on how fast a recovering pair opens: v_push·T (Physics Core §7 Push-Out Speed) plus half the gap to
    /// the defect it excludes. A recovery that commits its push speed, or pushes each body at the cap, opens by 2·v_push·T or more, so
    /// v_push·T/2 of allowance still fails it and covers every rounding (micrometres).</summary>
    private static float OpeningBound(LawWorld world) => (float)(1.5 * PushCap / world.TicksPerSecond);

    // Two moving bodies can still be inside each other during a Run: a body turning into another within a tick goes millimetres deep,
    // because contacts are speculative along the linear closing distance only (2 to 4.5 mm measured, run log E8). Admission refuses
    // that as an authored start, so the 7 mm overlap is written into the committed world after admission (LawWorld.Place).
    [Theory]
    [MemberData(nameof(PairCases))]
    public void AnOverlapBetweenTwoMovingBodiesSeparatesAtThePhysicalRateAndKeepsTheirCentreOfMass(SimulationCadence cadence, float friction)
    {
        var scene = new LawScene(bench: false);
        var material = new LawMaterial(0f, .1f, friction, 0f);
        // A 3-4-5 direction gives an oblique central normal on both spheres (no torque arm).
        var normal = new Vector3(.6f, .8f, 0f);
        var support = scene.Sphere(default, Radius, 1f, material, default, default, 0f, 0f);
        var body = scene.Sphere(normal * (3f * Radius), Radius, 1f, material, default, default, 0f, 0f);
        var world = scene.Admit(cadence);
        world.Place(body, normal * (2f * Radius - Depth));
        // Sideways and centre-of-mass drift share one bound from the defects they exclude. A push along a wrong normal (world up for
        // this 3-4-5 one) moves the pair sideways by 0.6 of the 6.8 mm recovery, 4.1 mm; a push applied to one body only moves the
        // centre by half the recovery, 3.4 mm. 1 mm is under half of either; rounding is micrometres.
        const float drift = .001f;
        var initialCentre = (world.Initial(body).Position + world.Initial(support).Position) / 2f;
        var previousDistance = 2f * Radius - Depth;
        var quarterDistance = previousDistance;
        var final = world.Step(2 * world.TicksPerSecond, (tick, state) =>
        {
            var a = state[body]; var b = state[support];
            var separation = a.Position - b.Position;
            var distance = separation.Length();
            Assert.True(distance - previousDistance <= OpeningBound(world), $"tick {tick}: the pair opened faster than the push cap");
            Assert.True(Vector3.Cross(separation, normal).Length() < drift, "No lateral displacement.");
            Assert.True(a.Speed < .002f && b.Speed < .002f, "Unbiased relaxation removes recovery velocity.");
            // Equal masses take equal and opposite pushes.
            Assert.True(Vector3.Distance((a.Position + b.Position) / 2f, initialCentre) < drift,
                "Equal and opposite recovery preserves the centre of mass.");
            // Both unit-mass solid spheres: I=2*m*r^2/5. Gravity is zero, so energy is all kinetic: two bodies in the contact envelope.
            var kinetic = .5 * (a.Speed * a.Speed + b.Speed * b.Speed) +
                Radius * (double)Radius / 5 * (a.Spin * a.Spin + b.Spin * b.Spin);
            Assert.True(kinetic <= 2 * (double)G * Slop, "Combined kinetic energy stays in the existing contact envelope.");
            previousDistance = distance;
            if (tick == world.TicksPerSecond / 4) quarterDistance = distance;
        });
        // A pair left buried stays at 7 mm; the derived recovery closes all but s_slop (0.2 mm) well within .25 s.
        Assert.True(quarterDistance > 2f * Radius - Depth + .001f);
        Assert.InRange(Vector3.Distance(final[body].Position, final[support].Position), 2f * Radius - SeatBand, 2f * Radius + SeatBand);
    }

    // Two moving balls on one centre, a state a Run can reach although admission refuses it as an authored start (written after
    // admission, as above). The narrowphase has no separating direction there and supplies one.
    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz120)]
    [InlineData(SimulationCadence.Hz240)]
    public void TwoMovingBallsOnOneCentreArePushedApartToTheirSeat(SimulationCadence cadence)
    {
        const float r = .05f;
        var scene = new LawScene(bench: false);
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        var centre = new Vector3(.3f, 1f, 0f);
        var lower = scene.Sphere(centre, r, 1f, material, default, default, 0f, 0f);
        var upper = scene.Sphere(centre + new Vector3(0f, .5f, 0f), r, 1f, material, default, default, 0f, 0f);
        var world = scene.Admit(cadence);
        world.Place(upper, centre);
        var previousDistance = 0f;
        var quarterDistance = 0f;
        var final = world.Step(2 * world.TicksPerSecond, (tick, state) =>
        {
            var distance = Vector3.Distance(state[upper].Position, state[lower].Position);
            Assert.True(distance - previousDistance <= OpeningBound(world), $"tick {tick}: the pair opened faster than the push cap");
            previousDistance = distance;
            if (tick == world.TicksPerSecond / 4) quarterDistance = distance;
        });
        // A buried pair (no contact for coincident centres) stays at 0; the cap opens 37.5 mm in .25 s, so 20 mm leaves room for the
        // first substeps' ramp and still excludes a pair that never separates.
        Assert.True(quarterDistance > .02f, $"after .25 s the pair is only {quarterDistance} m apart");
        // The cap brings 0.1 m within 8.5 mm by .67 s and the Soft gain closes the rest within .5 s, so 2 s ends in the seat band.
        Assert.InRange(Vector3.Distance(final[upper].Position, final[lower].Position), 2f * r - SeatBand, 2f * r + SeatBand);
    }

    // A moving ball on the centre of a static sphere. Admission does not measure a dynamic body against a static solid (the solver
    // pushes it out), so the start is authored. The narrowphase pairs the two in collider-declaration order, so both orders run: the
    // static sphere as the pair's first collider and as its second. In both the ball must rise out of it, never be pushed down under
    // it. Gameplay failure excluded: a ball trapped under the floor it fell into.
    [Theory]
    [InlineData(SimulationCadence.Hz60, false)]
    [InlineData(SimulationCadence.Hz120, false)]
    [InlineData(SimulationCadence.Hz240, false)]
    [InlineData(SimulationCadence.Hz60, true)]
    [InlineData(SimulationCadence.Hz120, true)]
    [InlineData(SimulationCadence.Hz240, true)]
    public void ABallOnTheCentreOfAStaticSphereRisesOutOfIt(SimulationCadence cadence, bool ballFirst)
    {
        const float r = .05f;
        var scene = new LawScene(bench: false);
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        var centre = new Vector3(.3f, 1f, 0f);
        GpuBodyId Floor() => scene.StaticSphere(centre, r, Quaternion.Identity, material);
        GpuBodyId Ball() => scene.Sphere(centre, r, 1f, material, default, default, 0f, 0f);
        GpuBodyId floor, ball;
        if (ballFirst) { ball = Ball(); floor = Floor(); }
        else { floor = Floor(); ball = Ball(); }
        var world = scene.Admit(cadence);
        var final = world.Step(2 * world.TicksPerSecond);
        // Risen, the ball rests on top in the seat band. Pushed the wrong way it ends the same distance below (-0.1 m, trapped under
        // the floor). Launched by a push that commits its speed, it drifts on past the seat with no gravity to bring it back.
        Assert.InRange(final[ball].Position.Y - final[floor].Position.Y, 2f * r - SeatBand, 2f * r + SeatBand);
    }

    [Theory]
    [InlineData(-.00002)]
    [InlineData(0.0)]
    [InlineData(.00002)]
    public void RecoveryCrossesThePhysicalRateCapContinuouslyAtItsDerivedDepth(double offset)
    {
        // Physics Core §5.5: the Push target β(d − s_slop)/h meets the push cap v_push at d = s_slop + v_push·h/β (8.47 mm).
        const double h = 1.0 / 480;
        var biasRate = Beta / h;
        var transition = Slop + PushCap / biasRate;
        var scene = new LawScene(bench: false);
        var material = new LawMaterial(0f, .1f, 0f, 0f);
        scene.StaticBox(new(0f, -.1f, 0f), new(1f, .1f, 1f), material: material);
        var body = scene.Sphere(new(0f, Radius - (float)(transition + offset), 0f),
            Radius, 1f, material, default, default, 0f, 0f);
        var world = scene.Admit(SimulationCadence.Hz240);
        var initial = world.Initial(body);
        var depth = (double)Radius - initial.Position.Y;
        // The rigid Push target from rest (NOLEAK: no compliance term): delta_y = h·min(b·(d − slop), v_push).
        // Relax removes its velocity, so the next of the two substeps starts at rest again.
        double Predict(bool capped)
        {
            var displacement = 0.0;
            for (var substep = 0; substep < 2; substep++)
            {
                var requested = biasRate * (depth - displacement - Slop);
                displacement += h * (capped ? Math.Min(requested, PushCap) : requested);
            }
            return displacement;
        }
        // Six ulps at .2 m are 6*2^-26=8.94e-8 m: two position additions, authoring and
        // observation arithmetic. 1e-7 covers these without masking the ~.7 um excess
        // the uncapped law would add for the +20 um input's first substep.
        const double tolerance = 1e-7;
        var expected = Predict(capped: true);
        if (offset > 0) Assert.True(Predict(capped: false) - expected > 4 * tolerance);
        var final = world.Step(1)[body];
        Assert.InRange((double)final.Position.Y - initial.Position.Y, expected - tolerance, expected + tolerance);
    }

    // A dynamic support's overlap is written into the committed world after admission (LawWorld.Place), which refuses it as an
    // authored start; a static support's is authored.
    [Theory]
    [InlineData(false, 0f)]
    [InlineData(false, .5f)]
    [InlineData(true, 0f)]
    [InlineData(true, .5f)]
    public void TheSameObliquePairHasTheSameIntermediateSeparationAtEveryCadence(bool dynamicSupport, float friction)
    {
        float[]? reference = null;
        foreach (var cadence in Enum.GetValues<SimulationCadence>())
        {
            var scene = new LawScene(bench: false);
            var material = new LawMaterial(0f, .1f, friction, 0f);
            var support = dynamicSupport
                ? scene.Sphere(default, Radius, 1f, material, default, default, 0f, 0f)
                : scene.StaticSphere(default, Radius, Quaternion.Identity, material);
            var start = new Vector3(.6f, .8f, 0f) * (2f * Radius - Depth);
            var body = scene.Sphere(dynamicSupport ? new Vector3(.6f, .8f, 0f) * (3f * Radius) : start,
                Radius, 1f, material, default, default, 0f, 0f);
            var world = scene.Admit(cadence);
            if (dynamicSupport) world.Place(body, start);
            var samples = new float[8];
            world.Step(2 * world.TicksPerSecond, (tick, state) =>
            {
                if (tick % (world.TicksPerSecond / 4) == 0)
                    samples[tick / (world.TicksPerSecond / 4) - 1] =
                        Vector3.Distance(state[body].Position, state[support].Position);
            });
            if (reference is null) reference = samples;
            else
                for (var sample = 0; sample < samples.Length; sample++)
                {
                    // Recovery runs per 480 Hz substep at every cadence, so the trajectories agree. The cadence defect, the push applied
                    // once per tick instead of once per substep at the substep gain beta (0.0378), leaves at the first sample (0.25 s)
                    // (1 - beta)^15 = 56 % of the 6.8 mm at 60 Hz (3.8 mm), (1 - beta)^30 = 31 % at 120 Hz (2.1 mm) and (1 - beta)^60 = 10 %
                    // at 240 Hz (0.7 mm); correct, about 1 % (0.07 mm) remains at every cadence. Each cadence is compared with the 60 Hz
                    // reference, so the smallest compared gap is 120 against 60 Hz, 1.7 mm, and 0.5 mm is under half of it.
                    const float tolerance = .0005f;
                    Assert.InRange(samples[sample], reference[sample] - tolerance, reference[sample] + tolerance);
                }
        }
    }

    public static TheoryData<SimulationCadence, float> QuietCases()
    {
        var cases = new TheoryData<SimulationCadence, float>();
        foreach (var cadence in Enum.GetValues<SimulationCadence>())
        foreach (var gap in new[] { -.0002f, -.0001f, 0f, .0001f, .005f })
            cases.Add(cadence, gap);
        return cases;
    }

    [Theory]
    [MemberData(nameof(QuietCases))]
    public void ClearAndSlopBandContactsDoNotInventMotion(SimulationCadence cadence, float gap)
    {
        var scene = new LawScene(bench: false);
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        scene.StaticBox(new(0f, -.1f, 0f), new(1f, .1f, 1f), material: material);
        var body = scene.Sphere(new(.4f, Radius + gap, 0f), Radius, 1f, material, default, default, 0f, 0f);
        var world = scene.Admit(cadence);
        var initial = world.Initial(body);
        world.Step(world.TicksPerSecond, (_, state) =>
        {
            var current = state[body];
            Assert.True(Vector3.Distance(initial.Position, current.Position) < 1e-6f);
            Assert.True(current.Speed < 1e-6f && current.Spin < 1e-6f);
        });
    }

    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz120)]
    [InlineData(SimulationCadence.Hz240)]
    public void AClearContactDoesNotSupportABodyBeforeItsFreeFallReachesTheSurface(SimulationCadence cadence)
    {
        var scene = new LawScene(bench: false);
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        scene.StaticBox(new(0f, -.1f, 0f), new(1f, .1f, 1f), material: material);
        var body = scene.Sphere(new(.4f, Radius + .005f, 0f), Radius, 1f, material, default, default, 0f, -G);
        var world = scene.Admit(cadence);
        var initial = world.Initial(body);
        var final = world.Step(1)[body];
        var substeps = 480 / world.TicksPerSecond;
        // Symplectic Euler: v_n = -g*n*h, dy = -g*h^2*n*(n+1)/2.
        // At 60 Hz the fall is only 1.53 mm, less than the 5 mm clear gap.
        // 1 um and 1 um/s covers <=8 near-origin f32 integration roundings.
        var expectedVelocity = -G / world.TicksPerSecond;
        var expectedDrop = G / (480f * 480f) * substeps * (substeps + 1) / 2f;
        Assert.InRange(final.Velocity.Y, expectedVelocity - 1e-6f, expectedVelocity + 1e-6f);
        Assert.InRange(initial.Position.Y - final.Position.Y, expectedDrop - 1e-6f, expectedDrop + 1e-6f);
    }

    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz120)]
    [InlineData(SimulationCadence.Hz240)]
    public void ResetReadmissionPreservesDeepRecoveryAndSettlement(SimulationCadence cadence)
    {
        var scene = new LawScene(bench: false);
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        scene.StaticBox(new(0f, -.1f, 0f), new(1f, .1f, 1f), material: material);
        var body = scene.Sphere(new(.4f, Radius - Depth, 0f), Radius, 1f, material, default, default, 0f, -G);
        var world = scene.Admit(cadence);
        var engine = new WorkshopPhysicsEngine();
        void Replay(WorkshopPhysicsEngine target)
        {
            var states = new LawBody[2 * world.TicksPerSecond];
            world.Step(states.Length, (tick, state) => states[tick - 1] = state[body], engine: target);
            var final = states[^1];
            Assert.InRange(final.Position.Y, Radius - .0005f, Radius + .0002f);
            Assert.True(final.Position.Y - world.Initial(body).Position.Y >= Depth - .0005f,
                "The initial penetration must recover to supported contact.");
            // A resting puzzle part may drift at most 1 mm during this two-second play window;
            // the final second must stay within the same 1 mm stability envelope.
            const float playableDrift = .001f;
            Assert.All(states, state =>
            {
                Assert.True(state.Finite);
                Assert.InRange(Vector2.Distance(new(state.Position.X, state.Position.Z), new(.4f, 0)),
                    0, playableDrift);
            });
            Assert.All(states.TakeLast(world.TicksPerSecond), state =>
            {
                Assert.InRange(Vector3.Distance(state.Position, final.Position), 0, playableDrift);
                Assert.True(state.Speed < .02f && state.Spin < .01f, "The recovered body remains settled.");
            });
        }
        Replay(engine);
        Replay(engine);
        Replay(new WorkshopPhysicsEngine());
    }
}
