using System;
using System.Buffers.Binary;

namespace CuriousContraptions.Gpu;

/// <summary>
/// Story 9R.5b: the one layout authority for a physical world. Every table is exactly as long as its compiled population, and
/// every population is a count in the world header, so the offsets and the world's length derive from the header alone. There
/// is no fixed table capacity: memory is the only bound (owner decision, 20 Oct 2026).
/// Table order: bodies, materials, residence sensors, guides, triggers, contact works, orientation sensors,
/// the motion payload, electrical sources, electrical bindings, standing draws, prismatic joints, contact-load rows, tensile spans,
/// revolute joints, compliant surfaces, compliant engagements (surfaces × dynamic bodies), mechanical transmissions, colliders,
/// passage apertures, the target class region.
/// </summary>
public readonly record struct PhysicsWorldLayout(int Bodies, int Colliders, int Materials, int Sensors, int Dynamic, int Guides,
    int Triggers, int ContactWorks, int OrientationSensors, int ElectricalSources, int ElectricalBindings,
    int Prismatics, int ContactLoads, int TensileSpans, int Revolutes, int CompliantSurfaces,
    int MechanicalTransmissions = 0, int EnergyStores = 0, int ChamberRegions = 0, int FiniteWorkActuators = 0,
    int GasStores = 0, int GasShapes = 0, int InventoryMasses = 0, int AmbientLoads = 0, int IntegrityObservers = 0,
    int AirflowSources = 0, int AirflowReceivers = 0, int AirflowSamples = 0, int AirflowExclusions = 0,
    int RotaryAirflowCaptures = 0, int CoordinateTravelObservers = 0, int ContactRowColliders = 0, int ContactTouches = 0,
    int Passages = 0, int StandingDraws = 0, int TargetClasses = 0, int TargetClassSets = 0) : IPhysicsWorldLayout
{
    /// <summary>The body table directly follows the header in every world.</summary>
    public static int BodiesOffset => PhysicsGpuAbi.HeaderBytes;
    public int MaterialsOffset => After(BodiesOffset, Bodies, PhysicsGpuAbi.BodyBytes);
    public int SensorsOffset => After(MaterialsOffset, Materials, PhysicsGpuAbi.MaterialBytes);
    public int GuidesOffset => After(SensorsOffset, Sensors, PhysicsGpuAbi.SensorBytes);
    public int TriggersOffset => After(GuidesOffset, Guides, PhysicsGpuAbi.GuideBytes);
    public int ContactWorksOffset => After(TriggersOffset, Triggers, PhysicsGpuAbi.TriggerBytes);
    public int OrientationSensorsOffset => After(ContactWorksOffset, ContactWorks, PhysicsGpuAbi.ContactWorkBytes);
    public int MotionOffset => After(OrientationSensorsOffset, OrientationSensors, PhysicsGpuAbi.OrientationSensorBytes);
    /// <summary>The motion payload: room for every dynamic body's pieces at the largest admitted substep count.</summary>
    public int MotionBytes => PhysicsMotionRead.ByteLength(Dynamic);
    public int ElectricalSourcesOffset => After(MotionOffset, 1, MotionBytes);
    public int ElectricalBindingsOffset => After(ElectricalSourcesOffset, ElectricalSources, PhysicsGpuAbi.ElectricalSourceBytes);
    /// <summary>The standing-draw rows (D5): each its source slot, power and this tick's debit.</summary>
    public int StandingDrawsOffset => After(ElectricalBindingsOffset, ElectricalBindings, PhysicsGpuAbi.ElectricalBindingBytes);
    public int PrismaticsOffset => After(StandingDrawsOffset, StandingDraws, PhysicsGpuAbi.StandingDrawBytes);
    public int ContactLoadsOffset => After(PrismaticsOffset, Prismatics, PhysicsGpuAbi.PrismaticBytes);
    public int TensileSpansOffset => After(ContactLoadsOffset, ContactLoads, PhysicsGpuAbi.ContactLoadSensorBytes);
    public int RevoluteJointsOffset => After(TensileSpansOffset, TensileSpans, PhysicsGpuAbi.TensileSpanBytes);
    public int CompliantSurfacesOffset => After(RevoluteJointsOffset, Revolutes, PhysicsGpuAbi.RevoluteBytes);
    /// <summary>The committed engagement table: one row per (compliant surface, dynamic body), derived from those two populations.</summary>
    public int CompliantEngagementsOffset => After(CompliantSurfacesOffset, CompliantSurfaces, PhysicsGpuAbi.CompliantSurfaceBytes);
    public int MechanicalTransmissionsOffset => After(CompliantEngagementsOffset, (long)CompliantSurfaces * Dynamic, PhysicsGpuAbi.CompliantEngagementBytes);
    public int EnergyStoresOffset => After(MechanicalTransmissionsOffset, MechanicalTransmissions, PhysicsGpuAbi.MechanicalTransmissionBytes);
    public int ChamberRegionsOffset => After(EnergyStoresOffset, EnergyStores, PhysicsGpuAbi.EnergyStoreBytes);
    public int FiniteWorkActuatorsOffset => After(ChamberRegionsOffset, ChamberRegions, PhysicsGpuAbi.ChamberRegionBytes);
    public int GasStoresOffset => After(FiniteWorkActuatorsOffset, FiniteWorkActuators, PhysicsGpuAbi.FiniteWorkActuatorBytes);
    public int GasShapesOffset => After(GasStoresOffset, GasStores, PhysicsGpuAbi.GasStoreBytes);
    public int InventoryMassesOffset => After(GasShapesOffset, GasShapes, PhysicsGpuAbi.GasShapeBytes);
    public int AmbientLoadsOffset => After(InventoryMassesOffset, InventoryMasses, PhysicsGpuAbi.InventoryMassBytes);
    public int IntegrityObserversOffset => After(AmbientLoadsOffset, AmbientLoads, PhysicsGpuAbi.AmbientLoadBytes);
    /// <summary>The touch rows (Sensors §3): each a declaration and its begin and end counts.</summary>
    public int ContactTouchesOffset => After(IntegrityObserversOffset, IntegrityObservers, PhysicsGpuAbi.IntegrityObserverBytes);
    public int CoordinateTravelObserversOffset => After(ContactTouchesOffset, ContactTouches, PhysicsGpuAbi.ContactTouchBytes);
    public int AirflowSourcesOffset => After(CoordinateTravelObserversOffset, CoordinateTravelObservers, PhysicsGpuAbi.CoordinateTravelBytes);
    public int AirflowReceiversOffset => After(AirflowSourcesOffset, AirflowSources, PhysicsGpuAbi.AirflowSourceBytes);
    public int RotaryAirflowCapturesOffset => After(AirflowReceiversOffset, AirflowReceivers, PhysicsGpuAbi.AirflowReceiverBytes);
    public int AirflowSamplesOffset => After(RotaryAirflowCapturesOffset, RotaryAirflowCaptures, PhysicsGpuAbi.RotaryAirflowCaptureBytes);
    public int AirflowExclusionsOffset => After(AirflowSamplesOffset, AirflowSamples, PhysicsGpuAbi.AirflowSampleBytes);
    /// <summary>The contact-row collider list: each integrity or touch row's collider set as one span (Sensors §3).</summary>
    public int ContactRowCollidersOffset => After(AirflowExclusionsOffset, AirflowExclusions, PhysicsGpuAbi.AirflowExclusionBytes);
    public int CollidersOffset => After(ContactRowCollidersOffset, ContactRowColliders, PhysicsGpuAbi.ContactRowColliderBytes);
    /// <summary>The passage apertures (ENGINE-SENSOR-VOLUMES D12–D14): each a frame slot, frame-local pose, radius, rearm clearance
    /// and minimum crossing speed, fixed after admission. Appended after the colliders, so no earlier table moves.</summary>
    public int PassagesOffset => After(CollidersOffset, Colliders, PhysicsGpuAbi.ColliderBytes);
    /// <summary>The target class region (ENGINE-CAPABILITY-INSTANCES D13): one class mask of <see cref="TargetClassWords"/> u32 words
    /// per body slot, then one per class target set, fixed after admission. Appended after the passages, so no earlier table moves.</summary>
    public int TargetClassesOffset => After(PassagesOffset, Passages, PhysicsGpuAbi.PassageBytes);
    /// <summary>Each class mask's u32 words: ⌈<see cref="TargetClasses"/> ÷ 32⌉, so a scene of any class count fits.</summary>
    public int TargetClassWords => (int)(((long)TargetClasses + 31) / 32);
    /// <summary>The exact world length.</summary>
    public int ByteLength => After(TargetClassesOffset, ((long)Bodies + TargetClassSets) * TargetClassWords, sizeof(uint));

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

    /// <summary>The layout a world header declares. Every count is a non-negative population; a world whose tables cannot be
    /// addressed (longer than an array can hold) is rejected.</summary>
    public static PhysicsWorldLayout Read(ReadOnlySpan<byte> header)
    {
        if (header.Length < PhysicsGpuAbi.HeaderBytes) throw new ArgumentException("A physics world is shorter than its header.");
        var layout = new PhysicsWorldLayout(Count(header, PhysicsGpuAbi.HeaderBodyCountOffset), Count(header, PhysicsGpuAbi.HeaderColliderCountOffset),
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
        _ = layout.ByteLength;
        return layout;
    }

    /// <summary>Writes every population count into a world header.</summary>
    public void WriteCounts(Span<byte> header)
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
