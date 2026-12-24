using System.Buffers.Binary;
using System.Numerics;
using System.Text.RegularExpressions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>Ball kinds the law tests declare; each maps to its catalogue identity and its package's declared material.</summary>
public enum LawBall { Basketball, Bowling }

/// <summary>Each kind's declared material as the compiler compiles it: the package's f32 declaration in the f32 body,
/// collider and material lanes (WorkshopPhysicsCompiler), so a law test feeds the engine exactly the compiled values.</summary>
internal static class LawBalls
{
    public static PartId Part(LawBall ball) => ball switch
    {
        LawBall.Basketball => new PartId("ball"),
        LawBall.Bowling => new PartId("bowling"),
        _ => throw new ArgumentOutOfRangeException(nameof(ball), ball, "Unknown law ball."),
    };
    private static CuriousContraptions.Abstractions.ColliderDescriptor Sphere(LawBall ball) => Assert.Single(DeclaredPhysics.Of(Part(ball)).Colliders, collider => collider.ShapeKind == CuriousContraptions.Abstractions.ColliderShapeKind.Sphere);
    private static CuriousContraptions.Abstractions.Mechanical.RigidBodyMassProperties Body(LawBall ball) =>
        MassFixtures.Evaluate(DeclaredPhysics.Of(Part(ball)).Mechanical!.MassFrame, DeclaredPhysics.Of(Part(ball)).Metadata.Parameters);
    public static float Radius(LawBall ball) => Sphere(ball).HalfExtents.X;
    public static float Mass(LawBall ball) => Body(ball).Mass;
    // Standard atmosphere has relative pressure one; these zero-parameter packages declare one exact-body ambient load.
    public static float Drag(LawBall ball) => Assert.Single(DeclaredPhysics.Of(Part(ball)).Mechanical!.AmbientLoads,
        load => load.Body == new CuriousContraptions.Abstractions.PackageBodyIndex(0)).LinearDrag
        .Evaluate(new Dictionary<CuriousContraptions.Abstractions.ParameterId, float>());
    public static float Rolling(LawBall ball) => Sphere(ball).Material.RollingResistance;
    public static float Restitution(LawBall ball) => Sphere(ball).Material.Restitution;
    public static float Friction(LawBall ball) => Sphere(ball).Material.Friction;
    public static float BounceThreshold(LawBall ball) => Sphere(ball).Material.BounceThreshold;
}

/// <summary>The Domino tile as the compiler compiles it: its package's baked box, mass and material in the f32 body,
/// collider and material lanes (WorkshopPhysicsCompiler), so a law test feeds the engine exactly the compiled tile.</summary>
internal static class LawTile
{
    private static CuriousContraptions.Abstractions.ColliderDescriptor Box => Assert.Single(DeclaredPhysics.Of(new PartId("domino")).Colliders, collider => collider.ShapeKind == CuriousContraptions.Abstractions.ColliderShapeKind.Box);
    public static Vector3 HalfExtents => new((float)Box.HalfExtents.X, (float)Box.HalfExtents.Y, (float)Box.HalfExtents.Z);
    public static float Mass => MassFixtures.Evaluate(DeclaredPhysics.Of(new PartId("domino")).Mechanical!.MassFrame, []).Mass;
    public static LawMaterial Material => new((float)Box.Material.Restitution, (float)Box.Material.BounceThreshold,
        (float)Box.Material.Friction, (float)Box.Material.RollingResistance);
}

/// <summary>Declared contact material of one law-test body (the same lanes ContactMaterialDeclaration admits).</summary>
internal readonly record struct LawMaterial(float Restitution, float Threshold, float Friction, float Rolling)
{
    /// <summary>The compiler's workbench plane material (WorkshopPhysicsCompiler).</summary>
    public static LawMaterial Bench => new(1f, .1f, .3f, 0f);
    public static LawMaterial Domino => LawTile.Material;
    public static LawMaterial Ball(LawBall ball) =>
        new(LawBalls.Restitution(ball), LawBalls.BounceThreshold(ball), LawBalls.Friction(ball), LawBalls.Rolling(ball));
}

/// <summary>
/// A typed physics scene for the shipped C# engine (WorkshopPhysicsEngine): bodies, colliders, materials, orientation
/// sensors, contact work and prismatic joints are PhysicsSceneDeclaration records admitted by PhysicsGpuAbi.Admission, the
/// same path the compiler's scenes take. It replaces the deleted JS-kernel harness's hand-written admission bytes
/// (tools/workshop-rigid-body.test.mjs, Story 9.4b).
/// </summary>
internal sealed partial class LawScene
{
    public static readonly float BenchY = (float)WorkshopConstruction.WorkbenchSurface.Value;
    public static readonly float Gravity = -(float)WorkshopConstruction.Gravity.Value;
    private readonly List<RigidBodyDeclaration> _bodies = [];
    private readonly List<AmbientLoadDeclaration> _ambientLoads = [];
    private readonly List<ColliderDeclaration> _colliders = [];
    private readonly List<ContactMaterialDeclaration> _materials = [];
    private readonly List<OrientationSensorDeclaration> _orientationSensors = [];
    private readonly List<ContactWorkDeclaration> _contactWorks = [];
    private readonly List<EnergyStoreDeclaration> _energyStores = [];
    private readonly List<PrismaticConstraintDeclaration> _prismatics = [];
    private readonly Dictionary<GpuBodyId, GpuColliderId> _colliderOf = [];
    private ulong _next = 1;

    public LawScene(bool bench = true)
    {
        if (!bench) return;
        var height = WorkshopInput.Position((float)(BenchY));
        var plane = new GpuBodyId(_next++);
        _bodies.Add(new(plane, plane, RigidMotionKind.Static, new(0, height.Cell, 0), new(0f, height.Local, 0f), CanonicalRotation.Identity,
            default, default, new(0f), default, new(0f), default));
        var material = Material(LawMaterial.Bench);
        _colliders.Add(new(new(_next++), plane, material, ColliderShapeKind.Plane, RigidLocalPose.Identity, new(0f), default));
    }

    public void Own(GpuBodyId body, GpuBodyId owner)
    {
        var index = _bodies.FindIndex(value => value.Id == body);
        if (index < 0) throw new ArgumentException("Missing fixture body.");
        _bodies[index] = _bodies[index] with { Owner = owner };
    }

    private GpuMaterialId Material(LawMaterial value)
    {
        var id = new GpuMaterialId(_next++);
        _materials.Add(new(id, new((float)value.Restitution), new((float)value.Threshold), new((float)value.Friction), new((float)value.Rolling)));
        return id;
    }

    private GpuBodyId Body(RigidMotionKind motion, ColliderShapeKind shape, Vector3 position, Quaternion rotation, float radius,
        Vector3 half, float mass, LawMaterial material, Vector3 velocity, Vector3 angular, float drag, float gravity, Vector3 colliderOffset)
    {
        var id = new GpuBodyId(_next++);
        var x = WorkshopInput.Position((float)(position.X)); var y = WorkshopInput.Position((float)(position.Y)); var z = WorkshopInput.Position((float)(position.Z));
        var dynamic = motion == RigidMotionKind.Dynamic;
        _bodies.Add(new(id, id, motion, new(x.Cell, y.Cell, z.Cell), new(x.Local, y.Local, z.Local),
            CanonicalRotation.Normalize(rotation.X, rotation.Y, rotation.Z, rotation.W),
            dynamic ? new(velocity.X, velocity.Y, velocity.Z) : default, dynamic ? new(angular.X, angular.Y, angular.Z) : default,
            new((float)(dynamic ? mass : 0f)), dynamic ? new(0f, (float)gravity, 0f) : default, new((float)(dynamic ? drag : 0f)),
            dynamic ? MassFixtures.Primitive(shape, mass, radius, half, colliderOffset) : default));
        var materialId = Material(material);
        var collider = new GpuColliderId(_next++);
        _colliderOf[id] = collider;
        _colliders.Add(new(collider, id, materialId, shape,
            new(new((float)colliderOffset.X, (float)colliderOffset.Y, (float)colliderOffset.Z), CanonicalRotation.Identity),
            new((float)(shape is ColliderShapeKind.Sphere or ColliderShapeKind.Cylinder ? radius : 0f)),
            shape switch
            {
                ColliderShapeKind.Box => new((float)half.X, (float)half.Y, (float)half.Z),
                ColliderShapeKind.Cylinder => new(0f, (float)half.Y, 0f),
                _ => default
            }));
        return id;
    }

    /// <summary>A dynamic solid cylinder (Story 10.1): radius, half-width along its local +Y axis and mass, no drag.</summary>
    public GpuBodyId Cylinder(Vector3 position, float radius, float halfWidth, float mass, LawMaterial material, Quaternion? rotation = null,
        Vector3 velocity = default, Vector3 angular = default, float? gravity = null) =>
        Body(RigidMotionKind.Dynamic, ColliderShapeKind.Cylinder, position, rotation ?? Quaternion.Identity, radius, new(0f, halfWidth, 0f),
            mass, material, velocity, angular, 0f, gravity ?? Gravity, default);

    public GpuBodyId StaticCylinder(Vector3 position, float radius, float halfWidth, Quaternion? rotation = null, LawMaterial? material = null) =>
        Body(RigidMotionKind.Static, ColliderShapeKind.Cylinder, position, rotation ?? Quaternion.Identity, radius, new(0f, halfWidth, 0f),
            0f, material ?? LawMaterial.Bench, default, default, 0f, 0f, default);

    public GpuColliderId ColliderOf(GpuBodyId body) => _colliderOf[body];

    /// <summary>Declares <paramref name="collider"/> with collision participation disabled: the engine never collides it.</summary>
    public void DisableCollision(GpuColliderId collider)
    {
        var index = _colliders.FindIndex(value => value.Id == collider);
        _colliders[index] = _colliders[index] with { Participation = CuriousContraptions.Abstractions.CollisionParticipation.Disabled };
    }

    /// <summary>Adds collision geometry without changing the owner's declared mass frame.</summary>
    public GpuColliderId ChildCollider(GpuBodyId body, ColliderShapeKind shape, Vector3 offset, float radius,
        Vector3 lanes = default, Quaternion? rotation = null, LawMaterial? material = null)
    {
        var primary = _colliders.Single(collider => collider.Id == _colliderOf[body]);
        var id = new GpuColliderId(_next++);
        var q = rotation ?? Quaternion.Identity;
        _colliders.Add(new(id, body, material is { } declared ? Material(declared) : primary.Material, shape,
            new(new(offset.X, offset.Y, offset.Z), new(q.X, q.Y, q.Z, q.W)),
            new(radius), new(lanes.X, lanes.Y, lanes.Z)));
        return id;
    }


    public GpuBodyId Sphere(Vector3 position, float radius, float mass, LawMaterial material, Vector3 velocity, Vector3 angular,
        float drag, float gravity, Vector3 colliderOffset = default, Quaternion? rotation = null) =>
        Body(RigidMotionKind.Dynamic, ColliderShapeKind.Sphere, position, rotation ?? Quaternion.Identity, radius, default, mass, material,
            velocity, angular, drag, gravity, colliderOffset);

    /// <summary>A declared ball of <paramref name="kind"/> with its own radius, mass, drag and material.</summary>
    public GpuBodyId Ball(LawBall kind, Vector3 position, Vector3 velocity = default, Vector3 angular = default, bool resistanceFree = false,
        float? gravity = null, float? mass = null)
    {
        var body = Sphere(position, LawBalls.Radius(kind), mass ?? LawBalls.Mass(kind),
            resistanceFree ? LawMaterial.Ball(kind) with { Rolling = 0f } : LawMaterial.Ball(kind), velocity, angular,
            0f, gravity ?? Gravity);
        if (!resistanceFree) _ambientLoads.Add(new(body, Vector3.Zero, LawBalls.Drag(kind), null));
        return body;
    }

    public GpuBodyId Box(Vector3 position, Vector3 half, float mass, LawMaterial material, Quaternion? rotation = null,
        Vector3 velocity = default, Vector3 angular = default, float? gravity = null) =>
        Body(RigidMotionKind.Dynamic, ColliderShapeKind.Box, position, rotation ?? Quaternion.Identity, 0f, half, mass, material,
            velocity, angular, 0f, gravity ?? Gravity, default);

    /// <summary>The compiler's stock Domino tile: its declared extents, mass and material.</summary>
    public GpuBodyId Domino(Vector3 position, Quaternion? rotation = null, Vector3 angular = default, float? gravity = null)
        => Box(position, LawTile.HalfExtents, LawTile.Mass, LawMaterial.Domino, rotation, angular: angular, gravity: gravity);

    public GpuBodyId StaticBox(Vector3 position, Vector3 half, Quaternion? rotation = null, LawMaterial? material = null,
        Vector3 colliderOffset = default) =>
        Body(RigidMotionKind.Static, ColliderShapeKind.Box, position, rotation ?? Quaternion.Identity, 0f, half, 0f,
            material ?? LawMaterial.Bench, default, default, 0f, 0f, colliderOffset);

    public GpuBodyId StaticSphere(Vector3 position, float radius, Quaternion rotation, LawMaterial material) =>
        Body(RigidMotionKind.Static, ColliderShapeKind.Sphere, position, rotation, radius, default, 0f, material, default, default, 0f, 0f,
            default);

    /// <summary>A static plane through <paramref name="point"/> whose normal is +Y turned by <paramref name="rotation"/> (a tilted floor).</summary>
    public GpuBodyId StaticPlane(Vector3 point, Quaternion rotation, LawMaterial material) =>
        Body(RigidMotionKind.Static, ColliderShapeKind.Plane, point, rotation, 0f, default, 0f, material, default, default, 0f, 0f, default);

    /// <summary>A static hollow collider (engine-hollow-shapes): a Tube, Frustum or Torus with its declared radius lane and its three
    /// half-extent lanes, at the body's origin.</summary>
    public GpuBodyId StaticHollow(ColliderShapeKind shape, Vector3 position, Quaternion rotation, float radius, Vector3 lanes,
        LawMaterial material)
    {
        var id = new GpuBodyId(_next++);
        var x = WorkshopInput.Position((float)(position.X)); var y = WorkshopInput.Position((float)(position.Y)); var z = WorkshopInput.Position((float)(position.Z));
        _bodies.Add(new(id, id, RigidMotionKind.Static, new(x.Cell, y.Cell, z.Cell), new(x.Local, y.Local, z.Local),
            CanonicalRotation.Normalize(rotation.X, rotation.Y, rotation.Z, rotation.W), default, default, new(0f), default, new(0f), default));
        var collider = new GpuColliderId(_next++);
        _colliderOf[id] = collider;
        _colliders.Add(new(collider, id, Material(material), shape, RigidLocalPose.Identity, new(radius), new(lanes.X, lanes.Y, lanes.Z)));
        return id;
    }

    public GpuBodyId DynamicHollow(ColliderShapeKind shape, Vector3 position, Quaternion rotation, float radius, Vector3 lanes,
        LawMaterial material, float mass, Vector3 moments, Vector3 velocity = default, float gravity = 0f, Vector3 angular = default)
    {
        var id = StaticHollow(shape, position, rotation, radius, lanes, material);
        var index = _bodies.FindIndex(body => body.Id == id);
        _bodies[index] = _bodies[index] with { Motion = RigidMotionKind.Dynamic, Mass = new(mass),
            Gravity = new(0, gravity, 0), Velocity = new(velocity.X, velocity.Y, velocity.Z),
            AngularVelocity = new(angular.X, angular.Y, angular.Z) };
        DeclareMassFrame(id, moments);
        return id;
    }

    public void OrientationSensor(GpuBodyId body, Quaternion initial, double degrees) =>
        _orientationSensors.Add(new(new(_next++), body, CanonicalRotation.Normalize(initial.X, initial.Y, initial.Z, initial.W),
            OrientationThreshold.Degrees((float)(degrees))));

    public GpuContactWorkId ContactWork(GpuBodyId owner, BodyTargetSet targets, float targetSpeed, float preload, float threshold,
        uint cooldown, EnergyStoreId? sharedStore = null)
    {
        var id = new GpuContactWorkId(_next++);
        var store = sharedStore ?? new EnergyStoreId(_next++);
        if (sharedStore is null) _energyStores.Add(new(store, owner, new(preload), new(preload), new(float.MaxValue)));
        _contactWorks.Add(new(id, owner, targets, new(targetSpeed), store, new(threshold), cooldown));
        return id;
    }

    /// <summary>A store-less work, the repeating qualified hit: <c>TargetSpeed</c> 0 and no store (Multi-Domain §1).</summary>
    public GpuContactWorkId StorelessContactWork(GpuBodyId owner, BodyTargetSet targets, float threshold, uint cooldown)
    {
        var id = new GpuContactWorkId(_next++);
        _contactWorks.Add(new(id, owner, targets, new(0f), null, new(threshold), cooldown));
        return id;
    }

    /// <summary>The store <paramref name="work"/> pays from.</summary>
    public EnergyStoreId StoreOf(GpuContactWorkId work) =>
        _contactWorks.Single(value => value.Id == work).Store ?? throw new InvalidOperationException("The work has no store.");

    private readonly List<ResidenceSensorDeclaration> _residence = [];
    /// <summary>A ±1 m centre-in-volume residence sensor on <paramref name="frame"/> at <paramref name="offset"/>, watching
    /// <paramref name="target"/> (limit 2 m/s, dwell 0.02 s).</summary>
    public GpuSensorId Residence(GpuBodyId frame, GpuBodyId target, Vector3 offset) =>
        Residence(frame, new(BodyTargetKind.NamedBody, target), offset, new(-1f), new(1f), 2f, .02f, ResidenceOccupancy.CentreInVolume);

    /// <summary>A residence sensor on <paramref name="frame"/> at <paramref name="offset"/> (frame axes): its local box, speed limit
    /// (m/s), dwell (s), occupancy rule and target selector.</summary>
    public GpuSensorId Residence(GpuBodyId frame, BodyTargetSet targets, Vector3 offset, Vector3 minimum, Vector3 maximum,
        float speedLimit, float dwell, ResidenceOccupancy occupancy)
    {
        var id = new GpuSensorId(_next++);
        _residence.Add(new(id, frame, targets, new(new(offset.X, offset.Y, offset.Z), CanonicalRotation.Identity),
            new(minimum.X, minimum.Y, minimum.Z), new(maximum.X, maximum.Y, maximum.Z), new(speedLimit), new(dwell),
            SensorParticipation.Enabled, occupancy));
        return id;
    }


