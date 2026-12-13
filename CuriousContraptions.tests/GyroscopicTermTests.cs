using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>Euler's gyroscopic term as the momentum carry (Physics Core §5.4; epics.md, story ENGINE-ROW-KERNEL, gyroscopic term;
/// coordinator ruling 5 of 12 December 2026, which replaced the one-step implicit method): in each substep a body's world angular
/// momentum is carried unchanged across its free rotation, ω is recomputed from it with the inertia at the new orientation, and the
/// carry never raises rotational kinetic energy. Free bodies on the real production step (LawWorld) and the carry alone.</summary>
public sealed class GyroscopicTermTests
{
    private const double H = 1.0 / 480;

    /// <summary>The carry in double, from the design text: per substep the turn by the midpoint spin ω + ½h·ω̇, then ω' = I(q₁)⁻¹·I(q₀)·ω, scaled
    /// back to the rotational energy before the carry if it would exceed it. <paramref name="moments"/> are the principal moments of a
    /// body whose principal frame is its orientation.</summary>
    private static (Vector3 Spin, Quaternion Rotation) Carried(Quaternion rotation, Vector3 spin, Vector3 moments, int substeps)
    {
        var q = new[] { (double)rotation.W, rotation.X, rotation.Y, rotation.Z };
        var w = new[] { (double)spin.X, spin.Y, spin.Z };
        var m = new double[] { moments.X, moments.Y, moments.Z };
        for (var s = 0; s < substeps; s++)
        {
            var body = Rotate(q, w, inverse: true);
            var momentum = Rotate(q, [m[0] * body[0], m[1] * body[1], m[2] * body[2]], inverse: false);
            var energy = body[0] * m[0] * body[0] + body[1] * m[1] * body[1] + body[2] * m[2] * body[2];
            // The midpoint turn ω + ½h·ω̇, ω̇ = I⁻¹(Iω × ω) at the start inertia.
            double[] l = [m[0] * body[0], m[1] * body[1], m[2] * body[2]];
            double[] rate = [(l[1] * body[2] - l[2] * body[1]) / m[0], (l[2] * body[0] - l[0] * body[2]) / m[1], (l[0] * body[1] - l[1] * body[0]) / m[2]];
            var rateWorld = Rotate(q, rate, inverse: false);
            double[] turn = [w[0] + H / 2 * rateWorld[0], w[1] + H / 2 * rateWorld[1], w[2] + H / 2 * rateWorld[2]];
            var length = Math.Sqrt(turn[0] * turn[0] + turn[1] * turn[1] + turn[2] * turn[2]);
            var half = length * H / 2;
            var sine = length == 0 ? H / 2 : Math.Sin(half) / length;
            double[] d = [Math.Cos(half), turn[0] * sine, turn[1] * sine, turn[2] * sine];
            q = [d[0] * q[0] - d[1] * q[1] - d[2] * q[2] - d[3] * q[3], d[0] * q[1] + d[1] * q[0] + d[2] * q[3] - d[3] * q[2],
                d[0] * q[2] - d[1] * q[3] + d[2] * q[0] + d[3] * q[1], d[0] * q[3] + d[1] * q[2] - d[2] * q[1] + d[3] * q[0]];
            var norm = Math.Sqrt(q.Sum(v => v * v));
            q = q.Select(v => v / norm).ToArray();
            var carried = Rotate(q, momentum, inverse: true);
            double[] next = [carried[0] / m[0], carried[1] / m[1], carried[2] / m[2]];
            var nextEnergy = next[0] * carried[0] + next[1] * carried[1] + next[2] * carried[2];
            if (nextEnergy > energy) next = next.Select(v => v * Math.Sqrt(energy / nextEnergy)).ToArray();
            w = Rotate(q, next, inverse: false);
        }
        return (new((float)w[0], (float)w[1], (float)w[2]), new((float)q[1], (float)q[2], (float)q[3], (float)q[0]));
    }

    private static double[] Rotate(double[] q, double[] v, bool inverse)
    {
        var (s, x, y, z) = (q[0], inverse ? -q[1] : q[1], inverse ? -q[2] : q[2], inverse ? -q[3] : q[3]);
        double[] t = [2 * (y * v[2] - z * v[1]), 2 * (z * v[0] - x * v[2]), 2 * (x * v[1] - y * v[0])];
        return [v[0] + s * t[0] + (y * t[2] - z * t[1]), v[1] + s * t[1] + (z * t[0] - x * t[2]), v[2] + s * t[2] + (x * t[1] - y * t[0])];
    }

