using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ROW-KERNEL acceptance (epics :4643), the rolling radius and coefficient of a manifold's rolling row (Physics Core
/// §5.6 item 2): the rolling radius is the larger of the two sides' radii and C_rr the pair's larger coefficient, element-free, on the
/// real production step (LawWorld). A sphere rolling on two cylinder rails, checked against the rolling law at the normal impulses the
/// solve gave each rail, its control without rolling resistance and the flat-floor boundary against its closed form, each in forward and
/// reverse declaration order; every other reading of the radius or the coefficient lands outside the band.</summary>
public sealed class RollingResistanceTests
{
    private const float SphereRadius = .05f, RailRadius = .1f, Gap = .2598f, Start = 1f, Mu = .5f, Mass = 1f;
    private static readonly float G = -LawScene.Gravity;

    /// <summary>The law's window on the rails starts once the seat has settled from its admission: the sphere is admitted touching both
    /// rails at zero depth and sinks to its resting depth through the soft normal rows, `Soft(60 Hz, ζ = 10)`, overdamped with time
    /// constant 2ζ ÷ (2π × 60 Hz) = 53 ms, so 0.25 s (30 ticks, 4.7 time constants) leaves under 1 % of the sink. The sink turns each
    /// normal and moves the line the sphere rolls about (ρ), so its admitted spin, −v ÷ ρ at the zero-depth seat, no longer rolls at the
    /// settled seat and the along-roll friction trades speed for spin until it does: a change of the speed the law does not describe.</summary>
    private const int WindowStart = 30;

    /// <summary>One second on the rails: the committed speed and seat at 1 s and the speed at the window's start; the law's load
    /// integral over the window, <see cref="Load"/> = Σ over its substeps of (Λ₁ + Λ₂) ÷ (m·k), k = 1 + 0.4·R² ÷ ρ², ρ = R·n_y from the
    /// substep's own contact normals, so a reading of rolling radius r and coefficient C predicts the speed falls by C·(r ÷ R)·Load; and,
    /// for the record, each rail's mean normal force over the window and ρ ÷ R (cos θ) at the admission and over the window. The seat's
    /// friction over every substep of the second: the worst of each contact's sideways friction impulse less μ times its normal impulse
    /// (N·s) and as a fraction of μ·Λ, the worst of the two contacts' summed friction less μ·(Λ₁ + Λ₂) (N·s), and each contact's
    /// sideways friction force in the last substep (N); and the §7 Island Energy reading of the sphere alone against the static rails.</summary>
    private readonly record struct RailRun(float Speed, float Lateral, float Height, float WindowSpeed, double Load, double LeftNormal,
        double RightNormal, double AdmittedCos, double WindowCos, double SidewaysExcess, double SidewaysShare, double FrictionExcess,
        double LastSideways, IslandEnergyEnvelope.Reading Energy);

    /// <summary>The f32 rounding of the friction impulses inferred from committed velocities (N·s): each velocity lane below 2 m/s
    /// rounds within 1.2·10⁻⁷ m/s, so a 1 kg body's substep momentum change within 2.4·10⁻⁷ N·s per axis, and the sideways split's
    /// 2 × 2 solve on tangents at ±θ amplifies it at most 1 ÷ sin 2θ = 2 times at 30° and 75°; 10⁻⁶ N·s holds both with margin, 2 ‰ of
    /// μ·Λ at the 45° seat (4.9·10⁻³ N·s a substep).</summary>
    private const double CoulombRounding = 1e-6;

    private const float Step = 1f / 480f;