    private readonly List<ChamberRegionDeclaration> _chambers = [];
    private readonly List<PassageSensorDeclaration> _passages = [];
    /// <summary>A passage aperture on <paramref name="frame"/> at <paramref name="offset"/>, turned by <paramref name="rotation"/> (its
    /// local +X is the forward direction), with its radius, rearm clearance and minimum crossing speed (m, m, m/s).</summary>
    public GpuPassageSensorId Passage(GpuBodyId frame, Vector3 offset, Quaternion rotation, float radius, float rearm, float minimum)
    {
        var id = new GpuPassageSensorId(_next++);
        _passages.Add(new(id, frame, new(new(offset.X, offset.Y, offset.Z),
            CanonicalRotation.Normalize(rotation.X, rotation.Y, rotation.Z, rotation.W)), new(radius), new(rearm), new(minimum)));
        return id;
    }

    private readonly List<FiniteWorkActuatorDeclaration> _actuators = [];

    /// <summary>A finite-work actuator on <paramref name="frame"/> releasing <paramref name="payload"/> from a chamber region: a cylinder
    /// (r, h, r) leaving through +Y unless the region's shape, half extents and exit face are stated.</summary>
    public FiniteWorkActuatorId FiniteWork(GpuBodyId frame, GpuBodyId payload, float capacity, float initial,
        Vector3? regionCentre = null, BodyTargetSet? targets = null, Quaternion? regionRotation = null,
        Vector3? regionHalfExtents = null, float maximumWidth = .84f, float containmentAllowance = .001f, float maximumRelativeSpeed = 1f,
        EnergyStoreId? sharedStore = null, float targetSpeed = 12f, float minimumWidth = .6f,
        ColliderShapeKind regionShape = ColliderShapeKind.Cylinder, BoxFace regionExit = BoxFace.PositiveY)
    {
        var rotation = regionRotation ?? Quaternion.Identity;
        var half = regionHalfExtents ?? new Vector3(.48f, .55f, .48f);
        var store = sharedStore ?? new EnergyStoreId(_next++);
        var region = new ChamberRegionId(_next++);
        var actuator = new FiniteWorkActuatorId(_next++);
        if (sharedStore is null) _energyStores.Add(new(store, frame, new(capacity), new(initial), new(30f)));
        _chambers.Add(new(region, frame, _colliderOf[frame], targets ?? new(BodyTargetKind.NamedBody, payload),
            new(new((regionCentre ?? Vector3.Zero).X, (regionCentre ?? Vector3.Zero).Y, (regionCentre ?? Vector3.Zero).Z), CanonicalRotation.Normalize(rotation.X, rotation.Y, rotation.Z, rotation.W)),
            regionShape, new(half.X, half.Y, half.Z), regionExit, minimumWidth, maximumWidth, containmentAllowance, maximumRelativeSpeed,
            SensorParticipation.Enabled));
        _actuators.Add(new(actuator, store, region, new(targetSpeed), .02f));
        return actuator;
    }

    public PrismaticConstraintId Prismatic(GpuBodyId a, GpuBodyId b, ConstraintFrame frameA, ConstraintFrame frameB, float lower,
        float upper, float stiffness, float damping, ConnectedCollision collision)
    {
        var id = new PrismaticConstraintId(_next++);
        _prismatics.Add(new(id, a, b, frameA, frameB, lower, upper, stiffness, damping, collision));
        return id;
    }

    /// <summary>Declares a supplied drive on <paramref name="joint"/> (C-Gate).</summary>
    public void Drive(PrismaticConstraintId joint, float target, float maxSpeed, float stoppingAcceleration, float maxEffort, float maxPower) =>
        _drives.Add(new(joint, target, maxSpeed, stoppingAcceleration, maxEffort, maxPower));
    private readonly List<PrismaticDriveDeclaration> _drives = [];

    /// <summary>A compliant surface (Story 10.5) on a static frame body: footprint half extents, rest height, stroke and arrival depth in
    /// the frame, tension (N/m) and damping ratio. No frame geometry is implied; the scene supplies whatever colliders it needs.</summary>
    public CompliantSurfaceId CompliantSurface(GpuBodyId frame, float halfX, float halfZ, float rest, float stroke, float arrivalDepth,
        float tension, float damping)
    {
        var id = new CompliantSurfaceId(_next++);
        _compliantSurfaces.Add(new(id, frame, halfX, halfZ, rest, stroke, arrivalDepth, tension, damping));
        return id;
    }
    private readonly List<CompliantSurfaceDeclaration> _compliantSurfaces = [];

    /// <summary>A planar guide (bounded descending-only centring) on <paramref name="frame"/> at its origin, holding every dynamic body:
    /// its local box, support height and margin and maximum acceleration.</summary>
    public void Guide(GpuBodyId frame, Vector3 minimum, Vector3 maximum, float supportHeight, float supportMargin, float maximumAcceleration) =>
        _guides.Add(new(new(_next++), frame, new BodyTargetSet(BodyTargetKind.AllDynamic, default), RigidLocalPose.Identity,
            new(minimum.X, minimum.Y, minimum.Z), new(maximum.X, maximum.Y, maximum.Z), new(supportHeight), new(supportMargin),
            new(maximumAcceleration)));
    private readonly List<PlanarGuideDeclaration> _guides = [];

    /// <summary>A generic revolute joint (Story 10.3b): free about the frames' shared local Z, limited to [lower, upper] or continuous
    /// (engine-revolute-drive), with the declared Coulomb friction torque and an axial spring of <paramref name="stiffness"/> (N·m/rad,
    /// about the frames' aligned angle; limited travel only) and damping <paramref name="damping"/> (N·m·s/rad), none by default.</summary>
    public RevoluteConstraintId Revolute(GpuBodyId a, GpuBodyId b, ConstraintFrame frameA, ConstraintFrame frameB, float lower, float upper,
        float frictionTorque, ConnectedCollision collision = ConnectedCollision.Disabled, RevoluteTravel travel = RevoluteTravel.Limited,
        float stiffness = 0f, float damping = 0f)
    {
        var id = new RevoluteConstraintId(_next++);
        _revolutes.Add(new(id, a, b, frameA, frameB, lower, upper, travel, stiffness, damping, frictionTorque, collision));
        return id;
    }
    private readonly List<RevoluteConstraintDeclaration> _revolutes = [];
    private readonly List<DrivenSurfaceDeclaration> _drivenSurfaces = [];
    public void DrivenSurface(GpuBodyId carrier, RevoluteConstraintId source, Vector3 direction, float travel) =>
        _drivenSurfaces.Add(new(new(_next++), carrier, _colliderOf[carrier], BoxFace.PositiveX, source, direction, travel));

    /// <summary>Declares a supplied velocity drive on <paramref name="joint"/> (engine-revolute-drive) rated at
    /// <paramref name="maxSpeed"/> (rad/s; ENGINE-ROW-KERNEL, the revolute drive's required maximum speed).</summary>
    public void RevoluteDrive(RevoluteConstraintId joint, float targetSpeed, float maxTorque, float maxSpeed) =>
        _revoluteDrives.Add(new(joint, targetSpeed, maxTorque, maxSpeed));
    private readonly List<RevoluteDriveDeclaration> _revoluteDrives = [];
    private readonly List<MechanicalTransmissionDeclaration> _transmissions = [];
    public void Transmission(ConstraintCoordinateReference source, ConstraintCoordinateReference target, float ratio) =>
        _transmissions.Add(new(new(_next++), source, target, ratio, TransmissionConstraintKind.Bilateral));

    /// <summary>A timed bilateral transmission (a clutch) owned by <paramref name="owner"/>: engaged only once its supply has been
    /// closed for <paramref name="closeSeconds"/>, open as soon as it opens. Its supply is a consumer node naming the returned identity
    /// (<see cref="Consumer"/> with <see cref="SupplyConsumer.Transmission"/>).</summary>
    public MechanicalTransmissionId Clutch(GpuBodyId owner, ConstraintCoordinateReference source, ConstraintCoordinateReference target,
        float ratio, float closeSeconds)
    {
        var id = new MechanicalTransmissionId(_next++);
        _transmissions.Add(new(id, source, target, ratio, TransmissionConstraintKind.Bilateral, closeSeconds, owner));
        return id;
    }

    public PrismaticRetentionId Retain(GpuBodyId owner, RevoluteConstraintId shaft, PrismaticConstraintId slider, float lead, float initial = 0f)
    {
        var id = new PrismaticRetentionId(_next++);
        _transmissions.Add(new(new(_next++), new(shaft), new(slider), lead,
            TransmissionConstraintKind.NonPositiveVelocity, Owner: owner, Retention: id, InitialRetentionCoordinate: initial));
        return id;
    }

    /// <summary>An electrical source owned by <paramref name="owner"/> and its supply graph source node: a full store of
    /// <paramref name="capacity"/> J (by default an ample 1000 J) rated <paramref name="power"/> W (by default 100 W).</summary>
    public ElectricalSourceDeclaration Source(GpuBodyId owner, ElectricalEnable enabled = ElectricalEnable.Enabled, float power = 100f,
        float capacity = 1000f)
    {
        var source = new ElectricalSourceDeclaration(new(_next++), owner, new(capacity), new(power), 1f, enabled, ElectricalSourcePayment.Store);
        _sources.Add(source);
        _supplyNodes.Add(new(new(_next++), owner, SupplyNodeKind.Source, source.Id));
        return source;
    }

    /// <summary>An unlimited electrical source owned by <paramref name="owner"/> (D4): no store, rated <paramref name="power"/> W.</summary>
    public ElectricalSourceDeclaration UnlimitedSource(GpuBodyId owner, float power)
    {
        var source = new ElectricalSourceDeclaration(new(_next++), owner, new(0f), new(power), 0f, ElectricalEnable.Enabled,
            ElectricalSourcePayment.Unlimited);
        _sources.Add(source);
        _supplyNodes.Add(new(new(_next++), owner, SupplyNodeKind.Source, source.Id));
        return source;
    }

    /// <summary>A store node on <paramref name="owner"/> naming energy store <paramref name="store"/> (D1).</summary>
    public SupplyNodeId StoreNode(GpuBodyId owner, EnergyStoreId store)
    {
        var node = new SupplyNodeId(_next++);
        _supplyNodes.Add(new(node, owner, SupplyNodeKind.Store, Store: store));
        return node;
    }

    /// <summary>A consumer node on <paramref name="owner"/> driving <paramref name="drives"/>, wired to <paramref name="source"/>'s
    /// owner through PowerIn when one is given (otherwise never supplied).</summary>
    public void Consumer(GpuBodyId owner, ElectricalSourceDeclaration? source, params SupplyConsumer[] drives)
    {
        var consumerId = new SupplyNodeId(_next++);
        _supplyNodes.Add(new(consumerId, owner, SupplyNodeKind.Consumer, Consumers: [.. drives]));
        if (source is { } wired)
        {
            var sourceNode = _supplyNodes.Single(node => node.Owner == wired.Owner && node.Kind == SupplyNodeKind.Source).Id;
            _supplyEdges.Add(new(sourceNode, consumerId, CuriousContraptions.Abstractions.Electrical.SupplyTerminal.PowerIn));
        }
    }

    /// <summary>The supply graph node of <paramref name="source"/>.</summary>
    public SupplyNodeId NodeOf(ElectricalSourceDeclaration source) => _supplyNodes.Single(node => node.Source == source.Id).Id;

    /// <summary>A two-input logic gate node on <paramref name="owner"/> applying <paramref name="operation"/> with
    /// <paramref name="condition"/> on its first input (the second stays unpowered), powered through PowerIn by each of <paramref name="powerIn"/>.</summary>
    public SupplyNodeId Gate(GpuBodyId owner, CuriousContraptions.Abstractions.Electrical.LogicGateOperation operation, SupplyNodeId condition,
        params SupplyNodeId[] powerIn)
    {
        var gate = new SupplyNodeId(_next++);
        _supplyNodes.Add(new(gate, owner, SupplyNodeKind.LogicGate, Operation: operation, InputCount: 2));
        _supplyEdges.Add(new(condition, gate, CuriousContraptions.Abstractions.Electrical.SupplyTerminal.Input, 0));
        _supplyEdges.AddRange(powerIn.Select(node =>
            new SupplyEdge(node, gate, CuriousContraptions.Abstractions.Electrical.SupplyTerminal.PowerIn)));
        return gate;
    }

    /// <summary>A contact node on <paramref name="owner"/> powered through PowerIn by each of <paramref name="suppliers"/>; a law test
    /// holds its closure (<see cref="HeldControls.Contacts"/>).</summary>
    public SupplyNodeId Contact(GpuBodyId owner, params SupplyNodeId[] suppliers)
    {
        var contact = new SupplyNodeId(_next++);
        _supplyNodes.Add(new(contact, owner, SupplyNodeKind.Contact));
        _supplyEdges.AddRange(suppliers.Select(supplier =>
            new SupplyEdge(supplier, contact, CuriousContraptions.Abstractions.Electrical.SupplyTerminal.PowerIn)));
        return contact;
    }

    /// <summary>A coordinate-endpoint contact node on <paramref name="owner"/>, closed by <paramref name="joint"/> at
    /// <paramref name="endpoint"/> and powered through PowerIn by <paramref name="supplier"/>; the law harness refuses it
    /// (<see cref="SupplyRoutes.Compose"/>).</summary>
    public SupplyNodeId EndpointContact(GpuBodyId owner, SupplyNodeId supplier, PrismaticConstraintId joint,
        CuriousContraptions.Abstractions.CoordinateEndpoint endpoint)
    {
        var contact = new SupplyNodeId(_next++);
        _supplyNodes.Add(new(contact, owner, SupplyNodeKind.Contact, CoordinateContact: new(joint, endpoint)));
        _supplyEdges.Add(new(supplier, contact, CuriousContraptions.Abstractions.Electrical.SupplyTerminal.PowerIn));
        return contact;
    }

    /// <summary>A consumer node on <paramref name="owner"/> driving <paramref name="drives"/>, fed through PowerIn by the node
    /// <paramref name="supplier"/>.</summary>
    public void ConsumerFedBy(GpuBodyId owner, SupplyNodeId supplier, params SupplyConsumer[] drives)
    {
        var consumer = new SupplyNodeId(_next++);
        _supplyNodes.Add(new(consumer, owner, SupplyNodeKind.Consumer, Consumers: [.. drives]));
        _supplyEdges.Add(new(supplier, consumer, CuriousContraptions.Abstractions.Electrical.SupplyTerminal.PowerIn));
    }
    private readonly List<ElectricalSourceDeclaration> _sources = [];
    public void StoreConsumer(GpuBodyId owner, ElectricalSourceDeclaration source, EnergyStoreId store)
    {
        var consumer = new SupplyNodeId(_next++);
        _supplyNodes.Add(new(consumer, owner, SupplyNodeKind.Consumer, Storages: [store]));
        _storageBindings.Add(new(source.Id, store, consumer));
        var provider = _supplyNodes.Single(node => node.Source == source.Id).Id;
        _supplyEdges.Add(new(provider, consumer, CuriousContraptions.Abstractions.Electrical.SupplyTerminal.PowerIn));
    }

    /// <summary>A consumer node on <paramref name="owner"/> with a standing draw of <paramref name="watts"/> (D5), bound to and fed
    /// through PowerIn by <paramref name="source"/>. Returns the consumer's node.</summary>
    public SupplyNodeId StandingDraw(GpuBodyId owner, ElectricalSourceDeclaration source, float watts)
    {
        var consumer = new SupplyNodeId(_next++);
        _supplyNodes.Add(new(consumer, owner, SupplyNodeKind.Consumer, StandingDraw: new(watts)));
        _standingDraws.Add(new(source.Id, consumer, new(watts)));
        _supplyEdges.Add(new(NodeOf(source), consumer, CuriousContraptions.Abstractions.Electrical.SupplyTerminal.PowerIn));
        return consumer;
    }

    private readonly List<ElectricalStorageBinding> _storageBindings = [];
    private readonly List<StandingDrawBinding> _standingDraws = [];
    private readonly List<SupplyNodeDeclaration> _supplyNodes = [];
    private readonly List<SupplyEdge> _supplyEdges = [];

    public void DeclareMassFrame(GpuBodyId body, Vector3 moments, Vector3 centre = default, Quaternion? principalFrame = null)
    {
        var index = _bodies.FindIndex(value => value.Id == body);
        if (index < 0) throw new ArgumentException("Mass frame owner is absent.");
        var q = principalFrame ?? Quaternion.Identity;
        _bodies[index] = _bodies[index] with { MassProperties = new(new(centre.X, centre.Y, centre.Z),
            new(q.X, q.Y, q.Z, q.W), new(moments.X), new(moments.Y), new(moments.Z)) };
    }

    /// <summary>Admits the scene. Every declared drive must be consumed by exactly one consumer node; unless
    /// <paramref name="consumeUnnamedDrives"/> is false, each drive no explicit <see cref="Consumer"/> names gets one, without a route,
    /// on its joint's base (engine-direct tests then close its slot through <see cref="LawWorld.Step"/>'s supplied flag).</summary>
    private readonly List<TensileSpanDeclaration> _tensileSpans = [];
    public void Tensile(GpuBodyId a, GpuBodyId b, float maximum) =>
        _tensileSpans.Add(new(new(_next++), new(_next++), 0, a, Vector3.Zero, b, Vector3.Zero, maximum, true));

