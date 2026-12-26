using CuriousContraptions.Abstractions.Signal;
using System;
using System.Collections.Generic;
using System.Collections.Frozen;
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
    public FrozenDictionary<GpuBodyId, RigidBodyDeclaration> Bodies { get; }
    public FrozenDictionary<RopeSpanId, RopeRouteId> SpanRoutes { get; }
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
        Bodies = Physics.Bodies.ToArray().ToFrozenDictionary(body => body.Id);
        SpanRoutes = Physics.TensileSpans.ToArray().ToFrozenDictionary(span => span.Id, span => span.Route);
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

    public bool OwnsCapture(CapturePairKey pair) => IPhysicsSceneDeclaration.CaptureFrame(Physics, pair).HasValue;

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
                !nodes.Any(node => node.Id == enable && node.Owner == source.Owner && node.Kind == ActivationNodeKind.Memory))
                throw new ArgumentException("Airflow enable must resolve to its owner's exact memory activation.");
        ValidatePresentation(owners, nodes);
    }
    private void ValidateRunControls(HashSet<GpuBodyId> owners)
    {
        // Each row resolves: a unique nonzero id, an installed owner, a defined lane, at most one row per lane slot, a slot that exists
        // and belongs to the row's owner, and bounds its lane admits (zero on an enable lane).
        var ids = new HashSet<RunControlId>(RunControls.Length);
        var slots = new HashSet<(RunControlLane, int)>(RunControls.Length);
        foreach (var row in RunControls)
            if (row.Id.Value == 0 || !ids.Add(row.Id) || !owners.Contains(row.Owner) || !ClosedSet.IsDefined(row.Lane) ||
                !slots.Add((row.Lane, row.LaneIndex)) || !RunControlLanes.Resolves(row, Physics) || !RunControlLanes.BoundsAdmitted(row))
                throw new ArgumentException("Compiled run-control table is invalid.");
    }

    private void ValidateActivationReferences(HashSet<GpuBodyId> owners, ActivationNodeDeclaration[] nodes)
    {
        var triggers = Physics.Triggers.ToArray();
        var orientations = Physics.OrientationSensors.ToArray();
        var passages = Physics.PassageSensors.ToArray();
        var supplies = Physics.SupplyGraph.Nodes.ToArray();
        // Physics owns the apertures and the network routes them: each aperture has exactly one passage node.
        if (passages.Any(sensor => !owners.Contains(sensor.Frame) || nodes.Count(node => node.Passage == sensor.Id) != 1) ||
            nodes.Any(node => InvalidPhysicalReference(node, triggers, orientations, passages) ||
                node.Supply.Value != 0 && !supplies.Any(row => row.Id == node.Supply && row.Owner == node.Owner)))
            throw new ArgumentException("Compiled activation references a foreign capability.");
        foreach (var node in nodes)
            if (node.Kind == ActivationNodeKind.PhysicalRequest && !OwnsPhysicalRequest(node))
                throw new ArgumentException("Physical request names a foreign capability.");
        if (nodes.Any(node => !owners.Contains(node.Owner)))
            throw new ArgumentException("Activation owner is outside the installed scene.");
    }

    private static readonly FrozenDictionary<PhysicalRequestTargetKind, Func<WorkshopCompiledScene, ActivationNodeDeclaration, bool>> RequestOwners =
        new Dictionary<PhysicalRequestTargetKind, Func<WorkshopCompiledScene, ActivationNodeDeclaration, bool>>
        {
            [PhysicalRequestTargetKind.Retention] = static (scene, node) => scene.OwnsRetentionRequest(node.Owner, node.RequestTarget.Retention),
            [PhysicalRequestTargetKind.FiniteWorkActuator] = static (scene, node) => scene.OwnsFiniteWorkRequest(node.Owner, node.RequestTarget.Actuator),
            [PhysicalRequestTargetKind.GasOutlet] = static (scene, node) => scene.Physics.GasStores.ToArray()
                .Any(store => store.Id == node.RequestTarget.GasStore && scene.OwnsBody(node.Owner, store.Body)),
        }.ToFrozenDictionary();

    /// <summary>Whether a consumer node's owner owns the target its consumer kind names.</summary>
    private static readonly FrozenDictionary<SupplyConsumerKind, Func<WorkshopCompiledScene, GpuBodyId, SupplyConsumer, bool>> ConsumerOwners =
        new Dictionary<SupplyConsumerKind, Func<WorkshopCompiledScene, GpuBodyId, SupplyConsumer, bool>>
        {
            [SupplyConsumerKind.PrismaticDrive] = static (scene, owner, consumer) =>
                scene.Physics.Prismatics.ToArray().Any(j => j.Id == consumer.PrismaticJoint && scene.OwnsBody(owner, j.BodyB)),
            [SupplyConsumerKind.RevoluteDrive] = static (scene, owner, consumer) =>
                scene.Physics.Revolutes.ToArray().Any(j => j.Id == consumer.RevoluteJoint && scene.OwnsBody(owner, j.BodyB)),
            [SupplyConsumerKind.MechanicalTransmission] = static (scene, owner, consumer) =>
                scene.Physics.Transmissions.ToArray().Any(t => t.Id == consumer.TransmissionId && t.Owner == owner),
        }.ToFrozenDictionary();

    /// <summary>The consumer kind each actuator presentation flavor binds.</summary>
    private static readonly FrozenDictionary<PresentationActuator, SupplyConsumerKind> ActuatorConsumers =
        new Dictionary<PresentationActuator, SupplyConsumerKind>
        {
            [PresentationActuator.PrismaticDrive] = SupplyConsumerKind.PrismaticDrive,
            [PresentationActuator.RevoluteAngle] = SupplyConsumerKind.RevoluteDrive,
        }.ToFrozenDictionary();

    private bool OwnsPhysicalRequest(ActivationNodeDeclaration node) =>
        RequestOwners.TryGetValue(node.RequestTarget.Kind, out var owns) && owns(this, node);

    private bool OwnsRetentionRequest(GpuBodyId owner, PrismaticRetentionId target)
    {
        foreach (var relation in Physics.Transmissions)
            if (relation.Retention == target && relation.Owner == owner) return true;
        return false;
    }

    private bool OwnsFiniteWorkRequest(GpuBodyId owner, FiniteWorkActuatorId target)
    {
        foreach (var actuator in Physics.FiniteWorkActuators)
        {
            if (actuator.Id != target) continue;
            foreach (var region in Physics.ChamberRegions)
                if (region.Id == actuator.Region && OwnsBody(owner, region.Frame)) return true;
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

    /// <summary>Whether a package owns a coordinate's joint, by kind: the owner holds the joint's moving body.</summary>
    internal static readonly FrozenDictionary<CoordinateKind, Func<WorkshopCompiledScene, GpuBodyId, ConstraintCoordinateReference, bool>> JointOwners =
        new Dictionary<CoordinateKind, Func<WorkshopCompiledScene, GpuBodyId, ConstraintCoordinateReference, bool>>
        {
            { CoordinateKind.Revolute, static (scene, owner, coordinate) => scene.OwnsJoint(owner, coordinate.Revolute) },
            {
                CoordinateKind.Prismatic, static (scene, owner, coordinate) =>
                {
                    foreach (var joint in scene.Physics.Prismatics)
                        if (joint.Id == coordinate.Prismatic) return scene.OwnsBody(owner, joint.BodyB);
                    return false;
                }
            },
        }.ToFrozenDictionary();

    /// <summary>An undefined coordinate kind owns nothing (unreachable: the transmission's own validation refuses it first).</summary>
    private bool OwnsJoint(GpuBodyId owner, ConstraintCoordinateReference coordinate) =>
        JointOwners.TryGetValue(coordinate.Kind, out var owns) && owns(this, owner, coordinate);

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
            if (work.Store is { } store && _membership.Root(work.Owner) != _membership.Root(stores[store].Owner))
                throw new ArgumentException("Contact discharge names a foreign package store.");
        foreach (var actuator in Physics.FiniteWorkActuators)
            if (_membership.Root(regions[actuator.Region].Frame) != _membership.Root(stores[actuator.Store].Owner))
                throw new ArgumentException("Finite-work actuator names a foreign package store.");
        foreach (var source in Physics.AirflowSources)
            if (ContinuousWorkInputs.PaysFromStore(source.Input.Kind) &&
                _membership.Root(source.Owner) != _membership.Root(stores[source.Input.Store].Owner))
                throw new ArgumentException("Continuous work names a foreign package store.");
    }

    private void ValidateSupplyOwnership()
    {
        var contacts = Physics.SupplyGraph.Nodes.ToArray().Where(static node => node.Kind == SupplyNodeKind.Contact)
            .Select(static node => (node.Id, node.Owner)).ToHashSet();
        if (!contacts.SetEquals(Activation.Contacts.Select(static contact => (contact.Contact, contact.Owner))))
            throw new ArgumentException("Every supply contact needs exactly one control, on its own part.");
        foreach (var node in Physics.SupplyGraph.Nodes)
        {
            foreach (var store in node.Storages.IsDefault ? [] : node.Storages)
                if (!Physics.EnergyStores.ToArray().Any(value => value.Id == store && OwnsBody(node.Owner, value.Owner)))
                    throw new ArgumentException("Supply consumer names a foreign package store.");
            if (node.Consumers.IsDefaultOrEmpty) continue;
            foreach (var consumer in node.Consumers)
            {
                var owned = ConsumerOwners.TryGetValue(consumer.Kind, out var owns) && owns(this, node.Owner, consumer);
                if (!owned) throw new ArgumentException("Supply consumer names a foreign package target.");
            }
        }
    }

    private bool InvalidPhysicalReference(ActivationNodeDeclaration node, ContactTriggerDeclaration[] triggers,
        OrientationSensorDeclaration[] orientations, PassageSensorDeclaration[] passages) =>
        node.Trigger.Value != 0 && !triggers.Any(row => row.Id == node.Trigger && OwnsBody(node.Owner, row.Owner)) ||
        node.Sensor.Value != 0 && !orientations.Any(row => row.Id == node.Sensor && OwnsBody(node.Owner, row.Body)) ||
        node.Threshold is { } threshold && !(ScalarObservations.Holder(Physics, threshold.Observation) is { } holder &&
            (holder == node.Owner || OwnsBody(node.Owner, holder))) || // A part without a body still holds its own supply rows.
        node.Passage.Value != 0 && !passages.Any(row => row.Id == node.Passage && OwnsBody(node.Owner, row.Frame));

    private void ValidatePresentation(HashSet<GpuBodyId> owners, ActivationNodeDeclaration[] nodes)
    {
        var targets = new HashSet<AnimationTargetId>(16);
        var bindings = new HashSet<(GpuBodyId, int)>(16);
        foreach (var track in Presentation)
        {
            if (!owners.Contains(track.Owner) || track.Target.Value == 0 || !targets.Add(track.Target) ||
                track.Binding < 0 || !bindings.Add((track.Owner, track.Binding)) || InvalidPresentationBinding(track, nodes))
                throw new ArgumentException("Compiled presentation track is invalid.");
        }
    }

    private bool InvalidPresentationBinding(CompiledPresentationTrack track, ActivationNodeDeclaration[] nodes)
    {
        var declaration = track.Declaration;
        var route = PresentationDriverRules.Route(declaration.Driver);
        var references = route?.RequiredReferences(declaration.Event) ?? PresentationReference.None;
        return InvalidSignalBinding(track, nodes, references) || InvalidSupplyBinding(track, references) ||
            InvalidPhysicalBinding(track, references, route?.Actuator ?? PresentationActuator.None) ||
            InvalidTrackFields(track) || route is null || InvalidBindingEvaluation(declaration, route.IsEvent, references) ||
            InvalidBindingValues(declaration, route.Payload);
    }

    private bool InvalidSupplyBinding(CompiledPresentationTrack track, PresentationReference references)
    {
        var sourceDriver = references.HasFlag(PresentationReference.Source);
        if (sourceDriver != (track.Source.Value != 0)) return true;
        if (sourceDriver)
        {
            if (!Physics.Layout.ElectricalSourceSlots.TryGetValue(track.Source, out var slot)) return true;
            var source = Physics.Electrical.Sources[slot];
            if (source.Owner != track.Owner || source.Capacity.Value != track.SourceCapacity) return true;
        }
        if (!sourceDriver && track.SourceCapacity != 0f) return true;
        var socketDriver = references.HasFlag(PresentationReference.Socket);
        var contactDriver = references.HasFlag(PresentationReference.Contact);
        return (socketDriver || contactDriver) != (track.SupplyNode.Value != 0) ||
            socketDriver && !OwnsSupplyNode(track, node => SupplyNodeRoutes.CarriesOperation(node.Kind) && ReadsDeclaredInput(track.Declaration.Socket, node)) ||
            contactDriver && !OwnsSupplyNode(track, static node => node.Kind == SupplyNodeKind.Contact);
    }

    private bool OwnsSupplyNode(CompiledPresentationTrack track, Func<SupplyNodeDeclaration, bool> admits)
    {
        foreach (var node in Physics.SupplyGraph.Nodes)
            if (node.Id == track.SupplyNode && node.Owner == track.Owner && admits(node)) return true;
        return false;
    }

    /// <summary>Whether a socket read names one of its logic node's declared inputs on an Input terminal, and input 0 on every other.</summary>
    private static bool ReadsDeclaredInput(CompiledSupplySocket? socket, SupplyNodeDeclaration node) =>
        socket is { } read && (read.Terminal == CuriousContraptions.Abstractions.Electrical.SupplyTerminal.Input
            ? (uint)read.Input < (uint)node.InputCount : read.Input == 0);

    private bool InvalidPhysicalBinding(CompiledPresentationTrack track, PresentationReference references, PresentationActuator actuator) =>
        InvalidAirflowBinding(track, references) || InvalidGasBinding(track, references) ||
        InvalidFiniteWorkBinding(track, references) || InvalidActuatorBinding(track, actuator) ||
        InvalidMechanicalObservationBinding(track, references);

    private bool InvalidAirflowBinding(CompiledPresentationTrack track, PresentationReference references) =>
        references.HasFlag(PresentationReference.Airflow) != (track.Airflow.Value != 0) ||
        track.Airflow.Value != 0 && !Physics.AirflowSources.ToArray().Any(source => source.Id == track.Airflow && source.Owner == track.Owner);

    private bool InvalidGasBinding(CompiledPresentationTrack track, PresentationReference references)
    {
        var radius = references.HasFlag(PresentationReference.GasShape);
        var broken = references.HasFlag(PresentationReference.Integrity);
        if (radius != (track.GasShape.Value != 0) || broken != (track.Integrity.Value != 0)) return true;
        if (radius && !Physics.GasShapes.ToArray().Any(shape => shape.Collider == track.GasShape &&
            Physics.GasStores.ToArray().Any(store => store.Id == shape.Store && OwnsBody(track.Owner, store.Body)))) return true;
        // An integrity cue binds an observer of its own instance, with or without a store (Sensors §3): the observer's owner body.
        if (broken && !Physics.IntegrityObservers.ToArray().Any(observation => observation.Id == track.Integrity &&
            OwnsBody(track.Owner, observation.Owner))) return true;
        return false;
    }

    private bool InvalidFiniteWorkBinding(CompiledPresentationTrack track, PresentationReference references)
    {
        var selectedWork = references.HasFlag(PresentationReference.Work);
        var selectedStore = (references & (PresentationReference.Work | PresentationReference.Store)) != 0;
        if (selectedWork != (track.FiniteWork.Value != 0) || selectedStore != (track.Store.Value != 0)) return true;
        if (selectedStore && !Physics.EnergyStores.ToArray().Any(store => store.Id == track.Store && OwnsBody(track.Owner, store.Owner))) return true;
        if (selectedWork && !Physics.FiniteWorkActuators.ToArray().Any(value => value.Id == track.FiniteWork && value.Store == track.Store &&
            Physics.EnergyStores.ToArray().Any(store => store.Id == value.Store && OwnsBody(track.Owner, store.Owner)))) return true;
        return false;
    }

    private bool InvalidActuatorBinding(CompiledPresentationTrack track, PresentationActuator flavor)
    {
        if ((flavor != PresentationActuator.None) != track.Actuator.HasValue) return true;
        if (track.Actuator is { } actuator)
        {
            if (ActuatorConsumers.TryGetValue(flavor, out var required) && actuator.Kind != required) return true;
            if (flavor == PresentationActuator.RevoluteAngle)
            {
                if (!Physics.Revolutes.ToArray().Any(joint =>
                    joint.Id == actuator.RevoluteJoint && OwnsBody(track.Owner, joint.BodyA))) return true;
            }
            else if ((actuator.PrismaticJoint.Value == 0 && actuator.RevoluteJoint.Value == 0) ||
                !Physics.SupplyGraph.Nodes.ToArray().Any(node =>
                    node.Owner == track.Owner && !node.Consumers.IsDefault && node.Consumers.Contains(actuator))) return true;
        }
        return false;
    }

    private bool InvalidMechanicalObservationBinding(CompiledPresentationTrack track, PresentationReference references)
    {
        if (references.HasFlag(PresentationReference.Surface) && !HasCompliantSurfaceFrame(track.Owner))
            return true;
        var guideDriver = references.HasFlag(PresentationReference.Guide);
        if (guideDriver != (track.Guide.Value != 0) || (guideDriver &&
            !Physics.RopeGuides.ToArray().Any(guide => guide.Id == track.Guide && OwnsBody(track.Owner, guide.Body))))
            return true;
        var retentionDriver = references.HasFlag(PresentationReference.Retention);
        if (retentionDriver != (track.Retention.Value != 0) || retentionDriver &&
            !Physics.Transmissions.ToArray().Any(t => t.Retention == track.Retention && t.Owner == track.Owner)) return true;
        var transmissionDriver = references.HasFlag(PresentationReference.Transmission);
        return transmissionDriver != (track.Transmission.Value != 0) || (transmissionDriver &&
            !Physics.Transmissions.ToArray().Any(t => t.Id == track.Transmission && t.Owner == track.Owner));
    }

    private bool HasCompliantSurfaceFrame(GpuBodyId frame)
    {
        foreach (var surface in Physics.CompliantSurfaces)
            if (surface.Body == frame) return true;
        return false;
    }

    private static bool InvalidSignalBinding(CompiledPresentationTrack track, ActivationNodeDeclaration[] nodes, PresentationReference references)
    {
        var d = track.Declaration;
        var signalSource = references.HasFlag(PresentationReference.Signal);
        if (signalSource != (track.Activation != default)) return true;
        if (!signalSource) return false;
        // A load phase is the phase of the contact load its threshold observes.
        return track.Activation.Owner != track.Owner || !nodes.Contains(track.Activation) ||
            !ActivationNodeRoute.TryGet(track.Activation.Kind, out var route) ||
            !SignalObservationRules.Supports(route.Operation, track.Activation.ElapsedSignal, d.Driver, d.Event) ||
            d.Driver == PresentationDriver.CommittedContactLoadPhase && track.Activation.Threshold?.Observation.Kind != ScalarObservationKind.ContactLoad;
    }

    private static bool InvalidTrackFields(CompiledPresentationTrack track)
    {
        var d = track.Declaration;
        return !float.IsFinite(track.SourceCapacity) || track.SourceCapacity < 0 ||
                !ClosedSet.IsDefined(d.Property) || !ClosedSet.IsDefined(d.Curve) ||
                !ClosedSet.IsDefined(d.Overlap) || !ClosedSet.IsDefined(d.Event) ||
                !ClosedSet.IsDefined(d.EventMagnitude) || (d.Socket is { } socket && !ClosedSet.IsDefined(socket.Terminal));
    }

    private static bool InvalidBindingEvaluation(CompiledPresentationBinding d, bool isEvent, PresentationReference references)
    {
        return references.HasFlag(PresentationReference.Socket) != d.Socket.HasValue ||
                (d.Socket is { } electricalSocket && !ElectricalLogicRead.Reads(electricalSocket.Terminal)) ||
                !PresentationDriverRules.Supports(d.Driver, d.Curve, d.Duration, d.Overlap) || !PresentationDriverRules.SupportsMapping(d.Driver, d.Mapping) ||
                (d.Curve == PresentationCurve.ExponentialFollow ? d.Response <= 0 : d.Response != 0) ||
                isEvent != (d.Event != SimulationEventKind.None) || !PresentationDriverRules.AdmitsEvent(d.Event) ||
                (!isEvent && d.EventMagnitude != PresentationEventMagnitude.Any);
    }

    private static bool InvalidBindingValues(CompiledPresentationBinding d, PresentationStatePayload payload)
    {
        return !PresentationDriverRules.ValidPropertyValues(d) ||
            !PresentationDriverRules.AdmitsPayload(payload, d.StateValues, d.FourStateValues, d.PrismaticValues, d.FiniteWorkValues) ||
            !PresentationDriverRules.ValidImpulsePeak(d.Curve, d.ImpulsePeak) ||
            !PresentationDriverRules.ValidImpulseChoices(d.Curve, d.ImpulseVisibility, d.ImpulseTiming) ||
            (d.Mapping == PresentationValueMapping.ClampToEndpoints && d.From > d.To) ||
            !float.IsFinite(d.From) || !float.IsFinite(d.To) || !float.IsFinite(d.Duration) || d.Duration < 0 ||
            !float.IsFinite(d.Threshold) || !float.IsFinite(d.Response) || d.Response < 0;
    }

}
