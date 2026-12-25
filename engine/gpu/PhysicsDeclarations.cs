using System.Numerics;
using System;
using CuriousContraptions.Abstractions;
using System.Collections.Generic;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Gpu;

// Orientation reads the first owned ABI slot. Passage uses the smallest
// participating collider while deriving clearance from all participating geometry.
internal struct SensorColliderSelection
{
    private readonly ActivationSensor _sensor;
    private int _orientationSlot;
    public GpuColliderId Collider { get; private set; }
    public bool Found { get; private set; }
    public bool SettledInSlotOrder => _sensor == ActivationSensor.Orientation && Found;

    public SensorColliderSelection(ActivationSensor sensor)
    {
        if (sensor is not (ActivationSensor.Orientation or ActivationSensor.Passage))
            throw new ArgumentOutOfRangeException(nameof(sensor));
        _sensor = sensor;
    }

    public void Visit(GpuColliderId id, CollisionParticipation participation, int orientationSlot = 0)
    {
        var preferred = _sensor switch
        {
            ActivationSensor.Orientation => !Found || orientationSlot < _orientationSlot,
            ActivationSensor.Passage => participation != CollisionParticipation.Disabled && (!Found || id.Value < Collider.Value),
            _ => throw new InvalidOperationException("Unsupported sensor collider selection.")
        };
        if (!preferred) return;
        Collider = id;
        Found = true;
        _orientationSlot = orientationSlot;
    }

    public static GpuColliderId ForBody(IPhysicsSceneDeclaration scene, GpuBodyId body, ActivationSensor sensor)
    {
        var selection = new SensorColliderSelection(sensor);
        foreach (var collider in scene.Colliders)
        {
            if (collider.Body != body) continue;
            var slot = sensor == ActivationSensor.Orientation ? scene.Layout.GetColliderSlot(collider.Id) : 0;
            selection.Visit(collider.Id, collider.Participation, slot);
        }
        return selection.Collider;
    }
}

public sealed class PhysicsSceneDeclaration : IPhysicsSceneDeclaration
{
    private readonly AirflowSourceDeclaration[] _airflowSources;
    public ReadOnlySpan<AirflowSourceDeclaration> AirflowSources => _airflowSources;
    private readonly AirflowReceiverDeclaration[] _airflowReceivers;
    public ReadOnlySpan<AirflowReceiverDeclaration> AirflowReceivers => _airflowReceivers;
    private readonly RotaryAirflowCaptureDeclaration[] _rotaryAirflowCaptures;
    public ReadOnlySpan<RotaryAirflowCaptureDeclaration> RotaryAirflowCaptures => _rotaryAirflowCaptures;
    private readonly CoordinateTravelDeclaration[] _coordinateTravelObservers;
    public ReadOnlySpan<CoordinateTravelDeclaration> CoordinateTravelObservers => _coordinateTravelObservers;
    private readonly GasStoreDeclaration[] _gasStores;
    public ReadOnlySpan<GasStoreDeclaration> GasStores => _gasStores;
    private readonly GasShapeDeclaration[] _gasShapes;
    public ReadOnlySpan<GasShapeDeclaration> GasShapes => _gasShapes;
    private readonly InventoryMassDeclaration[] _inventoryMasses;
    public ReadOnlySpan<InventoryMassDeclaration> InventoryMasses => _inventoryMasses;
    private readonly AmbientLoadDeclaration[] _ambientLoads;
    public ReadOnlySpan<AmbientLoadDeclaration> AmbientLoads => _ambientLoads;
    private readonly ContactIntegrityDeclaration[] _integrityObservers;
    public ReadOnlySpan<ContactIntegrityDeclaration> IntegrityObservers => _integrityObservers;
    private readonly ContactTouchDeclaration[] _contactTouches;
    /// <summary>The compiled touch rows (Sensors §3, begin and end touch), sorted by identity.</summary>
    public ReadOnlySpan<ContactTouchDeclaration> ContactTouches => _contactTouches;
    private readonly TensileSpanDeclaration[] _tensileSpans;
    public ReadOnlySpan<TensileSpanDeclaration> TensileSpans => _tensileSpans;
    private readonly ContactLoadSensorDeclaration[] _contactLoadSensors;
    /// <summary>The compiled per-plate contact-load rows (Story 9R.4), sorted by identity.</summary>
    public ReadOnlySpan<ContactLoadSensorDeclaration> ContactLoadSensors => _contactLoadSensors;
    private readonly PrismaticConstraintDeclaration[] _prismatics;
    public ReadOnlySpan<PrismaticConstraintDeclaration> Prismatics => _prismatics;
    private readonly RevoluteConstraintDeclaration[] _revolutes;
    public ReadOnlySpan<RevoluteConstraintDeclaration> Revolutes => _revolutes;
    private readonly CompliantSurfaceDeclaration[] _compliantSurfaces;
    public ReadOnlySpan<CompliantSurfaceDeclaration> CompliantSurfaces => _compliantSurfaces;
    private readonly PrismaticDriveDeclaration[] _prismaticDrives;
    /// <summary>The supplied drives, at most one per prismatic, sorted by joint identity (C-Gate).</summary>
    public ReadOnlySpan<PrismaticDriveDeclaration> PrismaticDrives => _prismaticDrives;
    private readonly RevoluteDriveDeclaration[] _revoluteDrives;
    /// <summary>The supplied velocity drives, at most one per revolute, sorted by joint identity.</summary>
    public ReadOnlySpan<RevoluteDriveDeclaration> RevoluteDrives => _revoluteDrives;
    private readonly RopeGuideDeclaration[] _ropeGuides;
    public ReadOnlySpan<RopeGuideDeclaration> RopeGuides => _ropeGuides;
    private readonly MechanicalTransmissionDeclaration[] _transmissions;
    public ReadOnlySpan<MechanicalTransmissionDeclaration> Transmissions => _transmissions;
    private readonly DrivenSurfaceDeclaration[] _drivenSurfaces;
    public ReadOnlySpan<DrivenSurfaceDeclaration> DrivenSurfaces => _drivenSurfaces;
    public CompiledSupplyGraph SupplyGraph { get; }
    private readonly RigidBodyDeclaration[] _bodies;
    private readonly ColliderDeclaration[] _colliders;
    private readonly ContactMaterialDeclaration[] _materials;
    private readonly ResidenceSensorDeclaration[] _sensors;
    private readonly PassageSensorDeclaration[] _passageSensors;
    private readonly PlanarGuideDeclaration[] _guides;
    private readonly ContactTriggerDeclaration[] _triggers;
    private readonly ContactWorkDeclaration[] _contactWorks;
    private readonly EnergyStoreDeclaration[] _energyStores;
    private readonly ChamberRegionDeclaration[] _chamberRegions;
    private readonly FiniteWorkActuatorDeclaration[] _finiteWorkActuators;
    private readonly OrientationSensorDeclaration[] _orientationSensors;
    public ElectricalSupplyPlan Electrical { get; }
    public CompiledMemoryLayout Layout { get; }
    /// <summary>The world this scene admits: every table exactly its compiled population.</summary>
    public PhysicsWorldLayout World { get; }
    public PhysicsDocumentId Document { get; }
    public ulong NextIdentity { get; }
    public ReadOnlySpan<RigidBodyDeclaration> Bodies => _bodies;
    public int TargetClassCount { get; }
    private readonly TargetMask[] _targetClassSets;
    public ReadOnlySpan<TargetMask> TargetClassSets => _targetClassSets;
    public ReadOnlySpan<ColliderDeclaration> Colliders => _colliders;
    public ReadOnlySpan<ContactMaterialDeclaration> Materials => _materials;
    public ReadOnlySpan<ResidenceSensorDeclaration> Sensors => _sensors;
    public ReadOnlySpan<PassageSensorDeclaration> PassageSensors => _passageSensors;
    public ReadOnlySpan<PlanarGuideDeclaration> Guides => _guides;
    public ReadOnlySpan<ContactTriggerDeclaration> Triggers => _triggers;
    public ReadOnlySpan<ContactWorkDeclaration> ContactWorks => _contactWorks;
    public ReadOnlySpan<EnergyStoreDeclaration> EnergyStores => _energyStores;
    public ReadOnlySpan<ChamberRegionDeclaration> ChamberRegions => _chamberRegions;
    public ReadOnlySpan<FiniteWorkActuatorDeclaration> FiniteWorkActuators => _finiteWorkActuators;
    public ReadOnlySpan<OrientationSensorDeclaration> OrientationSensors => _orientationSensors;


