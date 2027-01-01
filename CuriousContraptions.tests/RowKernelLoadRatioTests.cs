using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ROW-KERNEL acceptance (epics :4610), the Run cases of the Solver Annex's accurate load ratio (Physics Core, Solver
/// Annex "Accurate load ratios": R_adm = 1024 for the penetration rows and Joint Rest Error) on the real production step (LawWorld),
/// each in forward and reverse declaration order: a jointed load at R_adm meets Joint Rest Error, and one above it (in one order) runs
/// with no refusal and meets the rows §7 guarantees above R_adm; a heavy-on-light cube drop at R_adm
/// meets Temporary and Resting Penetration; a drop above it runs with no refusal and meets the rows §7 guarantees above R_adm; and a
/// sphere in a wedge one of whose faces is a hinged plate never falls through, keeps Island Energy and seats within the Wedge Seat
/// bound. The bounds are §7's: Joint Rest Error 0.5 mm, Temporary Penetration min(5 mm, t/2), δ_rest = 1/512 m, Wedge Seat
/// δ_rest ÷ sin θ.</summary>
public sealed class RowKernelLoadRatioTests
{
    private const float JointRestError = .0005f, TemporaryPenetration = .005f, RestDepth = 1f / 512f, RestSpeed = .01f, RestSpin = .02f;

    /// <summary>The launch bound (m/s): no point of a body moves faster than halfway from the speed of a 1 m fall,
    /// √(2 × 9.81 m/s² × 1 m) = 4.43 m/s, to §7 Max Speeds' 64 m/s clamp: 34.2 m/s. Both scenes hold at most a 1 m fall (the heavy
    /// cube's drop, the load's 1 m rope), and neither an inelastic drop nor a hung pair that only sags into its rows makes anything
    /// faster than that fall. Failure excluded: a body launched by its rows, an exploding solve, which runs on to the 64 m/s clamp; the
    /// bound sits at half that gap, the least strict reading that still catches it, since above R_adm §7 guarantees only these rows.
    /// The clamp itself is not asserted: the engine clamps every committed speed to it, so a check at the clamp cannot fail. Island
    /// Energy does not cover this bound: it bounds the set's energy, not its share, and the 0.5 kg cube squeezed out from under the
    /// 1024 kg one could carry the heavy cube's 10 kJ fall energy with no gain.</summary>
    private static readonly float LaunchSpeed = (MathF.Sqrt(2f * 9.81f * 1f) + 64f) / 2f;

    /// <summary>The fastest point of a cube of half-size <paramref name="half"/>: its centre's speed plus its spin times its corner's
    /// reach, √3 × half.</summary>
    private static double PointSpeed(LawBody body, float half) => body.Speed + body.Spin * Math.Sqrt(3) * half;

    private static readonly float BenchY = LawScene.BenchY;

    private static Vector3[] Corners(LawBody body, float half)
    {
        var corners = new Vector3[8];
        for (var i = 0; i < 8; i++)
            corners[i] = body.Position + Vector3.Transform(new Vector3((i & 1) == 0 ? -half : half, (i & 2) == 0 ? -half : half,
                (i & 4) == 0 ? -half : half), body.Rotation);
        return corners;
    }

    private static float Lowest(LawBody body, float half) => Corners(body, half).Min(corner => corner.Y);
    private static float Highest(LawBody body, float half) => Corners(body, half).Max(corner => corner.Y);
    private static bool AtRest(LawBody body) => body.Speed < RestSpeed && body.Spin < RestSpin;

