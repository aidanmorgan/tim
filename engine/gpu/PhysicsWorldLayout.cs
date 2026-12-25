using System;
using System.Buffers.Binary;

namespace CuriousContraptions.Gpu;

/// <summary>Every table's population in a physical world: what the world's header declares and what gives the world its shape. Two worlds
/// have the same shape exactly when their counts are equal.</summary>
public readonly record struct PhysicsWorldCounts(int Bodies, int Colliders, int Materials, int Sensors, int Dynamic, int Guides,
    int Triggers, int ContactWorks, int OrientationSensors, int ElectricalSources, int ElectricalBindings,
    int Prismatics, int ContactLoads, int TensileSpans, int Revolutes, int CompliantSurfaces,
    int MechanicalTransmissions = 0, int EnergyStores = 0, int ChamberRegions = 0, int FiniteWorkActuators = 0,
    int GasStores = 0, int GasShapes = 0, int InventoryMasses = 0, int AmbientLoads = 0, int IntegrityObservers = 0,
    int AirflowSources = 0, int AirflowReceivers = 0, int AirflowSamples = 0, int AirflowExclusions = 0,
    int RotaryAirflowCaptures = 0, int CoordinateTravelObservers = 0, int ContactRowColliders = 0, int ContactTouches = 0,
    int Passages = 0, int StandingDraws = 0, int TargetClasses = 0, int TargetClassSets = 0)
{
    /// <summary>The populations a world header declares. Each is non-negative.</summary>
    public static PhysicsWorldCounts Read(ReadOnlySpan<byte> header)
    {
        if (header.Length < PhysicsGpuAbi.HeaderBytes) throw new ArgumentException("A physics world is shorter than its header.");
        return new(Count(header, PhysicsGpuAbi.HeaderBodyCountOffset), Count(header, PhysicsGpuAbi.HeaderColliderCountOffset),
            Count(header, PhysicsGpuAbi.HeaderMaterialCountOffset), Count(header, PhysicsGpuAbi.HeaderSensorCountOffset),
            Count(header, PhysicsGpuAbi.HeaderDynamicCountOffset), Count(header, PhysicsGpuAbi.HeaderGuideCountOffset),
            Count(header, PhysicsGpuAbi.HeaderTriggerCountOffset), Count(header, PhysicsGpuAbi.HeaderContactWorkCountOffset),
            Count(header, PhysicsGpuAbi.HeaderOrientationSensorCountOffset),
            Count(header, PhysicsGpuAbi.HeaderElectricalSourceCountOffset), Count(header, PhysicsGpuAbi.HeaderElectricalBindingCountOffset),
            Count(header, PhysicsGpuAbi.HeaderPrismaticCountOffset), Count(header, PhysicsGpuAbi.HeaderContactLoadCountOffset),
            Count(header, PhysicsGpuAbi.HeaderTensileSpanCountOffset),
            Count(header, PhysicsGpuAbi.HeaderRevoluteCountOffset),
            Count(header, PhysicsGpuAbi.HeaderCompliantSurfaceCountOffset),
            Count(header, PhysicsGpuAbi.HeaderMechanicalTransmissionCountOffset),
            Count(header, PhysicsGpuAbi.HeaderEnergyStoreCountOffset),
            Count(header, PhysicsGpuAbi.HeaderChamberRegionCountOffset), Count(header, PhysicsGpuAbi.HeaderFiniteWorkActuatorCountOffset),
            Count(header, PhysicsGpuAbi.HeaderGasStoreCountOffset),
            Count(header, PhysicsGpuAbi.HeaderGasShapeCountOffset),
            Count(header, PhysicsGpuAbi.HeaderInventoryMassCountOffset),
            Count(header, PhysicsGpuAbi.HeaderAmbientLoadCountOffset),
            Count(header, PhysicsGpuAbi.HeaderIntegrityObserverCountOffset),
            Count(header, PhysicsGpuAbi.HeaderAirflowSourceCountOffset),
            Count(header, PhysicsGpuAbi.HeaderAirflowReceiverCountOffset),
            Count(header, PhysicsGpuAbi.HeaderAirflowSampleCountOffset),
            Count(header, PhysicsGpuAbi.HeaderAirflowExclusionCountOffset),
            Count(header, PhysicsGpuAbi.HeaderRotaryAirflowCaptureCountOffset),
            Count(header, PhysicsGpuAbi.HeaderCoordinateTravelCountOffset),
            Count(header, PhysicsGpuAbi.HeaderContactRowColliderCountOffset),
            Count(header, PhysicsGpuAbi.HeaderContactTouchCountOffset),
            Count(header, PhysicsGpuAbi.HeaderPassageCountOffset),
            Count(header, PhysicsGpuAbi.HeaderStandingDrawCountOffset),
            Count(header, PhysicsGpuAbi.HeaderTargetClassCountOffset),
            Count(header, PhysicsGpuAbi.HeaderTargetClassSetCountOffset));
    }

    /// <summary>Writes every population count into a world header.</summary>
    public void Write(Span<byte> header)
    {
        Write(header, PhysicsGpuAbi.HeaderBodyCountOffset, Bodies); Write(header, PhysicsGpuAbi.HeaderColliderCountOffset, Colliders);
        Write(header, PhysicsGpuAbi.HeaderMaterialCountOffset, Materials); Write(header, PhysicsGpuAbi.HeaderSensorCountOffset, Sensors);
        Write(header, PhysicsGpuAbi.HeaderDynamicCountOffset, Dynamic); Write(header, PhysicsGpuAbi.HeaderGuideCountOffset, Guides);
        Write(header, PhysicsGpuAbi.HeaderTriggerCountOffset, Triggers); Write(header, PhysicsGpuAbi.HeaderContactWorkCountOffset, ContactWorks);
        Write(header, PhysicsGpuAbi.HeaderOrientationSensorCountOffset, OrientationSensors);
        Write(header, PhysicsGpuAbi.HeaderElectricalSourceCountOffset, ElectricalSources);
        Write(header, PhysicsGpuAbi.HeaderElectricalBindingCountOffset, ElectricalBindings);
        Write(header, PhysicsGpuAbi.HeaderPrismaticCountOffset, Prismatics); Write(header, PhysicsGpuAbi.HeaderContactLoadCountOffset, ContactLoads);
        Write(header, PhysicsGpuAbi.HeaderTensileSpanCountOffset, TensileSpans);
        Write(header, PhysicsGpuAbi.HeaderRevoluteCountOffset, Revolutes);
        Write(header, PhysicsGpuAbi.HeaderCompliantSurfaceCountOffset, CompliantSurfaces);
        Write(header, PhysicsGpuAbi.HeaderMechanicalTransmissionCountOffset, MechanicalTransmissions);
        Write(header, PhysicsGpuAbi.HeaderEnergyStoreCountOffset, EnergyStores);
        Write(header, PhysicsGpuAbi.HeaderChamberRegionCountOffset, ChamberRegions);
        Write(header, PhysicsGpuAbi.HeaderFiniteWorkActuatorCountOffset, FiniteWorkActuators);
        Write(header, PhysicsGpuAbi.HeaderGasStoreCountOffset, GasStores);
        Write(header, PhysicsGpuAbi.HeaderGasShapeCountOffset, GasShapes);
        Write(header, PhysicsGpuAbi.HeaderInventoryMassCountOffset, InventoryMasses);
        Write(header, PhysicsGpuAbi.HeaderAmbientLoadCountOffset, AmbientLoads);
        Write(header, PhysicsGpuAbi.HeaderIntegrityObserverCountOffset, IntegrityObservers);
        Write(header, PhysicsGpuAbi.HeaderAirflowSourceCountOffset, AirflowSources);
        Write(header, PhysicsGpuAbi.HeaderAirflowReceiverCountOffset, AirflowReceivers);
        Write(header, PhysicsGpuAbi.HeaderAirflowSampleCountOffset, AirflowSamples);
        Write(header, PhysicsGpuAbi.HeaderAirflowExclusionCountOffset, AirflowExclusions);
        Write(header, PhysicsGpuAbi.HeaderRotaryAirflowCaptureCountOffset, RotaryAirflowCaptures);
        Write(header, PhysicsGpuAbi.HeaderCoordinateTravelCountOffset, CoordinateTravelObservers);
        Write(header, PhysicsGpuAbi.HeaderContactRowColliderCountOffset, ContactRowColliders);
        Write(header, PhysicsGpuAbi.HeaderContactTouchCountOffset, ContactTouches);
        Write(header, PhysicsGpuAbi.HeaderPassageCountOffset, Passages);
        Write(header, PhysicsGpuAbi.HeaderStandingDrawCountOffset, StandingDraws);
        Write(header, PhysicsGpuAbi.HeaderTargetClassCountOffset, TargetClasses);
        Write(header, PhysicsGpuAbi.HeaderTargetClassSetCountOffset, TargetClassSets);
    }

    private static int Count(ReadOnlySpan<byte> header, int offset)
    {
        var value = BinaryPrimitives.ReadUInt32LittleEndian(header[offset..]);
        if (value > int.MaxValue) throw new WorkshopStorageException("Physical world storage is not representable.");
        return (int)value;
    }
    private static void Write(Span<byte> header, int offset, int value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(header[offset..], checked((uint)value));
}

/// <summary>
/// Story 9R.5b: the one layout authority for a physical world. Every table is exactly as long as its compiled population, and
/// every population is a count in the world header, so the offsets and the world's length derive from the header alone. There
/// is no fixed table capacity: memory is the only bound (owner decision, 20 Oct 2026).
/// Table order: bodies, materials, residence sensors, guides, triggers, contact works, orientation sensors,
/// the motion payload, electrical sources, electrical bindings, standing draws, prismatic joints, contact-load rows, tensile spans,
/// revolute joints, compliant surfaces, compliant engagements (surfaces × dynamic bodies), mechanical transmissions, colliders,
/// passage apertures, the target class region.
/// The offsets are computed once, here: a tick reads them thousands of times. A layout cannot be changed or copied with other counts, so
/// its offsets always belong to its counts; another shape is a new layout of the changed <see cref="Counts"/>.
/// </summary>
public sealed class PhysicsWorldLayout : IPhysicsWorldLayout
{
    private readonly PhysicsWorldCounts _counts;

    /// <summary>Places every table of <paramref name="counts"/>. A negative population is refused, and so is a world whose tables cannot
    /// be addressed (longer than an array can hold).</summary>
    public PhysicsWorldLayout(PhysicsWorldCounts counts)
    {
        _counts = counts;
        MaterialsOffset = After(BodiesOffset, Bodies, PhysicsGpuAbi.BodyBytes);
        SensorsOffset = After(MaterialsOffset, Materials, PhysicsGpuAbi.MaterialBytes);
        GuidesOffset = After(SensorsOffset, Sensors, PhysicsGpuAbi.SensorBytes);
        TriggersOffset = After(GuidesOffset, Guides, PhysicsGpuAbi.GuideBytes);
        ContactWorksOffset = After(TriggersOffset, Triggers, PhysicsGpuAbi.TriggerBytes);
        OrientationSensorsOffset = After(ContactWorksOffset, ContactWorks, PhysicsGpuAbi.ContactWorkBytes);
        MotionOffset = After(OrientationSensorsOffset, OrientationSensors, PhysicsGpuAbi.OrientationSensorBytes);
        MotionBytes = PhysicsMotionRead.ByteLength(Dynamic);
        ElectricalSourcesOffset = After(MotionOffset, 1, MotionBytes);
        ElectricalBindingsOffset = After(ElectricalSourcesOffset, ElectricalSources, PhysicsGpuAbi.ElectricalSourceBytes);
        StandingDrawsOffset = After(ElectricalBindingsOffset, ElectricalBindings, PhysicsGpuAbi.ElectricalBindingBytes);
        PrismaticsOffset = After(StandingDrawsOffset, StandingDraws, PhysicsGpuAbi.StandingDrawBytes);
        ContactLoadsOffset = After(PrismaticsOffset, Prismatics, PhysicsGpuAbi.PrismaticBytes);
        TensileSpansOffset = After(ContactLoadsOffset, ContactLoads, PhysicsGpuAbi.ContactLoadSensorBytes);
        RevoluteJointsOffset = After(TensileSpansOffset, TensileSpans, PhysicsGpuAbi.TensileSpanBytes);
        CompliantSurfacesOffset = After(RevoluteJointsOffset, Revolutes, PhysicsGpuAbi.RevoluteBytes);
        CompliantEngagementsOffset = After(CompliantSurfacesOffset, CompliantSurfaces, PhysicsGpuAbi.CompliantSurfaceBytes);
        MechanicalTransmissionsOffset = After(CompliantEngagementsOffset, (long)CompliantSurfaces * Dynamic, PhysicsGpuAbi.CompliantEngagementBytes);
        EnergyStoresOffset = After(MechanicalTransmissionsOffset, MechanicalTransmissions, PhysicsGpuAbi.MechanicalTransmissionBytes);
        ChamberRegionsOffset = After(EnergyStoresOffset, EnergyStores, PhysicsGpuAbi.EnergyStoreBytes);
        FiniteWorkActuatorsOffset = After(ChamberRegionsOffset, ChamberRegions, PhysicsGpuAbi.ChamberRegionBytes);
        GasStoresOffset = After(FiniteWorkActuatorsOffset, FiniteWorkActuators, PhysicsGpuAbi.FiniteWorkActuatorBytes);
        GasShapesOffset = After(GasStoresOffset, GasStores, PhysicsGpuAbi.GasStoreBytes);
        InventoryMassesOffset = After(GasShapesOffset, GasShapes, PhysicsGpuAbi.GasShapeBytes);
        AmbientLoadsOffset = After(InventoryMassesOffset, InventoryMasses, PhysicsGpuAbi.InventoryMassBytes);
        IntegrityObserversOffset = After(AmbientLoadsOffset, AmbientLoads, PhysicsGpuAbi.AmbientLoadBytes);
        ContactTouchesOffset = After(IntegrityObserversOffset, IntegrityObservers, PhysicsGpuAbi.IntegrityObserverBytes);
        CoordinateTravelObserversOffset = After(ContactTouchesOffset, ContactTouches, PhysicsGpuAbi.ContactTouchBytes);
        AirflowSourcesOffset = After(CoordinateTravelObserversOffset, CoordinateTravelObservers, PhysicsGpuAbi.CoordinateTravelBytes);
        AirflowReceiversOffset = After(AirflowSourcesOffset, AirflowSources, PhysicsGpuAbi.AirflowSourceBytes);
        RotaryAirflowCapturesOffset = After(AirflowReceiversOffset, AirflowReceivers, PhysicsGpuAbi.AirflowReceiverBytes);
        AirflowSamplesOffset = After(RotaryAirflowCapturesOffset, RotaryAirflowCaptures, PhysicsGpuAbi.RotaryAirflowCaptureBytes);
        AirflowExclusionsOffset = After(AirflowSamplesOffset, AirflowSamples, PhysicsGpuAbi.AirflowSampleBytes);
        ContactRowCollidersOffset = After(AirflowExclusionsOffset, AirflowExclusions, PhysicsGpuAbi.AirflowExclusionBytes);
        CollidersOffset = After(ContactRowCollidersOffset, ContactRowColliders, PhysicsGpuAbi.ContactRowColliderBytes);
        PassagesOffset = After(CollidersOffset, Colliders, PhysicsGpuAbi.ColliderBytes);
        TargetClassesOffset = After(PassagesOffset, Passages, PhysicsGpuAbi.PassageBytes);
        TargetClassWords = (int)(((long)TargetClasses + 31) / 32);
        ByteLength = After(TargetClassesOffset, ((long)Bodies + TargetClassSets) * TargetClassWords, sizeof(uint));
    }

    /// <summary>The layout a world header declares.</summary>
    public static PhysicsWorldLayout Read(ReadOnlySpan<byte> header) => new(PhysicsWorldCounts.Read(header));

    /// <summary>Writes every population count into a world header.</summary>
    public void WriteCounts(Span<byte> header) => _counts.Write(header);

    public PhysicsWorldCounts Counts => _counts;
    public int Bodies => _counts.Bodies;
    public int Colliders => _counts.Colliders;
    public int Materials => _counts.Materials;
    public int Sensors => _counts.Sensors;
    public int Dynamic => _counts.Dynamic;
    public int Guides => _counts.Guides;
    public int Triggers => _counts.Triggers;
    public int ContactWorks => _counts.ContactWorks;
    public int OrientationSensors => _counts.OrientationSensors;
    public int ElectricalSources => _counts.ElectricalSources;
    public int ElectricalBindings => _counts.ElectricalBindings;
    public int Prismatics => _counts.Prismatics;
    public int ContactLoads => _counts.ContactLoads;
    public int TensileSpans => _counts.TensileSpans;
    public int Revolutes => _counts.Revolutes;
    public int CompliantSurfaces => _counts.CompliantSurfaces;
    public int MechanicalTransmissions => _counts.MechanicalTransmissions;
    public int EnergyStores => _counts.EnergyStores;
    public int ChamberRegions => _counts.ChamberRegions;
    public int FiniteWorkActuators => _counts.FiniteWorkActuators;
    public int GasStores => _counts.GasStores;
    public int GasShapes => _counts.GasShapes;
    public int InventoryMasses => _counts.InventoryMasses;
    public int AmbientLoads => _counts.AmbientLoads;
    public int IntegrityObservers => _counts.IntegrityObservers;
    public int AirflowSources => _counts.AirflowSources;
    public int AirflowReceivers => _counts.AirflowReceivers;
    public int AirflowSamples => _counts.AirflowSamples;
    public int AirflowExclusions => _counts.AirflowExclusions;
    public int RotaryAirflowCaptures => _counts.RotaryAirflowCaptures;
    public int CoordinateTravelObservers => _counts.CoordinateTravelObservers;
    public int ContactRowColliders => _counts.ContactRowColliders;
    public int ContactTouches => _counts.ContactTouches;
    public int Passages => _counts.Passages;
    public int StandingDraws => _counts.StandingDraws;
    public int TargetClasses => _counts.TargetClasses;
    public int TargetClassSets => _counts.TargetClassSets;

    /// <summary>The body table directly follows the header in every world.</summary>
    public static int BodiesOffset => PhysicsGpuAbi.HeaderBytes;
    public int MaterialsOffset { get; }
    public int SensorsOffset { get; }
    public int GuidesOffset { get; }
    public int TriggersOffset { get; }
    public int ContactWorksOffset { get; }
    public int OrientationSensorsOffset { get; }
    public int MotionOffset { get; }
    /// <summary>The motion payload: room for every dynamic body's pieces at the largest admitted substep count.</summary>
    public int MotionBytes { get; }
    public int ElectricalSourcesOffset { get; }
    public int ElectricalBindingsOffset { get; }
    /// <summary>The standing-draw rows (D5): each its source slot, power and this tick's debit.</summary>
    public int StandingDrawsOffset { get; }
    public int PrismaticsOffset { get; }
    public int ContactLoadsOffset { get; }
    public int TensileSpansOffset { get; }
    public int RevoluteJointsOffset { get; }
    public int CompliantSurfacesOffset { get; }
    /// <summary>The committed engagement table: one row per (compliant surface, dynamic body), derived from those two populations.</summary>
    public int CompliantEngagementsOffset { get; }
    public int MechanicalTransmissionsOffset { get; }
    public int EnergyStoresOffset { get; }
    public int ChamberRegionsOffset { get; }
    public int FiniteWorkActuatorsOffset { get; }
    public int GasStoresOffset { get; }
    public int GasShapesOffset { get; }
    public int InventoryMassesOffset { get; }
    public int AmbientLoadsOffset { get; }
    public int IntegrityObserversOffset { get; }
    /// <summary>The touch rows (Sensors §3): each a declaration and its begin and end counts.</summary>
    public int ContactTouchesOffset { get; }
    public int CoordinateTravelObserversOffset { get; }
    public int AirflowSourcesOffset { get; }
    public int AirflowReceiversOffset { get; }
    public int RotaryAirflowCapturesOffset { get; }
    public int AirflowSamplesOffset { get; }
    public int AirflowExclusionsOffset { get; }
    /// <summary>The contact-row collider list: each integrity or touch row's collider set as one span (Sensors §3).</summary>
    public int ContactRowCollidersOffset { get; }
    public int CollidersOffset { get; }
    /// <summary>The passage apertures (ENGINE-SENSOR-VOLUMES D12–D14): each a frame slot, frame-local pose, radius, rearm clearance
    /// and minimum crossing speed, fixed after admission. Appended after the colliders, so no earlier table moves.</summary>
    public int PassagesOffset { get; }
    /// <summary>The target class region (ENGINE-CAPABILITY-INSTANCES D13): one class mask of <see cref="TargetClassWords"/> u32 words
    /// per body slot, then one per class target set, fixed after admission. Appended after the passages, so no earlier table moves.</summary>
    public int TargetClassesOffset { get; }
    /// <summary>Each class mask's u32 words: ⌈<see cref="TargetClasses"/> ÷ 32⌉, so a scene of any class count fits.</summary>
    public int TargetClassWords { get; }
    /// <summary>The exact world length.</summary>
    public int ByteLength { get; }

    /// <summary>The class mask of body slot <paramref name="slot"/>.</summary>
    public int BodyClassesOffset(int slot) => Row(TargetClassesOffset, slot, Bodies, TargetClassWords * sizeof(uint));
    /// <summary>The class mask of class target set <paramref name="set"/>.</summary>
    public int TargetClassSetOffset(int set) =>
        Row(TargetClassesOffset + Bodies * TargetClassWords * sizeof(uint), set, TargetClassSets, TargetClassWords * sizeof(uint));

    public int CoordinateTravelOffset(int slot) => Row(CoordinateTravelObserversOffset, slot, CoordinateTravelObservers, PhysicsGpuAbi.CoordinateTravelBytes);
    public int AirflowSourceOffset(int slot) => Row(AirflowSourcesOffset, slot, AirflowSources, PhysicsGpuAbi.AirflowSourceBytes);
    public int AirflowReceiverOffset(int slot) => Row(AirflowReceiversOffset, slot, AirflowReceivers, PhysicsGpuAbi.AirflowReceiverBytes);
    public int RotaryAirflowCaptureOffset(int slot) => Row(RotaryAirflowCapturesOffset, slot, RotaryAirflowCaptures, PhysicsGpuAbi.RotaryAirflowCaptureBytes);
    public int AirflowSampleOffset(int slot) => Row(AirflowSamplesOffset, slot, AirflowSamples, PhysicsGpuAbi.AirflowSampleBytes);
    public int AirflowExclusionOffset(int slot) => Row(AirflowExclusionsOffset, slot, AirflowExclusions, PhysicsGpuAbi.AirflowExclusionBytes);
    public int ContactRowColliderOffset(int slot) => Row(ContactRowCollidersOffset, slot, ContactRowColliders, PhysicsGpuAbi.ContactRowColliderBytes);
    public int ContactTouchOffset(int slot) => Row(ContactTouchesOffset, slot, ContactTouches, PhysicsGpuAbi.ContactTouchBytes);
    public int PassageOffset(int slot) => Row(PassagesOffset, slot, Passages, PhysicsGpuAbi.PassageBytes);
    public int GasStoreOffset(int slot) => Row(GasStoresOffset, slot, GasStores, PhysicsGpuAbi.GasStoreBytes);
    public int GasShapeOffset(int slot) => Row(GasShapesOffset, slot, GasShapes, PhysicsGpuAbi.GasShapeBytes);
    public int InventoryMassOffset(int slot) => Row(InventoryMassesOffset, slot, InventoryMasses, PhysicsGpuAbi.InventoryMassBytes);
    public int AmbientLoadOffset(int slot) => Row(AmbientLoadsOffset, slot, AmbientLoads, PhysicsGpuAbi.AmbientLoadBytes);
    public int IntegrityObserverOffset(int slot) => Row(IntegrityObserversOffset, slot, IntegrityObservers, PhysicsGpuAbi.IntegrityObserverBytes);
    public int BodyOffset(int slot) => Row(BodiesOffset, slot, Bodies, PhysicsGpuAbi.BodyBytes);
    public int MaterialOffset(int slot) => Row(MaterialsOffset, slot, Materials, PhysicsGpuAbi.MaterialBytes);
    public int SensorOffset(int slot) => Row(SensorsOffset, slot, Sensors, PhysicsGpuAbi.SensorBytes);
    public int GuideOffset(int slot) => Row(GuidesOffset, slot, Guides, PhysicsGpuAbi.GuideBytes);
    public int TriggerOffset(int slot) => Row(TriggersOffset, slot, Triggers, PhysicsGpuAbi.TriggerBytes);
    public int ContactWorkOffset(int slot) => Row(ContactWorksOffset, slot, ContactWorks, PhysicsGpuAbi.ContactWorkBytes);
    public int ChamberRegionOffset(int slot) => Row(ChamberRegionsOffset, slot, ChamberRegions, PhysicsGpuAbi.ChamberRegionBytes);
    public int FiniteWorkActuatorOffset(int slot) => Row(FiniteWorkActuatorsOffset, slot, FiniteWorkActuators, PhysicsGpuAbi.FiniteWorkActuatorBytes);
    public int EnergyStoreOffset(int slot) => Row(EnergyStoresOffset, slot, EnergyStores, PhysicsGpuAbi.EnergyStoreBytes);
    public int OrientationSensorOffset(int slot) => Row(OrientationSensorsOffset, slot, OrientationSensors, PhysicsGpuAbi.OrientationSensorBytes);
    public int ElectricalSourceOffset(int slot) => Row(ElectricalSourcesOffset, slot, ElectricalSources, PhysicsGpuAbi.ElectricalSourceBytes);
    public int ElectricalBindingOffset(int slot) => Row(ElectricalBindingsOffset, slot, ElectricalBindings, PhysicsGpuAbi.ElectricalBindingBytes);
    public int StandingDrawOffset(int slot) => Row(StandingDrawsOffset, slot, StandingDraws, PhysicsGpuAbi.StandingDrawBytes);
    public int PrismaticOffset(int slot) => Row(PrismaticsOffset, slot, Prismatics, PhysicsGpuAbi.PrismaticBytes);
    public int ContactLoadOffset(int slot) => Row(ContactLoadsOffset, slot, ContactLoads, PhysicsGpuAbi.ContactLoadSensorBytes);
    public int ColliderOffset(int slot) => Row(CollidersOffset, slot, Colliders, PhysicsGpuAbi.ColliderBytes);
    public int TensileSpanOffset(int slot) => Row(TensileSpansOffset, slot, TensileSpans, PhysicsGpuAbi.TensileSpanBytes);
    public int RevoluteOffset(int slot) => Row(RevoluteJointsOffset, slot, Revolutes, PhysicsGpuAbi.RevoluteBytes);
    public int CompliantSurfaceOffset(int slot) => Row(CompliantSurfacesOffset, slot, CompliantSurfaces, PhysicsGpuAbi.CompliantSurfaceBytes);
    public int CompliantEngagementOffset(int surface, int dynamicIndex)
    {
        if ((uint)surface >= (uint)CompliantSurfaces) throw new ArgumentOutOfRangeException(nameof(surface));
        if ((uint)dynamicIndex >= (uint)Dynamic) throw new ArgumentOutOfRangeException(nameof(dynamicIndex));
        return CompliantEngagementsOffset + (surface * Dynamic + dynamicIndex) * PhysicsGpuAbi.CompliantEngagementBytes;
    }
    public int MechanicalTransmissionOffset(int slot) => Row(MechanicalTransmissionsOffset, slot, MechanicalTransmissions, PhysicsGpuAbi.MechanicalTransmissionBytes);

    private static int After(int offset, long count, int bytes)
    {
        if (count < 0) throw new ArgumentException("A table population cannot be negative.");
        var end = offset + (long)count * bytes;
        if (end > Array.MaxLength) throw new WorkshopStorageException("Physical world storage is not representable.");
        return (int)end;
    }
    private static int Row(int offset, int slot, int count, int bytes)
    {
        if ((uint)slot >= (uint)count) throw new ArgumentOutOfRangeException(nameof(slot));
        return offset + slot * bytes;
    }
}
