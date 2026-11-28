using CuriousContraptions.Abstractions.Signal;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Gpu;

/// <summary>The complete runtime installation. No authored instance, package identity or bundle is retained.</summary>
public sealed class WorkshopCompiledScene : ICompiledScene
{
    public CompiledSceneId Identity { get; }
    public ConstructionRevision Revision { get; }
    public WorkshopCadenceSettings Settings { get; }
    public IPhysicsSceneDeclaration Physics { get; }
    private readonly PackageBodyMembership _membership;
    public IActivationProgram Activation { get; }
    public ImmutableArray<CompiledPresentationTrack> Presentation { get; }
    public ImmutableArray<CompiledMechanicalLink> MechanicalLinks { get; }
    public ImmutableArray<GpuBodyId> Owners { get; }
    /// <summary>The run-control table: one row per declared RunControl parameter of an unlocked instance, each naming the lane slot
    /// it drives while Running or Paused.</summary>
    public ImmutableArray<RunControlRow> RunControls { get; }

    public WorkshopCompiledScene(CompiledSceneId identity, ConstructionRevision revision, WorkshopCadenceSettings settings,
        IPhysicsSceneDeclaration physics, IActivationProgram activation, IEnumerable<CompiledPresentationTrack> presentation,
        IEnumerable<GpuBodyId> owners, IEnumerable<RunControlRow> runControls, IEnumerable<CompiledMechanicalLink>? mechanicalLinks = null)
    {
        Identity = identity; Revision = revision; Settings = settings;
        Physics = physics ?? throw new ArgumentNullException(nameof(physics));
        _membership = new PackageBodyMembership(Physics);
        Activation = activation ?? throw new ArgumentNullException(nameof(activation));
        Presentation = presentation.ToImmutableArray(); Owners = owners.ToImmutableArray();
        RunControls = runControls.ToImmutableArray();
        MechanicalLinks = mechanicalLinks?.ToImmutableArray() ?? [];
        MechanicalLinkValidation.Validate(MechanicalLinks, Physics, Presentation, _membership);
        Validate();
    }

    /// <summary>Resolves a canonical request against the installed declaration in worker refusal order.</summary>
    public WorkshopRejection AdmitRunControl(WorkshopRunControl control, out RunControlRow row)
    {
        foreach (var candidate in RunControls)
        {
            if (candidate.Id != control.Control) continue;
            row = candidate;
            if (row.Owner != control.Owner) return WorkshopRejection.ForeignRunControl;
            if (RunControlLanes.ValueKind(row.Lane) != control.Value.Kind) return WorkshopRejection.RunControlKindMismatch;
            // A request outside the declaration is refused without clamping.
            return RunControlLanes.WithinBounds(row, control.Value) ? WorkshopRejection.None : WorkshopRejection.RunControlOutOfRange;
        }
        row = default;
        return WorkshopRejection.UnknownRunControl;
    }

    public bool OwnsCapture(CapturePairKey pair)
    {
        foreach (var sensor in Physics.Sensors)
        {
            if (sensor.Id == pair.Policy)
            {
                foreach (var body in Physics.Bodies)
                {
                    if (body.Id == pair.Target &&
                        (sensor.Targets.Kind != BodyTargetKind.AllDynamic || body.Motion == RigidMotionKind.Dynamic) &&
                        sensor.Targets.Contains(body.Id, body.Payload))
                    {
                        return true;
                    }
                }
            }
        }
        return false;
    }

