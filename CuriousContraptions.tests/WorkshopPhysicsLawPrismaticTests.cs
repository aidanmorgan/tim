using System.Buffers.Binary;
using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>
/// Story 9.4b: the prismatic-joint facts of the deleted JS-kernel harness (tools/workshop-rigid-body.test.mjs, the "real WASM" rows),
/// ported to step the shipped C# engine natively or, where the harness isolated one kernel, to call that C# kernel directly. Joints are
/// declared as PrismaticConstraintDeclaration records; nothing here patches joint bytes.
/// </summary>
public sealed class WorkshopPhysicsLawPrismaticTests
{
    private const float Lower = -.25f, Stiffness = 400, Damping = .2f;
    private const float PlateMass = .25f;
    private static readonly Vector3 PlateHalf = new(.65f, .075f, .6f);
    private static Vector3 TileHalf => LawTile.HalfExtents;
    private static readonly LawMaterial PlateMaterial = new(0, .05f, .1f, 0);
    private static ConstraintFrame Frame(float x = 0, float y = 0, float z = 0, Quaternion? rotation = null) =>
        new(new(x, y, z), rotation ?? Quaternion.Identity);
    private static Quaternion Axis(Vector3 axis, double angle) => Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), (float)angle);

    /// <summary>The admitted principal moments (one f32 each).</summary>
    private static Vector3 Moments(LawWorld world, GpuBodyId id)
    {
        var o = world.Scene.Layout.GetBodyOffset(id) + PhysicsGpuAbi.BodyPrincipalInertiaOffset;
        float M(int axis) => BinaryPrimitives.ReadSingleLittleEndian(world.Admitted.AsSpan(o + axis * PhysicsGpuAbi.PrincipalInertiaBytes));
        return new(M(0), M(1), M(2));
    }

    private static float Impulse(LawWorld world, PrismaticConstraintId joint, byte[] state, PrismaticRowKind row) =>
        BinaryPrimitives.ReadSingleLittleEndian(state.AsSpan(world.Scene.Layout.GetPrismaticOffset(joint.Value) +
            PhysicsGpuAbi.PrismaticImpulseOffset + (int)row * 4));

    private static double Rotational(Vector3 moments, LawBody body)
    {
        var local = Vector3.Transform(body.Angular, Quaternion.Conjugate(body.Rotation));
        return .5 * (moments.X * local.X * local.X + moments.Y * local.Y * local.Y + moments.Z * local.Z * local.Z);
    }

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(-.1f, 0f)]
    [InlineData(-.24f, 0f)]
    [InlineData(-.2f, -8f)]
    public void PrismaticRowsKeepZeroGravityRestAndDissipateAnUnchargedRelease(float compression, float initialSpeed)
    {
        var scene = new LawScene();
        var frame = scene.StaticBox(new(0, 5, 0), TileHalf);
        var plate = scene.Box(new(0, 5 + compression, 0), PlateHalf, PlateMass, LawMaterial.Domino, velocity: new(0, initialSpeed, 0), gravity: 0);
        var joint = scene.Prismatic(frame, plate, Frame(), Frame(), Lower, 0, Stiffness, Damping, ConnectedCollision.Disabled);
        var world = scene.Admit();
        var initial = world.Initial(plate);
        static double Energy(LawBody b) => PlateMass / 2 * b.Speed * b.Speed + Stiffness / 2 * Math.Pow(b.Position.Y - 5, 2);
        var initialEnergy = Energy(initial); var lowerImpulse = 0f;
        world.Step(180, (tick, state) =>
        {
            var b = state[plate]; var energy = Energy(b); var travel = b.Position.Y - 5;
            lowerImpulse = MathF.Max(lowerImpulse, Impulse(world, joint, state.World, PrismaticRowKind.LowerStop));
            Assert.True(energy <= initialEnergy + .005, $"tick {tick}: passive energy {energy} <= {initialEnergy}");
            Assert.InRange(travel, -.251f, .001f);
            Assert.True(MathF.Abs(b.Position.X) < 1e-5f && MathF.Abs(b.Position.Z) < 1e-5f && b.Spin < 1e-5, $"tick {tick}: stays on its axis");
            if (compression == 0) Assert.Equal(0, energy); // an unloaded zero-gravity plate cannot start itself
        });
        if (initialSpeed < 0) Assert.True(lowerImpulse > 0, "incoming motion activates the lower unilateral stop");
    }

    [Fact]
    public void DeclaredDampingRemovesEnergyComparedWithTheSameStopFreeSpring()
    {
        double Remaining(float damping)
        {
            var scene = new LawScene();
            var frame = scene.StaticBox(new(0, 5, 0), TileHalf);
            var plate = scene.Box(new(0, 4.9f, 0), PlateHalf, PlateMass, PlateMaterial, gravity: 0);
            scene.Prismatic(frame, plate, Frame(), Frame(), -1, 1, Stiffness, damping, ConnectedCollision.Disabled);
            var world = scene.Admit();
            double Energy(LawBody b) => PlateMass / 2 * b.Speed * b.Speed + Stiffness / 2 * Math.Pow(b.Position.Y - 5, 2);
            var initial = Energy(world.Initial(plate));
            var final = world.Step(180, (tick, state) =>
            {
                var body = state[plate];
                Assert.InRange(body.Position.Y - 5, -.2f, .2f); // Stops at +/-1 m cannot dissipate this release.
                Assert.True(Energy(body) <= initial + .005, $"tick {tick}: a passive spring creates no useful energy");
            });
            return Energy(final[plate]);
        }
        var undamped = Remaining(0);
        var damped = Remaining(Damping);
        // c/m=.8 per second predicts roughly .30 energy ratio over 1.5 s.
        // Requiring only 25% additional loss rejects omitted damping without a phase or trajectory pin.
        Assert.True(damped < .75 * undamped, $"declared damping must remove energy: {damped} versus {undamped}");
    }

    private static Vector3 Rotate(Quaternion q, Vector3 v) => Vector3.Transform(v, q);

    [Fact]
    public void AMovingTiltedPairPreservesReactionMomentumAndBoundedTotalEnergy()
    {
        var rotation = new Quaternion(0, 0, MathF.Sin(.2f), MathF.Cos(.2f));
        var scene = new LawScene();
        var a = scene.Box(new(0, 5, 0), TileHalf, 1, LawMaterial.Domino, rotation, new(1, .3f, 0), new(.2f, .3f, .5f), 0);
        var b = scene.Box(new(0, 5, 0), TileHalf, PlateMass, LawMaterial.Domino, rotation, new(-.5f, -.4f, 0), new(-.2f, .1f, -.3f), 0);
        scene.Prismatic(a, b, Frame(.3f, 0, .2f), Frame(.3f, 0, .2f), Lower, 0, Stiffness, Damping, ConnectedCollision.Disabled);
        // Anisotropic principal moments (Physics Core §5.4): each joint reaction acts through its body's current-frame inverse inertia
        // R·diag(1/I)·Rᵀ. Correct: the pair's angular momentum about its centre of mass is conserved (no external force or torque
        // acts; gravity is 0). Both bodies start at one point, so |L₀| is their summed spin momentum, 0.850 kg·m²/s. Failures,
        // predicted on the locked pair (its combined moments 1.5 × (1, 1.5, 2) kg·m², start frame turned 0.4 rad about z, common spin
        // 0.337 rad/s): a stale frame, the start-frame inertia kept as the pair turns, leaves ω fixed in the world while the true
        // inertia turns with the pair, so L drifts by up to 0.066 kg·m²/s over the observed 1 s; an isotropic inertia (each body's
        // mean moment) gives ω = L₀ ÷ 2.25 kg·m² and a drift of up to 0.245 kg·m²/s. The bound is §5.4's by-eye bound for a spin,
        // 2 % of |L₀| = 0.017 kg·m²/s, inside half the smaller gap (0.033). (About the world origin the pair's r × p would add a
        // 4.4 kg·m²/s lever term that a relative bound must not count.)
        var momentsA = new Vector3(1f, 1.5f, 2f); var momentsB = new Vector3(.5f, .75f, 1f);
        scene.DeclareMassFrame(a, momentsA); scene.DeclareMassFrame(b, momentsB);
        var world = scene.Admit();
        // A body's spin angular momentum R·diag(I)·Rᵀ·ω from its declared moments.
        static Vector3 SpinMomentum(LawBody body, Vector3 moments) =>
            Rotate(body.Rotation, moments * Rotate(Quaternion.Conjugate(body.Rotation), body.Angular));
        (double Energy, Vector3 Momentum, Vector3 Angular, float Travel) Quantities(LawBody p, LawBody q)
        {
            var axis = Rotate(p.Rotation, Vector3.UnitY);
            var displacement = q.Position + Rotate(q.Rotation, new(.3f, 0, .2f)) - p.Position - Rotate(p.Rotation, new(.3f, 0, .2f));
            var travel = Vector3.Dot(axis, displacement);
            var momentum = p.Velocity + PlateMass * q.Velocity;
            Vector3 spinP = SpinMomentum(p, momentsA), spinQ = SpinMomentum(q, momentsB);
            // Angular momentum about the pair's centre of mass (body a's mass is 1 kg).
            var centre = (p.Position + PlateMass * q.Position) / (1 + PlateMass);
            var angular = spinP + spinQ + Vector3.Cross(p.Position - centre, p.Velocity) +
                Vector3.Cross(q.Position - centre, PlateMass * q.Velocity);
            return (.5 * p.Speed * p.Speed + PlateMass / 2 * q.Speed * q.Speed +
                .5 * ((double)Vector3.Dot(p.Angular, spinP) + Vector3.Dot(q.Angular, spinQ)) +
                Stiffness / 2 * travel * travel, momentum, angular, travel);
        }
        var initial = Quantities(world.Initial(a), world.Initial(b));
        var angularBound = .02f * initial.Angular.Length();
        var momentumError = 0f; var angularDrift = 0f;
        world.Step(120, (tick, state) =>
        {
            var current = Quantities(state[a], state[b]);
            Assert.True(current.Energy <= initial.Energy + .01, $"tick {tick}: energy {current.Energy} initial {initial.Energy}");
            Assert.InRange(current.Travel, -.251f, .001f);
            var dm = current.Momentum - initial.Momentum;
            momentumError = MathF.Max(momentumError, MathF.Max(MathF.Abs(dm.X), MathF.Max(MathF.Abs(dm.Y), MathF.Abs(dm.Z))));
            angularDrift = MathF.Max(angularDrift, (current.Angular - initial.Angular).Length());
        });
        Assert.True(momentumError < .001f, $"momentum {momentumError}");
        Assert.True(angularDrift < angularBound,
            $"angular momentum about the centre of mass drifted {angularDrift} kg·m²/s; bound {angularBound} kg·m²/s, 2 % of {initial.Angular.Length()}");
    }

    [Fact]
    public void AGravityFedBallAndPlateContactRespectsCompletePassiveEnergy()
    {
        var scene = new LawScene();
        var frame = scene.StaticBox(new(0, 4.5f, 0), new(.65f, .06f, .6f));
        var plate = scene.Box(new(0, 5, 0), PlateHalf, PlateMass, PlateMaterial);
        var ball = scene.Ball(LawBall.Basketball, new(0, 6.5f, 0));
        scene.Prismatic(frame, plate, Frame(y: .5f), Frame(), Lower, 0, Stiffness, Damping, ConnectedCollision.Disabled);
        var world = scene.Admit();
        var plateI = Moments(world, plate); var ballI = Moments(world, ball); var g = -LawScene.Gravity;
        double Energy(LawBody p, LawBody b)
        {
            Assert.True(p.Tilt < .001f && b.Tilt < .001f, "the centred drop keeps identity orientation");
            return PlateMass / 2 * p.Speed * p.Speed + .5 * LawBalls.Mass(LawBall.Basketball) * b.Speed * b.Speed + Rotational(plateI, p) +
                Rotational(ballI, b) + g * (PlateMass * p.Position.Y + LawBalls.Mass(LawBall.Basketball) * b.Position.Y) +
                Stiffness / 2 * Math.Pow(p.Position.Y - 5, 2);
        }
        var initial = Energy(world.Initial(plate), world.Initial(ball));
        var lowest = 5f; var upward = 0f;
        world.Step(360, (tick, state) =>
        {
            var p = state[plate]; var b = state[ball];
            Assert.True(Energy(p, b) <= initial + .01, $"tick {tick}: complete energy {Energy(p, b)} vs {initial}");
            Assert.InRange(p.Position.Y, 4.749f, 5.001f);
            lowest = MathF.Min(lowest, p.Position.Y); upward = MathF.Max(upward, b.Velocity.Y);
        });
        Assert.True(lowest < 4.85f && upward > 2, $"contact compresses the plate ({lowest}) and returns finite spring work ({upward})");
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(30, 50, 70)]
    [InlineData(90, 0, 0)]
    public void PreservedPassiveBallContactsAlongEachSourceOrientation(int x, int y, int z)
    {
        // Godot's default Euler order YXZ.
        static Quaternion About(Vector3 axis, int degrees) => Quaternion.CreateFromAxisAngle(axis, degrees * MathF.PI / 180);
        var rotation = About(Vector3.UnitY, y) * About(Vector3.UnitX, x) * About(Vector3.UnitZ, z);
        var n = Rotate(rotation, Vector3.UnitY); var origin = new Vector3(0, 4, 0);
        Vector3 At(float d) => origin + d * n;
        var scene = new LawScene();
        var frame = scene.StaticBox(At(-.36f), new(.65f, .06f, .6f), rotation);
        var plate = scene.Box(At(.14f), PlateHalf, PlateMass, PlateMaterial, rotation, gravity: 0);
        var ball = scene.Sphere(At(1), LawBalls.Radius(LawBall.Basketball), LawBalls.Mass(LawBall.Basketball), LawMaterial.Ball(LawBall.Basketball),
            -2 * n, default, 0, 0);
        scene.Prismatic(frame, plate, Frame(y: .5f), Frame(), Lower, 0, Stiffness, 0, ConnectedCollision.Disabled);
        scene.DeclareMassFrame(plate, new(PlateMass * (.15f * .15f + 1.2f * 1.2f) / 12, PlateMass * (1.3f * 1.3f + 1.2f * 1.2f) / 12,
            PlateMass * (1.3f * 1.3f + .15f * .15f) / 12));
        var world = scene.Admit();
        var baseBody = world.Initial(frame); var axis = Rotate(baseBody.Rotation, Vector3.UnitY);
        var inertia = (Plate: Moments(world, plate), Ball: Moments(world, ball));
        (double Energy, float Compression, float Returned) Measure(LawBody p, LawBody b)
        {
            var displacement = Vector3.Dot(p.Position - baseBody.Position, axis) - .5f;
            return (PlateMass / 2 * p.Speed * p.Speed + .5 * b.Speed * b.Speed + Rotational(inertia.Plate, p) + Rotational(inertia.Ball, b) +
                Stiffness / 2 * displacement * displacement, -displacement, Vector3.Dot(b.Velocity, axis));
        }
        var initial = Measure(world.Initial(plate), world.Initial(ball)).Energy;
        var compression = 0f; var returned = 0f;
        world.Step(120, (tick, state) =>
        {
            var m = Measure(state[plate], state[ball]);
            Assert.True(m.Energy >= 0 && m.Energy <= initial + .005, $"({x},{y},{z}) tick {tick}: energy {m.Energy} initial {initial}");
            compression = MathF.Max(compression, m.Compression); returned = MathF.Max(returned, m.Returned);
        });
        // This 2 J impact cannot reach the 12.5 J lower stop; the incoming-speed test owns stop engagement.
        Assert.True(compression >= .01f, $"the payload meaningfully compresses the plate ({compression})");
        Assert.True(returned > .2f, $"return speed {returned}");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FullAndPartialPrismaticBatchesAndSharedBodiesKeepTheirDeclaredTargets(bool springs)
    {
        // 20 N·s/m is critical damping for the 1 kg, 100 N/m lane and near-critical for the others.
        var scene = new LawScene(false);
        var independent = new List<(GpuBodyId Body, float Target, float Initial)>();
        for (var lane = 0; lane < 5; lane++)
        {
            var x = lane * 2f;
            var target = 5f + lane * .2f;
            var initial = target - .15f - lane * .05f;
            var support = scene.StaticBox(new(x, 5, 0), new(.03f));
            var body = scene.Box(new(x, initial, 0), new(.03f), 1f, PlateMaterial, gravity: 0f);
            scene.Prismatic(support, body, Frame(y: target - 5f), Frame(), -1f, 1f,
                springs ? 100f + lane * 20f : 0f, springs ? 20f : 0f, ConnectedCollision.Disabled);
            independent.Add((body, target, initial));
        }
        var a = scene.Box(new(20, 5, 0), new(.03f), 1f, PlateMaterial, gravity: 0f);
        var b = scene.Box(new(21, 5.2f, 0), new(.03f), 1f, PlateMaterial, gravity: 0f);
        var c = scene.Box(new(22, 5.7f, 0), new(.03f), 1f, PlateMaterial, gravity: 0f);
        scene.Prismatic(a, b, Frame(x: 1), Frame(), -1f, 1f, springs ? 100f : 0f, springs ? 20f : 0f, ConnectedCollision.Disabled);
        scene.Prismatic(b, c, Frame(x: 1), Frame(), -1f, 1f, springs ? 160f : 0f, springs ? 20f : 0f, ConnectedCollision.Disabled);
        var final = scene.Admit().Step(600);
        foreach (var item in independent)
        {
            // Five distinct destinations expose dropped, broadcast, or cross-wired full/partial lanes.
            Assert.InRange(final[item.Body].Position.Y, (springs ? item.Target : item.Initial) - .005f,
                (springs ? item.Target : item.Initial) + .005f);
            Assert.InRange(final[item.Body].Speed, 0f, .01f);
        }
        var shared = new[] { (a, 5f), (b, 5.2f), (c, 5.7f) };
        foreach (var (body, initial) in shared)
        {
            if (!springs) Assert.InRange(final[body].Position.Y, initial - .005f, initial + .005f);
            Assert.InRange(final[body].Speed, 0f, .01f);
        }
        // This unanchored assembly can rotate. Its centre of mass stays fixed while both authored anchors meet.
        Assert.InRange((final[a].Position.Y + final[b].Position.Y + final[c].Position.Y) / 3f, 5.295f, 5.305f);
        if (springs)
            foreach (var (left, right) in new[] { (a, b), (b, c) })
                Assert.InRange(Vector3.Distance(final[left].Position + Vector3.Transform(Vector3.UnitX, final[left].Rotation),
                    final[right].Position), 0f, .005f);
    }

    /// <summary>A sprung body that its joint's rigid rows also hold (coordinator ruling B, ENGINE-ROW-KERNEL C2f): a 1 kg box on a
    /// prismatic joint whose frame sits 1 m from its centre of mass, so the spring's row carries rotation terms that only the lock rows
    /// resist, k 100 N/m and c 4 N·s/m (ω_n = 10 rad/s, ζ = 0.2), released 0.1 m from its target with no gravity. Its oscillation
    /// decays at the declared rate ζω_n = 2 s⁻¹: the Declared row is solved with the lock rows in the exact solve, compliance on its own
    /// diagonal. The integrator may only add damping (backward Euler's ω_n²h/2 ≈ 0.10 s⁻¹ at h = 1/480 s) and the 120 Hz sampling misses
    /// a peak by under 0.1 % (under 0.01 s⁻¹ of rate over the measured span), so the measured rate lies in [1.99, 2.2] s⁻¹ (failure
    /// excluded: a sprung part on a jointed body ringing far longer, or settling far sooner, than its declared spring and damper give;
    /// the replaced sweep projection, about 60 times too weak here, decayed at 0.6 s⁻¹). Forward and reverse declaration: the reverse
    /// row declares the dynamic body before its static support, so the two bodies' slots swap while the joint's body order stays the
    /// same (failure: a row assembly that takes body A from the lower slot, or flips the Jacobian's sign when body B's slot precedes
    /// body A's → in that row the spring drives the offset away from its target instead of restoring it, a rate ≤ 0 s⁻¹ against the
    /// correct 2 s⁻¹, outside the same [1.99, 2.2] s⁻¹ band).</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASprungBodyHeldByItsLockRowsDecaysAtItsDeclaredRate(bool reverse)
    {
        var scene = new LawScene(false);
        GpuBodyId support, body;
        if (reverse)
        {
            body = scene.Box(new(1, 4.9f, 0), new(.03f), 1f, PlateMaterial, gravity: 0f);
            support = scene.StaticBox(new(0, 5, 0), new(.03f));
        }
        else
        {
            support = scene.StaticBox(new(0, 5, 0), new(.03f));
            body = scene.Box(new(1, 4.9f, 0), new(.03f), 1f, PlateMaterial, gravity: 0f);
        }
        scene.Prismatic(support, body, Frame(), Frame(x: -1), -1f, 1f, 100f, 4f, ConnectedCollision.Disabled);
        var world = scene.Admit();
        var offsets = new List<float>();
        world.Step(2 * world.TicksPerSecond, (_, state) => offsets.Add(state[body].Position.Y - 5f));
        var peaks = new List<(int Tick, float Amplitude)>();
        for (var i = 1; i + 1 < offsets.Count; i++)
            if (MathF.Abs(offsets[i]) >= MathF.Abs(offsets[i - 1]) && MathF.Abs(offsets[i]) > MathF.Abs(offsets[i + 1]))
                peaks.Add((i, MathF.Abs(offsets[i])));
        Assert.True(peaks.Count >= 4, $"{peaks.Count} peaks in 2 s");
        var (first, last) = (peaks[0], peaks[^1]);
        var rate = Math.Log(first.Amplitude / last.Amplitude) / ((last.Tick - first.Tick) / (double)world.TicksPerSecond);
        Assert.InRange(rate, 1.99, 2.2);
    }

    [Fact]
    public void TheConnectedCollisionPolicyFiltersOnlyItsDeclaredPair()
    {
        static (LawBody Plate, LawBody Other) Run(ConnectedCollision policy)
        {
            var scene = new LawScene();
            var frame = scene.StaticBox(new(0, 5, 0), new(.65f, .05f, .6f));
            var plate = scene.Box(new(0, 5, 0), PlateHalf, PlateMass, LawMaterial.Domino, gravity: 0);
            scene.StaticBox(new(3, 5, 0), new(.5f, .1f, .5f));
            var ball = scene.Sphere(new(3, 5.3f, 0), LawBalls.Radius(LawBall.Basketball), LawBalls.Mass(LawBall.Basketball),
                LawMaterial.Ball(LawBall.Basketball), new(0, -2, 0), default, 0, 0);
            scene.Prismatic(frame, plate, Frame(), Frame(), Lower, 0, Stiffness, 0, policy);
            var after = scene.Admit().Step(1);
            return (after[plate], after[ball]);
        }
        var disabled = Run(ConnectedCollision.Disabled); var enabled = Run(ConnectedCollision.Enabled);
        Assert.Equal(0, disabled.Plate.Speed);
        Assert.True(enabled.Plate.Speed > .001 || MathF.Abs(enabled.Plate.Position.Y - 5) > 1e-5f, "an enabled connected overlap has a physical response");
        Assert.Equal(disabled.Other, enabled.Other); // the unrelated collision is retained under both policies
        Assert.True(disabled.Other.Velocity.Y > 0, "the unrelated ball really collides");
    }

    // A body started half a turn (179.5° or 180.5°) from its prismatic frames about a compound axis is restored along the shortest
    // arc, for both quaternion signs of the same pose. Restoration runs in Push under the push cap (Physics Core §7, Push-Out Speed): each
    // angular row's target is capped at v_push ÷ r, r the Joint Rest Error radius, here the tile's half-diagonal |TileHalf| (the joint's
    // frame point is the body's centre). The three angular rows share the error by its components, so the rotation closes at no less
    // than v_push ÷ (√3·r) along its arc: the guard is that rate's time for the 3.133 rad start plus 0.5 s for the soft bias's final
    // convergence (about 15 s here). A recovery faster than the cap would launch the body (the failure Push-Out Speed excludes), and
    // one that never closes leaves the slider visibly twisted on its rail.
    [Theory]
    [InlineData(179.5)]
    [InlineData(180.5)]
    public void CompoundLocalFramesRestoreAcrossTheShortestArcBoundary(double degrees)
    {
        var la = Axis(new(1, 2, 0), .4); var lb = Axis(new(0, 1, 2), -.3); var qa = Axis(new(2, -1, 1), .5);
        var arc = (float)(Math.PI - Math.Abs(degrees - 180.0) * Math.PI / 180);
        const float pushCap = .15f; // v_push, §7 Push-Out Speed (m/s)
        var ticks = (int)MathF.Ceiling((arc * MathF.Sqrt(3f) * TileHalf.Length() / pushCap + .5f) * 120f);
        // Push velocities are discarded (§5.5) and Relax holds the angular rows rigid against the static frame, so the restoring body
        // commits no spin (failure: a recovery that keeps its push speed → it turns at no less than v_push ÷ (√3·r), r = |TileHalf|;
        // correct ≈ 0; the bound is half of that).
        var spinBound = pushCap / (2 * MathF.Sqrt(3f) * TileHalf.Length());
        foreach (var sign in new[] { 1f, -1f })
        {
            var qb = Axis(new(1, 2, -3), degrees * Math.PI / 180) * qa * la * Quaternion.Conjugate(lb);
            qb = new(qb.X * sign, qb.Y * sign, qb.Z * sign, qb.W * sign);
            var scene = new LawScene();
            var frame = scene.StaticBox(new(0, 5, 0), TileHalf, qa);
            var body = scene.Box(new(0, 5, 0), TileHalf, PlateMass, LawMaterial.Domino, qb, gravity: 0);
            scene.Prismatic(frame, body, Frame(rotation: la), Frame(rotation: lb), Lower, 0, Stiffness, 0, ConnectedCollision.Disabled);
            scene.DeclareMassFrame(body, new(.5f, .75f, 1));
            var world = scene.Admit();
            // The joint's frame-to-frame rotation angle measured the short way, in [0, π].
            float ShortArc(Quaternion rotation)
            {
                var relative = rotation * lb * Quaternion.Conjugate(world.Initial(frame).Rotation * la);
                return 2 * MathF.Atan2(new Vector3(relative.X, relative.Y, relative.Z).Length(), MathF.Abs(relative.W));
            }
            // Each sign of the same pose restores along the short arc, so its short-arc angle falls from the start. Failure: a run that
            // reads its quaternion sign as the long arc, 2π − arc (3.150 rad against 3.133 rad), turns the other way, and its short-arc
            // angle rises to π, 0.0087 rad above its start, before falling; correct: it never rises. The bound is the start plus half
            // that gap, 0.0044 rad, on every tick of both sign runs. (This replaces the former comparison of the two runs' end angles
            // and peak spins: a long-arc run also ends restored with no committed spin, so that comparison saw the defect only through
            // rounding.)
            var start = ShortArc(world.Initial(body).Rotation);
            var riseBound = start + (MathF.PI - start) / 2;
            var final = world.Step(ticks, (tick, state) =>
            {
                var b = state[body];
                Assert.True(b.Finite && b.Spin < spinBound, $"tick {tick}: spin {b.Spin} rad/s, bound {spinBound} rad/s");
                var angle = ShortArc(b.Rotation);
                Assert.True(angle <= riseBound,
                    $"{degrees}/{sign} tick {tick}: short-arc angle {angle} rad rose above {riseBound} rad from its {start} rad start");
            })[body];
            var restored = ShortArc(final.Rotation);
            Assert.True(restored < .01f, $"restoration {degrees}/{sign}: {restored}");
        }
    }

    [Theory]
    [InlineData(0, .2f, true, 0f, 400f)]
    [InlineData(0, 0f, true, 0f, 400f)]
    [InlineData(0, .2f, true, 2f, 400f)]
    [InlineData(0, .2f, false, 0f, 400f)]
    [InlineData(-30, .2f, true, 0f, 400f)]
    [InlineData(-30, 0f, true, 0f, 400f)]
    [InlineData(-30, .2f, true, 2f, 400f)]
    [InlineData(-30, .2f, false, 0f, 400f)]
    [InlineData(0, .2f, true, 0f, 1200f)]
    [InlineData(0, 0f, true, 0f, 1200f)]
    [InlineData(0, .2f, true, 2f, 1200f)]
    [InlineData(0, .2f, false, 0f, 1200f)]
    [InlineData(-30, .2f, true, 0f, 1200f)]
    [InlineData(-30, 0f, true, 0f, 1200f)]
    [InlineData(-30, .2f, true, 2f, 1200f)]
    [InlineData(-30, .2f, false, 0f, 1200f)]
    public void PreloadTransfersOnlyFiniteStoredWorkToContactingPayloadsInUprightAndTiltedFrames(int degrees, float compression, bool payload,
        float miss, float stiffness)
    {
        var rotation = new Quaternion(0, 0, MathF.Sin(degrees * MathF.PI / 360), MathF.Cos(degrees * MathF.PI / 360));
        var origin = new Vector3(0, 2.5f, 0); var axis = Rotate(rotation, Vector3.UnitY);
        Vector3 At(float d) => origin + d * axis;
        var scene = new LawScene();
        // The declared base collider sits 0.36 m below its authored origin.
        var frame = scene.StaticBox(origin, new(.65f, .06f, .6f), rotation, colliderOffset: new(0, -.36f, 0));
        var plate = scene.Box(At(.14f - compression), PlateHalf, PlateMass, PlateMaterial, rotation, gravity: 0);
        GpuBodyId? ball = payload ? scene.Sphere(At(.557f - compression) + new Vector3(miss, 0, 0), LawBalls.Radius(LawBall.Basketball),
            LawBalls.Mass(LawBall.Basketball), LawMaterial.Ball(LawBall.Basketball), default, default, 0, 0) : null;
        scene.Prismatic(frame, plate, Frame(y: .14f), Frame(), Lower, 0, stiffness, Damping, ConnectedCollision.Disabled);
        var world = scene.Admit();
        var inertia = (Plate: Moments(world, plate), Ball: ball is { } id ? Moments(world, id) : default);
        (double Energy, float Travel, double Speed, float Normal) Measure(LawState? state)
        {
            LawBody Read(GpuBodyId body) => state is null ? world.Initial(body) : state[body];
            var b = Read(frame); var p = Read(plate);
            // The shipped f32 geometric spring row, not a nominal authored-energy ledger.
            Span<PrismaticRow> rows = stackalloc PrismaticRow[PrismaticRows.Count];
            PrismaticRows.Prepare(new(b.Position, b.Rotation, b.Position), new(p.Position, p.Rotation, p.Position), Frame(y: .14f), Frame(),
                Lower, 0, rows);
            var q = rows[(int)PrismaticRowKind.Spring].Error;
            var energy = stiffness / 2 * q * q + PlateMass / 2 * p.Speed * p.Speed + Rotational(inertia.Plate, p);
            if (ball is not { } payloadId) return (energy, q, 0, 0);
            var load = Read(payloadId);
            return (energy + .5 * load.Speed * load.Speed + Rotational(inertia.Ball, load), q, load.Speed, Vector3.Dot(load.Velocity, axis));
        }
        var initial = Measure(null);
        // .005 J cannot lift the 1 kg payload even .51 mm; this is a whole-run
        // energy allowance, not a fresh allowance accumulated on each tick.
        const double energyAllowance = .005;
        var storedEnergy = stiffness * compression * compression / 2;
        Assert.InRange(initial.Energy, storedEnergy - energyAllowance, storedEnergy + energyAllowance);
        for (var replay = 0; replay < 2; replay++)
        {
            var speed = 0.0; var normal = 0f;
            world.Step(120, (tick, state) =>
            {
                var value = Measure(state);
                Assert.True(value.Energy <= initial.Energy + energyAllowance, $"tick {tick}: energy {value.Energy} initial {initial.Energy}");
                Assert.InRange(value.Travel, -.251f, .001f);
                speed = Math.Max(speed, value.Speed); normal = MathF.Max(normal, value.Normal);
            });
            if (payload && compression > 0 && miss == 0) Assert.True(normal > 1, $"the charged plate launches its payload ({normal})");
            else Assert.Equal(0, speed); // uncharged or missed payloads receive no work; an empty plate has no payload
            // Each fresh run must independently reproduce launch/no-work, energy and stop behavior.
        }
    }
}
