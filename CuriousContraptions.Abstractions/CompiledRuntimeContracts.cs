using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Gpu;

/// <summary>An admitted span becomes a cut on the next physical commit after its command endpoint.</summary>
public readonly record struct RopeCutCommit(RopeSpanId Span, PhysicalCommitRevision AcceptedAt)
{
    public bool AppliesAt(PhysicalCommitRevision revision) => revision.Value > AcceptedAt.Value;
}

public interface IPhysicsSceneDeclaration
{
    ReadOnlySpan<AirflowSourceDeclaration> AirflowSources { get; }
    ReadOnlySpan<AirflowReceiverDeclaration> AirflowReceivers { get; }
    ReadOnlySpan<RotaryAirflowCaptureDeclaration> RotaryAirflowCaptures { get; }
    ReadOnlySpan<CoordinateTravelDeclaration> CoordinateTravelObservers { get; }
    ReadOnlySpan<GasStoreDeclaration> GasStores { get; }
    ReadOnlySpan<GasShapeDeclaration> GasShapes { get; }
    ReadOnlySpan<InventoryMassDeclaration> InventoryMasses { get; }
    ReadOnlySpan<AmbientLoadDeclaration> AmbientLoads { get; }
    ReadOnlySpan<ContactIntegrityDeclaration> IntegrityObservers { get; }
    ReadOnlySpan<ContactTouchDeclaration> ContactTouches { get; }
    ReadOnlySpan<TensileSpanDeclaration> TensileSpans { get; }
    bool TryGetTensileSpan(RopeSpanId id, out TensileSpanDeclaration span)
    {
        foreach (var row in TensileSpans)
        {
            if (id.Value == 0 || row.Id != id) continue;
            span = row;
            return true;
        }
        span = default;
        return false;
    }
    static bool HasCutRoute(WorkshopRead read, RopeRouteId route)
    {
        foreach (var row in read.Presentation.Ropes)
            if (row.Route == route && row.Integrity == RopeIntegrity.Cut) return true;
        return false;
    }

    // Both reads have already been validated against the same declaration-ordered span population.
    static void ValidateRopeAdvance(WorkshopRead previous, WorkshopRead next,
        IReadOnlyDictionary<RopeRouteId, RopeCutCommit> pendingCuts)
    {
        var prior = previous.Presentation.Ropes;
        var incoming = next.Presentation.Ropes;
        for (var i = 0; i < incoming.Length; i++)
        {
            var before = prior[i];
            var after = incoming[i];
            var span = pendingCuts.TryGetValue(before.Route, out var selected) && selected.AppliesAt(next.PhysicalRevision)
                ? selected.Span : before.CutSpan;
            var integrity = span.Value == 0 ? RopeIntegrity.Intact : RopeIntegrity.Cut;
            if (after.CutSpan != span || after.Integrity != integrity)
                throw new ArgumentException("Rope integrity changed without an admitted cut.");
        }
    }