    public LawWorld Admit(SimulationCadence cadence = SimulationCadence.Hz120, bool consumeUnnamedDrives = true)
    {
        var nodes = new List<SupplyNodeDeclaration>(_supplyNodes);
        var edges = new List<SupplyEdge>(_supplyEdges);
        var sources = new List<ElectricalSourceDeclaration>(_sources);
        if (consumeUnnamedDrives)
        {
            var named = nodes.Where(node => !node.Consumers.IsDefault).SelectMany(node => node.Consumers).ToHashSet();
            var unnamed = _drives.Select(drive => (Joint: _prismatics.Where(joint => joint.Id == drive.Joint).Select(joint => joint.BodyA),
                    Consumer: SupplyConsumer.Prismatic(drive.Joint)))
                .Concat(_revoluteDrives.Select(drive => (Joint: _revolutes.Where(joint => joint.Id == drive.Joint).Select(joint => joint.BodyA),
                    Consumer: SupplyConsumer.Revolute(drive.Joint))))
                .Where(pair => pair.Joint.Any() && !named.Contains(pair.Consumer))
                .GroupBy(pair => pair.Joint.Single(), pair => pair.Consumer).ToArray();
            if (unnamed.Length > 0)
            {
                // One ample source, owned by the first unnamed drive's base, pays every drive no explicit consumer names through
                // PowerIn, so a supplied step closes each route as the compiled supply graph would (ENGINE-ROW-KERNEL ruling R1: a drive
                // with no closed source is off).
                var source = new ElectricalSourceDeclaration(new(_next++), unnamed[0].Key, new(1000f), new(100f), 1f, ElectricalEnable.Enabled,
                    ElectricalSourcePayment.Store);
                var sourceNode = new SupplyNodeDeclaration(new(_next++), unnamed[0].Key, SupplyNodeKind.Source, source.Id);
                sources.Add(source);
                nodes.Add(sourceNode);
                foreach (var owner in unnamed)
                {
                    var index = nodes.FindIndex(node => node.Owner == owner.Key && node.Kind == SupplyNodeKind.Consumer);
                    if (index < 0)
                    {
                        nodes.Add(new(new(_next++), owner.Key, SupplyNodeKind.Consumer, Consumers: [.. owner]));
                        index = nodes.Count - 1;
                    }
                    else nodes[index] = nodes[index] with { Consumers = nodes[index].Consumers.AddRange(owner) };
                    var consumer = nodes[index].Id;
                    if (!edges.Any(edge => edge.Target == consumer))
                        edges.Add(new(sourceNode.Id, consumer, CuriousContraptions.Abstractions.Electrical.SupplyTerminal.PowerIn));
                }
            }
        }
        var scene = new PhysicsSceneDeclaration(new(1, 2), _next, [.. _bodies], [.. _colliders], [.. _materials], [.. _residence], [.. _guides],
            triggers: [.. _triggers], contactLoadSensors: [.. _contactLoads], contactWorks: [.. _contactWorks], energyStores: [.. _energyStores], chamberRegions: [.. _chambers], finiteWorkActuators: [.. _actuators], orientationSensors: [.. _orientationSensors], prismatics: [.. _prismatics],
            prismaticDrives: [.. _drives], tensileSpans: [.. _tensileSpans], revolutes: [.. _revolutes], compliantSurfaces: [.. _compliantSurfaces],
            electricalSources: [.. sources], electricalBindings: [.. _storageBindings], supplyNodes: [.. nodes], supplyEdges: [.. edges], revoluteDrives: [.. _revoluteDrives], transmissions: [.. _transmissions], drivenSurfaces: [.. _drivenSurfaces], ambientLoads: [.. _ambientLoads],
            airflowSources: [.. _airflowSources], airflowReceivers: [.. _airflowTargets], rotaryAirflowCaptures: [.. _rotaryCaptures],
            integrityObservers: [.. _integrityObservers], contactTouches: [.. _contactTouches], passageSensors: [.. _passages],
            standingDraws: [.. _standingDraws.OrderBy(draw => draw.Source.Value).ThenBy(draw => draw.Route.Value)]);
        return new(scene, PhysicsGpuAbi.Admission(scene, new(1), new(cadence, PhysicalStepProfile.Canonical480Hz, new(1))), cadence);
    }
}

/// <summary>One committed body state read from the engine's world bytes at the named ABI offsets.</summary>
internal readonly record struct LawBody(Vector3 Position, Quaternion Rotation, Vector3 Velocity, Vector3 Angular, CellOrigin Cell,
    LocalPosition Local)
{
    /// <summary>Tilt of the body's local +Y axis from world up, in degrees.</summary>
    public float Tilt => MathF.Acos(Math.Clamp(1 - 2 * (Rotation.X * Rotation.X + Rotation.Z * Rotation.Z), -1f, 1f)) * 180 / MathF.PI;
    /// <summary>Double-precision lengths of the committed f32 lanes, as the harness measured them.</summary>
    public double Speed => Math.Sqrt((double)Velocity.X * Velocity.X + (double)Velocity.Y * Velocity.Y + (double)Velocity.Z * Velocity.Z);
    public double Spin => Math.Sqrt((double)Angular.X * Angular.X + (double)Angular.Y * Angular.Y + (double)Angular.Z * Angular.Z);
    public bool Finite => float.IsFinite(Position.X + Position.Y + Position.Z + Rotation.X + Rotation.Y + Rotation.Z + Rotation.W +
        Velocity.X + Velocity.Y + Velocity.Z + Angular.X + Angular.Y + Angular.Z);
}

internal sealed class LawState(IPhysicsSceneDeclaration scene, byte[] world, PhysicsInteractionSnapshot interactions)
{
    public byte[] World => world;
    public PhysicsInteractionSnapshot Interactions => interactions;
    public LawBody this[GpuBodyId id] => Read(scene, world, id);
    /// <summary>Whether dynamic body <paramref name="id"/> is committed asleep (its world record's <c>BodySleepPhase</c>).</summary>
    public bool Asleep(GpuBodyId id) => (BodySleepPhase)BinaryPrimitives.ReadUInt32LittleEndian(
        world.AsSpan(scene.Layout.GetBodyOffset(id) + PhysicsGpuAbi.BodySleepPhaseOffset)) == BodySleepPhase.Asleep;

    public static LawBody Read(IPhysicsSceneDeclaration scene, byte[] world, GpuBodyId id)
    {
        var o = scene.Layout.GetBodyOffset(id);
        int I(int at) => BinaryPrimitives.ReadInt32LittleEndian(world.AsSpan(o + at));
        float F(int at) => BinaryPrimitives.ReadSingleLittleEndian(world.AsSpan(o + at));
        var cell = new CellOrigin(I(PhysicsGpuAbi.BodyCellOffset), I(PhysicsGpuAbi.BodyCellOffset + 4), I(PhysicsGpuAbi.BodyCellOffset + 8));
        var local = new LocalPosition(F(PhysicsGpuAbi.BodyLocalOffset), F(PhysicsGpuAbi.BodyLocalOffset + 4), F(PhysicsGpuAbi.BodyLocalOffset + 8));
        return new(new((cell.X + local.X) / 16f, (cell.Y + local.Y) / 16f, (cell.Z + local.Z) / 16f),
            new(F(PhysicsGpuAbi.BodyRotationOffset), F(PhysicsGpuAbi.BodyRotationOffset + 4), F(PhysicsGpuAbi.BodyRotationOffset + 8),
                F(PhysicsGpuAbi.BodyRotationOffset + PhysicsGpuAbi.RotationWOffset)),
            new(F(PhysicsGpuAbi.BodyVelocityOffset), F(PhysicsGpuAbi.BodyVelocityOffset + 4), F(PhysicsGpuAbi.BodyVelocityOffset + 8)),
            new(F(PhysicsGpuAbi.BodyAngularVelocityOffset), F(PhysicsGpuAbi.BodyAngularVelocityOffset + 4),
                F(PhysicsGpuAbi.BodyAngularVelocityOffset + 8)),
            cell, local);
    }
}

internal sealed class LawWorld(IPhysicsSceneDeclaration scene, byte[] admitted, SimulationCadence cadence)
{
    public IPhysicsSceneDeclaration Scene => scene;
    public byte[] Admitted => admitted;
    public PhysicsInteractionSnapshot InitialInteractions { get; set; } = PhysicsInteractionSnapshot.Empty;
    public int TicksPerSecond => cadence switch
    {
        SimulationCadence.Hz60 => 60, SimulationCadence.Hz120 => 120, SimulationCadence.Hz240 => 240,
        _ => throw new ArgumentOutOfRangeException(nameof(cadence), cadence, "Unknown cadence."),
    };
    public LawBody Initial(GpuBodyId id) => LawState.Read(scene, admitted, id);

    private int Body(GpuBodyId id) => scene.Layout.GetBodyOffset(id);

    /// <summary>Sets an admitted velocity beyond the declaration bound (the envelope facts start outside it).</summary>
    public void SetVelocity(GpuBodyId id, Vector3 velocity, Vector3 angular)
    {
        var o = Body(id);
        for (var axis = 0; axis < 3; axis++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(admitted.AsSpan(o + PhysicsGpuAbi.BodyVelocityOffset + axis * 4),
                axis == 0 ? velocity.X : axis == 1 ? velocity.Y : velocity.Z);
            BinaryPrimitives.WriteSingleLittleEndian(admitted.AsSpan(o + PhysicsGpuAbi.BodyAngularVelocityOffset + axis * 4),
                axis == 0 ? angular.X : axis == 1 ? angular.Y : angular.Z);
        }
    }

    public void SetLocal(GpuBodyId id, CellOrigin cell, LocalPosition local)
    {
        var o = Body(id);
        BinaryPrimitives.WriteInt32LittleEndian(admitted.AsSpan(o + PhysicsGpuAbi.BodyCellOffset), cell.X);
        BinaryPrimitives.WriteInt32LittleEndian(admitted.AsSpan(o + PhysicsGpuAbi.BodyCellOffset + 4), cell.Y);
        BinaryPrimitives.WriteInt32LittleEndian(admitted.AsSpan(o + PhysicsGpuAbi.BodyCellOffset + 8), cell.Z);
        BinaryPrimitives.WriteSingleLittleEndian(admitted.AsSpan(o + PhysicsGpuAbi.BodyLocalOffset), local.X);
        BinaryPrimitives.WriteSingleLittleEndian(admitted.AsSpan(o + PhysicsGpuAbi.BodyLocalOffset + 4), local.Y);
        BinaryPrimitives.WriteSingleLittleEndian(admitted.AsSpan(o + PhysicsGpuAbi.BodyLocalOffset + 8), local.Z);
    }

    /// <summary>Writes a committed position into the world after admission: a state a Run can reach (a turn within a tick carries one
    /// body millimetres into another, initial-overlap-refusal run log E8), not an authored start, which admission refuses when two
    /// bodies start inside each other. Its cell remainder is canonical, [-0.5, 0.5).</summary>
    public void Place(GpuBodyId id, Vector3 position)
    {
        var cells = position * 16f;
        var cell = new CellOrigin((int)MathF.Floor(cells.X + .5f), (int)MathF.Floor(cells.Y + .5f), (int)MathF.Floor(cells.Z + .5f));
        SetLocal(id, cell, new(cells.X - cell.X, cells.Y - cell.Y, cells.Z - cell.Z));
    }

    /// <summary>The tick inputs for the tick after <paramref name="committed"/>: the device's composition of that committed world with
    /// the controls <paramref name="held"/> holds (<see cref="SupplyRoutes.Compose"/>).</summary>
    public PhysicsTickInputs Inputs(ReadOnlySpan<byte> committed, HeldControls held) => SupplyRoutes.Compose(scene, committed, held);

    /// <summary>The controls <see cref="Step"/> holds: none when supplied, so every source keeps its committed enable; otherwise every
    /// source held off, the device's source-enable controls switched off, so no route closes and no electrical lane is paid.</summary>
    public HeldControls Held(bool supplied) => supplied ? HeldControls.None : HeldControls.EverySourceOff(scene);

    /// <summary>Setup precondition (docs/testing-guidance.md, setup preconditions): each drive slot in <paramref name="slots"/> is
    /// paid by at least one source on the admitted world under <paramref name="held"/>, so a test that closes it tests the drive, not a
    /// wiring mistake. Checked once before tick 1, never per tick: a route that opens mid-Run is behaviour.</summary>
    public void RequireClosedRoutes(HeldControls held, params int[] slots)
    {
        var routes = Inputs(admitted, held).DriveSources;
        foreach (var slot in slots)
            if (slot < 0 || slot >= routes.Length)
                throw new InvalidOperationException($"Setup precondition: drive slot {slot} does not exist; the scene has {routes.Length} drive slots.");
            else if (routes[slot].Length == 0)
                throw new InvalidOperationException($"Setup precondition: drive slot {slot} is closed but its route reaches no source.");
    }

    /// <summary>Steps a new engine, admitted with the scene's driven surfaces as the device admits them, from the admitted world;
    /// <paramref name="prepare"/> sees that engine before the first tick (to install a diagnostic hook or keep it for reading).
    /// No engine outlives its Run. Every committed cell remainder of every dynamic body is checked to be canonical, [-0.5, 0.5), on
    /// every tick (the host rejects a remainder that rounds to 0.5). Each tick's inputs are composed from the world before it, as the
    /// device composes them; <paramref name="edit"/>, given the tick, the world before it and those inputs, may change them as a run
    /// control would (a drive target, a source enable, an airflow enable). At each tick <paramref name="discard"/> names, the engine
    /// first advances a candidate that is observed through <paramref name="discarded"/> and thrown away as the device discards one
    /// (the committed world and interactions stay as they were and the engine's carried state rolls back,
    /// <c>DiscardCarriedState</c>), then advances the tick again; every committed tick keeps its carried state (<c>KeepCarriedState</c>),
    /// as the device's commit does. <paramref name="hold"/>, when given, replaces the controls <see cref="Held"/> derives from
    /// <paramref name="supplied"/> (a scene with a contact node holds its closure there).</summary>
    public LawState Step(int ticks, Action<int, LawState>? observe = null, bool supplied = false,
        Action<WorkshopPhysicsEngine>? prepare = null, Func<int, byte[], PhysicsTickInputs, PhysicsTickInputs>? edit = null,
        Func<int, bool>? discard = null, Action<int, LawState>? discarded = null, HeldControls? hold = null)
    {
        var engine = new WorkshopPhysicsEngine(scene.DrivenSurfaces);
        prepare?.Invoke(engine);
        var source = (byte[])admitted.Clone();
        var candidate = new byte[source.Length];
        var interactions = InitialInteractions;
        var held = hold ?? Held(supplied);
        for (var tick = 1; tick <= ticks; tick++)
        {
            var inputs = Inputs(source, held);
            if (edit is not null) inputs = edit(tick, source, inputs);
            if (discard?.Invoke(tick) == true)
            {
                var staged = engine.Advance(source, candidate, inputs, interactions);
                discarded?.Invoke(tick, new(scene, candidate, staged));
                engine.DiscardCarriedState();
                Array.Clear(candidate);
            }
            interactions = engine.Advance(source, candidate, inputs, interactions);
            engine.KeepCarriedState();
            (source, candidate) = (candidate, source);
            foreach (var body in scene.Bodies)
            {
                if (body.Motion != RigidMotionKind.Dynamic) continue;
                var local = LawState.Read(scene, source, body.Id).Local;
                Assert.True(local.X is >= -.5f and < .5f && local.Y is >= -.5f and < .5f && local.Z is >= -.5f and < .5f,
                    $"tick {tick}: body {body.Id.Value} remainder {local} is not canonical");
            }
            observe?.Invoke(tick, new(scene, source, interactions));
        }
        return new(scene, (byte[])source.Clone(), interactions);
    }
}

