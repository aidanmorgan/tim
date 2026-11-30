using System;
using System.Collections.Generic;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>
/// Pre-calculated simulation buffer slot addresses generated at compile time, in the scene's own exactly sized world
/// (<see cref="PhysicsWorldLayout"/>).
/// Eliminates runtime linear searches (BodySlot, MaterialSlot) and dynamic manual byte math in favour
/// of instant O(1) address resolution.
/// </summary>
public sealed class CompiledMemoryLayout : ICompiledMemoryLayout
{
    private readonly Dictionary<IntegrityObservationId, int> _integrityObserverSlots = new();
    private readonly Dictionary<IntegrityObservationId, int> _integrityObserverOffsets = new();
    public int GetIntegrityObserverSlot(IntegrityObservationId id) => _integrityObserverSlots[id];
    public int GetIntegrityObserverOffset(IntegrityObservationId id) => _integrityObserverOffsets[id];
    private readonly Dictionary<GasStoreId, int> _gasStoreSlots = new();
    private readonly Dictionary<GasStoreId, int> _gasStoreOffsets = new();
    public int GetGasStoreSlot(GasStoreId id) => _gasStoreSlots[id];
    public int GetGasStoreOffset(GasStoreId id) => _gasStoreOffsets[id];
    private readonly Dictionary<GpuBodyId, int> _bodySlots = new(16);
    private readonly Dictionary<GpuBodyId, int> _bodyOffsets = new(16);
    private readonly bool[] _participatingColliders;

    private CompiledMemoryLayout(int bodyCount) => _participatingColliders = new bool[bodyCount];

    public bool HasParticipatingCollider(int bodySlot) => _participatingColliders[bodySlot];
    private readonly Dictionary<GpuColliderId, int> _colliderSlots = new(32);
    private readonly Dictionary<GpuColliderId, int> _colliderOffsets = new(32);
    private readonly Dictionary<GpuMaterialId, int> _materialSlots = new(32);
    private readonly Dictionary<GpuMaterialId, int> _materialOffsets = new(32);
    private readonly Dictionary<GpuSensorId, int> _sensorSlots = new(4);
    private readonly Dictionary<GpuSensorId, int> _sensorOffsets = new(4);
    private readonly Dictionary<GpuForceId, int> _guideSlots = new(4);
    private readonly Dictionary<GpuForceId, int> _guideOffsets = new(4);
    private readonly Dictionary<GpuContactTriggerId, int> _triggerSlots = new(4);
    private readonly Dictionary<GpuContactTriggerId, int> _triggerOffsets = new(4);
    private readonly Dictionary<GpuContactWorkId, int> _contactWorkSlots = new(4);
    private readonly Dictionary<GpuContactWorkId, int> _contactWorkOffsets = new(4);
    private readonly Dictionary<ChamberRegionId, int> _chamberRegionSlots = new();
    private readonly Dictionary<ChamberRegionId, int> _chamberRegionOffsets = new();
    private readonly Dictionary<FiniteWorkActuatorId, int> _finiteWorkActuatorSlots = new();
    private readonly Dictionary<FiniteWorkActuatorId, int> _finiteWorkActuatorOffsets = new();
    private readonly Dictionary<EnergyStoreId, int> _energyStoreSlots = new(4);
    private readonly Dictionary<EnergyStoreId, int> _energyStoreOffsets = new(4);
    private readonly Dictionary<GpuOrientationSensorId, int> _orientationSensorSlots = new(4);
    private readonly Dictionary<GpuOrientationSensorId, int> _orientationSensorOffsets = new(4);
    private readonly Dictionary<ElectricalSourceId, int> _electricalSourceSlots = new(4);
    private readonly Dictionary<ElectricalSourceId, int> _electricalSourceOffsets = new(4);
    private readonly Dictionary<ulong, int> _prismaticSlots = new(4);
    private readonly Dictionary<ulong, int> _prismaticOffsets = new(4);
    private readonly Dictionary<ulong, int> _revoluteSlots = new(4);
    private readonly Dictionary<ulong, int> _revoluteOffsets = new(4);
    private readonly Dictionary<ulong, int> _compliantSurfaceSlots = new(4);
    private readonly Dictionary<ulong, int> _compliantSurfaceOffsets = new(4);
    private readonly Dictionary<ulong, int> _mechanicalTransmissionSlots = new(4);
    private readonly Dictionary<ulong, int> _mechanicalTransmissionOffsets = new(4);