    ReadOnlySpan<ContactLoadSensorDeclaration> ContactLoadSensors { get; }
    ReadOnlySpan<PrismaticConstraintDeclaration> Prismatics { get; }
    ReadOnlySpan<RevoluteConstraintDeclaration> Revolutes { get; }
    ReadOnlySpan<CompliantSurfaceDeclaration> CompliantSurfaces { get; }
    ReadOnlySpan<PrismaticDriveDeclaration> PrismaticDrives { get; }
    ReadOnlySpan<RevoluteDriveDeclaration> RevoluteDrives { get; }
    ReadOnlySpan<RopeGuideDeclaration> RopeGuides { get; }
    ReadOnlySpan<MechanicalTransmissionDeclaration> Transmissions { get; }
    ReadOnlySpan<DrivenSurfaceDeclaration> DrivenSurfaces { get; }
    ICompiledSupplyGraph SupplyGraph { get; }
    IElectricalSupplyPlan Electrical { get; }
    ICompiledMemoryLayout Layout { get; }
    IPhysicsWorldLayout World { get; }
    PhysicsDocumentId Document { get; }
    ulong NextIdentity { get; }
    ReadOnlySpan<RigidBodyDeclaration> Bodies { get; }
    /// <summary>The scene's target class count (D13): every body's and target set's class mask fits it.</summary>
    int TargetClassCount { get; }
    /// <summary>The scene's distinct class target sets, each the class mask of one or more class-selecting rows, in ascending word
    /// order; a row names its set by slot in the world.</summary>
    ReadOnlySpan<TargetMask> TargetClassSets { get; }
    ReadOnlySpan<ColliderDeclaration> Colliders { get; }
    ReadOnlySpan<ContactMaterialDeclaration> Materials { get; }
    ReadOnlySpan<ResidenceSensorDeclaration> Sensors { get; }
    /// <summary>The passage apertures, evaluated in the physics tick (ENGINE-SENSOR-VOLUMES D12–D14), sorted by identity.</summary>
    ReadOnlySpan<PassageSensorDeclaration> PassageSensors { get; }

    static GpuBodyId? CaptureFrame(IPhysicsSceneDeclaration scene, CapturePairKey pair)
    {
        if (!scene.Layout.SensorSlots.TryGetValue(pair.Policy, out var policy) ||
            !scene.Layout.BodySlots.TryGetValue(pair.Target, out var target)) return null;
        var sensor = scene.Sensors[policy];
        var body = scene.Bodies[target];
        return body.Motion == RigidMotionKind.Dynamic &&
            CaptureParticipationAdmitted(sensor.Participation, scene.Layout.HasParticipatingCollider(target)) &&
            sensor.Targets.Contains(body.Id, body.Classes) ? sensor.Frame : null;
    }

    static bool CaptureParticipationAdmitted(SensorParticipation sensor, bool hasEnabledCollider) =>
        sensor == SensorParticipation.Enabled && hasEnabledCollider;

    ReadOnlySpan<PlanarGuideDeclaration> Guides { get; }
    ReadOnlySpan<ContactTriggerDeclaration> Triggers { get; }
    ReadOnlySpan<ContactWorkDeclaration> ContactWorks { get; }
    ReadOnlySpan<EnergyStoreDeclaration> EnergyStores { get; }
    ReadOnlySpan<ChamberRegionDeclaration> ChamberRegions { get; }
    ReadOnlySpan<FiniteWorkActuatorDeclaration> FiniteWorkActuators { get; }
    ReadOnlySpan<OrientationSensorDeclaration> OrientationSensors { get; }
}

