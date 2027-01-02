using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Abstractions;
using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Bundle;

namespace CuriousContraptions.Gpu;

/// <summary>A compiled or native candidate refused before the Construct is sent.</summary>
internal abstract class WorkshopConstructionPreparationRefusal(string message, Exception cause) : ArgumentException(message, cause);

/// <summary>Compiles the bundle's declared bodies, geometry and materials; domain bindings remain separate.</summary>
public static partial class WorkshopPhysicsCompiler
{
    private static RigidMassProperties MassProperties(RigidBodyMassProperties mass) => new(
        new(mass.CentreOfMass.X, mass.CentreOfMass.Y, mass.CentreOfMass.Z),
        new(mass.PrincipalFrame.X, mass.PrincipalFrame.Y, mass.PrincipalFrame.Z, mass.PrincipalFrame.W),
        new(mass.PrincipalMoments.X), new(mass.PrincipalMoments.Y), new(mass.PrincipalMoments.Z));

    public static (Vector3 Position, Quaternion Rotation) SliderMovingTransform(
        Vector3 ownerPosition, Quaternion ownerRotation,
        ConstraintFrame baseFrame, ConstraintFrame movingFrame, float compression)
    {
        var rJointA = Quaternion.Multiply(ownerRotation, baseFrame.Rotation);
        var rB = Quaternion.Normalize(Quaternion.Multiply(rJointA, Quaternion.Conjugate(movingFrame.Rotation)));
        var axisWorld = Vector3.Transform(Vector3.UnitY, rJointA);
        var localAnchorAInWorld = Vector3.Transform(baseFrame.Position, ownerRotation);
        var localAnchorBInWorld = Vector3.Transform(movingFrame.Position, rB);
        var pB = ownerPosition + (localAnchorAInWorld - axisWorld * compression - localAnchorBInWorld);
        return (pB, rB);
    }