    public void Validate()
    {
        if (Identity.Value == 0 || Revision.Value == 0) throw new ArgumentException("Compiled scene identity is absent.");
        Settings.Validate();
        var owners = Owners.ToHashSet();
        if (owners.Count != Owners.Length || Owners.Any(owner => owner.Value == 0))
            throw new ArgumentException("Compiled scene ownership is invalid.");
        _membership.ValidateOwners(owners);
        ValidateTransmissionOwnership(owners);
        ValidateSupplyOwnership();
        ValidateDischargeOwnership();
        ValidateRunControls(owners);
        if (Activation.Substeps != Settings.PhysicalStepsPerCommit)
            throw new ArgumentException("Compiled activation cadence differs from physics.");
        if (Physics.SupplyGraph.Nodes.ToArray().Any(node => !owners.Contains(node.Owner)))
            throw new ArgumentException("Electrical owner is outside the installed scene.");
        var nodes = Activation.Nodes.ToArray();
        ValidateActivationReferences(owners, nodes);
        foreach (var source in Physics.AirflowSources)
            if (!owners.Contains(source.Owner) || source.Enable is { } enable &&
                !nodes.Any(node => node.Id == enable && node.Owner == source.Owner && node.Kind == ActivationNodeKind.StateLatch))
                throw new ArgumentException("Airflow enable must resolve to its owner's exact state latch.");
        ValidatePresentation(owners, nodes);
    }
    private void ValidateRunControls(HashSet<GpuBodyId> owners)
    {
        // Each row resolves: a unique nonzero id, an installed owner, a defined lane, at most one row per lane slot, a slot that exists
        // and belongs to the row's owner, and bounds its lane admits (zero on an enable lane).
        var ids = new HashSet<RunControlId>(RunControls.Length);
        var slots = new HashSet<(RunControlLane, int)>(RunControls.Length);
        foreach (var row in RunControls)
            if (row.Id.Value == 0 || !ids.Add(row.Id) || !owners.Contains(row.Owner) || !Enum.IsDefined(row.Lane) ||
                !slots.Add((row.Lane, row.LaneIndex)) || !RunControlLanes.Resolves(row, Physics) || !RunControlLanes.BoundsAdmitted(row))
                throw new ArgumentException("Compiled run-control table is invalid.");
    }

    private void ValidateActivationReferences(HashSet<GpuBodyId> owners, ActivationNodeDeclaration[] nodes)
    {
        var triggers = Physics.Triggers.ToArray();
        var orientations = Physics.OrientationSensors.ToArray();
        var loads = Physics.ContactLoadSensors.ToArray();
        var passages = Activation.PassageSensors.ToArray();
        var providers = Physics.SupplyGraph.Nodes.ToArray();
        if (passages.Any(sensor => !owners.Contains(sensor.Frame)) ||
            nodes.Any(node => InvalidPhysicalReference(node, triggers, orientations, loads, passages) ||
                node.PowerProvider.Value != 0 && !providers.Any(row => row.Id == node.PowerProvider && row.Kind is SupplyNodeKind.Source or SupplyNodeKind.Contact or SupplyNodeKind.LogicGate)))
            throw new ArgumentException("Compiled activation references a foreign capability.");
        foreach (var node in nodes)
            if (node.Kind == ActivationNodeKind.PhysicalRequest && !OwnsPhysicalRequest(node))
                throw new ArgumentException("Physical request names a foreign capability.");
        if (nodes.Any(node => !owners.Contains(node.Owner)))
            throw new ArgumentException("Activation owner is outside the installed scene.");
    }

    private bool OwnsPhysicalRequest(ActivationNodeDeclaration node)
    {
        if (node.RequestTarget.Kind == PhysicalRequestTargetKind.Retention)
        {
            foreach (var relation in Physics.Transmissions)
                if (relation.Retention == node.RequestTarget.Retention && relation.Owner == node.Owner) return true;
        }
        else if (node.RequestTarget.Kind == PhysicalRequestTargetKind.FiniteWorkActuator)
        {
            foreach (var actuator in Physics.FiniteWorkActuators)
                if (actuator.Id == node.RequestTarget.Actuator)
                    foreach (var region in Physics.ChamberRegions)
                        if (region.Id == actuator.Region && OwnsBody(node.Owner, region.Frame)) return true;
        }
        return false;
    }

