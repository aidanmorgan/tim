using System.Buffers.Binary;
using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>
/// Story 10.1 (ENGINE-CYLINDER): the solid cylinder collider and its compiled inertia, proven on the shipped C# engine
/// (WorkshopPhysicsEngine) through real admission (PhysicsSceneDeclaration → PhysicsGpuAbi.Admission) and tick progression.
/// Every expectation is derived analytically from the declared f32 geometry, never from observed output.
/// </summary>
public sealed class WorkshopPhysicsLawCylinderTests
{
    private static readonly float BenchY = LawScene.BenchY;
    /// <summary>The gravity a law body is admitted with (its f32 lane).</summary>
    private static readonly float G = -LawScene.Gravity;
    private static Vector3 At(float x, float y, float z = 0f) => new(x, y, z);
    private static Quaternion AboutX(double degrees) => Quaternion.CreateFromAxisAngle(Vector3.UnitX, (float)(degrees * Math.PI / 180));
    private static Quaternion AboutZ(double degrees) => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (float)(degrees * Math.PI / 180));
    /// <summary>A cylinder lying with its axis along world Z.</summary>
    private static readonly Quaternion AlongZ = AboutX(90);
    private static readonly LawMaterial Dead = new(0f, .1f, .5f, 0f);

    // ---- inertia ----

    [Theory]
    [InlineData(.4, .17, 1.5)]   // the Pulley wheel's declared size (CAT-053)
    [InlineData(.22, 1.02, 3)]   // the Lever fulcrum post (CAT-034)
    [InlineData(.0625, 8, .5)]   // a rod, w >> r
    public void CompiledMomentsAreTheSolidCylinderMomentsOfTheDeclaredGeometry(double radius, double width, double mass)
    {
        var body = new RigidBodyDeclaration(new(1), new(1), RigidMotionKind.Dynamic, default, default, CanonicalRotation.Identity, default, default,
            new((float)mass), default, default, new(default, CanonicalRotation.Identity, new(1f), new(1f), new(1f)));
        var collider = new ColliderDeclaration(new(2), new(1), new(3), ColliderShapeKind.Cylinder, RigidLocalPose.Identity,
            new((float)radius), new(0f, (float)(width / 2), 0f));
        var properties = MassFixtures.AdmitPrimitive(body, collider);
        double m = (double)(float)mass, r = (double)(float)radius, h = (double)(float)(width / 2);
        // Six f32 roundings at most (r², h², the division by 3, the sum, the two products): 6 x 2^-24 relative to the exact
        // moment of the declared f32 inputs.
        const double bound = 6.0 / (1 << 24);
        Near(properties.Y, m * r * r / 2, bound);
        Near(properties.X, m * (r * r / 4 + h * h / 3), bound);
        Near(properties.Z, m * (r * r / 4 + h * h / 3), bound);
        Assert.Equal(properties.X, properties.Z);
        Assert.Equal(collider.Pose.Rotation, properties.PrincipalFrame);

        static void Near(PrincipalInertia value, double expected, double bound)
        {
            value.Validate();
            var actual = (double)value.Moment;
            Assert.True(Math.Abs(actual - expected) / expected <= bound, $"moment {actual} vs analytic {expected}");
        }
    }

    // ---- declaration and admission ----

    // A zero or negative radius or width lies below its floor and is refused with its typed reason, for the dynamic cylinder (the last
    // column) and the static one; a non-finite value or a bad mass is refused untyped. A dynamic cylinder of zero radius has zero
    // principal moments, which its body's mass frame refuses (untyped) before its collider is read.
    public static TheoryData<string, float, float, float, CuriousContraptions.Abstractions.AdmissionRefusal?,
        CuriousContraptions.Abstractions.AdmissionRefusal?> InvalidCylinders() => new()
    {
        { "zero radius", 0f, .1f, 1f, CuriousContraptions.Abstractions.AdmissionRefusal.ColliderRadiusBelowKindFloor, null },
        { "negative radius", -.2f, .1f, 1f, CuriousContraptions.Abstractions.AdmissionRefusal.ColliderRadiusBelowKindFloor,
            CuriousContraptions.Abstractions.AdmissionRefusal.ColliderRadiusBelowKindFloor },
        { "NaN radius", float.NaN, .1f, 1f, null, null },
        { "infinite radius", float.PositiveInfinity, .1f, 1f, null, null },
        { "negative infinite radius", float.NegativeInfinity, .1f, 1f, null, null },
        { "zero width", .2f, 0f, 1f, CuriousContraptions.Abstractions.AdmissionRefusal.ColliderHalfExtentBelowFloor,
            CuriousContraptions.Abstractions.AdmissionRefusal.ColliderHalfExtentBelowFloor },
        { "negative width", .2f, -.1f, 1f, CuriousContraptions.Abstractions.AdmissionRefusal.ColliderHalfExtentBelowFloor,
            CuriousContraptions.Abstractions.AdmissionRefusal.ColliderHalfExtentBelowFloor },
        { "NaN width", .2f, float.NaN, 1f, null, null }, { "infinite width", .2f, float.PositiveInfinity, 1f, null, null },
        { "zero mass", .2f, .1f, 0f, null, null }, { "negative mass", .2f, .1f, -1f, null, null },
        { "NaN mass", .2f, .1f, float.NaN, null, null }, { "infinite mass", .2f, .1f, float.PositiveInfinity, null, null },
    };

    [Theory]
    [MemberData(nameof(InvalidCylinders))]
    public void ANonPositiveOrNonFiniteRadiusWidthOrMassIsRejectedAtAdmission(string _, float radius, float halfWidth, float mass,
        CuriousContraptions.Abstractions.AdmissionRefusal? reason, CuriousContraptions.Abstractions.AdmissionRefusal? dynamicReason)
    {
        var invalid = new LawScene();
        invalid.Cylinder(At(0, BenchY + 1), radius, halfWidth, mass, Dead);
        Refused(dynamicReason, () => invalid.Admit());
        if (mass == 1f)
        {
            // The declaration itself refuses the geometry, so a static cylinder (no mass compilation) is refused too.
            var fixedScene = new LawScene();
            fixedScene.StaticCylinder(At(0, BenchY + 1), radius, halfWidth);
            Refused(reason, () => fixedScene.Admit());
        }

        static void Refused(CuriousContraptions.Abstractions.AdmissionRefusal? expected, Action admit)
        {
            if (expected is { } typed)
                Assert.Equal(typed, Assert.Throws<CuriousContraptions.Abstractions.AdmissionRefusedException>(admit).Reason);
            else
                Assert.Throws<ArgumentException>(admit);
        }
    }

    [Fact]
    public void UnusedCylinderLanesAndUnequalBakedRadiiAreRejected()
    {
        static ColliderDeclaration Cylinder(float x, float z) => new(new(2), new(1), new(3), ColliderShapeKind.Cylinder, RigidLocalPose.Identity,
            new(.3f), new(x, .1f, z));
        Cylinder(0f, 0f).Validate();
        Assert.Throws<ArgumentException>(() => Cylinder(.3f, 0f).Validate());
        Assert.Throws<ArgumentException>(() => Cylinder(0f, .3f).Validate());
        Assert.Throws<ArgumentException>(() => Cylinder(-0.0f, 0f).Validate());
        // Range (Physics Core §3.1, Thinnest Admitted Solid): radius in [1/16, 16] m, half-width in [1/512, 16] m (the half-extent
        // floor). Each end is admitted; one f32 step below a floor is refused with its typed reason, one step above 16 m untyped.
        (Cylinder(0f, 0f) with { Radius = new(1f / 16) }).Validate();
        (Cylinder(0f, 0f) with { Radius = new(16f) }).Validate();
        (Cylinder(0f, 0f) with { HalfExtents = new(0f, 1f / 512, 0f) }).Validate();
        (Cylinder(0f, 0f) with { HalfExtents = new(0f, 16f, 0f) }).Validate();
        Assert.Equal(CuriousContraptions.Abstractions.AdmissionRefusal.ColliderRadiusBelowKindFloor,
            Assert.Throws<CuriousContraptions.Abstractions.AdmissionRefusedException>(() =>
                (Cylinder(0f, 0f) with { Radius = new(MathF.BitDecrement(1f / 16)) }).Validate()).Reason);
        Assert.Equal(CuriousContraptions.Abstractions.AdmissionRefusal.ColliderHalfExtentBelowFloor,
            Assert.Throws<CuriousContraptions.Abstractions.AdmissionRefusedException>(() =>
                (Cylinder(0f, 0f) with { HalfExtents = new(0f, MathF.BitDecrement(1f / 512), 0f) }).Validate()).Reason);
        Assert.Throws<ArgumentException>(() => (Cylinder(0f, 0f) with { Radius = new(MathF.BitIncrement(16f)) }).Validate());
        Assert.Throws<ArgumentException>(() => (Cylinder(0f, 0f) with { HalfExtents = new(0f, MathF.BitIncrement(16f), 0f) }).Validate());

        var baked = ExtractedCollider.Admit(new(ColliderShapeKind.Cylinder, new(.4f, .085f, .4f),
            new(0, .5f, 0), Quaternion.Identity, default, 0f));
        Assert.Equal(ColliderShapeKind.Cylinder, baked.ShapeKind);
        Assert.Equal(.4f, baked.Radius);
        Assert.Equal(new MetreVector(0f, .085f, 0f), baked.HalfExtents);
        Assert.Throws<ArgumentException>(() => ExtractedCollider.Admit(new(ColliderShapeKind.Cylinder,
            new(.4f, .085f, .41f), default, Quaternion.Identity, default, 0f)));
        Assert.Throws<ArgumentException>(() => ExtractedCollider.Admit(new(ColliderShapeKind.Plane,
            new(.4f, .085f, .4f), default, Quaternion.Identity, default, 0f)));
    }

    [Fact]
    public void AnUndefinedShapeAtIngestIsATypedInvalidDeclarationThatChangesNothingElse()
    {
        var scene = new LawScene();
        var drum = scene.Cylinder(At(0, BenchY + .3f), .3f, .1f, 1f, Dead, AlongZ);
        var world = scene.Admit();
        var shapeOffset = world.Scene.Layout.GetColliderOffset(scene.ColliderOf(drum)) + 16;
        Assert.Equal((uint)ColliderShapeKind.Cylinder, BinaryPrimitives.ReadUInt32LittleEndian(world.Admitted.AsSpan(shapeOffset)));

        var engine = new WorkshopPhysicsEngine();
        var (source, candidate, inputs) = Start(world);
        var interactions = PhysicsInteractionSnapshot.Empty;
        // The first discriminant past the closed set (Sphere 0 … Frustum 6, engine-hollow-shapes).
        BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(shapeOffset), (uint)ColliderShapeKind.Frustum + 1);
        var original = LawState.Read(world.Scene, source, drum);
        engine.Advance(source, candidate, inputs, interactions);
        Assert.Equal(PhysicsFailure.InvalidDeclaration, PhysicsGpuAbi.ReadFailure(candidate));
        Assert.Equal(original, LawState.Read(world.Scene, source, drum));
        Assert.Equal(original, LawState.Read(world.Scene, candidate, drum));

        // Control: the same world with its admitted Cylinder shape commits on a fresh engine.
        var (good, next, goodInputs) = Start(world);
        new WorkshopPhysicsEngine().Advance(good, next, goodInputs, PhysicsInteractionSnapshot.Empty);
        Assert.Equal(PhysicsFailure.None, PhysicsGpuAbi.ReadFailure(next));
    }

    // ---- rolling ----

    /// <summary>A cylinder on a static box ramp (rotated θ about Z), its axis along Z, released from rest touching the surface.
    /// Returns the mean downhill acceleration between 0.25 s and 1.25 s and the final speed and spin.</summary>
    private static (double Acceleration, double Speed, double Spin) RollDownRamp(double degrees, float friction, float radius = .25f)
    {
        var theta = degrees * Math.PI / 180;
        var normal = new Vector3((float)-Math.Sin(theta), (float)Math.Cos(theta), 0);
        var uphill = new Vector3((float)Math.Cos(theta), (float)Math.Sin(theta), 0);
        var rampCentre = At(0, BenchY + 2);
        var scene = new LawScene();
        scene.StaticBox(rampCentre, At(4, .25f, 1), AboutZ(degrees), new LawMaterial(0f, .1f, friction, 0f));
        var start = rampCentre + .25f * normal + 3f * uphill + radius * normal;
        var drum = scene.Cylinder(start, radius, .2f, 1f, new LawMaterial(0f, .1f, friction, 0f), AlongZ);
        var world = scene.Admit();
        var downhill = -uphill;
        double v1 = 0, v2 = 0;
        var tps = world.TicksPerSecond;
        var final = world.Step(5 * tps / 4, (tick, state) =>
        {
            if (tick == tps / 4) v1 = Vector3.Dot(state[drum].Velocity, downhill);
            if (tick == 5 * tps / 4) v2 = Vector3.Dot(state[drum].Velocity, downhill);
        })[drum];
        return (v2 - v1, Vector3.Dot(final.Velocity, downhill), final.Spin);
    }

    [Theory]
    [InlineData(10.0)]
    [InlineData(25.0)]
    public void ACylinderRollsDownARampAtTwoThirdsGSinThetaWithoutSlipping(double degrees)
    {
        var sin = Math.Sin(degrees * Math.PI / 180);
        var tan = Math.Tan(degrees * Math.PI / 180);
        const float friction = .6f;
        Assert.True(friction >= tan / 3, "no-slip needs μ ≥ tanθ/3");
        var expected = 2.0 / 3 * G * sin;
        var (acceleration, speed, spin) = RollDownRamp(degrees, friction);
        Assert.True(Math.Abs(acceleration - expected) <= .03 * expected, $"a {acceleration} vs (2/3) g sinθ {expected}");
        var sphere = 5.0 / 7 * G * sin;
        Assert.True(Math.Abs(acceleration - sphere) > .03 * sphere, $"a {acceleration} is distinguishable from a sphere's {sphere}");
        var r = .25f;
        Assert.True(Math.Abs(spin - speed / r) <= .02 * speed / r, $"ω {spin} vs v/r {speed / r}");
    }

    [Fact]
    public void BelowTheNoSlipFrictionTheCylinderSlipsFasterThanItRolls()
    {
        const double degrees = 25.0;
        var sin = Math.Sin(degrees * Math.PI / 180);
        const float friction = .05f;
        Assert.True(friction < Math.Tan(degrees * Math.PI / 180) / 3);
        var (acceleration, speed, spin) = RollDownRamp(degrees, friction);
        Assert.True(acceleration > 2.0 / 3 * G * sin * 1.05, $"a {acceleration} exceeds the rolling (2/3) g sinθ");
        // Sliding with kinetic friction: a = g (sinθ − μ cosθ).
        var sliding = G * (sin - friction * Math.Cos(degrees * Math.PI / 180));
        Assert.True(Math.Abs(acceleration - sliding) <= .05 * sliding, $"a {acceleration} vs sliding {sliding}");
        Assert.True(spin < .9 * speed / .25f, $"ω {spin} < v/r {speed / .25f}");
    }

    [Fact]
    public void RollingResistanceOnTheCurvedSideBringsABenchRollToRestAndWithoutItTheRollContinues()
    {
        // Rolling with Crr on the side: a = −Crr g m r² / (I + m r²) = −(2/3) Crr g, so v0 = 1 m/s stops at 3 v0 / (2 Crr g).
        const float crr = .05f;
        var r = .3f;
        (double Speed, double Spin, double Moving) Roll(float rolling)
        {
            var scene = new LawScene();
            var drum = scene.Cylinder(At(0, BenchY + r), .3f, .15f, 1f, new LawMaterial(0f, .1f, .6f, rolling), AlongZ,
                velocity: At(1, 0, 0), angular: At(0, 0, -1 / r));
            var world = scene.Admit();
            var stop = 3.0 / (2 * crr * G);
            double moving = 0;
            var final = world.Step((int)(1.5 * stop * world.TicksPerSecond), (tick, state) =>
            {
                if (tick == (int)(.5 * stop * world.TicksPerSecond)) moving = state[drum].Speed;
            })[drum];
            return (final.Speed, final.Spin, moving);
        }
        var resisted = Roll(crr);
        Assert.True(resisted.Moving > .3, $"still rolling at half the analytic stop time ({resisted.Moving})");
        Assert.True(resisted.Speed < .01 && resisted.Spin < .05, $"at rest by 1.5x the stop time (v {resisted.Speed}, ω {resisted.Spin})");
        var free = Roll(0f);
        Assert.True(free.Speed > .9, $"without rolling resistance the roll continues ({free.Speed})");
    }

    [Theory]
    [InlineData(4f)]
    [InlineData(12f)]
    public void AFastRollStaysOnItsCurvedSideAtConstantSpeed(float speed)
    {
        // The side support is the axis point, not the material point: a rolling contact never lifts off, so with Crr 0 and no drag
        // the roll keeps v and ω = v / r and the axis stays r above the bench on every tick.
        var r = .25f;
        var scene = new LawScene();
        var drum = scene.Cylinder(At(0, BenchY + r), .25f, .3f, 1f, new LawMaterial(0f, .1f, .6f, 0f), AlongZ,
            velocity: At(speed, 0, 0), angular: At(0, 0, -speed / r));
        var world = scene.Admit();
        double lowest = double.MaxValue, highest = double.MinValue, slowest = double.MaxValue, fastest = double.MinValue;
        world.Step(world.TicksPerSecond, (_, state) =>
        {
            var body = state[drum];
            lowest = Math.Min(lowest, body.Position.Y); highest = Math.Max(highest, body.Position.Y);
            slowest = Math.Min(slowest, body.Speed); fastest = Math.Max(fastest, body.Speed);
            Assert.True(Math.Abs(body.Spin - body.Speed / r) <= .01 * speed / r, $"ω {body.Spin} vs v/r {body.Speed / r}");
        });
        Assert.True(lowest >= BenchY + r - .0005f && highest <= BenchY + r + .0005f, $"axis height {lowest - BenchY - r}..{highest - BenchY - r}");
        Assert.True(slowest >= .99 * speed && fastest <= 1.01 * speed, $"speed {slowest}..{fastest}");
    }

    // ---- rest ----

    [Fact]
    public void DroppedEndDownACylinderSettlesOnItsCapWithoutJitterOrDrift()
    {
        var h = .085f;
        var scene = new LawScene();
        var wheel = scene.Cylinder(At(.2f, BenchY + h + .05f, -.1f), .4f, .085f, 1f, Dead);
        var world = scene.Admit();
        LawBody? settled = null;
        var final = world.Step(10 * world.TicksPerSecond, (tick, state) => { if (tick == 2 * world.TicksPerSecond) settled = state[wheel]; })[wheel];
        Assert.True(final.Position.Y >= BenchY + h - .0005f, $"penetration {BenchY + h - final.Position.Y}");
        Assert.True(final.Position.Y <= BenchY + h + .0005f, $"floats {final.Position.Y - BenchY - h}");
        Assert.True(final.Speed < .01 && final.Spin < .05, $"rest v {final.Speed} ω {final.Spin}");
        Assert.True(final.Tilt < .5f, $"tilt {final.Tilt}");
        Assert.True(Vector3.Distance(final.Position, settled!.Value.Position) < .0005f, $"drift {final.Position - settled.Value.Position}");
        Assert.True((final.Rotation - settled.Value.Rotation).Length() < 1e-3f, "no rotational drift");
    }

    [Fact]
    public void DroppedOnItsSideACylinderRestsAlongALineWithoutCreepingAlongItsAxis()
    {
        var r = .25f;
        var scene = new LawScene();
        var drum = scene.Cylinder(At(0, BenchY + r + .03f, .3f), .25f, .4f, 1f, Dead, AlongZ);
        var world = scene.Admit();
        LawBody? settled = null;
        var final = world.Step(10 * world.TicksPerSecond, (tick, state) => { if (tick == 2 * world.TicksPerSecond) settled = state[drum]; })[drum];
        Assert.InRange(final.Position.Y, BenchY + r - .0005f, BenchY + r + .0005f);
        Assert.InRange(final.Tilt, 89.5f, 90.5f);
        Assert.True(MathF.Abs(final.Position.Z - settled!.Value.Position.Z) < .0005f, $"axial creep {final.Position.Z - settled.Value.Position.Z}");
        Assert.True(MathF.Abs(final.Position.X - settled.Value.Position.X) < .0005f, $"rolling creep {final.Position.X - settled.Value.Position.X}");
        Assert.True(final.Speed < .01 && final.Spin < .05, $"rest v {final.Speed} ω {final.Spin}");
    }

    // ---- lying rest without axial creep (engine slice "lying cylinder axial creep", 24 Oct 2026) ----

    /// <summary>The 10.2a Weight at its default mass, read from its package's public declaration
    /// (<see cref="CuriousContraptions.Elements.Weight.WeightElementDeclaration"/>): its size bindings (multiplier·m + offset, in f32) give
    /// the radius (HalfExtentX) and half-width (HalfExtentY), and its one scene material gives the restitution, bounce threshold, friction
    /// and Crr.</summary>
    private static readonly CuriousContraptions.Elements.Weight.WeightElementDeclaration WeightPackage = new();
    private static readonly float WeightMass = WeightPackage.Metadata.Parameters.Single().Default;
    private static readonly float WeightRadius = WeightSize(CuriousContraptions.Abstractions.GeometryComponent.HalfExtentX);
    private static readonly float WeightHalfWidth = WeightSize(CuriousContraptions.Abstractions.GeometryComponent.HalfExtentY);
    private static readonly LawMaterial WeightMaterial = WeightLawMaterial(WeightPackage.SceneBodies.Single().Material);

    private static float WeightSize(CuriousContraptions.Abstractions.GeometryComponent component)
    {
        var binding = WeightPackage.GeometryBindings.Single(binding =>
            binding.Target == CuriousContraptions.Abstractions.GeometryTarget.ForCollider(0) && binding.Component == component);
        return binding.Multiplier * WeightMass + binding.Offset;
    }

    private static LawMaterial WeightLawMaterial(CuriousContraptions.Abstractions.MaterialProperties material) =>
        new(material.Restitution, material.BounceThreshold, material.Friction, material.RollingResistance);

    /// <summary>The body's own axis (its local +Y) in world space.</summary>
    private static Vector3 AxisOf(LawBody b) => Vector3.Transform(Vector3.UnitY, b.Rotation);

    /// <summary>The angle in radians between a body-fixed direction and the horizontal plane.</summary>
    private static double FromHorizontal(Vector3 direction) => Math.Asin(Math.Min(1, Math.Abs(direction.Y) / Math.Sqrt(Squared(direction))));

    /// <summary>The centre's displacement along the body's own axis summed tick by tick (the axis of each tick), so a yaw while rolling
    /// does not count as axial motion.</summary>
    private static double AxialStep(LawBody previous, LawBody current) => Vector3.Dot(current.Position - previous.Position, AxisOf(current));

    [Fact]
    public void AWeightRollingOffAFlushRampRollsStraightAndStaysPutOnceStopped()
    {
        // The 10.2a roll on LawScene: the default Ramp's 3 × 0.18 × 1.3 m slab at 15°, its top face's lower edge meeting the bench, and
        // the Weight lying along world Z, 0.5 m downhill of the ramp's centre and 3 mm clear of its top face.
        // A straight roll keeps the centre within the 0.5 mm resting envelope of z = 0 and moves it at most that far along its own axis;
        // once stopped (below 1 mm/s, which leaves under 3 µm of Crr deceleration) it moves at most a tenth of the envelope, 0.05 mm.
        const double degrees = 15;
        var a = (float)(-degrees * Math.PI / 180);
        var normal = new Vector3(-MathF.Sin(a), MathF.Cos(a), 0);
        var downhill = new Vector3(MathF.Cos(a), MathF.Sin(a), 0);
        var centre = At(0, (float)(BenchY + 1.5 * Math.Sin(degrees * Math.PI / 180) - .09 * Math.Cos(degrees * Math.PI / 180)));
        var scene = new LawScene();
        // The Ramp declares the bench's material.
        scene.StaticBox(centre, At(1.5f, .09f, .65f), AboutZ(-degrees));
        var weight = scene.Cylinder(centre + .09f * normal + .5f * downhill + (WeightRadius + .003f) * normal, WeightRadius, WeightHalfWidth,
            WeightMass, WeightMaterial, AlongZ);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        var reads = new List<LawBody>();
        world.Step(14 * tps, (_, state) => reads.Add(state[weight]));

        var final = reads[^1];
        Assert.True(final.Position.X > centre.X + 2.5f, $"rolled off the ramp onto the bench (x {final.Position.X})");
        Assert.InRange(final.Position.Y, BenchY + WeightRadius - .0005f, BenchY + WeightRadius + .0005f);
        var stopped = reads.FindIndex(2 * tps, b => b.Speed < .001);
        Assert.True(stopped > 0 && stopped < reads.Count - 2 * tps, $"stopped at tick {stopped + 1}");

        var problems = new List<string>();
        var worstZ = reads.Select((b, tick) => (Z: MathF.Abs(b.Position.Z), Tick: tick + 1)).MaxBy(s => s.Z);
        if (worstZ.Z > .0005f) problems.Add($"world |z| {worstZ.Z * 1000:F3} mm at tick {worstZ.Tick} (bound 0.5 mm)");
        double axial = 0, worstAxial = 0;
        for (var i = 1; i < reads.Count; i++)
        {
            axial += AxialStep(reads[i - 1], reads[i]);
            worstAxial = Math.Max(worstAxial, Math.Abs(axial));
        }
        if (worstAxial > .0005) problems.Add($"moved {worstAxial * 1000:F3} mm along its own axis (bound 0.5 mm)");
        var after = Vector3.Distance(final.Position, reads[stopped].Position);
        if (after > .00005f) problems.Add($"moved {after * 1000:F4} mm after stopping at tick {stopped + 1} (bound 0.05 mm)");
        Assert.True(problems.Count == 0, string.Join("; ", problems));
    }

    /// <summary>The exact level pose: an f32 quarter turn about X leaves a lying axis about 4e-8 rad off level (√½ is not exact), but
    /// the third of a turn about (1, 1, 1) has the exact f32 quaternion (½, ½, ½, ½) and carries local +X, +Y, +Z onto world +Y, +Z, +X.
    /// A cylinder in it lies along world Z.</summary>
    private static readonly Quaternion ExactlyLevel = new(.5f, .5f, .5f, .5f);

    /// <summary>Near-origin observation keeps f32 spacing below one eighth of the physical allowance.</summary>
    private static readonly Vector3 SetDownAt = Vector3.Zero;

    [Fact]
    public void ALyingCylinderSetDownWithAMicroTiltDoesNotWalkAndItsTiltDoesNotGrow()
    {
        // Keep the admitted 2e-6 rad tilt and angular nongrowth bound (two f32 quaternion steps).
        // Observe every tick from 2 s to 10 s against the original settled reference.
        const double tilt = 2e-6;
        var scene = new LawScene();
        var q = Quaternion.CreateFromAxisAngle(Vector3.UnitX, (float)tilt) * ExactlyLevel;
        var body = scene.Cylinder(SetDownAt + At(0, BenchY + Lowest(q, WeightRadius, WeightHalfWidth)), WeightRadius, WeightHalfWidth, WeightMass,
            WeightMaterial, q);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        // The admitted tilt (f32 rotation) is the requested one.
        var initial = FromHorizontal(AxisOf(world.Initial(body)));
        Assert.InRange(initial, .5 * tilt, 1.5 * tilt);
        RestingObservation? observation = null;
        double peak = initial;
        world.Step(10 * tps, (tick, state) =>
        {
            peak = Math.Max(peak, FromHorizontal(AxisOf(state[body])));
            if (tick == 2 * tps) observation = new(MathF.Min(2 * WeightRadius, 2 * WeightHalfWidth), state[body].Position);
            if (tick >= 2 * tps) observation!.Observe(state[body].Position);
        });
        Assert.True(observation!.IsResting && peak <= initial + 2.4e-7,
            $"tilted {initial:E2} rad: peak displacement {observation.PeakMetres:E2} m (bound {observation.AllowanceMetres:E2}, resolved {observation.Resolved}), peak tilt {peak:E2} rad (bound {initial + 2.4e-7:E2})");
    }

    [Theory]
    [InlineData(.001f, SimulationCadence.Hz60)]
    [InlineData(.001f, SimulationCadence.Hz120)]
    [InlineData(.001f, SimulationCadence.Hz240)]
    [InlineData(.2f, SimulationCadence.Hz120)]
    public void FreeAngularMotionComposesInWorldSpace(float speed, SimulationCadence cadence)
    {
        // A sphere has isotropic inertia: without forces or drag its world angular velocity is constant.
        // Rodrigues' formula is an independent vector oracle for the rotation, including its composition order.
        // Observed while awake: a free body below the sleep thresholds (§5.3) sleeps after 0.5 s, so the window ends one tick
        // before (ENGINE-ISLANDS-SLEEP run log E3).
        var axis = Vector3.Normalize(new Vector3(1, 2, -3));
        var start = ExactlyLevel;
        var scene = new LawScene(bench: false);
        var body = scene.Sphere(Vector3.Zero, .25f, 1f, Dead, Vector3.Zero, axis * speed, 0f, 0f, rotation: start);
        var world = scene.Admit(cadence);
        var observations = new List<LawBody>();
        var initialVector = Vector3.Transform(Vector3.UnitX, start);
        var ticks = AwakeTicks(world);
        world.Step(ticks, (tick, state) =>
        {
            var actual = state[body];
            observations.Add(actual);
            var angle = speed * tick / world.TicksPerSecond;
            foreach (var basis in new[] { Vector3.UnitX, Vector3.UnitY })
            {
                var initialBasis = Vector3.Transform(basis, start);
                var expected = initialBasis * MathF.Cos(angle) + Vector3.Cross(axis, initialBasis) * MathF.Sin(angle) +
                    axis * Vector3.Dot(axis, initialBasis) * (1f - MathF.Cos(angle));
                // Two independent directions constrain the entire orientation. At the declared .25 m radius,
                // a 2e-5 unit-direction chord error is 5 µm of surface displacement: the existing physical floor.
                Assert.InRange(Vector3.Distance(expected, Vector3.Transform(basis, actual.Rotation)), 0f, 2e-5f);
            }
            Assert.InRange(MathF.Abs(actual.Rotation.LengthSquared() - 1f), 0f, 8 * 1.1920929e-7f);
            Assert.InRange(Vector3.Distance(actual.Angular, axis * speed), 0f, 1e-6f);
        });
        Assert.True(Vector3.Distance(initialVector, Vector3.Transform(Vector3.UnitX, observations[^1].Rotation)) >
            .8f * speed * ticks / world.TicksPerSecond);
    }

    /// <summary>The ticks before a free body below the sleep thresholds can fall asleep (§5.3: 0.5 s quiet), less one.</summary>
    private static int AwakeTicks(LawWorld world) => world.TicksPerSecond / 2 - 1;

    [Theory]
    [InlineData(0f, SimulationCadence.Hz60)]
    [InlineData(0f, SimulationCadence.Hz120)]
    [InlineData(0f, SimulationCadence.Hz240)]
    [InlineData(1e-10f, SimulationCadence.Hz60)]
    [InlineData(1e-10f, SimulationCadence.Hz120)]
    [InlineData(1e-10f, SimulationCadence.Hz240)]
    [InlineData(1e-30f, SimulationCadence.Hz120)]
    public void RepresentableTinyFreeSpinAdvancesFromIdentityWithoutASpeedCutoff(float speed, SimulationCadence cadence)
    {
        // Observed while awake (AwakeTicks): an awake body's integration has no speed cutoff.
        var scene = new LawScene(bench: false);
        var body = scene.Sphere(Vector3.Zero, .25f, 1f, Dead, Vector3.Zero, new(speed, 0, 0), 0f, 0f);
        var world = scene.Admit(cadence);
        world.Step(AwakeTicks(world), (tick, state) =>
        {
            // Closed-form rotation about X. At 1e-30 the squared length underflows, but q.X remains representable.
            var expected = Math.Sin((double)speed * tick / world.TicksPerSecond / 2);
            // 480 steps times eight rounded scalar operations, rounded up to 4096 f32 epsilons.
            // This relative error budget is under 0.05%, so a frozen nonzero rotation cannot pass.
            var allowance = Math.Abs(expected) * 4096 * 1.1920928955078125e-7;
            Assert.InRange(Math.Abs(state[body].Rotation.X - expected), 0, allowance);
            Assert.Equal(0f, state[body].Rotation.Y);
            Assert.Equal(0f, state[body].Rotation.Z);
            Assert.Equal(1f, state[body].Rotation.W);
            Assert.Equal(new Vector3(speed, 0, 0), state[body].Angular);
        });
    }

    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz120)]
    [InlineData(SimulationCadence.Hz240)]
    public void AStationaryRotatedFreeBodyWithOffsetCentreKeepsItsInitialPose(SimulationCadence cadence)
    {
        var scene = new LawScene(bench: false);
        var rotation = Quaternion.CreateFromYawPitchRoll(.37f, -.61f, .23f);
        var body = scene.Sphere(new(.2f, .3f, -.1f), .25f, 1f, Dead,
            Vector3.Zero, Vector3.Zero, 0f, 0f, colliderOffset: new(.12f, -.08f, .04f), rotation: rotation);
        var world = scene.Admit(cadence);
        var initial = world.Initial(body);
        // The existing physical floor is 5 µm. A 2e-5 direction chord at radius .25 m
        // is the same 5 µm surface allowance, fixed before observing this trajectory.
        world.Step(10 * world.TicksPerSecond, (_, state) =>
        {
            var actual = state[body];
            Assert.InRange(Vector3.Distance(initial.Position, actual.Position), 0f, 5e-6f);
            foreach (var basis in new[] { Vector3.UnitX, Vector3.UnitY })
                Assert.InRange(Vector3.Distance(Vector3.Transform(basis, initial.Rotation),
                    Vector3.Transform(basis, actual.Rotation)), 0f, 2e-5f);
            Assert.Equal(Vector3.Zero, actual.Velocity);
            Assert.Equal(Vector3.Zero, actual.Angular);
        });
    }

    public enum TiltedRest { LyingCylinder, BoxOnEnd }

    [Theory]
    [InlineData(TiltedRest.LyingCylinder, 1e-5f, SimulationCadence.Hz60)]
    [InlineData(TiltedRest.LyingCylinder, 1e-5f, SimulationCadence.Hz120)]
    [InlineData(TiltedRest.LyingCylinder, 1e-5f, SimulationCadence.Hz240)]
    [InlineData(TiltedRest.LyingCylinder, 1e-4f, SimulationCadence.Hz60)]
    [InlineData(TiltedRest.LyingCylinder, 1e-4f, SimulationCadence.Hz120)]
    [InlineData(TiltedRest.LyingCylinder, 1e-4f, SimulationCadence.Hz240)]
    [InlineData(TiltedRest.BoxOnEnd, 1e-4f, SimulationCadence.Hz60)]
    [InlineData(TiltedRest.BoxOnEnd, 1e-4f, SimulationCadence.Hz120)]
    [InlineData(TiltedRest.BoxOnEnd, 1e-4f, SimulationCadence.Hz240)]
    public void ATiltedBodyLevelsWithinTheRestingAllowance(TiltedRest shape, float tilt, SimulationCadence cadence)
    {
        var scene = new LawScene();
        GpuBodyId body;
        float size;
        var half = At(.3f, .1f, .15f);
        if (shape == TiltedRest.LyingCylinder)
        {
            var q = Quaternion.CreateFromAxisAngle(Vector3.UnitX, tilt) * ExactlyLevel;
            body = scene.Cylinder(At(0, BenchY + Lowest(q, WeightRadius, WeightHalfWidth)),
                WeightRadius, WeightHalfWidth, 4f, WeightMaterial, q);
            size = MathF.Min(2 * WeightRadius, 2 * WeightHalfWidth);
        }
        else
        {
            var q = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, tilt) * ExactlyLevel;
            var lowest = half.X * MathF.Abs(Vector3.Transform(Vector3.UnitX, q).Y) +
                half.Y * MathF.Abs(Vector3.Transform(Vector3.UnitY, q).Y) +
                half.Z * MathF.Abs(Vector3.Transform(Vector3.UnitZ, q).Y);
            body = scene.Box(At(0, BenchY + lowest), half, 2f, WeightMaterial, q);
            size = MathF.Min(2 * half.X, 2 * half.Z);
        }
        double Tilt(LawBody b)
        {
            if (shape == TiltedRest.LyingCylinder) return FromHorizontal(AxisOf(b));
            var axis = Vector3.Transform(Vector3.UnitX, b.Rotation);
            return Math.Asin(Math.Min(1, Math.Sqrt((double)axis.X * axis.X + (double)axis.Z * axis.Z) / Math.Sqrt(Squared(axis))));
        }
        var world = scene.Admit(cadence);
        var initial = Tilt(world.Initial(body));
        Assert.InRange(initial, .5 * tilt, 1.5 * tilt);
        RestingObservation? rest = null;
        double peakTilt = 0;
        var tps = world.TicksPerSecond;
        world.Step(10 * tps, (tick, state) =>
        {
            if (tick == 4 * tps) rest = new(size, state[body].Position);
            if (tick >= 4 * tps)
            {
                rest!.Observe(state[body].Position);
                peakTilt = Math.Max(peakTilt, Tilt(state[body]));
                var actual = state[body];
                var support = shape == TiltedRest.LyingCylinder
                    ? Lowest(actual.Rotation, WeightRadius, WeightHalfWidth)
                    : half.X * MathF.Abs(Vector3.Transform(Vector3.UnitX, actual.Rotation).Y) +
                      half.Y * MathF.Abs(Vector3.Transform(Vector3.UnitY, actual.Rotation).Y) +
                      half.Z * MathF.Abs(Vector3.Transform(Vector3.UnitZ, actual.Rotation).Y);
                var penetration = BenchY - (actual.Position.Y - support);
                // In contact. Clear: at most s_slop = 0.2 mm, the slop band a held contact rests inside (Physics Core §5.5), an
                // interface invariant of the contact target. Sunk: failure, a resting body sinking to the §7 resting limit
                // δ_rest = 1/512 m → 1.95 mm; correct under 0.2 mm; 0.5 mm is inside half the gap (0.98 mm).
                Assert.InRange(penetration, -.0002f, .0005f);
                Assert.True(actual.Speed < .002, $"{shape} {cadence} tick {tick}: speed {actual.Speed:R} m/s");
            }
        });
        Assert.True(rest!.IsResting && peakTilt < 1e-5,
            $"{shape} {cadence}: excursion {rest.PeakMetres:R}/{rest.AllowanceMetres:R} m, resolved {rest.Resolved}, tilt {peakTilt:R} rad");
    }

    [Fact]
    public void ACylinderSetDownExactlyLevelOnItsSideDoesNotDrift()
    {
        // Same scene as the micro-tilt control, retaining 1 s settling and the full 9 s measurement window.
        var scene = new LawScene();
        var drum = scene.Cylinder(SetDownAt + At(0, BenchY + WeightRadius), WeightRadius, WeightHalfWidth, WeightMass, WeightMaterial, ExactlyLevel);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        RestingObservation? observation = null;
        world.Step(10 * tps, (tick, state) =>
        {
            if (tick == tps) observation = new(MathF.Min(2 * WeightRadius, 2 * WeightHalfWidth), state[drum].Position);
            if (tick >= tps) observation!.Observe(state[drum].Position);
        });
        Assert.True(observation!.IsResting,
            $"peak displacement {observation.PeakMetres:E2} m (bound {observation.AllowanceMetres:E2}, resolved {observation.Resolved})");
    }

    /// <summary>The peak tilt from the horizontal (radians) of <paramref name="rocker"/>'s axis over <paramref name="seconds"/>.</summary>
    private static double PeakPitch(LawWorld world, GpuBodyId rocker, double seconds)
    {
        double peak = 0;
        world.Step((int)(seconds * world.TicksPerSecond), (_, state) => peak = Math.Max(peak, FromHorizontal(AxisOf(state[rocker]))));
        return peak;
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(.01f)]
    public void ARockingLyingCylinderIsDampedByItsNormalRowsAndNotByRollingResistance(float pitch)
    {
        // Pitching a lying cylinder about the transverse axis rocks it on its contact line; it is no roll, so rolling resistance (a torque
        // about the rolling axis) must not act on pitch. Retain the 0.5% peak control, and observe the first committed
        // angular pitch directly while the tilted scene has singleton support. The maximum axial rolling torque
        // Crr r m g is 6.25% of m g h; this torque ratio is not a predicted peak-angle reduction.
        (double Peak, float EarlyPitch) Observe(float rolling)
        {
            var scene = new LawScene();
            // Endpoint separation 2h sin(.01)=.00799987 m exceeds the initial speculative margin:
            // .004 + 4 sqrt(.25²+.4²)/480 + 9.81/480² = .0079734 m (26 µm clearance).
            // The same axial rolling rule must apply to the single low-end curved-side support.
            var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch) * AlongZ;
            var support = .4f * MathF.Sin(pitch) + .25f * MathF.Cos(pitch);
            var drum = scene.Cylinder(At(0, BenchY + support), .25f, .4f, 1f, new LawMaterial(0f, .1f, .6f, rolling), rotation, angular: At(4f, 0, 0));
            var world = scene.Admit();
            double peak = 0;
            float earlyPitch = 0;
            world.Step(world.TicksPerSecond, (tick, state) =>
            {
                if (tick == 1) earlyPitch = state[drum].Angular.X;
                peak = Math.Max(peak, FromHorizontal(AxisOf(state[drum])));
            });
            return (peak, earlyPitch);
        }
        var free = Observe(0f);
        var resisted = Observe(.1f);
        Assert.True(free.Peak > .01, $"the rocking lifts an end ({free.Peak} rad; {resisted.Peak} rad with Crr 0.1)");
        Assert.True(Math.Abs(resisted.Peak - free.Peak) <= .005 * free.Peak,
            $"peak tilt {resisted.Peak} rad with Crr 0.1 vs {free.Peak} rad with Crr 0 (within 0.5 %)");
        // At 120 Hz the first commit spans four substeps. Budget 16 rounding ULPs per each of
        // eight solve/relax sweeps per substep, at the declared 4 rad/s scale: 512 * 2^-21 rad/s.
        const float earlyAllowance = 512f / 2097152f;
        Assert.True(free.EarlyPitch > 0, "pitch is still advancing in the initial singleton interval");
        Assert.InRange(MathF.Abs(resisted.EarlyPitch - free.EarlyPitch), 0f, earlyAllowance);
    }

    [Theory]
    [InlineData(false, 0.0)]
    [InlineData(true, 0.0)]
    [InlineData(false, 1.0)]
    [InlineData(false, 4.0)]
    public void ALogPitchingOnALogIsUntouchedByRollingResistanceUnlessTheirAxesAreSkewedPastTwoDegrees(bool antiparallel, double skew)
    {
        // Two parallel curved sides (a log r 0.25, half-width 0.4 lying along Z on a static log r 0.3 along Z, a two-point line contact)
        // roll about their one common axis, whichever way each axis points (antiparallel: the log turned end for end, its axis along −Z),
        // so a pitch rocking about X is no roll and rolling resistance must not resist it. The pitch stays under 2°. A row that resisted
        // pitch would take Crr × arm / h = 0.1 × 0.3 / 0.4 = 7.5 % of the gravity torque and lower the peak by up to that much; aligned
        // (skew under 2°), the peak with Crr 0.1 must not fall 2.5 % or more below the peak with Crr 0, a third of that effect. Turned about
        // Y by `skew`, the log stays parallel within the narrowphase's 2° (`LineAlignment`) at 1°; at 4° the sides are skewed and touch
        // at a point, which rolls about both tangents, so Crr lowers the peak by at least that third of 7.5 %, 2.5 %: the two cases share
        // one threshold from opposite sides.
        double Peak(float rolling)
        {
            var scene = new LawScene(bench: false);
            scene.StaticCylinder(At(0, 1), .3f, .5f, AlongZ, new LawMaterial(0f, .1f, .6f, 0f));
            var rotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)(skew * Math.PI / 180)) *
                (antiparallel ? AboutX(-90) : AlongZ));
            var log = scene.Cylinder(At(0, 1 + .3f + .25f + .0005f), .25f, .4f, 1f, new LawMaterial(0f, .1f, .6f, rolling), rotation,
                angular: At(2f, 0, 0));
            return PeakPitch(scene.Admit(), log, 1);
        }
        var free = Peak(0f);
        var resisted = Peak(.1f);
        Assert.True(free > .002 && free < 2 * Math.PI / 180, $"the rocking lifts an end within 2° ({free} rad; {resisted} rad with Crr 0.1)");
        // Failure (aligned): rolling resistance resisting pitch on aligned axes lowers the peak by up to 7.5 %.
        if (skew < 2) Assert.True(resisted > .975 * free,
            $"peak tilt {resisted} rad with Crr 0.1 vs {free} rad with Crr 0 (rolling resistance resisting pitch: 2.5 % or more lower)");
        else Assert.True(resisted <= .975 * free, $"peak tilt {resisted} rad with Crr 0.1 vs {free} rad with Crr 0 (at least 2.5 % lower)");
    }

    [Fact]
    public void ALogRollingOverAParallelLogLosesSpinToRollingResistance()
    {
        // The parallel pair's common axis is a rolling axis: the same log rolling over the static log about Z (1 rad/s, its centre at
        // r ω = 0.25 m/s along −X so its contact does not slip) is resisted. The row's bound, Crr × arm × m g = 0.1 × 0.3 × 9.81 = 0.29 N·m,
        // against I + m r² = 0.094 kg·m² about the contact, would take up to 3.1 rad/s² off the spin, 0.94 rad/s in the 0.3 s watched; the
        // normal load falls as the log rolls off its apex and the curved support changes the rolling kinematics, so the spin with Crr 0.1
        // must end at least a third of that, 0.3 rad/s, below the spin with Crr 0.
        static double Spin(float rolling)
        {
            var scene = new LawScene(bench: false);
            scene.StaticCylinder(At(0, 1), .3f, .5f, AlongZ, new LawMaterial(0f, .1f, .6f, 0f));
            var log = scene.Cylinder(At(0, 1 + .3f + .25f + .0005f), .25f, .4f, 1f, new LawMaterial(0f, .1f, .6f, rolling), AlongZ,
                velocity: At(-.25f, 0, 0), angular: At(0, 0, 1f));
            var world = scene.Admit();
            return world.Step((int)(.3 * world.TicksPerSecond))[log].Spin;
        }
        var free = Spin(0f);
        var resisted = Spin(.1f);
        Assert.True(resisted <= free - .3, $"spin {resisted} rad/s with Crr 0.1 vs {free} rad/s with Crr 0");
    }

    [Fact]
    public void ALogPitchingOnAStandingCylindersCapIsUntouchedByRollingResistance()
    {
        // One curved side on the second collider: a log (r 0.1, half-width 0.5) lying along Z across a static standing cylinder's cap
        // (r 0.3, declared first, so the cap is the pair's first collider and the log's side its second) rests on the cap's chord, a
        // two-point line along the log's axis. Its only rolling axis is the log's own, so a pitch rocking about X is no roll: it peaks at
        // the same tilt with Crr 0.1 as with Crr 0. A row that resisted pitch would take Crr × r × m g of the m g × 0.3 gravity torque
        // about a chord end (0.1 × 0.1 / 0.3 = 3.3 %); the peaks must agree within 0.5 %, well under that effect.
        static double Peak(float rolling)
        {
            var scene = new LawScene(bench: false);
            scene.StaticCylinder(At(0, 1), .3f, .2f, null, new LawMaterial(0f, .1f, .6f, 0f));
            var log = scene.Cylinder(At(0, 1 + .2f + .1f + .0005f), .1f, .5f, 1f, new LawMaterial(0f, .1f, .6f, rolling), AlongZ,
                angular: At(2f, 0, 0));
            return PeakPitch(scene.Admit(), log, 1);
        }
        // The pair is the second-side-only case: the cap's collider precedes the log's in the compiled scene (the engine orders a pair by
        // collider slot), and the narrowphase gives every point of that pair cap material on the first side and an axis support on the
        // second.
        var probe = new LawScene(bench: false);
        var cap = probe.StaticCylinder(At(0, 1), .3f, .2f, null, new LawMaterial(0f, .1f, .6f, 0f));
        var lying = probe.Cylinder(At(0, 1 + .2f + .1f + .0005f), .1f, .5f, 1f, new LawMaterial(0f, .1f, .6f, 0f), AlongZ);
        var layout = probe.Admit().Scene.Layout;
        Assert.True(layout.GetColliderSlot(probe.ColliderOf(cap)) < layout.GetColliderSlot(probe.ColliderOf(lying)), "the cap is the first collider");
        var contacts = Contacts(Collider(ColliderShapeKind.Cylinder, At(0, 1), Quaternion.Identity, .3f, .2f),
            Collider(ColliderShapeKind.Cylinder, At(0, 1 + .2f + .1f + .0005f), AlongZ, .1f, .5f, index: 1));
        Assert.Equal(2, contacts.Count);
        Assert.All(contacts, c => Assert.True(c.SupportA == ContactSupport.Material && c.SupportB == ContactSupport.Axis,
            $"supports {c.SupportA} / {c.SupportB}"));
        var free = Peak(0f);
        var resisted = Peak(.1f);
        Assert.True(free > .002, $"the rocking lifts an end ({free} rad; {resisted} rad with Crr 0.1)");
        Assert.True(Math.Abs(resisted - free) <= .005 * free, $"peak tilt {resisted} rad with Crr 0.1 vs {free} rad with Crr 0 (within 0.5 %)");
    }

    [Fact]
    public void ABallRollingAlongALyingLogIsSlowedByRollingResistance()
    {
        // A sphere on a curved side rolls about both tangents, whatever the side's own axis: a ball (r 0.1, 1 kg) rolling along the top of
        // a static log (r 0.3, half-width 1, along Z) spins about X, across the log's axis, and is resisted. The row's bound,
        // Crr × arm × m g = 0.1 × 0.3 × 9.81 = 0.29 N·m (the larger rolling radius is the log's), against I + m r² = 0.014 kg·m² about
        // the contact, takes at least 21 rad/s² off the spin, so the 5 rad/s roll (0.5 m/s, rolling without slip) stops within 0.24 s;
        // free (Crr 0) it keeps rolling. At 0.3 s the resisted spin is under a tenth of the free one.
        static double Spin(float rolling)
        {
            var scene = new LawScene(bench: false);
            scene.StaticCylinder(At(0, 1), .3f, 1f, AlongZ, new LawMaterial(0f, .1f, .6f, 0f));
            var ball = scene.Sphere(At(0, 1 + .3f + .1f + .0005f, -.5f), .1f, 1f, new LawMaterial(0f, .1f, .6f, rolling), At(0, 0, .5f),
                At(5f, 0, 0), 0f, LawScene.Gravity);
            var world = scene.Admit();
            return world.Step((int)Math.Round(.3 * world.TicksPerSecond))[ball].Spin;
        }
        var free = Spin(0f);
        var resisted = Spin(.1f);
        Assert.True(free > 4, $"free, the ball keeps rolling ({free} rad/s; {resisted} rad/s with Crr 0.1)");
        Assert.True(resisted < .1 * free, $"spin {resisted} rad/s with Crr 0.1 vs {free} rad/s with Crr 0");
    }

    [Fact]
    public void ALogRollingAcrossACrossedLogIsSlowedByRollingResistance()
    {
        // The control for the parallel pair: the same log turned to lie along X across the static log (crossed sides, one point) rolls
        // about both tangents, so a spin about its own axis X, a roll along the static log, is resisted. The row's bound,
        // Crr × arm × m g = 0.1 × 0.3 × 9.81 = 0.29 N·m, against at most I + m r² = 0.094 kg·m² about the contact, takes at least
        // 3.1 rad/s² off the spin, so the 1 rad/s roll stops within 0.32 s; free (Crr 0) it keeps rolling. At 0.35 s, past that stop,
        // the resisted spin is under a tenth of the free one. It starts rolling without slip (centre at r ω = 0.25 m/s along +Z): spun in
        // place it would first slip to ω I / (I + m r²) = 1/3 of its spin.
        static double Spin(float rolling)
        {
            var scene = new LawScene(bench: false);
            scene.StaticCylinder(At(0, 1), .3f, .5f, AlongZ, new LawMaterial(0f, .1f, .6f, 0f));
            var log = scene.Cylinder(At(0, 1 + .3f + .25f + .0005f), .25f, .4f, 1f, new LawMaterial(0f, .1f, .6f, rolling), AboutZ(-90),
                velocity: At(0, 0, .25f), angular: At(1f, 0, 0));
            var world = scene.Admit();
            return world.Step((int)Math.Round(.35 * world.TicksPerSecond))[log].Spin;
        }
        var free = Spin(0f);
        var resisted = Spin(.1f);
        Assert.True(free > .5, $"free, the log keeps rolling ({free} rad/s; {resisted} rad/s with Crr 0.1)");
        Assert.True(resisted < .1 * free, $"spin {resisted} rad/s with Crr 0.1 vs {free} rad/s with Crr 0");
    }

    [Theory]
    [InlineData(20.0, true)]   // past atan(r/h) = 14.04°: the centre is outside the rim, it topples
    [InlineData(8.0, false)]   // inside it: it rights itself onto its cap
    public void ATallCylinderTippedPastItsRimTopplesOntoItsSideAndOtherwiseRightsItself(double degrees, bool topples)
    {
        float r = .1f, h = .4f;
        var theta = degrees * Math.PI / 180;
        var centreY = BenchY + (float)(h * Math.Cos(theta) + r * Math.Sin(theta)) + .0005f;
        var scene = new LawScene();
        var rod = scene.Cylinder(At(0, centreY), .1f, .4f, 1f, Dead, AboutZ(degrees));
        var world = scene.Admit();
        var final = world.Step(4 * world.TicksPerSecond)[rod];
        if (topples)
        {
            Assert.InRange(final.Tilt, 88f, 92f);
            Assert.InRange(final.Position.Y, BenchY + r - .001f, BenchY + r + .001f);
        }
        else
        {
            Assert.True(final.Tilt < 1f, $"tilt {final.Tilt}");
            Assert.InRange(final.Position.Y, BenchY + h - .001f, BenchY + h + .001f);
        }
    }

    // ---- stacking ----

    private static void Holds(LawWorld world, GpuBodyId body, float restY, float tolerance = .0015f, float seconds = 3f)
    {
        var maximumY = float.MinValue;
        var final = world.Step((int)(seconds * world.TicksPerSecond), (_, state) => maximumY = MathF.Max(maximumY, state[body].Position.Y))[body];
        Assert.InRange(final.Position.Y, restY - tolerance, restY + tolerance);
        Assert.True(maximumY < restY + .02f, $"never launched (max {maximumY - restY} above rest)");
        Assert.True(final.Speed < .02 && final.Spin < .05, $"rest v {final.Speed} ω {final.Spin}");
    }

    [Fact]
    public void ABoxRestsOnACylinderCap()
    {
        var h = .085f;
        var scene = new LawScene();
        scene.Cylinder(At(0, BenchY + h), .4f, .085f, 1f, Dead);
        var box = scene.Box(At(.05f, BenchY + 2 * h + .1f + .005f), At(.15f, .1f, .15f), .5f, LawMaterial.Domino);
        Holds(scene.Admit(), box, BenchY + 2 * h + .1f);
    }

    [Fact]
    public void ACylinderStandsOnItsEndAtopABox()
    {
        var h = .085f;
        var scene = new LawScene();
        scene.Box(At(0, BenchY + .2f), At(.3f, .2f, .3f), 2f, LawMaterial.Domino);
        var wheel = scene.Cylinder(At(0, BenchY + 2 * .2f + h + .005f), .25f, .085f, 1f, Dead);
        Holds(scene.Admit(), wheel, BenchY + 2 * .2f + h);
    }

    [Fact]
    public void AHorizontalCylinderIsCradledByTwoBoxEdges()
    {
        // Inner top edges at x = ±0.15, top 0.4 above the bench: the r = 0.25 drum's axis rests √(r² − 0.15²) above them.
        var top = BenchY + 2 * .2f;
        var r = .25f;
        var rest = top + MathF.Sqrt(r * r - .15f * .15f);
        var scene = new LawScene();
        scene.StaticBox(At(-.35f, BenchY + .2f), At(.2f, .2f, .5f));
        scene.StaticBox(At(.35f, BenchY + .2f), At(.2f, .2f, .5f));
        var drum = scene.Cylinder(At(0, rest + .005f), .25f, .4f, 1f, Dead, AlongZ);
        var world = scene.Admit();
        Holds(world, drum, rest);
        Assert.True(MathF.Abs(world.Step(3 * world.TicksPerSecond)[drum].Position.X) < .001f, "centred between the edges");
    }

    [Fact]
    public void ALogRestsInTheGrooveOfTwoParallelLogs()
    {
        // Static logs (r 0.2) at x = ±0.25: the top log's axis rests √(0.4² − 0.25²) above theirs, held along its whole length.
        var r = .2f;
        var below = BenchY + 1;
        var rest = below + MathF.Sqrt(4 * r * r - .25f * .25f);
        var scene = new LawScene();
        scene.StaticCylinder(At(-.25f, below), .2f, .5f, AlongZ);
        scene.StaticCylinder(At(.25f, below), .2f, .5f, AlongZ);
        var log = scene.Cylinder(At(0, rest + .005f, .2f), .2f, .5f, 1f, Dead, AlongZ);
        var world = scene.Admit();
        Holds(world, log, rest);
        var final = world.Step(3 * world.TicksPerSecond)[log];
        Assert.InRange(final.Tilt, 89.5f, 90.5f);
        Assert.True(MathF.Abs(final.Position.X) < .001f && MathF.Abs(final.Position.Z - .2f) < .001f, $"drift {final.Position}");
    }

    [Fact]
    public void ALogLiesAcrossAStandingCylindersCap()
    {
        // The log's lowest generator crosses the cap disc: a chord of two points (z = ±0.3), the axis r above the cap. Its centre at
        // z = 0.15 is inside the chord, so it holds level.
        var top = BenchY + 1 + .2f;
        var rest = top + .1f;
        var scene = new LawScene();
        scene.StaticCylinder(At(0, BenchY + 1), .3f, .2f);
        var log = scene.Cylinder(At(0, rest + .005f, .15f), .1f, .5f, 1f, Dead, AlongZ);
        var world = scene.Admit();
        Holds(world, log, rest);
        var final = world.Step(3 * world.TicksPerSecond)[log];
        Assert.InRange(final.Tilt, 89.5f, 90.5f);
        Assert.True(MathF.Abs(final.Position.Z - .15f) < .001f, $"drift {final.Position}");
    }

    [Fact]
    public void ThreeCylindersStackEndToEnd()
    {
        var h = .1f;
        var scene = new LawScene();
        scene.Cylinder(At(0, BenchY + h + .002f), .2f, .1f, .5f, Dead);
        scene.Cylinder(At(0, BenchY + 3 * h + .004f), .2f, .1f, .5f, Dead);
        var top = scene.Cylinder(At(0, BenchY + 5 * h + .006f), .2f, .1f, .5f, Dead);
        var world = scene.Admit();
        Holds(world, top, BenchY + 5 * h, .002f);
        Assert.True(world.Step(3 * world.TicksPerSecond)[top].Tilt < 1f);
    }

    // ---- pairs: a ball reflects off the true surface (frictionless, elastic) ----

    /// <summary>A ball (r 0.1, no gravity) against a static cylinder (r 0.3, half-width 0.4, axis along Z, centre at y 1), both
    /// elastic and frictionless: the outgoing velocity is v − 2 (v·n) n for the analytic surface normal n.</summary>
    private static void Reflects(Vector3 start, Vector3 velocity, Vector3 normal)
    {
        var elastic = new LawMaterial(1f, .1f, 0f, 0f);
        var scene = new LawScene(bench: false);
        scene.StaticCylinder(At(0, 1), .3f, .4f, AlongZ, elastic);
        var ball = scene.Sphere(start, .1f, 1f, elastic, velocity, default, 0f, 0f);
        var world = scene.Admit();
        var final = world.Step(world.TicksPerSecond)[ball];
        var expected = velocity - 2 * Vector3.Dot(velocity, normal) * normal;
        var angle = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(final.Velocity), Vector3.Normalize(expected)), -1f, 1f)) * 180 / MathF.PI;
        Assert.True(angle < 2f, $"outgoing {final.Velocity} vs analytic {expected} ({angle}°)");
        Assert.InRange(final.Velocity.Length(), .95f * expected.Length(), 1.02f * expected.Length());
    }

    [Fact]
    public void ABallOffTheCurvedSideReflectsRadially()
    {
        // Impact parameter 0.2 = (R + r) sin 30°: the normal is radial, (cos 30°, sin 30°, 0); the axial component is untouched.
        var normal = new Vector3(MathF.Cos(MathF.PI / 6), .5f, 0);
        Reflects(At(1.5f, 1.2f, 0), At(-3, 0, .5f), normal);
    }

    [Fact]
    public void ABallOffTheFlatEndReflectsAxially() => Reflects(At(.1f, 1.05f, 1.5f), At(.5f, 0, -3), Vector3.UnitZ);

    [Fact]
    public void ABallOffTheRimReflectsAlongTheRimNormal()
    {
        // Centre path x = r + 0.05 meets the rim circle (r, ·, h) at distance R: n = (0.05, 0, √(R² − 0.05²)) / R.
        var normal = Vector3.Normalize(new Vector3(.05f, 0, MathF.Sqrt(.01f - .0025f)));
        Reflects(At(.3f + .05f, 1, 1.5f), At(0, 0, -3), normal);
    }

    [Fact]
    public void ABallInTheBoundingBoxCornerOutsideTheTrueCylinderIsNeverTouched()
    {
        // Radial distance 0.9 (r + R) √2 > r + R: inside the box hull of the cylinder grown by R, outside the cylinder.
        float r = .3f, d = .9f * (.3f + .1f);
        var scene = new LawScene(bench: false);
        scene.StaticCylinder(At(0, 1), .3f, .4f);
        var ball = scene.Sphere(At(d, 1, d), .1f, 1f, Dead, default, default, 0f, 0f);
        var world = scene.Admit();
        var final = world.Step(world.TicksPerSecond)[ball];
        Assert.Equal(At(d, 1, d), final.Position, new Vector3Comparer(1e-6f));
        Assert.Equal(0.0, final.Speed);
        Assert.Empty(Contacts(Collider(ColliderShapeKind.Cylinder, At(0, 0), Quaternion.Identity, r, .4f),
            Collider(ColliderShapeKind.Sphere, At(d, 0, d), Quaternion.Identity, .1f, index: 1)));
        // Control: a box of the cylinder's bounds would touch it.
        Assert.NotEmpty(Contacts(Collider(ColliderShapeKind.Box, At(0, 0), Quaternion.Identity, 0, At(r, .4f, r)),
            Collider(ColliderShapeKind.Sphere, At(d, 0, d), Quaternion.Identity, .1f, index: 1)));
    }

    // ---- pairs: contact counts and gaps, through the shipped narrowphase ----

    private static SimCollider Collider(ColliderShapeKind shape, Vector3 position, Quaternion rotation, float radius = 0f, float halfY = 0f,
        Vector3? half = null, int index = 0)
    {
        var body = new SimBody
        {
            Px = position.X, Py = position.Y, Pz = position.Z, Qx = rotation.X, Qy = rotation.Y, Qz = rotation.Z, Qw = rotation.W,
            Motion = RigidMotionKind.Dynamic, Mass = 1, InvMass = 1, Principal = Quaternion.Identity, InvI = Vector3.One, Q0 = Quaternion.Identity
        };
        var extents = half ?? new Vector3(0, halfY, 0);
        var collider = new SimCollider
        {
            Index = index, Body = body, Shape = shape, Radius = radius, Hx = extents.X, Hy = shape == ColliderShapeKind.Cylinder ? halfY : extents.Y,
            Hz = extents.Z, Rq = Quaternion.Identity
        };
        WorkshopCollisionKernels.RefreshCollider(collider);
        return collider;
    }

    private static SimCollider Collider(ColliderShapeKind shape, Vector3 position, Quaternion rotation, float radius, Vector3 half, int index = 0) =>
        Collider(shape, position, rotation, radius, half.Y, half, index);

    private static List<ContactPoint> Contacts(SimCollider a, SimCollider b, float margin = .005f)
    {
        var contacts = new List<ContactPoint>();
        WorkshopCollisionKernels.GenerateManifold(a, b, margin, contacts);
        return contacts;
    }

    private static void Gaps(List<ContactPoint> contacts, int count, float gap)
    {
        Assert.Equal(count, contacts.Count);
        foreach (var contact in contacts)
            Assert.True(MathF.Abs(contact.Gap - gap) <= 1e-4f, $"gap {contact.Gap} vs analytic {gap}");
    }

    [Fact]
    public void CylinderPlaneManifoldsHaveFourCapPointsTwoSidePointsOrOneRimPoint()
    {
        var plane = Collider(ColliderShapeKind.Plane, Vector3.Zero, Quaternion.Identity, index: 1);
        Gaps(Contacts(Collider(ColliderShapeKind.Cylinder, At(0, .2f + .002f), Quaternion.Identity, .3f, .2f), plane), 4, .002f);
        var side = Contacts(Collider(ColliderShapeKind.Cylinder, At(0, .3f + .002f), AlongZ, .3f, .2f), plane);
        Gaps(side, 2, .002f);
        Assert.All(side, contact => Assert.Equal(ContactSupport.Axis, contact.SupportA));
        // Tilted 30°: the lowest rim point h sin30 + r cos30 below the centre.
        var tilted = MathF.Sin(MathF.PI / 6) * .2f + MathF.Cos(MathF.PI / 6) * .3f;
        var rim = Contacts(Collider(ColliderShapeKind.Cylinder, At(0, tilted + .002f), AboutZ(60), .3f, .2f), plane);
        Gaps(rim, 1, .002f);
        Assert.Equal(ContactSupport.Material, rim[0].SupportA);
    }

    [Fact]
    public void SphereGapsFollowTheSideTheCapAndTheRim()
    {
        var cylinder = Collider(ColliderShapeKind.Cylinder, Vector3.Zero, Quaternion.Identity, .3f, .2f);
        Gaps(Contacts(cylinder, Collider(ColliderShapeKind.Sphere, At(.3f + .1f + .002f, .1f), Quaternion.Identity, .1f, index: 1)), 1, .002f);
        Gaps(Contacts(cylinder, Collider(ColliderShapeKind.Sphere, At(.1f, .2f + .1f + .002f), Quaternion.Identity, .1f, index: 1)), 1, .002f);
        // Rim: centre at (r + 0.03, h + 0.04): distance 0.05 from the rim circle.
        Gaps(Contacts(cylinder, Collider(ColliderShapeKind.Sphere, At(.33f, .24f), Quaternion.Identity, .046f, index: 1)), 1, .004f);
        // Inside past the side: exit by the side (depth r − ρ = 0.05 < h − |y| = 0.2).
        Gaps(Contacts(cylinder, Collider(ColliderShapeKind.Sphere, At(.25f, 0), Quaternion.Identity, .1f, index: 1)), 1, -.15f);
    }

    [Fact]
    public void BoxCylinderGapsMatchTheAnalyticDistances()
    {
        var standing = Collider(ColliderShapeKind.Cylinder, Vector3.Zero, Quaternion.Identity, .3f, .2f);
        var half = At(.1f, .1f, .1f);
        // Box face on the curved side: the generator clipped to the face, two points.
        Gaps(Contacts(standing, Collider(ColliderShapeKind.Box, At(.3f + .1f + .002f, 0), Quaternion.Identity, 0, half, 1)), 2, .002f);
        // Box above the cap, inside the disc: its four vertices.
        Gaps(Contacts(standing, Collider(ColliderShapeKind.Box, At(.05f, .2f + .1f + .003f), Quaternion.Identity, 0, half, 1)), 4, .003f);
        // A vertical box edge (box turned 45° about Y) along the side: the common stretch, two points.
        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 4);
        Gaps(Contacts(standing, Collider(ColliderShapeKind.Box, At(.3f + .1f * MathF.Sqrt(2) + .002f, 0), turned, 0, half, 1)), 2, .002f);
        // A box edge across a lying cylinder's side (box turned 45° about X, edge along X over an axis along Z): one point.
        var lying = Collider(ColliderShapeKind.Cylinder, Vector3.Zero, AlongZ, .3f, .5f);
        Gaps(Contacts(lying, Collider(ColliderShapeKind.Box, At(0, .3f + .1f * MathF.Sqrt(2) + .002f), AboutX(45), 0, half, 1)), 1, .002f);
    }

    [Fact]
    public void ABoxEdgePastTheRimIsSeparatedByItsTrueRimDistance()
    {
        // A box turned 45° about Z: its bottom edge runs along Z at (r + dx, h + dy). Its true distance to the rim is √(dx² + dy²).
        var standing = Collider(ColliderShapeKind.Cylinder, Vector3.Zero, Quaternion.Identity, .3f, .2f);
        var edgeBelowCentre = .1f * MathF.Sqrt(2);
        SimCollider Box(float dx, float dy) =>
            Collider(ColliderShapeKind.Box, At(.3f + dx, .2f + dy + edgeBelowCentre), AboutZ(45), 0, At(.1f, .1f, .1f), 1);
        Assert.Empty(Contacts(standing, Box(.01f, .02f)));
        Gaps(Contacts(standing, Box(.001f, .002f)), 1, MathF.Sqrt(.000005f));
    }

    public enum DistanceFeature { Side, Cap, Rim }

    [Theory]
    [InlineData(DistanceFeature.Side, -.00001f, false)]
    [InlineData(DistanceFeature.Side, .00001f, false)]
    [InlineData(DistanceFeature.Cap, -.00001f, false)]
    [InlineData(DistanceFeature.Cap, .00001f, false)]
    [InlineData(DistanceFeature.Rim, -.00001f, false)]
    [InlineData(DistanceFeature.Rim, .00001f, false)]
    [InlineData(DistanceFeature.Side, -.00001f, true)]
    [InlineData(DistanceFeature.Side, .00001f, true)]
    [InlineData(DistanceFeature.Cap, -.00001f, true)]
    [InlineData(DistanceFeature.Cap, .00001f, true)]
    [InlineData(DistanceFeature.Rim, -.00001f, true)]
    [InlineData(DistanceFeature.Rim, .00001f, true)]
    public void TinyCylinderFeatureGapsProduceThePhysicalReaction(DistanceFeature feature, float gap, bool transformed)
    {
        var turn = transformed ? new Quaternion(.5f, .5f, .5f, .5f) : Quaternion.Identity;
        var offset = transformed ? new Vector3(1, -1, .5f) : Vector3.Zero;
        var diagonal = gap / MathF.Sqrt(2);
        var centre = feature switch
        {
            DistanceFeature.Side => new Vector3(.31f + gap, 0, 0),
            DistanceFeature.Cap => new Vector3(.05f, .21f + gap, 0),
            DistanceFeature.Rim => new Vector3(.3f + diagonal, .2f + diagonal + .01f * MathF.Sqrt(2), 0),
            _ => throw new ArgumentOutOfRangeException(nameof(feature))
        };
        var outward = feature switch
        {
            DistanceFeature.Side => Vector3.UnitX,
            DistanceFeature.Cap => Vector3.UnitY,
            DistanceFeature.Rim => Vector3.Normalize(new Vector3(1, 1, 0)),
            _ => throw new ArgumentOutOfRangeException(nameof(feature))
        };
        outward = Vector3.Transform(outward, turn);
        var scene = new LawScene(false);
        scene.StaticCylinder(offset, .3f, .2f, turn, new(0, .1f, 0, 0));
        var rotation = Quaternion.Multiply(turn, feature == DistanceFeature.Rim ? AboutZ(45) : Quaternion.Identity);
        var id = scene.Box(offset + Vector3.Transform(centre, turn), new(.01f), 1,
            new(0, .1f, 0, 0), rotation, -.1f * outward, gravity: 0);
        var world = scene.Admit(SimulationCadence.Hz240);
        var initial = world.Initial(id);
        var end = world.Step(1)[id];
        var impulse = end.Velocity - initial.Velocity;
        Assert.True(Vector3.Dot(impulse, outward) > .001f, $"missing surface reaction: {feature}, {gap}, {end}");
        // A rim's overlapping normal cone spans radial and cap normals; both
        // project by 1/sqrt(2) onto the diagonal. Side/cap normals are unique.
        var directionBound = feature == DistanceFeature.Rim ? .6f : .98f;
        Assert.True(Vector3.Dot(Vector3.Normalize(impulse), outward) > directionBound);
        Assert.InRange(Vector3.Dot(end.Position - initial.Position, outward), -.0005f, .0005f);
        var inertia = 2 * .01 * .01 / 3;
        Assert.True(.5 * end.Speed * end.Speed + .5 * inertia * end.Spin * end.Spin <= .005 + SlopEnergy(1));
        if (feature != DistanceFeature.Rim)
            Assert.InRange(end.Spin, 0, .01); // centred side/cap reaction has no torque
    }

    [Fact]
    public void CylinderPairsGiveTwoPointsWhenParallelOneWhenCrossedAndFourCapOnCap()
    {
        var a = Collider(ColliderShapeKind.Cylinder, Vector3.Zero, AlongZ, .3f, .5f);
        var parallel = Contacts(a, Collider(ColliderShapeKind.Cylinder, At(.6f + .002f, 0), AlongZ, .3f, .4f, index: 1));
        Gaps(parallel, 2, .002f);
        Assert.All(parallel, contact => Assert.True(contact.SupportA == ContactSupport.Axis && contact.SupportB == ContactSupport.Axis));
        var crossed = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2);
        Gaps(Contacts(a, Collider(ColliderShapeKind.Cylinder, At(0, .5f + .002f), crossed, .2f, .5f, index: 1)), 1, .002f);
        var lower = Collider(ColliderShapeKind.Cylinder, Vector3.Zero, Quaternion.Identity, .2f, .1f);
        var capOnCap = Contacts(lower, Collider(ColliderShapeKind.Cylinder, At(0, .2f + .002f), Quaternion.Identity, .2f, .1f, index: 1));
        Gaps(capOnCap, 4, .002f);
        Assert.All(capOnCap, contact => Assert.Equal(ContactSupport.Material, contact.SupportA));
        // A cap on a side: the generator's chord across the disc, two points.
        Gaps(Contacts(lower, Collider(ColliderShapeKind.Cylinder, At(0, .1f + .15f + .002f), AlongZ, .15f, .5f, index: 1)), 2, .002f);
        // Separated beyond the margin: nothing.
        Assert.Empty(Contacts(a, Collider(ColliderShapeKind.Cylinder, At(.6f + .02f, 0), AlongZ, .3f, .4f, index: 1)));
    }

    /// <summary>Every axis-support point of <paramref name="contacts"/> whose manifold a rolling row projects through (not a sphere's,
    /// whose row rolls about both tangents, and not two skewed curved sides', which do too), with its |n·U1| against its own cylinder's
    /// axis.</summary>
    private static IEnumerable<(ContactPoint Point, float Alignment)> ProjectedAxisSupports(List<ContactPoint> contacts)
    {
        if (contacts.Count == 0) yield break;
        var c = contacts[0];
        if (c.ColA.Shape == ColliderShapeKind.Sphere || c.ColB.Shape == ColliderShapeKind.Sphere) yield break;
        bool curvedA = contacts.Any(p => p.SupportA == ContactSupport.Axis), curvedB = contacts.Any(p => p.SupportB == ContactSupport.Axis);
        if (curvedA && curvedB && MathF.Abs(Vector3.Dot(c.ColA.U1, c.ColB.U1)) < WorkshopCollisionKernels.LineAlignment) yield break;
        foreach (var p in contacts)
        {
            if (p.SupportA == ContactSupport.Axis) yield return (p, MathF.Abs(Vector3.Dot(p.Normal, p.ColA.U1)));
            if (p.SupportB == ContactSupport.Axis) yield return (p, MathF.Abs(Vector3.Dot(p.Normal, p.ColB.U1)));
        }
    }

    [Fact]
    public void EveryAxisSupportPointARollingRowProjectsThroughIsWithinTheSideTolerance()
    {
        // The rolling row projects a one-axis manifold's axis through an axis-support point's normal. That keeps at least √(1 − 0.199²)
        // = 0.98 of one side's axis (and at least 0.976 of two parallel sides' bisector, which is within 1° of each axis) only if every
        // such normal is within the side tolerance of its own cylinder's axis: |n·U1| ≤ SideAlignment (0.199). f32 slack: the dot of two
        // unit f32 vectors rounds by a few 2^-24, so 1e-6. The named sites (a side on the plane, a box face and a parallel box edge on a
        // side, parallel sides, a cap's chord on a side), then 2000 seeded poses: a cylinder 2 mm into to 10 mm above the plane, and at
        // random offsets (within ±0.7 m) from a box and from another cylinder, where only touching poses emit points.
        const float slack = 1e-6f;
        var failures = new List<string>();
        var checkedPoints = 0;
        int Check(string label, SimCollider a, SimCollider b)
        {
            var count = 0;
            foreach (var (p, alignment) in ProjectedAxisSupports(Contacts(a, b, .01f)))
            {
                count++;
                if (alignment > WorkshopCollisionKernels.SideAlignment + slack)
                    failures.Add(FormattableString.Invariant($"{label}: feature {p.Feature:x} |n·U1| {alignment}"));
            }
            checkedPoints += count;
            return count;
        }
        var plane = Collider(ColliderShapeKind.Plane, Vector3.Zero, Quaternion.Identity, index: 1);
        var half = At(.1f, .1f, .1f);
        var sites = new[]
        {
            Check("side on plane", Collider(ColliderShapeKind.Cylinder, At(0, .3f + .002f), AlongZ, .3f, .2f), plane),
            Check("box face on side", Collider(ColliderShapeKind.Cylinder, Vector3.Zero, Quaternion.Identity, .3f, .2f),
                Collider(ColliderShapeKind.Box, At(.3f + .1f + .002f, 0), Quaternion.Identity, 0, half, 1)),
            Check("box edge along side", Collider(ColliderShapeKind.Cylinder, Vector3.Zero, Quaternion.Identity, .3f, .2f),
                Collider(ColliderShapeKind.Box, At(.3f + .1f * MathF.Sqrt(2) + .002f, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 4), 0,
                    half, 1)),
            Check("parallel sides", Collider(ColliderShapeKind.Cylinder, Vector3.Zero, AlongZ, .3f, .5f),
                Collider(ColliderShapeKind.Cylinder, At(.6f + .002f, 0), AlongZ, .3f, .4f, index: 1)),
            Check("cap chord on side", Collider(ColliderShapeKind.Cylinder, Vector3.Zero, Quaternion.Identity, .2f, .1f),
                Collider(ColliderShapeKind.Cylinder, At(0, .1f + .15f + .002f), AlongZ, .15f, .5f, index: 1)),
        };
        Assert.All(sites, count => Assert.True(count > 0, "every named site emits an axis-support point"));
        var rng = new Random(DriftSeed + 20);
        for (var i = 0; i < 2000; i++)
        {
            var q = RandomRotation(rng);
            float r = .1f + .3f * (float)rng.NextDouble(), h = .05f + .5f * (float)rng.NextDouble();
            var lift = (float)(rng.NextDouble() * .012 - .002);
            Check(FormattableString.Invariant($"plane #{i}"), Collider(ColliderShapeKind.Cylinder, At(0, Lowest(q, r, h) + lift), q, r, h), plane);
            var offset = new Vector3((float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f) * 1.4f;
            Check(FormattableString.Invariant($"box #{i}"), Collider(ColliderShapeKind.Cylinder, offset, q, r, h),
                Collider(ColliderShapeKind.Box, Vector3.Zero, RandomRotation(rng), 0, At(.3f, .2f, .25f), 1));
            var qb = rng.NextDouble() < .5 ? q : RandomRotation(rng);
            Check(FormattableString.Invariant($"cylinder #{i}"), Collider(ColliderShapeKind.Cylinder, Vector3.Zero, q, r, h),
                Collider(ColliderShapeKind.Cylinder, offset, qb, .25f, .3f, index: 1));
        }
        Assert.True(failures.Count == 0, FormattableString.Invariant($"{failures.Count} of {checkedPoints} points:") + Environment.NewLine +
            string.Join(Environment.NewLine, failures.Take(20)));
        TestContext.Current.TestOutputHelper?.WriteLine(FormattableString.Invariant($"{checkedPoints} axis-support points checked"));
    }

    // ---- review F1: the cap on the plane at any azimuth (the true deepest rim point) ----

    private static Quaternion About(Vector3 axis, double degrees) =>
        Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), (float)(degrees * Math.PI / 180));

    /// <summary>A tilt of <paramref name="degrees"/> that moves the axis toward the horizontal azimuth (0 = toward U0, a cap point of
    /// the square; 45 = between two of them).</summary>
    private static Quaternion Tipped(double degrees, double azimuth) =>
        About(Vector3.Cross(Vector3.UnitY, new((float)Math.Cos(azimuth * Math.PI / 180), 0, (float)Math.Sin(azimuth * Math.PI / 180))), degrees);

    /// <summary>The true lowest point of a cylinder below its centre: h |a_y| + r √(1 − a_y²).</summary>
    private static float Lowest(Quaternion rotation, float r, float h)
    {
        var t = MathF.Abs(Vector3.Transform(Vector3.UnitY, rotation).Y);
        return h * t + r * MathF.Sqrt(MathF.Max(0f, 1f - t * t));
    }

    /// <summary>Kinetic plus potential energy (J) of a mass-m cylinder from its admitted principal moments.</summary>
    private static double Energy(LawBody b, float m, float r, float h)
    {
        double ix = m * (r * r / 4 + h * h / 3), iy = m * r * r / 2;
        var w = Vector3.Transform(b.Angular, Quaternion.Inverse(b.Rotation));
        return .5 * m * Squared(b.Velocity) + .5 * (ix * w.X * w.X + iy * w.Y * w.Y + ix * w.Z * w.Z) + m * G * (b.Position.Y - BenchY);
    }

    private static double Squared(Vector3 v) => (double)v.X * v.X + (double)v.Y * v.Y + (double)v.Z * v.Z;

    /// <summary>The energy a tick may add: lifting the body through the slop band, s_slop = 0.2 mm (Physics Core §5.5), m g × 0.2 mm,
    /// 1.96 mJ for 1 kg. Failure: a phantom contact depth, such as a cap rim misread, pushed out at the 0.15 m/s push cap (Physics Core
    /// §7, Push-Out Speed) lifts the body v_push × the tick, 1.25 mm at 120 Hz (0.63 mm at 240 Hz), → m g × 1.25 mm = 12.3 mJ per kg in
    /// that tick (6.1 mJ at 240 Hz); with gravity off, a push speed kept → ½ m v_push² = 11.3 mJ per kg (the tumbling cap-rim defect
    /// measured up to 22.8 mJ in a tick, review-10-1-solid-cylinder.md F4); correct: no gain beyond the slop band. 1.96 mJ per kg is
    /// inside half the smallest of these, 3.1 mJ. A box's own position correction stays far below it.</summary>
    private static double SlopEnergy(float m) => m * G * 2e-4;

    private static (float Tilt, double Transient, double Resting, double Rise) Release(float radius, float halfWidth, double degrees,
        double azimuth, int seconds = 4, SimulationCadence cadence = SimulationCadence.Hz120)
    {
        var q = Tipped(degrees, azimuth);
        float r = radius, h = halfWidth;
        var scene = new LawScene();
        var body = scene.Cylinder(At(0, BenchY + Lowest(q, r, h) + .0005f), radius, halfWidth, 1f, Dead, q);
        var world = scene.Admit(cadence);
        double transient = 0, rise = 0;
        double? previous = null;
        var final = world.Step(seconds * world.TicksPerSecond, (_, state) =>
        {
            var b = state[body];
            transient = Math.Max(transient, BenchY - (b.Position.Y - Lowest(b.Rotation, r, h)));
            var e = Energy(b, 1f, r, h);
            if (previous is { } p) rise = Math.Max(rise, e - p);
            previous = e;
        })[body];
        return (final.Tilt, transient, BenchY - (final.Position.Y - Lowest(final.Rotation, r, h)), rise);
    }

    /// <summary>The time by which a solid rod (radius r, half-height h) released from rest on its rim, tilted <paramref name="degrees"/>
    /// below the rim angle α = atan(r/h) with its lowest point 0.5 mm up, must be upright within 1° for good: the retained deadline
    /// from the inelastic rigid rocking model (Housner). This idealization does not bound individual finite soft-contact impacts. Per kg, with d = √(r² + h²):
    /// <list type="bullet">
    /// <item>Between impacts it is an inverted pendulum about one rim point: I = r²/4 + h²/3 + d² (0.22583 for r 0.1, h 0.4), rate
    /// p = √(g d / I) (4.232 /s); from rest at tilt θ it reaches the impact (upright) after acosh(α / (α − θ)) / p.</item>
    /// <item>At the impact on the opposite rim point, angular momentum about that point is kept (e = 0, the old pivot released):
    /// ω₂/ω₁ = (4h²/3 − 3r²/4) / (4h²/3 + 5r²/4) = 0.91144, so a perfectly inelastic impact keeps 0.8307 of the energy.</item>
    /// <item>The deadline model includes one substep h_s = 1/480 s of ideal old-pivot support and gravity, m g r h_s = 2.04e-3
    /// of angular momentum. Actual soft-contact transitions can span several substeps; their energy is checked separately.</item>
    /// <item>Each rebound peak follows from the kept energy, cos(α − θ') − cos α = retention × (cos(α − θ) − cos α); a rebound takes twice
    /// the fall time. T is the time of the impact after which every peak stays under 1°; the 0.5 mm lift adds
    /// √(2 · 0.0005 / g) before the first impact. No extra time margin is added.</item>
    /// </list></summary>
    private static double InelasticRockingSettleSeconds(double r, double h, double degrees)
    {
        const double lift = .0005;
        double g = G, d = Math.Sqrt(r * r + h * h), alpha = Math.Atan2(r, h);
        var pivot = r * r / 4 + h * h / 3 + d * d;
        var p = Math.Sqrt(g * d / pivot);
        var kept = (4 * h * h / 3 - 3 * r * r / 4) / (4 * h * h / 3 + 5 * r * r / 4);
        var allowance = g * r * (1.0 / 480); // one substep, h_s = 1/480 s (Physics Core §4, 480 Hz substeps)
        double Fall(double tilt) => Math.Acosh(alpha / (alpha - tilt)) / p;
        double Energy(double tilt) => Math.Cos(alpha - tilt) - Math.Cos(alpha);
        var theta = degrees * Math.PI / 180;
        if (!(theta > 0 && theta < alpha))
            throw new ArgumentOutOfRangeException(nameof(degrees), degrees, $"the model rocks only from a tilt in (0, {alpha * 180 / Math.PI}°)");
        var t = Math.Sqrt(2 * lift / g) + Fall(theta);
        while (true)
        {
            var omega = Math.Sqrt(2 * g * d * Energy(theta) / pivot);
            var retention = Math.Pow(kept + allowance / (pivot * omega), 2);
            if (retention >= 1) throw new InvalidOperationException($"the rocking model keeps all its energy at {theta} rad: no settle time");
            theta = alpha - Math.Acos(retention * Energy(theta) + Math.Cos(alpha));
            if (theta < Math.PI / 180) return t;
            t += 2 * Fall(theta);
        }
    }

    /// <summary>Releases the rod as <see cref="Release"/> does and runs it a second past <paramref name="settle"/>: its peak tilt over the
    /// whole run, and its largest tilt from the settle time on.</summary>
    private static (float Peak, float AfterSettle) Rock(float radius, float halfWidth, double degrees, double azimuth, double settle,
        SimulationCadence cadence)
    {
        var q = Tipped(degrees, azimuth);
        var scene = new LawScene();
        var body = scene.Cylinder(At(0, BenchY + Lowest(q, radius, halfWidth) + .0005f), radius, halfWidth, 1f, Dead, q);
        var world = scene.Admit(cadence);
        var tps = world.TicksPerSecond;
        var from = (int)Math.Ceiling(settle * tps);
        float peak = world.Initial(body).Tilt, after = 0f;
        world.Step(from + tps, (tick, state) =>
        {
            var tilt = state[body].Tilt;
            peak = MathF.Max(peak, tilt);
            if (tick >= from) after = MathF.Max(after, tilt);
        });
        return (peak, after);
    }

    /// <summary>Each signed-axis crossing is bracketed by release/rebound turning observations.
    /// Compare full kinetic plus gravitational energy, so finite sampling retains its kinetic remainder.
    /// Exact-zero samples retain the previous nonzero side. Every crossing is checked, including
    /// sub-degree rebounds and the terminal segment; no energy ratio or amplitude exclusion is used.</summary>
    [Theory]
    [InlineData(10.5, 0.0, SimulationCadence.Hz60)]
    [InlineData(10.5, 0.0, SimulationCadence.Hz120)]
    [InlineData(10.5, 0.0, SimulationCadence.Hz240)]
    [InlineData(10.5, 22.5, SimulationCadence.Hz60)]
    [InlineData(10.5, 22.5, SimulationCadence.Hz120)]
    [InlineData(10.5, 22.5, SimulationCadence.Hz240)]
    [InlineData(10.5, 45.0, SimulationCadence.Hz60)]
    [InlineData(10.5, 45.0, SimulationCadence.Hz120)]
    [InlineData(10.5, 45.0, SimulationCadence.Hz240)]
    [InlineData(12.5, 0.0, SimulationCadence.Hz60)]
    [InlineData(12.5, 0.0, SimulationCadence.Hz120)]
    [InlineData(12.5, 0.0, SimulationCadence.Hz240)]
    [InlineData(12.5, 22.5, SimulationCadence.Hz60)]
    [InlineData(12.5, 22.5, SimulationCadence.Hz120)]
    [InlineData(12.5, 22.5, SimulationCadence.Hz240)]
    [InlineData(12.5, 45.0, SimulationCadence.Hz60)]
    [InlineData(12.5, 45.0, SimulationCadence.Hz120)]
    [InlineData(12.5, 45.0, SimulationCadence.Hz240)]
    public void EveryRodRimImpactDoesNotIncreaseMechanicalEnergy(double degrees, double azimuth, SimulationCadence cadence)
    {
        const float r = .1f, h = .4f;
        var q = Tipped(degrees, azimuth);
        var direction = new Vector3((float)Math.Cos(azimuth * Math.PI / 180), 0f,
            (float)Math.Sin(azimuth * Math.PI / 180));
        var scene = new LawScene();
        var id = scene.Cylinder(At(0, BenchY + Lowest(q, r, h) + .0005f), r, h, 1f, Dead, q);
        var world = scene.Admit(cadence);
        double SignedTilt(LawBody body)
        {
            var axis = MeasuredRodAxis(body);
            return Math.Atan2(axis.X * direction.X + axis.Z * direction.Z, axis.Y);
        }
        var previousBody = world.Initial(id);
        var previousTilt = SignedTilt(previousBody);
        var side = Math.Sign(previousTilt);
        var incoming = MeasuredRodEnergy(previousBody, r, h);
        var rising = false;
        var crossed = false;
        var impacts = 0;
        var largeImpacts = 0;
        var smallImpacts = 0;
        var settle = InelasticRockingSettleSeconds(r, h, degrees);
        var deadlineTick = (int)Math.Ceiling(settle * world.TicksPerSecond);
        var rim = Math.Atan2(r, h);

        void CheckEnergy(LawBody body, int tick)
        {
            var outgoing = MeasuredRodEnergy(body, r, h);
            var allowance = incoming.Uncertainty + outgoing.Uncertainty;
            Assert.True(outgoing.Value <= incoming.Value + allowance,
                $"tick {tick}, impact {impacts + 1}: energy {incoming.Value:R} -> {outgoing.Value:R} J, measurement allowance {allowance:R} J");
            incoming = outgoing;
        }
        void CompleteImpact(LawBody body, double tilt, int tick)
        {
            CheckEnergy(body, tick);
            impacts++;
            if (Math.Abs(tilt) < Math.PI / 180) smallImpacts++; else largeImpacts++;
            crossed = false;
        }

        world.Step(deadlineTick + world.TicksPerSecond, (tick, state) =>
        {
            var body = state[id];
            Assert.True(body.Finite, $"tick {tick}: finite rod state");
            var axis = MeasuredRodAxis(body);
            var fullTilt = Math.Atan2(Math.Sqrt(axis.X * axis.X + axis.Z * axis.Z), axis.Y);
            Assert.True(fullTilt < rim, $"tick {tick}: rod crossed its rim at {fullTilt:R} rad");
            if (tick >= deadlineTick)
                Assert.True(fullTilt < Math.PI / 180, $"tick {tick}: tilt {fullTilt:R} rad after deadline {settle:R} s");

            var tilt = SignedTilt(body);
            var nextSide = Math.Sign(tilt);
            if (nextSide != 0 && nextSide != side)
            {
                // If sampled crossings are closer than a resolved turning observation,
                // close the previous crossing at the last sample instead of dropping it.
                if (crossed) CompleteImpact(previousBody, previousTilt, tick - 1);
                crossed = true;
                side = nextSide;
            }
            var nowRising = Math.Abs(tilt) > Math.Abs(previousTilt);
            if (rising && !nowRising && crossed)
                CompleteImpact(previousBody, previousTilt, tick - 1);
            rising = nowRising;
            previousTilt = tilt;
            previousBody = body;
        });
        // Includes a final impact with no later resolved rebound and the final resting segment.
        if (crossed) CompleteImpact(previousBody, previousTilt, deadlineTick + world.TicksPerSecond);
        else CheckEnergy(previousBody, deadlineTick + world.TicksPerSecond);
        Assert.True(largeImpacts >= 3, "The release must produce successive resolved opposite-rim impacts.");
        Assert.True(smallImpacts > 0, "The observed sequence must include a sub-degree impact, not stop at the rest target.");
        TestContext.Current.TestOutputHelper?.WriteLine($"impacts {impacts}, below one degree {smallImpacts}; deadline {settle:R} s");
    }

    private static (double X, double Y, double Z) MeasuredRodAxis(LawBody body)
    {
        double x = body.Rotation.X, y = body.Rotation.Y, z = body.Rotation.Z, w = body.Rotation.W;
        var norm = Math.Sqrt(x * x + y * y + z * z + w * w);
        const double u = 1.0 / 16777216;
        Assert.InRange(norm, 1 - 4 * u, 1 + 4 * u);
        x /= norm; y /= norm; z /= norm; w /= norm;
        return (2 * (x * y - w * z), 1 - 2 * (x * x + z * z), 2 * (y * z + w * x));
    }

    /// <summary>Joules per declared 1 kg, relative to an upright COM on the bench.
    /// One ULP per stored position/velocity lane bounds its representation uncertainty.
    /// For q components in [-1,1], errors <=u give ||dq||<=2u; normalizing at ||q||>=1-4u
    /// and rotating a unit vector gives axis error <=8u/(1-4u) <9u.
    /// Quadratic kinetic errors use |v|*dv+dv²/2 and Imax*(|w|*dw+dw²/2).
    /// Six f32 relative roundings bound declared inertia compilation (the existing inertia oracle).
    /// All analysis is double; no additional simulation tolerance or fitted joule floor is used.</summary>
    private static (double Value, double Uncertainty) MeasuredRodEnergy(LawBody body, float radius, float halfHeight)
    {
        const double u = 1.0 / 16777216;
        double r = radius, h = halfHeight;
        var ix = r * r / 4 + h * h / 3;
        var iy = r * r / 2;
        var axis = MeasuredRodAxis(body);
        var speed = Math.Sqrt(Squared(body.Velocity));
        var spin = Math.Sqrt(Squared(body.Angular));
        var axialSpin = axis.X * body.Angular.X + axis.Y * body.Angular.Y + axis.Z * body.Angular.Z;
        var kinetic = .5 * Squared(body.Velocity) + .5 * ix * Squared(body.Angular) +
            .5 * (iy - ix) * axialSpin * axialSpin;
        double Spacing(float value) => Math.Max((double)MathF.BitIncrement(value) - value,
            (double)value - MathF.BitDecrement(value));
        double VectorError(Vector3 v) => Math.Sqrt(Math.Pow(Spacing(v.X), 2) +
            Math.Pow(Spacing(v.Y), 2) + Math.Pow(Spacing(v.Z), 2));
        var dv = VectorError(body.Velocity);
        var dw = VectorError(body.Angular);
        var axisSpinError = 9 * u * spin;
        var uncertainty = G * Spacing(body.Position.Y) + speed * dv + .5 * dv * dv +
            Math.Max(ix, iy) * (spin * dw + .5 * dw * dw) +
            Math.Abs(iy - ix) * (Math.Abs(axialSpin) * axisSpinError + .5 * axisSpinError * axisSpinError) +
            .5 * (6 * u * Math.Max(ix, iy)) * spin * spin;
        var energy = kinetic + G * ((double)body.Position.Y - BenchY - h);
        Assert.True(double.IsFinite(energy) && double.IsFinite(uncertainty));
        return (energy, uncertainty);
    }

    [Theory]
    [InlineData(0.0, SimulationCadence.Hz60)]
    [InlineData(0.0, SimulationCadence.Hz120)]
    [InlineData(0.0, SimulationCadence.Hz240)]
    [InlineData(22.5, SimulationCadence.Hz60)]
    [InlineData(22.5, SimulationCadence.Hz120)]
    [InlineData(22.5, SimulationCadence.Hz240)]
    [InlineData(45.0, SimulationCadence.Hz60)]
    [InlineData(45.0, SimulationCadence.Hz120)]
    [InlineData(45.0, SimulationCadence.Hz240)]
    public void ARodRightsItselfBelowAtanROverHAndTopplesAboveItAtEveryAzimuth(double azimuth, SimulationCadence cadence)
    {
        // r 0.1, h 0.4: the centre passes over the rim at atan(r/h) = 14.04°, whatever the tilt's direction. Below it the rod rocks rim to
        // rim but never passes over the rim (its peak tilt over the run stays below 14.04°), and it is upright within 1° from the
        // inelastic rigid rocking settle time (InelasticRockingSettleSeconds) to a second after it. Above it, it topples onto its side.
        float r = .1f, h = .4f;
        var rim = (float)(Math.Atan2(r, h) * 180 / Math.PI);
        foreach (var degrees in new[] { 10.5, 12.5 })
        {
            var settle = InelasticRockingSettleSeconds(r, h, degrees);
            var (peak, after) = Rock(r, h, degrees, azimuth, settle, cadence);
            Assert.True(peak < rim, $"{degrees}°: peak tilt {peak}° reaches the rim at {rim}°");
            Assert.True(after < 1f, $"{degrees}°: tilt {after}° after the {settle:F2} s settle time");
        }
        Assert.InRange(Release(.1f, .4f, 15.5, azimuth, cadence: cadence).Tilt, 88f, 92f);
    }

    [Theory]
    [InlineData(.4f, .085f)]   // the Pulley wheel
    [InlineData(.22f, .51f)]   // the Lever fulcrum post
    [InlineData(.25f, .25f)]
    public void ATiltedCapLandsOnItsTrueLowestRimPointWithoutSinkingOrGainingEnergy(float radius, float halfWidth)
    {
        // Every tilt rights itself onto the cap (atan(r/h) > 20° for each). The envelope: transient penetration ≤ 5 % of the smaller
        // extent, resting ≤ 0.5 mm, and no tick gains more than the slop energy.
        var extent = 2 * MathF.Min(radius, halfWidth);
        foreach (var azimuth in new[] { 0.0, 45.0 })
            foreach (var degrees in new[] { 5.0, 11.0, 20.0 })
            {
                var (tilt, transient, resting, rise) = Release(radius, halfWidth, degrees, azimuth);
                var at = $"az {azimuth} tilt {degrees}";
                Assert.True(tilt < 1f, $"{at}: rests on its cap (tilt {tilt})");
                Assert.True(transient <= .05 * extent, $"{at}: transient penetration {transient * 1000} mm");
                Assert.True(resting <= .0005, $"{at}: resting penetration {resting * 1000} mm");
                Assert.True(rise <= SlopEnergy(1f), $"{at}: a tick gained {rise * 1000} mJ");
            }
    }

    [Theory]
    [InlineData(SimulationCadence.Hz60, 0f)]
    [InlineData(SimulationCadence.Hz60, .5f)]
    [InlineData(SimulationCadence.Hz120, 0f)]
    [InlineData(SimulationCadence.Hz120, .5f)]
    [InlineData(SimulationCadence.Hz240, 0f)]
    [InlineData(SimulationCadence.Hz240, .5f)]
    public void ADeepOffCentreRimRecoversWithinTheEnergyEnvelopeAtEveryCadence(SimulationCadence cadence, float friction)
    {
        const float r = .25f, h = .25f, depth = .007f;
        const double degrees = 5;
        var rotation = AboutZ(degrees);
        var scene = new LawScene();
        var body = scene.Cylinder(At(0f, BenchY + Lowest(rotation, r, h) - depth),
            r, h, 1f, Dead with { Friction = friction }, rotation);
        var world = scene.Admit(cadence);
        // Initially the lowest rim has horizontal lever r*cos(5)-h*sin(5)=.22726 m;
        // the opposite rim is 2*r*sin(5)=43.58 mm higher, beyond the 4 mm margin.
        // Settle: a finite 1 s stall guard for the recovery (at the 0.15 m/s push cap, §7 Push-Out Speed, the 7 mm closes in
        // 0.047 s at the earliest), then the independent inelastic rocking settle model, then one second holding the resting envelope.
        var settle = 1.0 + InelasticRockingSettleSeconds(r, h, degrees);
        var settleTick = (int)Math.Ceiling(settle * world.TicksPerSecond);
        // Physics Core §7 Island Energy (IslandEnergyEnvelope): the rim starts in contact, so its reference is the admitted state, and its
        // sink H(t₀) is §7's own sink, the shortest lift of the cylinder alone that brings its deepest point to the bench: the 7 mm.
        static double Sample(LawBody b) => G * Math.Max(0f, BenchY - (b.Position.Y - Lowest(b.Rotation, r, h)));
        WorkshopPhysicsEngine engine = null!;
        var initial = world.Initial(body);
        List<IslandEnergyEnvelope.Sample> samples = [new(Energy(initial, 1f, r, h), Sample(initial), 0, IslandEnergyEnvelope.Still(initial))];
        var quarterPenetration = (double)depth;
        var final = world.Step(settleTick + world.TicksPerSecond, (tick, state) =>
        {
            var current = state[body];
            var penetration = BenchY - (current.Position.Y - Lowest(current.Rotation, r, h));
            samples.Add(new(Energy(current, 1f, r, h), Sample(current), IslandEnergyEnvelope.BodiesInContact(engine),
                IslandEnergyEnvelope.Still(current)));
            // Failure: the rim not held, sinking toward the 0.25 m extent; correct: no deeper than its 7 mm start; bound 25 mm (5 % of
            // the smaller extent).
            Assert.True(penetration <= .05f * (2 * MathF.Min(r, h)),
                $"tick {tick}: transient penetration {penetration}");
            if (tick == world.TicksPerSecond / 4) quarterPenetration = penetration;
            if (tick >= settleTick)
            {
                Assert.InRange(penetration, -.0002f, .0005f);
                Assert.True(current.Tilt < 1f, $"tick {tick}: tilt {current.Tilt}");
                Assert.True(current.Speed < .002 && current.Spin < .01, $"tick {tick}: the recovered rim must remain at rest.");
            }
        }, prepare: e => engine = e)[body];
        IslandEnergyEnvelope.Assert(IslandEnergyEnvelope.Read(samples, 0, 1, 1.0 / world.TicksPerSecond), 1, $"{cadence} μ {friction}");
        Assert.True(quarterPenetration <= depth - .001f, "The off-centre contact must recover at least 1 mm in .25 s.");
        Assert.True(final.Speed < .002 && final.Spin < .01, "The recovered rim must settle.");
    }

    [Fact]
    public void ANearUprightCapWithinTheMarginAlwaysHasItsDeepestContact()
    {
        var plane = Collider(ColliderShapeKind.Plane, Vector3.Zero, Quaternion.Identity, index: 1);
        foreach (var (radius, halfWidth) in new[] { (.4f, .085f), (.22f, .51f) })
            foreach (var azimuth in new[] { 0.0, 30.0, 45.0 })
                foreach (var degrees in new[] { 2.0, 5.0, 8.0, 11.4 })
                {
                    var q = Tipped(degrees, azimuth);
                    var contacts = Contacts(Collider(ColliderShapeKind.Cylinder, At(0, Lowest(q, radius, halfWidth) + .001f), q, radius, halfWidth), plane);
                    Assert.NotEmpty(contacts);
                    var nearest = contacts.Min(contact => contact.Gap);
                    Assert.True(MathF.Abs(nearest - .001f) <= 1e-4f, $"r {radius} az {azimuth} tilt {degrees}: nearest gap {nearest}");
                }
    }

    [Fact]
    public void ANearUprightCapOverABoxOrACapHasItsDeepestContact()
    {
        // The cap regime against a box face and against another cap: with the true lowest rim point 1 mm above the partner's top, the
        // nearest contact is that 1 mm at every azimuth (eight fixed samples alone miss it between samples).
        var box = Collider(ColliderShapeKind.Box, At(0, -.5f), Quaternion.Identity, 0f, At(2, .5f, 2), 1);
        var drum = Collider(ColliderShapeKind.Cylinder, At(0, -.5f), Quaternion.Identity, 1.5f, .5f, index: 1);
        foreach (var partner in new[] { box, drum })
            foreach (var azimuth in new[] { 0.0, 22.5, 30.0, 45.0 })
                foreach (var degrees in new[] { 2.0, 6.0, 11.0 })
                {
                    var q = Tipped(degrees, azimuth);
                    var wheel = Collider(ColliderShapeKind.Cylinder, At(0, Lowest(q, .4f, .085f) + .001f), q, .4f, .085f);
                    var contacts = Contacts(wheel, partner);
                    Assert.NotEmpty(contacts);
                    var nearest = contacts.Min(contact => contact.Gap);
                    Assert.True(MathF.Abs(nearest - .001f) <= 1e-4f, $"{partner.Shape} az {azimuth} tilt {degrees}: nearest gap {nearest}");
                }
    }

    [Fact]
    public void RandomDropsGainNoMoreEnergyThanABoxAndTheSlop()
    {
        var rng = new Random(11);
        double cylinder = 0, box = 0;
        for (var drop = 0; drop < 30; drop++)
        {
            var q = Quaternion.Normalize(new((float)(rng.NextDouble() * 2 - 1), (float)(rng.NextDouble() * 2 - 1),
                (float)(rng.NextDouble() * 2 - 1), (float)(rng.NextDouble() * 2 - 1)));
            {
                var scene = new LawScene();
                var body = scene.Cylinder(At(0, BenchY + .6f), .2f, .15f, 1f, Dead, q);
                var world = scene.Admit();
                double? previous = null;
                world.Step(3 * world.TicksPerSecond, (_, state) =>
                {
                    var e = Energy(state[body], 1f, .2f, .15f);
                    if (previous is { } p) cylinder = Math.Max(cylinder, e - p);
                    previous = e;
                });
            }
            {
                var scene = new LawScene();
                var body = scene.Box(At(0, BenchY + .6f), At(.2f, .15f, .2f), 1f, Dead, q);
                var world = scene.Admit();
                double hx = .2f, hy = .15f, hz = .2f;
                double? previous = null;
                world.Step(3 * world.TicksPerSecond, (_, state) =>
                {
                    var b = state[body];
                    var w = Vector3.Transform(b.Angular, Quaternion.Inverse(b.Rotation));
                    var e = .5 * Squared(b.Velocity) + .5 * ((hy * hy + hz * hz) / 3 * w.X * w.X + (hx * hx + hz * hz) / 3 * w.Y * w.Y +
                        (hx * hx + hy * hy) / 3 * w.Z * w.Z) + G * (b.Position.Y - BenchY);
                    if (previous is { } p) box = Math.Max(box, e - p);
                    previous = e;
                });
            }
        }
        Assert.True(cylinder <= box + SlopEnergy(1f), $"worst tick gain: cylinder {cylinder * 1000} mJ, box {box * 1000} mJ");
    }

    // ---- review F2: gaps against an exact separation oracle ----

    private readonly record struct D3(double X, double Y, double Z)
    {
        public static D3 Of(Vector3 v) => new(v.X, v.Y, v.Z);
        public static D3 operator +(D3 a, D3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static D3 operator -(D3 a, D3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static D3 operator *(double s, D3 a) => new(s * a.X, s * a.Y, s * a.Z);
        public double Dot(D3 b) => X * b.X + Y * b.Y + Z * b.Z;
        public double Length => Math.Sqrt(Dot(this));
    }

    /// <summary>The nearest point of a shipped collider's true solid to p (double precision, in its own f32 frame): a cylinder clamps
    /// its axial and radial coordinates, a box its three local coordinates, a sphere its radius.</summary>
    private static D3 Project(SimCollider c, D3 p)
    {
        var centre = D3.Of(c.Position);
        var d = p - centre;
        switch (c.Shape)
        {
            case ColliderShapeKind.Cylinder:
            {
                var axis = D3.Of(c.U1);
                var y = d.Dot(axis);
                var radial = d - y * axis;
                var rho = radial.Length;
                return centre + Math.Clamp(y, -c.Hy, c.Hy) * axis + (rho > c.Radius ? c.Radius / rho : 1) * radial;
            }
            case ColliderShapeKind.Box:
                return centre + Math.Clamp(d.Dot(D3.Of(c.U0)), -c.Hx, c.Hx) * D3.Of(c.U0) +
                    Math.Clamp(d.Dot(D3.Of(c.U1)), -c.Hy, c.Hy) * D3.Of(c.U1) + Math.Clamp(d.Dot(D3.Of(c.U2)), -c.Hz, c.Hz) * D3.Of(c.U2);
            case ColliderShapeKind.Sphere:
                return d.Length > c.Radius ? centre + (c.Radius / d.Length) * d : p;
            default:
                throw new ArgumentOutOfRangeException(nameof(c), c.Shape, "No projection.");
        }
    }

    /// <summary>The exact distance between two separated convex solids by alternating closed-form projections (von Neumann): the
    /// iterates converge to a closest pair and their distance only falls, run to a 1e-11 m step in double precision. It shares no code
    /// or method with the narrowphase.</summary>
    private static double Distance(SimCollider a, SimCollider b, double below = 0)
    {
        var x = D3.Of(a.Position);
        var y = Project(b, x);
        for (var iteration = 0; iteration < 200000; iteration++)
        {
            var nextX = Project(a, y);
            var nextY = Project(b, nextX);
            var moved = (nextX - x).Length + (nextY - y).Length;
            x = nextX; y = nextY;
            // The distance only falls, so once it is under `below` the caller's question (is it above?) is answered.
            if (moved < 1e-11 || (x - y).Length < below) break;
        }
        return (x - y).Length;
    }

    [Fact]
    public void TheDistanceOracleIsExactOnAnalyticPairs()
    {
        // Controls with closed forms: a sphere to the solid cylinder (max(|y| − h, 0) with max(ρ − r, 0), less R), and two parallel
        // coaxial cylinders end to end and side by side.
        var rng = new Random(5);
        for (var i = 0; i < 40; i++)
        {
            var q = RandomRotation(rng);
            var cylinder = Collider(ColliderShapeKind.Cylinder, Vector3.Zero, q, .3f, .2f);
            var centre = new Vector3((float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f) * 1.6f;
            var d = D3.Of(centre);
            var y = d.Dot(D3.Of(cylinder.U1));
            var rho = Math.Sqrt(Math.Max(0, d.Dot(d) - y * y));
            double dy = Math.Abs(y) - .2f, dr = rho - .3f;
            var analytic = Math.Sqrt(Math.Pow(Math.Max(dy, 0), 2) + Math.Pow(Math.Max(dr, 0), 2)) - .1;
            if (analytic <= .001) continue;
            var oracle = Distance(cylinder, Collider(ColliderShapeKind.Sphere, centre, Quaternion.Identity, .1f, index: 1));
            Assert.True(Math.Abs(oracle - analytic) < 1e-7, $"oracle {oracle} vs analytic {analytic}");
        }
        var a = Collider(ColliderShapeKind.Cylinder, Vector3.Zero, AlongZ, .3f, .2f);
        Assert.True(Math.Abs(Distance(a, Collider(ColliderShapeKind.Cylinder, At(0, 0, .45f), AlongZ, .2f, .2f, index: 1)) - .05) < 1e-7);
        Assert.True(Math.Abs(Distance(a, Collider(ColliderShapeKind.Cylinder, At(.6f, 0, .1f), AlongZ, .2f, .2f, index: 1)) - .1) < 1e-6);
    }

    private static string Millimetres(List<ContactPoint> contacts) =>
        string.Join(", ", contacts.Select(c => (c.Gap * 1000).ToString("F3", System.Globalization.CultureInfo.InvariantCulture)));

    private static Quaternion RandomRotation(Random rng) => Quaternion.Normalize(new((float)(rng.NextDouble() * 2 - 1),
        (float)(rng.NextDouble() * 2 - 1), (float)(rng.NextDouble() * 2 - 1), (float)(rng.NextDouble() * 2 - 1)));

    /// <summary>The partner's centre along <paramref name="direction"/> at which the true separation is <paramref name="target"/>
    /// (bisection on the oracle), and the separation actually reached at that f32 pose.</summary>
    private static (SimCollider Partner, double Exact) Place(SimCollider fixedCylinder, Func<Vector3, SimCollider> partner, Vector3 direction,
        double target)
    {
        float lo = 0f, hi = 1.5f;
        for (var step = 0; step < 20; step++)
        {
            var mid = .5f * (lo + hi);
            var partnerAt = partner(direction * mid);
            // Overlapping solids converge to a common point (distance 0), never above the target.
            if (Distance(fixedCylinder, partnerAt, target) > target) hi = mid; else lo = mid;
        }
        var placed = partner(direction * hi);
        return (placed, Distance(fixedCylinder, placed));
    }

    /// <summary>Seeded random poses at true separations of 1 mm and 3 mm (inside the 5 mm margin), half of them aimed at a rim: every
    /// contact's gap is within 0.5 mm of the exact separation and never negative; at 20 mm there is no contact.</summary>
    private static void GapsMatchTheOracle(bool cylinderPartner, int seed)
    {
        var rng = new Random(seed);
        var failures = new List<string>();
        for (var pose = 0; pose < 200; pose++)
        {
            var a = Collider(ColliderShapeKind.Cylinder, Vector3.Zero, RandomRotation(rng), .3f, .2f);
            var qb = RandomRotation(rng);
            SimCollider Partner(Vector3 at) => cylinderPartner
                ? Collider(ColliderShapeKind.Cylinder, at, qb, .2f, .35f, index: 1)
                : Collider(ColliderShapeKind.Box, at, qb, 0f, At(.25f, .1f, .15f), 1);
            Vector3 direction;
            if (pose % 2 == 0)
                direction = Vector3.Normalize(new((float)(rng.NextDouble() * 2 - 1), (float)(rng.NextDouble() * 2 - 1), (float)(rng.NextDouble() * 2 - 1)));
            else
            {
                // Aimed past a rim: from the centre through a random rim point of a random cap.
                var angle = rng.NextDouble() * 2 * Math.PI;
                var rim = (rng.Next(2) == 0 ? 1 : -1) * a.Hy * a.U1 + a.Radius * ((float)Math.Cos(angle) * a.U0 + (float)Math.Sin(angle) * a.U2);
                direction = Vector3.Normalize(rim);
            }
            foreach (var target in new[] { .001, .003 })
            {
                var (partner, exact) = Place(a, Partner, direction, target);
                var contacts = Contacts(a, partner);
                if (contacts.Count == 0) { failures.Add($"pose {pose} at {exact * 1000:F3} mm: no contact"); continue; }
                var nearest = contacts.Min(contact => contact.Gap);
                if (Math.Abs(nearest - exact) > .0005 || contacts.Any(contact => contact.Gap < 0f || contact.Gap < exact - .0005))
                    failures.Add($"pose {pose} at {exact * 1000:F3} mm: gaps {Millimetres(contacts)} mm");
            }
            var (far, farExact) = Place(a, Partner, direction, .02);
            if (Contacts(a, far).Count != 0) failures.Add($"pose {pose} at {farExact * 1000:F3} mm: contact beyond the margin");
        }
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void CylinderBoxGapsMatchTheExactSeparation() => GapsMatchTheOracle(false, 37);

    [Fact]
    public void CylinderCylinderGapsMatchTheExactSeparation() => GapsMatchTheOracle(true, 31);

    [Fact]
    public void ThinDiscsCrossingRimToRimGapsMatchTheExactSeparation()
    {
        // Two coins (r 0.3, half-width 0.01) at random orientations, aimed rim at rim: the case no closed-form axis reaches.
        var rng = new Random(43);
        var failures = new List<string>();
        for (var pose = 0; pose < 100; pose++)
        {
            var a = Collider(ColliderShapeKind.Cylinder, Vector3.Zero, RandomRotation(rng), .3f, .01f);
            var qb = RandomRotation(rng);
            SimCollider Partner(Vector3 at) => Collider(ColliderShapeKind.Cylinder, at, qb, .3f, .01f, index: 1);
            var angle = rng.NextDouble() * 2 * Math.PI;
            var direction = Vector3.Normalize((float)Math.Cos(angle) * a.U0 + (float)Math.Sin(angle) * a.U2 + .3f * a.U1);
            var (partner, exact) = Place(a, Partner, direction, .002);
            var contacts = Contacts(a, partner);
            if (contacts.Count == 0 || Math.Abs(contacts.Min(c => c.Gap) - exact) > .0005 || contacts.Any(c => c.Gap < 0f))
                failures.Add($"pose {pose} at {exact * 1000:F3} mm: gaps {Millimetres(contacts)} mm");
        }
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MotionlessPartnersApartStayApartInTheEngine(bool cylinderPartner)
    {
        // A static cylinder and a weightless motionless dynamic partner ≥ 2 mm away (true separation at the admitted pose): no contact
        // that does not exist may push it.
        var rng = new Random(cylinderPartner ? 31 : 37);
        var centre = At(0, 1);
        var pushed = new List<string>();
        for (var pose = 0; pose < 100; pose++)
        {
            var qa = RandomRotation(rng);
            var qb = RandomRotation(rng);
            var direction = Vector3.Normalize(new((float)(rng.NextDouble() * 2 - 1), (float)(rng.NextDouble() * 2 - 1), (float)(rng.NextDouble() * 2 - 1)));
            var a = Collider(ColliderShapeKind.Cylinder, centre, qa, .3f, .2f);
            SimCollider Partner(Vector3 offset) => cylinderPartner
                ? Collider(ColliderShapeKind.Cylinder, centre + offset, qb, .2f, .35f, index: 1)
                : Collider(ColliderShapeKind.Box, centre + offset, qb, 0f, At(.25f, .1f, .15f), 1);
            var (placed, _) = Place(a, Partner, direction, .003);
            var scene = new LawScene(bench: false);
            scene.StaticCylinder(centre, .3f, .2f, qa, Dead);
            var body = cylinderPartner
                ? scene.Cylinder(placed.Position, .2f, .35f, 1f, Dead, qb, gravity: 0f)
                : scene.Box(placed.Position, At(.25f, .1f, .15f), 1f, Dead, qb, gravity: 0f);
            var world = scene.Admit();
            var initial = world.Initial(body);
            var admitted = Distance(a, cylinderPartner
                ? Collider(ColliderShapeKind.Cylinder, initial.Position, initial.Rotation, .2f, .35f, index: 1)
                : Collider(ColliderShapeKind.Box, initial.Position, initial.Rotation, 0f, At(.25f, .1f, .15f), 1));
            Assert.True(admitted >= .002, $"pose {pose}: admitted separation {admitted * 1000} mm");
            var final = world.Step(60)[body];
            var moved = (final.Position - initial.Position).Length();
            if (final.Speed > 1e-3 || moved > 1e-4) pushed.Add($"pose {pose} ({admitted * 1000:F2} mm apart): speed {final.Speed}, moved {moved * 1000} mm");
        }
        Assert.True(pushed.Count == 0, string.Join(Environment.NewLine, pushed));
    }

    // ---- review F3: the end faces add no rolling resistance ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACylinderOnItsCapIsUntouchedByRollingResistanceWhileOnItsSideItIsResisted(bool rocked)
    {
        // Coordinator decision: caps and rims do not roll, so their manifolds add no rolling row. A cylinder sliding or rocking on its
        // cap follows bit for bit the same path whatever its Crr; on its side the same Crr changes the roll.
        static (Vector3, Quaternion, Vector3, Vector3) Pose(LawBody b) => (b.Position, b.Rotation, b.Velocity, b.Angular);
        (Vector3, Quaternion, Vector3, Vector3) Upright(float rolling)
        {
            var scene = new LawScene();
            var h = .15f;
            var body = scene.Cylinder(At(0, BenchY + h + .0005f), .2f, .15f, 1f, new LawMaterial(0f, .1f, .5f, rolling),
                velocity: rocked ? default : At(1, 0, 0), angular: rocked ? At(0, 0, 1.5f) : default);
            var world = scene.Admit();
            return Pose(world.Step(2 * world.TicksPerSecond)[body]);
        }
        var still = Upright(0f);
        Assert.Equal(still, Upright(.1f));
        Assert.NotEqual(Quaternion.Identity, still.Item2);

        (Vector3, Quaternion, Vector3, Vector3) Lying(float rolling)
        {
            var scene = new LawScene();
            var r = .2f;
            var body = scene.Cylinder(At(0, BenchY + r), .2f, .15f, 1f, new LawMaterial(0f, .1f, .5f, rolling), AlongZ,
                velocity: At(1, 0, 0), angular: At(0, 0, -1 / r));
            var world = scene.Admit();
            return Pose(world.Step(2 * world.TicksPerSecond)[body]);
        }
        Assert.True(Lying(.1f).Item3.X < Lying(0f).Item3.X - .1f, "on its side the same Crr slows the roll");
    }

    // ---- tunnelling ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACylinderAtSixtyFourMetresPerSecondNeverPassesAOneCentimetreWall(bool endOn)
    {
        var scene = new LawScene(bench: false);
        scene.StaticBox(At(0, 1), At(.005f, 1, 1));
        var rotation = endOn ? AboutZ(-90) : AlongZ;
        var drum = scene.Cylinder(At(-3, 1), .2f, .2f, 1f, new LawMaterial(.5f, .1f, .5f, 0f), rotation, velocity: At(64, 0, 0), gravity: 0f);
        var world = scene.Admit();
        var nearFace = -.005f - .2f;
        var maximumX = float.MinValue;
        world.Step(world.TicksPerSecond, (_, state) => maximumX = MathF.Max(maximumX, state[drum].Position.X));
        Assert.True(maximumX < nearFace + .01f, $"reached x {maximumX}, the wall's near face is at {nearFace}");
    }

    [Fact]
    public void ABallAtSixtyFourMetresPerSecondNeverPassesAStaticCylinder()
    {
        var scene = new LawScene(bench: false);
        scene.StaticCylinder(At(0, 1), .1f, .5f, AlongZ);
        var ball = scene.Sphere(At(-3, 1), .1f, 1f, new LawMaterial(.5f, .1f, .5f, 0f), At(64, 0, 0), default, 0f, 0f);
        var world = scene.Admit();
        var maximumX = float.MinValue;
        world.Step(world.TicksPerSecond, (_, state) => maximumX = MathF.Max(maximumX, state[ball].Position.X));
        // Failure: tunnelling → the centre flies on to x ≈ −3 + 64 = +61 m in the second; correct: stopped at the cylinder's near face,
        // x ≤ −0.2 m (centre one ball radius short of the 0.1 m cylinder); 1 cm bound.
        Assert.True(maximumX < -.2f + .01f, $"reached x {maximumX}");
    }

    // ---- determinism, Reset and the native save/load equivalent ----

    private static (byte[] Source, byte[] Candidate, PhysicsTickInputs Inputs) Start(LawWorld world)
    {
        var source = (byte[])world.Admitted.Clone();
        return (source, new byte[source.Length],
            new PhysicsTickInputs(SupplyRoutes.Enables(world.Scene), SupplyRoutes.Open(world.Scene))
                { DriveTarget = PhysicsGpuAbi.ReadDriveTargets(source).TargetSpeeds(), DriveStores = SupplyRoutes.NoStores(world.Scene) });
    }

    private static List<byte[]> Run(LawWorld world, int ticks)
    {
        var engine = new WorkshopPhysicsEngine();
        var (source, candidate, inputs) = Start(world);
        var interactions = PhysicsInteractionSnapshot.Empty;
        var frames = new List<byte[]>(ticks);
        for (var tick = 0; tick < ticks; tick++)
        {
            interactions = engine.Advance(source, candidate, inputs, interactions);
            (source, candidate) = (candidate, source);
            frames.Add((byte[])source.Clone());
        }
        return frames;
    }

    /// <summary>The mixed scene's launch bounds (m/s and rad/s), each halfway from the scene's own maximum to its clamp: its 17.6 J
    /// above rest on its lightest body, the 0.5 kg box, and on the box's least moment of inertia, 0.5 kg × (0.1² + 0.15²) m² ÷ 3 =
    /// 0.0054 kg·m².</summary>
    private static readonly double MixedLaunchSpeed = (Math.Sqrt(2 * 17.6 / .5) + 64) / 2,
        MixedLaunchSpin = (Math.Sqrt(2 * 17.6 / (.5 * (.1 * .1 + .15 * .15) / 3)) + 128) / 2;

    private static LawScene Mixed()
    {
        var scene = new LawScene();
        scene.Cylinder(At(-1, BenchY + .25f), .25f, .3f, 1f, new LawMaterial(0f, .1f, .6f, .05f), AlongZ, velocity: At(1, 0, 0));
        var h = .085f;
        scene.Cylinder(At(1, BenchY + h + .05f), .4f, .085f, 1f, Dead);
        scene.Box(At(1, BenchY + 2 * h + .2f), At(.15f, .1f, .15f), .5f, LawMaterial.Domino);
        scene.StaticCylinder(At(0, BenchY + .5f, 2), .3f, .4f, AlongZ);
        scene.Ball(LawBall.Basketball, At(0, BenchY + 1.5f, 2));
        scene.Cylinder(At(-2, BenchY + .6f, -1), .2f, .4f, 1f, Dead, AboutZ(30));
        return scene;
    }

    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz120)]
    [InlineData(SimulationCadence.Hz240)]
    public void AMixedSceneDescendsRotatesAndStaysSupported(SimulationCadence cadence)
    {
        // A Reset re-admits the construction into a fresh engine, so one Run covers a run after Reset too.
        var world = Mixed().Admit(cadence);
        var frames = Run(world, 600);
        foreach (var body in world.Scene.Bodies)
        {
            var initial = world.Initial(body.Id);
            var states = frames.Select(frame => LawState.Read(world.Scene, frame, body.Id)).ToArray();
            // The launch bounds (failure excluded: a launch, a body thrown toward the engine's 64 m/s or 128 rad/s clamp). The scene
            // holds 17.6 J above its rest: the rolling cylinder's 0.5 J, the flat cylinder's 0.05 m drop (0.49 J), the box's 0.27 m on
            // it (0.5 kg, 1.32 J), the ball's 1.16 m (11.38 J) and the tilted cylinder's 0.4 m (3.92 J). Contacts only take energy out,
            // so no body moves faster than √(2 × 17.6 J ÷ 0.5 kg) = 8.4 m/s, the lightest body's, nor spins faster than
            // √(2 × 17.6 J ÷ 0.0054 kg·m²) = 81 rad/s about the box's least axis, the scene's least moment of inertia. Each bound sits
            // halfway from that maximum to its clamp.
            Assert.All(states, state => Assert.True(state.Finite && state.Speed <= MixedLaunchSpeed && state.Spin <= MixedLaunchSpin,
                $"body {body.Id.Value}: {state.Speed} m/s, {state.Spin} rad/s beyond the {MixedLaunchSpeed:F1} m/s or {MixedLaunchSpin:F1} rad/s launch bound"));
            if (body.Motion == RigidMotionKind.Static) Assert.All(states, state => Assert.Equal(initial, state));
            else
            {
                Assert.True(states[^1].Position.Y >= BenchY - .01f, "the body remains above the bench");
                if (initial.Position.Y > BenchY + .5f)
                    Assert.Contains(states, state => state.Position.Y < initial.Position.Y - .01f);
                if (initial.Speed > .5f)
                {
                    Assert.Contains(states, state => state.Position.X > initial.Position.X + .05f);
                    Assert.Contains(states, state => MathF.Abs(Quaternion.Dot(initial.Rotation, state.Rotation)) < .999f);
                }
            }
        }
    }

    [Fact]
    public void TheAdmittedCylinderRecordCarriesItsShapeAndExactF32Lanes()
    {
        var scene = new LawScene();
        var drum = scene.Cylinder(At(0, BenchY + .3f), .3f, .1f, 1f, Dead, AlongZ);
        var world = scene.Admit();
        var record = world.Admitted.AsSpan(world.Scene.Layout.GetColliderOffset(scene.ColliderOf(drum)));
        Assert.Equal((uint)ColliderShapeKind.Cylinder, BinaryPrimitives.ReadUInt32LittleEndian(record[PhysicsGpuAbi.ColliderShapeOffset..]));
        // The declared radius 0.3 and half-width 0.1 need a full f32 significand: the record holds their exact f32 bits.
        uint Lane(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(world.Admitted.AsSpan(
            world.Scene.Layout.GetColliderOffset(scene.ColliderOf(drum)) + offset));
        Assert.Equal(BitConverter.SingleToUInt32Bits(.3f), Lane(PhysicsGpuAbi.ColliderRadiusOffset));
        Assert.Equal(0u, Lane(PhysicsGpuAbi.ColliderHalfExtentsOffset));
        Assert.Equal(BitConverter.SingleToUInt32Bits(.1f), Lane(PhysicsGpuAbi.ColliderHalfExtentsOffset + 4));
        Assert.Equal(0u, Lane(PhysicsGpuAbi.ColliderHalfExtentsOffset + 8));
    }

    private sealed class Vector3Comparer(float tolerance) : IEqualityComparer<Vector3>
    {
        public bool Equals(Vector3 a, Vector3 b) => Vector3.Distance(a, b) <= tolerance;
        public int GetHashCode(Vector3 value) => 0;
    }

    // ---- review F4 and N5: dynamic contact energy and overlap depth, on the reviewer's own poses ----
    // The certified oracle is the reviewer's (round 2, evidence-10-1-review/round2/probes): an upper bound from alternating
    // projections and a lower bound from the exact support-function separation along the primal direction, refined locally.

    private static double SupportOf(SimCollider c, D3 u)
    {
        var p = D3.Of(c.Position);
        if (c.Shape == ColliderShapeKind.Cylinder)
        {
            var t = Math.Abs(u.Dot(D3.Of(c.U1)));
            return p.Dot(u) + c.Hy * t + c.Radius * Math.Sqrt(Math.Max(0, 1 - t * t));
        }
        return p.Dot(u) + c.Hx * Math.Abs(u.Dot(D3.Of(c.U0))) + c.Hy * Math.Abs(u.Dot(D3.Of(c.U1))) + c.Hz * Math.Abs(u.Dot(D3.Of(c.U2)));
    }

    /// <summary>A certified lower bound on the separation of two solids (positive only when they are certainly apart).</summary>
    private static double CertifiedLower(SimCollider a, SimCollider b)
    {
        double Sep(D3 u) => -SupportOf(b, (-1) * u) - SupportOf(a, u);
        D3 pa = Project(a, D3.Of(b.Position)), pb = Project(b, pa);
        double upper = (pa - pb).Length, lower = double.NegativeInfinity;
        for (var round = 0; round < 40; round++)
        {
            for (var i = 0; i < 5000; i++) { pa = Project(a, pb); pb = Project(b, pa); }
            upper = (pa - pb).Length;
            if (upper < 1e-9) return double.NegativeInfinity;
            lower = Math.Max(lower, Sep((1 / upper) * (pb - pa)));
            if (upper - lower <= 1e-5) return lower;
        }
        var u = (1 / upper) * (pb - pa);
        var rng = new Random(3);
        for (var step = .01; step > 1e-10;)
        {
            var improved = false;
            for (var k = 0; k < 30; k++)
            {
                var v = u + step * new D3(rng.NextDouble() * 2 - 1, rng.NextDouble() * 2 - 1, rng.NextDouble() * 2 - 1);
                v = (1 / v.Length) * v;
                var s = Sep(v);
                if (s > lower) { lower = s; u = v; improved = true; }
            }
            if (!improved) step *= .5;
        }
        return lower;
    }

    /// <summary>The smallest distance along <paramref name="dir"/> at which B is certified apart from A (bisection over [0, 3]).</summary>
    private static float CertifiedTouch(SimCollider a, Func<Vector3, SimCollider> b, Vector3 centre, Vector3 dir)
    {
        float lo = 0f, hi = 3f;
        for (var step = 0; step < 30; step++)
        {
            var mid = .5f * (lo + hi);
            if (CertifiedLower(a, b(centre + dir * mid)) > 0) hi = mid; else lo = mid;
        }
        return hi;
    }

    private static double BoxEnergy(LawBody b, float m, Vector3 half)
    {
        var w = Vector3.Transform(b.Angular, Quaternion.Inverse(b.Rotation));
        double x = half.X, y = half.Y, z = half.Z;
        return .5 * m * Squared(b.Velocity) + .5 * m * ((y * y + z * z) / 3 * w.X * w.X + (x * x + z * z) / 3 * w.Y * w.Y +
            (x * x + y * y) / 3 * w.Z * w.Z) + m * G * b.Position.Y;
    }

    /// <summary>The reviewer's C6: a 1 kg box resting 0.3 mm into a static partner (A, cylinder or box) on top of it, the pose turned so
    /// the A→B direction is up, under normal gravity for 2 s. Returns the worst per-tick rise of the box's energy.</summary>
    private static double TumbleRise(bool cylinderBelow, int seed, int pose)
    {
        var centre = At(0, 1);
        var rng = new Random(seed);
        Quaternion qa = default, qb = default;
        var dir = Vector3.Zero;
        for (var i = 0; i <= pose; i++)
        {
            qa = RandomRotation(rng); qb = RandomRotation(rng);
            dir = Vector3.Normalize(new((float)(rng.NextDouble() * 2 - 1), (float)(rng.NextDouble() * 2 - 1), (float)(rng.NextDouble() * 2 - 1)));
        }
        var axis = Vector3.Cross(dir, Vector3.UnitY);
        var angle = MathF.Acos(Math.Clamp(Vector3.Dot(dir, Vector3.UnitY), -1f, 1f));
        var turn = axis.Length() < 1e-6f ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), angle);
        qa = Quaternion.Normalize(turn * qa); qb = Quaternion.Normalize(turn * qb);
        var half = At(.25f, .1f, .15f);
        var a = cylinderBelow ? Collider(ColliderShapeKind.Cylinder, centre, qa, .3f, .2f)
            : Collider(ColliderShapeKind.Box, centre, qa, 0f, At(.3f, .2f, .3f), 0);
        var touch = CertifiedTouch(a, at => Collider(ColliderShapeKind.Box, at, qb, 0f, half, 1), centre, Vector3.UnitY);
        var scene = new LawScene(bench: false);
        if (cylinderBelow) scene.StaticCylinder(centre, .3f, .2f, qa, Dead); else scene.StaticBox(centre, At(.3f, .2f, .3f), qa, Dead);
        var body = scene.Box(centre + Vector3.UnitY * (touch - 2e-4f - .0003f), At(.25f, .1f, .15f), 1f, Dead, qb);
        var world = scene.Admit();
        double rise = 0;
        double? previous = null;
        world.Step(2 * world.TicksPerSecond, (_, state) =>
        {
            var e = BoxEnergy(state[body], 1f, half);
            if (previous is { } p) rise = Math.Max(rise, e - p);
            previous = e;
        });
        return rise;
    }

    [Fact]
    public void ACylinderTumblingOverACapRimGainsNoMoreThanTheSlopEnergy()
    {
        // The C6 construction with a dynamic cylinder (r 0.2, half-width 0.15) on the static cylinder, seed 402 poses 0–20.
        var results = new List<string>();
        for (var pose = 0; pose < 21; pose++)
        {
            var centre = At(0, 1);
            var rng = new Random(402);
            Quaternion qa = default, qb = default;
            var dir = Vector3.Zero;
            for (var i = 0; i <= pose; i++)
            {
                qa = RandomRotation(rng); qb = RandomRotation(rng);
                dir = Vector3.Normalize(new((float)(rng.NextDouble() * 2 - 1), (float)(rng.NextDouble() * 2 - 1), (float)(rng.NextDouble() * 2 - 1)));
            }
            var axis = Vector3.Cross(dir, Vector3.UnitY);
            var turn = axis.Length() < 1e-6f ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(Math.Clamp(Vector3.Dot(dir, Vector3.UnitY), -1f, 1f)));
            qa = Quaternion.Normalize(turn * qa); qb = Quaternion.Normalize(turn * qb);
            var a = Collider(ColliderShapeKind.Cylinder, centre, qa, .3f, .2f);
            var touch = CertifiedTouch(a, at => Collider(ColliderShapeKind.Cylinder, at, qb, .2f, .15f, index: 1), centre, Vector3.UnitY);
            var scene = new LawScene(bench: false);
            scene.StaticCylinder(centre, .3f, .2f, qa, Dead);
            var body = scene.Cylinder(centre + Vector3.UnitY * (touch - 2e-4f - .0003f), .2f, .15f, 1f, Dead, qb);
            var world = scene.Admit();
            double rise = 0; double? previous = null;
            world.Step(2 * world.TicksPerSecond, (_, state) =>
            {
                var e = Energy(state[body], 1f, .2f, .15f);
                if (previous is { } p) rise = Math.Max(rise, e - p);
                previous = e;
            });
            if (rise > SlopEnergy(1f)) results.Add($"pose {pose}: worst tick gain {rise * 1000:F3} mJ");
        }
        Assert.True(results.Count == 0, string.Join(Environment.NewLine, results));
    }

    [Fact]
    public void ABoxTumblingOverACapRimGainsNoMoreEnergyThanOverABox()
    {
        // The reviewer's three spiking poses (seed 402: 2, 4, 135) against the box–box control poses (seed 401: 0–19).
        var control = Enumerable.Range(0, 20).Max(pose => TumbleRise(false, 401, pose));
        var bound = control + SlopEnergy(1f);
        foreach (var pose in new[] { 2, 4, 135 })
        {
            var rise = TumbleRise(true, 402, pose);
            Assert.True(rise <= bound, $"pose {pose}: worst tick gain {rise * 1000:F3} mJ, bound {bound * 1000:F3} mJ (control {control * 1000:F3})");
        }
    }

    /// <summary>The reviewer's C4: B placed δ back from a certified touch t* (certified apart at t*), so its true minimum-translation depth
    /// is at most δ; no kernel point may claim more than that by over 0.5 mm.</summary>
    private static List<string> OverlapOverestimates(bool cylinderPartner, int seed, int poses)
    {
        var rng = new Random(seed);
        var centre = At(0, 1);
        var inputs = new (Quaternion A, Quaternion B, Vector3 Direction)[poses];
        for (var pose = 0; pose < poses; pose++)
        {
            var qa = RandomRotation(rng); var qb = RandomRotation(rng);
            var dir = Vector3.Normalize(new((float)(rng.NextDouble() * 2 - 1), (float)(rng.NextDouble() * 2 - 1), (float)(rng.NextDouble() * 2 - 1)));
            inputs[pose] = (qa, qb, dir);
        }
        var depths = new[] { .0003f, .002f, .005f };
        var results = new List<string>[poses];
        Parallel.For(0, poses, new ParallelOptions { MaxDegreeOfParallelism = 2 }, pose =>
        {
            var (qa, qb, dir) = inputs[pose];
            var failures = new List<string>();
            try
            {
                var a = Collider(ColliderShapeKind.Cylinder, centre, qa, .3f, .2f);
                SimCollider B(Vector3 at) => cylinderPartner ? Collider(ColliderShapeKind.Cylinder, at, qb, .2f, .35f, index: 1)
                    : Collider(ColliderShapeKind.Box, at, qb, 0f, At(.25f, .1f, .15f), 1);
                // Place by a rough projection distance (2000 alternating projections, an upper bound), then advance until the touch is
                // certified apart: any certified t* bounds the depth.
                static double Rough(SimCollider x, SimCollider y)
                {
                    D3 px = Project(x, D3.Of(y.Position)), py = Project(y, px);
                    for (var i = 0; i < 2000; i++) { px = Project(x, py); py = Project(y, px); }
                    return (px - py).Length;
                }
                float lo = 0f, hi = 3f;
                for (var step = 0; step < 24; step++)
                {
                    var mid = .5f * (lo + hi);
                    if (Rough(a, B(centre + dir * mid)) > 1e-5) hi = mid; else lo = mid;
                }
                // 0.2 mm out, where the dual bounds converge quickly (the reviewer's C4 keeps the same 0.2 mm slack).
                hi += 2e-4f;
                while (CertifiedLower(a, B(centre + dir * hi)) <= 0) hi += 1e-4f;
                var touch = hi;
                foreach (var depth in depths)
                {
                    var contacts = Contacts(a, B(centre + dir * (touch - depth)));
                    if (contacts.Count == 0) { failures.Add($"seed {seed}, pose {pose}, qa {qa}, qb {qb}, direction {dir} at {depth * 1000} mm: no contact"); continue; }
                    var excess = -contacts.Min(c => c.Gap) - depth;
                    if (excess > .0005) failures.Add($"seed {seed}, pose {pose}, qa {qa}, qb {qb}, direction {dir} at {depth * 1000} mm: kernel {excess * 1000:F2} mm deeper than the certified bound");
                }
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or ArithmeticException
                or IndexOutOfRangeException or KeyNotFoundException or Xunit.Sdk.XunitException)
            {
                failures.Add($"seed {seed}, pose {pose}, qa {qa}, qb {qb}, direction {dir}: {error}");
            }
            results[pose] = failures;
        });
        return [.. results.SelectMany(failures => failures)];
    }

    [Theory]
    [InlineData(false, 7002)]
    [InlineData(true, 7001)]
    public void ARimAimedWalkThroughTouchKeepsTheGapContinuousAndNeverPositiveWhileOverlapping(bool cylinderPartner, int seed)
    {
        // Review N9: B walks along a rim-aimed direction from 1 mm apart (certified touch t*) to 1.6 mm overlapping in 0.05 mm steps. The
        // reported gap may not jump by more than 0.5 mm between steps, nor read positive by more than 0.5 mm while overlapping.
        var rng = new Random(seed);
        var centre = At(0, 1);
        var inputs = new (Quaternion A, Quaternion B, Vector3 Direction)[60];
        for (var pose = 0; pose < inputs.Length; pose++)
        {
            var qa = RandomRotation(rng); var qb = RandomRotation(rng);
            var a = Collider(ColliderShapeKind.Cylinder, centre, qa, .3f, .2f);
            var angle = rng.NextDouble() * 2 * Math.PI;
            var rim = (rng.NextDouble() < .5 ? a.Hy : -a.Hy) * a.U1 + a.Radius * ((float)Math.Cos(angle) * a.U0 + (float)Math.Sin(angle) * a.U2);
            var dir = Vector3.Normalize(rim);
            inputs[pose] = (qa, qb, dir);
        }
        var results = new List<string>[inputs.Length];
        Parallel.For(0, inputs.Length, new ParallelOptions { MaxDegreeOfParallelism = 2 }, pose =>
        {
            var (qa, qb, dir) = inputs[pose];
            var failures = new List<string>();
            try
            {
                var a = Collider(ColliderShapeKind.Cylinder, centre, qa, .3f, .2f);
                SimCollider B(Vector3 at) => cylinderPartner ? Collider(ColliderShapeKind.Cylinder, at, qb, .2f, .35f, index: 1)
                    : Collider(ColliderShapeKind.Box, at, qb, 0f, At(.25f, .1f, .15f), 1);
                var touch = CertifiedTouch(a, B, centre, dir);
                float? previous = null;
                for (var k = 20; k >= -32; k--)
                {
                    var s = k * .00005f;
                    var contacts = Contacts(a, B(centre + dir * (touch + s)));
                    if (contacts.Count == 0)
                    {
                        failures.Add($"seed {seed}, pose {pose}, qa {qa}, qb {qb}, direction {dir}, offset {s}: missing contact within the 5 mm margin");
                        previous = null;
                        continue;
                    }
                    var gap = contacts.Min(c => c.Gap);
                    if (previous is { } p && MathF.Abs(gap - p) > .0005f)
                        failures.Add($"seed {seed}, pose {pose}, qa {qa}, qb {qb}, direction {dir} at {s * 1000:F2} mm: gap jumps {p * 1000:F3} → {gap * 1000:F3} mm; qa {qa}, qb {qb}, dir {dir}, touch {touch}; " +
                            string.Join("; ", contacts.Select(c => $"feature {c.Feature} p {c.Point} n {c.Normal} gap {c.Gap}")));
                    if (k < 0 && gap > .0005f) failures.Add($"seed {seed}, pose {pose}, qa {qa}, qb {qb}, direction {dir} at {s * 1000:F2} mm overlapping: gap {gap * 1000:F3} mm");
                    previous = gap;
                }
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or ArithmeticException
                or IndexOutOfRangeException or KeyNotFoundException or Xunit.Sdk.XunitException)
            {
                failures.Add($"seed {seed}, pose {pose}, qa {qa}, qb {qb}, direction {dir}: {error}");
            }
            results[pose] = failures;
        });
        var allFailures = results.SelectMany(failures => failures).ToArray();
        Assert.True(allFailures.Length == 0, string.Join(Environment.NewLine, allFailures.Take(20)));
    }

    [Theory]
    [InlineData(22)]
    [InlineData(23)]
    [InlineData(24)]
    [InlineData(25)]
    [InlineData(26)]
    [InlineData(27)]
    [InlineData(28)]
    public void ABoxOverlappingAcrossTheCylinderCoreBoundaryReceivesARecoveryReaction(int step)
    {
        var centre = At(0, 1);
        var qa = new Quaternion(.5350929f, .3880077f, -.108675815f, .742506f);
        var qb = new Quaternion(.15809771f, -.0005673234f, .47813788f, .86393803f);
        var direction = new Vector3(.35882592f, -.5020133f, -.7869096f);
        var at = centre + direction * (.5081327f - step * .00005f);
        var half = At(.25f, .1f, .15f);
        var scene = new LawScene(false);
        scene.StaticCylinder(centre, .3f, .2f, qa, Dead with { Friction = 0 });
        var id = scene.Box(at, half, 1, Dead with { Friction = 0 }, qb, -.05f * direction, gravity: 0);
        var world = scene.Admit();
        Assert.True(DeepestBoxEdgeSample(world.Initial(id)) < 0, "an authored box edge is inside the finite cylinder");
        world.Step(120, (tick, state) =>
        {
            var body = state[id];
            if (tick == 1)
                Assert.True(Vector3.Dot(body.Velocity + .05f * direction, direction) > 1e-5f,
                    $"the overlapping core-boundary pose received no recovery impulse: {step}, {body}");
            if (tick == 120) Assert.True(DeepestBoxEdgeSample(body) >= -.0005);
            Assert.True(BoxEnergy(body, 1, half) - G * body.Position.Y <= .5 * .05 * .05 + SlopEnergy(1));
        });

        double DeepestBoxEdgeSample(LawBody body)
        {
            // An actual point strictly inside both solids certifies overlap.
            // Sample all 12 authored box edges, independently of contact generation.
            var deepest = double.PositiveInfinity;
            for (var corner = 0; corner < 8; corner++)
                for (var axis = 0; axis < 3; axis++)
                {
                    if ((corner & (1 << axis)) != 0) continue;
                    for (var sample = 0; sample <= 64; sample++)
                    {
                        var local = new Vector3((corner & 1) == 0 ? -half.X : half.X,
                            (corner & 2) == 0 ? -half.Y : half.Y, (corner & 4) == 0 ? -half.Z : half.Z);
                        local[axis] += 2 * half[axis] * sample / 64f;
                        var p = Vector3.Transform(body.Position + Vector3.Transform(local, body.Rotation) - centre, Quaternion.Conjugate(qa));
                        var dr = Math.Sqrt((double)p.X * p.X + (double)p.Z * p.Z) - .3;
                        var dy = Math.Abs(p.Y) - .2;
                        var distance = Math.Sqrt(Math.Pow(Math.Max(dr, 0), 2) + Math.Pow(Math.Max(dy, 0), 2)) + Math.Min(Math.Max(dr, dy), 0);
                        deepest = Math.Min(deepest, distance);
                    }
                }
            return deepest;
        }
    }

    [Fact]
    public void CrossedSkewedSidesKeepTheirClosestDepthWithinFourContacts()
    {
        // Production line-span support is covered by ThinWallSupportsAdvancingTiltedPartnersBetweenTheirVertices;
        // deepest recovery by ABoxOverlappingAcrossTheCylinderCoreBoundaryReceivesARecoveryReaction.

        // Skewed crossed sides emit the closest point and the generator ends within the margin, never more than four, and always the
        // pair's closest point at the exact gap.
        var rng = new Random(8101);
        for (var pose = 0; pose < 40; pose++)
        {
            var skew = (float)(rng.NextDouble() * 10 + 2.5);
            var log = Collider(ColliderShapeKind.Cylinder, Vector3.Zero, AlongZ, .3f, .5f);
            var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, skew * MathF.PI / 180) * AlongZ;
            var drum = Collider(ColliderShapeKind.Cylinder, At(0, .5f + .001f), q, .2f, .15f, index: 1);
            var contacts = Contacts(log, drum);
            Assert.InRange(contacts.Count, 1, 4);
            Assert.True(MathF.Abs(contacts.Min(c => c.Gap) - .001f) < 1e-4f, $"skew {skew}: nearest {contacts.Min(c => c.Gap)}");
        }
    }

    [Fact]
    public void CrossedSkewedSidesGiveEachGeneratorEndItsOwnRadialGapAndNormal()
    {
        // Side emission rule (E2): two equal lying cylinders crossed at 5°, 1 mm apart over their crossing. A facing generator's end at
        // axial h lies √((r + g)² + (h sin φ)²) from the other axis, so each end reads that radial gap and a normal turned
        // atan(h sin φ / (r + g)) from the closest point's; the reduction keeps the closest point and three of the four ends.
        float r = .2f, h = .15f, g = .001f, phi = 5f * MathF.PI / 180;
        var lower = Collider(ColliderShapeKind.Cylinder, Vector3.Zero, AlongZ, r, h);
        var upper = Collider(ColliderShapeKind.Cylinder, At(0, 2 * r + g), Quaternion.CreateFromAxisAngle(Vector3.UnitY, phi) * AlongZ, r, h, index: 1);
        var contacts = Contacts(upper, lower);
        Assert.Equal(4, contacts.Count);
        var closest = contacts.MinBy(c => c.Gap)!;
        Assert.InRange(closest.Gap, g - 1e-4f, g + 1e-4f);
        var endGap = Math.Sqrt((r + g) * (r + g) + Math.Pow(h * Math.Sin(phi), 2)) - r;
        var turn = Math.Atan(h * Math.Sin(phi) / (r + g));
        foreach (var end in contacts.Where(c => c != closest))
        {
            Assert.InRange(end.Gap, endGap - 5e-5, endGap + 5e-5);
            var angle = Math.Acos(Math.Min(1, Math.Abs(Vector3.Dot(end.Normal, closest.Normal))));
            Assert.InRange(angle, turn - 1e-3, turn + 1e-3);
        }
    }

    [Fact]
    public void ASkewedBoxRidgeUnderTheSideGivesEachPointItsOwnRadialGapAndNormal()
    {
        // Side emission rule (E4): a box ridge 1 mm under a lying cylinder, skewed 5° from its axis. The ridge point at axial z lies
        // √(d² + (z tan φ)²) from the axis (d = r + 1 mm), so each emitted point reads that radial gap at its own z and a normal turned
        // atan(|z| tan φ / d) from vertical; the closest point is the crossing at 1 mm and the stretch ends reach the cylinder's ends.
        float r = .2f, h = .15f, g = .001f, phi = 5f * MathF.PI / 180, e = .1f;
        var d = r + g;
        var log = Collider(ColliderShapeKind.Cylinder, Vector3.Zero, AlongZ, r, h);
        var ridge = Collider(ColliderShapeKind.Box, At(0, -d - e * MathF.Sqrt(2)), Quaternion.CreateFromAxisAngle(Vector3.UnitY, phi) * AboutZ(45), 0f,
            At(e, e, .5f), 1);
        var contacts = Contacts(log, ridge);
        Assert.Equal(3, contacts.Count);
        Assert.InRange(contacts.Min(c => c.Gap), g - 1e-4f, g + 1e-4f);
        Assert.True(contacts.Max(c => Math.Abs(c.Point.Z)) > .9 * h, "the stretch ends reach the cylinder's ends");
        foreach (var c in contacts)
        {
            var lateral = Math.Abs(c.Point.Z) * Math.Tan(phi);
            var gap = Math.Sqrt(d * d + lateral * lateral) - r;
            Assert.InRange(c.Gap, gap - 5e-5, gap + 5e-5);
            var turn = Math.Atan(lateral / d);
            Assert.InRange(Math.Acos(Math.Min(1, Math.Abs(c.Normal.Y))), turn - 1e-3, turn + 1e-3);
        }
    }

    [Fact]
    public void ABoxVertexInsideTheRimNeverReadsAPositiveGap()
    {
        // A box vertex pushed δ along the rim's 45° diagonal into an upright cylinder overlaps by δ/√2, yet the 1 mm shrunk core reads
        // √2·s − δ − s > 0 from it (its rim is rounded). The exact shapes overlap, so no contact may report them apart, and none deeper
        // than the true overlap.
        float r = .2f, h = .15f, e = .05f;
        var cylinder = Collider(ColliderShapeKind.Cylinder, Vector3.Zero, Quaternion.Identity, r, h);
        var outward = Vector3.Normalize(At(1, 1));
        var corner = Vector3.Normalize(new Vector3(-1, -1, -1));
        var turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(corner, -outward)), MathF.Acos(Vector3.Dot(corner, -outward)));
        foreach (var depth in new[] { .00005f, .0001f, .0002f, .0003f })
        {
            var vertex = At(r, h) - depth * outward;
            var box = Collider(ColliderShapeKind.Box, vertex + e * MathF.Sqrt(3) * outward, turn, 0f, At(e, e, e), 1);
            var contacts = Contacts(cylinder, box);
            Assert.NotEmpty(contacts);
            Assert.InRange(contacts.Min(c => c.Gap), -depth / MathF.Sqrt(2) - 5e-5f, 0f);
        }
    }

    [Fact]
    public void ManifoldPointsNameDistinctCylinderFeatures()
    {
        // Warm starts match points by feature id: within one manifold every point names a different feature, and the cap points of a
        // standing cylinder name another feature kind than the side points of a lying one (review F3; mutation n11).
        float r = .2f, h = .15f;
        var plane = Collider(ColliderShapeKind.Plane, Vector3.Zero, Quaternion.Identity, index: 1);
        var standing = Contacts(Collider(ColliderShapeKind.Cylinder, At(0, h + .001f), Quaternion.Identity, r, h), plane);
        var lying = Contacts(Collider(ColliderShapeKind.Cylinder, At(0, r + .001f), AlongZ, r, h), plane);
        var crossed = Contacts(
            Collider(ColliderShapeKind.Cylinder, At(0, 2 * r + .001f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, 5f * MathF.PI / 180) * AlongZ, r, h, index: 1),
            Collider(ColliderShapeKind.Cylinder, Vector3.Zero, AlongZ, r, h));
        Assert.Equal(4, standing.Count);
        Assert.Equal(2, lying.Count);
        Assert.Equal(4, crossed.Count);
        foreach (var manifold in new[] { standing, lying, crossed })
            Assert.Equal(manifold.Count, manifold.Select(c => c.Feature).Distinct().Count());
        Assert.Empty(standing.Select(c => c.Feature >> 12).Intersect(lying.Select(c => c.Feature >> 12)));
    }

    [Fact]
    public void ANearlyUprightCapReadsItsTrueGapAtEveryTinyTilt()
    {
        // Requirement (c): an f32 cap tilted by micro-radians once read a rim direction with a 12% axial part (a −24.8 mm bench gap).
        // The engine's integrated orientation is not exactly unit: an upside-down body (|x|,|z| ≈ 1) turns a norm error ε into an
        // axis of length ≈ 1 − 2ε, whose axial residue dwarfs a micro-radian radial part. Upright and flipped, at unit and integrated
        // norms, placed analytically with its lowest rim point on the plane, every cap point's gap lies in [0, 2 r sin(tilt)] + slack.
        // Test-only interface (the narrowphase query, called directly): no Run can author these poses, because admission renormalises
        // every rotation (CanonicalRotation.Normalize, CuriousContraptions.Abstractions/RuntimeValues.cs:42-49), so norms of 1 ± 1.2e-7 at
        // a chosen micro-radian tilt and azimuth cannot be authored, and a Run's integrated norm error cannot be chosen.
        float r = .2f, h = .15f;
        var plane = Collider(ColliderShapeKind.Plane, Vector3.Zero, Quaternion.Identity, index: 1);
        foreach (var flip in new[] { Quaternion.Identity, AboutX(180) })
        foreach (var norm in new[] { 1f, 1f - 6e-8f, 1f - 1.2e-7f, 1f + 1.2e-7f })
        foreach (var tilt in new[] { 0.0, 1e-7, 1e-6, 2e-6, 3e-6, 1e-5, 3e-5, 1e-4, 1e-3 })
            for (var azimuth = 0; azimuth < 64; azimuth++)
            {
                var tilted = Quaternion.CreateFromAxisAngle(new Vector3(MathF.Cos(azimuth * .1f), 0, MathF.Sin(azimuth * .1f)), (float)tilt);
                var q = Quaternion.Concatenate(flip, tilted);
                q = new Quaternion(q.X * norm, q.Y * norm, q.Z * norm, q.W * norm);
                var centre = At(.123f, (float)(h * Math.Cos(tilt) + r * Math.Sin(tilt)), -.37f);
                var contacts = Contacts(Collider(ColliderShapeKind.Cylinder, centre, q, r, h), plane);
                // Every pose's cap faces the plane within 10⁻³ rad, so |n·a| ≥ 0.98 and its manifold is the 4-point cap manifold
                // (Physics Core §5.2) (failure: the micro-tilted cap read as a rim → 1 or 2 rim points, a seated cap rocking on an edge;
                // correct: 4 points on every pose).
                Assert.Equal(4, contacts.Count);
                var top = 2 * r * Math.Sin(tilt) + 3e-5;
                Assert.All(contacts, c => Assert.InRange(c.Gap, -3e-5, top));
            }
    }

    // ---- fresh-seed energy gate (coordinator direction, 23 Oct 2026) ----
    // Each case is one passive set read by Physics Core §7 Island Energy (IslandEnergyEnvelope): no net gain over the state before
    // the first contact once each contact event has settled, and a transient excess carrying the body at most 1/128 m. The reference is
    // out of contact (a drop) or at its exact seat (the roll-off case starts on the box top), so its sink H(t₀) is zero.

    public enum GateClass { CylinderOntoPlane, CylinderOntoBox, BoxOntoCylinder, CylinderOntoLyingCylinder, CylinderOntoStandingCylinder, SkewedRollOffEdge }

    private const int GateSeed = 91000;

    /// <summary>The gate's material sets. Rolling: the dropped body's rolling resistance 0.05 (restitution 0), so the curved-side
    /// rolling row with per-point normals is active. Lively: also restitution 0.3 against the bench material (product 0.3).</summary>
    public enum GateMaterials { Dead, Rolling, Lively }

    /// <summary>One random case of a class: random orientation, spin (±3 rad/s per axis), drop height (0.1–0.6 m) and lateral offset;
    /// the roll-off case rolls a lying cylinder at 0.3–2 m/s off a box edge skewed 0–20°. Returns its §7 Island Energy reading.</summary>
    private static (IslandEnergyEnvelope.Reading Reading, string Geometry) GateCase(GateClass kind, Random rng, GateMaterials materials, bool boxControl = false)
    {
        var mover = materials switch
        {
            GateMaterials.Dead => Dead, GateMaterials.Rolling => new LawMaterial(0f, .1f, .5f, .05f), GateMaterials.Lively => Lively,
            _ => throw new ArgumentOutOfRangeException(nameof(materials), materials, "Unknown gate materials."),
        };
        var partner = materials == GateMaterials.Lively ? LawMaterial.Bench : Dead;
        var q = RandomRotation(rng);
        var spin = new Vector3((float)(rng.NextDouble() * 6 - 3), (float)(rng.NextDouble() * 6 - 3), (float)(rng.NextDouble() * 6 - 3));
        var height = (float)(rng.NextDouble() * .5 + .1);
        var offset = new Vector3((float)(rng.NextDouble() * .5 - .25), 0, (float)(rng.NextDouble() * .4 - .2));
        var skew = (float)(rng.NextDouble() * 20);
        var speed = (float)(rng.NextDouble() * 1.7 + .3);
        float r = .2f, h = .15f;
        var half = At(.25f, .1f, .15f);
        var scene = new LawScene();
        GpuBodyId body;
        var dynamicBox = boxControl || kind == GateClass.BoxOntoCylinder;
        var top = BenchY + .6f;
        switch (kind)
        {
            case GateClass.CylinderOntoPlane: top = BenchY; break;
            case GateClass.CylinderOntoBox: scene.StaticBox(At(0, BenchY + .3f), At(.3f, .3f, .5f), null, partner); break;
            case GateClass.BoxOntoCylinder: case GateClass.CylinderOntoLyingCylinder: scene.StaticCylinder(At(0, BenchY + .3f), .3f, .5f, AlongZ, partner); break;
            case GateClass.CylinderOntoStandingCylinder: scene.StaticCylinder(At(0, BenchY + .3f), .3f, .3f, null, partner); break;
            case GateClass.SkewedRollOffEdge: scene.StaticBox(At(0, BenchY + .3f), At(.5f, .3f, .6f), null, partner); break;
            default: throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown gate class.");
        }
        if (boxControl && kind != GateClass.CylinderOntoPlane && kind != GateClass.SkewedRollOffEdge)
        {
            // The control replaces every static partner by the same box (box onto box), and the dropped body by the box.
            scene = new LawScene();
            scene.StaticBox(At(0, BenchY + .3f), At(.3f, .3f, .5f), null, partner);
        }
        if (kind == GateClass.SkewedRollOffEdge && !boxControl)
        {
            var rotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, skew * MathF.PI / 180) * AlongZ);
            body = scene.Cylinder(At(.1f, BenchY + 2 * .3f + r, offset.Z), .2f, .15f, 1f, mover, rotation, velocity: At(speed, 0, 0),
                angular: At(0, 0, -speed / r));
        }
        else
        {
            var at = At(offset.X, top + .35f + height, offset.Z);
            body = dynamicBox ? scene.Box(at, At(.25f, .1f, .15f), 1f, mover, q, angular: spin)
                : scene.Cylinder(at, .2f, .15f, 1f, mover, q, angular: spin);
        }
        var geometry = $"q {q}, spin {spin}, height {height}, offset {offset}, skew {skew}, speed {speed}";
        try
        {
            var world = scene.Admit();
            var samples = IslandEnergyEnvelope.Run(world, 3 * world.TicksPerSecond, get =>
            {
                var b = get(body);
                var e = dynamicBox ? BoxEnergy(b, 1f, half) - G * BenchY : Energy(b, 1f, r, h);
                Assert.True(double.IsFinite(e), $"energy is not finite: {e}; {b}");
                return (e, 0, IslandEnergyEnvelope.Still(b));
            });
            return (IslandEnergyEnvelope.Read(samples, 0, 1, 1.0 / world.TicksPerSecond), geometry);
        }
        catch (Exception error)
        {
            throw new InvalidOperationException($"Gate geometry: {geometry}", error);
        }
    }

    private static readonly LawMaterial Lively = new(.3f, .1f, .5f, .05f);

    /// <summary>Runs <paramref name="cases"/> per class on fixed seeds for each material set, and returns each class's count of cases
    /// that break Physics Core §7 Island Energy (<see cref="IslandEnergyEnvelope"/>), with its worst sustained excess and transient
    /// travel; the box controls are read by the same row.</summary>
    private static List<(string Class, int Failed, double WorstExcess, double WorstTravel)> Gate(int cases, params GateMaterials[] sets)
    {
        var results = new List<(string, int, double, double)>();
        foreach (var materials in sets)
        {
            var offset = 100 * (int)materials;
            var controlRng = new Random(GateSeed + offset);
            double controlExcess = double.NegativeInfinity, controlTravel = 0;
            var controlFailures = 0;
            for (var i = 0; i < cases; i++)
            {
                var observation = GateCase(GateClass.CylinderOntoBox, controlRng, materials, boxControl: true);
                controlExcess = Math.Max(controlExcess, observation.Reading.SustainedExcess);
                controlTravel = Math.Max(controlTravel, observation.Reading.TransientMetres);
                if (IslandEnergyEnvelope.Holds(observation.Reading, 1)) continue;
                controlFailures++;
                TestContext.Current.TestOutputHelper?.WriteLine($"BOX CONTROL seed {GateSeed + offset}, {materials}, case {i}: {observation.Reading}; {observation.Geometry}");
            }
            results.Add(($"Box control ({materials})", controlFailures, controlExcess, controlTravel));
            var kinds = Enum.GetValues<GateClass>();
            var streams = new (int Failed, double Excess, double Travel, List<string> Diagnostics)[kinds.Length];
            // The fixture stays exclusive. Each stream owns its RNG and every scene/world it creates.
            Parallel.For(0, kinds.Length, new ParallelOptions { MaxDegreeOfParallelism = 2 }, index =>
            {
                var kind = kinds[index];
                var rng = new Random(GateSeed + offset + 1 + (int)kind);
                var diagnostics = new List<string>();
                int failed = 0; double excess = double.NegativeInfinity, travel = 0;
                for (var i = 0; i < cases; i++)
                {
                    (IslandEnergyEnvelope.Reading Reading, string Geometry) observation;
                    try
                    {
                        observation = GateCase(kind, rng, materials);
                    }
                    catch (InvalidOperationException error)
                    {
                        failed++;
                        diagnostics.Add($"seed {GateSeed + offset + 1 + (int)kind}, {kind} {materials}, case {i}: {error}");
                        continue;
                    }
                    excess = Math.Max(excess, observation.Reading.SustainedExcess);
                    travel = Math.Max(travel, observation.Reading.TransientMetres);
                    if (!IslandEnergyEnvelope.Holds(observation.Reading, 1))
                    {
                        failed++;
                        diagnostics.Add($"ENERGY CASE seed {GateSeed + offset + 1 + (int)kind}, {kind} {materials} index {i}: {observation.Reading}; {observation.Geometry}");
                    }
                }
                streams[index] = (failed, excess, travel, diagnostics);
            });
            for (var index = 0; index < kinds.Length; index++)
            {
                var stream = streams[index];
                foreach (var line in stream.Diagnostics) TestContext.Current.TestOutputHelper?.WriteLine(line);
                results.Add(($"{kinds[index]} ({materials})", stream.Failed, stream.Excess, stream.Travel));
            }
        }
        return results;
    }

    private static void AssertGate(int cases, params GateMaterials[] sets)
    {
        var results = Gate(cases, sets);
        var report = string.Join(Environment.NewLine, results.Select(c =>
            $"{c.Class}: {c.Failed}/{cases} break §7 Island Energy (worst sustained excess {c.WorstExcess * 1000:F3} mJ, worst transient " +
            $"travel {c.WorstTravel * 1000:F3} mm)"));
        TestContext.Current.TestOutputHelper?.WriteLine(report);
        Assert.True(results.All(c => c.Failed == 0), report);
    }

    /// <summary>The authored case179 (a dead cylinder tumbling onto a box rim), one passive set: Physics Core §7 Island Energy holds
    /// (<see cref="IslandEnergyEnvelope"/>; the reference is out of contact, so its sink H(t₀) is zero). The dead box-on-box control
    /// sweep (seed <see cref="GateSeed"/>, 200 cases) is <see cref="FreshSeedDropsKeepIslandEnergy"/>'s Dead box control.</summary>
    [Fact]
    public void DeadCylinderBoxRimRegressionKeepsIslandEnergy()
    {
        // Explicit authored case179, independent of the seeded sweep's draw order.
        var scene = new LawScene();
        scene.StaticBox(At(0, BenchY + .3f), At(.3f, .3f, .5f), null, Dead);
        var id = scene.Cylinder(At(.18465194f, BenchY + .6f + .35f + .31139722f, .047059108f),
            .2f, .15f, 1, Dead, new Quaternion(.36008772f, .65099156f, .010655787f, .66815656f),
            angular: new(-.4708124f, -2.6997364f, -1.1430255f));
        var world = scene.Admit();
        var samples = IslandEnergyEnvelope.Run(world, 3 * world.TicksPerSecond, get =>
        {
            var b = get(id);
            var energy = Energy(b, 1, .2f, .15f);
            Assert.True(double.IsFinite(energy));
            return (energy, 0, IslandEnergyEnvelope.Still(b));
        });
        IslandEnergyEnvelope.Assert(IslandEnergyEnvelope.Read(samples, 0, 1, 1.0 / world.TicksPerSecond), 1, "case179");
    }

    [Fact]
    public void FreshSeedDropsKeepIslandEnergy() => AssertGate(200, GateMaterials.Dead, GateMaterials.Rolling);

    /// <summary>The lively set (restitution 0.3), restored from Story 10.1 (evidence-10-1/lively-gate-source.txt) as the restitution
    /// slice's entry check: red before that slice (a deferred bounce returned on a stale approach gains energy), green after.</summary>
    [Fact]
    public void FreshSeedDropsWithRestitutionKeepIslandEnergy() => AssertGate(200, GateMaterials.Lively);

    [Theory]
    [InlineData(false, 402)]
    [InlineData(true, 403)]
    public void OverlapDepthNeverExceedsTheCertifiedBound(bool cylinderPartner, int seed)
    {
        var failures = OverlapOverestimates(cylinderPartner, seed, 200);
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    // ---- resting drift: lying drops and the box face control (engine slice "lying cylinder axial creep", 24 Oct 2026) ----
    // Fixed seeds chosen once before the first run and never tuned against. Each case settles for 4 s, then is watched for 6 s.

    private const int DriftSeed = 92000;

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void LyingDropsComeToRestLevelWithinTheRestingEnvelope(int batch)
    {
        // 50 random lying drops per batch (200 in all): r 0.1–0.4, half-width 0.1–0.6, 0.5–5 kg, axis tilted ±0.05 rad from level with a
        // random heading and turn about the axis, lowest point 0.5–150 mm up, Crr {0, 0.03, 0.1}, μ {0.1, 0.3, 0.6}, restitution 0–0.3.
        // At rest the axis is level within 1e-5 rad, the body rests in contact (its lowest point no more than the 0.2 mm slop above the
        // bench) with its penetration within the 0.5 mm envelope, and the speed stays under 2 mm/s over the 6 s (a measure, never a
        // threshold the engine applies). Every tick from 4–10 s stays within the declared horizontal displacement allowance.
        float[] rolling = [0f, .03f, .1f];
        float[] friction = [.1f, .3f, .6f];
        var rng = new Random(DriftSeed + batch);
        var failures = new List<string>();
        double fastestOfAll = 0;
        for (var drop = 0; drop < 50; drop++)
        {
            float r = .1f + .3f * (float)rng.NextDouble(), h = .1f + .5f * (float)rng.NextDouble(), m = .5f + 4.5f * (float)rng.NextDouble();
            float tilt = (float)((rng.NextDouble() * 2 - 1) * .05), heading = (float)(rng.NextDouble() * 2 * Math.PI);
            float turn = (float)(rng.NextDouble() * 2 * Math.PI), height = .0005f + .1495f * (float)rng.NextDouble();
            var material = new LawMaterial(.3f * (float)rng.NextDouble(), .1f, friction[rng.Next(3)], rolling[rng.Next(3)]);
            var q = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, heading) *
                Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2 + tilt) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn));
            var scene = new LawScene();
            var body = scene.Cylinder(At(0, BenchY + Lowest(q, r, h) + height), r, h, m, material, q);
            var world = scene.Admit();
            var tps = world.TicksPerSecond;
            double fastest = 0, level = 0;
            float minimumPenetration = float.PositiveInfinity, maximumPenetration = float.NegativeInfinity;
            RestingObservation? resting = null;
            world.Step(10 * tps, (tick, state) =>
            {
                if (tick == 4 * tps) resting = new(MathF.Min(2 * r, 2 * h), state[body].Position);
                if (tick >= 4 * tps)
                {
                    var actual = state[body];
                    resting!.Observe(actual.Position);
                    level = Math.Max(level, FromHorizontal(AxisOf(actual)));
                    var penetration = BenchY - (actual.Position.Y - Lowest(actual.Rotation, r, h));
                    minimumPenetration = MathF.Min(minimumPenetration, penetration);
                    maximumPenetration = MathF.Max(maximumPenetration, penetration);
                    fastest = Math.Max(fastest, actual.Speed);
                }
            });
            fastestOfAll = Math.Max(fastestOfAll, fastest);
            // In contact: the lowest point at most s_slop = 0.2 mm above the bench (Physics Core §5.5).
            if (!resting!.IsResting || level >= 1e-5 || minimumPenetration < -.0002f || maximumPenetration > .0005 || fastest >= .002)
                failures.Add(FormattableString.Invariant(
                    $"#{drop} r {r:F3} h {h:F3} m {m:F2} tilt {tilt:F4} drop {height * 1000:F1} mm e {material.Restitution:F2} μ {material.Friction} Crr {material.Rolling}: peak tilt {level:E2} rad, penetration [{minimumPenetration * 1000:F3}, {maximumPenetration * 1000:F3}] mm, speed {fastest:E2} m/s, excursion {resting.PeakMetres:R} m / {resting.AllowanceMetres:R} m, resolved {resting.Resolved}"));
        }
        Assert.True(failures.Count == 0, FormattableString.Invariant($"{failures.Count}/50 failed (fastest {fastestOfAll:E2} m/s):") +
            Environment.NewLine + string.Join(Environment.NewLine, failures));
    }


    [Theory]
    [InlineData(.05f, .03f, .08f, .5f, .1f, 0f)]
    [InlineData(.1f, .07f, .15f, 1f, .3f, .1f)]
    [InlineData(.5f, .2f, .6f, 2f, .6f, .3f)]
    public void HeldBackBoxesStayWithinThePhysicalRestingAllowance(float hx, float hy, float hz, float mass, float friction, float restitution)
    {
        // Fixed before observing outputs: yaw 45°, horizontal tilts +.03/-.02 rad, drop 1 cm.
        var half = new Vector3(hx, hy, hz);
        var q = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 4f) *
            Quaternion.CreateFromAxisAngle(Vector3.UnitX, .03f) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -.02f));
        var lowest = half.X * MathF.Abs(Vector3.Transform(Vector3.UnitX, q).Y) +
            half.Y * MathF.Abs(Vector3.Transform(Vector3.UnitY, q).Y) + half.Z * MathF.Abs(Vector3.Transform(Vector3.UnitZ, q).Y);
        var scene = new LawScene();
        var body = scene.Box(At(0f, BenchY + lowest + .01f), half, mass, new(restitution, .1f, friction, 0f), q);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        RestingObservation? observation = null;
        world.Step(10 * tps, (tick, state) =>
        {
            if (tick == 4 * tps) observation = new(MathF.Min(2 * hx, 2 * hz), state[body].Position);
            if (tick >= 4 * tps) observation!.Observe(state[body].Position);
        });
        Assert.True(observation!.IsResting,
            $"peak displacement {observation.PeakMetres:E2} m (bound {observation.AllowanceMetres:E2}, resolved {observation.Resolved})");
    }

    public enum HorizontalMotionAxis { X, Z }

    [Theory]
    [InlineData(HorizontalMotionAxis.X, .0001f, false)]
    [InlineData(HorizontalMotionAxis.Z, .0001f, false)]
    [InlineData(HorizontalMotionAxis.X, .000001f, true)]
    [InlineData(HorizontalMotionAxis.Z, .000001f, true)]
    public void GenuineSlowMotionRemainsMotionAcrossTheRestCriterion(HorizontalMotionAxis axis, float speed, bool withinRestAllowance)
    {
        // Observed while awake (AwakeTicks): a free body this slow sleeps after 0.5 s (§5.3), and until then its slow motion is
        // motion, never snapped to rest.
        var direction = axis switch
        {
            HorizontalMotionAxis.X => Vector3.UnitX,
            HorizontalMotionAxis.Z => Vector3.UnitZ,
            _ => throw new ArgumentOutOfRangeException(nameof(axis))
        };
        var scene = new LawScene(bench: false);
        var body = scene.Box(Vector3.Zero, new(.1f, .05f, .15f), 1f, new(0f, 0f, 0f, 0f),
            velocity: direction * speed, gravity: 0f);
        var world = scene.Admit();
        var reference = world.Initial(body).Position;
        var observation = new RestingObservation(.2f, reference);
        var ticks = AwakeTicks(world);
        var final = world.Step(ticks, (_, state) =>
        {
            observation.Observe(state[body].Position);
            Assert.True(Vector3.Dot(state[body].Velocity, direction) > 0f);
        })[body];
        // v*t is 49 µm or 0.49 µm (beyond and within the 20 µm resting allowance of a 0.2 m body); each interval is v*t within the
        // independent 5 µm physical floor.
        var displacement = Vector3.Dot(final.Position - reference, direction);
        var expected = speed * ticks / world.TicksPerSecond;
        Assert.True(displacement > 0f);
        Assert.InRange(displacement, expected - 5e-6f, expected + 5e-6f);
        Assert.True(observation.Resolved);
        Assert.Equal(withinRestAllowance, observation.IsResting);
    }

    [Fact]
    public void BoxesDroppedOntoAFaceStayPutAtRest()
    {
        // Retain all 60 scenes, random draws and the 4 s settling + 6 s observation window.
        // The allowance uses nominal local min(width, depth), independent of yaw and world position.
        float[] friction = [.1f, .3f, .6f];
        var rng = new Random(DriftSeed + 10);
        var failures = new List<string>();
        double worst = 0;
        for (var drop = 0; drop < 60; drop++)
        {
            var half = At(.05f + .5f * (float)rng.NextDouble(), .03f + .2f * (float)rng.NextDouble(), .05f + .3f * (float)rng.NextDouble());
            var m = .5f + 4.5f * (float)rng.NextDouble();
            float tx = (float)((rng.NextDouble() * 2 - 1) * .05), tz = (float)((rng.NextDouble() * 2 - 1) * .05);
            float heading = (float)(rng.NextDouble() * 2 * Math.PI), height = .0005f + .1495f * (float)rng.NextDouble();
            var material = new LawMaterial(.3f * (float)rng.NextDouble(), .1f, friction[rng.Next(3)], 0f);
            var q = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, heading) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, tx) *
                Quaternion.CreateFromAxisAngle(Vector3.UnitZ, tz));
            var lowest = half.X * MathF.Abs(Vector3.Transform(Vector3.UnitX, q).Y) + half.Y * MathF.Abs(Vector3.Transform(Vector3.UnitY, q).Y) +
                half.Z * MathF.Abs(Vector3.Transform(Vector3.UnitZ, q).Y);
            var scene = new LawScene();
            var body = scene.Box(At(0, BenchY + lowest + height), half, m, material, q);
            var world = scene.Admit();
            var tps = world.TicksPerSecond;
            RestingObservation? observation = null;
            world.Step(10 * tps, (tick, state) =>
            {
                if (tick == 4 * tps) observation = new(MathF.Min(2 * half.X, 2 * half.Z), state[body].Position);
                if (tick >= 4 * tps) observation!.Observe(state[body].Position);
            });
            worst = Math.Max(worst, observation!.PeakMetres);
            if (!observation.IsResting)
                failures.Add(FormattableString.Invariant(
                    $"#{drop} half ({half.X:F3}, {half.Y:F3}, {half.Z:F3}) m {m:F2} drop {height * 1000:F1} mm e {material.Restitution:F2} μ {material.Friction}: peak displacement {observation.PeakMetres:E2} m (bound {observation.AllowanceMetres:E2}, resolved {observation.Resolved})"));
        }
        Assert.True(failures.Count == 0, FormattableString.Invariant($"{failures.Count}/60 failed (worst displacement {worst:E2} m):") +
            Environment.NewLine + string.Join(Environment.NewLine, failures));
    }
}
