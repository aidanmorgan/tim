using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>Euler's gyroscopic term as the momentum carry (Physics Core §5.4; epics.md, story ENGINE-ROW-KERNEL, gyroscopic term;
/// coordinator ruling 5 of 12 December 2026, which replaced the one-step implicit method): in each substep a body's world angular
/// momentum is carried unchanged across its free rotation, ω is recomputed from it with the inertia at the new orientation, and the
/// carry never raises rotational kinetic energy. Free bodies on the real production step (LawWorld) and the carry alone.</summary>
public sealed class GyroscopicTermTests(ITestOutputHelper output)
{
    /// <summary>A free box's principal moments from its half-extents and mass: m(b² + c²)/3 and its cyclic peers.</summary>
    private static Vector3 BoxMoments(Vector3 half, float mass) =>
        mass / 3f * new Vector3(half.Y * half.Y + half.Z * half.Z, half.X * half.X + half.Z * half.Z, half.X * half.X + half.Y * half.Y);

    public enum Tumbler { FourToOneBox, OneTwoThreeNearIntermediate }

    /// <summary>A free tumbling body in zero gravity, read from its committed state at every tick over 10 s: the worst change of its
    /// world angular momentum (magnitude and direction, |L − L₀| ÷ |L₀|) and of its rotational energy from the start, the largest rise
    /// of the energy and of |L| from one tick to the next, each relative, and the lowest body-frame y component of its spin
    /// (rad/s).</summary>
    private static (double Momentum, double EnergyLoss, double EnergyRise, double MomentumRise, float LowestY) Tumble(
        Tumbler tumbler, float speed)
    {
        var fourToOne = tumbler == Tumbler.FourToOneBox;
        var half = fourToOne ? new Vector3(.2f, .1f, .05f) : new Vector3(.1f);
        var moments = fourToOne ? BoxMoments(half, 1f) : new Vector3(.01f, .02f, .03f);
        var spin = fourToOne ? speed * Vector3.Normalize(new Vector3(.2f, .96f, .1f)) : speed * new Vector3(MathF.Sin(.01f), MathF.Cos(.01f), 0f);
        var scene = new LawScene(bench: false);
        var box = scene.Box(Vector3.Zero, half, 1f, new(0f, .1f, 0f, 0f), angular: spin, gravity: 0f);
        if (!fourToOne) scene.DeclareMassFrame(box, moments);
        var world = scene.Admit();
        (double[] L, double E, Vector3 Body) Read(Vector3 s, Quaternion rotation)
        {
            var w = Vector3.Transform(s, Quaternion.Conjugate(rotation));
            var l = Vector3.Transform(moments * w, rotation);
            return ([l.X, l.Y, l.Z], .5 * ((double)moments.X * w.X * w.X + (double)moments.Y * w.Y * w.Y + (double)moments.Z * w.Z * w.Z), w);
        }
        static double Norm(double[] v) => Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
        var (l0, e0, _) = Read(spin, Quaternion.Identity);
        var (previousNorm, previousEnergy) = (Norm(l0), e0);
        double worstMomentum = 0, lowest = 1, energyRise = 0, momentumRise = 0;
        var lowestY = float.PositiveInfinity;
        world.Step(10 * world.TicksPerSecond, (_, state) =>
        {
            var body = state[box];
            var (l, e, w) = Read(body.Angular, body.Rotation);
            worstMomentum = Math.Max(worstMomentum, Norm([l[0] - l0[0], l[1] - l0[1], l[2] - l0[2]]) / Norm(l0));
            lowest = Math.Min(lowest, e / e0);
            energyRise = Math.Max(energyRise, e / previousEnergy - 1);
            momentumRise = Math.Max(momentumRise, Norm(l) / previousNorm - 1);
            lowestY = MathF.Min(lowestY, w.Y);
            (previousNorm, previousEnergy) = (Norm(l), e);
        });
        return (worstMomentum, 1 - lowest, energyRise, momentumRise, lowestY);
    }

