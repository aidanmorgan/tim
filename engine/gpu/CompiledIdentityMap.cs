using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Abstractions.Electrical;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CuriousContraptions.Gpu;

public sealed record CompiledSliderIdentities(GpuBodyId Body, GpuMaterialId Material,
    ImmutableArray<GpuColliderId> Colliders, PrismaticConstraintId Joint);
public sealed record CompiledHingeIdentities(GpuBodyId Body, GpuMaterialId Material,
    ImmutableArray<GpuColliderId> Colliders, RevoluteConstraintId Joint);
public readonly record struct CompiledSignalIdentities(ActivationNodeId Node, GpuContactTriggerId Trigger,
    GpuOrientationSensorId Orientation, GpuContactLoadSensorId ContactLoad, GpuPassageSensorId Passage);
public readonly record struct CompiledSupplyIdentities(SupplyNodeId Node, ElectricalSourceId Source);
public sealed record CompiledPartIdentities(GpuMaterialId Material, ImmutableArray<GpuColliderId> Colliders,
    ImmutableArray<CompiledSliderIdentities> Sliders, ImmutableDictionary<SignalNodeId, CompiledSignalIdentities> Signals,
    ImmutableDictionary<LocalSupplyNodeId, CompiledSupplyIdentities> Supply, ImmutableDictionary<LocalContactWorkId, GpuContactWorkId> Works,
    ImmutableDictionary<LocalResidenceSensorId, GpuSensorId> ResidenceSensors,
    ImmutableDictionary<LocalPlanarGuideId, GpuForceId> PlanarGuides,
    ImmutableArray<CompiledHingeIdentities> Hinges,
    CompliantSurfaceId CompliantSurface, ImmutableArray<DrivenSurfaceId> DrivenSurfaces,
    ImmutableDictionary<PortId, RopeGuideId> Guides,
    ImmutableDictionary<LocalMechanicalTransmissionId, MechanicalTransmissionId> Transmissions,
    ImmutableDictionary<LocalPrismaticRetentionId, PrismaticRetentionId> Retentions,
    ImmutableDictionary<LocalEnergyStoreId, EnergyStoreId> EnergyStores,
    ImmutableDictionary<LocalChamberRegionId, ChamberRegionId> ChamberRegions,
    ImmutableDictionary<LocalFiniteWorkActuatorId, FiniteWorkActuatorId> FiniteWorkActuators,
    ImmutableDictionary<LocalGasStoreId, GasStoreId> GasStores,
    ImmutableDictionary<LocalIntegrityObservationId, IntegrityObservationId> IntegrityObservers,
    ImmutableDictionary<LocalAirflowSourceId, AirflowSourceId> AirflowSources,
    ImmutableDictionary<LocalAirflowReceiverId, AirflowReceiverId> AirflowReceivers,
    ImmutableDictionary<LocalRotaryAirflowCaptureId, RotaryAirflowCaptureId> RotaryAirflowCaptures,
    ImmutableDictionary<LocalCoordinateTravelId, CoordinateTravelId> CoordinateTravelObservers,
    ImmutableDictionary<LocalContactTouchId, ContactTouchId> ContactTouches);

/// <summary>One immutable scene-sized allocation shared by every consumer of an authored instance collection.</summary>
public sealed class CompiledIdentityMap
{
    private readonly ImmutableDictionary<GpuBodyId, CompiledPartIdentities> _parts;
    private readonly ImmutableDictionary<GpuBodyId, TargetMask> _bodyClasses;
    private readonly ImmutableHashSet<GpuBodyId> _dynamicBodies;
    private readonly ImmutableDictionary<GpuBodyId, TargetSelector> _residenceTargets;
    /// <summary>The scene's interned target classes (D13), which every body's and selector's class mask reads.</summary>
    public TargetClassTable TargetClasses { get; }
    public GpuBodyId Plane { get; }
    public GpuMaterialId PlaneMaterial { get; }
    public GpuColliderId PlaneCollider { get; }
    public ulong NextIdentity { get; }
    public CompiledPartIdentities this[GpuBodyId owner] => _parts.TryGetValue(owner, out var rows) ? rows :
        throw new ArgumentException("Compiled identity owner is absent.");
    public GpuBodyId Body(GpuBodyId owner, PackageBodyIndex body)
    {
        var rows = this[owner];
        if (body.Value == 0) return owner;
        var index = body.Value - 1;
        if (index >= 0 && index < rows.Sliders.Length) return rows.Sliders[index].Body;
        index -= rows.Sliders.Length;
        if (index >= 0 && index < rows.Hinges.Length) return rows.Hinges[index].Body;
        throw new ArgumentException("Absent package body.");
    }
    public GpuColliderId Collider(GpuBodyId owner, PackageBodyIndex body, BodyColliderIndex collider)
    {
        var colliders = BodyColliders(owner, body);
        return collider.Value >= 0 && collider.Value < colliders.Length ? colliders[collider.Value] :
            throw new ArgumentException("Absent package collider.");
    }

