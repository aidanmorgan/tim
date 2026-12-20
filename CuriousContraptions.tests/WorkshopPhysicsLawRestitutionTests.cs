using System.Buffers.Binary;
using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>
/// Engine restitution slice (24 Oct 2026): the one restitution law on the shipped C# engine (WorkshopPhysicsEngine) through real
/// admission and tick progression. Box2D v3 semantics mapped onto the 480 Hz substep (each substep is a whole step): a point bounces
/// when it carried normal impulse in that substep and its substep-start approach exceeds the pair's bounce threshold; a manifold's
/// bouncing points are solved together to −e·v_n; friction and rolling are solved once more with the bounce impulse in their cones.
/// Every bound is derived from e, g, the 120 Hz commit period T and m·g·s_slop (s_slop = 0.2 mm, Physics Core §5.5), never from
/// observed output.
/// </summary>
public sealed class WorkshopPhysicsLawRestitutionTests
{
    [Theory]
    [InlineData(true, 1f)]
    [InlineData(true, 0f)]
    [InlineData(false, 1f)]
    public void IncomingContactFundsSupportedReceiverLiftWithoutCreatingEnergy(bool incoming, float restitution)
    {
        var scene = new LawScene();
        var material = new LawMaterial(restitution, .1f, 0f, 0f);
        var receiver = scene.Sphere(new(0, LawScene.BenchY + .3f, 0), .3f, 1f,
            material, default, default, 0f, LawScene.Gravity);
        var projectile = incoming
            ? scene.Sphere(new(-1, LawScene.BenchY + .1f, 0), .1f, 2f,
                material, new(3, 0, 0), default, 0f, 0f)
            : default;
        var maximumLift = 0f;
        scene.Admit().Step(180, (_, state) =>
        {
            var lifted = state[receiver];
            var height = lifted.Position.Y - (LawScene.BenchY + .3f);
            maximumLift = MathF.Max(maximumLift, height);
            var energy = .5 * Squared(lifted.Velocity) + G * height +
                .5 * .4 * .3 * .3 * Squared(lifted.Angular);
            if (incoming)
            {
                var moving = state[projectile];
                energy += Squared(moving.Velocity) + .4 * .1 * .1 * Squared(moving.Angular);
            }
            // Projectile starts with 9 J; 0.05 J is a 5 mm receiver-height allowance,
            // substantially below the required visible lift and independent of solver residuals.
            Assert.True(energy <= (incoming ? 9 : 0) + .05, $"Contact created energy: {energy} J.");
        });
        // The offset hit has upward normal component 1/2. Equal-contact impulse gives
        // about 1.73 m/s upward at e=1 versus .87 m/s at e=0, hence .15 m versus .038 m rise.
        if (incoming && restitution == 1)
            Assert.True(maximumLift > .06f, $"Paid elastic transfer did not clear 6 cm: {maximumLift} m.");
        else
            Assert.InRange(maximumLift, 0, incoming ? .06f : .005f);
    }

    private static readonly float BenchY = LawScene.BenchY;
    private static readonly float G = -(float)LawScene.Gravity;
    private const double T = 1.0 / 120;
    private static Vector3 At(float x, float y, float z = 0f) => new(x, y, z);
    private static double Squared(Vector3 v) => (double)v.X * v.X + (double)v.Y * v.Y + (double)v.Z * v.Z;
    /// <summary>The energy a tick may add: lifting 1 kg through the slop band, s_slop = 0.2 mm (Physics Core §5.5), 1.96 mJ. Failure: a
    /// phantom contact depth pushed out at the 0.15 m/s push cap (Physics Core §7, Push-Out Speed) over the 1/120 s tick → a 1.25 mm
    /// lift, 12.3 mJ; correct: no gain beyond the slop band. 1.96 mJ is inside half that gap.</summary>
    private static double Slop => G * 0.0002;

    public enum Body { Sphere, BoxOnBench, BoxOnBox, CylinderOnCap }

    private static readonly float SphereRadius = .1f;
    private static readonly Vector3 BoxHalf = At(.25f, .1f, .15f);
    private static readonly float CylinderRadius = .2f, CylinderHalf = .15f;

    /// <summary>Kinetic plus potential energy (J) of the 1 kg dropped body from its admitted f32 geometry.</summary>
    private static double Energy(Body body, LawBody b)
    {
        var w = Vector3.Transform(b.Angular, Quaternion.Inverse(b.Rotation));
        double rotation = body switch
        {
            Body.Sphere => .4 * SphereRadius * SphereRadius * Squared(w),
            Body.CylinderOnCap => (CylinderRadius * CylinderRadius / 4.0 + CylinderHalf * CylinderHalf / 3.0) * ((double)w.X * w.X + (double)w.Z * w.Z) +
                CylinderRadius * CylinderRadius / 2.0 * w.Y * w.Y,
            _ => ((double)BoxHalf.Y * BoxHalf.Y + BoxHalf.Z * BoxHalf.Z) / 3 * w.X * w.X + ((double)BoxHalf.X * BoxHalf.X + BoxHalf.Z * BoxHalf.Z) / 3 * w.Y * w.Y +
                ((double)BoxHalf.X * BoxHalf.X + BoxHalf.Y * BoxHalf.Y) / 3 * w.Z * w.Z,
        };
        return .5 * Squared(b.Velocity) + .5 * rotation + G * (b.Position.Y - BenchY);
    }

    /// <summary>The dropped body's lowest point (its position) from its admitted f32 geometry.</summary>
    private static Vector3 Lowest(Body body, LawBody b)
    {
        switch (body)
        {
            case Body.Sphere: return b.Position - SphereRadius * Vector3.UnitY;
            case Body.CylinderOnCap:
            {
                var axis = Vector3.Transform(Vector3.UnitY, b.Rotation);
                var side = axis.Y * axis - Vector3.UnitY; // toward the rim's lowest point, across the axis
                var across = side.LengthSquared() > 1e-12f ? Vector3.Normalize(side) : Vector3.Zero;
                return b.Position - MathF.Sign(axis.Y) * CylinderHalf * axis + CylinderRadius * across;
            }
            default:
            {
                var lowest = b.Position; var y = float.PositiveInfinity;
                foreach (var sx in new[] { -1f, 1f }) foreach (var sy in new[] { -1f, 1f }) foreach (var sz in new[] { -1f, 1f })
                {
                    var corner = b.Position + Vector3.Transform(new Vector3(sx * BoxHalf.X, sy * BoxHalf.Y, sz * BoxHalf.Z), b.Rotation);
                    if (corner.Y < y) { y = corner.Y; lowest = corner; }
                }
                return lowest;
            }
        }
    }

    /// <summary>The dropped body's own sink H (Physics Core §7): on a horizontal support it is the depth of its lowest point below the
    /// support's top face, the bench or, under the drop of <see cref="Body.BoxOnBox"/>, the static box top (0.6 m wide, 1 m deep) where
    /// that point lies over it. A depth of 5 mm or more is not admitted as a sink (Temporary Penetration bounds every contact under
    /// 5 mm), so it counts 0: the strictest reading. Returns the allowance m·g·H for the 1 kg body.</summary>
    private static double SinkAllowance(Body body, LawBody b)
    {
        var lowest = Lowest(body, b);
        var support = body == Body.BoxOnBox && MathF.Abs(lowest.X) <= .3f && MathF.Abs(lowest.Z) <= .5f ? BenchY + .6f : BenchY;
        var depth = support - lowest.Y;
        return depth is > 0f and < .005f ? G * depth : 0;
    }

    /// <summary>One §7 Island Energy sample of the dropped body (<see cref="IslandEnergyEnvelope"/>).</summary>
    private static IslandEnergyEnvelope.Sample Sample(Body body, LawBody b, int bodiesInContact) =>
        new(Energy(body, b), SinkAllowance(body, b), bodiesInContact, IslandEnergyEnvelope.Still(b));