/// <summary>
/// Story 9.4b: the rigid-body, drag, rolling-resistance and f32-velocity facts of the deleted JS-kernel harness
/// (tools/workshop-rigid-body.test.mjs), ported to step the shipped C# engine natively with the harness's own bounds.
/// </summary>
public sealed class WorkshopPhysicsLawTests
{
    private static readonly float BenchY = LawScene.BenchY;
    private static Vector3 At(float x, float y, float z = 0f) => new(x, y, z);
    private static Quaternion AboutZ(double degrees) => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (float)(degrees * Math.PI / 180));
    private static Quaternion AboutX(double degrees) => Quaternion.CreateFromAxisAngle(Vector3.UnitX, (float)(degrees * Math.PI / 180));
    private static float DominoHalfY => LawTile.HalfExtents.Y;
    private static float DominoHalfX => LawTile.HalfExtents.X;

    // ---- rigid body ----

    [Fact]
    public void AdmittedStaticBodiesStayFixedWhileDynamicBodiesAdvanceUnderTheirDeclaredMotion()
    {
        var scene = new LawScene(bench: false);
        var support = scene.StaticBox(At(-2, 1), new Vector3(.2f));
        var moving = scene.Sphere(At(0, 1), .2f, 1f, new(0, .1f, 0, 0),
            Vector3.UnitX, Vector3.Zero, 0, LawScene.Gravity);
        var world = scene.Admit();
        var after = world.Step(1);
        Assert.Equal(world.Initial(support), after[support]);
        var body = after[moving];
        // One 120 Hz committed interval contains four 480 Hz semi-implicit steps:
        // x = v*t, vy = g*t, y = y0 + g*h²*(1+2+3+4).
        // Sixteen f32 roundings at the 1 m scale fit below 2 micrometres.
        const float h = 1f / 480f, time = 1f / 120f, positionError = .000002f;
        Assert.InRange(body.Position.X, time - positionError, time + positionError);
        var expectedY = 1f + LawScene.Gravity * h * h * 10f;
        Assert.InRange(body.Position.Y, expectedY - positionError, expectedY + positionError);
        Assert.Equal(0f, body.Position.Z);
        Assert.Equal(1f, body.Velocity.X);
        Assert.InRange(body.Velocity.Y, LawScene.Gravity * time - 1e-6f, LawScene.Gravity * time + 1e-6f);
        Assert.Equal(0f, body.Velocity.Z);
        Assert.Equal(Quaternion.Identity, body.Rotation);
        Assert.Equal(Vector3.Zero, body.Angular);
    }

    [Theory]
    [InlineData(2u, RigidMotionKind.Static)]
    [InlineData(2u, RigidMotionKind.Dynamic)]
    [InlineData(uint.MaxValue, RigidMotionKind.Static)]
    [InlineData(uint.MaxValue, RigidMotionKind.Dynamic)]
    public void AnUndefinedMotionDiscriminantRefusesTheWholeTickWithoutChangingBodiesOrClocks(
        uint undefinedMotion, RigidMotionKind corruptedBody)
    {
        var scene = new LawScene(bench: false);
        var support = scene.StaticBox(At(-2, 1), new Vector3(.2f));
        var moving = scene.Sphere(At(0, 1), .2f, 1f, new(0, .1f, 0, 0),
            Vector3.UnitX, Vector3.Zero, 0, LawScene.Gravity);
        var world = scene.Admit();
        var engine = new WorkshopPhysicsEngine();
        var inputs = new PhysicsTickInputs([], []);
        var committed = new byte[world.Admitted.Length];
        var committedInteractions = engine.Advance(world.Admitted, committed, inputs, PhysicsInteractionSnapshot.Empty);
        Assert.Equal(PhysicsFailure.None, PhysicsGpuAbi.ReadFailure(committed));
        var fixedBefore = LawState.Read(world.Scene, committed, support);
        var movingBefore = LawState.Read(world.Scene, committed, moving);
        var source = (byte[])committed.Clone();
        var body = corruptedBody == RigidMotionKind.Static ? support : moving;
        var offset = world.Scene.Layout.GetBodyOffset(body) + PhysicsGpuAbi.BodyMotionOffset;
        // These are malformed external ABI inputs: the first undefined value and the uint endpoint.
        BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(offset), undefinedMotion);
        var candidate = new byte[source.Length];
        engine.Advance(source, candidate, inputs, committedInteractions);
        Assert.Equal(PhysicsFailure.InvalidDeclaration, PhysicsGpuAbi.ReadFailure(candidate));
        Assert.Equal(PhysicsFailure.None, PhysicsGpuAbi.ReadFailure(source));
        AssertUnadvanced(source);
        AssertUnadvanced(candidate);
        Assert.Equal(undefinedMotion, BinaryPrimitives.ReadUInt32LittleEndian(source.AsSpan(offset)));
        Assert.Equal(undefinedMotion, BinaryPrimitives.ReadUInt32LittleEndian(candidate.AsSpan(offset)));

        // The refusal must leave the same engine able to advance its valid committed world.
        engine.Advance(committed, candidate, inputs, committedInteractions);
        Assert.Equal(PhysicsFailure.None, PhysicsGpuAbi.ReadFailure(candidate));
        Assert.Equal(2ul, BinaryPrimitives.ReadUInt64LittleEndian(candidate.AsSpan(PhysicsGpuAbi.HeaderTickOffset)));
        Assert.Equal(8u, BinaryPrimitives.ReadUInt32LittleEndian(candidate.AsSpan(PhysicsGpuAbi.HeaderSourceOrdinalOffset)));
        Assert.Equal(fixedBefore, LawState.Read(world.Scene, candidate, support));
        var next = LawState.Read(world.Scene, candidate, moving);
        Assert.True(next.Position.X > movingBefore.Position.X && next.Position.Y < movingBefore.Position.Y);
        Assert.Equal(Quaternion.Identity, next.Rotation);
        Assert.Equal(Vector3.Zero, next.Angular);

        void AssertUnadvanced(byte[] value)
        {
            Assert.Equal(1ul, BinaryPrimitives.ReadUInt64LittleEndian(value.AsSpan(PhysicsGpuAbi.HeaderTickOffset)));
            Assert.Equal(4u, BinaryPrimitives.ReadUInt32LittleEndian(value.AsSpan(PhysicsGpuAbi.HeaderSourceOrdinalOffset)));
            Assert.Equal(fixedBefore, LawState.Read(world.Scene, value, support));
            Assert.Equal(movingBefore, LawState.Read(world.Scene, value, moving));
        }
    }

    [Fact]
    public void AnUprightBoxSetAboveTheBenchSettlesOnItsFaceWithinTheRestTolerances()
    {
        var scene = new LawScene();
        var tile = scene.Domino(At(0, BenchY + DominoHalfY + .01f));
        var world = scene.Admit();
        var final = world.Step(3 * world.TicksPerSecond)[tile];
        Assert.True(final.Tilt < 2, $"tilt {final.Tilt}");
        Assert.True(MathF.Sqrt(final.Position.X * final.Position.X + final.Position.Z * final.Position.Z) < .005f, $"drift {final.Position}");
        Assert.True(final.Speed < .05f && final.Spin < .05f, $"speed {final.Speed} spin {final.Spin}");
        Assert.InRange(final.Position.Y, BenchY + DominoHalfY - .0005f, BenchY + DominoHalfY + .0005f);
    }

    [Fact]
    public void ABoxTippedPastItsSupportTopplesThroughSixtyDegreesAndSettlesFlatWithoutJitter()
    {
        var scene = new LawScene();
        var tile = scene.Domino(At(0, BenchY + DominoHalfY + .0005f), angular: At(0, 0, -4));
        var world = scene.Admit();
        var passed = -1; var maximumChange = 0f; Quaternion? previous = null;
        var final = world.Step(4 * world.TicksPerSecond, (tick, state) =>
        {
            var body = state[tile];
            if (passed < 0 && body.Tilt > 60) passed = tick;
            if (tick > 3 * world.TicksPerSecond && previous is { } last)
                maximumChange = MathF.Max(maximumChange, (body.Rotation - last).Length());
            previous = body.Rotation;
        })[tile];
        Assert.InRange(passed, 1, 2 * world.TicksPerSecond);
        Assert.InRange(final.Tilt, 87f, 93f);
        Assert.True(final.Speed < .05f && final.Spin < .1f, $"rest speed {final.Speed} spin {final.Spin}");
        Assert.InRange(final.Position.Y, BenchY + DominoHalfX - .002f, BenchY + DominoHalfX + .002f);
        Assert.True(maximumChange < .002f, $"frame-to-frame quaternion change {maximumChange} over the final second");
    }

    [Fact]
    public void FrictionTurnsASlidingSphereIntoARollingOneThroughTheDeclaredInertia()
    {
        var scene = new LawScene();
        var radius = LawBalls.Radius(LawBall.Basketball);
        var ball = scene.Ball(LawBall.Basketball, At(0, BenchY + radius), velocity: At(3, 0, 0), resistanceFree: true);
        var world = scene.Admit();
        var final = world.Step(world.TicksPerSecond)[ball];
        Assert.InRange(final.Velocity.X, 1.5f, 3f);
        Assert.True(MathF.Abs(final.Angular.Z + final.Velocity.X / radius) < .3f, $"omega {final.Angular.Z} vs {-final.Velocity.X / radius}");
    }

    [Fact]
    public void ABoxOnAStaticBoxFaceHoldsThroughTheBoxBoxManifoldWithoutSinkingOrLaunching()
    {
        var top = BenchY + 2;
        var scene = new LawScene();
        scene.StaticBox(At(0, BenchY + 1), At(1.5f, 1, .125f));
        var tile = scene.Domino(At(0, top + DominoHalfY + .005f));
        var world = scene.Admit();
        var maximumY = float.MinValue;
        var final = world.Step(2 * world.TicksPerSecond, (_, state) => maximumY = MathF.Max(maximumY, state[tile].Position.Y))[tile];
        Assert.True(final.Tilt < 2, $"tilt {final.Tilt}");
        Assert.InRange(final.Position.Y, top + DominoHalfY - .001f, top + DominoHalfY + .001f);
        Assert.True(maximumY < top + DominoHalfY + .02f, $"never launched (max {maximumY})");
        Assert.True(final.Speed < .05f);
        // Control: without the static box the same tile falls to the bench.
        var control = new LawScene();
        var falling = control.Domino(At(0, top + DominoHalfY + .005f));
        var controlWorld = control.Admit();
        Assert.True(controlWorld.Step(2 * controlWorld.TicksPerSecond)[falling].Position.Y < top - 1);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(.7f)]
    public void ABoxAcrossATiltedBeamEdgeBalancesOnTheGenuineEdgeEdgeCrossing(float along)
    {
        // The dynamic box's bottom edge (along Z) crosses the top edge (along X) of a static beam tilted 45 deg about X; off-centre at
        // 0.7 m an endpoint-midpoint support point would sit 0.7 m from the real support.
        const float hs = .2f, hb = .1f;
        var topEdge = BenchY + 1 + hs * MathF.Sqrt(2); var rest = topEdge + hb * MathF.Sqrt(2);
        var scene = new LawScene();
        scene.StaticBox(At(0, BenchY + 1), At(1.5f, hs, hs), AboutX(45));
        var upper = scene.Box(At(along, rest + .002f), At(hb, hb, .8f), .4f, LawMaterial.Domino, AboutZ(45));
        var world = scene.Admit();
        var maximumSpin = 0.0;
        var final = world.Step(world.TicksPerSecond / 2, (_, state) => maximumSpin = Math.Max(maximumSpin, state[upper].Spin))[upper];
        Assert.True(maximumSpin < .05f, $"the balanced box never spins up (max {maximumSpin})");
        Assert.True(MathF.Sqrt(MathF.Pow(final.Position.X - along, 2) + final.Position.Z * final.Position.Z) < .002f, $"drift {final.Position}");
        Assert.InRange(final.Position.Y, rest - .003f, rest + .003f);
    }

    [Fact]
    public void ASphereDroppedOntoAStandingBoxTopplesItPastSixtyDegrees()
    {
        // The deleted harness also bounded each tick by the 120 Hz budget; native timing is not that claim (P0-034 owns it).
        var scene = new LawScene();
        var tile = scene.Domino(At(0, BenchY + DominoHalfY + .0005f));
        scene.Ball(LawBall.Basketball, At(.4f, 3));
        var world = scene.Admit();
        var passed = -1;
        var final = world.Step(3 * world.TicksPerSecond, (tick, state) => { if (passed < 0 && state[tile].Tilt > 60) passed = tick; })[tile];
        Assert.InRange(passed, 1, 2 * world.TicksPerSecond);
        Assert.InRange(final.Tilt, 85f, 95f);
    }

    private static Vector3[] SphereDirections(int count) => [.. Enumerable.Range(0, count).Select(i =>
    {
        var z = 1 - (2.0 * i + 1) / count; var r = Math.Sqrt(1 - z * z); var a = i * 2.399963229728653;
        return new Vector3((float)(r * Math.Cos(a)), (float)z, (float)(r * Math.Sin(a)));
    })];
    private static double Squared(Vector3 v) => (double)v.X * v.X + (double)v.Y * v.Y + (double)v.Z * v.Z;

    [Fact]
    public void SpeedsBeyondTheEnvelopeClampInsideTheExactHostBoundInEveryDirectionAndTheTickContinues()
    {
        // The clamp keeps every body inside the host bound (64 m/s, 128 rad/s) and the tick continues. A free tile's spin then also
        // obeys Euler's law (Physics Core §5.4): its angular momentum, not |ω|, is kept, so |ω| may fall below the clamp within the tick.
        // A free ball (isotropic inertia, no gyroscopic torque) shows the clamp alone: it scales the speed and spin to the bound along
        // their directions, not further (failure: a clamp that brakes a fast part far below the envelope).
        // Test-only interface (LawWorld.SetVelocity writes the admitted state): no Run can start a tick beyond the bound, because every
        // committed velocity is already clamped to §7 Max Speeds (64 m/s, 128 rad/s); writing the admitted bytes is the only way to
        // start a tick past the bound in every direction, with spin.
        var directions = SphereDirections(16);
        for (var k = 0; k < directions.Length; k++)
        {
            var scene = new LawScene();
            var tile = scene.Domino(At(0, 20), gravity: 0);
            var ball = scene.Sphere(At(5, 20), .1f, 1f, LawMaterial.Bench, default, default, 0f, 0f);
            var world = scene.Admit();
            world.SetVelocity(tile, 72 * directions[k], 144 * directions[(k + 5) % directions.Length]);
            world.SetVelocity(ball, 72 * directions[k], 144 * directions[(k + 5) % directions.Length]);
            var state = world.Step(1);
            LawBody body = state[tile], free = state[ball];
            Assert.True(Squared(body.Velocity) <= 64 * 64 && body.Speed > 63.99f, $"direction {k}: |v|² {Squared(body.Velocity)}");
            Assert.True(Squared(body.Angular) <= 128 * 128, $"direction {k}: |omega|² {Squared(body.Angular)}");
            Assert.True(body.Finite, $"direction {k}: finite state");
            Assert.True(Squared(free.Velocity) <= 64 * 64 && free.Speed > 63.99f, $"direction {k}: ball |v|² {Squared(free.Velocity)}");
            Assert.True(Squared(free.Angular) <= 128 * 128 && free.Spin > 127.99f, $"direction {k}: ball |omega|² {Squared(free.Angular)}");
        }
    }

    [Fact]
    public void ZeroRestitutionNeverReboundsAndZeroFrictionNeverSpinsUp()
    {
        var scene = new LawScene();
        var dead = scene.Sphere(At(0, 2), LawBalls.Radius(LawBall.Basketball), 1, LawMaterial.Ball(LawBall.Basketball) with { Restitution = 0 },
            default, default, LawBalls.Drag(LawBall.Basketball), LawScene.Gravity);
        var world = scene.Admit();
        var landed = false; var rebound = 0f;
        world.Step(2 * world.TicksPerSecond, (_, state) =>
        {
            var b = state[dead];
            if (b.Velocity.Y < -1) landed = true;
            if (landed) rebound = MathF.Max(rebound, b.Velocity.Y);
        });
        Assert.True(landed && rebound < .05f, $"restitution 0 gives no rebound (max upward {rebound})");
        var radius = LawBalls.Radius(LawBall.Basketball);
        var slick = new LawScene();
        var ball = slick.Sphere(At(0, BenchY + radius), radius, 1, LawMaterial.Ball(LawBall.Basketball) with { Friction = 0, Rolling = 0 },
            At(3, 0, 0), default, 0, LawScene.Gravity);
        var slickWorld = slick.Admit();
        var final = slickWorld.Step(slickWorld.TicksPerSecond)[ball];
        Assert.True(final.Spin < .05f && final.Velocity.X > 2.9f, $"friction 0 never spins ({final.Spin}) or slows ({final.Velocity.X}) the ball");
    }

    [Fact]
    public void RollingSpeedFollowsTheDeclaredPrincipalMomentsSolidVersusHollow()
    {
        // Sliding at 3 m/s into pure rolling: v = v0 / (1 + I / (m r²)) -> 2.143 m/s solid (2/5), 1.80 m/s hollow (2/3).
        var radius = LawBalls.Radius(LawBall.Basketball); var mass = LawBalls.Mass(LawBall.Basketball);
        float Roll(float? moment)
        {
            var scene = new LawScene();
            var ball = scene.Ball(LawBall.Basketball, At(0, BenchY + radius), velocity: At(3, 0, 0), resistanceFree: true);
            if (moment is { } i) scene.DeclareMassFrame(ball, new(i, i, i));
            var world = scene.Admit();
            return world.Step(world.TicksPerSecond)[ball].Velocity.X;
        }
        Assert.InRange(Roll(null), 2.143f - .08f, 2.143f + .08f);
        Assert.InRange(Roll(2f / 3 * mass * radius * radius), 1.8f - .08f, 1.8f + .08f);
    }

    [Fact]
    public void ARemainderCrossingHalfACellCarriesIntoTheNextCell()
    {
        // The engine commits a canonical remainder in [-0.5, 0.5) (checked on every tick of every law test): a body whose remainder
        // is the largest f32 below 0.5 and that moves forward carries into the next cell.
        var scene = new LawScene(bench: false);
        var ball = scene.Ball(LawBall.Basketball, At(0, 5), velocity: At(.01f, 0, 0), resistanceFree: true, gravity: 0);
        var world = scene.Admit();
        var start = world.Initial(ball);
        world.SetLocal(ball, start.Cell with { X = 0 }, start.Local with { X = MathF.BitDecrement(.5f) });
        var after = world.Step(1)[ball];
        Assert.Equal(1, after.Cell.X);
        Assert.InRange(after.Local.X, -.4988f, -.4985f); // 0.5 - 2^-25 + 0.01 m/s * (1/120) s * 16 - 1 = -0.49867
        // Control: the same remainder moving back keeps its cell (at rest the engine may canonicalise the largest f32 below 0.5 into
        // the next cell at -0.5, the same position, so rest is not a control).
        var still = new LawScene(bench: false);
        var resting = still.Ball(LawBall.Basketball, At(0, 5), velocity: At(-.01f, 0, 0), resistanceFree: true, gravity: 0);
        var stillWorld = still.Admit();
        stillWorld.SetLocal(resting, start.Cell with { X = 0 }, start.Local with { X = MathF.BitDecrement(.5f) });
        var back = stillWorld.Step(1)[resting];
        Assert.True(back.Cell.X == 0 && back.Local.X is > .49f and < .5f, $"moving back stays in cell 0 ({back.Cell.X}, {back.Local.X})");
    }

    [Fact]
    public void AZeroDeclaredMomentIsRejectedBeforeTheWorldCanRun()
    {
        var scene = new LawScene();
        var ball = scene.Ball(LawBall.Basketball, At(0, 1), velocity: At(2, 0, 0));
        scene.DeclareMassFrame(ball, Vector3.Zero);
        Assert.Throws<ArgumentException>(() => scene.Admit());
        // Control: the same ball declaring the admitted floor, 2^-32 kg·m² on each axis (Physics Core §3.1: principal moments admitted
        // in [2^-32, 2^19) kg·m²), is admitted (failure: admission refusing every declared frame, or refusing the floor itself by
        // comparing with ≤ → the control throws; correct: admitted).
        var control = new LawScene();
        var floor = control.Ball(LawBall.Basketball, At(0, 1), velocity: At(2, 0, 0));
        control.DeclareMassFrame(floor, new(1f / 4294967296f, 1f / 4294967296f, 1f / 4294967296f));
        Assert.Null(Record.Exception(() => control.Admit()));
    }

    // ---- element-free solver scan (Story 9.4b coordinator decision, 18 Oct 2026; hardened for Murdoch-2 F2) ----
    // Every known element-specific solver violation has been removed; the scan admits no exemption.

    // Reviewed identifiers that contain an element word but name no element; each entry is an identifier the scanned solver uses (an
    // identifier the solver no longer uses is deleted from the list, never kept). The scan compares whole camelCase words, so a word
    // that only contains an element name ("clamp", "conjugate") is never a hit and needs no entry. The shared electrical-domain tables
    // contain "electrical" (the domain word of the electrical_* gate ids) but name no gate.
    private static readonly string[] GenericIdentifiers = [
        // The solver's reused buffers and the drive ledger's unreserved energy, not the Pool ball or the Pool pocket.
        "_airflowBranchPool", "_bodyPool", "_colliderPool", "_couplingPool", "_jointPool", "_manifoldPool", "_revoluteJointPool",
        "_rotaryCapturePool", "_tensilePool", "_pool", "pool", "Pool",
        // The length of a buffer, not the Size grate.
        "size",
        // The runtime's own attribute for the browser build, not the Tipsy platform.
        "SupportedOSPlatform",
        "ElectricalSupply", "ElectricalSources", "ElectricalBindings", "ElectricalSourceOffset", "ElectricalBindingOffset",
        // Story 9A.44: the generic electrical-supply capability's named record fields (every supply source and storage route).
        "ElectricalSourceEnableOffset", "ElectricalSourceRemainingOffset", "ElectricalSourceMaximumPowerOffset", "ElectricalSourceDebitOffset",
        "ElectricalBindingSourceOffset", "ElectricalBindingStorageOffset",
        // Core route identity/integrity and route guides apply to any declared tensile route (route guides are a generic tensile
        // capability). An anchor is a geometric attachment point, not the RopeAnchor package.
        "RopeRouteId", "RopeGuides", "RopeIntegrity", "RopeGeometry", "RopeRouteWorkspace", "anchor",
        // Exact vocabulary of the declared joint-ratio law and its ABI, not ReverseTransmission or a product recipe.
        // Keep the catalogue word "transmission" scanned in every other identifier.
        "SimMechanicalTransmission", "transmission",
        "TransmissionClosed", "TransmissionEngagementPhase", "AdvanceTransmissionClosures",
        // Declared relation retention and its accepted-work window; no package identity is inspected.
        "Transmission", "MechanicalTransmissionRetentionOffset", "MechanicalTransmissionRetentionModeOffset", "MechanicalTransmissionRetentionPhaseOffset", "MechanicalTransmissionRetentionBoundOffset", "MechanicalTransmissionPotentialOffset", "MechanicalTransmissionAcceptedOffset", "MechanicalTransmissionReleasedOffset", "MechanicalTransmissionContactWorkOffset", "MechanicalTransmissionGravityWorkOffset", "MechanicalTransmissionRequestResultOffset", "MechanicalTransmissionWindowImpulseOffset", "MechanicalTransmissionWindowDrivenAVelocityOffset", "MechanicalTransmissionWindowDrivenBVelocityOffset", "MechanicalTransmissionWindowContactTranslationalImpulseOffset", "MechanicalTransmissionWindowContactAngularOffset", "MechanicalTransmissionCompressionOffset",
        "MechanicalTransmissionOffset", "MechanicalTransmissionDrivingOffset", "MechanicalTransmissionDrivenOffset",
        "MechanicalTransmissionRatioOffset", "MechanicalTransmissionImpulseOffset", "MechanicalTransmissionCloseSecondsOffset",
        "MechanicalTransmissionClosureOffset", "MechanicalTransmissionSuppliedOffset", "MechanicalTransmissionPhaseOffset",
        "MechanicalTransmissionOriginOrdinalOffset", "MechanicalTransmissionOriginClosureOffset",
        // Mixed coordinate kinds, unilateral relation and measured interface work apply to arbitrary declared joints.
        "MechanicalTransmissionDrivingKindOffset", "MechanicalTransmissionDrivenKindOffset",
        "TransmissionConstraintKind", "MechanicalTransmissionKindOffset", "MechanicalTransmissionWorkOffset",
        "MechanicalTransmissionPositiveWorkOffset", "CommitTransmission",
        // Exact mathematical vectors and declared prismatic drive state.
        // Catalogue words remain scanned in all other identifiers, including LinearPusher and motorElement.
        "linear", "Linear", "_linear", "otherLinear", "LinearVelocity", "LinearA", "LinearB",
        "MotorActive", "MotorImpulse", "HoldCoordinate", "PrismaticHoldCoordinateOffset", "PrismaticMotorImpulseOffset",
        // Ambient pressure and the electrical domain's inputs are physical-domain inputs, not catalogue identities.
        "pressure", "AirflowPressureOffset", "Electrical", "AirflowElectricalOffset",
        // Exact current finite electrical balance/transaction lanes, not gate identities.
        "ElectricalSourceRemainderOffset", "ElectricalSourceTransactionsOffset",
        // A source's declared capacity and its committed read, which hold the one empty test (Multi-Domain §1, empty source;
        // engine-drive-source-settlement), read by every source alike.
        "ElectricalSourceCapacityOffset", "ElectricalSourceRead",
        // ENGINE-SUPPLY-DEMAND D4: the closed payment kind every source carries (Store, Unlimited or Shaft), its route table and field.
        "ElectricalSourcePayment", "ElectricalSourcePayments", "ElectricalSourcePaymentRoute", "ElectricalSourcePaymentOffset",
        // ENGINE-SUPPLY-SHAFT-SOURCE S1: a shaft-paid source's record fields: its shaft's hinge and ratings, and its collected work.
        "ElectricalSourceShaftCoordinateOffset", "ElectricalSourceShaftTorqueOffset", "ElectricalSourceShaftCutInOffset",
        "ElectricalSourceShaftEfficiencyOffset", "ElectricalSourceShaftCollectedOffset",
        // The device's and transport's reads of the committed world: the electrical domain's table, the signal network's Timer
        // node table (Sensors §2) and the declared joint-ratio rows, read to compose a tick's inputs; none names a part.
        "ReadElectrical", "PhysicsElectricalRead", "PhysicsTimerRead", "ReadMechanicalTransmission"];

    // Reviewed qualified names: the prismatic constraint's soft spring row is the generic declared stiffness/damping law of
    // every prismatic, not the Springboard part. Only these exact qualified forms are set aside, so a bare "Spring" token
    // (a future Springboard-specific name) is still found. A contact work row's Passive effect (a work occurrence that pays no
    // debit) is the declared contact-work law of every part, not the Passive impact scoop.
    private const string GenericQualifiedNames = @"\b(?:PrismaticRowKind\.Spring|PrismaticCommand\.Hold|CaptureLatchPhase\.Clear|ContactWorkEffect\.Passive)\b";

    /// <summary>Murdoch-2 R2-F5: the scanned element names are the catalogue's, never a hand list. Every word of every element
    /// package Id in <c>elements/</c> and of every undelivered part (letters only, three or more), so a new element is scanned the
    /// day its package is added (spring, pipe, funnel, detector and clock included). Display titles are not identifiers: their
    /// English words ("set", "clear", "signal") name no element.</summary>
    private static readonly string[] ElementNames = CatalogueElementWords();

    private static string[] CatalogueElementWords()
    {
        var root = twodog.Engine.ResolveProjectDir();
        var packages = PartRegistry.Read(RuntimeTestServices.Bundle, File.ReadAllText(Path.Combine(root, "elements", "elements.bundle.json")))
            .Select(entry => entry.Metadata.Id);
        return packages
            .SelectMany(name => Regex.Matches(name, "[A-Za-z]{3,}").Select(word => word.Value.ToLowerInvariant()))
            .Distinct().Order(StringComparer.Ordinal).ToArray();
    }

    private static string CodeOnly(string path) =>
        // Comments (their newlines kept, so line numbers hold) and the C# switch keyword are not code that names an element.
        Regex.Replace(Regex.Replace(File.ReadAllText(path), @"//[^\n]*|/\*[\s\S]*?\*/",
            comment => new string('\n', comment.Value.Count(c => c == '\n'))), @"\bswitch(?=\s*[({\r\n])", "");


    /// <summary>Every element-specific match in one solver source: identifiers containing an element name (any case,
    /// inside camelCase), the harness's ball literals, and recognition by declared geometry, limits or drag.</summary>
    private static List<(int Start, int End, string Text)> GeneralHits(string source)
    {
        // The harness's inertia, fallback and ball-literal patterns, with C# f suffixes and ?? fallbacks.
        const string Literals = @"3\.5f? \* |2\.5f? / |(\|\||\?\?) 0?\.(34|75|1|3)f?\b|(\|\||\?\?) (1\.0|8\.0)f?\b|" +
            @"(?<![\d.])0?\.(28|38|14|035|03)f?(?!\d)";
        const string Recognition = @"MathF\.Abs\([^()]*\.(Hx|Hy|Hz|Tx|Ty|Tz|Upper|Lower|Radius|Drag|Mass) - [\d.]+f?\)|\.Drag\s*[<>]=?\s*[\d.]+f?";
        var hits = new List<(int, int, string)>();
        // The reviewed qualified names are blanked, keeping every other index.
        var tokens = Regex.Replace(source, GenericQualifiedNames, name => new string(' ', name.Length));
        foreach (Match token in Regex.Matches(tokens, @"\b[A-Za-z_][A-Za-z0-9_]*\b"))
            if (!GenericIdentifiers.Contains(token.Value) &&
                Regex.Matches(token.Value, @"[A-Z]+(?=[A-Z][a-z]|[^A-Za-z]|$)|[A-Z]?[a-z]+|[A-Z]+").Any(word => ElementNames.Contains(word.Value.ToLowerInvariant(), StringComparer.Ordinal)))
                hits.Add((token.Index, token.Index + token.Length, token.Value));
        foreach (var pattern in new[] { Literals, Recognition })
            foreach (Match match in Regex.Matches(source, pattern)) hits.Add((match.Index, match.Index + match.Length, match.Value));
        return hits;
    }

    /// <summary>The worker clock: the worker's entry and its tick schedule, which share the simulation project but are not the solver.
    /// They hold no physics law, and every catalogue word they contain is "clock", the worker clock (its peer, stamps, capture clock
    /// and clock derivation), not the System clock part, so they are the only files the scan leaves out. The device, the transport,
    /// the trace and the runtime providers are scanned like the solver. Each listed file must exist, so a renamed or deleted file
    /// fails here instead of leaving a stale entry.</summary>
    private static readonly string[] WorkerHostFiles = ["Program.cs", "Program.Schedule.cs"];

    /// <summary>The shipped solver: every C# source of the simulation project except the worker clock (<see cref="WorkerHostFiles"/>),
    /// its row layer directory included, found by directory enumeration (ENGINE-ROW-KERNEL), so a new or deleted solver file needs no
    /// list edit.</summary>
    private static IEnumerable<string> ShippedSolverFiles(string root)
    {
        var project = Path.Combine(root, "CuriousContraptions.Simulation");
        foreach (var host in WorkerHostFiles)
            Assert.True(File.Exists(Path.Combine(project, host)), $"worker host file {host} is listed but absent");
        return Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(project, path))
            .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj") &&
                !WorkerHostFiles.Contains(path, StringComparer.Ordinal))
            .Select(path => Path.Combine("CuriousContraptions.Simulation", path)).Order(StringComparer.Ordinal);
    }

    /// <summary>Architecture guard G3 of ENGINE-ROW-KERNEL (epics.md, story ENGINE-ROW-KERNEL, Architecture guards), the solver-name
    /// scan: no shipped solver file, found by directory with the row layer included, names a catalogue element or recognises one by its
    /// literals or declared geometry (failure: a solver path special-cased for one part). Its positive controls are the theory rows
    /// below, each element-specific form found.</summary>
    [Fact]
    public void TheShippedSolverNamesNoElement()
    {
        var root = twodog.Engine.ResolveProjectDir();
        var problems = new List<string>();
        var files = ShippedSolverFiles(root).ToArray();
        Assert.Contains(files, file => file.Contains("Rows", StringComparison.Ordinal));
        foreach (var file in files)
        {
            var source = CodeOnly(Path.Combine(root, file));
            foreach (var hit in GeneralHits(source))
                problems.Add($"{file}:{source[..hit.Start].Count(c => c == '\n') + 1}: element-specific code '{hit.Text}'");
        }
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Theory]
    [InlineData("bumperBoost", true)] // Murdoch-2 F2(a): camelCase escaped the word-boundary scan
    [InlineData("_plateLoaded", true)]
    [InlineData("isGateOpen", true)]
    [InlineData("SpeedClamp", false)]
    [InlineData("Conjugate", false)]
    [InlineData("contactNormal", false)]
    [InlineData("PrismaticRowKind.Spring", false)] // the reviewed generic soft row, qualified
    [InlineData("CaptureLatchPhase.Clear", false)]
    [InlineData("ContactWorkEffect.Passive", false)] // the generic contact-work effect, qualified
    [InlineData("Passive", true)]                    // a bare Passive token is still the Passive impact scoop
    [InlineData("_bodyPool", false)]                 // a reused buffer
    [InlineData("poolFriction", true)]               // any other pool name is the Pool ball or the Pool pocket
    [InlineData("size", false)]                      // a buffer length
    [InlineData("sizeOpening", true)]                // any other size name is the Size grate
    [InlineData("SupportedOSPlatform", false)]       // the runtime's attribute
    [InlineData("platformTilt", true)]               // any other platform name is the Tipsy platform
    [InlineData("Latch", true)]
    [InlineData("latchSpecificForce", true)]
    [InlineData("Spring", true)]                  // a bare Spring token is still the spring family
    [InlineData("softRowError", false)]
    [InlineData("holdWindow", true)]
    [InlineData("threshold", false)]
    [InlineData("ElectricalSupply", false)] // the reviewed shared electrical-domain table
    [InlineData("electricalNandRow", true)]  // an element-specific electrical name is still found
    [InlineData("nandRow", true)]
    [InlineData("norRow", true)]             // Neither gate (electrical_nor); "contactNormal" above stays generic
    [InlineData("electricalOrRow", true)]    // Either gate: found through its "electrical" id word
    [InlineData("orRow", false)]             // "or" is under the three-letter id-word floor (like "color", "order")
    [InlineData("electricalXorRow", true)]   // Exactly one gate (electrical_xor)
    [InlineData("xorRow", true)]             // "xor" clears the floor, so it is an element word of its own
    [InlineData("weightRow", true)]          // Weight (weight, 10.2a)
    [InlineData("RopeRouteId", false)]
    [InlineData("RopeIntegrity", false)]
    [InlineData("RopeGeometry", false)]
    [InlineData("anchor", false)]
    [InlineData("PhysicsMotionRead.StartOrdinalOffset", false)]
    [InlineData("PhysicsMotionRead.AngularVelocityOffset", false)]
    [InlineData("RopeAnchor", true)]
    [InlineData("ropeAnchorForce", true)]
    [InlineData("anchorBoost", true)]
    [InlineData("ropeSpecificForce", true)]
    [InlineData("SimMechanicalTransmission", false)]
    [InlineData("transmission", false)]
    [InlineData("TransmissionEngagementPhase", false)]
    [InlineData("PhysicsGpuAbi.MechanicalTransmissionImpulseOffset", false)]
    [InlineData("ReverseTransmission", true)]
    [InlineData("reverseTransmissionForce", true)]
    [InlineData("transmissionBoost", true)]
    [InlineData("Transmission", false)]
    [InlineData("MechanicalTransmissionProductForce", true)]
    [InlineData("LinearPusher", true)]
    [InlineData("pusherDrive", true)]
    [InlineData("linearPusherState", true)]
    [InlineData("motorElement", true)]
    [InlineData("LinearVelocity", false)]
    [InlineData("PrismaticCommand.Hold", false)]
    [InlineData("Hold", true)]
    [InlineData("gravityLoad", false)]       // the prismatic drive's generic gravity term (renamed from "weight" in 10.2a)
    public void TheGeneralScanFindsElementNamesInsideIdentifiersButNotTheReviewedGenericWords(string identifier, bool element) =>
        Assert.Equal(element, GeneralHits($"var x = {identifier};").Count > 0);

    // Murdoch-2 R2-F5: the families the hand list missed are scanned, and every catalogue part's Id words are in the set.
    [Theory]
    [InlineData("springStiffness")] [InlineData("pipeBore")] [InlineData("funnelMouth")] [InlineData("detectorAperture")]
    [InlineData("clockPhase")] [InlineData("delayTicks")]
    public void TheGeneralScanCoversEveryCatalogueFamily(string identifier) => Assert.NotEmpty(GeneralHits($"var x = {identifier};"));

    [Fact]
    public void TheScannedElementNamesAreDerivedFromTheCatalogue() =>
        Assert.All(PartRegistry.Read(RuntimeTestServices.Bundle, File.ReadAllText(Path.Combine(twodog.Engine.ResolveProjectDir(), "elements", "elements.bundle.json"))), entry =>
            Assert.Contains(Regex.Match(entry.Metadata.Id, "^[a-z]+").Value, ElementNames));

    [Fact]
    public void TheMotionDescriptionIsWrittenAtTheHostDeclaredOffsetAfterTheOrientationSensorTable()
    {
        var scene = new LawScene();
        scene.Ball(LawBall.Basketball, At(0, 3));
        var world = scene.Admit();
        var stepped = world.Step(1).World;
        var layout = PhysicsGpuAbi.Layout(stepped);
        var bytes = stepped.AsSpan(layout.MotionOffset);
        // Story 9R.5b: the motion payload directly follows the exactly sized orientation-sensor table.
        Assert.Equal(layout.OrientationSensorsOffset + layout.OrientationSensors * PhysicsGpuAbi.OrientationSensorBytes, layout.MotionOffset);
        Assert.Equal(4u, BinaryPrimitives.ReadUInt32LittleEndian(bytes)); // one dynamic body contributes four motion pieces
        Assert.Equal(4u, BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..])); // four substeps recorded
        Assert.Equal(4u, BinaryPrimitives.ReadUInt32LittleEndian(bytes[12..])); // last ordinal recorded
    }

    // ---- drag ----

    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz120)]
    [InlineData(SimulationCadence.Hz240)]
    public void AFreeFlyingSphereSlowsAsDeclaredDragAndItsFreeFlightSpinIsNeverDamped(SimulationCadence cadence)
    {
        const float drag = .125f;
        var expected = 2 * MathF.Exp(-drag * 2);
        LawBody Fly(float declared)
        {
            var scene = new LawScene(bench: false);
            var ball = scene.Sphere(At(0, 1), LawBalls.Radius(LawBall.Basketball), 1, LawMaterial.Ball(LawBall.Basketball), At(2, 0, 0),
                At(0, 5, 0), declared, 0);
            var world = scene.Admit(cadence);
            return world.Step(2 * world.TicksPerSecond)[ball];
        }
        var flying = Fly(drag);
        Assert.InRange(flying.Velocity.X, expected * .99f, expected * 1.01f);
        Assert.Equal(5f, flying.Angular.Y);
        Assert.Equal(2f, Fly(0).Velocity.X); // control: zero declared drag keeps the speed exactly
    }

    [Fact]
    public void AFreeFlyingSphereMovingDiagonallySlowsAlongBothXAndZ()
    {
        var scene = new LawScene(bench: false);
        var ball = scene.Sphere(At(0, 1), LawBalls.Radius(LawBall.Basketball), 1, LawMaterial.Ball(LawBall.Basketball), At(2, 0, 2), default,
            .125f, 0);
        var world = scene.Admit();
        var final = world.Step(2 * world.TicksPerSecond)[ball];
        var expected = 2 * MathF.Exp(-.125f * 2);
        Assert.InRange(final.Velocity.X, expected * .97f, expected * 1.03f);
        Assert.InRange(final.Velocity.Z, expected * .97f, expected * 1.03f);
    }

    [Fact]
    public void AtTheEnvelopeBoundaryDragChangesHalfSecondSpeedWithoutDampingSpin()
    {
        const float speedAllowance = .05f; // At most 2.5 cm additional travel over this half-second routing window.
        foreach (var resistanceFree in new[] { false, true })
        {
            var scene = new LawScene(bench: false);
            var ball = scene.Ball(LawBall.Basketball, At(-40, 1), velocity: At(63.9f, 0, 0),
                angular: At(0, 5, 0), resistanceFree: resistanceFree, gravity: 0);
            var world = scene.Admit(SimulationCadence.Hz240);
            var final = world.Step(world.TicksPerSecond / 2)[ball];
            var expected = resistanceFree ? 63.9f : 63.9f * MathF.Exp(-.04f * .5f);
            // Declared drag predicts 62.635 m/s; absent (63.9) and doubled (61.394) damping are excluded.
            Assert.InRange(final.Velocity.X, expected - speedAllowance, expected + speedAllowance);
            Assert.Equal(5f, final.Angular.Y);
        }
    }

    [Fact]
    public void MotionUsesIntegratedVelocityAfterDeclaredDrag()
    {
        var scene = new LawScene(bench: false);
        var damped = scene.Sphere(At(0, 1, 2), .2f, 1f,
            LawMaterial.Ball(LawBall.Bowling), At(2, 0, 0), default, .125f, 0);
        var free = scene.Sphere(At(0, 1, -2), .2f, 1f,
            LawMaterial.Ball(LawBall.Bowling), At(2, 0, 0), default, 0f, 0);
        var world = scene.Admit();
        var stepped = world.Step(1).World;
        var layout = PhysicsGpuAbi.Layout(stepped);
        var motion = PhysicsMotionRead.Decode(stepped.AsSpan(layout.MotionOffset, layout.MotionBytes),
            PhysicsGpuAbi.ReadDynamicBodies(stepped), new(1));
        Assert.True(motion.TrySample(damped, new(1, -2048), out var dragged));
        Assert.True(motion.TrySample(free, new(1, -2048), out var control));
        var dampedX = (dragged.Cell.X + dragged.Local.X) / 16;
        var freeX = (control.Cell.X + control.Local.X) / 16;
        Assert.True(dampedX > 0 && dampedX < freeX);
        // Independent integrated-substep contract: the initial velocity is first damped for 1/480 s.
        var expected = 2 * Math.Exp(-.125 / 480) * .5 / 480;
        Assert.InRange(dampedX - expected, -1e-7, 1e-7);
    }

    // ---- rolling resistance ----

    private static LawBody[] RollOnBench(LawBall kind, float speed, int seconds, SimulationCadence cadence = SimulationCadence.Hz120,
        bool resistanceFree = false)
    {
        var radius = LawBalls.Radius(kind);
        var scene = new LawScene();
        var ball = scene.Ball(kind, At(0, BenchY + radius), velocity: At(speed, 0, 0), angular: At(0, 0, -speed / radius),
            resistanceFree: resistanceFree);
        var world = scene.Admit(cadence);
        var states = new List<LawBody>();
        world.Step(seconds * world.TicksPerSecond, (_, state) => states.Add(state[ball]));
        return [.. states];
    }

    private static float Predicted(LawBall kind, float v) =>
        5f / 7 * (LawBalls.Rolling(kind) * -LawScene.Gravity + LawBalls.Drag(kind) * v);

    [Theory]
    [InlineData(LawBall.Basketball)]
    [InlineData(LawBall.Bowling)]
    public void EachBallRollingAt0Point7DeceleratesAtTheRollingLawAndRestsWithoutBackwardTravel(LawBall kind)
    {
        const int rate = 120;
        var states = RollOnBench(kind, .7f, 6);
        var early = states[rate / 4 - 1]; var later = states[5 * rate / 4 - 1];
        var measured = early.Velocity.X - later.Velocity.X;
        var predicted = Predicted(kind, (early.Velocity.X + later.Velocity.X) / 2);
        Assert.True(MathF.Abs(measured - predicted) < .1f * predicted, $"{kind} decelerates {measured} m/s² vs {predicted}");
        var rest = Array.FindIndex(states, b => b.Speed < .02f);
        Assert.InRange(rest, 0, 5 * rate - 1);
        AssertBackwardTravel(states.Select(b => b.Position.X));
        var tail = states[^rate..];
        Assert.True(tail.Max(b => (b.Position - tail[0].Position).Length()) < .001f && tail.Max(b => b.Speed) < .02f);
        Assert.InRange(tail[^1].Position.Y, BenchY + LawBalls.Radius(kind) - .001f, BenchY + LawBalls.Radius(kind) + .001f);
    }

    [Fact]
    public void WithZeroDeclaredDragAndCoefficientARollingBallKeepsItsSpeed()
    {
        var final = RollOnBench(LawBall.Basketball, .7f, 3, resistanceFree: true)[^1];
        Assert.InRange(final.Velocity.X, .695f, .705f);
        Assert.True(MathF.Abs(final.Angular.Z + final.Velocity.X / LawBalls.Radius(LawBall.Basketball)) < .02f);
    }

    [Theory]
    [InlineData(LawBall.Basketball)]
    [InlineData(LawBall.Bowling)]
    public void AtEveryCadenceABallStruckTo1MetrePerSecondSlowsAndRemainsStopped(LawBall kind)
    {
        foreach (var (cadence, rate) in new[] { (SimulationCadence.Hz60, 60), (SimulationCadence.Hz120, 120), (SimulationCadence.Hz240, 240) })
        {
            var states = RollOnBench(kind, 1, 6, cadence);
            Assert.True(states[rate - 1].Speed < states[0].Speed, $"{kind} {rate} Hz slows during the first second");
            Assert.Contains(states[..(5 * rate)], b => b.Speed < .02f);
            var tail = states[^rate..];
            Assert.True(Spread(tail) < .001f && tail.All(b => b.Speed < .02f), $"{kind} {rate} Hz stays stopped for the final second");
            AssertBackwardTravel(states.Select(b => b.Position.X));
            var control = RollOnBench(kind, 1, 6, cadence, resistanceFree: true);
            Assert.InRange(control[^1].Velocity.X, .99f, 1.01f);
        }
    }

    // One millimetre is below the routing clearance of these radius-sized bodies. Sum all
    // backward movement across the full play window so returning to the endpoint cannot hide drift.
    private static void AssertBackwardTravel(IEnumerable<float> positions)
    {
        var samples = positions.ToArray();
        var backwardDistance = samples.Zip(samples.Skip(1), (previous, next) => MathF.Max(0, previous - next)).Sum();
        Assert.InRange(backwardDistance, 0, .001f);
    }

    private static (LawBody[] States, int RestTick) Settle(LawScene scene, GpuBodyId body, int seconds = 6)
    {
        var world = scene.Admit();
        var states = new List<LawBody>();
        world.Step(seconds * world.TicksPerSecond, (_, state) => states.Add(state[body]));
        return ([.. states], states.FindIndex(b => b.Speed < .02f));
    }
    private static float Spread(LawBody[] tail) => tail.Max(b => (b.Position - tail[0].Position).Length());

    [Fact]
    public void ABallRollingAlongPlusZAboutXAlsoComesToRest()
    {
        var radius = LawBalls.Radius(LawBall.Basketball);
        var scene = new LawScene();
        var ball = scene.Ball(LawBall.Basketball, At(0, BenchY + radius), velocity: At(0, 0, .7f), angular: At(.7f / radius, 0, 0));
        var (states, rest) = Settle(scene, ball);
        Assert.InRange(rest, 0, 5 * 120 - 1);
        AssertBackwardTravel(states.Select(b => b.Position.Z));
        var restingSpread = Spread(states[^120..]);
        Assert.True(restingSpread < .001f, $"the stopped +Z roll moved {restingSpread:R} m");
        // Control: resistance-free, the same roll keeps its speed.
        var control = new LawScene();
        var free = control.Ball(LawBall.Basketball, At(0, BenchY + radius), velocity: At(0, 0, .7f), angular: At(.7f / radius, 0, 0),
            resistanceFree: true);
        Assert.True(Settle(control, free, 3).States[^1].Velocity.Z > .69f);
    }

    [Fact]
    public void ABallRollingOnAStaticBoxSlabComesToRestOnTheSlab()
    {
        var radius = LawBalls.Radius(LawBall.Basketball); var top = BenchY + 1.1f;
        var scene = new LawScene();
        scene.StaticBox(At(0, BenchY + 1), At(2.5f, .1f, 1));
        var ball = scene.Ball(LawBall.Basketball, At(-1, top + radius), velocity: At(.7f, 0, 0), angular: At(0, 0, -.7f / radius));
        var (states, rest) = Settle(scene, ball);
        Assert.InRange(rest, 0, 5 * 120 - 1);
        var last = states[^1];
        Assert.True(MathF.Abs(last.Position.Y - (top + radius)) < .002f && MathF.Abs(last.Position.X) < 2.5f && Spread(states[^120..]) < .001f,
            $"still on the slab at {last.Position}");
    }

    [Fact]
    public void ABallRollingOnADynamicBoxSlabAlsoComesToRest()
    {
        var radius = LawBalls.Radius(LawBall.Basketball); var top = BenchY + .2f;
        var scene = new LawScene();
        scene.Box(At(0, BenchY + .1f + .0005f), At(2.5f, .1f, 1), 20, LawMaterial.Domino);
        // The ball starts on the slab's authored top (0.5 mm above the bench's rest height); at top + radius it started 0.5 mm inside it.
        var ball = scene.Ball(LawBall.Basketball, At(-1, top + .0005f + radius), velocity: At(.7f, 0, 0), angular: At(0, 0, -.7f / radius));
        var (states, rest) = Settle(scene, ball);
        Assert.InRange(rest, 0, 5 * 120 - 1);
        Assert.True(MathF.Abs(states[^1].Position.Y - (top + radius)) < .003f && Spread(states[^120..]) < .001f);
    }

    [Fact]
    public void ABallRestingOnTheBenchSpinningAboutTheContactNormalKeepsItsSpin()
    {
        var radius = LawBalls.Radius(LawBall.Basketball);
        var scene = new LawScene();
        var ball = scene.Ball(LawBall.Basketball, At(0, BenchY + radius), angular: At(0, 5, 0));
        var world = scene.Admit();
        Assert.Equal(5f, world.Step(2 * world.TicksPerSecond)[ball].Angular.Y);
    }

    [Fact]
    public void AFreePartnerBallReceivesTheEqualAndOppositeRollingImpulse()
    {
        (LawBody A, LawBody B, LawBody A0, LawBody B0) Strike(float spin)
        {
            // Only the rolling coefficient differs between the runs (drag is kept), so the difference is the rolling row alone.
            LawBody[] Run(bool resistanceFree)
            {
                var scene = new LawScene();
                var material = LawMaterial.Ball(LawBall.Basketball) with { Rolling = resistanceFree ? 0f : LawBalls.Rolling(LawBall.Basketball) };
                float r = LawBalls.Radius(LawBall.Basketball), m = LawBalls.Mass(LawBall.Basketball), drag = LawBalls.Drag(LawBall.Basketball);
                var a = scene.Sphere(At(-1, 1), r, m, material, At(2, 0, 0), At(0, 0, spin), drag, 0f);
                var b = scene.Sphere(At(0, 1), r, m, material, default, default, drag, 0f);
                var world = scene.Admit();
                var final = world.Step(world.TicksPerSecond);
                return [final[a], final[b]];
            }
            var with = Run(false); var without = Run(true);
            return (with[0], with[1], without[0], without[1]);
        }
        var small = Strike(.3f);
        Assert.True(MathF.Abs(small.A.Angular.Z - small.B.Angular.Z) < .005f, $"relative rolling zeroed ({small.A.Angular.Z} vs {small.B.Angular.Z})");
        Assert.True(small.B.Angular.Z - small.B0.Angular.Z > .1f, $"the partner gains spin ({small.B.Angular.Z - small.B0.Angular.Z})");
        var large = Strike(10);
        var dA = large.A.Angular.Z - large.A0.Angular.Z; var dB = large.B.Angular.Z - large.B0.Angular.Z;
        Assert.True(dB > .15f && MathF.Abs(dA + dB) < .05f, $"equal and opposite (striker {dA}, partner {dB})");
    }

    [Fact]
    public void ARollingBowlingBallPushingARestingBasketballBringsBothToRestTogether()
    {
        var rw = LawBalls.Radius(LawBall.Bowling); var rb = LawBalls.Radius(LawBall.Basketball);
        var scene = new LawScene();
        var bowling = scene.Ball(LawBall.Bowling, At(-1, BenchY + rw), velocity: At(.7f, 0, 0), angular: At(0, 0, -.7f / rw));
        var ball = scene.Ball(LawBall.Basketball, At(0, BenchY + rb));
        var world = scene.Admit();
        var states = new List<(LawBody W, LawBody B)>();
        world.Step(6 * world.TicksPerSecond, (_, state) => states.Add((state[bowling], state[ball])));
        Assert.True(states.Max(s => s.B.Velocity.X) > .3f, "the Basketball is driven forward");
        var rest = Math.Max(states.FindLastIndex(s => s.W.Speed >= .02f), states.FindLastIndex(s => s.B.Speed >= .02f)) + 1;
        Assert.True(rest < 5 * world.TicksPerSecond, $"both rest by tick {rest}");
        Assert.All(states, s => Assert.True(s.W.Velocity.X >= -.005f && s.B.Velocity.X >= -.005f &&
            MathF.Abs(s.W.Position.Z) < .005f && MathF.Abs(s.B.Position.Z) < .005f));
        var (w, b) = states[^1];
        Assert.InRange(b.Position.X - w.Position.X, rw + rb - .005f, rw + rb + .005f);
    }

    // ---- harness ----

    // Harness setup precondition (law-harness-supply-per-tick H1; docs/testing-guidance.md, setup preconditions). The law harness
    // composes each tick as the device composes it, and the device closes a contact from its activation network, which a law scene
    // lacks, so a law test holds every contact's closure. A rotor's drive fed by a source through a contact: stepped without a held
    // closure, the Run is refused before tick 1 with the contact named, and the observer never runs (failure excluded: a law Run
    // treating a contact nobody holds as closed or open). Control: holding the closure, the composition reads it, closed listing the
    // source on the drive's slot and one tick spinning the rotor, open listing none and the rotor, with no friction or gravity, staying
    // at rest.
    [Fact]
    public void ALawSceneWithAnUnheldContactIsRefusedBeforeTheFirstTick()
    {
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(At(0, 5), new Vector3(.1f));
        var rotor = scene.Box(At(0, 5, -2), new Vector3(.3f), 10f, LawMaterial.Domino, gravity: 0f);
        var hinge = scene.Revolute(frame, rotor, new(new(0, 0, -2), Quaternion.Identity), ConstraintFrame.Identity, -MathF.PI, MathF.PI,
            0f, travel: RevoluteTravel.Continuous);
        scene.RevoluteDrive(hinge, 6f, 20f, 20f);
        var contact = scene.Contact(frame, scene.NodeOf(scene.Source(scene.StaticBox(At(0, 8), new Vector3(.1f)))));
        scene.ConsumerFedBy(frame, contact, SupplyConsumer.Revolute(hinge));
        var world = scene.Admit();
        var observed = 0;
        var refusal = Assert.Throws<InvalidOperationException>(() => world.Step(1, (_, _) => observed++, supplied: true));
        Assert.Equal($"Setup precondition: contact node {contact.Value} has no held closure.", refusal.Message);
        Assert.Equal(0, observed);
        foreach (var closed in new[] { true, false })
        {
            var inputs = world.Inputs(world.Admitted,
                HeldControls.None with { Contacts = new Dictionary<SupplyNodeId, bool> { [contact] = closed } });
            Assert.Equal(closed ? 1 : 0, inputs.DriveSources[0].Length);
            var engine = new WorkshopPhysicsEngine();
            var next = new byte[world.Admitted.Length];
            engine.Advance(world.Admitted, next, inputs, PhysicsInteractionSnapshot.Empty);
            var spin = LawState.Read(world.Scene, next, rotor).Spin;
            Assert.True(closed ? spin > 0 : spin == 0, $"contact held {(closed ? "closed" : "open")}: the rotor spins at {spin} rad/s");
        }
    }

    public enum HarnessRefusal { NonContactClosure, UnreachedSlot, MissingSlot, EndpointContact, AirflowLatch }

    // The law harness's other setup preconditions (law-harness-supply-per-tick review V1 and item 7), each refused with its named
    // setup-precondition message before any tick runs, on a driven rotor fed by a source: a held closure naming the source node, which
    // is not a contact; RequireClosedRoutes on a slot whose route reaches no source (its consumer wired to none) and on a slot the scene
    // does not have (failure excluded: an index fault in place of the setup message); and the two inputs the device reads from state a
    // law scene lacks, a coordinate-endpoint contact (the committed actuator position) and an airflow source's Enable latch (activation
    // memory), refused by LawWorld.Step before its observer runs (failure excluded: a law Run composing them as open or unlatched).
    [Theory]
    [InlineData(HarnessRefusal.NonContactClosure)]
    [InlineData(HarnessRefusal.UnreachedSlot)]
    [InlineData(HarnessRefusal.MissingSlot)]
    [InlineData(HarnessRefusal.EndpointContact)]
    [InlineData(HarnessRefusal.AirflowLatch)]
    public void TheLawHarnessRefusesWhatItCannotComposeAsTheDeviceDoes(HarnessRefusal refusal)
    {
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(At(0, 5), new Vector3(.1f));
        var rotor = scene.Box(At(0, 5, -2), new Vector3(.3f), 10f, LawMaterial.Domino, gravity: 0f);
        var hinge = scene.Revolute(frame, rotor, new(new(0, 0, -2), Quaternion.Identity), ConstraintFrame.Identity, -MathF.PI, MathF.PI,
            0f, travel: RevoluteTravel.Continuous);
        scene.RevoluteDrive(hinge, 6f, 20f, 20f);
        var source = scene.Source(scene.StaticBox(At(0, 8), new Vector3(.1f)));
        scene.Consumer(frame, refusal == HarnessRefusal.UnreachedSlot ? null : source, SupplyConsumer.Revolute(hinge));
        var node = scene.NodeOf(source);
        var expected = refusal switch
        {
            HarnessRefusal.NonContactClosure => $"Setup precondition: held closure names node {node.Value}, which is not a contact.",
            HarnessRefusal.UnreachedSlot => "Setup precondition: drive slot 0 is closed but its route reaches no source.",
            HarnessRefusal.MissingSlot => "Setup precondition: drive slot 1 does not exist; the scene has 1 drive slots.",
            HarnessRefusal.EndpointContact =>
                $"Setup precondition: contact node {EndpointContact(scene, frame, node).Value} is a coordinate-endpoint contact, which the law harness cannot read.",
            HarnessRefusal.AirflowLatch =>
                $"Setup precondition: airflow source {LatchedAirflow(scene, source).Value} has an Enable latch, which the law harness cannot read.",
            _ => throw new ArgumentOutOfRangeException(nameof(refusal))
        };
        var world = scene.Admit();
        var observed = 0;
        Action act = refusal switch
        {
            HarnessRefusal.NonContactClosure => () => world.Inputs(world.Admitted,
                HeldControls.None with { Contacts = new Dictionary<SupplyNodeId, bool> { [node] = true } }),
            HarnessRefusal.UnreachedSlot => () => world.RequireClosedRoutes(HeldControls.None, 0),
            HarnessRefusal.MissingSlot => () => world.RequireClosedRoutes(HeldControls.None, 1),
            _ => () => world.Step(1, (_, _) => observed++, supplied: true)
        };
        Assert.Equal(expected, Assert.Throws<InvalidOperationException>(act).Message);
        Assert.Equal(0, observed);

        static SupplyNodeId EndpointContact(LawScene scene, GpuBodyId frame, SupplyNodeId supplier)
        {
            var slider = scene.Box(At(3, 5), new Vector3(.1f), 1f, LawMaterial.Domino, gravity: 0f);
            var joint = scene.Prismatic(frame, slider, new(new(3, 0, 0), Quaternion.Identity), ConstraintFrame.Identity, 0f, 1f, 0f, 0f,
                ConnectedCollision.Disabled);
            return scene.EndpointContact(frame, supplier, joint, CuriousContraptions.Abstractions.CoordinateEndpoint.Lower);
        }

        static AirflowSourceId LatchedAirflow(LawScene scene, ElectricalSourceDeclaration supply)
        {
            var fan = scene.ElectricalAirflow(scene.StaticBox(At(0, 14), new Vector3(.1f)), supply, 4f, 12f);
            scene.Latch(fan, new ActivationNodeId(1));
            return fan;
        }
    }

    // ---- f32 velocity ----

    [Fact]
    public void ABasketballRollingAt5MetresPerSecondAt240HzSlowsAndStaysStopped()
    {
        var states = RollOnBench(LawBall.Basketball, 5, 18, SimulationCadence.Hz240);
        const int rate = 240;
        Assert.True(states[rate - 1].Speed < states[0].Speed);
        Assert.Contains(states[..(17 * rate)], b => b.Speed < .02f);
        var tail = states[^rate..];
        Assert.True(Spread(tail) < .001f && tail.All(b => b.Speed < .02f));
        AssertBackwardTravel(states.Select(b => b.Position.X));
    }

    [Fact]
    public void ABasketballRollingAt5MetresPerSecondAt240HzDeceleratesAtTheRollingLawAndRestsOnTheBench()
    {
        var states = RollOnBench(LawBall.Basketball, 5, 18, SimulationCadence.Hz240);
        const int rate = 240; var radius = LawBalls.Radius(LawBall.Basketball);
        var rest = Array.FindIndex(states, b => b.Speed < .02f);
        Assert.InRange(rest, 1, (int)(17.5 * rate));
        var early = states[rate - 1]; var later = states[3 * rate - 1];
        var measured = (early.Velocity.X - later.Velocity.X) / 2;
        var predicted = Predicted(LawBall.Basketball, (early.Velocity.X + later.Velocity.X) / 2);
        Assert.True(MathF.Abs(measured - predicted) < .1f * predicted, $"decelerates {measured} vs {predicted}");
        AssertBackwardTravel(states.Select(b => b.Position.X));
        Assert.InRange(states[^1].Position.Y, BenchY + radius - .001f, BenchY + radius + .001f);
    }

    private static List<LawBody> RollAt20MetresPerSecond()
    {
        var radius = LawBalls.Radius(LawBall.Basketball);
        var scene = new LawScene();
        var ball = scene.Ball(LawBall.Basketball, At(-60, BenchY + radius), velocity: At(20, 0, 0), angular: At(0, 0, -20 / radius));
        var world = scene.Admit(SimulationCadence.Hz240);
        var states = new List<LawBody>();
        world.Step(world.TicksPerSecond, (_, state) => states.Add(state[ball]));
        return states;
    }

    [Fact]
    public void ABasketballRollingAt20MetresPerSecondAt240HzNeverRaisesItsSpin()
    {
        var states = RollAt20MetresPerSecond();
        var previousSpin = (double)(20 / LawBalls.Radius(LawBall.Basketball));
        for (var i = 0; i < states.Count; i++)
        {
            Assert.True(states[i].Spin <= previousSpin, $"tick {i + 1}: spin rises to {states[i].Spin} from {previousSpin}");
            previousSpin = states[i].Spin;
        }
    }

    [Fact]
    public void ABasketballRollingAt20MetresPerSecondAt240HzDeceleratesAtTheRollingLawOverASecondAndNeverReverses()
    {
        var states = RollAt20MetresPerSecond(); var radius = LawBalls.Radius(LawBall.Basketball);
        Assert.True(states[^1].Spin < states[0].Spin,
            $"the spin falls over the second (max {states.Max(b => b.Spin)}, first {states[0].Spin}, last {states[^1].Spin}, declared {20 / radius})");
        Assert.True(states.Min(b => b.Velocity.X) > 0 && states.Max(b => b.Angular.Z) < 0);
        var last = states[^1]; var predicted = Predicted(LawBall.Basketball, (20 + last.Velocity.X) / 2);
        Assert.True(MathF.Abs(20 - last.Velocity.X - predicted) < .1f * predicted, $"decelerates {20 - last.Velocity.X} vs {predicted}");
        Assert.True(MathF.Abs(last.Angular.Z + last.Velocity.X / radius) < .01f * last.Velocity.X / radius &&
            MathF.Abs(last.Position.Y - (BenchY + radius)) < .002f);
    }

    [Fact]
    public void ABodyWhoseCentreOfMassSitsOffItsOriginSpinsAboutThatCentreInFreeFlight()
    {
        var scene = new LawScene(bench: false);
        var body = scene.Sphere(At(0, 1), .2f, 1, LawMaterial.Ball(LawBall.Basketball) with { Rolling = 0 }, default, At(0, 0, 2), 0, 0,
            colliderOffset: At(.1f, 0, 0));
        var world = scene.Admit();
        var worst = 0f; var reach = 0f;
        world.Step(2 * world.TicksPerSecond, (_, state) =>
        {
            var p = state[body].Position;
            worst = MathF.Max(worst, MathF.Abs((p - At(.1f, 1)).Length() - .1f));
            reach = MathF.Max(reach, (p - At(0, 1)).Length());
        });
        Assert.True(worst < 3e-3f, $"the origin stays 0.1 m from the declared centre of mass (worst {worst})");
        Assert.True(reach > .19f, $"the origin really circles the centre (farthest {reach})");
    }

    [Fact]
    public void AHeavyBodyStrikingALightOneAtTheEnvelopeCannotCommitAStruckSpeedBeyond64()
    {
        var material = new LawMaterial(1, .1f, 0, 0);
        var scene = new LawScene(bench: false);
        var light = scene.Sphere(At(0, 5), .3f, 1, material, default, default, 0, 0);
        var heavy = scene.Sphere(At(-1.07f, 5), .3f, 100, material, At(64, 0, 0), default, 0, 0);
        var world = scene.Admit();
        var first = world.Step(1);
        Assert.True(Squared(first[light].Velocity) <= 64 * 64 && first[light].Velocity.X > 63.99f, $"struck {first[light].Velocity.X}");
        Assert.True(Squared(first[heavy].Velocity) <= 64 * 64 && first[heavy].Velocity.X < 63.9f, $"striker {first[heavy].Velocity.X}");
    }

    private static SimBody GuardBody(float vx, float vy, float vz, float wx, float wy, float wz) =>
        new() { Motion = RigidMotionKind.Dynamic, Vx = vx, Vy = vy, Vz = vz, Wx = wx, Wy = wy, Wz = wz };

    [Fact]
    public void TheEndOfSubstepGuardClampsAFiniteVelocityOfAnySize()
    {
        // Components near the format maximum: their squared length overflows, yet the vectors are finite and must clamp, not zero.
        var huge = GuardBody(3e38f, 3e38f, -3e38f, 3e38f, -3e38f, 2e38f);
        WorkshopConstraintSolver.ClampVelocity(huge);
        Assert.InRange(Squared(huge.LinearVelocity), 63.99 * 63.99, 64 * 64);
        Assert.InRange(Squared(huge.AngularVelocity), 127.99 * 127.99, 128 * 128);
        Assert.True(huge.Vx == huge.Vy && huge.Vx == -huge.Vz && huge.Wx == -huge.Wy && huge.Wz > 0, "and keeps its direction");
        // The spin's 3 : −3 : 2 direction. A plain per-component clamp, each component cut to ±128 rad/s, already fails the length
        // check above (128√3 rad/s); the defect this ratio catches is a per-component clamp rescaled to length 128, which keeps the
        // length but reads Wz ÷ Wx = 1 against the input's 2/3; ±0.05 sits inside half that gap.
        Assert.Equal(2f / 3f, huge.Wz / huge.Wx, .05f);
    }

    [Fact]
    public void TheEndOfSubstepGuardClampsAnOrdinaryOvershootKeepsAnInEnvelopeVelocityAndDropsOnlyANonFiniteOne()
    {
        var fast = GuardBody(0, -100, 0, 0, 0, 200);
        WorkshopConstraintSolver.ClampVelocity(fast);
        Assert.True(fast.Vy < -63.99f && fast.Wz > 127.99f && Squared(fast.LinearVelocity) <= 64 * 64);
        // The spin's own bound (§7 Max Speeds, 128 rad/s; failure: a missing spin clamp → Wz = 200 rad/s; correct ≤ 128 rad/s).
        Assert.True(Squared(fast.AngularVelocity) <= 128 * 128, $"|omega|² {Squared(fast.AngularVelocity)}");
        var inside = GuardBody(3, -4, 12, 1, 2, -3);
        WorkshopConstraintSolver.ClampVelocity(inside);
        Assert.Equal((3f, -4f, 12f, 1f, 2f, -3f), (inside.Vx, inside.Vy, inside.Vz, inside.Wx, inside.Wy, inside.Wz));
        // The clamp scales each vector on its own: the non-finite spin has no direction to keep and is zeroed, the finite velocity kept.
        // (A non-finite velocity beside a finite spin is TheMidSubstepClampZeroesANonFiniteVelocityWithoutTouchingTheFiniteOne.)
        var broken = GuardBody(1, 2, 3, 4, 5, float.PositiveInfinity);
        WorkshopConstraintSolver.ClampVelocity(broken);
        Assert.Equal((1f, 2f, 3f, 0f, 0f, 0f), (broken.Vx, broken.Vy, broken.Vz, broken.Wx, broken.Wy, broken.Wz));
    }

    // Blind hunter 11 (Story 9.4b final round): a NaN lane has no length to clamp to, so the envelope scale is 0, and the
    // mid-substep clamp zeroes such a vector instead of multiplying NaN (or infinity) by 0, which stays NaN.
    [Theory]
    [InlineData(float.NaN, 0f, 0f, 0f)]
    [InlineData(1f, float.NaN, 2f, 0f)]
    [InlineData(float.PositiveInfinity, 0f, 0f, 0f)]
    [InlineData(1f, float.NegativeInfinity, float.NaN, 0f)]
    [InlineData(3f, 4f, 0f, 1f)] // control: inside the envelope
    public void TheEnvelopeScaleOfANonFiniteVectorIsZero(float x, float y, float z, float expected) =>
        Assert.Equal(expected, WorkshopConstraintSolver.EnvelopeScale(x, y, z, 64f)); // §7 Max Speeds, 64 m/s

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void TheMidSubstepClampZeroesANonFiniteVelocityWithoutTouchingTheFiniteOne(float bad)
    {
        var body = GuardBody(bad, 2, 3, 4, -5, 6);
        WorkshopConstraintSolver.ClampVelocity(body);
        Assert.Equal((0f, 0f, 0f), (body.Vx, body.Vy, body.Vz));
        Assert.Equal((4f, -5f, 6f), (body.Wx, body.Wy, body.Wz));
    }

    // A 1 kg box (half extents 0.5, 1, 0.25 m, zero gravity) spins at 12 rad/s about its intermediate axis, tilted 0.2 rad so one
    // corner touches the floor's top face at admission, and reorients during the tick. The floor is elastic and frictionless
    // (restitution 1, friction 0) and declares contact work (8 m/s target) holding the row's preload.
    private static (LawWorld World, GpuBodyId Box, Vector3 Extents) ReorientingBox(float yawDegrees, float preload)
    {
        var half = new Vector3(.5f, 1f, .25f);
        var yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yawDegrees * MathF.PI / 180);
        var rotation = Quaternion.Normalize(yaw * Quaternion.CreateFromAxisAngle(Vector3.UnitX, .2f));
        var lowest = half.X * MathF.Abs(Vector3.Transform(Vector3.UnitX, rotation).Y) +
            half.Y * MathF.Abs(Vector3.Transform(Vector3.UnitY, rotation).Y) +
            half.Z * MathF.Abs(Vector3.Transform(Vector3.UnitZ, rotation).Y);
        var scene = new LawScene(bench: false);
        var floor = scene.StaticBox(new(0, 3f, 0), new(2f, .1f, 2f), material: new(1f, .1f, 0f, 0f));
        var box = scene.Box(new(0, 3.1f + lowest, 0), half, 1f, new(1f, .1f, 0f, 0f), rotation,
            // The lowest corner has positive world Z at this tilt; +X spin approaches the floor.
            angular: Vector3.Transform(new Vector3(12f, 0, 0), yaw), gravity: 0f);
        scene.ContactWork(floor, new(BodyTargetKind.NamedBody, box), 8f, preload, .05f, 72);
        return (scene.Admit(SimulationCadence.Hz240), box, half);
    }

    /// <summary>The box's kinetic energy, translational plus rotational about its principal axes (solid box, 1 kg), in J.</summary>
    private static double ReorientingEnergy(LawBody body, Vector3 half)
    {
        var spin = Vector3.Transform(body.Angular, Quaternion.Conjugate(body.Rotation));
        return .5 * body.Speed * body.Speed +
            ((double)half.Y * half.Y + (double)half.Z * half.Z) / 6 * spin.X * spin.X +
            ((double)half.X * half.X + (double)half.Z * half.Z) / 6 * spin.Y * spin.Y +
            ((double)half.X * half.X + (double)half.Y * half.Y) / 6 * spin.Z * spin.Z;
    }

    // Unpaid: the contact work holds no balance (its release row's cap is 0, Multi-Domain §1 drive ledger), so the set is unpaid
    // and Physics Core §7 Island Energy applies, read past the event window. The box starts on the floor's top face (no sink at
    // admission) and declares zero gravity, so after the corner contact it leaves the floor and the window closes; thirty ticks
    // leave the sustained part read on the free flight after it. Failure: a contact that keeps its Push speed, §7 Push-Out
    // Speed's 0.15 m/s on the 1 kg box → +11.25 mJ sustained; correct no gain; bound the envelope's 1 kg × 1e-5 J sustained and
    // 1/128 m transient. (A free-tumbling control, the primary reading of ruling I-M2, could not isolate the contact: it read the
    // contact Run +1.2e-6 to +1.3e-5 J above the control at the three yaws, positive in each; run log E8.) Margin: the largest
    // sustained excess read is 5.2e-6 J (yaw 0), about half the 1e-5 J bound; yaw 90 reads 9.7e-7 J and yaw 37 none (run log E10).
    [Theory]
    [InlineData(0f)]
    [InlineData(37f)]
    [InlineData(90f)]
    public void AReorientingAnisotropicBoxGainsNoUnpaidEnergyFromItsContact(float yawDegrees)
    {
        var (world, box, half) = ReorientingBox(yawDegrees, 0f);
        var initial = world.Initial(box);
        var samples = new List<IslandEnergyEnvelope.Sample>
            { new(ReorientingEnergy(initial, half), 0, 0, IslandEnergyEnvelope.Still(initial)) };
        WorkshopPhysicsEngine engine = null!;
        var turned = false;
        var end = world.Step(30, (tick, state) =>
        {
            var body = state[box];
            Assert.True(body.Finite);
            Assert.Equal(0f, PhysicsGpuAbi.ReadEnergyStores(state.World)[0].Energy.Value);
            if (tick == 1) turned = Quaternion.Dot(initial.Rotation, body.Rotation) < .99999f;
            samples.Add(new(ReorientingEnergy(body, half), 0, IslandEnergyEnvelope.BodiesInContact(engine), IslandEnergyEnvelope.Still(body)));
        }, prepare: e => engine = e);
        Assert.True(PhysicsGpuAbi.ReadContactWorks(end.World, end.Interactions)[0].OccurrenceCount > 0,
            "Precondition: the rotating box must actually reach the contact-work surface.");
        Assert.True(turned, "Precondition: the inertia frame must turn during the contact tick.");
        IslandEnergyEnvelope.Assert(IslandEnergyEnvelope.Read(samples, 0, 1, 1.0 / world.TicksPerSecond), 1, $"yaw {yawDegrees}");
    }

    // Paid, Physics Core §7 Store & Drive Ledgers over the tick: ΔK ≤ E_store debit + Σ|λ|ε_v + W_shortfall. Each release
    // substep's |λ| is at most its cap, the balance over (v_t + ε_v) (Multi-Domain §1 drive ledger), so Σ|λ|ε_v ≤ substeps ×
    // 12 J ÷ (8 + 1e-4) m/s × 1e-4 m/s, 3.0e-4 J at 240 Hz (h = 1/480 s); W_shortfall is the solver diagnostics read's for the tick.
    // Failure: a release applied through the start orientation's inverse inertia after the box has turned θ = 12 rad/s × 1/240 s
    // = 0.05 rad in the tick. That mis-sizes the spin change by up to θ·(1/I_min − 1/I_max)·|r × λ| = 0.05 × (1/0.104 − 1/0.417)
    // × |r × λ| = 0.36 |r × λ| rad/s, a gain error of up to |L|·0.36·|r × λ| ≈ 1.5 J per N·m·s of release angular impulse
    // (|L| = 0.354 × 12 = 4.25 kg·m²/s); a release of order 1 N·s at a lever of order 1 m predicts a gain error of order 1 J,
    // more than three decades above the 3.0e-4 J allowance. Correct: gain at most the debit, less the contact's losses.
    [Theory]
    [InlineData(0f)]
    [InlineData(37f)]
    [InlineData(90f)]
    public void AReorientingAnisotropicBoxGainsNoMoreKineticEnergyThanItsStorePaysInOneTick(float yawDegrees)
    {
        const float preload = 12f, targetSpeed = 8f;
        const double epsilonV = 1e-4;
        var (world, box, half) = ReorientingBox(yawDegrees, preload);
        var initial = world.Initial(box);
        var initialEnergy = ReorientingEnergy(initial, half);
        var substeps = 480 / world.TicksPerSecond;
        var allowance = substeps * preload / (targetSpeed + epsilonV) * epsilonV;
        WorkshopPhysicsEngine engine = null!;
        var end = world.Step(1, (_, state) =>
        {
            var body = state[box];
            Assert.True(body.Finite);
            var balance = PhysicsGpuAbi.ReadEnergyStores(state.World)[0].Energy.Value;
            Assert.InRange(balance, 0f, preload);
            var shortfall = 0.0;
            foreach (var record in engine.RowDiagnostics.Shortfalls) shortfall += record.Joules;
            var gain = ReorientingEnergy(body, half) - initialEnergy;
            Assert.True(gain <= preload - balance + allowance + shortfall,
                $"gain {gain:R} J, debit {preload - balance:R} J, shortfall {shortfall:R} J");
        }, prepare: e => engine = e);
        Assert.True(PhysicsGpuAbi.ReadEnergyStores(end.World)[0].Energy.Value < preload, "Precondition: the store must pay in the tick.");
        Assert.True(Quaternion.Dot(initial.Rotation, end[box].Rotation) < .99999f,
            "Precondition: the inertia frame must turn during the tick.");
    }

    // A 1 m wide face starts either wholly 0.1 mm inside the 0.2 mm slop band,
    // or tilted so its left/right edges penetrate 0.1/0.5 mm. With zero gravity and
    // friction, a band-only face retains some approach during the first 1/240 s:
    // it travels at most 0.0834 mm, so neither edge reaches the deep branch. The
    // remaining slop limits its subsequent approach as the gap closes. A mixed
    // face's incoming band edge follows the same row law, including when its deep
    // edge is separating. Observe full committed motion, not an internal solver pass.
    // The band face spun the other way mirrors the scene about x = 0 and is kept: it
    // catches a sign or edge-order defect that picks one edge regardless of spin.
    [Theory]
    [InlineData(false, .04f, 0f)]
    [InlineData(true, .04f, 0f)]
    [InlineData(false, 0f, .02f)]
    [InlineData(true, 0f, .02f)]
    [InlineData(false, -.04f, 0f)]
    [InlineData(true, -.04f, 0f)]
    public void AnIncomingEdgeInTheSlopBandKeepsItsAllowanceOnABandOrAMixedDepthFace(bool mixed, float spin, float fall)
    {
        const float halfWidth = .5f, halfHeight = .1f;
        var angle = mixed ? -MathF.Asin(.0004f / (2 * halfWidth)) : 0f;
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle);
        var scene = new LawScene();
        var id = scene.Box(new(0, LawScene.BenchY + halfHeight * MathF.Cos(angle) - (mixed ? .0003f : .0001f), 0),
            new(halfWidth, halfHeight, .1f), 1f, new(0f, .1f, 0f, 0f), rotation,
            velocity: new(0, -fall, 0), angular: new(0, 0, spin), gravity: 0f);
        var world = scene.Admit(SimulationCadence.Hz240);
        var initial = world.Initial(id);
        var incomingX = spin > 0 ? -halfWidth : halfWidth;
        static float EdgeSpeed(LawBody body, float x) =>
            (body.Velocity + Vector3.Cross(body.Angular, Vector3.Transform(new Vector3(x, -halfHeight, 0), body.Rotation))).Y;
        var before = EdgeSpeed(initial, incomingX);
        var observations = 0;
        world.Step(1, (_, state) =>
        {
            observations++;
            var body = state[id];
            Assert.True(body.Finite);
            var after = EdgeSpeed(body, incomingX);
            // One speculative law for every contact row (Physics Core §5.5 `Speculative`): a contact closes by at most its open gap
            // plus s_slop in a substep, so an incoming edge inside the slop band keeps approaching until it reaches the band's depth, and
            // a deeper point elsewhere on the face does not arrest it (the replaced engine arrested a mixed face as a whole; the band is
            // 0.2 mm, so no part passes a solid). An incoming band edge is never driven into the floor and never passes the band; an
            // incoming edge already deeper than the band (the mixed face's deep edge) is arrested.
            if (mixed && spin <= 0f)
                // The deep edge, 0.5 mm in, is arrested (failure: not arrested → after ≈ before = −0.02 m/s; failure: a kept Push
                // speed → up to +0.15 m/s, §7 Push-Out Speed; correct ≈ 0; each bound inside half its gap).
                Assert.InRange(after, -.01f, .05f);
            else
            {
                // An incoming band edge keeps its approach (failure: the face arrested as a whole → after ≈ 0; correct ≈ before =
                // −0.02 m/s: the edge travels 0.083 mm in the tick, inside its 0.1 mm open gap below s_slop = 0.2 mm, Physics Core
                // §5.5; ±0.01 m/s is half the gap).
                Assert.InRange(after, before - .01f, before + .01f);
                var edge = body.Position + Vector3.Transform(new Vector3(incomingX, -halfHeight, 0), body.Rotation);
                Assert.InRange(edge.Y - LawScene.BenchY, -.0002f, 0f);
            }
            // With gravity and friction absent, unilateral floor contact cannot pull the centre of mass downward (rotation may lower
            // the opposite edge). Failure: a contact holding the separating edge (+0.02 m/s) in tension → the centre pulled down by
            // 0.02 m/s ÷ (1 + 0.5² m/I_z) ≈ 5.2 mm/s, I_z = (0.5² + 0.1²)/3 kg·m² for the 1 kg box; correct: no lower than its start;
            // 2 mm/s bound.
            Assert.True(body.Velocity.Y >= initial.Velocity.Y - .002f);
        });
        Assert.Equal(1, observations);
    }

    [Fact]
    public void ACurvedSidesRollingRowActsOnlyAboutItsAxisProjectedIntoTheContactsTangentPlane()
    {
        // A declared isotropic inertia isolates angular impulse directions. The
        // plane normal is+Y, while the curved cylinder axis has a .15 Y component.
        // With zero ordinary friction, normal contact cannot change Y spin;
        // rolling must project the cylinder axis into the tangent plane as well.
        LawBody Observe(float rolling)
        {
            var scene = new LawScene();
            var tilt = MathF.Asin(.15f);
            var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -tilt) * new Quaternion(.5f, .5f, .5f, .5f);
            var support = .4f * .15f + .3f * MathF.Cos(tilt);
            var body = scene.Cylinder(new(0, LawScene.BenchY + support, 0), .3f, .4f, 1,
                new(0, .1f, 0, rolling), rotation, velocity: new(0, -1, 0), angular: new(0, .4f, 1), gravity: 0);
            scene.DeclareMassFrame(body, Vector3.One);
            return scene.Admit(SimulationCadence.Hz240).Step(1)[body];
        }
        var free = Observe(0);
        var resisted = Observe(.1f);
        // Intentional zero: with isotropic inertia and a +Y plane normal, a normal impulse's torque r × ŷ has no Y part, so the free
        // control's Y spin is unchanged up to rounding.
        Assert.InRange(MathF.Abs(free.Angular.Y - .4f), 0, 1e-6f);
        // Rolling acts about the axis projected into the tangent plane (failure: rolling about the unprojected axis, whose Y component is
        // 0.15 against 0.989 horizontal → the Y spin changes by 0.15 ÷ 0.989 ≈ 0.152 of the Z change; correct 0; 0.07 is under half).
        Assert.True(MathF.Abs(resisted.Angular.Y - free.Angular.Y) <= .07f * (free.Angular.Z - resisted.Angular.Z),
            $"Y spin change {resisted.Angular.Y - free.Angular.Y:R}, Z spin change {free.Angular.Z - resisted.Angular.Z:R}");
        // Unit mass/inertia and reach .5 give effective inverse mass<=1.25;
        // the1m/s impact supplies order.8N·s, hence .024N·m·s rolling capacity.
        // A1mrad/s response is a conservative positive control, not a fitted result.
        Assert.True(free.Angular.Z - resisted.Angular.Z > .001f,
            $"rolling spin {resisted.Angular.Z:R}, zero-Crr control {free.Angular.Z:R}");
    }
}