    // A tumbling free body keeps its tumble within the by-eye bound (Physics Core §5.4; coordinator rulings of 12 December 2026). A free
    // 1 kg box of half-extents 0.2, 0.1 and 0.05 m (moments 4 : 1, so the gyroscopic term is large) tumbling about (0.2, 0.96, 0.1), and a
    // body declaring moments 1 : 2 : 3 spun within 0.01 rad of its intermediate axis, at 5, 10, 22 and 30 rad/s (inside the design range,
    // up to about 40 rad/s), read from the committed state at every tick over 10 s:
    // - the world angular momentum stays within 2 % of its start (magnitude and direction) and the rotational energy within 2 % of its
    //   start, the project's by-eye tolerance for a shaft's speed (MotorTests: 2 %) over the 10 s observation. Defects: the carry left out
    //   of the substep, ω kept in world axes, moves the box's world momentum 28.8 % (the 1 : 2 : 3 body's only 1.0 %, its spin lying near a
    //   principal axis, so there the flip below catches it); the replaced one-step method lost 28–77 % of the rotational energy over 10 s;
    // - the 1 : 2 : 3 body at 10 rad/s shows the tennis-racket flip, its body-frame y component falling below −5 rad/s within 10 s.
    //   Defect: the carry left out, or a dissipative step that drains the tumble towards a principal axis, keeps that component at about
    //   +10 rad/s; correct: it reverses to about −10 rad/s; the bound is half the reversed spin.
    // The carry's no-rise invariant (§5.4) is the 64 rad/s test's: an uncapped carry's rise in this range is far under the by-eye bound.
    [Theory]
    [InlineData(Tumbler.FourToOneBox, 5f)]
    [InlineData(Tumbler.FourToOneBox, 10f)]
    [InlineData(Tumbler.FourToOneBox, 22f)]
    [InlineData(Tumbler.FourToOneBox, 30f)]
    [InlineData(Tumbler.OneTwoThreeNearIntermediate, 5f)]
    [InlineData(Tumbler.OneTwoThreeNearIntermediate, 10f)]
    [InlineData(Tumbler.OneTwoThreeNearIntermediate, 22f)]
    [InlineData(Tumbler.OneTwoThreeNearIntermediate, 30f)]
    public void ATumblingFreeBodyKeepsItsAngularMomentumAndItsSpinEnergyWithinTheByEyeBound(Tumbler tumbler, float speed)
    {
        var (momentum, loss, _, _, lowestY) = Tumble(tumbler, speed);
        Assert.True(momentum <= .02, $"the angular momentum moved {momentum:P3} from its start (defect: the carry left out moves the " +
            "4 : 1 box's 28.8 %)");
        Assert.True(loss <= .02, $"the rotational energy fell {loss:P3} from its start (defect: the replaced one-step method lost 28–77 %)");
        if (tumbler == Tumbler.OneTwoThreeNearIntermediate && speed == 10f)
            Assert.True(lowestY < -5f, $"the spin about the intermediate axis fell only to {lowestY} rad/s (defect: no flip keeps it at " +
                "about +10 rad/s; correct: it reverses to about −10 rad/s)");
    }