public interface ICompiledMemoryLayout
{
    int GetGasStoreSlot(GasStoreId id);
    int GetGasStoreOffset(GasStoreId id);
    int GetIntegrityObserverSlot(IntegrityObservationId id);
    int GetIntegrityObserverOffset(IntegrityObservationId id);
    IReadOnlyDictionary<GpuBodyId, int> BodySlots { get; }
    bool HasParticipatingCollider(int bodySlot);
    IReadOnlyDictionary<GpuBodyId, int> BodyOffsets { get; }
    IReadOnlyDictionary<GpuColliderId, int> ColliderSlots { get; }
    IReadOnlyDictionary<GpuColliderId, int> ColliderOffsets { get; }
    IReadOnlyDictionary<GpuMaterialId, int> MaterialSlots { get; }
    IReadOnlyDictionary<GpuMaterialId, int> MaterialOffsets { get; }
    IReadOnlyDictionary<GpuSensorId, int> SensorSlots { get; }
    IReadOnlyDictionary<GpuSensorId, int> SensorOffsets { get; }
    IReadOnlyDictionary<GpuForceId, int> GuideSlots { get; }
    IReadOnlyDictionary<GpuForceId, int> GuideOffsets { get; }
    IReadOnlyDictionary<GpuContactTriggerId, int> TriggerSlots { get; }
    IReadOnlyDictionary<GpuContactTriggerId, int> TriggerOffsets { get; }
    IReadOnlyDictionary<GpuContactWorkId, int> ContactWorkSlots { get; }
    IReadOnlyDictionary<GpuContactWorkId, int> ContactWorkOffsets { get; }
    IReadOnlyDictionary<EnergyStoreId, int> EnergyStoreSlots { get; }
    IReadOnlyDictionary<EnergyStoreId, int> EnergyStoreOffsets { get; }
    IReadOnlyDictionary<GpuOrientationSensorId, int> OrientationSensorSlots { get; }
    IReadOnlyDictionary<GpuOrientationSensorId, int> OrientationSensorOffsets { get; }
    IReadOnlyDictionary<ElectricalSourceId, int> ElectricalSourceSlots { get; }
    IReadOnlyDictionary<ElectricalSourceId, int> ElectricalSourceOffsets { get; }
    IReadOnlyDictionary<ulong, int> PrismaticSlots { get; }
    IReadOnlyDictionary<ulong, int> PrismaticOffsets { get; }
    IReadOnlyDictionary<ulong, int> RevoluteSlots { get; }
    IReadOnlyDictionary<ulong, int> RevoluteOffsets { get; }
    IReadOnlyDictionary<ulong, int> CompliantSurfaceSlots { get; }
    IReadOnlyDictionary<ulong, int> CompliantSurfaceOffsets { get; }
    IReadOnlyDictionary<ulong, int> MechanicalTransmissionSlots { get; }
    IReadOnlyDictionary<ulong, int> MechanicalTransmissionOffsets { get; }
    int GetBodySlot(GpuBodyId id);
    int GetBodyOffset(GpuBodyId id);
    int GetColliderSlot(GpuColliderId id);
    int GetColliderOffset(GpuColliderId id);
    int GetMaterialSlot(GpuMaterialId id);
    int GetMaterialOffset(GpuMaterialId id);
    int GetSensorSlot(GpuSensorId id);
    int GetSensorOffset(GpuSensorId id);
    int GetGuideSlot(GpuForceId id);
    int GetGuideOffset(GpuForceId id);
    int GetTriggerSlot(GpuContactTriggerId id);
    int GetTriggerOffset(GpuContactTriggerId id);
    int GetContactWorkSlot(GpuContactWorkId id);
    int GetContactWorkOffset(GpuContactWorkId id);
    int GetEnergyStoreSlot(EnergyStoreId id);
    int GetChamberRegionSlot(ChamberRegionId id);
    int GetChamberRegionOffset(ChamberRegionId id);
    int GetFiniteWorkActuatorSlot(FiniteWorkActuatorId id);
    int GetFiniteWorkActuatorOffset(FiniteWorkActuatorId id);
    int GetEnergyStoreOffset(EnergyStoreId id);
    int GetOrientationSensorSlot(GpuOrientationSensorId id);
    int GetOrientationSensorOffset(GpuOrientationSensorId id);
    int GetElectricalSourceSlot(ElectricalSourceId id);
    int GetElectricalSourceOffset(ElectricalSourceId id);
    int GetPrismaticSlot(ulong id);
    int GetPrismaticOffset(ulong id);
    int GetRevoluteSlot(ulong id);
    int GetRevoluteOffset(ulong id);
    int GetCompliantSurfaceSlot(ulong id);
    int GetCompliantSurfaceOffset(ulong id);
    int GetMechanicalTransmissionSlot(ulong id);
    int GetMechanicalTransmissionOffset(ulong id);
}