    ICompiledSupplyGraph IPhysicsSceneDeclaration.SupplyGraph => SupplyGraph;
    IElectricalSupplyPlan IPhysicsSceneDeclaration.Electrical => Electrical;
    ICompiledMemoryLayout IPhysicsSceneDeclaration.Layout => Layout;
    IPhysicsWorldLayout IPhysicsSceneDeclaration.World => _worldView;
    private readonly IPhysicsWorldLayout _worldView;

    private static void ValidateExtrusions(ReadOnlySpan<ColliderDeclaration> colliders, ReadOnlySpan<PrismaticConstraintDeclaration> prismatics)
    {
        foreach (var collider in colliders)
        {
            if (collider.Extrusion is not { } extrusion) continue;
            var found = false;
            foreach (var joint in prismatics)
                if (joint.Id == extrusion.Coordinate) { extrusion.ValidateCollider(collider, joint); found = true; break; }
            if (!found) throw new ArgumentException("Clipped extrusion coordinate is missing.");
        }
    }

    private static void ValidateRetentions(ReadOnlySpan<MechanicalTransmissionDeclaration> transmissions,
        PrismaticConstraintDeclaration[] prismatics, PrismaticDriveDeclaration[] prismaticDrives,
        ulong nextIdentity, HashSet<ulong> ids)
    {
        var retainedCoordinates = new HashSet<PrismaticConstraintId>();
        foreach (var transmission in transmissions)
        {
            if (transmission.Retention is not { } retention) continue;
            Identity(retention.Value, nextIdentity, ids);
            if (!retainedCoordinates.Add(transmission.Driven.Prismatic))
                throw new ArgumentException("Duplicate retained coordinate.");
            var slider = Array.Find(prismatics, joint => joint.Id == transmission.Driven.Prismatic);
            PrismaticDriveDeclaration? drive = null;
            foreach (var item in prismaticDrives) if (item.Joint == slider.Id) drive = item;
            PhysicsGpuAbi.ValidateRetainedSlider(transmission, slider, drive);
        }
    }