    // Above the design range the turn's error grows (about the cube of the spin) and a fast free tumble decays faster than the by-eye
    // bound, but never gains (§5.4: the carry never raises rotational energy; failure excluded: a part spun up by its own tumble). Both
    // bodies at 64 rad/s, read from the committed state at every tick over 10 s; each defect's value is computed in double from §5.4's
    // midpoint turn and carry over the same 1,200 ticks and cut to two figures:
    // - scale: the uncapped carry turns the midpoint turn's error into energy, and that error is third order in the substep's turn
    //   ω·h (h = 1/480 s), so its rise grows as (ω·h)³: 0.13 rad at 64 rad/s, (ω·h)³ ≈ 2.4·10⁻³, which these bodies' moment ratios cut
    //   to a few 10⁻⁴ a tick (at 10 rad/s, 260 times smaller, about 1.5·10⁻⁶, too small to see, so the invariant is checked here); the
    //   restoring carry's |L| rise comes from the same third-order error, about 0.4 of the uncapped energy rise at 64 rad/s;
    // - no tick raises the rotational energy by more than 2.0·10⁻⁴ of it. Defect: the carry without its energy cap raises it by up to
    //   4.9·10⁻⁴ (4 : 1 box) and 4.0·10⁻⁴ (1 : 2 : 3 body) in a tick; correct: no rise; the bound is half the smaller;
    // - no tick raises |L| by more than 7.6·10⁻⁵ of it. Defect: a carry that always rescales ω' to the energy before it, restoring what
    //   the turn's error removes, raises |L| by up to 1.8·10⁻⁴ and 1.5·10⁻⁴ in a tick; correct: no rise, the cap only scaling ω' down;
    //   the bound is half the smaller (of 1.52·10⁻⁴). (The uncapped carry keeps |L| and is the energy check's.)
    [Theory]
    [InlineData(Tumbler.FourToOneBox)]
    [InlineData(Tumbler.OneTwoThreeNearIntermediate)]
    public void AboveTheDesignRangeAFreeTumbleOnlyLosesEnergyAndMomentum(Tumbler tumbler)
    {
        var (_, _, energyRise, momentumRise, _) = Tumble(tumbler, 64f);
        Assert.True(energyRise <= 2.0e-4, $"a tick raised the rotational energy by {energyRise:E3} of it (defect: the uncapped carry, " +
            "4.0·10⁻⁴ to 4.9·10⁻⁴; correct: no rise)");
        Assert.True(momentumRise <= 7.6e-5, $"a tick raised |L| by {momentumRise:E3} of it (defect: a carry restoring the energy " +
            "before it, 1.5·10⁻⁴ to 1.8·10⁻⁴; correct: no rise)");
    }