    public IReadOnlyDictionary<GpuBodyId, int> BodySlots => _bodySlots;
    public IReadOnlyDictionary<GpuBodyId, int> BodyOffsets => _bodyOffsets;
    public IReadOnlyDictionary<GpuColliderId, int> ColliderSlots => _colliderSlots;
    public IReadOnlyDictionary<GpuColliderId, int> ColliderOffsets => _colliderOffsets;
    public IReadOnlyDictionary<GpuMaterialId, int> MaterialSlots => _materialSlots;
    public IReadOnlyDictionary<GpuMaterialId, int> MaterialOffsets => _materialOffsets;
    public IReadOnlyDictionary<GpuSensorId, int> SensorSlots => _sensorSlots;
    public IReadOnlyDictionary<GpuSensorId, int> SensorOffsets => _sensorOffsets;
    public IReadOnlyDictionary<GpuForceId, int> GuideSlots => _guideSlots;
    public IReadOnlyDictionary<GpuForceId, int> GuideOffsets => _guideOffsets;
    public IReadOnlyDictionary<GpuContactTriggerId, int> TriggerSlots => _triggerSlots;
    public IReadOnlyDictionary<GpuContactTriggerId, int> TriggerOffsets => _triggerOffsets;
    public IReadOnlyDictionary<GpuContactWorkId, int> ContactWorkSlots => _contactWorkSlots;
    public IReadOnlyDictionary<GpuContactWorkId, int> ContactWorkOffsets => _contactWorkOffsets;
    public IReadOnlyDictionary<EnergyStoreId, int> EnergyStoreSlots => _energyStoreSlots;
    public IReadOnlyDictionary<EnergyStoreId, int> EnergyStoreOffsets => _energyStoreOffsets;
    public IReadOnlyDictionary<GpuOrientationSensorId, int> OrientationSensorSlots => _orientationSensorSlots;
    public IReadOnlyDictionary<GpuOrientationSensorId, int> OrientationSensorOffsets => _orientationSensorOffsets;
    public IReadOnlyDictionary<ElectricalSourceId, int> ElectricalSourceSlots => _electricalSourceSlots;
    public IReadOnlyDictionary<ElectricalSourceId, int> ElectricalSourceOffsets => _electricalSourceOffsets;
    public IReadOnlyDictionary<ulong, int> PrismaticSlots => _prismaticSlots;
    public IReadOnlyDictionary<ulong, int> PrismaticOffsets => _prismaticOffsets;
    public IReadOnlyDictionary<ulong, int> RevoluteSlots => _revoluteSlots;
    public IReadOnlyDictionary<ulong, int> RevoluteOffsets => _revoluteOffsets;
    public IReadOnlyDictionary<ulong, int> CompliantSurfaceSlots => _compliantSurfaceSlots;
    public IReadOnlyDictionary<ulong, int> CompliantSurfaceOffsets => _compliantSurfaceOffsets;
    public IReadOnlyDictionary<ulong, int> MechanicalTransmissionSlots => _mechanicalTransmissionSlots;
    public IReadOnlyDictionary<ulong, int> MechanicalTransmissionOffsets => _mechanicalTransmissionOffsets;