    // The sphere rolls along +X at 1 m/s on two static cylinders whose axes lie along X, 2 × 0.15 × sin θ apart (0.2598 m at the
    // acceptance's θ = 60°), so the line from each rail axis to the sphere's centre (0.15 m) lies θ from vertical and the centre sits
    // 0.15 cos θ above the axes. It rolls about the line through its two contacts, ρ = 0.05 cos θ below its centre, so it starts
    // spinning at −v ÷ ρ about Z. Each substep's committed contact points are read through the solver kernel test interface: the hook
    // (WorkshopPhysicsEngine.RowAssembled) keeps the substep's L3 points (engine.CapturedSources.Contacts, freshly made each substep),
    // whose committed normal impulse L8 writes once the substep is solved (ContactPoint.LambdaN), read after the tick, with the sphere's
    // velocity at the substep's assembly (after its gravity). A substep's contact impulse on the sphere is m·(v_end − v_start), v_end
    // the next substep's assembly velocity less its gravity, or the committed velocity for a tick's last substep (the sphere has no
    // drag, no other load acts, and the committed velocity is the substep-start velocity plus the rows' impulses, Push moving positions
    // only); less Σ Λ_i·n_i it is the two contacts' friction f₁ + f₂, each in its own tangent plane. Its part across the roll, in the
    // YZ plane, is b₁·s₁ + b₂·s₂ with s_i = x̂ × n_i, which gives each contact's sideways friction b_i uniquely; the along-roll parts are
    // known only as their sum.
    private static RailRun RollOnRails(float sphereRolling, float railRolling, bool reversed, float degrees = 60f)
    {
        var scene = new LawScene(bench: false);
        var along = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2f);
        var theta = degrees * MathF.PI / 180f;
        var gap = degrees == 60f ? Gap : 2f * (SphereRadius + RailRadius) * MathF.Sin(theta);
        Vector3[] rails = [new(0f, 1f, -gap / 2f), new(0f, 1f, gap / 2f)];
        var height = MathF.Sqrt((SphereRadius + RailRadius) * (SphereRadius + RailRadius) - gap * gap / 4f);
        var rho = SphereRadius * MathF.Cos(theta);
        void Rails(IEnumerable<Vector3> at)
        {
            foreach (var rail in at) scene.StaticCylinder(rail, RailRadius, 3f, along, new LawMaterial(0f, .1f, Mu, railRolling));
        }
        GpuBodyId Ball() => scene.Sphere(new(-1.5f, 1f + height, 0f), SphereRadius, Mass, new LawMaterial(0f, .1f, Mu, sphereRolling),
            new(Start, 0f, 0f), new(0f, 0f, -Start / rho), 0f, LawScene.Gravity);
        GpuBodyId sphere;
        if (reversed) { sphere = Ball(); Rails(rails.Reverse()); }
        else { Rails(rails); sphere = Ball(); }
        var world = scene.Admit();
        var engine = new WorkshopPhysicsEngine();
        var held = new List<(Vector3 Start, ContactPoint[] Points)>();
        engine.RowAssembled = (_, _, _) =>
            held.Add((Assert.Single(engine.CapturedSources.DynamicBodies).LinearVelocity, [.. engine.CapturedSources.Contacts]));
        double load = 0, left = 0, right = 0, admittedCos = 0, windowCos = 0;
        double sidewaysExcess = double.NegativeInfinity, sidewaysShare = 0, frictionExcess = double.NegativeInfinity, lastSideways = 0;
        var windowSpeed = float.NaN;
        List<IslandEnergyEnvelope.Sample> samples = [new(Energy(world.Initial(sphere)), 0, 0, false)];
        var body = world.Step(world.TicksPerSecond, (tick, state) =>
        {
            for (var i = 0; i < held.Count; i++)
            {
                var (start, points) = held[i];
                // One point per rail, the normal turned towards the sphere (a point's normal points from its B to its A).
                Assert.True(points.Length == 2 && points.Select(Rail).Distinct().Count() == 2,
                    $"tick {tick}: the sphere holds {points.Length} points on {points.Select(Rail).Distinct().Count()} rails");
                var normals = points.Select(point => point.A.Motion == RigidMotionKind.Dynamic ? point.Normal : -point.Normal).ToArray();
                double lambda = 0, cos = 0, l = 0, r = 0;
                for (var k = 0; k < 2; k++)
                {
                    lambda += points[k].LambdaN;
                    cos += normals[k].Y / 2.0;
                    if (normals[k].Z > 0f) l += points[k].LambdaN; else r += points[k].LambdaN;
                }
                var end = i + 1 < held.Count ? held[i + 1].Start - new Vector3(0f, LawScene.Gravity * Step, 0f) : state[sphere].Velocity;
                var friction = Mass * (end - start) - points[0].LambdaN * normals[0] - points[1].LambdaN * normals[1];
                frictionExcess = Math.Max(frictionExcess, friction.Length() - Mu * lambda);
                Vector2 s0 = new(-normals[0].Z, normals[0].Y), s1 = new(-normals[1].Z, normals[1].Y);
                var det = (double)s0.X * s1.Y - (double)s1.X * s0.Y;
                double[] across = [(friction.Y * s1.Y - s1.X * friction.Z) / det, (s0.X * friction.Z - friction.Y * s0.Y) / det];
                for (var k = 0; k < 2; k++)
                {
                    sidewaysExcess = Math.Max(sidewaysExcess, Math.Abs(across[k]) - Mu * points[k].LambdaN);
                    if (points[k].LambdaN > 0f) sidewaysShare = Math.Max(sidewaysShare, Math.Abs(across[k]) / (Mu * points[k].LambdaN));
                }
                lastSideways = (Math.Abs(across[0]) + Math.Abs(across[1])) / (2 * Step);
                if (admittedCos == 0) admittedCos = cos;
                if (tick <= WindowStart) continue;
                load += lambda / (Mass * (1 + .4 / (cos * cos)));
                left += l; right += r;
                windowCos += cos / ((world.TicksPerSecond - WindowStart) * held.Count);
            }
            held.Clear();
            var committed = state[sphere];
            samples.Add(new(Energy(committed), 0, IslandEnergyEnvelope.BodiesInContact(engine), IslandEnergyEnvelope.Still(committed)));
            if (tick == WindowStart) windowSpeed = committed.Velocity.X;
        }, engine: engine)[sphere];
        var seconds = (world.TicksPerSecond - WindowStart) / (double)world.TicksPerSecond;
        return new(body.Velocity.X, body.Position.Z, body.Position.Y - (1f + height), windowSpeed, load, left / seconds, right / seconds,
            admittedCos, windowCos, sidewaysExcess, sidewaysShare, frictionExcess, lastSideways,
            IslandEnergyEnvelope.Read(samples, 0, Mass, 1.0 / world.TicksPerSecond));
    }

    /// <summary>The sphere's mechanical energy (J): its kinetic energy, translational and rotational (I = 0.4·m·R² about every axis),
    /// and its potential energy above the world origin.</summary>
    private static double Energy(LawBody body) =>
        .5 * Mass * body.Speed * body.Speed + .5 * .4 * Mass * SphereRadius * SphereRadius * body.Spin * body.Spin + Mass * G * body.Position.Y;

    private static int Rail(ContactPoint point) => point.A.Motion == RigidMotionKind.Static ? point.A.BodySlot : point.B.BodySlot;

    private static float RollOnFloor(float sphereRolling, float floorRolling, bool reversed)
    {
        var scene = new LawScene(bench: false);
        void Floor() => scene.StaticBox(new(0f, .9f, 0f), new(3f, .1f, 1f), material: new LawMaterial(0f, .1f, Mu, floorRolling));
        GpuBodyId Ball() => scene.Sphere(new(-1.5f, 1f + SphereRadius, 0f), SphereRadius, Mass,
            new LawMaterial(0f, .1f, Mu, sphereRolling), new(Start, 0f, 0f), new(0f, 0f, -Start / SphereRadius), 0f, LawScene.Gravity);
        GpuBodyId sphere;
        if (reversed) { sphere = Ball(); Floor(); }
        else { Floor(); sphere = Ball(); }
        var world = scene.Admit();
        return world.Step(world.TicksPerSecond)[sphere].Velocity.X;
    }

    // The rolling law on the rails (Physics Core §5.6 item 2). Each contact pairs a sphere side (radius R = 0.05 m) with a cylinder side
    // (0.1 m), so r = 0.1 m, and C_rr is the pair's larger coefficient, 0.03. Contact i's rolling row saturates at the torque
    // τ_i = C_rr·r·N_i, N_i its own normal force, against the spin in its tangent plane: the sphere spins at ω about the line through its
    // contacts, parallel to Z, and that spin's part in contact i's tangent plane is ω·cos θ, θ the normal's angle from vertical, so the
    // row's torque about Z is C_rr·r·N_i·cos θ. The along-roll friction F (no slip, v = ω·ρ, ρ = R·cos θ) gives m·dv/dt = −F and
    // I·dω/dt = F·ρ − C_rr·r·cos θ·ΣN_i (the sideways friction and the normals exert no torque about Z), so
    // (m + I ÷ ρ²)·dv/dt = −C_rr·r·cos θ·ΣN_i ÷ ρ = −C_rr·(r ÷ R)·ΣN_i: each rail's loss is the force-equivalent C_rr·(r ÷ R)·N_i, and the
    // sphere slows at a = C_rr·(r ÷ R)·ΣN_i ÷ (m·(1 + 0.4·R² ÷ ρ²)), which the test integrates over every substep's committed normal
    // impulses and own normals (RailRun.Load) over the window from the settled seat (WindowStart, 0.25 s) to 1 s. The rails' N_i is not
    // m·g ÷ (2 cos θ): the seat's split of the weight between the two normal rows and the sideways friction rows is indeterminate
    // (Physics Core Solver Annex, Rank), so the case checks the law at the normal impulses the solve gave each rail, at the acceptance's
    // 60° and at 30°, 45° and 75° (coordinator ruling of 12 December 2026, which replaced the closed form m·g ÷ cos θ for ΣN_i once the
    // converged sweep was shown not to be the cause of the shortfall).
    // Band: the acceptance's own, the predicted speed at 1 s within 2 %. The law's own error is far inside it: the impulses are summed
    // over every substep, not sampled, ρ is read from each substep's normals, the committed speed and each f32 impulse round below
    // 10⁻⁶ of the speed's change, and the along-roll friction row targets no slip from each substep's start, so a solver residual in it
    // shifts the split of v and ω by that residual without accumulating. The band excludes each wrong reading at the same normal
    // impulses: the smaller radius, r = R (failure: a ball on a curved support rolling visibly further than its rolling resistance
    // allows, the loss taken at the wrong radius), and the force C_rr·N_i with r ÷ R dropped (the same failure), each half the
    // deceleration (the two coincide here, the larger radius being twice the sphere's); the pair's mean coefficient, 0.02, two thirds;
    // the smaller, 0.01, one third; the geometric mean, 0.0173, 0.577 of it (failure: a soft surface's rolling loss diluted by a harder
    // partner). The sphere stays seated on the rails (its centre within 5 mm of the seat and of the centre line, a tenth of its radius),
    // the guard that the speed is read on the rails.
    [Theory]
    [InlineData(false, 60f)]
    [InlineData(true, 60f)]
    [InlineData(false, 30f)]
    [InlineData(false, 45f)]
    [InlineData(false, 75f)]
    public void ASphereOnTwoCylinderRailsSlowsAtTheLargerRadiusAndCoefficient(bool reversed, float degrees)
    {
        var run = RollOnRails(.03f, .01f, reversed, degrees);
        float At(float rolling, float radius) => (float)(run.WindowSpeed - rolling * (radius / SphereRadius) * run.Load);
        var expected = At(.03f, RailRadius);
        var ideal = Mass * G / (2f * MathF.Cos(degrees * MathF.PI / 180f));
        Assert.True(MathF.Abs(run.Speed - expected) <= .02f * expected,
            $"the sphere moves at {run.Speed:F4} m/s at 1 s from {run.WindowSpeed:F4} m/s at 0.25 s; the rolling law at the solved normal " +
            $"impulses gives {expected:F4} (mean normal forces {run.LeftNormal:F3} N and {run.RightNormal:F3} N, m·g ÷ (2 cos θ) = " +
            $"{ideal:F3} N; cos θ {run.AdmittedCos:F5} admitted, {run.WindowCos:F5} over the window)");
        Assert.True(MathF.Abs(run.Lateral) <= .005f && MathF.Abs(run.Height) <= .005f,
            $"guard: the sphere left its seat ({run.Lateral}, {run.Height})");
        var dropped = (float)(run.WindowSpeed - .03f * run.Load);
        foreach (var (label, wrong) in new[] { ("smaller radius", At(.03f, SphereRadius)), ("r ÷ R dropped", dropped),
            ("mean coefficient", At(.02f, RailRadius)), ("smaller coefficient", At(.01f, RailRadius)),
            ("geometric mean", At(MathF.Sqrt(.03f * .01f), RailRadius)) })
            Assert.True(MathF.Abs(wrong - expected) > .02f * expected, $"guard: the {label} reading, {wrong:F4} m/s, lies inside the band");
    }

    // The seat's indeterminate friction is a valid state, not a defect (coordinator ruling 2 of 12 December 2026). On the 45° seat the
    // sideways friction rises towards μ·N_i over the first half second while the normal impulses fall, the weight moving from the normal
    // rows to the friction rows: the split the indeterminate seat leaves to the solve's history. It is valid while each contact's
    // friction stays within its Coulomb limit and the seat makes no energy: at every substep each contact's sideways friction
    // impulse is at most μ times its normal impulse (failure: a seat gripping harder than its friction allows, so a ball held where it
    // should slip) and the two contacts' summed friction at most μ·(Λ₁ + Λ₂), the part of each contact's along-roll friction the
    // committed velocities resolve (CoulombRounding, the inference's own f32 rounding); and §7 Island Energy holds for the sphere alone
    // against the static rails, W_paid = 0 and no sink allowance, its reference the admitted state (failure: a ball on a seat gaining
    // energy from its own friction). Measured: the sideways friction reaches 0.998 of μ·Λ and 2.31 N a contact at 1 s, never above it,
    // and the sphere's energy only falls.
    [Fact]
    public void OnThe45DegreeSeatTheFrictionStaysWithinItsCoulombLimitAndTheSphereGainsNoEnergy()
    {
        var run = RollOnRails(.03f, .01f, false, 45f);
        Assert.True(run.SidewaysExcess <= CoulombRounding,
            $"a contact's sideways friction impulse exceeds μ·Λ by {run.SidewaysExcess:E3} N·s (at most {run.SidewaysShare:F5} of μ·Λ)");
        Assert.True(run.FrictionExcess <= CoulombRounding,
            $"the two contacts' friction impulse exceeds μ·(Λ₁ + Λ₂) by {run.FrictionExcess:E3} N·s");
        IslandEnergyEnvelope.Assert(run.Energy, Mass, $"the sphere on the 45° seat (sideways friction at most {run.SidewaysShare:F5} " +
            $"of μ·Λ, {run.LastSideways:F3} N a contact at 1 s)");
    }

    // Control: rolling resistance 0 on both sides keeps 1 m/s within 1 % over the same second (failure: a loss with no declared cause).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithoutRollingResistanceTheSphereKeepsItsSpeedOnTheRails(bool reversed)
    {
        var run = RollOnRails(0f, 0f, reversed);
        Assert.True(MathF.Abs(run.Speed - Start) <= .01f * Start, $"the resistance-free sphere moves at {run.Speed:F4} m/s at 1 s");
        Assert.True(MathF.Abs(run.Lateral) <= .005f && MathF.Abs(run.Height) <= .005f,
            $"guard: the sphere left its seat ({run.Lateral}, {run.Height})");
    }

    // Boundary: on a flat static floor of rolling resistance 0.01, whose side has no radius, the sphere's own radius 0.05 m and the pair's
    // larger coefficient 0.03 give C_rr·g ÷ 1.4 = 0.210 m/s², 0.790 m/s at 1 s within 2 %; the mean coefficient gives 0.860 m/s, the
    // smaller 0.930 m/s and the geometric mean 0.879 m/s (the same failure).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnAFlatFloorTheSpheresOwnRadiusAndTheLargerCoefficientApply(bool reversed)
    {
        var speed = RollOnFloor(.03f, .01f, reversed);
        float At(float rolling) => Start - rolling * G / 1.4f;
        var expected = At(.03f);
        Assert.True(MathF.Abs(speed - expected) <= .02f * expected,
            $"the sphere moves at {speed:F4} m/s at 1 s; the rolling law gives {expected:F4}");
        foreach (var (label, wrong) in new[] { ("mean coefficient", At(.02f)), ("smaller coefficient", At(.01f)),
            ("geometric mean", At(MathF.Sqrt(.03f * .01f))) })
            Assert.True(MathF.Abs(wrong - expected) > .02f * expected, $"guard: the {label} reading, {wrong:F4} m/s, lies inside the band");
    }
}