    /// <summary>Every collider of one package body, in its declaration order.</summary>
    public ImmutableArray<GpuColliderId> BodyColliders(GpuBodyId owner, PackageBodyIndex body)
    {
        var rows = this[owner];
        var index = body.Value - 1;
        return body.Value == 0 ? rows.Colliders :
            index >= 0 && index < rows.Sliders.Length ? rows.Sliders[index].Colliders :
            index >= rows.Sliders.Length && index - rows.Sliders.Length < rows.Hinges.Length ? rows.Hinges[index - rows.Sliders.Length].Colliders :
            throw new ArgumentException("Absent package body.");
    }
    public bool TrySignal(GpuBodyId owner, SignalNodeId local, out ActivationNodeId node)
    {
        if (_parts.TryGetValue(owner, out var part) && part.Signals.TryGetValue(local, out var signal))
        {
            node = signal.Node;
            return true;
        }
        node = default;
        return false;
    }

    public bool TryIntegrity(IntegrityGoalSelector selector, out IntegrityObservationId observation)
    {
        observation = default;
        return _parts.TryGetValue(selector.Owner, out var rows) &&
            rows.IntegrityObservers.TryGetValue(selector.Observation, out observation);
    }

    /// <summary>The class mask of an authored instance's own body (D13): empty for a body that declares no class.</summary>
    public TargetMask BodyClasses(GpuBodyId body) => _bodyClasses.TryGetValue(body, out var mask) ? mask : TargetMask.Empty;

    /// <summary>The residence sensor a Captured goal on <paramref name="owner"/> observes for <paramref name="target"/>: the owner's
    /// one sensor, when its selector admits the target.</summary>
    public bool TryCapture(GpuBodyId owner, GpuBodyId target, GpuBodyId interactionTarget, out GpuSensorId sensor)
    {
        sensor = default;
        return MatchesTarget(owner, target, interactionTarget) && TryCaptureIdentity(owner, out sensor);
    }

    /// <summary>The owner's residence sensor when it declares exactly one (D11): a goal names no sensor, so an owner with several is
    /// ambiguous and has none here (<see cref="AdmissionRefusal.AmbiguousCaptureSensor"/>), and no sensor is ever chosen by order.</summary>
    internal bool TryCaptureIdentity(GpuBodyId owner, out GpuSensorId sensor)
    {
        sensor = default;
        if (!_parts.TryGetValue(owner, out var rows) || rows.ResidenceSensors.Count != 1) return false;
        foreach (var only in rows.ResidenceSensors.Values) sensor = only;
        return true;
    }

    /// <summary>How many residence sensors <paramref name="owner"/> declares: none for an absent owner.</summary>
    public int ResidenceSensorCount(GpuBodyId owner) => _parts.TryGetValue(owner, out var rows) ? rows.ResidenceSensors.Count : 0;

    private bool MatchesTarget(GpuBodyId owner, GpuBodyId target, GpuBodyId interactionTarget) =>
        _dynamicBodies.Contains(target) && _residenceTargets.TryGetValue(owner, out var selector) &&
        WorkshopPhysicsCompiler.TryResolveTarget(selector, interactionTarget, TargetClasses, out var targets) &&
        (!BodyTargets.Named(targets.Kind) || _parts.ContainsKey(target)) &&
        targets.Contains(target, BodyClasses(target));