    /// <summary>The body's resting centre height and the scene with it placed <paramref name="drop"/> m above it.</summary>
    private static (LawWorld World, GpuBodyId Id, float RestY) Drop(Body body, LawMaterial material, float drop, Quaternion? rotation = null,
        Vector3 spin = default)
    {
        var scene = new LawScene();
        float rest;
        GpuBodyId id;
        switch (body)
        {
            case Body.Sphere:
                rest = BenchY + SphereRadius;
                id = scene.Sphere(At(0, rest + drop), .1f, 1f, material, default, spin, 0f, LawScene.Gravity, rotation: rotation);
                break;
            case Body.BoxOnBench:
                rest = BenchY + BoxHalf.Y;
                id = scene.Box(At(0, rest + drop), At(.25f, .1f, .15f), 1f, material, rotation, angular: spin);
                break;
            case Body.BoxOnBox:
                scene.StaticBox(At(0, BenchY + .3f), At(.3f, .3f, .5f), null, LawMaterial.Bench);
                rest = BenchY + .6f + BoxHalf.Y;
                id = scene.Box(At(0, rest + drop), At(.25f, .1f, .15f), 1f, material, rotation, angular: spin);
                break;
            case Body.CylinderOnCap:
                rest = BenchY + CylinderHalf;
                id = scene.Cylinder(At(0, rest + drop), .2f, .15f, 1f, material, rotation, angular: spin);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(body), body, "Unknown body.");
        }
        return (scene.Admit(), id, rest);
    }

    // ---- an elastic ball never bounces higher (coordinator ruling E-1 of 11 December 2026) ----

    /// <summary>A 1 kg ball (r 0.1 m, no drag) dropped 0.5 m onto the bench at e = 1 (Physics Core §5.6 item 4: the approach is measured
    /// before the substep's loads and the restitution cap starts from the kinetic energy before them plus the gravity work over the
    /// substep's displacement; failure excluded: a perfectly elastic ball gaining m·g·v·h, about 62.6 mJ or 6 mm, each bounce, as it did
    /// with the approach measured after gravity). Over 3 s (four bounces) each sampled apex is at most the previous one plus the tick
    /// sampling's error g·T²/8 (85 µm at 120 Hz: the true apex lies between two samples), and at least the previous one less the bounce's
    /// losses and that sampling error, so a ball that stopped bouncing also fails. The losses are the bounce's, at most v·h (a rebound
    /// may start up to one substep of travel above the surface: 3.13 m/s ÷ 480 ≈ 6.5 mm), and the substep integrator's, derived from its
    /// scheme (L2S adds g·h to the velocity, then L7 moves the position by h times the new velocity): a fall of N substeps from rest
    /// descends g·h²·N(N + 1)/2 to arrive at v = N·g·h, and a rise of N substeps from v climbs g·h²·N(N − 1)/2, so one bounce's flight
    /// returns g·h²·N = v·h lower than it started (another 6.5 mm; per substep g·h²/2 of height, m·g·g·h²/2 ≈ 0.21 mJ for 1 kg).</summary>
    [Fact]
    public void AnElasticBallDroppedHalfAMetreNeverBouncesHigher()
    {
        const float substep = 1f / 480f;
        var scene = new LawScene();
        var rest = BenchY + SphereRadius;
        var id = scene.Sphere(At(0, rest + .5f), SphereRadius, 1f, new LawMaterial(1f, .1f, 0f, 0f), default, default, 0f, LawScene.Gravity);
        var world = scene.Admit();
        var heights = new List<float>();
        world.Step(3 * world.TicksPerSecond, (_, state) => heights.Add(state[id].Position.Y - rest));
        var apexes = new List<float>();
        for (var i = 1; i + 1 < heights.Count; i++)
            if (heights[i] > heights[i - 1] && heights[i] >= heights[i + 1]) apexes.Add(heights[i]);
        Assert.True(apexes.Count >= 4, $"{apexes.Count} apexes in 3 s");
        var sampling = G * (float)(T * T) / 8f;
        var loss = 2f * MathF.Sqrt(2f * G * .5f) * substep;
        float previous = .5f;
        foreach (var apex in apexes)
        {
            Assert.InRange(apex, previous - loss - sampling, previous + sampling);
            previous = apex;
        }
    }

    // ---- flat drops: e² bounce, no spin, no per-tick gain ----

    public static TheoryData<Body, float> FlatDrops()
    {
        var data = new TheoryData<Body, float>();
        foreach (var body in Enum.GetValues<Body>())
            foreach (var e in new[] { 0f, .3f, .6f, 1f })
                data.Add(body, e);
        return data;
    }

    /// <summary>A body dropped 0.5 m flat onto the bench (or a static box top). Sampled at the 120 Hz commit, the first rising tick's
    /// speed over the last falling tick's lies in [e − g·T·(1+e)/v_in, e·(1 + g·T/v_in)] (gravity acts for at most one period around
    /// the impact). Failure: a contact law returning e² of the speed → 0.09 at e = 0.3 and 0.36 at e = 0.6; correct e. With
    /// v_in ≈ 3.1 m/s the band reaches 0.034 below e at 0.3 and 0.042 at 0.6, inside the half-gaps 0.105 and 0.12 (at e = 1, e² = e and
    /// the row checks the elastic return only). A flat landing leaves without visible spin; e = 0 never leaves the support; and Physics
    /// Core §7 Island Energy holds (<see cref="IslandEnergyEnvelope"/>).</summary>
    [Theory]
    [MemberData(nameof(FlatDrops))]
    public void AFlatDropReboundsAtItsRestitutionWithoutSpinOrEnergyGain(Body body, float e)
    {
        var (world, id, rest) = Drop(body, new LawMaterial(e, .1f, .5f, 0f), .5f);
        WorkshopPhysicsEngine engine = null!;
        List<IslandEnergyEnvelope.Sample> samples = [Sample(body, world.Initial(id), 0)];
        double vIn = 0; double? vOut = null; var spinOut = 0f; var rising = false; var highestAfterImpact = double.NegativeInfinity;
        var landed = false;
        world.Step(3 * world.TicksPerSecond, (_, state) =>
        {
            var b = state[id];
            samples.Add(Sample(body, b, IslandEnergyEnvelope.BodiesInContact(engine)));
            // The impact tick: near the support, no longer falling at more than half the last arrival speed.
            if (!landed && vIn > 1 && b.Position.Y - rest < .05f && b.Velocity.Y > -.5 * vIn) landed = true;
            if (!landed && b.Velocity.Y < 0) vIn = -b.Velocity.Y;
            if (landed) highestAfterImpact = Math.Max(highestAfterImpact, b.Position.Y - rest);
            if (landed && !rising && vOut is null && b.Velocity.Y > 0) { vOut = b.Velocity.Y; spinOut = b.Angular.Length(); rising = true; }
        }, prepare: e => engine = e);
        Assert.True(landed, "the body lands");
        IslandEnergyEnvelope.Assert(IslandEnergyEnvelope.Read(samples, 0, 1, 1.0 / world.TicksPerSecond), 1, $"{body} e {e}");
        var eh = (float)e;
        if (eh == 0f)
        {
            Assert.True(highestAfterImpact <= .001, $"e = 0 left the support by {highestAfterImpact * 1000:F3} mm");
            return;
        }
        Assert.True(vOut is not null, "the body rebounds");
        var ratio = vOut!.Value / vIn;
        var g = G * T / vIn;
        Assert.InRange(ratio, eh - g * (1 + eh), eh * (1 + g));
        // No spin (failure: the bounce impulse e·m·v_in, 0.94 N·s at e = 0.3 from v_in = 3.13 m/s, landing on one point of the face
        // rather than across its manifold → the box spinning at |(0.94 × 0.15 ÷ 0.0108, 0.94 × 0.25 ÷ 0.0242)| = 16 rad/s about its
        // corner (I_x = (0.1² + 0.15²)/3, I_z = (0.25² + 0.1²)/3 kg·m²), the cylinder at 0.94 × 0.2 ÷ 0.0175 = 11 rad/s about its rim
        // (I = (3 × 0.2² + 0.3²)/12 kg·m²), more at higher e; a sphere's normal impulse passes its centre, so for it the defect is
        // friction acting with no slip, up to its Coulomb bound μ(1 + e)·m·v_in = 0.5 × 1.3 × 3.13 = 2.0 N·s at r = 0.1 m → up to
        // 2.0 × 0.1 ÷ 0.004 = 51 rad/s, I = 0.4 × 0.1² kg·m²; correct 0). Bound: under the §5.3 at-rest spin, 0.02 rad/s, far inside half
        // the smallest of these gaps.
        Assert.True(spinOut < .02f, $"a flat landing left spinning at {spinOut} rad/s");
    }

    // ---- random poses: no per-tick gain at any e ----

    public static TheoryData<Body, float> RandomDrops()
    {
        var data = new TheoryData<Body, float>();
        foreach (var body in Enum.GetValues<Body>())
            foreach (var e in new[] { 0f, .3f, .55f, .6f, 1f })
                data.Add(body, e);
        return data;
    }

    /// <summary>Forty seeded poses per body and e (random orientation, spin ±3 rad/s per axis, drop 0.1–0.6 m above the resting
    /// height plus 0.35 m), each one passive set: Physics Core §7 Island Energy holds (<see cref="IslandEnergyEnvelope"/>: no net gain
    /// once a contact event has settled, and a transient excess carrying the body at most 2 mm), including e = 1. Before this slice a
    /// deferred bounce on a stale approach added up to 8.8 J in one tick.</summary>
    [Theory]
    [MemberData(nameof(RandomDrops))]
    public void RandomPoseDropsKeepIslandEnergy(Body body, float e)
    {
        var rng = new Random(4100 + (int)body * 10 + (int)(e * 100));
        (int Case, IslandEnergyEnvelope.Reading Reading) worstSustained = (-1, IslandEnergyEnvelope.Reading.None), worstTransient = worstSustained;
        for (var i = 0; i < 40; i++)
        {
            var q = Quaternion.Normalize(new((float)(rng.NextDouble() * 2 - 1), (float)(rng.NextDouble() * 2 - 1), (float)(rng.NextDouble() * 2 - 1),
                (float)(rng.NextDouble() * 2 - 1)));
            var spin = new Vector3((float)(rng.NextDouble() * 6 - 3), (float)(rng.NextDouble() * 6 - 3), (float)(rng.NextDouble() * 6 - 3));
            var (world, id, _) = Drop(body, new LawMaterial(e, .1f, .5f, 0f), (float)(rng.NextDouble() * .5 + .1) + .35f, q, spin);
            var samples = IslandEnergyEnvelope.Run(world, 3 * world.TicksPerSecond, get =>
            {
                var b = get(id);
                return (Energy(body, b), SinkAllowance(body, b), IslandEnergyEnvelope.Still(b));
            });
            var reading = IslandEnergyEnvelope.Read(samples, 0, 1, 1.0 / world.TicksPerSecond);
            if (reading.SustainedExcess > worstSustained.Reading.SustainedExcess) worstSustained = (i, reading);
            if (reading.TransientMetres > worstTransient.Reading.TransientMetres) worstTransient = (i, reading);
        }
        IslandEnergyEnvelope.Assert(worstSustained.Reading, 1, $"case {worstSustained.Case}");
        IslandEnergyEnvelope.Assert(worstTransient.Reading, 1, $"case {worstTransient.Case}");
    }

    // ---- friction during the bounce (Coulomb over the whole normal impulse) ----

    /// <summary>A Basketball (r, m from its declaration; solid sphere I = 0.4 m r²) at 2 m/s with spin ω about z strikes an equal
    /// resting ball head-on (no gravity, drag or rolling resistance). Normal impulse Λ = (m/2)(1+e)v; tangential effective mass
    /// m_t = m/7; initial slip ω r. Sliding throughout when μΛ &lt; m_t·ω r: the struck ball's tangential speed is μ(1+e)v/2 and the
    /// slip keeps its sign; otherwise it sticks and takes ω r/7. Sliding holds to f32 arithmetic (2^-20); sticking within the solver's 1 %