    // :4641, the ring. A non-catalogue 4 kg ring with a torus collider (centreline R = 0.3558 m, tube r = 7.5 mm), its principal
    // moments declared, A = 0.2277 kg·m² about each diameter and C = 0.2473 kg·m² about its axis (contact radius a = R + r = 0.3633 m),
    // rolls on a static floor, rolling resistance 0 on both, at default gravity. Its upright rolling is stable above
    // v_c = 1.479 m/s (the linearised rolling-disk lean equation). Rolling at 2.0 m/s with a seeded lean rate of 0.01 rad/s it stays
    // upright, its lean at most 0.1 rad over 4 s (failure: the ring visibly falling over), and keeps its speed, above 1.9 m/s after 4 s
    // (failure: a frictionless ring slowing as if braked), its mechanical energy within 2 % of its start at every tick (the by-eye
    // bound of §5.4: a spin that decays or grows by eye); the same seed at 1.0 m/s topples, its lean at least 0.5 rad within 4 s
    // (failure: a slow ring held up by artificial lean resistance). Both declaration orders.
    [Theory]
    [InlineData(2f, false)]
    [InlineData(2f, true)]
    [InlineData(1f, false)]
    [InlineData(1f, true)]
    public void ARollingRingStaysUprightAboveItsCriticalSpeedAndTopplesBelowIt(float speed, bool ringFirst)
    {
        const float mass = 4f, centreline = .3558f, tube = .0075f, diameterMoment = .2277f, axisMoment = .2473f;
        const float contact = centreline + tube;
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        var scene = new LawScene(bench: false);
        // The torus axis is its local +Y, turned onto world +z; it rolls along +x, so it spins at −v ÷ a about z, and the seed is a lean
        // rate about the rolling direction.
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f);
        GpuBodyId ring = default;
        void Ring() => ring = scene.DynamicHollow(ColliderShapeKind.Torus, new(0f, contact, 0f), turn, centreline,
            new(0f, tube, ColliderDeclaration.FullSweep), material, mass, new(diameterMoment, axisMoment, diameterMoment),
            new(speed, 0f, 0f), LawScene.Gravity, new(.01f, 0f, -speed / contact));
        void Floor() => scene.StaticBox(new(4f, -.5f, 0f), new(10f, .5f, 5f), material: material);
        if (ringFirst) { Ring(); Floor(); } else { Floor(); Ring(); }
        var world = scene.Admit();
        static float Lean(LawBody b) => MathF.Asin(Math.Clamp(MathF.Abs(Vector3.Transform(Vector3.UnitY, b.Rotation).Y), 0f, 1f));
        // Mechanical energy with the potential of the default 9.81 m/s² gravity the ring declares (Physics Core, arithmetic).
        double Energy(LawBody b)
        {
            var w = Vector3.Transform(b.Angular, Quaternion.Conjugate(b.Rotation));
            return .5 * mass * b.Speed * b.Speed + .5 * (diameterMoment * w.X * w.X + axisMoment * w.Y * w.Y + diameterMoment * w.Z * w.Z) +
                mass * 9.81 * b.Position.Y;
        }
        var start = Energy(world.Initial(ring));
        float lean = 0f; double drift = 0;
        var end = world.Step(4 * world.TicksPerSecond, (_, state) =>
        {
            lean = MathF.Max(lean, Lean(state[ring]));
            drift = Math.Max(drift, Math.Abs(Energy(state[ring]) - start) / start);
        })[ring];
        if (speed > 1.479f)
        {
            Assert.True(lean <= .1f, $"the ring leaned {lean} rad");
            Assert.True(end.Velocity.Length() > 1.9f, $"the ring slowed to {end.Velocity.Length()} m/s");
            Assert.True(drift <= .02, $"the ring's mechanical energy moved {drift:P3} from its start");
        }
        else Assert.True(lean >= .5f, $"the slow ring leaned only {lean} rad");
    }

    // The spin L7 commits after the carry is held to the spin clamp by the one clamp rule, which commits a non-finite spin as zero
    // (Physics Core §7 Max Speeds; failure excluded: a NaN spin passing the post-carry clamp, since NaN times the clamp's zero factor stays
    // NaN, and reaching the committed pose). A NaN spin, which the carry passes through unchanged, commits zero; control: a finite spin
    // under the 128 rad/s clamp commits the carry's own value.
    // On the carry alone because no Run produces a non-finite carried spin: admission refuses a non-finite angular velocity
    // (PhysicsDeclarationValues.cs:161, :389), and the kernel discards a solve whose velocity change is non-finite before the carry
    // reads it (IslandKernel.cs:348).
    [Fact]
    public void TheCarryCommitsANonFiniteSpinAsZero()
    {
        var frame = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(1f, 2f, 3f)), .7f);
        var end = Quaternion.Normalize(Quaternion.Multiply(Quaternion.CreateFromAxisAngle(Vector3.UnitX, .01f), frame));
        var moments = new Vector3(1f, .5f, .25f);
        Assert.Equal(Vector3.Zero, GyroscopicStep.CarryWithinClamp(new(float.NaN, 0f, 0f), frame, end, moments, WorkshopConstraintSolver.SpinClamp));
        var spin = new Vector3(3f, -2f, 1f);
        Assert.Equal(GyroscopicStep.Carry(spin, frame, end, moments),
            GyroscopicStep.CarryWithinClamp(spin, frame, end, moments, WorkshopConstraintSolver.SpinClamp));
    }

    // A spin the carry drives past §7's spin clamp is held to it (Physics Core §7 Max Speeds, angular ≤ 128 rad/s; failure excluded: a
    // carried spin committed above the clamp), over a Run. A free body declaring moments 0.01, 0.02 and
    // 0.03 kg·m², in zero gravity, admitted at 120 rad/s along (1, 2, −3)/√14 in its principal frame, off every principal axis: at fixed
    // energy and momentum its free rotation moves the spin between principal axes and changes |ω| (d|ω|²/dt = −(2/3)·ω₁ω₂ω₃ for these
    // moments), up to 138.6 rad/s on this body's path with no clamp. Predicted in double from §5.4's midpoint turn and carry, with §7's
    // clamp on the solved spin (SubstepPasses.cs:158) and on the carried one, over 120 ticks: the carry first takes |ω| past 128 rad/s
    // in tick 20 (its fourth substep) and again every four ticks or so after, so the committed |ω| sits at the clamp's own value,
    // (1 − 2⁻²⁰) × 128 = 127.99988 rad/s, at those ticks and never exceeds 128 rad/s. Asserted, at every tick:
    // - the committed |ω| reaches at least 127.99 rad/s at some tick, against its admitted 120 rad/s: the precondition that the clamp
    //   acts on this body (a free peak would have to land within 0.01 rad/s under 128 by coincidence). Defects: a carry that keeps ω in
    //   world axes keeps 120 rad/s; a body whose spin peaks short of the clamp leaves the next assertion unexercised;
    // - no tick commits |ω| above 128 rad/s, §7's limit (the clamp commits (1 − 2⁻²⁰) of it), a design limit and so exact. Defect: no
    //   clamp after the carry commits up to 128.4 rad/s, above 128 at 16 of the 120 ticks (the solved spin's clamp in the next substep
    //   cuts the rest); a per-component clamp, cutting each component to ±128 rad/s, never acts here, every component staying under
    //   128 rad/s, and commits the same 128.4 rad/s, about 0.45 rad/s over an exact limit.
    // The clamped spin's direction is not read here: the carried spin before the clamp is not observable through a committed read, and
    // no named direction defect gives a different reading in this Run. The post-carry clamp is the one clamp rule
    // (GyroscopicStep.CarryWithinClamp applies WorkshopConstraintSolver.Clamped, GyroscopicStep.cs:32-33), whose direction is asserted
    // by WorkshopPhysicsLawTests.TheEndOfSubstepGuardClampsAFiniteVelocityOfAnySize (WorkshopPhysicsLawTests.cs:1456-1460, a spin held
    // to the clamp keeps its direction, its 3 : −3 : 2 components' ratio included, where a per-component clamp rescaled to the clamp's
    // length would not).
    [Fact]
    public void AFreeTumbleTheCarryDrivesPastTheSpinClampIsHeldToIt()
    {
        var spin = 120f * Vector3.Normalize(new Vector3(1f, 2f, -3f));
        var scene = new LawScene(bench: false);
        var box = scene.Box(Vector3.Zero, new(.1f), 1f, new(0f, .1f, 0f, 0f), angular: spin, gravity: 0f);
        scene.DeclareMassFrame(box, new(.01f, .02f, .03f));
        var world = scene.Admit();
        var highest = 0f;
        world.Step(world.TicksPerSecond, (_, state) => highest = MathF.Max(highest, state[box].Angular.Length()));
        output.WriteLine($"highest committed spin {highest} rad/s");
        Assert.True(highest >= 127.99f, $"precondition: the spin reached only {highest} rad/s (predicted the clamp's 127.99988 rad/s)");
        Assert.True(highest <= 128f, $"a tick committed {highest} rad/s, above §7's 128 rad/s (defect: no clamp after the carry, or a " +
            "per-component clamp, about 128.4 rad/s)");
    }

    // Control: a spin about a principal axis has no gyroscopic torque (ω × Iω = 0) and the carry keeps it, in any principal frame, over
    // the turn about that axis; a body with an infinite moment keeps its ω.
    [Theory]
    [InlineData(1f)]
    [InlineData(0f)]
    public void ASpinAboutAPrincipalAxisIsKept(float inverseZ)
    {
        var frame = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(1f, 2f, 3f)), .7f);
        var spin = Vector3.Transform(new Vector3(0f, 0f, 5f), frame);
        if (inverseZ == 0f) spin += Vector3.Transform(new Vector3(1f, 0f, 0f), frame);
        var end = Quaternion.Normalize(Quaternion.Multiply(Quaternion.CreateFromAxisAngle(Vector3.Normalize(spin), spin.Length() / 480f), frame));
        var after = GyroscopicStep.Carry(spin, frame, end, new Vector3(1f, .5f, inverseZ));
        Assert.True(Vector3.Distance(after, spin) <= 1e-5f * spin.Length(), $"{spin} became {after}");
    }
}