    public CompiledIdentityMap(IReadOnlyList<IWorkshopInstance> instances, IReadOnlyDictionary<PartId, CuriousContraptions.Bundle.BundleEntry> entries)
    {
        var authored = new HashSet<GpuBodyId>(16);
        var next = 1UL;
        foreach (var instance in instances)
        {
            if (instance.Id.Value == 0 || !authored.Add(instance.Id)) throw new ArgumentException("Duplicate or absent authored identity.");
            next = Math.Max(next, checked(instance.Id.Value + 1));
        }
        ulong Allocate() { var value = next; next = checked(next + 1); return value; }
        ImmutableArray<GpuColliderId> Colliders(int count)
        {
            var result = ImmutableArray.CreateBuilder<GpuColliderId>(count);
            for (var i = 0; i < count; i++) result.Add(new(Allocate()));
            return result.MoveToImmutable();
        }
        Plane = new(Allocate()); PlaneMaterial = new(Allocate()); PlaneCollider = new(Allocate());
        TargetClasses = new(instances.SelectMany(instance => entries[instance.PartId].Mechanical?.TargetClasses ?? []));
        _bodyClasses = instances
            .Select(instance => (instance.Id, Mask: TargetClasses.Mask(entries[instance.PartId].Mechanical?.TargetClasses)))
            .Where(row => !row.Mask.IsEmpty)
            .ToImmutableDictionary(row => row.Id, row => row.Mask);
        var nextGuide = 1UL;
        var parts = ImmutableDictionary.CreateBuilder<GpuBodyId, CompiledPartIdentities>();
        var dynamicBodies = ImmutableHashSet.CreateBuilder<GpuBodyId>();
        var residenceTargets = ImmutableDictionary.CreateBuilder<GpuBodyId, TargetSelector>();
        foreach (var instance in instances.OrderBy(instance => instance.Id.Value))
        {
            var entry = entries[instance.PartId];
            parts.Add(instance.Id, AllocatePart(instance, entry, dynamicBodies, residenceTargets, Allocate, Colliders, ref nextGuide));
        }
        _parts = parts.ToImmutable();
        _dynamicBodies = dynamicBodies.ToImmutable();
        _residenceTargets = residenceTargets.ToImmutable();
        NextIdentity = next;
    }

    private static CompiledPartIdentities AllocatePart(
        IWorkshopInstance instance,
        CuriousContraptions.Bundle.BundleEntry entry,
        ImmutableHashSet<GpuBodyId>.Builder dynamicBodies,
        ImmutableDictionary<GpuBodyId, TargetSelector>.Builder residenceTargets,
        Func<ulong> Allocate,
        Func<int, ImmutableArray<GpuColliderId>> Colliders,
        ref ulong nextGuide)
    {
        var material = new GpuMaterialId(Allocate());
        var colliders = Colliders(entry.Colliders.Count);
        var (sliders, hinges) = AllocateChildren(entry, Allocate, Colliders);
        if (entry.Mechanical?.KinematicMode == KinematicMode.Dynamic)
            dynamicBodies.Add(instance.Id);
        foreach (var s in sliders) dynamicBodies.Add(s.Body);
        foreach (var h in hinges) dynamicBodies.Add(h.Body);
        if (entry.Mechanical?.ResidenceSensors is [var only])
            residenceTargets.Add(instance.Id, only.Target);

        var signals = AllocateSignals(entry, Allocate);
        var supply = AllocateSupply(entry, Allocate);
        var work = ImmutableDictionary.CreateBuilder<LocalContactWorkId, GpuContactWorkId>();
        foreach (var declaredWork in entry.Mechanical?.ContactWorks ?? []) work.Add(declaredWork.Id, new(Allocate()));
        var sensors = ImmutableDictionary.CreateBuilder<LocalResidenceSensorId, GpuSensorId>();
        foreach (var sensor in (entry.Mechanical?.ResidenceSensors ?? []).OrderBy(s => s.Id.Value)) sensors.Add(sensor.Id, new(Allocate()));
        var planarGuides = ImmutableDictionary.CreateBuilder<LocalPlanarGuideId, GpuForceId>();
        foreach (var guide in (entry.Mechanical?.PlanarGuides ?? []).OrderBy(g => g.Id.Value)) planarGuides.Add(guide.Id, new(Allocate()));
        var compliant = entry.Mechanical?.CompliantSurface is not null ? new CompliantSurfaceId(Allocate()) : default;
        var surfaces = ImmutableArray.CreateBuilder<DrivenSurfaceId>();
        foreach (var surface in entry.Mechanical?.DrivenSurfaces ?? []) surfaces.Add(new(Allocate()));
        var guides = ImmutableDictionary.CreateBuilder<PortId, RopeGuideId>();
        foreach (var port in entry.Ports.Where(port => port.AttachmentRole == RopeAttachmentRole.Guide).OrderBy(port => port.Id))
            guides.Add(port.Id, new(nextGuide++));
        var capabilities = AllocateMechanicalCapabilities(entry, Allocate);
        var gas = AllocateGasCapabilities(entry, Allocate);
        var airflow = AllocateAirflowCapabilities(entry, Allocate);
        return new(material, colliders, sliders, signals, supply, work.ToImmutable(),
            sensors.ToImmutable(), planarGuides.ToImmutable(), hinges, compliant, surfaces.ToImmutable(), guides.ToImmutable(), capabilities.Transmissions, capabilities.Retentions, capabilities.Stores, capabilities.Regions, capabilities.Actuators, gas.Stores, gas.Observers, airflow.Sources, airflow.AirflowTargets, airflow.Captures,
            AllocateCoordinateTravel(entry, Allocate), AllocateContactTouches(entry, Allocate));
    }