    public int GetBodySlot(GpuBodyId id) => _bodySlots[id];
    public int GetBodyOffset(GpuBodyId id) => _bodyOffsets[id];
    public int GetColliderSlot(GpuColliderId id) => _colliderSlots[id];
    public int GetColliderOffset(GpuColliderId id) => _colliderOffsets[id];
    public int GetMaterialSlot(GpuMaterialId id) => _materialSlots[id];
    public int GetMaterialOffset(GpuMaterialId id) => _materialOffsets[id];
    public int GetSensorSlot(GpuSensorId id) => _sensorSlots[id];
    public int GetSensorOffset(GpuSensorId id) => _sensorOffsets[id];
    public int GetGuideSlot(GpuForceId id) => _guideSlots[id];
    public int GetGuideOffset(GpuForceId id) => _guideOffsets[id];
    public int GetTriggerSlot(GpuContactTriggerId id) => _triggerSlots[id];
    public int GetTriggerOffset(GpuContactTriggerId id) => _triggerOffsets[id];
    public int GetContactWorkSlot(GpuContactWorkId id) => _contactWorkSlots[id];
    public int GetContactWorkOffset(GpuContactWorkId id) => _contactWorkOffsets[id];
    public int GetChamberRegionSlot(ChamberRegionId id) => _chamberRegionSlots[id];
    public int GetChamberRegionOffset(ChamberRegionId id) => _chamberRegionOffsets[id];
    public int GetFiniteWorkActuatorSlot(FiniteWorkActuatorId id) => _finiteWorkActuatorSlots[id];
    public int GetFiniteWorkActuatorOffset(FiniteWorkActuatorId id) => _finiteWorkActuatorOffsets[id];
    public int GetEnergyStoreSlot(EnergyStoreId id) => _energyStoreSlots[id];
    public int GetEnergyStoreOffset(EnergyStoreId id) => _energyStoreOffsets[id];
    public int GetOrientationSensorSlot(GpuOrientationSensorId id) => _orientationSensorSlots[id];
    public int GetOrientationSensorOffset(GpuOrientationSensorId id) => _orientationSensorOffsets[id];
    public int GetElectricalSourceSlot(ElectricalSourceId id) => _electricalSourceSlots[id];
    public int GetElectricalSourceOffset(ElectricalSourceId id) => _electricalSourceOffsets[id];
    public int GetPrismaticSlot(ulong id) => _prismaticSlots[id];
    public int GetPrismaticOffset(ulong id) => _prismaticOffsets[id];
    public int GetRevoluteSlot(ulong id) => _revoluteSlots[id];
    public int GetRevoluteOffset(ulong id) => _revoluteOffsets[id];
    public int GetCompliantSurfaceSlot(ulong id) => _compliantSurfaceSlots[id];
    public int GetCompliantSurfaceOffset(ulong id) => _compliantSurfaceOffsets[id];
    public int GetMechanicalTransmissionSlot(ulong id) => _mechanicalTransmissionSlots[id];
    public int GetMechanicalTransmissionOffset(ulong id) => _mechanicalTransmissionOffsets[id];