/// <summary>What a law test holds where the device reads its run controls and its activation network: held source enables (the
/// device's source-enable run controls) and a held closure for each contact node (what the device's activation network or endpoint
/// contacts would supply).</summary>
internal sealed record HeldControls(IReadOnlyList<(ElectricalSourceId Source, ElectricalEnable Enable)> Sources,
    IReadOnlyDictionary<SupplyNodeId, bool> Contacts)
{
    /// <summary>Nothing held: every source keeps its committed enable; the scene has no contact node.</summary>
    public static HeldControls None { get; } = new([], new Dictionary<SupplyNodeId, bool>());

    /// <summary>Every declared source held off. A held enable is committed, as the device's source-enable control is, so a source
    /// stays off until a later tick holds it on.</summary>
    public static HeldControls EverySourceOff(IPhysicsSceneDeclaration scene) => Every(scene, ElectricalEnable.Disabled);

    /// <summary>Every declared source held on, switching back on a source an earlier tick held off.</summary>
    public static HeldControls EverySourceOn(IPhysicsSceneDeclaration scene) => Every(scene, ElectricalEnable.Enabled);

    private static HeldControls Every(IPhysicsSceneDeclaration scene, ElectricalEnable enable) =>
        None with { Sources = scene.Electrical.Sources.ToArray().Select(source => (source.Id, enable)).ToArray() };
}