    /// <summary>A free box's principal moments from its half-extents and mass: m(b² + c²)/3 and its cyclic peers.</summary>
    private static Vector3 BoxMoments(Vector3 half, float mass) =>
        mass / 3f * new Vector3(half.Y * half.Y + half.Z * half.Z, half.X * half.X + half.Z * half.Z, half.X * half.X + half.Y * half.Y);

    // The production substep carries each free body's momentum (failure excluded: the gyroscopic term left out of the substep, so a
    // rolling ring falls over or a tumbling part's spin stops precessing). A free 1 kg box of half-extents 0.1, 0.2 and 0.3 m in zero
    // gravity spinning at 10 rad/s about (1, 1, 0)/√2, a non-principal axis: after one tick its committed spin is the design's carry over
    // four substeps within 10⁻⁵ of its size (the f32 rounding of four carries, each a few dozen operations near 10⁻⁷ relative), and the
    // carry turns it visibly (more than 10⁻³ rad/s). Control: the same box spinning about its principal x axis keeps its spin.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EachSubstepCarriesAFreeBodysAngularMomentumAcrossItsFreeRotation(bool tumbling)
    {
        var half = new Vector3(.1f, .2f, .3f);
        var spin = tumbling ? 10f * Vector3.Normalize(new Vector3(1f, 1f, 0f)) : new Vector3(10f, 0f, 0f);
        var scene = new LawScene(bench: false);
        var box = scene.Box(Vector3.Zero, half, 1f, new(0f, .1f, 0f, 0f), angular: spin, gravity: 0f);
        var world = scene.Admit();
        var committed = world.Step(1)[box].Angular;
        var (expected, _) = Carried(Quaternion.Identity, spin, BoxMoments(half, 1f), 4);
        Assert.True(Vector3.Distance(committed, expected) <= 1e-5f * spin.Length(), $"committed {committed}, carried {expected}");
        Assert.Equal(tumbling, Vector3.Distance(committed, spin) > 1e-3f);
    }

    public enum Tumbler { FourToOneBox, OneTwoThreeNearIntermediate }

    /// <summary>A free tumbling body in zero gravity, read at every substep through the captured view over 10 s: the worst change of
    /// its world angular momentum (magnitude and direction, |L − L₀| ÷ |L₀|) and of its rotational energy from the start, the largest
    /// rise of the energy and of |L| from one substep to the next, each relative.</summary>
    private static (double Momentum, double EnergyLoss, double EnergyRise, double MomentumRise) Tumble(Tumbler tumbler, float speed)
    {
        var fourToOne = tumbler == Tumbler.FourToOneBox;
        var half = fourToOne ? new Vector3(.2f, .1f, .05f) : new Vector3(.1f);
        var moments = fourToOne ? BoxMoments(half, 1f) : new Vector3(.01f, .02f, .03f);
        var spin = fourToOne ? speed * Vector3.Normalize(new Vector3(.2f, .96f, .1f)) : speed * new Vector3(MathF.Sin(.01f), MathF.Cos(.01f), 0f);
        var scene = new LawScene(bench: false);
        var box = scene.Box(Vector3.Zero, half, 1f, new(0f, .1f, 0f, 0f), angular: spin, gravity: 0f);
        if (!fourToOne) scene.DeclareMassFrame(box, moments);
        var world = scene.Admit();
        var engine = new CuriousContraptions.Simulation.WorkshopPhysicsEngine();
        (double[] L, double E) Read(Vector3 s, Quaternion rotation)
        {
            var w = Vector3.Transform(s, Quaternion.Conjugate(rotation));
            var l = Vector3.Transform(moments * w, rotation);
            return ([l.X, l.Y, l.Z], .5 * ((double)moments.X * w.X * w.X + (double)moments.Y * w.Y * w.Y + (double)moments.Z * w.Z * w.Z));
        }
        static double Norm(double[] v) => Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
        var (l0, e0) = Read(spin, Quaternion.Identity);
        var (previousNorm, previousEnergy) = (Norm(l0), e0);
        double worstMomentum = 0, lowest = 1, energyRise = 0, momentumRise = 0;
        engine.RowAssembled = (_, _, _) =>
        {
            var body = Assert.Single(engine.CapturedSources.DynamicBodies);
            var (l, e) = Read(body.AngularVelocity, body.Rotation);
            worstMomentum = Math.Max(worstMomentum, Norm([l[0] - l0[0], l[1] - l0[1], l[2] - l0[2]]) / Norm(l0));
            lowest = Math.Min(lowest, e / e0);
            energyRise = Math.Max(energyRise, e / previousEnergy - 1);
            momentumRise = Math.Max(momentumRise, Norm(l) / previousNorm - 1);
            (previousNorm, previousEnergy) = (Norm(l), e);
        };
        world.Step(10 * world.TicksPerSecond, engine: engine);
        return (worstMomentum, 1 - lowest, energyRise, momentumRise);
    }