    public static CompiledMemoryLayout Build(
        PhysicsWorldLayout world,
        ReadOnlySpan<RigidBodyDeclaration> bodies,
        ReadOnlySpan<ColliderDeclaration> colliders,
        ReadOnlySpan<ContactMaterialDeclaration> materials,
        ReadOnlySpan<ResidenceSensorDeclaration> sensors,
        ReadOnlySpan<PlanarGuideDeclaration> guides,
        ReadOnlySpan<ContactTriggerDeclaration> triggers,
        ReadOnlySpan<ContactWorkDeclaration> contactWorks,
        ReadOnlySpan<OrientationSensorDeclaration> orientationSensors,
        ReadOnlySpan<ElectricalSourceDeclaration> electricalSources,
        ReadOnlySpan<PrismaticConstraintDeclaration> prismatics,
        ReadOnlySpan<RevoluteConstraintDeclaration> revolutes,
        ReadOnlySpan<CompliantSurfaceDeclaration> compliantSurfaces,
        ReadOnlySpan<MechanicalTransmissionDeclaration> transmissions = default,
        ReadOnlySpan<EnergyStoreDeclaration> energyStores = default,
        ReadOnlySpan<ChamberRegionDeclaration> chamberRegions = default,
        ReadOnlySpan<FiniteWorkActuatorDeclaration> finiteWorkActuators = default,
        ReadOnlySpan<GasStoreDeclaration> gasStores = default,
        ReadOnlySpan<ContactIntegrityDeclaration> integrityObservers = default)
    {
        var layout = new CompiledMemoryLayout(bodies.Length);
        for (var i = 0; i < integrityObservers.Length; i++)
        {
            layout._integrityObserverSlots.Add(integrityObservers[i].Id, i);
            layout._integrityObserverOffsets.Add(integrityObservers[i].Id, world.IntegrityObserverOffset(i));
        }
        for (var i = 0; i < gasStores.Length; i++)
        {
            layout._gasStoreSlots.Add(gasStores[i].Id, i);
            layout._gasStoreOffsets.Add(gasStores[i].Id, world.GasStoreOffset(i));
        }
        for (var i = 0; i < chamberRegions.Length; i++)
        {
            layout._chamberRegionSlots.Add(chamberRegions[i].Id, i);
            layout._chamberRegionOffsets.Add(chamberRegions[i].Id, world.ChamberRegionOffset(i));
        }
        for (var i = 0; i < finiteWorkActuators.Length; i++)
        {
            layout._finiteWorkActuatorSlots.Add(finiteWorkActuators[i].Id, i);
            layout._finiteWorkActuatorOffsets.Add(finiteWorkActuators[i].Id, world.FiniteWorkActuatorOffset(i));
        }
        for (var i = 0; i < energyStores.Length; i++)
        {
            layout._energyStoreSlots.Add(energyStores[i].Id, i);
            layout._energyStoreOffsets.Add(energyStores[i].Id, world.EnergyStoreOffset(i));
        }
        for (var i = 0; i < bodies.Length; i++)
        {
            var id = bodies[i].Id;
            layout._bodySlots[id] = i;
            layout._bodyOffsets[id] = world.BodyOffset(i);
        }
        for (var i = 0; i < colliders.Length; i++)
        {
            var collider = colliders[i];
            layout._colliderSlots[collider.Id] = i;
            layout._colliderOffsets[collider.Id] = world.ColliderOffset(i);
            layout._participatingColliders[layout._bodySlots[collider.Body]] |= collider.Participation == CollisionParticipation.Enabled;
        }
        for (var i = 0; i < materials.Length; i++)
        {
            var id = materials[i].Id;
            layout._materialSlots[id] = i;
            layout._materialOffsets[id] = world.MaterialOffset(i);
        }
        for (var i = 0; i < sensors.Length; i++)
        {
            var id = sensors[i].Id;
            layout._sensorSlots[id] = i;
            layout._sensorOffsets[id] = world.SensorOffset(i);
        }
        for (var i = 0; i < guides.Length; i++)
        {
            var id = guides[i].Id;
            layout._guideSlots[id] = i;
            layout._guideOffsets[id] = world.GuideOffset(i);
        }
        for (var i = 0; i < triggers.Length; i++)
        {
            var id = triggers[i].Id;
            layout._triggerSlots[id] = i;
            layout._triggerOffsets[id] = world.TriggerOffset(i);
        }
        for (var i = 0; i < contactWorks.Length; i++)
        {
            var id = contactWorks[i].Id;
            layout._contactWorkSlots[id] = i;
            layout._contactWorkOffsets[id] = world.ContactWorkOffset(i);
        }
        for (var i = 0; i < orientationSensors.Length; i++)
        {
            var id = orientationSensors[i].Id;
            layout._orientationSensorSlots[id] = i;
            layout._orientationSensorOffsets[id] = world.OrientationSensorOffset(i);
        }
        for (var i = 0; i < electricalSources.Length; i++)
        {
            var id = electricalSources[i].Id;
            layout._electricalSourceSlots[id] = i;
            layout._electricalSourceOffsets[id] = world.ElectricalSourceOffset(i);
        }
        for (var i = 0; i < prismatics.Length; i++)
        {
            var id = prismatics[i].Id.Value;
            layout._prismaticSlots[id] = i;
            layout._prismaticOffsets[id] = world.PrismaticOffset(i);
        }
        for (var i = 0; i < revolutes.Length; i++)
        {
            var id = revolutes[i].Id.Value;
            layout._revoluteSlots[id] = i;
            layout._revoluteOffsets[id] = world.RevoluteOffset(i);
        }
        for (var i = 0; i < compliantSurfaces.Length; i++)
        {
            var id = compliantSurfaces[i].Id.Value;
            layout._compliantSurfaceSlots[id] = i;
            layout._compliantSurfaceOffsets[id] = world.CompliantSurfaceOffset(i);
        }
        for (var i = 0; i < transmissions.Length; i++)
        {
            var id = transmissions[i].Id.Value;
            layout._mechanicalTransmissionSlots[id] = i;
            layout._mechanicalTransmissionOffsets[id] = world.MechanicalTransmissionOffset(i);
        }
        return layout;
    }
}