/// <summary>A test scene's tick inputs as the device composes them (ENGINE-ROW-KERNEL ruling R1; law-harness-supply-per-tick), never
/// hand-written source indices.</summary>
internal static class SupplyRoutes
{
    /// <summary>Every declared source's authored enable, in source order, for hand-built kernel inputs that close no route.</summary>
    public static ElectricalEnable[] Enables(IPhysicsSceneDeclaration scene) =>
        scene.Electrical.Sources.ToArray().Select(source => source.Enabled).ToArray();

    /// <summary>The inputs of the tick after <paramref name="committed"/>, composed as the device composes them
    /// (WorkshopSimulation): the device's own <see cref="TickControlComposition.For"/> over the committed world's electrical and
    /// drive-target reads and the held source-enable rows, validated as the device validates them, then
    /// <see cref="TickControlComposition.Compose"/> unmodified. A held contact closure stands where the device reads its activation
    /// network. Refused before the first tick with a setup-precondition <see cref="InvalidOperationException"/>, because the law harness
    /// cannot read what the device reads for them: a coordinate-endpoint contact (the device reads it from the committed actuator
    /// position), an airflow source with an Enable latch (the device reads it from activation memory), a contact node the test holds no
    /// closure for, and a held closure naming a node that is not a contact.</summary>
    public static PhysicsTickInputs Compose(IPhysicsSceneDeclaration scene, ReadOnlySpan<byte> committed, HeldControls held)
    {
        var nodes = scene.SupplyGraph.Nodes.ToArray();
        if (nodes.FirstOrDefault(node => node.CoordinateContact is not null) is { CoordinateContact: not null } endpoint)
            throw new InvalidOperationException(
                $"Setup precondition: contact node {endpoint.Id.Value} is a coordinate-endpoint contact, which the law harness cannot read.");
        if (scene.AirflowSources.ToArray().FirstOrDefault(source => source.Enable is not null) is { } latched)
            throw new InvalidOperationException(
                $"Setup precondition: airflow source {latched.Id.Value} has an Enable latch, which the law harness cannot read.");
        var contacts = nodes.Where(node => node.Kind == SupplyNodeKind.Contact).Select(node => node.Id).ToHashSet();
        foreach (var contact in contacts)
            if (!held.Contacts.ContainsKey(contact))
                throw new InvalidOperationException($"Setup precondition: contact node {contact.Value} has no held closure.");
        foreach (var named in held.Contacts.Keys)
            if (!contacts.Contains(named))
                throw new InvalidOperationException($"Setup precondition: held closure names node {named.Value}, which is not a contact.");
        var electrical = PhysicsGpuAbi.ReadElectrical(committed);
        var controls = TickControlComposition.For(electrical, PhysicsGpuAbi.ReadDriveTargets(committed),
            held.Sources.Select((hold, index) => SourceEnableRow(scene, hold, index)));
        controls.Validate(scene.Electrical.Sources.Length, scene.RevoluteDrives.Length);
        return TickControlComposition.Compose(scene.SupplyGraph, controls, id => held.Contacts[id], electrical,
            new PhysicsEnergyStoreRead(PhysicsGpuAbi.ReadEnergyStores(committed)), scene.AirflowSources);
    }