public interface IPhysicsWorldLayout
{
    int CoordinateTravelObservers { get; }
    int CoordinateTravelObserversOffset { get; }
    int CoordinateTravelOffset(int slot);
    int RotaryAirflowCaptures { get; }
    int RotaryAirflowCapturesOffset { get; }
    int RotaryAirflowCaptureOffset(int slot);
    int AirflowSources { get; }
    int AirflowReceivers { get; }
    int AirflowSamples { get; }
    int AirflowExclusions { get; }
    int AirflowSourcesOffset { get; }
    int AirflowReceiversOffset { get; }
    int AirflowSamplesOffset { get; }
    int AirflowExclusionsOffset { get; }
    int AirflowSourceOffset(int slot);
    int AirflowReceiverOffset(int slot);
    int AirflowSampleOffset(int slot);
    int AirflowExclusionOffset(int slot);
    int ContactRowColliders { get; }
    int ContactRowCollidersOffset { get; }
    int ContactRowColliderOffset(int slot);
    int ContactTouches { get; }
    int ContactTouchesOffset { get; }
    int ContactTouchOffset(int slot);
    int GasStores { get; }
    int GasStoresOffset { get; }
    int GasStoreOffset(int slot);
    int GasShapes { get; }
    int GasShapesOffset { get; }
    int GasShapeOffset(int slot);
    int InventoryMasses { get; }
    int InventoryMassesOffset { get; }
    int InventoryMassOffset(int slot);
    int AmbientLoads { get; }
    int AmbientLoadsOffset { get; }
    int AmbientLoadOffset(int slot);
    int IntegrityObservers { get; }
    int IntegrityObserversOffset { get; }
    int IntegrityObserverOffset(int slot);
    int Bodies { get; }
    int Colliders { get; }
    int Materials { get; }
    int Sensors { get; }
    int Dynamic { get; }
    int Guides { get; }
    int Triggers { get; }
    int ContactWorks { get; }
    int EnergyStores { get; }
    int ChamberRegions { get; }
    int FiniteWorkActuators { get; }
    int OrientationSensors { get; }
    int ElectricalSources { get; }
    int ElectricalBindings { get; }
    int StandingDraws { get; }
    int Prismatics { get; }
    int ContactLoads { get; }
    int TensileSpans { get; }
    int Revolutes { get; }
    int CompliantSurfaces { get; }
    int MechanicalTransmissions { get; }
    int MaterialsOffset { get; }
    int SensorsOffset { get; }
    int GuidesOffset { get; }
    int TriggersOffset { get; }
    int ContactWorksOffset { get; }
    int EnergyStoresOffset { get; }
    int ChamberRegionsOffset { get; }
    int FiniteWorkActuatorsOffset { get; }
    int OrientationSensorsOffset { get; }
    int MotionOffset { get; }
    int MotionBytes { get; }
    int ElectricalSourcesOffset { get; }
    int ElectricalBindingsOffset { get; }
    int StandingDrawsOffset { get; }
    int PrismaticsOffset { get; }
    int ContactLoadsOffset { get; }
    int TensileSpansOffset { get; }
    int RevoluteJointsOffset { get; }
    int CompliantSurfacesOffset { get; }
    int CompliantEngagementsOffset { get; }
    int MechanicalTransmissionsOffset { get; }
    int CollidersOffset { get; }
    int ByteLength { get; }
    int BodyOffset(int slot);
    int MaterialOffset(int slot);
    int SensorOffset(int slot);
    int GuideOffset(int slot);
    int TriggerOffset(int slot);
    int ContactWorkOffset(int slot);
    int EnergyStoreOffset(int slot);
    int ChamberRegionOffset(int slot);
    int FiniteWorkActuatorOffset(int slot);
    int OrientationSensorOffset(int slot);
    int ElectricalSourceOffset(int slot);
    int ElectricalBindingOffset(int slot);
    int StandingDrawOffset(int slot);
    int PrismaticOffset(int slot);
    int ContactLoadOffset(int slot);
    int ColliderOffset(int slot);
    int TensileSpanOffset(int slot);
    int RevoluteOffset(int slot);
    int CompliantSurfaceOffset(int slot);
    int CompliantEngagementOffset(int surface, int dynamicIndex);
    int MechanicalTransmissionOffset(int slot);
    void WriteCounts(Span<byte> header);
}