    private static ImmutableDictionary<LocalCoordinateTravelId, CoordinateTravelId> AllocateCoordinateTravel(
        CuriousContraptions.Bundle.BundleEntry entry, Func<ulong> allocate)
    {
        var observers = ImmutableDictionary.CreateBuilder<LocalCoordinateTravelId, CoordinateTravelId>();
        foreach (var observer in (entry.Mechanical?.CoordinateTravelObservers ?? []).OrderBy(o => o.Id.Value))
            observers.Add(observer.Id, new(allocate()));
        return observers.ToImmutable();
    }

    private static ImmutableDictionary<LocalContactTouchId, ContactTouchId> AllocateContactTouches(
        CuriousContraptions.Bundle.BundleEntry entry, Func<ulong> allocate)
    {
        var touches = ImmutableDictionary.CreateBuilder<LocalContactTouchId, ContactTouchId>();
        foreach (var touch in (entry.Mechanical?.ContactTouches ?? []).OrderBy(t => t.Id.Value))
            touches.Add(touch.Id, new(allocate()));
        return touches.ToImmutable();
    }

    private static (ImmutableDictionary<LocalAirflowSourceId, AirflowSourceId> Sources,
        ImmutableDictionary<LocalAirflowReceiverId, AirflowReceiverId> AirflowTargets,
        ImmutableDictionary<LocalRotaryAirflowCaptureId, RotaryAirflowCaptureId> Captures)
        AllocateAirflowCapabilities(CuriousContraptions.Bundle.BundleEntry entry, Func<ulong> allocate)
    {
        var sources = ImmutableDictionary.CreateBuilder<LocalAirflowSourceId, AirflowSourceId>();
        foreach (var source in (entry.Mechanical?.AirflowSources ?? []).OrderBy(s => s.Id.Value))
            sources.Add(source.Id, new(allocate()));
        var airflowTargets = ImmutableDictionary.CreateBuilder<LocalAirflowReceiverId, AirflowReceiverId>();
        foreach (var receiver in (entry.Mechanical?.AirflowReceivers ?? []).OrderBy(r => r.Id.Value))
            airflowTargets.Add(receiver.Id, new(allocate()));
        var captures = ImmutableDictionary.CreateBuilder<LocalRotaryAirflowCaptureId, RotaryAirflowCaptureId>();
        foreach (var capture in (entry.Mechanical?.RotaryAirflowCaptures ?? []).OrderBy(c => c.Id.Value))
            captures.Add(capture.Id, new(allocate()));
        return (sources.ToImmutable(), airflowTargets.ToImmutable(), captures.ToImmutable());
    }

    private static (ImmutableDictionary<LocalGasStoreId, GasStoreId> Stores,
        ImmutableDictionary<LocalIntegrityObservationId, IntegrityObservationId> Observers)
        AllocateGasCapabilities(CuriousContraptions.Bundle.BundleEntry entry, Func<ulong> allocate)
    {
        var stores = ImmutableDictionary.CreateBuilder<LocalGasStoreId, GasStoreId>();
        foreach (var store in (entry.Mechanical?.GasStores ?? []).OrderBy(s => s.Id.Value))
            stores.Add(store.Id, new(allocate()));
        var observers = ImmutableDictionary.CreateBuilder<LocalIntegrityObservationId, IntegrityObservationId>();
        foreach (var observer in (entry.Mechanical?.IntegrityObservers ?? []).OrderBy(s => s.Id.Value))
            observers.Add(observer.Id, new(allocate()));
        return (stores.ToImmutable(), observers.ToImmutable());
    }