    /// <summary>Whether supply node <paramref name="node"/> is powered on the committed world <paramref name="committed"/> with no
    /// held controls, read from the compiled graph's own resolution. A scene with a contact node is refused (no closure is held).</summary>
    public static bool Powered(IPhysicsSceneDeclaration scene, ReadOnlySpan<byte> committed, SupplyNodeId node)
    {
        var electrical = PhysicsGpuAbi.ReadElectrical(committed);
        var controls = TickControlComposition.For(electrical, PhysicsGpuAbi.ReadDriveTargets(committed), []);
        return scene.SupplyGraph.Resolve(controls,
            contact => throw new InvalidOperationException($"Setup precondition: contact node {contact.Value} has no held closure."),
            electrical, new PhysicsEnergyStoreRead(PhysicsGpuAbi.ReadEnergyStores(committed))).Outputs.IsPowered(node);
    }

    /// <summary>One held source enable as the run-control row the device would hold for it. A law scene compiles no run-control table,
    /// so the row's identity is the hold's place in held order; <c>For</c> reads its lane, lane index and value only.</summary>
    private static (RunControlRow Row, RunControlValue Value) SourceEnableRow(IPhysicsSceneDeclaration scene,
        (ElectricalSourceId Source, ElectricalEnable Enable) hold, int index)
    {
        const CuriousContraptions.Abstractions.RunControlLane lane = CuriousContraptions.Abstractions.RunControlLane.SourceEnable;
        var owner = scene.Electrical.Sources.ToArray().Single(source => source.Id == hold.Source).Owner;
        var row = new RunControlRow(new((ulong)index + 1), owner, lane, RunControlLanes.Slot(scene, lane, owner, hold.Source), 0f, 0f,
            hold.Source);
        return (row, RunControlValue.Of(hold.Enable));
    }

    /// <summary>No drive slot's route closed, for hand-built kernel inputs.</summary>
    public static int[][] Open(IPhysicsSceneDeclaration scene) =>
        Enumerable.Repeat(Array.Empty<int>(), scene.SupplyGraph.DriveSlots).ToArray();

    /// <summary>No drive slot paid by a store, for hand-built kernel inputs.</summary>
    public static int[] NoStores(IPhysicsSceneDeclaration scene) =>
        Enumerable.Repeat(-1, scene.SupplyGraph.DriveSlots).ToArray();
}

internal sealed partial class LawScene
{
    /// <summary>Runs <paramref name="parts"/> in their order, or in reverse when <paramref name="reversed"/> (epics :4651: each case that
    /// declares two or more bodies, joints or releases runs in its forward and reverse declaration order).</summary>
    public static void InOrder(bool reversed, params Action[] parts)
    {
        if (reversed) Array.Reverse(parts);
        foreach (var part in parts) part();
    }
}