public interface IElectricalSupplyPlan
{
    ReadOnlySpan<ElectricalSourceDeclaration> Sources { get; }
    ReadOnlySpan<ElectricalStorageBinding> Bindings { get; }
    /// <summary>The standing draws (D5), each bound to its one potential source, in source then route identity order.</summary>
    ReadOnlySpan<StandingDrawBinding> StandingDraws { get; }
}

public interface ICompiledSupplyGraph
{
    ReadOnlySpan<SupplyNodeDeclaration> Nodes { get; }
    ReadOnlySpan<SupplyEdge> Edges { get; }
    int DriveSlots { get; }
    ElectricalLogicRead[] NeutralReads();
    /// <summary>The tick's supply solution from the committed source and energy-store reads: a store node is powered while its
    /// committed store passes the payable test (D1).</summary>
    SupplyResolution Resolve(WorkshopTickControls controls, Func<SupplyNodeId, bool> contactClosed, PhysicsElectricalRead electrical,
        PhysicsEnergyStoreRead stores);
}

public interface IActivationProgram
{
    uint Substeps { get; }
    IEnumerable<CompiledSignalContact> Contacts { get; }
    ReadOnlySpan<ActivationNodeDeclaration> Nodes { get; }
    ReadOnlySpan<ActivationEdge> Edges { get; }
    PhysicsActivationRead Clear();
    PhysicsTimerRead ClearTimers();
    PhysicsMemoryRead ClearMemory();
    ActivationMemory Memory(PhysicsMemoryRead values, ActivationNodeId node);
    uint GetPulseCountTarget(ActivationNodeId node);
    SimulationMemoryPhase MemoryPhase(PhysicsActivationRead values, ActivationNodeId node);
    bool ContactClosed(PhysicsActivationRead values, PhysicsTimerRead timers, SupplyNodeId id);
    ActivationCheckpoint Admit(ReadOnlySpan<ObservationRead> observations);
    IActivationSchedule AdvanceScheduled(ActivationCheckpoint committed, SimulationTick boundary, IPhysicsSceneDeclaration scene,
        ReadOnlySpan<IntegrityOccurrenceRead> integrity);
    ActivationCheckpoint ConsumeScheduled(IActivationSchedule scheduled, ReadOnlySpan<ContactTriggerRead> events,
        SimulationTick boundary, ReadOnlySpan<OrientationSensorRead> orientations, ReadOnlySpan<PassageSensorRead> passages,
        SupplyOutputRead supply, ReadOnlySpan<ObservationRead> observations);
    void ValidateMemory(PhysicsMemoryRead memory);
    void ValidateRead(ActivationCheckpoint checkpoint, SimulationTick tick, uint substeps, IPhysicsSceneDeclaration scene);
}

public interface IActivationSchedule
{
    ActivationCheckpoint State { get; }
    ReadOnlySpan<ActivationOccurrence> Deferred { get; }
}

public interface ICompiledScene
{
    CompiledSceneId Identity { get; }
    ConstructionRevision Revision { get; }
    WorkshopCadenceSettings Settings { get; }
    IPhysicsSceneDeclaration Physics { get; }
    IActivationProgram Activation { get; }
    ImmutableArray<CompiledPresentationTrack> Presentation { get; }
    ImmutableArray<CompiledMechanicalLink> MechanicalLinks { get; }
    ImmutableArray<GpuBodyId> Owners { get; }
    ImmutableArray<RunControlRow> RunControls { get; }
    WorkshopRejection AdmitRunControl(WorkshopRunControl control, out RunControlRow row);
    bool OwnsCapture(CapturePairKey pair);
    /// <summary>The scene's bodies by their identity.</summary>
    FrozenDictionary<GpuBodyId, RigidBodyDeclaration> Bodies { get; }
    /// <summary>The route that each span of a rope belongs to.</summary>
    FrozenDictionary<RopeSpanId, RopeRouteId> SpanRoutes { get; }
    void Validate();
}