    private bool OwnsBody(GpuBodyId owner, GpuBodyId body) => _membership.Owns(owner, body);

    private void ValidateTransmissionOwnership(HashSet<GpuBodyId> owners)
    {
        foreach (var transmission in Physics.Transmissions)
        {
            if (transmission.Owner == default) continue;
            if (!owners.Contains(transmission.Owner) || !OwnsBody(transmission.Owner, transmission.Owner) ||
                !OwnsJoint(transmission.Owner, transmission.Driving) || !OwnsJoint(transmission.Owner, transmission.Driven))
                throw new ArgumentException("Internal transmission names a foreign package target.");
        }
    }

    private bool OwnsJoint(GpuBodyId owner, ConstraintCoordinateReference coordinate)
    {
        if (coordinate.Kind == CoordinateKind.Revolute) return OwnsJoint(owner, coordinate.Revolute);
        foreach (var joint in Physics.Prismatics)
            if (joint.Id == coordinate.Prismatic) return OwnsBody(owner, joint.BodyB);
        return false;
    }

    private bool OwnsJoint(GpuBodyId owner, RevoluteConstraintId id)
    {
        foreach (var joint in Physics.Revolutes)
            if (joint.Id == id) return OwnsBody(owner, joint.BodyB);
        return false;
    }

    private void ValidateDischargeOwnership()
    {
        var stores = Physics.EnergyStores.ToArray().ToDictionary(store => store.Id);
        var regions = Physics.ChamberRegions.ToArray().ToDictionary(region => region.Id);
        foreach (var work in Physics.ContactWorks)
            if (_membership.Root(work.Owner) != _membership.Root(stores[work.Store].Owner))
                throw new ArgumentException("Contact discharge names a foreign package store.");
        foreach (var actuator in Physics.FiniteWorkActuators)
            if (_membership.Root(regions[actuator.Region].Frame) != _membership.Root(stores[actuator.Store].Owner))
                throw new ArgumentException("Finite-work actuator names a foreign package store.");
        foreach (var source in Physics.AirflowSources)
            if (source.Input.Kind == ContinuousWorkInputKind.Store &&
                _membership.Root(source.Owner) != _membership.Root(stores[source.Input.Store].Owner))
                throw new ArgumentException("Continuous work names a foreign package store.");
    }

    private void ValidateSupplyOwnership()
    {
        foreach (var node in Physics.SupplyGraph.Nodes)
        {
            foreach (var store in node.Storages.IsDefault ? [] : node.Storages)
                if (!Physics.EnergyStores.ToArray().Any(value => value.Id == store && OwnsBody(node.Owner, value.Owner)))
                    throw new ArgumentException("Supply consumer names a foreign package store.");
            if (node.Consumers.IsDefaultOrEmpty) continue;
            foreach (var consumer in node.Consumers)
            {
                var owned = consumer.Kind switch
                {
                    SupplyConsumerKind.PrismaticDrive => Physics.Prismatics.ToArray().Any(j => j.Id == consumer.PrismaticJoint && OwnsBody(node.Owner, j.BodyB)),
                    SupplyConsumerKind.RevoluteDrive => Physics.Revolutes.ToArray().Any(j => j.Id == consumer.RevoluteJoint && OwnsBody(node.Owner, j.BodyB)),
                    SupplyConsumerKind.MechanicalTransmission => Physics.Transmissions.ToArray().Any(t => t.Id == consumer.TransmissionId && t.Owner == node.Owner),
                    _ => false
                };
                if (!owned) throw new ArgumentException("Supply consumer names a foreign package target.");
            }
        }
    }