    private static (
        ImmutableDictionary<LocalMechanicalTransmissionId, MechanicalTransmissionId> Transmissions,
        ImmutableDictionary<LocalPrismaticRetentionId, PrismaticRetentionId> Retentions,
        ImmutableDictionary<LocalEnergyStoreId, EnergyStoreId> Stores,
        ImmutableDictionary<LocalChamberRegionId, ChamberRegionId> Regions,
        ImmutableDictionary<LocalFiniteWorkActuatorId, FiniteWorkActuatorId> Actuators)
        AllocateMechanicalCapabilities(CuriousContraptions.Bundle.BundleEntry entry, Func<ulong> Allocate)
    {
        var transmissions = ImmutableDictionary.CreateBuilder<LocalMechanicalTransmissionId, MechanicalTransmissionId>();
        foreach (var transmission in entry.Mechanical?.Transmissions ?? [])
            transmissions.Add(transmission.Id, new(Allocate()));
        var retentions = ImmutableDictionary.CreateBuilder<LocalPrismaticRetentionId, PrismaticRetentionId>();
        foreach (var retention in entry.Mechanical?.Retentions ?? [])
            retentions.Add(retention.Id, new(Allocate()));
        var stores = ImmutableDictionary.CreateBuilder<LocalEnergyStoreId, EnergyStoreId>();
        foreach (var store in entry.Mechanical?.EnergyStores ?? []) stores.Add(store.Id, new(Allocate()));
        var regions = ImmutableDictionary.CreateBuilder<LocalChamberRegionId, ChamberRegionId>();
        foreach (var region in entry.Mechanical?.ChamberRegions ?? []) regions.Add(region.Id, new(Allocate()));
        var actuators = ImmutableDictionary.CreateBuilder<LocalFiniteWorkActuatorId, FiniteWorkActuatorId>();
        foreach (var actuator in entry.Mechanical?.FiniteWorkActuators ?? []) actuators.Add(actuator.Id, new(Allocate()));
        return (transmissions.ToImmutable(), retentions.ToImmutable(), stores.ToImmutable(), regions.ToImmutable(), actuators.ToImmutable());
    }

    private static ImmutableDictionary<LocalSupplyNodeId, CompiledSupplyIdentities> AllocateSupply(
        CuriousContraptions.Bundle.BundleEntry entry, Func<ulong> Allocate)
    {
        var supply = ImmutableDictionary.CreateBuilder<LocalSupplyNodeId, CompiledSupplyIdentities>();
        // A source node also gets a source identity; a store node names its owner's energy store, which has its own identity.
        foreach (var node in (entry.Electrical?.SupplyGraph.Nodes ?? []).OrderBy(node => node.Id))
            supply.Add(node.Id, new(new(Allocate()), node is SupplySourceDescriptor ? new(Allocate()) : default));
        return supply.ToImmutable();
    }

    private static (ImmutableArray<CompiledSliderIdentities>, ImmutableArray<CompiledHingeIdentities>) AllocateChildren(
        CuriousContraptions.Bundle.BundleEntry entry, Func<ulong> Allocate, Func<int, ImmutableArray<GpuColliderId>> Colliders)
    {
        // One baked collider list per moving body, in package body order: sliders, then hinges.
        var moving = entry.Mechanical?.MovingBodyColliders ?? [];
        var sliderCount = entry.Mechanical?.Sliders.Count ?? 0;
        var sliders = ImmutableArray.CreateBuilder<CompiledSliderIdentities>(4);
        for (var i = 0; i < sliderCount; i++)
        {
            var body = new GpuBodyId(Allocate());
            sliders.Add(new(body, new(Allocate()), Colliders(moving[i].Count), new(Allocate())));
        }
        var hinges = ImmutableArray.CreateBuilder<CompiledHingeIdentities>(4);
        for (var i = 0; i < (entry.Mechanical?.Hinges.Count ?? 0); i++)
        {
            var body = new GpuBodyId(Allocate());
            hinges.Add(new(body, new(Allocate()), Colliders(moving[sliderCount + i].Count), new(Allocate())));
        }
        return (sliders.ToImmutable(), hinges.ToImmutable());
    }

    private static ImmutableDictionary<SignalNodeId, CompiledSignalIdentities> AllocateSignals(
        CuriousContraptions.Bundle.BundleEntry entry, Func<ulong> Allocate)
    {
        var signals = ImmutableDictionary.CreateBuilder<SignalNodeId, CompiledSignalIdentities>();
        foreach (var signal in (entry.Signal?.Nodes ?? []).OrderBy(node => node.Id))
        {
            var id = new ActivationNodeId(Allocate());
            if (!signal.TryGetKind(out var kind) || !SignalDescriptorRoute.TryGet(kind, out var route))
                throw new ArgumentException("Unsupported signal operation.");
            signals.Add(signal.Id, new(id,
                route.Sensor == ActivationSensor.Contact ? new(Allocate()) : default,
                route.Sensor == ActivationSensor.Orientation ? new(Allocate()) : default,
                route.Sensor == ActivationSensor.ContactLoad ? new(Allocate()) : default,
                route.Sensor == ActivationSensor.Passage ? new(Allocate()) : default));
        }
        return signals.ToImmutable();
    }

}