    public static (Vector3 Position, Quaternion Rotation) HingeMovingTransform(
        Vector3 ownerPosition, Quaternion ownerRotation,
        ConstraintFrame baseFrame, ConstraintFrame movingFrame, float initialAngleRad)
    {
        var rJointA = Quaternion.Multiply(ownerRotation, baseFrame.Rotation);
        var rAngle = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, initialAngleRad);
        var rB = Quaternion.Normalize(Quaternion.Multiply(Quaternion.Multiply(rJointA, rAngle), Quaternion.Conjugate(movingFrame.Rotation)));
        var localAnchorAInWorld = Vector3.Transform(baseFrame.Position, ownerRotation);
        var localAnchorBInWorld = Vector3.Transform(movingFrame.Position, rB);
        var pB = ownerPosition + (localAnchorAInWorld - localAnchorBInWorld);
        return (pB, rB);
    }

    internal readonly record struct InitialPose(CellOrigin Cell, LocalPosition Local, CanonicalRotation Rotation)
    {
        public Vector3 Position => new((Cell.X + Local.X) / 16f, (Cell.Y + Local.Y) / 16f, (Cell.Z + Local.Z) / 16f);
        public Quaternion Orientation => new(Rotation.X, Rotation.Y, Rotation.Z, Rotation.W);

        public static InitialPose Capture(Vector3 position, Quaternion rotation)
        {
            var x = CaptureChildAxis(position.X);
            var y = CaptureChildAxis(position.Y);
            var z = CaptureChildAxis(position.Z);
            return new(new(x.Cell, y.Cell, z.Cell), new(x.Local, y.Local, z.Local),
                CanonicalRotation.Normalize(rotation.X, rotation.Y, rotation.Z, rotation.W));
        }
    }

    private static (int Cell, float Local) CaptureChildAxis(float metres)
    {
        try { return WorkshopInput.Position(metres); }
        catch (ArgumentOutOfRangeException error) { throw new CanonicalChildPositionRefusal(error); }
    }

    internal sealed class CanonicalChildPositionRefusal(ArgumentOutOfRangeException cause)
        : WorkshopConstructionPreparationRefusal("Compiled child pose is outside the canonical position domain.", cause);

    internal sealed record InitialBodyAssembly(InitialPose[] Slots, int[] HingeOrder);

    /// <summary>What one coordinate kind compiles to inside a part's allocated identities: how many joints of that kind it has and the
    /// constraint coordinate of the joint at an index.</summary>
    internal sealed record CompiledCoordinateRoute(Func<CompiledPartIdentities, int> Count,
        Func<CompiledPartIdentities, int, ConstraintCoordinateReference> Reference);

    /// <summary>The compiled coordinate table: one row per <see cref="CoordinateKind"/>, read by transmission compilation, actuator
    /// resolution and supply drive targets.</summary>
    internal static readonly FrozenDictionary<CoordinateKind, CompiledCoordinateRoute> CompiledCoordinates =
        new Dictionary<CoordinateKind, CompiledCoordinateRoute>
        {
            { CoordinateKind.Prismatic, new(static ids => ids.Sliders.Length, static (ids, index) => new(ids.Sliders[index].Joint)) },
            { CoordinateKind.Revolute, new(static ids => ids.Hinges.Length, static (ids, index) => new(ids.Hinges[index].Joint)) },
        }.ToFrozenDictionary();

    /// <summary>The supply drive consumer of the declared joint <paramref name="coordinate"/>: the compiled joint's identity under the
    /// consumer kind that <see cref="SupplyConsumerRoutes"/> pairs with the coordinate kind (that table owns the pairing). False when
    /// the kind has no row; each caller answers that with its own refusal.</summary>
    internal static bool TryDriveConsumer(CompiledPartIdentities ids, CoordinateReference coordinate, out SupplyConsumer consumer)
    {
        consumer = default;
        if (!CompiledCoordinates.TryGetValue(coordinate.Kind, out var compiled) ||
            !SupplyConsumerRoutes.TryGetDrive(coordinate.Kind, out var kind) || !SupplyConsumerRoutes.TryGet(kind, out var drive) ||
            !CoordinateKinds.TryGet(coordinate.Kind, out var identity)) return false;
        consumer = drive.Of(identity.Identity(compiled.Reference(ids, coordinate.Index)));
        return true;
    }

    /// <summary>One baked collider as the compiler declares it on a body: its admitted shape, local pose, radius, half extents and
    /// participation, under the given identities.</summary>
    internal static ColliderDeclaration Declare(GpuColliderId id, GpuBodyId body, GpuMaterialId material, ColliderDescriptor descriptor)
    {
        var shape = ExtractedCollider.Admit(descriptor);
        return new(id, body, material, shape.ShapeKind, shape.LocalPose, new(shape.Radius), shape.HalfExtents)
            { Participation = shape.Participation, StressConcentration = shape.StressConcentration };
    }

    internal static InitialBodyAssembly AssembleInitialBodies(InitialPose root, IReadOnlyDictionary<string, float> parameters,
        IReadOnlyList<PrismaticSliderDescriptor> sliders, IReadOnlyList<RevoluteHingeDescriptor> hinges)
    {
        var slots = new InitialPose[1 + sliders.Count + hinges.Count];
        slots[0] = root;
        for (var i = 0; i < sliders.Count; i++)
        {
            var slider = sliders[i];
            var (position, rotation) = SliderMovingTransform(root.Position, root.Orientation,
                new(slider.BaseFrame.Position, slider.BaseFrame.Rotation),
                new(slider.MovingFrame.Position, slider.MovingFrame.Rotation), slider.Compression.Evaluate(parameters));
            slots[1 + i] = InitialPose.Capture(position, rotation);
        }

        var hingeOrder = HingeSupportOrder.Resolve(sliders.Count, hinges);
        foreach (var i in hingeOrder)
        {
            var hinge = hinges[i];
            var support = slots[hinge.Support.Value];
            var angle = hinge.InitialAngle.Evaluate(parameters) * (MathF.PI / 180f);
            var (position, rotation) = HingeMovingTransform(support.Position, support.Orientation,
                new(hinge.BaseFrame.Position, hinge.BaseFrame.Rotation),
                new(hinge.MovingFrame.Position, hinge.MovingFrame.Rotation), angle);
            slots[1 + sliders.Count + i] = InitialPose.Capture(position, rotation);
        }
        return new(slots, hingeOrder);
    }

    public static IPhysicsSceneDeclaration Compile(ICoreServices core, IBundleServices bundle, WorkshopConstruction construction, PhysicsDocumentId document) =>
        Compile(core, bundle, construction, document, null);

    /// <summary>Compiles the construction. A construction whose admission refuses it for initial interpenetration
    /// (<see cref="AdmissionRefusal.InitialInterpenetration"/>, Scene Graph &amp; Compilation §1) is a refused edit: the refusal reaches the
    /// editor as <see cref="WorkshopEditRejection.InitialOverlap"/>, carrying the admission refusal as its cause.</summary>
    internal static IPhysicsSceneDeclaration Compile(ICoreServices core, IBundleServices bundle,
        WorkshopConstruction construction, PhysicsDocumentId document, PuzzleDefinition? definition)
    {
        try
        {
            return new Compilation(core, bundle, construction, document, definition).Build();
        }
        catch (AdmissionRefusedException refused) when (refused.Reason == AdmissionRefusal.InitialInterpenetration)
        {
            throw new WorkshopEditRejectedException(WorkshopEditRejection.InitialOverlap,
                "A part would start inside a moving part or a hollow wall. Move it clear.", refused);
        }
    }

    private sealed partial class Compilation
    {
        private readonly WorkshopConstruction construction;
        private readonly PhysicsDocumentId document;
        private readonly CompiledIdentityMap identities;
        private readonly ISupplyTopology topology;
        private readonly ICoreServices core;
        private readonly IBundleServices bundle;
        private readonly SupplyNodeDeclaration[] supplyNodes;
        private readonly List<RigidBodyDeclaration> bodies = new(16);
        private readonly List<ColliderDeclaration> colliders = new(32);
        private readonly List<ContactMaterialDeclaration> materials = new(32);
        private readonly List<ResidenceSensorDeclaration> sensors = new(4);
        private readonly List<PassageSensorDeclaration> passageSensors = new(4);
        private readonly List<PlanarGuideDeclaration> guides = new(4);
        private readonly List<ContactTriggerDeclaration> triggers = new(4);
        private readonly List<ContactWorkDeclaration> contactWorks = new(4);
        private readonly List<ContactTouchDeclaration> contactTouches = [];
        private readonly List<EnergyStoreDeclaration> energyStores = new(4);
        private readonly List<ChamberRegionDeclaration> chamberRegions = new();
        private readonly List<FiniteWorkActuatorDeclaration> finiteWorkActuators = new();
        private readonly List<PrismaticConstraintDeclaration> prismatics = new(4);
        private readonly List<PrismaticDriveDeclaration> drives = new(4);
        private readonly List<RevoluteConstraintDeclaration> revolutes = new(4);
        private readonly List<RevoluteDriveDeclaration> revoluteDrives = new(4);
        private readonly List<CompliantSurfaceDeclaration> compliantSurfaces = new(4);
        private readonly List<DrivenSurfaceDeclaration> drivenSurfaces = new();
        private readonly List<MechanicalTransmissionDeclaration> internalTransmissions = new();
        private readonly List<ElectricalSourceDeclaration> electricalSources = new(4);
        private readonly List<OrientationSensorDeclaration> orientationSensors = new(4);
        private readonly List<ContactLoadSensorDeclaration> contactLoads = new(4);

        public Compilation(ICoreServices core, IBundleServices bundle, WorkshopConstruction construction,
            PhysicsDocumentId document, PuzzleDefinition? definition)
        {
            construction.Validate(core.Supply, bundle, definition);
            this.core = core; this.bundle = bundle;
            this.construction = construction;
            this.document = document;
            identities = construction.Instances.Identities;
            topology = WorkshopSupplyCompiler.Compile(core.Supply, construction, DeclaredPhysics.Of);
            supplyNodes = topology.Nodes.ToArray();
        }

        public IPhysicsSceneDeclaration Build()
        {
            CompileBench();
            CompileBodies();
            CompileGas();
            CompileSensors();
            CompileAirflow();
            CompileCoordinateTravel();
            var (tensile, ropeGuides, transmissions) = CompileConnections();
            return core.CreatePhysicsScene(document, identities.NextIdentity, bodies.ToArray(), colliders.ToArray(), materials.ToArray(), sensors.ToArray(), guides.ToArray(), triggers.ToArray(), contactWorks.ToArray(), orientationSensors.ToArray(), electricalSources.OrderBy(source => source.Id.Value).ToArray(),
                WorkshopSupplyCompiler.StorageBindings(topology), prismatics.ToArray(),
                supplyNodes, topology.Edges.ToArray(), contactLoads.ToArray(), drives.ToArray(), tensile.ToArray(), revolutes.ToArray(),
                compliantSurfaces.ToArray(), revoluteDrives.ToArray(),
                ropeGuides: ropeGuides.ToArray(),
                transmissions: transmissions.ToArray(), drivenSurfaces: drivenSurfaces.ToArray(), energyStores: energyStores.ToArray(),
                chamberRegions: chamberRegions.ToArray(), finiteWorkActuators: finiteWorkActuators.ToArray(),
                gasStores: gasStores.ToArray(), gasShapes: gasShapes.ToArray(), inventoryMasses: inventoryMasses.ToArray(),
                ambientLoads: ambientLoads.ToArray(), integrityObservers: integrityObservers.ToArray(),
                airflowSources: airflowSources.ToArray(), airflowReceivers: airflowReceivers.ToArray(),
                rotaryAirflowCaptures: rotaryAirflowCaptures.ToArray(), coordinateTravelObservers: coordinateTravelObservers.ToArray(),
                contactTouches: contactTouches.ToArray(), passageSensors: passageSensors.ToArray(),
                standingDraws: WorkshopSupplyCompiler.StandingDrawBindings(topology), targetClassCount: identities.TargetClasses.Count);
        }

        private void AddGeometry(GpuBodyId owner, GpuMaterialId material, IReadOnlyList<GpuColliderId> colliderIdentities,
            IReadOnlyList<CuriousContraptions.Abstractions.ColliderDescriptor> shapes)
        {
            var surface = shapes[0].Material;
            if (shapes.Any(shape => shape.Material != surface))
                throw new ArgumentException("One compiled body must declare one contact material.");
            materials.Add(new(material, new(surface.Restitution), new(surface.BounceThreshold),
                new(surface.Friction), new(surface.RollingResistance)));
            for (var i = 0; i < shapes.Count; i++)
                colliders.Add(Declare(colliderIdentities[i], owner, material, shapes[i]));
        }

        private GpuBodyId ResolvePortBody(GpuBodyId instanceId, CuriousContraptions.Abstractions.PackageBodyIndex bodyIndex)
        {
            if (bodyIndex.Value == 0) return instanceId;
            var partIds = identities[instanceId];
            if (bodyIndex.Value <= partIds.Sliders.Length)
                return partIds.Sliders[bodyIndex.Value - 1].Body;
            var hingeIndex = bodyIndex.Value - 1 - partIds.Sliders.Length;
            if (hingeIndex < partIds.Hinges.Length)
                return partIds.Hinges[hingeIndex].Body;
            throw new ArgumentException($"Invalid port body index {bodyIndex.Value} for {instanceId}");
        }

        private void CompileSliders(IWorkshopInstance instance, CompiledPartIdentities rows, IReadOnlyDictionary<string, float> parameters,
            IReadOnlyDictionary<ParameterId, float> values, IReadOnlyList<PrismaticSliderDescriptor> sliders, InitialPose[] poses)
        {
            for (var i = 0; i < sliders.Count; i++)
            {
                var slider = sliders[i];
                var moving = rows.Sliders[i].Body;
                var pose = poses[1 + i];
                var body = slider.MovingBody;
                var movingMass = body.MassFrame.Evaluate(values, GasMassReferences.Resolve(new(1 + i),
                    DeclaredPhysics.Of(instance.PartId).Mechanical!.GasStores, values));
                movingMass.Validate(KinematicMode.Dynamic);
                bodies.Add(new(moving, instance.Id, RigidMotionKind.Dynamic, pose.Cell, pose.Local, pose.Rotation, default, default, new(movingMass.Mass),
                    new(movingMass.Gravity.X, movingMass.Gravity.Y, movingMass.Gravity.Z), new(movingMass.LinearDrag), MassProperties(movingMass)));
                AddGeometry(moving, rows.Sliders[i].Material, rows.Sliders[i].Colliders, bundle.BodyColliders(DeclaredPhysics.Of(instance.PartId), new(1 + i), parameters));
                var joint = rows.Sliders[i].Joint;
                prismatics.Add(new(joint, instance.Id, moving,
                    new(slider.BaseFrame.Position, slider.BaseFrame.Rotation), new(slider.MovingFrame.Position, slider.MovingFrame.Rotation),
                    slider.LowerLimit.Evaluate(parameters), slider.UpperLimit.Evaluate(parameters), slider.Stiffness.Evaluate(parameters), slider.Damping.Evaluate(parameters),
                    slider.BodiesCollide ? ConnectedCollision.Enabled : ConnectedCollision.Disabled));
                if (slider.Drive is not { } drive) continue;
                drives.Add(new(joint, drive.Target.Evaluate(parameters), drive.MaxSpeed.Evaluate(parameters),
                    drive.StoppingAcceleration.Evaluate(parameters), drive.MaxEffort.Evaluate(parameters), drive.MaxPower.Evaluate(parameters),
                    drive.Selection, drive.Inactive,
                    drive.Positive is { } positive ? rows.Supply[positive].Node : default,
                    drive.Negative is { } negative ? rows.Supply[negative].Node : default));
            }
        }

        private void CompileHinges(IWorkshopInstance instance, CompiledPartIdentities rows, IReadOnlyDictionary<string, float> parameters,
            IReadOnlyDictionary<ParameterId, float> values, IReadOnlyList<RevoluteHingeDescriptor> hinges, InitialBodyAssembly initial)
        {
            foreach (var i in initial.HingeOrder)
            {
                var hinge = hinges[i];
                var moving = rows.Hinges[i].Body;
                var support = identities.Body(instance.Id, hinge.Support);
                var pose = initial.Slots[1 + rows.Sliders.Length + i];

                var body = hinge.MovingBody;
                var movingMass = body.MassFrame.Evaluate(values, GasMassReferences.Resolve(new(1 + rows.Sliders.Length + i),
                    DeclaredPhysics.Of(instance.PartId).Mechanical!.GasStores, values));
                movingMass.Validate(KinematicMode.Dynamic);
                bodies.Add(new(moving, instance.Id, RigidMotionKind.Dynamic, pose.Cell, pose.Local, pose.Rotation, default, default, new(movingMass.Mass),
                    new(movingMass.Gravity.X, movingMass.Gravity.Y, movingMass.Gravity.Z), new(movingMass.LinearDrag), MassProperties(movingMass)));
                AddGeometry(moving, rows.Hinges[i].Material, rows.Hinges[i].Colliders, bundle.BodyColliders(DeclaredPhysics.Of(instance.PartId), new(1 + rows.Sliders.Length + i), parameters));
                var joint = rows.Hinges[i].Joint;
                revolutes.Add(new(joint, support, moving,
                    new(hinge.BaseFrame.Position, hinge.BaseFrame.Rotation), new(hinge.MovingFrame.Position, hinge.MovingFrame.Rotation),
                    hinge.LowerLimit, hinge.UpperLimit, hinge.Travel, hinge.Stiffness.Evaluate(parameters), hinge.Damping.Evaluate(parameters),
                    hinge.FrictionTorque.Evaluate(parameters),
                    hinge.BodiesCollide ? ConnectedCollision.Enabled : ConnectedCollision.Disabled));
                if (hinge.Drive is not { } rotary) continue;
                revoluteDrives.Add(new(joint, rotary.TargetSpeed.Evaluate(parameters), rotary.MaxTorque.Evaluate(parameters),
                    rotary.MaxSpeed.Evaluate(parameters)));
            }
        }
        /// <summary>One static body at the origin with a collider for each solid of the bench.</summary>
        private void CompileBench()
        {
            var bench = identities.Bench;
            bodies.Add(new(bench, bench, RigidMotionKind.Static, default, default, CanonicalRotation.Identity,
                default, default, new(0f), default, new(0f), default));
            // Static surfaces and boxes declare zero rolling resistance; only a ball material carries a coefficient.
            materials.Add(new(identities.BenchMaterial, new(1f), new(.1f), new(.3f), new(0f)));
            for (var row = 0; row < WorkbenchSolids.Rows.Length; row++)
            {
                var solid = WorkbenchSolids.Rows[row];
                colliders.Add(new(identities.BenchColliders[row], bench, identities.BenchMaterial, solid.Kind,
                    new(solid.At, CanonicalRotation.Identity), solid.Radius, solid.HalfExtents));
            }
        }

        private void CompileBodies()
        {
            foreach (var instance in construction.Instances)
            {
                var entry = DeclaredPhysics.Of(instance.PartId);
                if (entry.Footprint.Bodies == 0)
                {
                    ValidateBodylessGeometry(entry);
                    continue;
                }
                var rows = identities[instance.Id];
                var parameters = DeclaredPhysics.Parameters(instance);
                var shapes = bundle.Colliders(entry, parameters);
                var mechanical = entry.Mechanical;
                var values = parameters.ToDictionary(pair => new ParameterId(pair.Key), pair => pair.Value);
                var mass = mechanical is { } declared ? declared.MassFrame.Evaluate(values,
                    GasMassReferences.Resolve(new(0), declared.GasStores, values)) : default;
                var mode = (mechanical?.KinematicMode ?? KinematicMode.Static) switch
                {
                    KinematicMode.Static => RigidMotionKind.Static,
                    KinematicMode.Dynamic => RigidMotionKind.Dynamic,
                    _ => throw new ArgumentException("Unsupported authored body mode.")
                };
                if (mechanical is not null) mass.Validate(mechanical.KinematicMode);
                var sliders = mechanical?.Sliders ?? [];
                var hinges = GeometryPositions.Hinges(entry, parameters);
                if (entry.Footprint.Bodies != 1 + sliders.Count + hinges.Count ||
                    entry.Footprint.MovingBodies != sliders.Count + hinges.Count + (mode == RigidMotionKind.Dynamic ? 1 : 0) ||
                    entry.Footprint.PrismaticConstraints != sliders.Count ||
                    entry.Footprint.RevoluteConstraints != hinges.Count)
                    throw new ArgumentException("Physical declaration disagrees with its compiled footprint.");
                bodies.Add(new(instance.Id, instance.Id, mode, instance.Cell, instance.Local, instance.Rotation, default, default,
                    new(mass.Mass), new(mass.Gravity.X, mass.Gravity.Y, mass.Gravity.Z), new(mass.LinearDrag),
                    mode == RigidMotionKind.Dynamic ? MassProperties(mass) : default, identities.BodyClasses(instance.Id)));
                AddGeometry(instance.Id, rows.Material, rows.Colliders, shapes);
                var initial = AssembleInitialBodies(new(instance.Cell, instance.Local, instance.Rotation), parameters, sliders, hinges);
                CompileSliders(instance, rows, parameters, values, sliders, initial.Slots);
                CompileHinges(instance, rows, parameters, values, hinges, initial);
                if (mechanical is not null) CompileExtrusions(instance.Id, rows, mechanical.Extrusions);
                if (mechanical is not null) CompileDrivenSurfaces(instance.Id, rows, parameters, mechanical.DrivenSurfaces);
                if (mechanical?.CompliantSurface is { } compliant)
                {
                    compliantSurfaces.Add(new CompliantSurfaceDeclaration(
                        rows.CompliantSurface,
                        instance.Id,
                        compliant.HalfExtents.X,
                        compliant.HalfExtents.Y,
                        compliant.RestHeight,
                        compliant.MaxStroke,
                        compliant.ArrivalDepth,
                        compliant.Tension.Evaluate(parameters),
                        compliant.DampingRatio.Evaluate(parameters)));
                }
                if (mechanical is not null) CompileTransmissions(instance.Id, rows, parameters, mechanical.Transmissions, mechanical.Retentions, mechanical.Sliders);
            }
        }

        private void CompileDrivenSurfaces(GpuBodyId owner, CompiledPartIdentities rows,
            IReadOnlyDictionary<string, float> parameters, IReadOnlyList<DrivenSurfaceDescriptor> surfaces)
        {
            for (var index = 0; index < surfaces.Count; index++)
            {
                var surface = surfaces[index];
                var carrier = ResolvePortBody(owner, surface.Carrier);
                var colliderRows = surface.Carrier.Value == 0 ? rows.Colliders :
                    surface.Carrier.Value <= rows.Sliders.Length ? rows.Sliders[surface.Carrier.Value - 1].Colliders :
                    rows.Hinges[surface.Carrier.Value - 1 - rows.Sliders.Length].Colliders;
                drivenSurfaces.Add(new(rows.DrivenSurfaces[index], carrier, colliderRows[surface.Collider.Value],
                    surface.Face, rows.Hinges[surface.Source.Index].Joint, surface.LocalDirection,
                    surface.TravelPerRadian.Evaluate(parameters)));
            }
        }

        private void CompileExtrusions(GpuBodyId owner, CompiledPartIdentities rows, IReadOnlyList<ClippedExtrusionDescriptor> extrusions)
        {
            foreach (var extrusion in extrusions)
            {
                var joint = rows.Sliders[extrusion.Coordinate.Index];
                var colliderId = joint.Colliders[extrusion.Collider.Value];
                var index = colliders.FindIndex(collider => collider.Id == colliderId);
                colliders[index] = colliders[index] with
                {
                    Extrusion = new(joint.Joint, ResolvePortBody(owner, extrusion.MaterialBody),
                        ResolvePortBody(owner, extrusion.ClippingBody), extrusion.Cut, extrusion.DistalOffset, extrusion.HalfExtents)
                };
            }
        }

        private void CompileTransmissions(GpuBodyId owner, CompiledPartIdentities rows,
            IReadOnlyDictionary<string, float> parameters, IReadOnlyList<MechanicalTransmissionDescriptor> transmissions,
            IReadOnlyList<PrismaticRetentionDescriptor> retentions, IReadOnlyList<PrismaticSliderDescriptor> sliders)
        {
            for (var index = 0; index < transmissions.Count; index++)
            {
                var item = transmissions[index];
                var driving = ResolveCoordinate(rows, item.Driving);
                var driven = ResolveCoordinate(rows, item.Driven);
                var ratio = item.Ratio.Evaluate(parameters);
                var closeSeconds = item.CloseSeconds?.Evaluate(parameters) ?? 0f;
                PrismaticRetentionId? retentionId = null;
                var initial = 0f;
                foreach (var retention in retentions)
                    if (retention.WindingTransmission == item.Id)
                    {
                        retentionId = rows.Retentions[retention.Id];
                        // 0f - c keeps an uncompressed store at +0, the value the wire's default elision decodes,
                        // so local and decoded declarations agree bit for bit.
                        initial = 0f - sliders[retention.Coordinate.Index].Compression.Evaluate(parameters);
                    }
                internalTransmissions.Add(new(rows.Transmissions[item.Id], driving, driven, ratio, item.ConstraintKind, closeSeconds, owner, retentionId, initial));
            }
        }

        private static ConstraintCoordinateReference ResolveCoordinate(CompiledPartIdentities rows, CoordinateReference coordinate) =>
            CompiledCoordinates.TryGetValue(coordinate.Kind, out var route)
                ? route.Reference(rows, coordinate.Index)
                : throw new ArgumentException("Unsupported constraint coordinate.");

        private static void ValidateBodylessGeometry(BundleEntry entry)
        {
            if (entry.Mechanical is not null || entry.Colliders.Count != 0 ||
                entry.Presentation.Bodies.Count != 0 || entry.Footprint.MovingBodies != 0 ||
                entry.Footprint.PrismaticConstraints != 0 || entry.Footprint.RevoluteConstraints != 0)
                throw new ArgumentException("Logical owner declares inconsistent physical geometry.");
        }

        private void CompileSensors()
        {
            CompileOrientationSensors();
            CompileResidenceSensors();
            CompilePassageSensors();
            CompilePlanarGuides();
            CompileElectricalSources();
            CompileContactTriggers();
            CompileContactWorks();
            CompileContactTouches();
            CompileEnergyStores();
            CompileChambersAndActuators();
            CompileContactLoads();
        }

        private void CompileOrientationSensors()
        {
            foreach (var owner in construction.Instances.OfType<WorkshopGenericInstance>())
                foreach (var orientation in DeclaredPhysics.Of(owner.PartId).Signal?.Nodes.OfType<SignalOrientationDescriptor>() ?? [])
                {
                    var body = bodies.Single(row => row.Id == identities.Body(owner.Id, orientation.Body));
                    orientationSensors.Add(new(identities[owner.Id].Signals[orientation.Id].Orientation, body.Id,
                        body.Rotation, OrientationThreshold.Degrees(orientation.ThresholdDegrees)));
                }
        }

        private void CompileResidenceSensors()
        {
            foreach (var owner in construction.Instances.OfType<WorkshopGenericInstance>())
                foreach (var residence in DeclaredPhysics.Of(owner.PartId).Mechanical?.ResidenceSensors ?? [])
                {
                    var (frame, pose) = FrameLocalPose(owner, residence.Frame, residence.Position, residence.Rotation);
                    sensors.Add(CompileResidenceSensor(residence, frame, pose, identities[owner.Id].ResidenceSensors[residence.Id],
                        owner.Parameters.ToBundleValues(), construction.Puzzle, construction.Instances));
                }
        }

        /// <summary>Each passage aperture in its frame body's coordinates (D12), with its minimum crossing speed evaluated from the
        /// owner's parameters.</summary>
        private void CompilePassageSensors()
        {
            foreach (var owner in construction.Instances.OfType<WorkshopGenericInstance>())
                foreach (var passage in DeclaredPhysics.Of(owner.PartId).Signal?.Nodes.OfType<SignalPassageDescriptor>() ?? [])
                {
                    var (frame, pose) = FrameLocalPose(owner, passage.Frame, passage.LocalPosition, passage.LocalRotation);
                    passageSensors.Add(new(identities[owner.Id].Signals[passage.Id].Passage, frame, pose,
                        new(passage.ApertureRadius), new(passage.RearmClearance),
                        new(passage.MinimumCrossingSpeed.Evaluate(owner.Parameters.ToBundleValues()))));
                }
        }

        /// <summary>A volume declared in instance-root coordinates, expressed in its frame body's (D11, D12): the root pose turned by
        /// the owner's rotation, then taken relative to the frame body's compiled initial pose, so it moves with that body.</summary>
        private (GpuBodyId Frame, RigidLocalPose Pose) FrameLocalPose(WorkshopGenericInstance owner, PackageBodyIndex frameIndex,
            Vector3 localPosition, Quaternion localRotation)
        {
            var ownerRotation = new Quaternion(owner.Rotation.X, owner.Rotation.Y, owner.Rotation.Z, owner.Rotation.W);
            var root = new Vector3((owner.Cell.X + owner.Local.X) / 16f, (owner.Cell.Y + owner.Local.Y) / 16f,
                (owner.Cell.Z + owner.Local.Z) / 16f);
            var position = root + Vector3.Transform(localPosition, ownerRotation);
            var rotation = Quaternion.Normalize(ownerRotation * localRotation);
            var frame = bodies.Single(row => row.Id == identities.Body(owner.Id, frameIndex));
            var frameRotation = new Quaternion(frame.Rotation.X, frame.Rotation.Y, frame.Rotation.Z, frame.Rotation.W);
            var inverse = Quaternion.Inverse(frameRotation);
            var local = Vector3.Transform(position - new InitialPose(frame.Cell, frame.Local, frame.Rotation).Position, inverse);
            var turn = Quaternion.Normalize(inverse * rotation);
            return (frame.Id, new(new(local.X, local.Y, local.Z), CanonicalRotation.Normalize(turn.X, turn.Y, turn.Z, turn.W)));
        }

        private void CompilePlanarGuides()
        {
            foreach (var owner in construction.Instances.OfType<WorkshopGenericInstance>())
            {
                var parameters = owner.Parameters.ToBundleValues();
                foreach (var guide in DeclaredPhysics.Of(owner.PartId).Mechanical?.PlanarGuides ?? [])
                {
                    var targets = ResolveTarget(guide.Target, construction.Puzzle, construction.Instances);
                    var (frame, pose) = FrameLocalPose(owner, guide.Frame, guide.Position, guide.Rotation);
                    guides.Add(new(identities[owner.Id].PlanarGuides[guide.Id], frame, targets, pose,
                        new(guide.Minimum.X, guide.Minimum.Y, guide.Minimum.Z),
                        new(guide.Maximum.X, guide.Maximum.Y, guide.Maximum.Z),
                        new(guide.SupportHeight), new(guide.SupportMargin.Evaluate(parameters)),
                        new(guide.MaximumAcceleration.Evaluate(parameters))));
                }
            }
        }

        private void CompileElectricalSources()
        {
            foreach (var owner in construction.Instances.OfType<WorkshopGenericInstance>())
                foreach (var source in (DeclaredPhysics.Of(owner.PartId).Electrical?.SupplyGraph.Nodes ?? []).OfType<SupplySourceDescriptor>())
                    electricalSources.Add(ElectricalSourceFor(identities[owner.Id].Supply[source.Id].Source, owner.Id, source.Payment, owner.Parameters,
                        identities[owner.Id].Hinges));
        }

        private void CompileContactTriggers()
        {
            foreach (var trigger in construction.Instances.OfType<WorkshopGenericInstance>())
                foreach (var contact in DeclaredPhysics.Of(trigger.PartId).Signal?.Nodes.OfType<SignalContactDescriptor>() ?? [])
                    triggers.Add(new(identities[trigger.Id].Signals[contact.Id].Trigger, identities.Body(trigger.Id, contact.Body),
                        ResolveTarget(contact.Target, construction.Puzzle, construction.Instances),
                        new(trigger.Parameters[contact.ThresholdParameter])));
        }

        private void CompileEnergyStores()
        {
            foreach (var owner in construction.Instances.OfType<WorkshopGenericInstance>())
                foreach (var store in DeclaredPhysics.Of(owner.PartId).Mechanical?.EnergyStores ?? [])
                {
                    var parameters = owner.Parameters.ToBundleValues();
                    if (store.Selection is { } selection && parameters[selection.Parameter.Value] != selection.Option) continue;
                    energyStores.Add(new(identities[owner.Id].EnergyStores[store.Id], identities.Body(owner.Id, store.Owner),
                        new(store.Capacity.Evaluate(parameters)), new(store.InitialEnergy.Evaluate(parameters)),
                        new(store.MaximumChargePower.Evaluate(parameters))));
                }
        }

        private void CompileChambersAndActuators()
        {
            foreach (var owner in construction.Instances.OfType<WorkshopGenericInstance>())
            {
                var mechanical = DeclaredPhysics.Of(owner.PartId).Mechanical;
                var rows = identities[owner.Id];
                foreach (var region in mechanical?.ChamberRegions ?? [])
                {
                    var pose = new RigidLocalPose(new(region.Position.X, region.Position.Y, region.Position.Z),
                        CanonicalRotation.Normalize(region.Rotation.X, region.Rotation.Y, region.Rotation.Z, region.Rotation.W));
                    chamberRegions.Add(new(rows.ChamberRegions[region.Id], identities.Body(owner.Id, region.Frame),
                        identities.Collider(owner.Id, region.Frame, region.ParticipationCollider),
                        ResolveTarget(region.Target, construction.Puzzle, construction.Instances), pose,
                        region.Shape, new(region.HalfExtents.X, region.HalfExtents.Y, region.HalfExtents.Z), region.Exit, region.MinimumWidth,
                        region.MaximumWidth, region.ContainmentAllowance, region.MaximumRelativeSpeed, region.Participation));
                }
                foreach (var actuator in mechanical?.FiniteWorkActuators ?? [])
                    finiteWorkActuators.Add(new(rows.FiniteWorkActuators[actuator.Id], rows.EnergyStores[actuator.Store],
                        rows.ChamberRegions[actuator.Region], new(actuator.TargetSpeed.Evaluate(owner.Parameters.ToBundleValues())),
                        actuator.ExitPadding));
            }
        }

        private void CompileContactWorks()
        {
            foreach (var owner in construction.Instances.OfType<WorkshopGenericInstance>())
                foreach (var work in DeclaredPhysics.Of(owner.PartId).Mechanical?.ContactWorks ?? [])
                    contactWorks.Add(ContactWorkFor(identities[owner.Id].Works[work.Id], identities.Body(owner.Id, work.Owner),
                        work.Store is { } store ? identities[owner.Id].EnergyStores[store] : null,
                        ResolveTarget(work.Target, construction.Puzzle, construction.Instances),
                        work, owner.Parameters));
        }

        /// <summary>Each instance's touch rows (Sensors §3): its owner body, the owner form's one collider set, the bodies its selector
        /// admits and its tolerance.</summary>
        private void CompileContactTouches()
        {
            foreach (var owner in construction.Instances.OfType<WorkshopGenericInstance>())
                foreach (var touch in DeclaredPhysics.Of(owner.PartId).Mechanical?.ContactTouches ?? [])
                    contactTouches.Add(new(identities[owner.Id].ContactTouches[touch.Id], identities.Body(owner.Id, touch.Body),
                        ContactRowColliderSet(owner.Id, touch.Body, touch.Form, touch.Colliders),
                        ResolveTarget(touch.Target, construction.Puzzle, construction.Instances), touch.Tolerance));
        }

        private void CompileContactLoads()
        {
            foreach (var owner in construction.Instances.OfType<WorkshopGenericInstance>())
                foreach (var threshold in DeclaredPhysics.Of(owner.PartId).Signal?.Nodes.OfType<SignalThresholdDescriptor>() ?? [])
                    if (threshold.Observation is ContactLoadObservation load)
                        contactLoads.Add(ContactLoadSensorFor(bundle, owner, threshold, load, identities));
        }

        private (List<TensileSpanDeclaration> Tensile, List<RopeGuideDeclaration> Guides, List<MechanicalTransmissionDeclaration> Transmissions) CompileConnections()
        {
            var routes = RopeTopology.Compile(construction.Connections, endpoint =>
                DeclaredPorts.Current.Attachment(construction.Instances.Single(p => p.Id == endpoint.Body).PartId, endpoint.Socket));
            var tensile = new List<TensileSpanDeclaration>();
            for (var routeIndex = 0; routeIndex < routes.Length; routeIndex++)
            {
                var route = routes[routeIndex];
                var lengths = RopeSections.StartLengths(core.Geometry, construction, route);
                for (var order = 0; order < route.Spans.Length; order++)
                {
                    var a = route.Attachments[order]; var b = route.Attachments[order + 1];
                    var instanceA = (WorkshopGenericInstance)construction.Instances.Single(p => p.Id == a.Body);
                    var instanceB = (WorkshopGenericInstance)construction.Instances.Single(p => p.Id == b.Body);
                    var portA = DeclaredPorts.Current.Of(instanceA.PartId).ToArray().Single(p => p.Id == a.Socket);
                    var portB = DeclaredPorts.Current.Of(instanceB.PartId).ToArray().Single(p => p.Id == b.Socket);
                    var bodyA = ResolvePortBody(instanceA.Id, portA.Body);
                    var bodyB = ResolvePortBody(instanceB.Id, portB.Body);
                    var isGuide = order < route.Spans.Length - 1 && portB.AttachmentRole == RopeAttachmentRole.Guide;
                    var guideRadius = isGuide ? portB.GuideRadius : 0f;
                    var guideOffset = isGuide ? portB.GuideOffset : Vector3.Zero;
                    var guideGroove = isGuide ? portB.GuideGroove : default;
                    tensile.Add(new(new((ulong)tensile.Count + 1), new((ulong)routeIndex + 1), (uint)order,
                        bodyA, DeclaredPorts.Current.LocalPosition(instanceA, a.Socket),
                        bodyB, DeclaredPorts.Current.LocalPosition(instanceB, b.Socket),
                        lengths[order], route.Complete,
                        StrandHold.FrictionArm(portA.AttachmentRole, portA.GuideRadius), StrandHold.FrictionArm(portB.AttachmentRole, portB.GuideRadius),
                        guideRadius, guideOffset, isGuide ? identities[instanceB.Id].Guides[portB.Id] : default, guideGroove));
                }
            }
            var ropeGuides = new List<RopeGuideDeclaration>();
            foreach (var instance in construction.Instances.OfType<WorkshopGenericInstance>().OrderBy(i => i.Id.Value))
            {
                var ports = DeclaredPorts.Current.Of(instance.PartId);
                foreach (var port in ports.ToArray().OrderBy(port => port.Id))
                {
                    if (port.AttachmentRole == RopeAttachmentRole.Guide)
                    {
                        var guideId = identities[instance.Id].Guides[port.Id];
                        var guideBody = ResolvePortBody(instance.Id, port.Body);
                        ropeGuides.Add(new(guideId, guideBody, port.GuideRadius, port.GuideOffset, port.GuideGroove));
                    }
                }
            }
            var transmissions = new List<MechanicalTransmissionDeclaration>(internalTransmissions);
            var reservedIds = new HashSet<ulong>(internalTransmissions.Select(t => t.Id.Value));
            var nextExternalId = 1UL;
            foreach (var link in construction.Connections.Where(link => link.Domain == WorkshopConnectionDomain.Mechanical))
            {
                var sourceInstance = (WorkshopGenericInstance)construction.Instances.Single(p => p.Id == link.Source);
                var targetInstance = (WorkshopGenericInstance)construction.Instances.Single(p => p.Id == link.Target);
                var sourcePort = DeclaredPorts.Current.Of(sourceInstance.PartId).ToArray().Single(p => p.Id == link.Output);
                var targetPort = DeclaredPorts.Current.Of(targetInstance.PartId).ToArray().Single(p => p.Id == link.Input);

                // Admission has refused a turning socket without a hinge of its part (ConnectionSocketRule.DriveUsable).
                var drivingJoint = identities[sourceInstance.Id].Hinges[sourcePort.Coordinate!.Value.Index].Joint;
                var drivenJoint = identities[targetInstance.Id].Hinges[targetPort.Coordinate!.Value.Index].Joint;
                var ratio = sourcePort.CoordinatePerRadian / targetPort.CoordinatePerRadian;

                while (reservedIds.Contains(nextExternalId)) nextExternalId++;
                var transmissionId = new MechanicalTransmissionId(nextExternalId++);
                transmissions.Add(new(transmissionId, new(drivingJoint), new(drivenJoint), ratio, TransmissionConstraintKind.Bilateral));
            }
            return (tensile, ropeGuides, transmissions);
        }

    }

    /// <summary>The source a declared Source compiles for one owner, from its own payment parameters as f32 (D4). A store-paid source
    /// has its store's capacity and an initial energy of capacity × initial charge; an unlimited source has neither; a shaft-paid
    /// source has neither and its shaft: the owner's compiled hinge its coordinate names (<paramref name="hinges"/>) and its torque,
    /// cut-in and efficiency (S1). The enable state is the Choice index, 0 Disabled and 1 Enabled.</summary>
    internal static ElectricalSourceDeclaration ElectricalSourceFor(ElectricalSourceId identity, GpuBodyId owner, SupplySourcePayment payment,
        InstanceParameterCollection parameters, ImmutableArray<CompiledHingeIdentities> hinges)
    {
        var enabled = parameters[payment.Enable] switch
        {
            0f => ElectricalEnable.Disabled,
            1f => ElectricalEnable.Enabled,
            _ => throw new ArgumentException("Undefined declared electrical enable state.")
        };
        return payment switch
        {
            SupplySourceStoreDescriptor store => new(identity, owner, new(parameters[store.Capacity]), new(parameters[store.PowerLimit]),
                parameters[store.InitialCharge], enabled, ElectricalSourcePayment.Store),
            SupplySourceUnlimitedDescriptor => new(identity, owner, new(0f), new(parameters[payment.PowerLimit]), 0f, enabled,
                ElectricalSourcePayment.Unlimited),
            SupplySourceShaftDescriptor shaft when shaft.Coordinate.Kind == CoordinateKind.Revolute &&
                shaft.Coordinate.Index >= 0 && shaft.Coordinate.Index < hinges.Length =>
                new(identity, owner, new(0f), new(parameters[payment.PowerLimit]), 0f, enabled, ElectricalSourcePayment.Shaft)
                {
                    Shaft = new(hinges[shaft.Coordinate.Index].Joint, parameters[shaft.MaxTorque], parameters[shaft.CutInSpeed],
                        parameters[shaft.Efficiency])
                },
            _ => throw new ArgumentException("Undefined declared source payment.")
        };
    }

    /// <summary>Resolve contact discharge data against its exact independently compiled store, absent for a store-less work.</summary>
    internal static ContactWorkDeclaration ContactWorkFor(GpuContactWorkId identity, GpuBodyId owner, EnergyStoreId? store, BodyTargetSet targets,
        ContactWorkDescriptor work, InstanceParameterCollection parameters)
    {
        var speed = work.TargetSpeed.Evaluate(parameters.ToBundleValues());
        return new(identity, owner, targets, new(speed), store,
            new(work.Threshold), work.CooldownPhysicalSteps);
    }

    /// <summary>The contact-load row a declared observation compiles to on its owner's frame: the face is the owner's baked collider
    /// <c>RegionCollider</c> (resolved through the owner's compiled collider identities); the x–z footprint is that box's
    /// f32 half-extents about its offset, widened by the contact distance in x and the depth margin in z; the minimum is the on level of
    /// the threshold that observes it.</summary>
    public static ContactLoadSensorDeclaration ContactLoadSensorFor(IBundleServices bundle, WorkshopGenericInstance owner,
        CuriousContraptions.Abstractions.Signal.SignalThresholdDescriptor threshold,
        CuriousContraptions.Abstractions.Signal.ContactLoadObservation load, CompiledIdentityMap identities)
    {
        var parameters = owner.Parameters.ToBundleValues();
        var face = bundle.Colliders(DeclaredPhysics.Of(owner.PartId), parameters)[load.RegionCollider];
        var (centre, half) = (face.Offset, face.HalfExtents);
        return new(identities[owner.Id].Signals[threshold.Id].ContactLoad, identities.Body(owner.Id, load.Frame), identities[owner.Id].Colliders[load.RegionCollider],
            centre.X - half.X - load.ContactDistance, centre.X + half.X + load.ContactDistance,
            centre.Z - half.Z - load.DepthMargin, centre.Z + half.Z + load.DepthMargin,
            load.LocalNormal, load.MinimumAlignment, load.ContactDistance, threshold.On.Evaluate(parameters),
            [.. load.SupportingColliders.Select(index => identities[owner.Id].Colliders[index])]);
    }

    /// <summary>One residence sensor on its frame body, at <paramref name="pose"/> in that body's coordinates, with its values
    /// evaluated from the owner's parameters.</summary>
    internal static ResidenceSensorDeclaration CompileResidenceSensor(ResidenceSensorDescriptor residence, GpuBodyId frame,
        RigidLocalPose pose, GpuSensorId sensor, IReadOnlyDictionary<string, float> parameters, WorkshopPuzzle puzzle, WorkshopInstances instances)
    {
        var margin = residence.UpperMargin.Evaluate(parameters);
        var speed = new LinearSpeed(residence.SpeedLimit.Evaluate(parameters));
        var dwell = new DurationSeconds(residence.Dwell.Evaluate(parameters));
        var participation = parameters[residence.ParticipationParameter] switch
        {
            0f => SensorParticipation.Disabled,
            1f => SensorParticipation.Enabled,
            _ => throw new ArgumentException("Undefined declared capture participation.")
        };
        var targets = ResolveTarget(residence.Target, puzzle, instances);
        return new(sensor, frame, targets, pose,
            new(residence.Minimum.X, residence.Minimum.Y, residence.Minimum.Z),
            new(residence.Maximum.X, residence.Maximum.Y + margin, residence.Maximum.Z), speed, dwell, participation, residence.Occupancy);
    }

    internal static BodyTargetSet ResolveTarget(TargetSelector selector, WorkshopPuzzle puzzle, WorkshopInstances instances)
    {
        if (TargetSelectors.NamesTarget(selector.Kind)) return ResolveNamedTarget(selector.NamedTarget, puzzle, instances);
        if (TryResolveTarget(selector, puzzle.InteractionTarget, instances.Identities.TargetClasses, out var resolved)) return resolved;
        throw new ArgumentException("Undefined target selector kind.");
    }

    internal static BodyTargetSet ResolveNamedTarget(string? namedTarget, WorkshopPuzzle puzzle, WorkshopInstances instances)
    {
        if (string.IsNullOrWhiteSpace(namedTarget))
            throw new ArgumentException("Named target selector requires a non-empty name.");

        var target = SelectTarget(TargetSelector.Named(namedTarget), puzzle.InteractionTarget, instances.Identities.TargetClasses, out var explicitIdentity);
        var body = target.Body;
        if (body != default && instances.Any(i => i.Id == body)) return target;
        var reason = explicitIdentity ? $"Unknown named target body '{body.Value}'." : $"Unknown named target '{namedTarget}'.";
        throw new WorkshopEditRejectedException(WorkshopEditRejection.PuzzleSettings, reason);
    }

    internal static bool TryResolveTarget(TargetSelector selector, GpuBodyId interactionTarget, TargetClassTable classes,
        out BodyTargetSet target)
    {
        target = SelectTarget(selector, interactionTarget, classes, out _);
        return target != default && (!BodyTargets.Named(target.Kind) || target.Body != default);
    }

    /// <summary>The selector's body target set: its selected kind, with the resolved body when that kind names one and the scene's
    /// mask of its classes when it selects by class; an undefined selector kind selects nothing (default), which its callers
    /// refuse.</summary>
    private static BodyTargetSet SelectTarget(TargetSelector selector, GpuBodyId interactionTarget, TargetClassTable classes,
        out bool explicitIdentity)
    {
        explicitIdentity = false;
        if (!TargetSelectors.TryGet(selector.Kind, out var route) || !BodyTargets.TryGet(route.Selects, out var target)) return default;
        return new(route.Selects, target.Named ? ResolveNamedBody(selector.NamedTarget, interactionTarget, out explicitIdentity) : default,
            target.Classes ? classes.Mask(selector.Classes) : default);
    }

    private static GpuBodyId ResolveNamedBody(string? name, GpuBodyId interactionTarget, out bool explicitIdentity)
    {
        explicitIdentity = ulong.TryParse(name, out var id) && id > 0;
        if (explicitIdentity) return new(id);
        return name == "interaction_target" ? interactionTarget : default;
    }

}