    private bool InvalidPhysicalReference(ActivationNodeDeclaration node, ContactTriggerDeclaration[] triggers,
        OrientationSensorDeclaration[] orientations, ContactLoadSensorDeclaration[] loads, PassageSensorDeclaration[] passages) =>
        node.Trigger.Value != 0 && !triggers.Any(row => row.Id == node.Trigger && OwnsBody(node.Owner, row.Owner)) ||
        node.Sensor.Value != 0 && !orientations.Any(row => row.Id == node.Sensor && OwnsBody(node.Owner, row.Body)) ||
        node.ContactLoad.Value != 0 && !loads.Any(row => row.Id == node.ContactLoad && OwnsBody(node.Owner, row.Frame)) ||
        node.Passage.Value != 0 && !passages.Any(row => row.Id == node.Passage && OwnsBody(node.Owner, row.Frame));

    private void ValidatePresentation(HashSet<GpuBodyId> owners, ActivationNodeDeclaration[] nodes)
    {
        var targets = new HashSet<AnimationTargetId>(16);
        var bindings = new HashSet<(GpuBodyId, int)>(16);
        foreach (var track in Presentation)
        {
            var d = track.Declaration;
            if (!owners.Contains(track.Owner) || track.Target.Value == 0 || !targets.Add(track.Target) ||
                track.Binding < 0 || !bindings.Add((track.Owner, track.Binding)) ||
                InvalidSignalBinding(track, nodes) || InvalidSupplyBinding(track) || InvalidPhysicalBinding(track) || InvalidTrackFields(track) ||
                InvalidBindingEvaluation(d) || InvalidBindingValues(d))
                throw new ArgumentException("Compiled presentation track is invalid.");
        }
    }

    private bool InvalidSupplyBinding(CompiledPresentationTrack track)
    {
        var sourceDriver = track.Declaration.Driver is PresentationDriver.CommittedSupply or PresentationDriver.CommittedCharge;
        if (sourceDriver != (track.Source.Value != 0)) return true;
        if (sourceDriver)
        {
            if (!Physics.Layout.ElectricalSourceSlots.TryGetValue(track.Source, out var slot)) return true;
            var source = Physics.Electrical.Sources[slot];
            if (source.Owner != track.Owner || source.Capacity.Value != track.SourceCapacity) return true;
        }
        if (!sourceDriver && track.SourceCapacity != 0f) return true;
        var socketDriver = track.Declaration.Driver == PresentationDriver.CommittedElectricalSocket;
        return socketDriver != (track.SupplyNode.Value != 0) || socketDriver &&
            !Physics.SupplyGraph.Nodes.ToArray().Any(node => node.Id == track.SupplyNode && node.Owner == track.Owner &&
                node.Kind == SupplyNodeKind.LogicGate);
    }

    private bool InvalidPhysicalBinding(CompiledPresentationTrack track) =>
        InvalidAirflowBinding(track) || InvalidGasBinding(track) || InvalidFiniteWorkBinding(track) || InvalidActuatorBinding(track) || InvalidMechanicalObservationBinding(track);

    private bool InvalidAirflowBinding(CompiledPresentationTrack track) =>
        (track.Declaration.Driver == PresentationDriver.CommittedFlowSpeed) != (track.Airflow.Value != 0) ||
        track.Airflow.Value != 0 && !Physics.AirflowSources.ToArray().Any(source => source.Id == track.Airflow && source.Owner == track.Owner);

    private bool InvalidGasBinding(CompiledPresentationTrack track)
    {
        var radius = track.Declaration.Driver == PresentationDriver.CommittedGasRadius;
        var broken = track.Declaration.Driver == PresentationDriver.Event && track.Declaration.Event == SimulationEventKind.IntegrityBroken;
        if (radius != (track.GasShape.Value != 0) || broken != (track.Integrity.Value != 0)) return true;
        if (radius && !Physics.GasShapes.ToArray().Any(shape => shape.Collider == track.GasShape &&
            Physics.GasStores.ToArray().Any(store => store.Id == shape.Store && OwnsBody(track.Owner, store.Body)))) return true;
        if (broken && !Physics.IntegrityObservers.ToArray().Any(observation => observation.Id == track.Integrity &&
            Physics.GasStores.ToArray().Any(store => store.Id == observation.Store && OwnsBody(track.Owner, store.Body)))) return true;
        return false;
    }