/// onset-slip residual.</summary>
    [Theory]
    [InlineData(10f)]
    [InlineData(.3f)]
    public void ABallStrikeTransfersTheCoulombShareOfTangentialImpulse(float spin)
    {
        var material = LawMaterial.Ball(LawBall.Basketball) with { Rolling = 0f };
        float r = LawBalls.Radius(LawBall.Basketball), m = LawBalls.Mass(LawBall.Basketball);
        var scene = new LawScene();
        var a = scene.Sphere(At(-1, 1), r, m, material, At(2, 0, 0), At(0, 0, spin), 0f, 0f);
        var b = scene.Sphere(At(0, 1), r, m, material, default, default, 0f, 0f);
        var world = scene.Admit();
        var final = world.Step(world.TicksPerSecond);
        double e = material.Restitution * material.Restitution, mu = Math.Sqrt(material.Friction * material.Friction), v = 2;
        var normal = m / 2 * (1 + e) * v;
        var slip0 = spin * r;
        var sliding = mu * normal < m / 7 * slip0;
        var expected = sliding ? mu * normal / m : slip0 / 7;
        Assert.Equal(spin > 1, sliding);
        // Sliding: the transfer is the closed form computed from exact f32 μ, e, m and v, so it holds to f32 arithmetic (2^-20 relative,
        // sixteen roundings of 2^-24). Sticking: the onset of contact slips until the normal impulse can hold the spin, so the struck ball
        // takes slightly less than ω r/7; that is the solver's sticking residual (1 %), not a precision allowance.
        var tolerance = sliding ? 1.0 / (1 << 20) : .01;
        Assert.InRange(final[b].Velocity.Y, (1 - tolerance) * expected, (1 + tolerance) * expected);
        // Contact-point slip after the impact: (v_A + ω_A × r_A − v_B − ω_B × r_B)·ŷ with r_A = +r x̂, r_B = −r x̂.
        var slip = final[a].Velocity.Y + final[a].Angular.Z * r - final[b].Velocity.Y + final[b].Angular.Z * r;
        if (sliding) Assert.True(slip > 0, $"the slip reversed ({slip})");
        else Assert.True(MathF.Abs(slip) < .01f * slip0 + 1e-4f, $"a sticking strike still slips ({slip})");
    }

    // ---- the bounce threshold ----

    /// <summary>A ball (no gravity or drag) meets a static box face at exactly the pair's bounce threshold: no bounce (it stops);
    /// one f32 step faster: it rebounds at e·v.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheBounceThresholdIsStrict(bool above)
    {
        var threshold = .1f;
        var speed = above ? MathF.BitIncrement(threshold) : threshold;
        var scene = new LawScene(bench: false);
        scene.StaticBox(At(0, 0), At(1, .5f, 1), null, new LawMaterial(1f, .1f, 0f, 0f));
        var ball = scene.Sphere(At(0, .5f + .1f + .002f), .1f, 1f, new LawMaterial(.5f, .1f, 0f, 0f), At(0, -speed, 0), default, 0f, 0f);
        var world = scene.Admit();
        var final = world.Step(world.TicksPerSecond)[ball];
        if (above) Assert.InRange(final.Velocity.Y, .5f * speed * .99f, .5f * speed * 1.01f);
        else Assert.True(MathF.Abs(final.Velocity.Y) < 1e-4f, $"a threshold approach bounced ({final.Velocity.Y})");
    }

    // ---- speculative sphere contacts take the touch normal ----

    /// <summary>Frictionless elastic reflection off curved features (no gravity): a ball (r 0.1) off a static cylinder's rim
    /// (r 0.3, half-width 0.4, axis along Z; centre path x = r_cyl + 0.05, so n = (0.05, 0, √(0.1² − 0.05²))/0.1) and off a static
    /// sphere (r 0.3, impact parameter 0.2 = 0.4 sin 30°, n = (cos 30°, sin 30°, 0)). The outgoing velocity is v − 2(v·n)n within 2°
    /// and 1 % of its speed at every speed from 2 to 12 m/s: the bounce is resolved in the substep that stops it, so the contact
    /// normal is taken at the predicted touch, not across the speculative gap.</summary>
    [Theory]
    [InlineData(2f)]
    [InlineData(3f)]
    [InlineData(6f)]
    [InlineData(12f)]
    public void ABallReflectsOffCurvedFeaturesAboutTheTouchNormalAtEverySpeed(float speed)
    {
        var elastic = new LawMaterial(1f, .1f, 0f, 0f);
        var alongZ = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
        void Reflects(Action<LawScene> partner, Vector3 start, Vector3 velocity, Vector3 normal, string feature)
        {
            var scene = new LawScene(bench: false);
            partner(scene);
            var ball = scene.Sphere(start, .1f, 1f, elastic, velocity, default, 0f, 0f);
            var world = scene.Admit();
            var final = world.Step(2 * world.TicksPerSecond)[ball];
            var expected = velocity - 2 * Vector3.Dot(velocity, normal) * normal;
            var angle = Math.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(final.Velocity), Vector3.Normalize(expected)), -1f, 1f)) * 180 / Math.PI;
            Assert.True(angle < 2, $"{feature} at {speed} m/s: outgoing {final.Velocity} vs {expected} ({angle:F2}°)");
            Assert.InRange(final.Velocity.Length(), .99f * expected.Length(), 1.01f * expected.Length());
        }
        Reflects(s => s.StaticCylinder(At(0, 1), .3f, .4f, alongZ, elastic), At(.3f + .05f, 1, 1.5f), At(0, 0, -speed),
            Vector3.Normalize(new Vector3(.05f, 0, MathF.Sqrt(.01f - .0025f))), "rim");
        Reflects(s => s.StaticSphere(At(0, 1), .3f, Quaternion.Identity, elastic), At(1.5f, 1.2f, 0), At(-speed, 0, 0),
            new Vector3(MathF.Cos(MathF.PI / 6), .5f, 0), "sphere");
    }

    /// <summary>The joined_pipe bend impact, isolated: a ball (r 0.1, 1 kg, Basketball restitution and friction, no rolling
    /// resistance, no gravity) falls at 11.6 m/s onto a static face inclined 60° (n = (−sin 60°, cos 60°, 0)) of the Receiver
    /// material (e = e_ball·e_face, μ = √(μ_ball μ_face)). The impact slides throughout when μ(1+e)|v_n| &lt; |v_t|/3.5 (solid sphere,
    /// m_t = m/3.5): v' = e|v_n| n + (v_t + μ(1+e)|v_n|) t̂ with t̂ along the slip, within 1 % of the speed and 1°. Frictionless
    /// control: the same face with μ = 0 reflects to v − (1+e)(v·n)n within 1°.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABallOnAnInclinedFaceLeavesWithTheCoulombSlidingReflection(bool friction)
    {
        var ballMaterial = LawMaterial.Ball(LawBall.Basketball) with { Rolling = 0f, Friction = friction ? LawBalls.Friction(LawBall.Basketball) : 0f };
        var face = new LawMaterial(.12f, .1f, friction ? .3f : 0f, 0f);
        var n = new Vector3(-MathF.Sin(MathF.PI / 3), MathF.Cos(MathF.PI / 3), 0);
        var scene = new LawScene(bench: false);
        scene.StaticBox(At(0, 0), At(1, .5f, 1), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 3), face);
        var v = At(0, -11.6f, 0);
        var ball = scene.Sphere(n * (.5f + .1f) + At(0, .5f), .1f, 1f, ballMaterial, v, default, 0f, 0f);
        var world = scene.Admit();
        var final = world.Step(world.TicksPerSecond / 2)[ball];
        double e = (ballMaterial.Restitution) * (double)(face.Restitution), mu = Math.Sqrt((double)(ballMaterial.Friction) * (face.Friction));
        var vn = Vector3.Dot(v, n);
        var vt = v - vn * n;
        var tangent = Vector3.Normalize(vt);
        var normalImpulse = (1 + e) * -vn;
        Assert.True(mu * normalImpulse < vt.Length() / 3.5, "the impact slides throughout");
        var expected = (float)(e * -vn) * n + (float)(vt.Length() - mu * normalImpulse) * tangent;
        var angle = Math.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(final.Velocity), Vector3.Normalize(expected)), -1f, 1f)) * 180 / Math.PI;
        Assert.True(angle < 1, $"outgoing {final.Velocity} vs {expected} ({angle:F2}°)");
        Assert.InRange(final.Velocity.Length(), .99f * expected.Length(), 1.01f * expected.Length());
    }

    // ---- a body landing on a resting dynamic body (reviewer F1) ----

    private static readonly Vector3 LowerHalf = At(.3f, .1f, .3f);

    /// <summary>Kinetic plus potential energy (J) of a box of mass m and admitted half-extents.</summary>
    private static double BoxEnergy(LawBody b, float m, Vector3 half)
    {
        var w = Vector3.Transform(b.Angular, Quaternion.Inverse(b.Rotation));
        double x = half.X, y = half.Y, z = half.Z;
        return .5 * m * Squared(b.Velocity) + .5 * m * ((y * y + z * z) / 3 * w.X * w.X + (x * x + z * z) / 3 * w.Y * w.Y + (x * x + y * y) / 3 * w.Z * w.Z) +
            m * G * (b.Position.Y - BenchY);
    }

    /// <summary>The depth (m) of box <paramref name="b"/>'s deepest corner into the top face of a box support (centre, rotation, half
    /// extents) where that corner lies over the face, times the face normal's rise (a sink lifts the body along −g by that much); 0 when
    /// no corner is under the face or the depth is 5 mm or more (Temporary Penetration bounds every contact under 5 mm: the strictest
    /// reading).</summary>
    private static double OwnSinkIntoTop(LawBody b, Vector3 half, Vector3 centre, Quaternion rotation, Vector3 supportHalf)
    {
        var inverse = Quaternion.Inverse(rotation);
        var rise = Vector3.Transform(Vector3.UnitY, rotation).Y;
        var deepest = 0.0;
        foreach (var sx in new[] { -1f, 1f }) foreach (var sy in new[] { -1f, 1f }) foreach (var sz in new[] { -1f, 1f })
        {
            var corner = b.Position + Vector3.Transform(new Vector3(sx * half.X, sy * half.Y, sz * half.Z), b.Rotation);
            var local = Vector3.Transform(corner - centre, inverse);
            var depth = supportHalf.Y - local.Y;
            if (MathF.Abs(local.X) <= supportHalf.X && MathF.Abs(local.Z) <= supportHalf.Z && depth is > 0f and < .005f)
                deepest = Math.Max(deepest, depth * Math.Max(0f, rise));
        }
        return deepest;
    }

    /// <summary>The own sink (m) of a box on the bench: its lowest corner's depth below the bench top, 0 at 5 mm or more.</summary>
    private static double BenchSink(LawBody b, Vector3 half)
    {
        var lowest = float.PositiveInfinity;
        foreach (var sx in new[] { -1f, 1f }) foreach (var sy in new[] { -1f, 1f }) foreach (var sz in new[] { -1f, 1f })
            lowest = MathF.Min(lowest, (b.Position + Vector3.Transform(new Vector3(sx * half.X, sy * half.Y, sz * half.Z), b.Rotation)).Y);
        var depth = BenchY - lowest;
        return depth is > 0f and < .005f ? depth : 0;
    }

    /// <summary>A 1 kg box (half 0.25 × 0.1 × 0.15) dropped onto a 2 kg box (half 0.3 × 0.1 × 0.3) resting on the bench, both of
    /// material (e, 0.1, 0.5), over 3 s: Physics Core §7 Island Energy's reading of the pair (<see cref="IslandEnergyEnvelope"/>). The
    /// pair's sink H is the lower box's own sink into the bench plus the upper box's own sink into the lower box's top face or the
    /// bench (Physics Core §7: each body moved alone, every other held); the lightest body is the 1 kg box. The lower box rests in
    /// contact from admission, so the dropped pair holds a row when a tick's contact islands hold both bodies.</summary>
    private static IslandEnergyEnvelope.Reading StackReading(float e, Quaternion rotation, float height, float x, Vector3 spin)
    {
        var material = new LawMaterial(e, .1f, .5f, 0f);
        var scene = new LawScene();
        var lower = scene.Box(At(0, BenchY + .1f), At(.3f, .1f, .3f), 2f, material);
        var upper = scene.Box(At(x, BenchY + .5f + height), At(.25f, .1f, .15f), 1f, material, rotation, angular: spin);
        var world = scene.Admit();
        var samples = IslandEnergyEnvelope.Run(world, 3 * world.TicksPerSecond, get =>
        {
            LawBody low = get(lower), up = get(upper);
            var upperSink = Math.Max(OwnSinkIntoTop(up, BoxHalf, low.Position, low.Rotation, LowerHalf), BenchSink(up, BoxHalf));
            return (BoxEnergy(low, 2f, LowerHalf) + BoxEnergy(up, 1f, BoxHalf), G * (2 * BenchSink(low, LowerHalf) + upperSink),
                IslandEnergyEnvelope.Still(low, up));
        });
        return IslandEnergyEnvelope.Read(samples, 1, 1, 1.0 / world.TicksPerSecond);
    }

    /// <summary>The reviewer's two reproducers (review-engine-restitution.md F1): before the energy-bounded pass the e = 0.95 pose
    /// gained 26.5 mJ (31.5 mJ rise) and the e = 1 pose rose 455.8 mJ in a tick.</summary>
    private static readonly (float E, Quaternion Rotation, float Height, float X, Vector3 Spin)[] ReviewerReproducers =
    [
        (.95f, new(.15044264f, -.12781543f, .7329633f, .6509954f), .7497563f, .06098506f, new(-3.4555395f, .9491693f, .3111048f)),
        (1f, new(.5394204f, .28104627f, -.5952043f, .5251385f), .5262131f, .06089176f, new(1.5234644f, -.7419849f, -3.30802f)),
    ];

    /// <summary>200 seeded drops of the 1 kg box onto the resting 2 kg box per e (random orientation, spin ±4 rad/s per axis, drop
    /// 0.2–0.8 m, offset 0–0.2 m), after the reviewer's fixed reproducers of that e: Physics Core §7 Island Energy holds for the pair in
    /// every case, at every e up to 1.</summary>
    [Theory]
    [InlineData(.3f)]
    [InlineData(.6f)]
    [InlineData(.9f)]
    [InlineData(.95f)]
    [InlineData(1f)]
    public void BoxesDroppedOnARestingDynamicBoxKeepIslandEnergy(float e)
    {
        foreach (var reproducer in ReviewerReproducers.Where(reproducer => reproducer.E == e))
            IslandEnergyEnvelope.Assert(StackReading(e, reproducer.Rotation, reproducer.Height, reproducer.X, reproducer.Spin), 3,
                $"reviewer reproducer e {e}");
        var rng = new Random(5300 + (int)(e * 100));
        (int Case, IslandEnergyEnvelope.Reading Reading) worstSustained = (-1, IslandEnergyEnvelope.Reading.None), worstTransient = worstSustained;
        for (var i = 0; i < 200; i++)
        {
            var q = Quaternion.Normalize(new((float)(rng.NextDouble() * 2 - 1), (float)(rng.NextDouble() * 2 - 1), (float)(rng.NextDouble() * 2 - 1),
                (float)(rng.NextDouble() * 2 - 1)));
            var height = (float)(rng.NextDouble() * .6 + .2);
            var x = (float)rng.NextDouble() * .2f;
            var spin = new Vector3((float)(rng.NextDouble() * 8 - 4), (float)(rng.NextDouble() * 8 - 4), (float)(rng.NextDouble() * 8 - 4));
            var reading = StackReading(e, q, height, x, spin);
            if (reading.SustainedExcess > worstSustained.Reading.SustainedExcess) worstSustained = (i, reading);
            if (reading.TransientMetres > worstTransient.Reading.TransientMetres) worstTransient = (i, reading);
        }
        IslandEnergyEnvelope.Assert(worstSustained.Reading, 3, $"case {worstSustained.Case}");
        IslandEnergyEnvelope.Assert(worstTransient.Reading, 3, $"case {worstTransient.Case}");
    }

    /// <summary>A spinning face has one approaching edge and one separating edge. Net support
    /// cannot attract its centre downwards; the contacting edge responds, while energy remains
    /// bounded by the initial energy plus one slop of work. The lifted control sees gravity only.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(.5f)]
    public void APartiallyUnloadingFaceRespondsWithoutTensileAttraction(float restitution)
    {
        var material = new LawMaterial(restitution, .1f, 0f, 0f);
        foreach (var gap in new[] { 0f, .1f })
        {
            var scene = new LawScene();
            var id = scene.Box(At(0, BenchY + BoxHalf.Y + gap), BoxHalf, 1f, material,
                velocity: At(0, 3f), angular: At(0, 0, 20f));
            var world = scene.Admit(SimulationCadence.Hz240);
            var initial = world.Initial(id);
            var final = world.Step(1)[id];
            var gravityStep = G / world.TicksPerSecond;
            // No tensile attraction (failure: a contact holding the separating edge, rising at 3 + 20 × 0.25 = 8 m/s, → the centre pulled
            // down by up to 8 ÷ 3.59 ≈ 2.2 m/s; correct: no lower than gravity's step; 0.01 m/s bound).
            Assert.True(final.Velocity.Y >= initial.Velocity.Y - gravityStep - .01f);
            Assert.True(Energy(Body.BoxOnBench, final) <= Energy(Body.BoxOnBench, initial) + Slop);
            if (gap == 0f)
                // The approaching edge (3 − 20 × 0.25 = −2 m/s) is stopped by an impulse of 2 ÷ (1/m + 0.25²/I_z) = 2 ÷ 3.59 ≈ 0.56 N·s,
                // I_z = (0.25² + 0.1²)/3 kg·m² (failure: no support → Δv = 0; correct Δv ≈ 0.56 m/s at e = 0, more at e = 0.5; 0.25 m/s
                // is under half the gap).
                Assert.True(final.Velocity.Y > initial.Velocity.Y - gravityStep + .25f,
                    "The approaching edge must deliver real support.");
            else
            {
                // Lifted 0.1 m, nothing acts on it: §7 Untouched Motion, 1e-3 m/s per tick and 1e-3 m/s ÷ r_b = 3.2e-3 rad/s, r_b =
                // |(0.25, 0.1, 0.15)| = 0.308 m (failure: a contact acting across the gap → the touching case's ≈ 0.56 m/s; correct:
                // gravity's step only).
                Assert.InRange(final.Velocity.Y, initial.Velocity.Y - gravityStep - .001f, initial.Velocity.Y - gravityStep + .001f);
                Assert.InRange(final.Angular.Z, 20f - .0032f, 20f + .0032f);
            }
        }
    }

    /// <summary>A Basketball set down 2 mm above the bench comes to rest within the resting envelope (0.5 mm) and never rises above
    /// where it was set down: the 2 mm fall (≈ 0.2 m/s) bounces once at most and the bounces decay below the threshold.</summary>
    [Fact]
    public void ABallSetDownTwoMillimetresAboveTheBenchComesToRest()
    {
        var radius = LawBalls.Radius(LawBall.Basketball);
        var scene = new LawScene();
        var start = BenchY + radius + .002f;
        var ball = scene.Ball(LawBall.Basketball, At(0, start));
        var world = scene.Admit();
        var highest = float.NegativeInfinity;
        var final = world.Step(3 * world.TicksPerSecond, (_, state) => highest = MathF.Max(highest, state[ball].Position.Y))[ball];
        Assert.True(highest <= start, $"rose to {(highest - start) * 1000:F3} mm above where it was set down");
        Assert.True(final.Speed < 1e-3 && final.Spin < 1e-3, $"speed {final.Speed}, spin {final.Spin}");
        Assert.InRange(final.Position.Y, BenchY + radius - .0005f, BenchY + radius + .0005f);
    }

    // ---- rolling resistance during the bounce (reviewer F3) ----

    /// <summary>A frictionless ball (r 0.1, 1 kg, e = 0.6, C_rr 0.05) spinning at 20 rad/s about a horizontal axis drops 0.5 m onto
    /// the bench. With μ = 0 only the rolling-resistance row changes its spin, and the row is saturated (it would need I·ω = 0.08 N·m·s),
    /// so the spin falls by C_rr·r·Λ/I over the impact, with Λ the whole normal impulse including the bounce: Λ = m(Δv_y + g·T)
    /// across the impact tick. Without the rolling pass after the bounce the cone holds only the stop's impulse (≈ Λ/(1+e)).
    /// Within 3 %.</summary>
    [Fact]
    public void ABouncingSpinningBallLosesTheRollingResistanceOfTheWholeImpact()
    {
        var scene = new LawScene();
        var ball = scene.Sphere(At(0, BenchY + .1f + .5f), .1f, 1f, new LawMaterial(.6f, .1f, 0f, .05f), default, At(0, 0, 20), 0f,
            LawScene.Gravity);
        var world = scene.Admit();
        LawBody? before = null, after = null, last = null;
        world.Step(world.TicksPerSecond, (_, state) =>
        {
            var b = state[ball];
            if (after is null && last is { } l && l.Velocity.Y < 0 && b.Velocity.Y > 0) { before = l; after = b; }
            last = b;
        });
        Assert.True(before is not null && after is not null, "the ball bounces");
        var impulse = 1f * (after!.Value.Velocity.Y - before!.Value.Velocity.Y + G * (float)T);
        float r = .1f, inertia = .4f * r * r, rolling = .05f * r;
        var expected = rolling * impulse / inertia;
        Assert.InRange(before.Value.Angular.Z - after.Value.Angular.Z, .97f * expected, 1.03f * expected);
    }

    // ---- resting and stacks ----

    /// <summary>Three boxes stacked with small gaps (0.5, 1, 2 mm) and the middle box offset 0 or 10 mm, at e = 0, 0.3 and 0.6.
    /// After 1 s every point moves slower than the 0.1 m/s bounce threshold, so no restitution can act on a settled stack, and the
    /// stack falls asleep by the 10 s stall guard (ENGINE-ISLANDS-SLEEP S1; the defect it excludes is a soft-contact limit cycle that
    /// keeps restarting the sleep count, so a settled stack never sleeps). While a box stays asleep its committed position, rotation
    /// and velocity are the same every tick (the sleep rule's "does not change", a defined-interface invariant, so exact), and box k
    /// still stands on the stack at 10 s: its centre above 2k box half-heights over the bench, which a box fallen off it is not.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(.3f)]
    [InlineData(.6f)]
    public void StacksFallAsleepAndHoldStill(float e)
    {
        foreach (var gap in new[] { .0005f, .001f, .002f })
            foreach (var offset in new[] { 0f, .01f })
            {
                var scene = new LawScene();
                var hy = .1f;
                var ids = new List<GpuBodyId>();
                for (var k = 0; k < 3; k++)
                    ids.Add(scene.Box(At(k == 1 ? offset : 0, BenchY + hy + k * 2 * hy + gap * (k + 1)), At(.25f, .1f, .15f), 1f,
                        new LawMaterial(e, .1f, .5f, 0f)));
                var world = scene.Admit();
                var last = new Dictionary<GpuBodyId, (LawBody Body, bool Asleep)>();
                double pointSpeed = 0;
                var movedAsleep = new List<string>();
                var end = world.Step(10 * world.TicksPerSecond, (tick, state) =>
                {
                    foreach (var id in ids)
                    {
                        var (b, asleep) = (state[id], state.Asleep(id));
                        if (tick > world.TicksPerSecond) pointSpeed = Math.Max(pointSpeed, b.Speed + b.Spin * .3);
                        if (asleep && last.TryGetValue(id, out var p) && p.Asleep && p.Body != b) movedAsleep.Add($"tick {tick} body {id.Value}");
                        last[id] = (b, asleep);
                    }
                });
                Assert.True(pointSpeed < .1, $"gap {gap} offset {offset}: a point moves at {pointSpeed} m/s after 1 s");
                Assert.True(movedAsleep.Count == 0, $"gap {gap} offset {offset}: a sleeping box moved: {string.Join(", ", movedAsleep.Take(3))}");
                for (var k = 0; k < 3; k++)
                {
                    Assert.True(end.Asleep(ids[k]), $"gap {gap} offset {offset}: box {k} is awake at 10 s");
                    Assert.True(end[ids[k]].Position.Y > BenchY + 2 * k * hy, $"gap {gap} offset {offset}: box {k} fell off the stack");
                }
            }
    }

    // ---- mixed bodies on the bench ----

    /// <summary>The mixed scene's launch bounds (m/s and rad/s), each halfway from the scene's own maximum to its clamp: its 22.7 J
    /// above rest on 1 kg bodies, and on the box's least moment of inertia, 1 kg × (0.1² + 0.15²) m² ÷ 3 = 0.0108 kg·m².</summary>
    private static readonly double MixedLaunchSpeed = (Math.Sqrt(2 * 22.7 / 1) + 64) / 2,
        MixedLaunchSpin = (Math.Sqrt(2 * 22.7 / ((.1 * .1 + .15 * .15) / 3)) + 128) / 2;

    /// <summary>A bouncing Basketball, a tumbling box and a cylinder (e = 0.3) on the bench, one Run of 600 ticks at 60, 120 and 240 Hz:
    /// every tick commits each identified dynamic body at that tick within the scene's launch bounds and leaves the bench at its authored
    /// state; the ball falls and rebounds from the bench, the cylinder descends, the box visibly rotates, and every body stays supported
    /// above the bench.</summary>
    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz120)]
    [InlineData(SimulationCadence.Hz240)]
    public void BouncingTumblingAndFallingBodiesKeepTheirMotionAndSupport(SimulationCadence cadence)
    {
        var lively = new LawMaterial(.3f, .1f, .5f, .05f);
        var scene = new LawScene();
        var ball = scene.Ball(LawBall.Basketball, At(-1, BenchY + 1.2f));
        var boxRotation = Quaternion.CreateFromYawPitchRoll(.3f, .5f, .2f);
        var boxAngular = At(1, -2, .5f);
        var box = scene.Box(At(0, BenchY + .8f), At(.25f, .1f, .15f), 1f, lively, boxRotation, angular: boxAngular);
        var cylinder = scene.Cylinder(At(1, BenchY + .9f), .2f, .15f, 1f, lively, Quaternion.CreateFromYawPitchRoll(.1f, .7f, -.4f));
        var world = scene.Admit(cadence);
        var bench = Assert.Single(world.Scene.Bodies.ToArray(), body => body.Motion == RigidMotionKind.Static);
        var authoredBench = new LawBody(At(0, BenchY), Quaternion.Identity, Vector3.Zero, Vector3.Zero, bench.Cell, bench.Local);
        GpuBodyId[] dynamicIds = [ball, box, cylinder];

        void SameState(LawBody expected, LawBody actual, string context)
        {
            Assert.True(expected.Cell == actual.Cell, $"{context}: cell {actual.Cell}, expected {expected.Cell}");
            Assert.True(expected.Local == actual.Local, $"{context}: local {actual.Local}, expected {expected.Local}");
            Assert.True(expected.Position == actual.Position, $"{context}: position {actual.Position}, expected {expected.Position}");
            Assert.True(expected.Rotation == actual.Rotation, $"{context}: rotation {actual.Rotation}, expected {expected.Rotation}");
            Assert.True(expected.Velocity == actual.Velocity, $"{context}: velocity {actual.Velocity}, expected {expected.Velocity}");
            Assert.True(expected.Angular == actual.Angular, $"{context}: angular velocity {actual.Angular}, expected {expected.Angular}");
        }

        var samples = new List<(int Tick, Dictionary<GpuBodyId, LawBody> Bodies)>();
        // Read the committed public ABI before its buffer is reused; retain only typed value snapshots.
        world.Step(600, (tick, state) =>
        {
            var committed = PhysicsGpuAbi.ReadDynamicBodies(state.World);
            Assert.True(committed.Count == dynamicIds.Length, $"tick {tick}: dynamic count {committed.Count}, expected 3");
            var bodies = new Dictionary<GpuBodyId, LawBody>();
            foreach (var id in dynamicIds)
            {
                var context = $"tick {tick}, body {id.Value}";
                Assert.True(committed.TryGet(id, out var read), $"{context}: missing committed body");
                Assert.True(read.Body.Tick == (ulong)tick, $"{context}: committed tick {read.Body.Tick}");
                bodies.Add(read.Body.Id, state[read.Body.Id]);
            }
            bodies.Add(bench.Id, state[bench.Id]);
            SameState(authoredBench, bodies[bench.Id], $"tick {tick}, static body {bench.Id.Value}");
            samples.Add((tick, bodies));
        });
        Assert.True(samples.Count == 600, $"sample count {samples.Count}, expected 600");
        for (var index = 0; index < samples.Count; index++)
        {
            Assert.True(samples[index].Tick == index + 1, $"sample {index}: tick {samples[index].Tick}");
            foreach (var (id, body) in samples[index].Bodies)
            {
                var context = $"tick {samples[index].Tick}, body {id.Value}";
                Assert.True(body.Finite, $"{context}: non-finite state");
                // The launch bounds (failure excluded: a launch, a body thrown toward the engine's 64 m/s or 128 rad/s clamp). The scene
                // holds 22.7 J above its rest: 1 kg each, the ball's centre 0.86 m above its rest, the box's 0.7 m (its 0.1 m half
                // height), the cylinder's 0.75 m (its 0.15 m half width), and the box's 0.065 J of spin. Contacts only take energy out,
                // so no body moves faster than √(2 × 22.7 J ÷ 1 kg) = 6.7 m/s, nor spins faster than √(2 × 22.7 J ÷ 0.0108 kg·m²)
                // = 65 rad/s about the box's least axis, the scene's least moment of inertia. Each bound sits halfway from that maximum
                // to its clamp.
                Assert.True(body.Speed <= MixedLaunchSpeed, $"{context}: speed {body.Speed} m/s beyond the {MixedLaunchSpeed:F1} m/s launch bound");
                Assert.True(body.Spin <= MixedLaunchSpin, $"{context}: spin {body.Spin} rad/s beyond the {MixedLaunchSpin:F1} rad/s launch bound");
                Assert.True(MathF.Abs(body.Rotation.Length() - 1f) <= 1e-4f, $"{context}: non-unit quaternion {body.Rotation}");
            }
        }
        // Gravity must lower both elevated bodies; nonzero ball restitution must reverse descent at the bench.
        var falling = samples.FindIndex(sample => sample.Bodies[ball].Velocity.Y < 0f
            && sample.Bodies[ball].Position.Y < world.Initial(ball).Position.Y);
        Assert.InRange(falling, 0, 598);
        var rebound = samples.FindIndex(falling + 1, sample => sample.Bodies[ball].Velocity.Y > 0f);
        Assert.InRange(rebound, falling + 1, 598);
        Assert.True(samples[rebound + 1].Bodies[ball].Position.Y > samples[rebound].Bodies[ball].Position.Y,
            $"tick {samples[rebound].Tick}, body {ball.Value}: rebound must rise on the following tick");
        var interval = 1f / world.TicksPerSecond;
        var radius = LawBalls.Radius(LawBall.Basketball);
        var drop = 1.2f - radius;
        // Free-fall impact speed bounds this dissipative drop. One committed interval spans the contact
        // and upward travel; g*T² covers discrete gravity, with the declared 0.5 mm contact slop.
        var contactWindow = MathF.Sqrt(2f * G * drop) * interval + G * interval * interval + .0005f;
        var reboundHeight = samples[rebound].Bodies[ball].Position.Y;
        Assert.True(MathF.Abs(reboundHeight - (BenchY + radius)) <= contactWindow,
            $"tick {samples[rebound].Tick}, body {ball.Value}: rebound height {reboundHeight}, expected {BenchY + radius} ± {contactWindow}");
        Assert.Contains(samples, sample => sample.Bodies[cylinder].Position.Y < world.Initial(cylinder).Position.Y
            && sample.Bodies[cylinder].Velocity.Y < 0f);

        // A visibly rotating box must change its orientation.
        var initialAxis = Vector3.Normalize(Vector3.Transform(Vector3.UnitX, boxRotation));
        Assert.Contains(samples, sample => Vector3.Distance(initialAxis,
            Vector3.Transform(Vector3.UnitX, sample.Bodies[box].Rotation)) > .05f);
        Assert.All(dynamicIds, id => Assert.True(samples[^1].Bodies[id].Position.Y >= BenchY - .01f,
            $"body {id.Value} remains supported above the bench"));
    }

    // ---- supported impacts (engine-supported-impact-restitution) ----

    /// <summary>A ball dropped 0.6 m onto a dynamic box resting on the bench rebounds at its supported limit without yielding into the support
    /// or gaining thermodynamic energy. With e = 0.55 (effective e² ≈ 0.0918), the rebound apex ratio recovers to >= 0.08 (2 kg box) and >= 0.07 (0.5 kg box).
    /// With e = 1.0, the rebound apex ratio recovers to >= 0.90 for both 0.3 kg and 2 kg boxes (within 5% of the static limit 0.9764).</summary>
    [Theory]
    [InlineData(2f, .55f, .08f)]
    [InlineData(.5f, .55f, .07f)]
    [InlineData(2f, 1f, .90f)]
    [InlineData(.3f, 1f, .90f)]
    public void ABallDroppedOntoARestingDynamicBoxReboundsAtItsSupportedLimit(float boxMass, float e, float minRatio)
    {
        const float ballMass = .6f, radius = .12f, drop = .6f;
        var boxHalf = At(.3f, .1f, .3f);
        var material = new LawMaterial(e, .1f, .5f, 0f);
        var scene = new LawScene();
        var box = scene.Box(At(0, BenchY + boxHalf.Y), boxHalf, boxMass, material);
        var restY = BenchY + 2 * boxHalf.Y + radius;
        var ball = scene.Sphere(At(0, restY + drop), radius, ballMass, material, default, default, 0f, LawScene.Gravity);
        var world = scene.Admit();

        var landed = false;
        var highestAfterImpact = float.NegativeInfinity;
        double? previousEnergy = null;
        var worstEnergyRise = 0.0;

        world.Step(3 * world.TicksPerSecond, (_, state) =>
        {
            var bState = state[ball];
            var boxState = state[box];

            var currentEnergy = .5 * ballMass * Squared(bState.Velocity) + ballMass * G * (bState.Position.Y - BenchY)
                + BoxEnergy(boxState, boxMass, boxHalf);
            if (previousEnergy is { } prev) worstEnergyRise = Math.Max(worstEnergyRise, currentEnergy - prev);
            previousEnergy = currentEnergy;

            if (!landed && bState.Position.Y - restY < .05f && bState.Velocity.Y > -1f)
                landed = true;

            if (landed)
            {
                var reboundHeight = bState.Position.Y - restY;
                if (reboundHeight > highestAfterImpact)
                    highestAfterImpact = reboundHeight;
            }
        });

        Assert.True(landed, "the ball lands on the resting box");
        var ratio = highestAfterImpact / drop;
        Assert.True(ratio >= minRatio, $"rebound apex ratio was {ratio:F4}, expected >= {minRatio:F4}");
        Assert.True(worstEnergyRise <= 3 * Slop, $"a tick gained {worstEnergyRise * 1000:F3} mJ (bound {3 * Slop * 1000:F3} mJ)");
    }

    /// <summary>Inelastic control: an e = 0 ball dropped 0.6 m onto a resting dynamic box dissipates its approach and never rebounds
    /// (stays within 1 mm of the resting contact height).</summary>
    [Theory]
    [InlineData(2f)]
    [InlineData(.5f)]
    public void AnInelasticBallOnARestingBoxDoesNotRebound(float boxMass)
    {
        const float ballMass = .6f, radius = .12f, drop = .6f;
        var boxHalf = At(.3f, .1f, .3f);
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        var scene = new LawScene();
        var box = scene.Box(At(0, BenchY + boxHalf.Y), boxHalf, boxMass, material);
        var restY = BenchY + 2 * boxHalf.Y + radius;
        var ball = scene.Sphere(At(0, restY + drop), radius, ballMass, material, default, default, 0f, LawScene.Gravity);
        var world = scene.Admit();

        var landed = false;
        var highestAfterImpact = float.NegativeInfinity;

        world.Step(3 * world.TicksPerSecond, (_, state) =>
        {
            var bState = state[ball];
            if (!landed && bState.Position.Y - restY < .05f && bState.Velocity.Y > -1f)
                landed = true;

            if (landed)
            {
                var reboundHeight = bState.Position.Y - restY;
                if (reboundHeight > highestAfterImpact)
                    highestAfterImpact = reboundHeight;
            }
        });

        Assert.True(landed, "the ball lands on the resting box");
        Assert.True(highestAfterImpact <= .001f, $"e = 0 left the resting height by {highestAfterImpact * 1000:F3} mm (limit 1 mm)");
    }

    /// <summary>Unsupported control: in mid-air zero gravity with no support, a ball striking a dynamic box conserves linear momentum
    /// and separates at exactly e * |v_rel|.</summary>
    [Theory]
    [InlineData(.55f)]
    [InlineData(1f)]
    public void AFreeFallingMidAirCollisionConservesMomentumAndSeparatesAtRestitution(float e)
    {
        const float ballMass = .6f, boxMass = 2f, radius = .12f;
        var boxHalf = At(.3f, .1f, .3f);
        var material = new LawMaterial(MathF.Sqrt(e), .1f, 0f, 0f);
        var scene = new LawScene(bench: false);
        var box = scene.Box(At(0, 0, 0), boxHalf, boxMass, material, velocity: default, gravity: 0f);
        var ball = scene.Sphere(At(0, boxHalf.Y + radius + .01f, 0), radius, ballMass, material,
            velocity: At(0, -3f, 0), angular: default, drag: 0f, gravity: 0f);
        var world = scene.Admit();

        var initialP = ballMass * (-3f);
        var final = world.Step(world.TicksPerSecond / 4);
        var finalBall = final[ball];
        var finalBox = final[box];

        var finalP = ballMass * finalBall.Velocity.Y + boxMass * finalBox.Velocity.Y;
        Assert.InRange(finalP, initialP - 1e-4f, initialP + 1e-4f);

        var sep = finalBall.Velocity.Y - finalBox.Velocity.Y;
        var expectedSep = e * 3f;
        Assert.InRange(sep, expectedSep - 1e-3f, expectedSep + 1e-3f);
        Assert.InRange(MathF.Abs(finalBall.Velocity.X), 0f, 1e-4f);
        Assert.InRange(MathF.Abs(finalBall.Velocity.Z), 0f, 1e-4f);
        Assert.InRange(MathF.Abs(finalBox.Velocity.X), 0f, 1e-4f);
        Assert.InRange(MathF.Abs(finalBox.Velocity.Z), 0f, 1e-4f);
        Assert.InRange(finalBall.Angular.Length(), 0f, 1e-4f);
        Assert.InRange(finalBox.Angular.Length(), 0f, 1e-4f);
    }

    /// <summary>An off-center drop on a supported dynamic box couples normal impact to pitch/roll inertia,
    /// rebounding positively while inducing coupled angular spin without gaining thermodynamic energy.</summary>
    [Fact]
    public void AnOffCenterDropOnARestingBoxReboundsWithCoupledSpin()
    {
        const float upperMass = 1f, lowerMass = 2f, drop = .6f, offsetX = .15f;
        var lowerHalf = At(.3f, .1f, .3f);
        var upperHalf = At(.25f, .1f, .15f);
        var material = new LawMaterial(1f, .1f, .5f, 0f);
        var scene = new LawScene();
        var lower = scene.Box(At(0, BenchY + lowerHalf.Y), lowerHalf, lowerMass, material);
        var restY = BenchY + 2 * lowerHalf.Y + upperHalf.Y;
        var upper = scene.Box(At(offsetX, restY + drop), upperHalf, upperMass, material);
        var world = scene.Admit();

        var landed = false;
        var highestAfterImpact = float.NegativeInfinity;
        var maxUpperSpin = 0f;
        double? previousEnergy = null;
        var worstEnergyRise = 0.0;

        world.Step(3 * world.TicksPerSecond, (_, state) =>
        {
            var uState = state[upper];
            var lState = state[lower];

            var currentEnergy = BoxEnergy(lState, lowerMass, lowerHalf) + BoxEnergy(uState, upperMass, upperHalf);
            if (previousEnergy is { } prev) worstEnergyRise = Math.Max(worstEnergyRise, currentEnergy - prev);
            previousEnergy = currentEnergy;

            maxUpperSpin = MathF.Max(maxUpperSpin, uState.Angular.Length());

            if (!landed && uState.Position.Y - restY < .05f && uState.Velocity.Y > -1f)
                landed = true;

            if (landed)
            {
                var reboundHeight = uState.Position.Y - restY;
                if (reboundHeight > highestAfterImpact)
                    highestAfterImpact = reboundHeight;
            }
        });

        Assert.True(landed, "the upper box lands on the resting box");
        var ratio = highestAfterImpact / drop;
        Assert.True(ratio >= .20f, $"rebound apex ratio was {ratio:F4}, expected >= 0.20");
        Assert.True(maxUpperSpin > 1.0f, $"off-center impact induced upper spin {maxUpperSpin:F4} rad/s (expected > 1.0 rad/s)");
        Assert.True(worstEnergyRise <= 3 * Slop, $"a tick gained {worstEnergyRise * 1000:F3} mJ (bound {3 * Slop * 1000:F3} mJ)");
    }

    /// <summary>A ball dropped onto a dynamic two-box stack (box 1 on box 2 on bench) transmits impact through the transitive
    /// support island and rebounds off the stack without collapsing either box.</summary>
    [Fact]
    public void ABallDroppedOntoATwoBoxDynamicStackReboundsWithoutCollapsing()
    {
        const float ballMass = .6f, radius = .12f, drop = .6f;
        var boxHalf2 = At(.4f, .1f, .4f);
        var boxHalf1 = At(.3f, .1f, .3f);
        var material = new LawMaterial(1f, .1f, .5f, 0f);
        var scene = new LawScene();

        var box2 = scene.Box(At(0, BenchY + boxHalf2.Y), boxHalf2, 2f, material);
        var box1 = scene.Box(At(0, BenchY + 2 * boxHalf2.Y + boxHalf1.Y), boxHalf1, 1f, material);

        var restY = BenchY + 2 * boxHalf2.Y + 2 * boxHalf1.Y + radius;
        var ball = scene.Sphere(At(0, restY + drop), radius, ballMass, material, default, default, 0f, LawScene.Gravity);
        var world = scene.Admit();

        var landed = false;
        var highestAfterImpact = float.NegativeInfinity;
        double? previousEnergy = null;
        var worstEnergyRise = 0.0;
        var minBox2Y = float.PositiveInfinity;
        var minBox1Y = float.PositiveInfinity;

        world.Step(3 * world.TicksPerSecond, (_, state) =>
        {
            var bState = state[ball];
            var box1State = state[box1];
            var box2State = state[box2];

            minBox2Y = MathF.Min(minBox2Y, box2State.Position.Y);
            minBox1Y = MathF.Min(minBox1Y, box1State.Position.Y);

            var currentEnergy = .5 * ballMass * Squared(bState.Velocity) + ballMass * G * (bState.Position.Y - BenchY)
                + BoxEnergy(box1State, 1f, boxHalf1) + BoxEnergy(box2State, 2f, boxHalf2);
            if (previousEnergy is { } prev) worstEnergyRise = Math.Max(worstEnergyRise, currentEnergy - prev);
            previousEnergy = currentEnergy;

            if (!landed && bState.Position.Y - restY < .05f && bState.Velocity.Y > -1f)
                landed = true;

            if (landed)
            {
                var reboundHeight = bState.Position.Y - restY;
                if (reboundHeight > highestAfterImpact)
                    highestAfterImpact = reboundHeight;
            }
        });

        Assert.True(landed, "the ball lands on the two-box dynamic stack");
        var ratio = highestAfterImpact / drop;
        Assert.True(ratio >= .05f, $"rebound apex ratio was {ratio:F4}, expected >= 0.05");
        Assert.True(minBox2Y >= BenchY + boxHalf2.Y - .01f, $"bottom box settled to {minBox2Y:F4}, expected >= {BenchY + boxHalf2.Y - .01f:F4}");
        Assert.True(minBox1Y >= BenchY + 2 * boxHalf2.Y + boxHalf1.Y - .01f, $"top box settled to {minBox1Y:F4}, expected >= {BenchY + 2 * boxHalf2.Y + boxHalf1.Y - .01f:F4}");
        Assert.True(worstEnergyRise <= 3 * Slop, $"a tick gained {worstEnergyRise * 1000:F3} mJ (bound {3 * Slop * 1000:F3} mJ)");
    }
}