    // :4610, the jointed load. A 0.05 kg prismatic knob (a 5 cm cube) on its lower stop under a static frame, its travel vertical, holds
    // a load of R × 0.05 kg (a 20 cm cube) hung 1 m below it on a rope, so the stop row, holding knob and load, carries load ratio R + 1.
    // At every ratio, at every tick, the rows §7 guarantees above R_adm hold: every committed state finite, no point of either body
    // faster than the launch bound (LaunchSpeed), and Island Energy over the knob and the load, which exchange rows only with the static frame (its
    // reference the admitted state, no sink allowance) (failure: a heavy jointed load exploding, or a stop row that cannot hold it
    // creating energy as it recovers; a stop launching the load at the push cap's 0.15 m/s would add 0.5 × m × 0.15² J, 0.58 J at
    // 51.15 kg, against the sustained allowance of 10⁻⁵ J per kilogram of the pair, 0.51 mJ). At R = 1023, a 51.15 kg load, the stop
    // row's ratio is (51.15 + 0.05) ÷ 0.05 = 1024, R_adm; once both are at rest (the last second of 3 s, guarded under the §5.3 sleep
    // thresholds) the stop, the locks and the rope are within Joint Rest Error, 0.5 mm: the knob's coordinate no more than 0.5 mm past
    // its stop, its centre within 0.5 mm of the travel axis, its tilt as arc length at the knob's farthest collider point (its corner,
    // √3 × 0.025 m) within 0.5 mm, and the rope no more than 0.5 mm longer than its 1 m (failure: a heavy part sagging on, or collapsing,
    // a light joint). Above R_adm (R = 2047, a 102.35 kg load, the stop row's ratio 2048) the Run is admitted with no refusal and keeps
    // only the guaranteed rows: Joint Rest Error is not guaranteed there (§7 Accurate Load Ratio). The knob and the load are two dynamic
    // bodies in one island, so every ratio runs in both declaration orders (Order & Replay). Prediction for that row, before its
    // first Run: admitted, every state finite, the largest speed far under 1 m/s and spin under 1 rad/s (the pair only sags into its
    // rows), and no sustained energy above the admitted state (the load only sinks); a refusal fails at Admit, an exploding solve
    // exceeds the launch bound or reaches a non-finite state, and an energy-creating recovery exceeds the allowance (1.02 mJ at 102.4 kg) by orders, a
    // 0.15 m/s launch of the 102.35 kg load being 1.15 J.
    [Theory]
    [InlineData(1023f, false)]
    [InlineData(1023f, true)]
    [InlineData(2047f, false)]
    [InlineData(2047f, true)]
    public void AKnobOnItsStopHoldsARopeHungLoadAtTheAccurateRatioWithinJointRestError(float ratio, bool loadFirst)
    {
        const float knobMass = .05f, knobHalf = .025f, loadHalf = .1f, rope = 1f;
        var loadMass = ratio * knobMass;
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        var scene = new LawScene(bench: false);
        var origin = new Vector3(0f, 3f, 0f);
        var frame = scene.StaticBox(origin + new Vector3(0f, .2f, 0f), new(.05f));
        GpuBodyId Knob() => scene.Box(origin, new(knobHalf), knobMass, material);
        GpuBodyId Load() => scene.Box(origin - new Vector3(0f, rope, 0f), new(loadHalf), loadMass, material);
        GpuBodyId knob, load;
        if (loadFirst) { load = Load(); knob = Knob(); }
        else { knob = Knob(); load = Load(); }
        scene.Prismatic(frame, knob, new(new(0f, -.2f, 0f), Quaternion.Identity), ConstraintFrame.Identity, 0f, .5f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.Tensile(knob, load, rope);
        var world = scene.Admit();
        var reach = MathF.Sqrt(3f) * knobHalf;
        var tps = world.TicksPerSecond;
        double Energy(LawBody b, float mass, float half) => .5 * mass * b.Speed * b.Speed +
            .5 * mass * (4.0 * half * half / 6) * b.Spin * b.Spin + mass * 9.81 * b.Position.Y;
        var next = 0;
        var samples = IslandEnergyEnvelope.Run(world, 3 * tps, body =>
        {
            var tick = next++;
            var (k, l) = (body(knob), body(load));
            Assert.True(k.Finite && l.Finite, $"tick {tick}: a committed state is not finite");
            Assert.True(PointSpeed(k, knobHalf) <= LaunchSpeed && PointSpeed(l, loadHalf) <= LaunchSpeed,
                $"tick {tick}: knob {k.Speed} m/s, {k.Spin} rad/s; load {l.Speed} m/s, {l.Spin} rad/s, beyond the {LaunchSpeed:F2} m/s " +
                "launch bound");
            var sample = (Energy(k, knobMass, knobHalf) + Energy(l, loadMass, loadHalf), 0.0, IslandEnergyEnvelope.Still(k, l));
            if (tick <= 2 * tps || ratio > 1023f) return sample;
            Assert.True(AtRest(k) && AtRest(l), $"guard: tick {tick}, knob {k.Speed} m/s and load {l.Speed} m/s are not at rest");
            var past = -(k.Position.Y - origin.Y);
            var off = MathF.Sqrt((k.Position.X - origin.X) * (k.Position.X - origin.X) + (k.Position.Z - origin.Z) * (k.Position.Z - origin.Z));
            var tilt = 2f * MathF.Acos(Math.Clamp(MathF.Abs(k.Rotation.W), 0f, 1f)) * reach;
            var stretch = Vector3.Distance(k.Position, l.Position) - rope;
            Assert.True(past <= JointRestError, $"tick {tick}: the knob is {past * 1000:F3} mm past its stop");
            Assert.True(off <= JointRestError, $"tick {tick}: the knob is {off * 1000:F3} mm off its travel axis");
            Assert.True(tilt <= JointRestError, $"tick {tick}: the knob's tilt is {tilt * 1000:F3} mm at its corner");
            Assert.True(stretch <= JointRestError, $"tick {tick}: the rope is {stretch * 1000:F3} mm longer than its length");
            return sample;
        });
        // No dropped pair: the knob's prismatic rows hold it in a solve from admission, so no body rests outside the event and the
        // reference is the admitted state (restingBodies 0).
        IslandEnergyEnvelope.Assert(IslandEnergyEnvelope.Read(samples, 0, knobMass, 1.0 / tps), knobMass + loadMass,
            $"knob holding {ratio} × its mass (load first {loadFirst})");
    }

    /// <summary>A heavy 20 cm cube dropped 1 m (its bottom 1 m above the light cube's top) onto a light 20 cm cube resting on the static
    /// floor of the law scene, both inelastic; each tick reports the floor contact's and the cubes' contact's depths from the committed corners.</summary>
    private static (LawWorld World, GpuBodyId Light, GpuBodyId Heavy) Drop(float heavy, float light, bool heavyFirst)
    {
        const float half = .1f;
        var material = new LawMaterial(0f, .1f, .5f, 0f);
        var scene = new LawScene();
        GpuBodyId Light() => scene.Box(new(0f, BenchY + half, 0f), new(half), light, material);
        GpuBodyId Heavy() => scene.Box(new(0f, BenchY + 3f * half + 1f, 0f), new(half), heavy, material);
        GpuBodyId lower, upper;
        if (heavyFirst) { upper = Heavy(); lower = Light(); }
        else { lower = Light(); upper = Heavy(); }
        return (scene.Admit(), lower, upper);
    }

    private static (float Floor, float Between) Depths(LawState state, GpuBodyId light, GpuBodyId heavy) =>
        (MathF.Max(0f, BenchY - Lowest(state[light], .1f)), MathF.Max(0f, Highest(state[light], .1f) - Lowest(state[heavy], .1f)));

    // :4610, the cube drop at R_adm. A 1023 kg cube dropped 1 m onto a 1 kg cube on the static floor (load ratio 1024 at the floor,
    // R_adm): every contact is under the Temporary Penetration bound at every tick, min(5 mm, t/2) with t the 0.2 m cube (so 5 mm), and,
    // once both cubes are at rest (the last 0.5 s of 4 s, guarded under the §5.3 sleep thresholds), under δ_rest = 1/512 m (failure: a
    // heavy part sinking into, or through, a lighter support).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHeavyCubeDroppedOnALightCubeAtTheAccurateRatioStaysWithinThePenetrationBounds(bool heavyFirst)
    {
        var (world, light, heavy) = Drop(1023f, 1f, heavyFirst);
        var ticks = 4 * world.TicksPerSecond;
        world.Step(ticks, (tick, state) =>
        {
            var (floor, between) = Depths(state, light, heavy);
            Assert.True(floor < TemporaryPenetration && between < TemporaryPenetration,
                $"tick {tick}: the floor contact is {floor * 1000:F3} mm and the cubes' {between * 1000:F3} mm deep");
            if (tick <= ticks - world.TicksPerSecond / 2) return;
            Assert.True(AtRest(state[light]) && AtRest(state[heavy]), $"guard: tick {tick}, the cubes are not at rest");
            Assert.True(MathF.Abs(state[heavy].Position.Y - (BenchY + .3f)) < .01f, $"guard: the heavy cube rests at {state[heavy].Position}, not on the light one");
            Assert.True(floor < RestDepth && between < RestDepth,
                $"tick {tick}: at rest the floor contact is {floor * 1000:F3} mm and the cubes' {between * 1000:F3} mm deep");
        });
    }

    // :4610, above R_adm. The same drop of a 1024 kg cube onto a 0.5 kg cube (load ratio 2048 at their contact) is admitted with no
    // refusal and meets the rows §7 guarantees above R_adm: every committed state finite, no point of either cube faster than the launch
    // bound (LaunchSpeed, halfway from the heavy cube's 4.43 m/s impact to the 64 m/s clamp; failure: the light cube squeezed out, or the stack exploding), and Island Energy (IslandEnergyEnvelope, its sink term the cubes' depths under 5 mm) (failure: a heavy stack refused, or
    // exploding, instead of degrading).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHeavierCubeAboveTheAccurateRatioRunsWithNoRefusalAndKeepsTheGuaranteedRows(bool heavyFirst)
    {
        var (world, light, heavy) = Drop(1024f, .5f, heavyFirst);
        var samples = IslandEnergyEnvelope.Run(world, 4 * world.TicksPerSecond, body =>
        {
            var (l, h) = (body(light), body(heavy));
            Assert.True(l.Finite && h.Finite, "a committed state is not finite");
            Assert.True(PointSpeed(l, .1f) <= LaunchSpeed && PointSpeed(h, .1f) <= LaunchSpeed,
                $"light cube {l.Speed} m/s, {l.Spin} rad/s; heavy cube {h.Speed} m/s, {h.Spin} rad/s, beyond the {LaunchSpeed:F2} m/s launch bound");
            var floor = MathF.Max(0f, BenchY - Lowest(l, .1f));
            var between = MathF.Max(0f, Highest(l, .1f) - Lowest(h, .1f));
            static double Energy(LawBody b, float mass) => .5 * mass * b.Speed * b.Speed + .5 * mass * (.2 * .2 / 6) * b.Spin * b.Spin +
                mass * 9.81 * b.Position.Y;
            var sink = 9.81 * (.5 * (floor < TemporaryPenetration ? floor : 0f) + 1024 * (between < TemporaryPenetration ? between : 0f));
            return (Energy(l, .5f) + Energy(h, 1024f), sink, IslandEnergyEnvelope.Still(l, h));
        });
        IslandEnergyEnvelope.Assert(IslandEnergyEnvelope.Read(samples, 1, .5, 1.0 / world.TicksPerSecond), 1024.5, "1024 kg on 0.5 kg");
    }

    // :4610, the wedge. A 1 kg sphere of radius 0.1 m in a wedge of half-angle θ (5° and 1°) between a static wall and a 1 kg plate
    // (7 m long from the apex, 0.5 m wide, 0.02 m thick; the wall as long) hinged to static geometry by a non-catalogue Revolute along
    // its edge at the apex and resting on the Revolute's stop at the wedge angle. The wedge axis is vertical with the apex at the bottom;
    // the plate leans out from the axis by θ, so its own weight, 1 kg × 9.81 m/s² × 3.5 m × sin θ (3.0 N·m at 5°, 0.60 N·m at 1°),
    // holds it on its stop, which acts against opening. The pair materials are the research rig's, μ 0, C_rr 0 and bounce threshold
    // 0.1 m/s, with e as the case states (the faces' restitution 1, so the pair's product is the sphere's e). The sphere's geometric seat,
    // where it touches both faces at r ÷ tan θ from the apex along each (1.14 m at 5°, 5.73 m at 1°), lies on the plate; it enters along
    // the wedge axis from 0.1 m above that seat (its centre r ÷ sin θ + 0.1 m above the apex) at 0 or 3 m/s. It never falls through (its
    // centre never passes the apex line), keeps Island Energy (sphere and plate; the plate's hinge rows hold it in a solve from admission),
    // and, once at rest (0.5 s under the §5.3 sleep thresholds), sits less than the Wedge Seat bound δ_rest ÷ sin θ deeper than its
    // geometric seat along the wedge axis (22.4 mm at 5°, 111.9 mm at 1°) (failure: a ball falling through, or sinking visibly into, a
    // groove whose one side is a hinged part). Coming to rest is incidental, not a timer, so the case asserts the outcome, that the
    // sphere comes to rest within a generous 60 s stall guard with no energy gain (Island Energy, asserted over the whole run), never a
    // time. The guard is long because at e = 1 a bounce loses nothing to restitution, and with μ = 0 and C_rr = 0 nothing to friction:
    // in the shallow 5° and 1° wedges it decays only through the solver's own dissipation, the plate's inelastic stop row when a strike
    // lifts the plate off it and the 0.1 m/s bounce threshold below which a contact stops bouncing, so entering at 3 m/s (5.5 J above
    // its seat) it rests late.
    [Theory]
    [InlineData(5f, 0f, 0f, false)]
    [InlineData(5f, 0f, 3f, false)]
    [InlineData(5f, 1f, 0f, false)]
    [InlineData(5f, 1f, 3f, false)]
    [InlineData(1f, 0f, 0f, false)]
    [InlineData(1f, 0f, 3f, false)]
    [InlineData(1f, 1f, 0f, false)]
    [InlineData(1f, 1f, 3f, false)]
    [InlineData(5f, 0f, 0f, true)]
    [InlineData(5f, 0f, 3f, true)]
    [InlineData(5f, 1f, 0f, true)]
    [InlineData(5f, 1f, 3f, true)]
    [InlineData(1f, 0f, 0f, true)]
    [InlineData(1f, 0f, 3f, true)]
    [InlineData(1f, 1f, 0f, true)]
    [InlineData(1f, 1f, 3f, true)]
    public void ASphereInAWedgeWithAHingedPlateNeverFallsThroughAndSeatsWithinTheWedgeSeatBound(float degrees, float restitution,
        float speed, bool reversed)
    {
        const float radius = .1f, half = 3.5f, thickness = .01f, width = .25f, plateMass = 1f, sphereMass = 1f;
        var theta = degrees * MathF.PI / 180f;
        var (s, c) = MathF.SinCos(theta);
        var apex = new Vector3(0f, 1f, 0f);
        var scene = new LawScene(bench: false);
        var face = new LawMaterial(1f, .1f, 0f, 0f);
        var plateRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -theta);
        var plateMoments = plateMass / 12f * new Vector3(4f * half * half + 4f * width * width, 4f * thickness * thickness + 4f * width * width,
            4f * thickness * thickness + 4f * half * half);
        var seat = apex.Y + radius / s;
        GpuBodyId Sphere() => scene.Sphere(new(0f, seat + .1f, 0f), radius, sphereMass, new LawMaterial(restitution, .1f, 0f, 0f),
            new(0f, -speed, 0f), Vector3.Zero, 0f, LawScene.Gravity);
        void Wall() => scene.StaticBox(apex + half * new Vector3(-s, c, 0f) + thickness * new Vector3(-c, -s, 0f),
            new(thickness, half, width), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, theta), face);
        GpuBodyId Plate() => scene.Box(apex + half * new Vector3(s, c, 0f) + thickness * new Vector3(c, -s, 0f),
            new(thickness, half, width), plateMass, face, plateRotation);
        GpuBodyId Anchor() => scene.StaticBox(apex + new Vector3(0f, 0f, 1f), new(.01f));
        // The hinge's angle grows as the plate closes toward the axis, so its lower limit, 0, is the stop at the wedge angle.
        void Hinge(GpuBodyId anchor, GpuBodyId plate) => scene.Revolute(anchor, plate, new(new(0f, 0f, -1f), Quaternion.Identity),
            new(new(-thickness, -half, 0f), Quaternion.Conjugate(plateRotation)), 0f, 2f * theta, 0f);
        GpuBodyId sphere, plate;
        if (reversed)
        {
            sphere = Sphere();
            var anchor = Anchor();
            plate = Plate();
            Hinge(anchor, plate);
            Wall();
        }
        else
        {
            Wall();
            plate = Plate();
            Hinge(Anchor(), plate);
            sphere = Sphere();
        }
        var world = scene.Admit();
        var guard = 60 * world.TicksPerSecond;
        var tick = -1;
        var still = 0;
        var settled = -1;
        var deepest = 0f;
        var samples = IslandEnergyEnvelope.Run(world, guard, body =>
        {
            tick++;
            var (ball, leaf) = (body(sphere), body(plate));
            Assert.True(ball.Position.Y > apex.Y, $"the sphere's centre passed the apex line, at {ball.Position}");
            var spin = Vector3.Transform(leaf.Angular, Quaternion.Conjugate(leaf.Rotation));
            var energy = .5 * sphereMass * ball.Speed * ball.Speed + .5 * .4 * sphereMass * radius * radius * ball.Spin * ball.Spin +
                sphereMass * 9.81 * ball.Position.Y + .5 * plateMass * leaf.Speed * leaf.Speed + .5 * (plateMoments.X * spin.X * spin.X +
                plateMoments.Y * spin.Y * spin.Y + plateMoments.Z * spin.Z * spin.Z) + plateMass * 9.81 * leaf.Position.Y;
            var resting = AtRest(ball) && AtRest(leaf);
            still = resting ? still + 1 : 0;
            if (settled < 0 && still >= world.TicksPerSecond / 2) settled = tick - still + 1;
            if (settled >= 0) deepest = MathF.Max(deepest, seat - ball.Position.Y);
            return (energy, 0.0, IslandEnergyEnvelope.Still(ball, leaf));
        });
        IslandEnergyEnvelope.Assert(IslandEnergyEnvelope.Read(samples, 1, sphereMass, 1.0 / world.TicksPerSecond), sphereMass + plateMass,
            $"θ {degrees}°, e {restitution}, {speed} m/s");
        Assert.True(settled >= 0, $"the sphere did not come to rest within {guard} ticks");
        var bound = RestDepth / s;
        Assert.True(deepest < bound, $"at rest the sphere sits {deepest * 1000:F2} mm below its seat (Wedge Seat bound {bound * 1000:F1} mm)");    }
}