    private bool InvalidFiniteWorkBinding(CompiledPresentationTrack track)
    {
        var selectedWork = track.Declaration.Driver == PresentationDriver.CommittedFiniteWorkState ||
            track.Declaration.Driver == PresentationDriver.Event && track.Declaration.Event == SimulationEventKind.FiniteWorkReleased;
        var selectedStore = selectedWork || track.Declaration.Driver == PresentationDriver.CommittedStoredFraction;
        if (selectedWork != (track.FiniteWork.Value != 0) || selectedStore != (track.Store.Value != 0)) return true;
        if (selectedStore && !Physics.EnergyStores.ToArray().Any(store => store.Id == track.Store && OwnsBody(track.Owner, store.Owner))) return true;
        if (selectedWork && !Physics.FiniteWorkActuators.ToArray().Any(value => value.Id == track.FiniteWork && value.Store == track.Store &&
            Physics.EnergyStores.ToArray().Any(store => store.Id == value.Store && OwnsBody(track.Owner, store.Owner)))) return true;
        return false;
    }

    private bool InvalidActuatorBinding(CompiledPresentationTrack track)
    {
        var angleDriver = track.Declaration.Driver == PresentationDriver.CommittedRevoluteAngle;
        var actuatorDriver = angleDriver || track.Declaration.Driver is PresentationDriver.CommittedActuatorDrive or
            PresentationDriver.CommittedActuatorState or PresentationDriver.CommittedPrismaticPhase;
        if (actuatorDriver != track.Actuator.HasValue) return true;
        if (track.Actuator is { } actuator)
        {
            if (track.Declaration.Driver == PresentationDriver.CommittedPrismaticPhase && actuator.Kind != SupplyConsumerKind.PrismaticDrive) return true;
            if (angleDriver)
            {
                if (actuator.Kind != SupplyConsumerKind.RevoluteDrive || !Physics.Revolutes.ToArray().Any(joint =>
                    joint.Id == actuator.RevoluteJoint && OwnsBody(track.Owner, joint.BodyA))) return true;
            }
            else if (!Physics.SupplyGraph.Nodes.ToArray().Any(node =>
                node.Owner == track.Owner && !node.Consumers.IsDefault && node.Consumers.Contains(actuator))) return true;
        }
        return false;
    }

    private bool InvalidMechanicalObservationBinding(CompiledPresentationTrack track)
    {
        if (track.Declaration.Driver == PresentationDriver.CommittedSurfaceDeflection && !HasCompliantSurfaceFrame(track.Owner))
            return true;
        var guideDriver = track.Declaration.Driver == PresentationDriver.CommittedWheelAngle;
        if (guideDriver != (track.Guide.Value != 0) || (guideDriver &&
            !Physics.RopeGuides.ToArray().Any(guide => guide.Id == track.Guide && OwnsBody(track.Owner, guide.Body))))
            return true;
        var retentionDriver = track.Declaration.Driver == PresentationDriver.CommittedRetentionReleased;
        if (retentionDriver != (track.Retention.Value != 0) || retentionDriver &&
            !Physics.Transmissions.ToArray().Any(t => t.Retention == track.Retention && t.Owner == track.Owner)) return true;
        var transmissionDriver = track.Declaration.Driver is PresentationDriver.CommittedTransmissionClosure or PresentationDriver.CommittedTransmissionPhase;
        return transmissionDriver != (track.Transmission.Value != 0) || (transmissionDriver &&
            !Physics.Transmissions.ToArray().Any(t => t.Id == track.Transmission && t.Owner == track.Owner));
    }

    private bool HasCompliantSurfaceFrame(GpuBodyId frame)
    {
        foreach (var surface in Physics.CompliantSurfaces)
            if (surface.Body == frame) return true;
        return false;
    }

