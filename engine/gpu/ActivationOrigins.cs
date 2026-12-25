using CuriousContraptions.Abstractions;
using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Gpu;

/// <summary>Whether an occurrence's cause is one its emitter may carry: a declared physical source of the scene, or a node of the network
/// that originates its own pulses. One rule serves arriving pulses and committed reads.</summary>
internal sealed class ActivationOrigins(ActivationGraph graph)
{
    private enum OriginRefusal : byte { None, Node, PhysicalNode, Contact, Orientation, Passage, Integrity, Unknown, Target, Collider, Unrouted }

    private static readonly FrozenDictionary<OriginRefusal, string> Messages = new Dictionary<OriginRefusal, string>
    {
        [OriginRefusal.Node] = "Activation cause names no originating node.",
        [OriginRefusal.PhysicalNode] = "Scheduled node output has physical provenance.",
        [OriginRefusal.Contact] = "Activation cause differs from the declared contact.",
        [OriginRefusal.Orientation] = "Activation cause differs from the declared orientation sensor.",
        [OriginRefusal.Passage] = "Activation cause differs from the declared passage sensor.",
        [OriginRefusal.Integrity] = "Activation cause differs from the declared integrity observer.",
        [OriginRefusal.Unknown] = "Activation cause names no declared source.",
        [OriginRefusal.Target] = "Activation cause target is not dynamic.",
        [OriginRefusal.Collider] = "Activation cause collider is unowned.",
        [OriginRefusal.Unrouted] = "Activation cause reaches its emitter by no wire.",
    }.ToFrozenDictionary();

    /// <summary>Refuses an occurrence that <paramref name="emitter"/> cannot have emitted from its cause.</summary>
    public void Validate(in ActivationOccurrence occurrence, int emitter, IPhysicsSceneDeclaration scene)
    {
        _ = ActivationOccurrenceRoute.TryGet(occurrence.Kind, out var route); // The occurrence was admitted before its origin.
        var refusal = Refusal(occurrence, emitter, route, scene);
        if (refusal != OriginRefusal.None) throw new ArgumentException(Messages[refusal]);
    }

    /// <summary>The lowest-id collider of <paramref name="body"/>, which stands for the whole body in an integrity cause; none when the
    /// scene declares it no collider.</summary>
    public static GpuColliderId StrikerCollider(IPhysicsSceneDeclaration scene, GpuBodyId body)
    {
        GpuColliderId first = default;
        foreach (var collider in scene.Colliders)
            if (collider.Body == body && (first == default || collider.Id.Value < first.Value)) first = collider.Id;
        return first;
    }

    /// <summary>Whether a cause can have come in by one of the emitter's own wires: a direct source originates it, or a direct source has
    /// inputs of its own and may have passed it on. An emitter without inputs reads a sensor of its own.</summary>
    private bool Arrives(in ActivationCause cause, int emitter)
    {
        var inputs = graph.Inputs(emitter);
        foreach (var input in inputs)
            if (input.Terminal != SignalTerminal.Reset && (graph.Inputs(input.Source).Length != 0 || cause.Source.Value ==
                (cause.Kind == ActivationCauseKind.Node ? graph.Nodes[input.Source].Id.Value : graph.SensorId(input.Source)))) return true;
        return inputs.IsEmpty;
    }

    private OriginRefusal Refusal(in ActivationOccurrence occurrence, int emitter, ActivationOccurrenceRoute route, IPhysicsSceneDeclaration scene)
    {
        var refusal = occurrence.Cause.Kind == ActivationCauseKind.Node
            ? OwnsNodeCause(occurrence.Cause, emitter, route) ? OriginRefusal.None : OriginRefusal.Node
            : route.Provenance == ActivationProvenance.Node ? OriginRefusal.PhysicalNode
            : PhysicalRefusal(occurrence.Cause, emitter, route, scene);
        return refusal == OriginRefusal.None && !route.OriginatesCause && !Arrives(occurrence.Cause, emitter) ? OriginRefusal.Unrouted : refusal;
    }

    /// <summary>A node cause names a node that originates pulses, its owner and a tick boundary; an originating emitter names itself.</summary>
    private bool OwnsNodeCause(in ActivationCause cause, int emitter, ActivationOccurrenceRoute route)
    {
        var origin = graph.Slot(new(cause.Source.Value));
        return origin >= 0 && ActivationOccurrenceRoute.Originates(graph.Nodes[origin].Kind) && graph.Nodes[origin].Owner == cause.Body &&
            cause.Time.Ordinal % graph.Substeps == 0 && cause.Time.Phase == 0 &&
            route.Provenance.HasFlag(ActivationProvenance.Node) && (!route.OriginatesCause || origin == emitter);
    }