    /// <summary>The rounding of a substep-to-substep comparison: the f32 committed spin and orientation read in double carry about 10⁻⁷
    /// relative each, so an energy or |L| read rounds within 10⁻⁶ of itself; 10⁻⁵ holds both reads of a comparison with margin.</summary>
    private const double ReadRounding = 1e-5;

    // A tumbling free body keeps its tumble within the by-eye bound (Physics Core §5.4; coordinator rulings of 12 December 2026; failure
    // excluded: a visibly wrong tumble, its axis wandering towards another principal axis, or a spin that decays or grows by eye, as the
    // replaced one-step method's loss of 28–77 % of the rotational energy over 10 s did). The bound is the project's by-eye tolerance for
    // a shaft's speed (MotorTests: 2 %), over the 10 s observation. A free 1 kg box of half-extents 0.2, 0.1 and 0.05 m (moments 4 : 1, so
    // the gyroscopic term is large) tumbling about (0.2, 0.96, 0.1), and a body declaring moments 1 : 2 : 3 spun within 0.01 rad of its
    // intermediate axis, at 5, 10, 22 and 30 rad/s (inside the design range, up to about 40 rad/s): over 10 s the world angular momentum
    // stays within 2 % of its start (magnitude and direction), the rotational energy within 2 % of its start, and no substep raises the
    // energy above the one before beyond the read's rounding.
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
        var (momentum, loss, rise, _) = Tumble(tumbler, speed);
        Assert.True(momentum <= .02, $"the angular momentum moved {momentum:P3} from its start");
        Assert.True(loss <= .02, $"the rotational energy fell {loss:P3} from its start");
        Assert.True(rise <= ReadRounding, $"a substep raised the rotational energy by {rise:E3} of it");
    }

    // Above the design range the turn's error grows (about the cube of the spin) and a fast free tumble decays faster than the by-eye
    // bound, but never gains: up to the 128 rad/s spin clamp the carry's energy clamp guarantees that no substep raises the rotational
    // energy or |L| beyond the read's rounding (failure excluded: a part spun up by its own tumble). Both bodies at 64 rad/s.
    [Theory]
    [InlineData(Tumbler.FourToOneBox)]
    [InlineData(Tumbler.OneTwoThreeNearIntermediate)]
    public void AboveTheDesignRangeAFreeTumbleOnlyLosesEnergyAndMomentum(Tumbler tumbler)
    {
        var (_, _, energyRise, momentumRise) = Tumble(tumbler, 64f);
        Assert.True(energyRise <= ReadRounding, $"a substep raised the rotational energy by {energyRise:E3} of it");
        Assert.True(momentumRise <= ReadRounding, $"a substep raised |L| by {momentumRise:E3} of it");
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
        double Energy(LawBody b)
        {
            var w = Vector3.Transform(b.Angular, Quaternion.Conjugate(b.Rotation));
            return .5 * mass * b.Speed * b.Speed + .5 * (diameterMoment * w.X * w.X + axisMoment * w.Y * w.Y + diameterMoment * w.Z * w.Z) -
                mass * LawScene.Gravity * b.Position.Y;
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

    // An intermediate-axis spin flips (failure excluded: a tumbling part that never shows the tennis-racket flip, as a dissipative step
    // that drains the tumble towards a principal axis does): a body declaring principal moments 0.01, 0.02 and 0.03 kg·m² spun at
    // 10 rad/s within 0.01 rad of its intermediate (y) axis reverses its spin about that axis within 10 s (its body-frame y component
    // falls below −5 rad/s, half the start, from +10 rad/s), and never gains rotational energy beyond the f32 rounding of the energy
    // read, 10⁻⁵ of it.
    [Fact]
    public void AnIntermediateAxisSpinFlipsAndGainsNoRotationalEnergy()
    {
        var moments = new Vector3(.01f, .02f, .03f);
        var spin = 10f * new Vector3(MathF.Sin(.01f), MathF.Cos(.01f), 0f);
        var scene = new LawScene(bench: false);
        var body = scene.Box(Vector3.Zero, new(.1f), 1f, new(0f, .1f, 0f, 0f), angular: spin, gravity: 0f);
        scene.DeclareMassFrame(body, moments);
        var world = scene.Admit();
        static float Energy(LawBody b, Vector3 moments)
        {
            var w = Vector3.Transform(b.Angular, Quaternion.Conjugate(b.Rotation));
            return .5f * Vector3.Dot(moments * w, w);
        }
        var start = .5f * Vector3.Dot(moments * spin, spin);
        float lowest = float.PositiveInfinity, peak = start;
        world.Step(10 * world.TicksPerSecond, (_, state) =>
        {
            var b = state[body];
            lowest = MathF.Min(lowest, Vector3.Transform(b.Angular, Quaternion.Conjugate(b.Rotation)).Y);
            peak = MathF.Max(peak, Energy(b, moments));
        });
        Assert.True(lowest < -5f, $"the spin about the intermediate axis fell only to {lowest} rad/s");
        Assert.True(peak <= start * (1f + 1e-5f), $"rotational energy rose from {start} J to {peak} J");
    }

    // The spin L7 commits after the carry is held to the spin clamp by the one clamp rule, which commits a non-finite spin as zero
    // (Physics Core §7 Max Speeds; failure excluded: a NaN spin passing the post-carry clamp, since NaN times the clamp's zero factor stays
    // NaN, and reaching the committed pose). A NaN spin, which the carry passes through unchanged, commits zero; control: a finite spin
    // under the 128 rad/s clamp commits the carry's own value.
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

    // The post-carry clamp's finite branch (Physics Core §7 Max Speeds; failure excluded: a carried spin committed above the 128 rad/s
    // clamp, or clamped off its direction). A body of inverse moments (1, 0.5, 0.25) spinning at the clamp nearly about its largest
    // moment's axis, off the principal axes, carried to a frame turned 90° about y, so its momentum lands on the smallest moment's axis:
    // the carry, energy-capped, raises |ω| above the clamp (asserted first, the precondition), and the committed spin is held to the
    // clamp, along the carried spin's own direction (unit vectors within 10⁻⁵), its length at least 0.99 of SpinClamp and at most §7's
    // bound, 128 rad/s: SpinClamp is (1 − 2⁻²⁰) of that bound so that the f32 rounding of the scaled spin (measured 127.999886 rad/s,
    // one ulp above SpinClamp's 127.999878) never carries it past the bound.
    [Fact]
    public void TheCarryHoldsACarriedSpinAboveTheClampToTheClampAlongItsDirection()
    {
        var start = Quaternion.Identity;
        var end = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        var moments = new Vector3(1f, .5f, .25f);
        var spin = WorkshopConstraintSolver.SpinClamp * Vector3.Normalize(new Vector3(.1f, .1f, 1f));
        var carried = GyroscopicStep.Carry(spin, start, end, moments);
        Assert.True(carried.Length() > WorkshopConstraintSolver.SpinClamp, $"precondition: the carry gave {carried.Length()} rad/s");
        var committed = GyroscopicStep.CarryWithinClamp(spin, start, end, moments, WorkshopConstraintSolver.SpinClamp);
        Assert.InRange(committed.Length(), .99f * WorkshopConstraintSolver.SpinClamp, AngularVelocity.MaximumSpeed);
        Assert.True(Vector3.Distance(Vector3.Normalize(committed), Vector3.Normalize(carried)) <= 1e-5f,
            $"the committed spin {committed} is not along the carried spin {carried}");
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