    public PhysicsSceneDeclaration(PhysicsDocumentId document, ulong nextIdentity,
        ReadOnlySpan<RigidBodyDeclaration> bodies, ReadOnlySpan<ColliderDeclaration> colliders,
        ReadOnlySpan<ContactMaterialDeclaration> materials, ReadOnlySpan<ResidenceSensorDeclaration> sensors,
        ReadOnlySpan<PlanarGuideDeclaration> guides, ReadOnlySpan<ContactTriggerDeclaration> triggers = default,
        ReadOnlySpan<ContactWorkDeclaration> contactWorks = default, ReadOnlySpan<OrientationSensorDeclaration> orientationSensors = default,
        ReadOnlySpan<ElectricalSourceDeclaration> electricalSources = default, ReadOnlySpan<ElectricalStorageBinding> electricalBindings = default,
        ReadOnlySpan<PrismaticConstraintDeclaration> prismatics = default,
        ReadOnlySpan<SupplyNodeDeclaration> supplyNodes = default,
        ReadOnlySpan<SupplyEdge> supplyEdges = default,
        ReadOnlySpan<ContactLoadSensorDeclaration> contactLoadSensors = default,
        ReadOnlySpan<PrismaticDriveDeclaration> prismaticDrives = default,
        ReadOnlySpan<TensileSpanDeclaration> tensileSpans = default,
        ReadOnlySpan<RevoluteConstraintDeclaration> revolutes = default,
        ReadOnlySpan<CompliantSurfaceDeclaration> compliantSurfaces = default,
        ReadOnlySpan<RevoluteDriveDeclaration> revoluteDrives = default,
        ReadOnlySpan<RopeGuideDeclaration> ropeGuides = default,
        ReadOnlySpan<MechanicalTransmissionDeclaration> transmissions = default,
        ReadOnlySpan<DrivenSurfaceDeclaration> drivenSurfaces = default,
        ReadOnlySpan<EnergyStoreDeclaration> energyStores = default,
        ReadOnlySpan<ChamberRegionDeclaration> chamberRegions = default,
        ReadOnlySpan<FiniteWorkActuatorDeclaration> finiteWorkActuators = default,
        ReadOnlySpan<GasStoreDeclaration> gasStores = default,
        ReadOnlySpan<GasShapeDeclaration> gasShapes = default,
        ReadOnlySpan<InventoryMassDeclaration> inventoryMasses = default,
        ReadOnlySpan<AmbientLoadDeclaration> ambientLoads = default,
        ReadOnlySpan<ContactIntegrityDeclaration> integrityObservers = default,
        ReadOnlySpan<AirflowSourceDeclaration> airflowSources = default,
        ReadOnlySpan<AirflowReceiverDeclaration> airflowReceivers = default,
        ReadOnlySpan<RotaryAirflowCaptureDeclaration> rotaryAirflowCaptures = default,
        ReadOnlySpan<CoordinateTravelDeclaration> coordinateTravelObservers = default,
        ReadOnlySpan<ContactTouchDeclaration> contactTouches = default,
        ReadOnlySpan<PassageSensorDeclaration> passageSensors = default, ReadOnlySpan<StandingDrawBinding> standingDraws = default,
        int targetClassCount = 0)
    {
        if ((document.Low == 0 && document.High == 0) || nextIdentity == 0)
            throw new ArgumentException("Invalid physics document.");
        TargetClassCount = ValidateBodyClasses(targetClassCount, bodies);
        var ids = new HashSet<ulong>(64);
        var (bodyMap, dynamicCount, dynamicColliders) = ValidateGeometry(bodies, colliders, materials, nextIdentity, ids);
        GasSceneValidation.Validate(bodies, colliders, gasStores, gasShapes, inventoryMasses, ambientLoads, integrityObservers, nextIdentity, ids);
        _coordinateTravelObservers = coordinateTravelObservers.ToArray();
        Array.Sort(_coordinateTravelObservers, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        foreach (var capture in rotaryAirflowCaptures)
        {
            if (capture is null) throw new ArgumentException("A rotary capture declaration is required.");
            capture.Validate();
        }
        _rotaryAirflowCaptures = rotaryAirflowCaptures.ToArray();
        Array.Sort(_rotaryAirflowCaptures, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        _airflowSources = airflowSources.ToArray();
        Array.Sort(_airflowSources, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        _airflowReceivers = airflowReceivers.ToArray();
        Array.Sort(_airflowReceivers, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        _gasStores = gasStores.ToArray();
        Array.Sort(_gasStores, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        _gasShapes = gasShapes.ToArray();
        Array.Sort(_gasShapes, (a, b) => a.Collider.Value.CompareTo(b.Collider.Value));
        _inventoryMasses = inventoryMasses.ToArray();
        Array.Sort(_inventoryMasses, (a, b) => a.Body.Value.CompareTo(b.Body.Value));
        _ambientLoads = ambientLoads.ToArray();
        Array.Sort(_ambientLoads, (a, b) => a.Body.Value.CompareTo(b.Body.Value));
        _integrityObservers = integrityObservers.ToArray();
        Array.Sort(_integrityObservers, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        _contactTouches = ValidateContactTouches(contactTouches, bodyMap, colliders, nextIdentity, ids);
        _energyStores =ValidateEnergyStores(energyStores, bodyMap, nextIdentity, ids);
        (_chamberRegions, _finiteWorkActuators) = ChamberSceneValidation.Validate(chamberRegions, finiteWorkActuators,
            bodies, colliders, _energyStores, nextIdentity, ids);
        ValidateSpatialPolicies(sensors, guides, colliders, bodyMap, nextIdentity, ids);
        _passageSensors = ValidatePassageSensors(passageSensors, bodyMap, nextIdentity, ids);
        ValidateContactPolicies(triggers, contactWorks, energyStores, colliders, bodyMap, nextIdentity, ids);
        ValidateObservations(orientationSensors, contactLoadSensors, colliders, dynamicColliders, bodyMap, nextIdentity, ids);
        ValidateJoints(prismatics, revolutes, bodyMap, nextIdentity, ids);
        ValidateExtrusions(colliders, prismatics);
        _tensileSpans = ValidateTensile(tensileSpans, bodyMap, ropeGuides);
        _ropeGuides = ValidateRopeGuides(ropeGuides, bodyMap);
        _prismatics = prismatics.ToArray();
        Array.Sort(_prismatics, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        _revolutes = revolutes.ToArray();
        Array.Sort(_revolutes, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        _compliantSurfaces = ValidateCompliantSurfaces(compliantSurfaces, bodyMap, nextIdentity, ids);
        var driven = new HashSet<PrismaticConstraintId>(4);
        foreach (var drive in prismaticDrives)
        {
            var joint = Array.Find(_prismatics, candidate => candidate.Id == drive.Joint);
            if (drive.Joint.Value == 0 || joint.Id != drive.Joint || !driven.Add(drive.Joint) || bodyMap[joint.BodyB].Motion != RigidMotionKind.Dynamic)
                throw new ArgumentException("A prismatic drive requires one admitted joint whose moving body is dynamic.");
            drive.Validate(joint);
        }
        _prismaticDrives = prismaticDrives.ToArray();
        Array.Sort(_prismaticDrives, (a, b) => a.Joint.Value.CompareTo(b.Joint.Value));
        var rotated = new HashSet<RevoluteConstraintId>(4);
        foreach (var drive in revoluteDrives)
        {
            var joint = Array.Find(_revolutes, candidate => candidate.Id == drive.Joint);
            if (drive.Joint.Value == 0 || joint.Id != drive.Joint || !rotated.Add(drive.Joint) || bodyMap[joint.BodyB].Motion != RigidMotionKind.Dynamic)
                throw new ArgumentException("A revolute drive requires one admitted joint whose moving body is dynamic.");
            drive.Validate(joint);
        }
        _revoluteDrives = revoluteDrives.ToArray();
        Array.Sort(_revoluteDrives, (a, b) => a.Joint.Value.CompareTo(b.Joint.Value));
        PhysicsDeclarationValidation.ValidateAll(drivenSurfaces, colliders, _revolutes);
        foreach (var surface in drivenSurfaces) Identity(surface.Id.Value, nextIdentity, ids);
        _drivenSurfaces = drivenSurfaces.ToArray();
        Array.Sort(_drivenSurfaces, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        PhysicsDeclarationValidation.ValidateAll(transmissions, bodyMap, _revolutes, _prismatics);
        ValidateRetentions(transmissions, _prismatics, _prismaticDrives, nextIdentity, ids);
        _transmissions = transmissions.ToArray();
        Array.Sort(_transmissions, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        foreach (var source in electricalSources) Identity(source.Id.Value, nextIdentity, ids);
        foreach (var node in supplyNodes) Identity(node.Id.Value, nextIdentity, ids);
        Electrical = new(electricalSources, electricalBindings, standingDraws, bodies, _energyStores);
        SupplyGraph = new(supplyNodes, supplyEdges, Electrical.Sources, _prismatics, _prismaticDrives, _revolutes, _revoluteDrives, Electrical.Bindings, _energyStores, _transmissions,
            Electrical.StandingDraws);
        Document = document; NextIdentity = nextIdentity;
        _bodies = bodies.ToArray(); _colliders = colliders.ToArray();
        _materials = materials.ToArray(); _sensors = sensors.ToArray(); _guides = guides.ToArray(); _triggers = triggers.ToArray();
        _contactWorks = contactWorks.ToArray(); _orientationSensors = orientationSensors.ToArray();
        Array.Sort(_orientationSensors, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        _contactLoadSensors = contactLoadSensors.ToArray();
        Array.Sort(_contactLoadSensors, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        Array.Sort(_bodies, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        Array.Sort(_colliders, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        Array.Sort(_materials, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        Array.Sort(_sensors, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        Array.Sort(_guides, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        Array.Sort(_triggers, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        Array.Sort(_contactWorks, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        _targetClassSets = CollectTargetClassSets(targetClassCount);
        World = new(_bodies.Length, _colliders.Length, _materials.Length, _sensors.Length, dynamicCount, _guides.Length,
            _triggers.Length, _contactWorks.Length, _orientationSensors.Length, Electrical.Sources.Length,
            Electrical.Bindings.Length, _prismatics.Length, _contactLoadSensors.Length, _tensileSpans.Length, _revolutes.Length,
            _compliantSurfaces.Length, _transmissions.Length, _energyStores.Length, _chamberRegions.Length, _finiteWorkActuators.Length, _gasStores.Length, _gasShapes.Length, _inventoryMasses.Length, _ambientLoads.Length, _integrityObservers.Length,
            _airflowSources.Length, _airflowReceivers.Length,
            checked(_airflowReceivers.Sum(receiver => receiver.Samples.Length) + _rotaryAirflowCaptures.Sum(c => c.Samples.Length)),
            checked(_airflowSources.Sum(source => source.InternalOccluders.Length) + _rotaryAirflowCaptures.Sum(c => c.InternalOccluders.Length)),
            _rotaryAirflowCaptures.Length, _coordinateTravelObservers.Length,
            checked(_integrityObservers.Sum(observer => observer.Colliders.Length) + _contactTouches.Sum(touch => touch.Colliders.Length)),
            _contactTouches.Length, _passageSensors.Length, Electrical.StandingDraws.Length, targetClassCount, _targetClassSets.Length);
        ValidateShaftSources(Electrical.Sources, _revolutes, new PackageBodyMembership(this));
        InitialOverlapAdmission.Validate(bodies, colliders, revolutes, prismatics);
        AirflowSceneValidation.Validate(this, nextIdentity, ids);
        CoordinateTravelSceneValidation.Validate(this, nextIdentity, ids);
        _worldView = World;
        _ = World.ByteLength;
        Layout = CompiledMemoryLayout.Build(World, _bodies, _colliders, _materials, _sensors, _guides, _triggers, _contactWorks, _orientationSensors, Electrical.Sources, _prismatics, _revolutes, _compliantSurfaces, _transmissions, _energyStores, _chamberRegions, _finiteWorkActuators, _gasStores, _integrityObservers);
    }

    /// <summary>Each shaft-paid source's coordinate is an admitted revolute whose moving body its owner owns (ENGINE-SUPPLY-SHAFT-SOURCE
    /// S5): a source never brakes a shaft another part owns.</summary>
    private static void ValidateShaftSources(ReadOnlySpan<ElectricalSourceDeclaration> sources,
        ReadOnlySpan<RevoluteConstraintDeclaration> revolutes, PackageBodyMembership membership)
    {
        foreach (var source in sources)
        {
            if (source.Shaft is not { } shaft) continue;
            var owned = false;
            foreach (var hinge in revolutes)
                if (hinge.Id == shaft.Coordinate) owned = membership.Owns(source.Owner, hinge.BodyB);
            if (!owned) throw new ArgumentException("Unresolved owned shaft-source coordinate.");
        }
    }

    /// <summary>The scene's class count (D13), checked non-negative, with every body's class mask fitted to it.</summary>
    private static int ValidateBodyClasses(int classes, ReadOnlySpan<RigidBodyDeclaration> bodies)
    {
        if (classes < 0) throw new ArgumentException("A scene's target class count cannot be negative.");
        foreach (var body in bodies) body.Classes.Validate(classes);
        return classes;
    }

    /// <summary>The distinct class masks of every class-selecting row, each fitted to the scene's class count, in ascending word order
    /// (D13): the world stores each once and a row names it by slot.</summary>
    private TargetMask[] CollectTargetClassSets(int classes)
    {
        var sets = new List<TargetMask>();
        void Add(BodyTargetSet targets)
        {
            if (!BodyTargets.TryGet(targets.Kind, out var route) || !route.Classes) return;
            targets.Classes.Validate(classes);
            if (!sets.Contains(targets.Classes)) sets.Add(targets.Classes);
        }
        foreach (var row in _sensors) Add(row.Targets);
        foreach (var row in _guides) Add(row.Targets);
        foreach (var row in _triggers) Add(row.Targets);
        foreach (var row in _contactWorks) Add(row.Targets);
        foreach (var row in _chamberRegions) Add(row.Targets);
        foreach (var row in _contactTouches) Add(row.Targets);
        var ordered = sets.ToArray();
        Array.Sort(ordered, (a, b) => a.Words.SequenceCompareTo(b.Words));
        return ordered;
    }

    private static RopeGuideDeclaration[] ValidateRopeGuides(ReadOnlySpan<RopeGuideDeclaration> guides,
        Dictionary<GpuBodyId, RigidBodyDeclaration> bodies)
    {
        var ids = new HashSet<RopeGuideId>();
        foreach (var guide in guides)
        {
            guide.Validate();
            if (!ids.Add(guide.Id)) throw new ArgumentException("Rope guides require unique identities.");
            if (!bodies.ContainsKey(guide.Body)) throw new ArgumentException("Rope guide requires an admitted body.");
        }
        var result = guides.ToArray();
        Array.Sort(result, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        return result;
    }

    /// <summary>A passage aperture's frame is any declared body, static or dynamic (ENGINE-SENSOR-VOLUMES D11); its identity is a
    /// document identity allocated once. Sorted by identity.</summary>
    private static PassageSensorDeclaration[] ValidatePassageSensors(ReadOnlySpan<PassageSensorDeclaration> passages,
        Dictionary<GpuBodyId, RigidBodyDeclaration> bodies, ulong nextIdentity, HashSet<ulong> ids)
    {
        foreach (var passage in passages)
        {
            passage.Validate();
            Identity(passage.Id.Value, nextIdentity, ids);
            if (!bodies.ContainsKey(passage.Frame)) throw new ArgumentException("Passage requires an admitted frame body.");
        }
        var result = passages.ToArray();
        Array.Sort(result, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        return result;
    }

    private static CompliantSurfaceDeclaration[] ValidateCompliantSurfaces(ReadOnlySpan<CompliantSurfaceDeclaration> surfaces,
        Dictionary<GpuBodyId, RigidBodyDeclaration> bodies, ulong nextIdentity, HashSet<ulong> ids)
    {
        var owners = new HashSet<GpuBodyId>();
        foreach (var surface in surfaces)
        {
            surface.Validate(); Identity(surface.Id.Value, nextIdentity, ids);
            if (!bodies.TryGetValue(surface.Body, out var body) || body.Motion != RigidMotionKind.Static || !owners.Add(surface.Body))
                throw new ArgumentException("Compliant surface requires a unique static owner body.");
        }
        var result = surfaces.ToArray();
        Array.Sort(result, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        return result;
    }

    private static EnergyStoreDeclaration[] ValidateEnergyStores(ReadOnlySpan<EnergyStoreDeclaration> stores,
        Dictionary<GpuBodyId, RigidBodyDeclaration> bodies, ulong nextIdentity, HashSet<ulong> ids)
    {
        foreach (var store in stores)
        {
            store.Validate();
            Identity(store.Id.Value, nextIdentity, ids);
            if (!bodies.ContainsKey(store.Owner)) throw new ArgumentException("Energy store owner is absent.");
        }
        var result = stores.ToArray();
        Array.Sort(result, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        return result;
    }

    private static (Dictionary<GpuBodyId, RigidBodyDeclaration> Bodies, int DynamicCount, HashSet<GpuBodyId> DynamicColliders) ValidateGeometry(ReadOnlySpan<RigidBodyDeclaration> bodies, ReadOnlySpan<ColliderDeclaration> colliders, ReadOnlySpan<ContactMaterialDeclaration> materials, ulong nextIdentity, HashSet<ulong> ids)
    {
        var bodyMap = new Dictionary<GpuBodyId, RigidBodyDeclaration>(16);
        var materialIds = new HashSet<GpuMaterialId>(32);
        var dynamicCount = 0;
        foreach (var body in bodies)
        {
            body.Validate(); Identity(body.Id.Value, nextIdentity, ids);
            bodyMap.Add(body.Id, body);
            if (body.Motion == RigidMotionKind.Dynamic) dynamicCount++;
        }
        foreach (var material in materials)
        {
            material.Validate(); Identity(material.Id.Value, nextIdentity, ids);
            materialIds.Add(material.Id);
        }
        var dynamicColliders = new HashSet<GpuBodyId>(16);
        foreach (var collider in colliders)
        {
            collider.Validate(); Identity(collider.Id.Value, nextIdentity, ids);
            if (!bodyMap.TryGetValue(collider.Body, out var body) || !materialIds.Contains(collider.Material))
                throw new ArgumentException("Collider refers to an absent body or material.");
            if (body.Motion == RigidMotionKind.Dynamic)
            {
                if (collider.Shape == ColliderShapeKind.Plane)
                    throw new ArgumentException("A dynamic body cannot own an infinite plane.");
                dynamicColliders.Add(body.Id);
            }
        }
        if (dynamicColliders.Count != dynamicCount)
            throw new ArgumentException("Every dynamic body requires collision geometry.");
        return (bodyMap, dynamicCount, dynamicColliders);
    }

    private static void ValidateSpatialPolicies(ReadOnlySpan<ResidenceSensorDeclaration> sensors, ReadOnlySpan<PlanarGuideDeclaration> guides, ReadOnlySpan<ColliderDeclaration> colliders, Dictionary<GpuBodyId, RigidBodyDeclaration> bodyMap, ulong nextIdentity, HashSet<ulong> ids)
    {
        var registration = new SpatialPolicyRegistration(nextIdentity, ids);
        foreach (var sensor in sensors)
        {
            sensor.Validate();
            registration.Register(sensor);
            if (!HasSpatialBodies(bodyMap, sensor.Frame, sensor.Targets))
                throw new ArgumentException(SpatialPolicyRegistration.InvalidResidence);
            if (sensor.Occupancy == ResidenceOccupancy.ShapeOverlap && !AnswersEveryTarget(sensor, colliders, bodyMap))
                throw new AdmissionRefusedException(AdmissionRefusal.ResidenceRegionTooLarge);
        }
        foreach (var guide in guides)
        {
            guide.Validate();
            registration.Register(guide);
            if (!HasSpatialBodies(bodyMap, guide.Frame, guide.Targets))
                throw new ArgumentException(SpatialPolicyRegistration.InvalidGuide);
        }
    }

    /// <summary>Whether the region query always answers between the sensor's box and each collider the sensor can count.</summary>
    private static bool AnswersEveryTarget(ResidenceSensorDeclaration sensor, ReadOnlySpan<ColliderDeclaration> colliders,
        Dictionary<GpuBodyId, RigidBodyDeclaration> bodies)
    {
        var region = Solid(ColliderShapeKind.Box, 0f, .5f * (sensor.Maximum.X - sensor.Minimum.X), .5f * (sensor.Maximum.Y - sensor.Minimum.Y),
            .5f * (sensor.Maximum.Z - sensor.Minimum.Z));
        foreach (var collider in colliders)
        {
            var body = bodies[collider.Body];
            if (collider.Participation != CollisionParticipation.Disabled && body.Motion == RigidMotionKind.Dynamic &&
                body.Id != sensor.Frame && sensor.Targets.Contains(body.Id, body.Classes) &&
                !MaterialSweepQuery.AlwaysAnswers(region, Solid(collider.Shape, collider.Radius.Value, collider.HalfExtents.X,
                    collider.HalfExtents.Y, collider.HalfExtents.Z))) return false;
        }
        return true;

        static HollowPartner Solid(ColliderShapeKind shape, float radius, float x, float y, float z) =>
            new(shape, Vector3.Zero, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, radius, x, y, z);
    }

    /// <summary>A sensor's or guide's frame is any declared body, static or dynamic (ENGINE-SENSOR-VOLUMES D11); a named target is a
    /// declared dynamic body (the declarations refuse a frame equal to its target).</summary>
    private static bool HasSpatialBodies(Dictionary<GpuBodyId, RigidBodyDeclaration> bodies, GpuBodyId frame, BodyTargetSet targets) =>
        bodies.ContainsKey(frame) &&
        (!BodyTargets.Named(targets.Kind) ||
            (bodies.TryGetValue(targets.Body, out var target) && target.Motion == RigidMotionKind.Dynamic));

    /// <summary>Each sensor and guide is one document identity, allocated once; any number may share a frame and a target policy
    /// (D11: a package declares a list of each).</summary>
    internal sealed class SpatialPolicyRegistration(ulong nextIdentity, HashSet<ulong> ids)
    {
        internal const string InvalidResidence = "Residence requires an admitted frame body and dynamic target.";
        internal const string InvalidGuide = "Guide requires an admitted frame body and admitted target policy.";

        internal void Register(ResidenceSensorDeclaration sensor) => Identity(sensor.Id.Value, nextIdentity, ids);

        internal void Register(PlanarGuideDeclaration guide) => Identity(guide.Id.Value, nextIdentity, ids);
    }

    /// <summary>A touch row's owner may be static or dynamic (Sensors §3, D5 of ENGINE-CONTACT-OBSERVATIONS); its colliders are its
    /// owner's, and a named target is a dynamic body other than the owner. Sorted by identity.</summary>
    private static ContactTouchDeclaration[] ValidateContactTouches(ReadOnlySpan<ContactTouchDeclaration> touches,
        Dictionary<GpuBodyId, RigidBodyDeclaration> bodyMap, ReadOnlySpan<ColliderDeclaration> colliders, ulong nextIdentity,
        HashSet<ulong> ids)
    {
        var declared = new Dictionary<GpuColliderId, ColliderDeclaration>(colliders.Length);
        foreach (var collider in colliders) declared[collider.Id] = collider;
        foreach (var touch in touches)
        {
            touch.Validate(); Identity(touch.Id.Value, nextIdentity, ids);
            if (!bodyMap.ContainsKey(touch.Owner) || (touch.Targets.Kind == BodyTargetKind.NamedBody &&
                (!bodyMap.TryGetValue(touch.Targets.Body, out var target) || target.Motion != RigidMotionKind.Dynamic)))
                throw new ArgumentException("A touch row requires an admitted owner and a dynamic target.");
            ContactRowColliders.ValidateOwner(touch.Owner, touch.Colliders, declared);
        }
        var sorted = touches.ToArray();
        Array.Sort(sorted, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        return sorted;
    }

    private static void ValidateContactPolicies(ReadOnlySpan<ContactTriggerDeclaration> triggers, ReadOnlySpan<ContactWorkDeclaration> contactWorks, ReadOnlySpan<EnergyStoreDeclaration> stores, ReadOnlySpan<ColliderDeclaration> colliders, Dictionary<GpuBodyId, RigidBodyDeclaration> bodyMap, ulong nextIdentity, HashSet<ulong> ids)
    {
        foreach (var trigger in triggers)
        {
            trigger.Validate(); Identity(trigger.Id.Value, nextIdentity, ids);
            if (!bodyMap.ContainsKey(trigger.Owner) ||
                (BodyTargets.Named(trigger.Targets.Kind) &&
                    (!bodyMap.TryGetValue(trigger.Targets.Body, out var target) || target.Motion != RigidMotionKind.Dynamic)))
                throw new ArgumentException("Contact trigger requires an admitted owner and a dynamic target.");
            var colliderFound = false;
            foreach (var collider in colliders) if (collider.Body == trigger.Owner) colliderFound = true;
            if (!colliderFound) throw new ArgumentException("Contact trigger owner has no physical collider.");
        }
        foreach (var work in contactWorks)
        {
            work.Validate(); Identity(work.Id.Value, nextIdentity, ids);
            if (!bodyMap.ContainsKey(work.Owner) ||
                (BodyTargets.Named(work.Targets.Kind) &&
                    (!bodyMap.TryGetValue(work.Targets.Body, out var target) || target.Motion != RigidMotionKind.Dynamic)) ||
                (work.Store is { } reservoir && !stores.ToArray().Any(store => store.Id == reservoir)))
                throw new ArgumentException("Contact work requires an admitted owner, an exact reservoir when it names one and a dynamic target.");
            var colliderFound = false;
            foreach (var collider in colliders) if (collider.Body == work.Owner) colliderFound = true;
            if (!colliderFound) throw new ArgumentException("Contact work owner has no physical collider.");
        }
    }

    private static void ValidateObservations(ReadOnlySpan<OrientationSensorDeclaration> orientationSensors, ReadOnlySpan<ContactLoadSensorDeclaration> contactLoadSensors, ReadOnlySpan<ColliderDeclaration> colliders, HashSet<GpuBodyId> dynamicColliders, Dictionary<GpuBodyId, RigidBodyDeclaration> bodyMap, ulong nextIdentity, HashSet<ulong> ids)
    {
        foreach (var sensor in orientationSensors)
        {
            sensor.Validate(); Identity(sensor.Id.Value, nextIdentity, ids);
            if (!bodyMap.TryGetValue(sensor.Body, out var body) || body.Motion != RigidMotionKind.Dynamic ||
                !dynamicColliders.Contains(sensor.Body))
                throw new ArgumentException("Orientation sensor requires a dynamic body with its collider.");
            // "Angle from the admitted pose" is a document invariant, not a compiler courtesy.
            if (body.Rotation != sensor.Initial) throw new ArgumentException("Orientation sensor initial pose differs from its body's admitted rotation.");
        }
        foreach (var sensor in contactLoadSensors)
        {
            sensor.Validate(); Identity(sensor.Id.Value, nextIdentity, ids);
            foreach (var member in sensor.SupportingColliders)
            {
                var owned = false;
                foreach (var collider in colliders) if (collider.Id == member && collider.Body == sensor.Frame) owned = true;
                if (!owned) throw new ArgumentException("Contact-load member is absent or owned by another body.");
            }
            var faceOwned = false;
            foreach (var collider in colliders) if (collider.Id == sensor.Region && collider.Body == sensor.Frame) faceOwned = true;
            if (!bodyMap.ContainsKey(sensor.Frame) || !faceOwned)
                throw new ArgumentException("A contact-load row requires an admitted frame and a sensing face that frame owns.");
        }
    }

    private static void ValidateJoints(ReadOnlySpan<PrismaticConstraintDeclaration> prismatics, ReadOnlySpan<RevoluteConstraintDeclaration> revolutes, Dictionary<GpuBodyId, RigidBodyDeclaration> bodyMap, ulong nextIdentity, HashSet<ulong> ids)
    {
        var pairs = new HashSet<(GpuBodyId, GpuBodyId)>(16);
        foreach (var joint in prismatics)
        {
            joint.Validate(); Identity(joint.Id.Value, nextIdentity, ids);
            if (!bodyMap.TryGetValue(joint.BodyA, out var a) || !bodyMap.TryGetValue(joint.BodyB, out var b) ||
                (a.Motion != RigidMotionKind.Dynamic && b.Motion != RigidMotionKind.Dynamic) ||
                !pairs.Add(joint.BodyA.Value < joint.BodyB.Value ? (joint.BodyA, joint.BodyB) : (joint.BodyB, joint.BodyA)))
                throw new ArgumentException("A prismatic joint requires a unique admitted pair with a dynamic body.");
        }
        foreach (var joint in revolutes)
        {
            joint.Validate(); Identity(joint.Id.Value, nextIdentity, ids);
            if (!bodyMap.TryGetValue(joint.BodyA, out var a) || !bodyMap.TryGetValue(joint.BodyB, out var b) ||
                (a.Motion != RigidMotionKind.Dynamic && b.Motion != RigidMotionKind.Dynamic) ||
                !pairs.Add(joint.BodyA.Value < joint.BodyB.Value ? (joint.BodyA, joint.BodyB) : (joint.BodyB, joint.BodyA)))
                throw new ArgumentException("A revolute joint requires a unique admitted pair with a dynamic body.");
        }
    }

    private static TensileSpanDeclaration[] ValidateTensile(ReadOnlySpan<TensileSpanDeclaration> tensileSpans, Dictionary<GpuBodyId, RigidBodyDeclaration> bodyMap, ReadOnlySpan<RopeGuideDeclaration> guides)
    {
        var spanIds = new HashSet<RopeSpanId>();
        var routeOrders = new HashSet<(RopeRouteId, uint)>();
        var guideUses = new HashSet<RopeGuideId>();
        foreach (var span in tensileSpans)
        {
            span.Validate();
            ValidateTensileGuide(span, guides, guideUses);
            if (!spanIds.Add(span.Id) || !routeOrders.Add((span.Route, span.Order)) ||
                !bodyMap.TryGetValue(span.BodyA, out var a) || !bodyMap.TryGetValue(span.BodyB, out var b) ||
                a.Motion is not (RigidMotionKind.Static or RigidMotionKind.Dynamic) ||
                b.Motion is not (RigidMotionKind.Static or RigidMotionKind.Dynamic))
                throw new ArgumentException("Tensile span requires unique identities and admitted participants.");
            if (span.Complete && a.Motion == RigidMotionKind.Static && b.Motion == RigidMotionKind.Static &&
                System.Numerics.Vector3.Distance(Attachment(a, span.LocalA), Attachment(b, span.LocalB)) > span.MaximumLength)
                throw new ArgumentException("An immovable rope exceeds its authored length.");
        }
        var sortedSpans = tensileSpans.ToArray();
        Array.Sort(sortedSpans, (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        ValidateTensileRoutes(sortedSpans);
        return sortedSpans;
    }

    private static void ValidateTensileGuide(TensileSpanDeclaration span, ReadOnlySpan<RopeGuideDeclaration> guides,
        HashSet<RopeGuideId> guideUses)
    {
        if (span.Guide.Value != 0)
        {
            var found = false;
            foreach (var guide in guides)
                if (guide.Id == span.Guide && guide.Body == span.BodyB && guide.Radius == span.GuideRadius && guide.Offset == span.GuideOffset)
                    found = true;
            if (!found || !guideUses.Add(span.Guide))
                throw new ArgumentException("A route junction requires its exact, uniquely used declared guide.");
        }
    }

    private static void ValidateTensileRoutes(TensileSpanDeclaration[] sortedSpans)
    {
        var orderedRoutes = new Dictionary<RopeRouteId, SortedDictionary<uint, TensileSpanDeclaration>>();
        foreach (var span in sortedSpans)
        {
            if (!orderedRoutes.TryGetValue(span.Route, out var ordered)) orderedRoutes.Add(span.Route, ordered = new());
            ordered.Add(span.Order, span);
        }
        foreach (var route in orderedRoutes.Values)
        {
            uint order = 0;
            TensileSpanDeclaration? previous = null;
            var visited = new HashSet<GpuBodyId>();
            foreach (var span in route.Values)
            {
                if (span.Order != order++ || (previous is { } prior &&
                    (prior.BodyB != span.BodyA || prior.LocalB != span.LocalA || prior.GuideRadius <= 0f || !float.IsFinite(prior.GuideRadius))) ||
                    !visited.Add(span.BodyA))
                    throw new ArgumentException("Tensile route must be one ordered acyclic chain.");
                previous = span;
            }
            if (previous is { } last && (!visited.Add(last.BodyB) || last.Guide.Value != 0))
                throw new ArgumentException("Tensile route must end at a terminal without a guide.");
        }
    }

    private static void Identity(ulong id, ulong next, HashSet<ulong> identities)
    {
        if (id == 0 || id >= next || !identities.Add(id))
            throw new ArgumentException("Physical identities must be allocated once in the document.");
    }

    private static System.Numerics.Vector3 Attachment(RigidBodyDeclaration body, System.Numerics.Vector3 local) =>
        new System.Numerics.Vector3((body.Cell.X + body.Local.X) / 16f, (body.Cell.Y + body.Local.Y) / 16f, (body.Cell.Z + body.Local.Z) / 16f) +
        System.Numerics.Vector3.Transform(local, new System.Numerics.Quaternion(body.Rotation.X, body.Rotation.Y, body.Rotation.Z, body.Rotation.W));
}