    private OriginRefusal PhysicalRefusal(in ActivationCause cause, int emitter, ActivationOccurrenceRoute route, IPhysicsSceneDeclaration scene)
    {
        // One allocated source ID names at most one trigger or sensor.
        foreach (var contact in scene.Triggers)
            if (contact.Id.Value == cause.Source.Value)
                return OwnsContactCause(cause, emitter, contact, scene, route)
                    ? ContactColliderRefusal(cause, scene, contact.Owner) : OriginRefusal.Contact;
        foreach (var turned in scene.OrientationSensors)
            if (turned.Id.Value == cause.Source.Value)
                return route.Provenance.HasFlag(ActivationProvenance.Orientation) && turned.Body == cause.Body &&
                    cause.ApproachSpeed.Value == 0f && IsOwnSource(cause.Source, emitter, ActivationSensor.Orientation)
                    ? SelectedColliderRefusal(cause, scene, ActivationSensor.Orientation) : OriginRefusal.Orientation;
        if (graph.SensorSlot(ActivationSensor.Passage, cause.Source.Value) >= 0)
            return route.Provenance.HasFlag(ActivationProvenance.Passage) && IsOwnSource(cause.Source, emitter, ActivationSensor.Passage)
                ? SelectedColliderRefusal(cause, scene, ActivationSensor.Passage) : OriginRefusal.Passage;
        foreach (var observer in scene.IntegrityObservers)
            if (observer.Id.Value == cause.Source.Value)
                return OwnsIntegrityCause(cause, emitter, observer, scene, route) ? OriginRefusal.None : OriginRefusal.Integrity;
        return OriginRefusal.Unknown;
    }

    /// <summary>A node that reads this kind of sensor names its own; any other node passes on a source it was routed.</summary>
    private bool IsOwnSource(GpuEventSourceId source, int slot, ActivationSensor sensor) =>
        graph.Routes[slot].Sensor != sensor || source.Value == graph.SensorId(slot);

    private bool OwnsContactCause(in ActivationCause cause, int emitter, ContactTriggerDeclaration contact,
        IPhysicsSceneDeclaration scene, ActivationOccurrenceRoute route)
    {
        var admittedTarget = false;
        foreach (var body in scene.Bodies)
            if (body.Id == cause.Body && body.Motion == RigidMotionKind.Dynamic &&
                contact.Targets.Contains(body.Id, body.Classes)) admittedTarget = true;
        return route.Provenance.HasFlag(ActivationProvenance.Contact) && admittedTarget &&
            cause.ApproachSpeed.Value >= contact.Threshold.Value &&
            (route.Emitter != ActivationNodeKind.ContactSource || graph.Nodes[emitter].Owner == contact.Owner) &&
            IsOwnSource(cause.Source, emitter, ActivationSensor.Contact);
    }

    private static OriginRefusal ContactColliderRefusal(in ActivationCause cause, IPhysicsSceneDeclaration scene, GpuBodyId owner)
    {
        foreach (var collider in scene.Colliders)
            if (collider.Id == cause.Collider && PhysicsGpuAbi.ImpactColliderAdmitted(collider.Id, collider.Body == owner, collider.Participation))
                return OriginRefusal.None;
        return OriginRefusal.Collider;
    }

    /// <summary>An integrity pulse's cause names its node's own observer, a declared body other than the observer's owner, that body's
    /// lowest-id collider and no approach speed.</summary>
    private bool OwnsIntegrityCause(in ActivationCause cause, int emitter, ContactIntegrityDeclaration observer,
        IPhysicsSceneDeclaration scene, ActivationOccurrenceRoute route) =>
        route.Provenance.HasFlag(ActivationProvenance.Integrity) && cause.Body != observer.Owner &&
        cause.Collider != default && cause.Collider == StrikerCollider(scene, cause.Body) && cause.ApproachSpeed.Value == 0f &&
        IsOwnSource(cause.Source, emitter, ActivationSensor.Integrity);

    private static OriginRefusal SelectedColliderRefusal(in ActivationCause cause, IPhysicsSceneDeclaration scene, ActivationSensor sensor)
    {
        var dynamicTarget = false;
        foreach (var body in scene.Bodies)
            if (body.Id == cause.Body && body.Motion == RigidMotionKind.Dynamic) dynamicTarget = true;
        if (!dynamicTarget) return OriginRefusal.Target;
        return SensorColliderSelection.ForBody(scene, cause.Body, sensor) == cause.Collider ? OriginRefusal.None : OriginRefusal.Collider;
    }
}