    private static bool InvalidSignalBinding(CompiledPresentationTrack track, ActivationNodeDeclaration[] nodes)
    {
        var d = track.Declaration;
        var signalSource = PresentationDriverRules.SignalSource(d.Driver, d.Event);
        return (signalSource != (track.Activation != default)) ||
                (track.Activation != default && (track.Activation.Owner != track.Owner || !nodes.Contains(track.Activation) ||
                    !SignalObservationRules.Supports(ActivationNetwork.Operation(track.Activation.Kind), track.Activation.ElapsedSignal, d.Driver, d.Event)));
    }

    private static bool InvalidTrackFields(CompiledPresentationTrack track)
    {
        var d = track.Declaration;
        return !float.IsFinite(track.SourceCapacity) || track.SourceCapacity < 0 ||
                !Enum.IsDefined(d.Property) || !Enum.IsDefined(d.Driver) || !Enum.IsDefined(d.Curve) ||
                !Enum.IsDefined(d.Overlap) || !Enum.IsDefined(d.Event) ||
                !Enum.IsDefined(d.EventMagnitude) || (d.Socket is { } socket && !Enum.IsDefined(socket));
    }

    private static bool InvalidBindingEvaluation(CompiledPresentationBinding d)
    {
        return (d.Driver == PresentationDriver.CommittedElectricalSocket) != d.Socket.HasValue ||
                (d.Socket is { } electricalSocket && electricalSocket is not (CuriousContraptions.Abstractions.Electrical.SupplyTerminal.FirstIn or CuriousContraptions.Abstractions.Electrical.SupplyTerminal.SecondIn or CuriousContraptions.Abstractions.Electrical.SupplyTerminal.PowerIn or CuriousContraptions.Abstractions.Electrical.SupplyTerminal.Output)) ||
                !PresentationDriverRules.Supports(d.Driver, d.Curve, d.Duration, d.Overlap) || !PresentationDriverRules.SupportsMapping(d.Driver, d.Mapping) ||
                (d.Curve == PresentationCurve.ExponentialFollow ? d.Response <= 0 : d.Response != 0) ||
                (d.Driver == PresentationDriver.Event) != (d.Event != SimulationEventKind.None) ||
                (d.Driver != PresentationDriver.Event && d.EventMagnitude != PresentationEventMagnitude.Any);
    }

    private static bool InvalidBindingValues(CompiledPresentationBinding d)
    {
        return !PresentationDriverRules.ValidPropertyValues(d) || PresentationDriverRules.Discrete3State(d.Driver) != d.StateValues.HasValue ||
                PresentationDriverRules.Discrete4State(d.Driver) != d.FourStateValues.HasValue ||
                (d.Driver == PresentationDriver.CommittedFiniteWorkState) != d.FiniteWorkValues.HasValue ||
                (d.FiniteWorkValues is { } work && !work.IsFinite()) ||
                !PresentationDriverRules.ValidImpulsePeak(d.Curve, d.ImpulsePeak) ||
                    !PresentationDriverRules.ValidImpulseChoices(d.Curve, d.ImpulseVisibility, d.ImpulseTiming) ||
                (d.Mapping == PresentationValueMapping.ClampToEndpoints && d.From > d.To) ||
                (d.Driver == PresentationDriver.CommittedPrismaticPhase) != d.PrismaticValues.HasValue ||
                (d.PrismaticValues is { } phases && !phases.IsFinite()) ||
                (d.StateValues is { } states && !states.IsFinite()) ||
                (d.FourStateValues is { } four && !four.IsFinite()) ||
                !float.IsFinite(d.From) || !float.IsFinite(d.To) || !float.IsFinite(d.Duration) || d.Duration < 0 ||
                !float.IsFinite(d.Threshold) || !float.IsFinite(d.Response) || d.Response < 0;
    }

}
