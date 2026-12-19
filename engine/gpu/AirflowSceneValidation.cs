using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>Validates resolved airflow handles before a scene can be installed.</summary>
internal static class AirflowSceneValidation
{
    public static void Validate(IPhysicsSceneDeclaration scene, ulong nextIdentity, HashSet<ulong> ids)
    {
        ValidateConsumerReferences(scene);
        ValidateCaptures(scene, nextIdentity, ids);
        if (scene.AirflowSources.IsEmpty && scene.AirflowReceivers.IsEmpty) return;
        var bodies = scene.Bodies;
        var colliders = scene.Colliders;
        var stores = scene.EnergyStores;
        var nodes = scene.SupplyGraph.Nodes;
        var hinges = scene.Revolutes;
        var sources = scene.AirflowSources;
        var airflowTargets = scene.AirflowReceivers;
        var bodyMap = bodies.ToArray().ToDictionary(b => b.Id);
        var colliderMap = colliders.ToArray().ToDictionary(c => c.Id);
        var membership = new PackageBodyMembership(scene);
        var storeMap = stores.ToArray().ToDictionary(s => s.Id);
        var nodeMap = nodes.ToArray().ToDictionary(n => n.Id);
        var hingeMap = hinges.ToArray().ToDictionary(h => h.Id);
        var senses = new Dictionary<RevoluteConstraintId, float>();
        var inputScene = new AirflowInputScene(storeMap, nodeMap, hingeMap, membership, senses);
        foreach (var source in sources)
        {
            ArgumentNullException.ThrowIfNull(source);
            source.Validate();
            Identity(source.Id.Value, nextIdentity, ids);
            if (!bodyMap.ContainsKey(source.Owner) || !bodyMap.ContainsKey(source.Frame) ||
                !membership.Owns(source.Owner, source.Frame))
                throw new ArgumentException("Unresolved airflow owner/frame.");
            foreach (var excluded in source.InternalOccluders)
                if (!colliderMap.TryGetValue(excluded, out var collider) ||
                    !membership.Owns(source.Owner, collider.Body) || collider.Participation != CollisionParticipation.Enabled)
                    throw new ArgumentException("Airflow internal occluder is not an active owned collider.");
            Input(source, inputScene);
        }
        foreach (var receiver in airflowTargets)
        {
            ArgumentNullException.ThrowIfNull(receiver);
            receiver.Validate();
            Identity(receiver.Id.Value, nextIdentity, ids);
            if (!colliderMap.TryGetValue(receiver.Collider, out var collider) ||
                collider.Body != receiver.Owner || !bodyMap.TryGetValue(receiver.Owner, out var body) ||
                body.Motion != RigidMotionKind.Dynamic || collider.Participation != CollisionParticipation.Enabled)
                throw new ArgumentException("Airflow receiver requires its exact active dynamic collider.");
        }
    }


    private static void ValidateCaptures(IPhysicsSceneDeclaration scene, ulong nextIdentity, HashSet<ulong> ids)
    {
        if (scene.RotaryAirflowCaptures.IsEmpty) return;
        var membership = new PackageBodyMembership(scene);
        var bodies = scene.Bodies.ToArray().ToDictionary(b => b.Id);
        var colliders = scene.Colliders.ToArray().ToDictionary(c => c.Id);
        var hinges = scene.Revolutes.ToArray().ToDictionary(h => h.Id);
        var driven = scene.RevoluteDrives.ToArray().Select(d => d.Joint).ToHashSet();
        var coordinates = new HashSet<RevoluteConstraintId>();
        foreach (var capture in scene.RotaryAirflowCaptures)
        {
            ArgumentNullException.ThrowIfNull(capture);
            capture.Validate();
            Identity(capture.Id.Value, nextIdentity, ids);
            if (!bodies.ContainsKey(capture.Owner) || !bodies.ContainsKey(capture.Frame) ||
                !membership.Owns(capture.Owner, capture.Frame) ||
                !hinges.TryGetValue(capture.Coordinate, out var hinge) ||
                !membership.Owns(capture.Owner, hinge.BodyB) || !coordinates.Add(capture.Coordinate) ||
                hinge.Damping != 0 || driven.Contains(capture.Coordinate))
                throw new ArgumentException("Unresolved rotary ownership or competing coordinate writer.");
            foreach (var excluded in capture.InternalOccluders)
                if (!colliders.TryGetValue(excluded, out var collider) ||
                    !membership.Owns(capture.Owner, collider.Body) || collider.Participation != CollisionParticipation.Enabled)
                    throw new ArgumentException("Rotary exclusion is not an active owned collider.");
        }
    }

    private static void ValidateConsumerReferences(IPhysicsSceneDeclaration scene)
    {
        var sources = scene.AirflowSources.ToArray().ToDictionary(source => source.Id);
        var referenced = new HashSet<AirflowSourceId>();
        foreach (var node in scene.SupplyGraph.Nodes)
        {
            if (node.ContinuousWork.IsDefaultOrEmpty) continue;
            if (!SupplyNodeRoutes.CarriesLoads(node.Kind))
                throw new ArgumentException("Continuous work requires an electrical consumer node.");
            foreach (var id in node.ContinuousWork)
                if (!sources.TryGetValue(id, out var source) || source.Owner != node.Owner || !referenced.Add(id) ||
                    ContinuousWorkInputs.PaysFromSupply(source.Input.Kind) && source.Input.Electrical != node.Id)
                    throw new ArgumentException("Continuous-work consumer has a missing, foreign, duplicate or misrouted source.");
        }
    }


    private static void Identity(ulong id, ulong next, HashSet<ulong> ids)
    {
        if (id >= next || !ids.Add(id)) throw new ArgumentException("Airflow identity is not uniquely allocated.");
    }

    /// <summary>The scene handles one input kind must resolve against: its energy store, its exact consumer node, or its owned hinge with
    /// one load sense per hinge.</summary>
    internal sealed record AirflowInputScene(Dictionary<EnergyStoreId, EnergyStoreDeclaration> Stores,
        Dictionary<SupplyNodeId, SupplyNodeDeclaration> Nodes, Dictionary<RevoluteConstraintId, RevoluteConstraintDeclaration> Hinges,
        PackageBodyMembership Membership, Dictionary<RevoluteConstraintId, float> Senses);

    /// <summary>The airflow input admission table: one row per <see cref="ContinuousWorkInputKind"/>.</summary>
    internal static readonly FrozenDictionary<ContinuousWorkInputKind, Action<AirflowSourceDeclaration, AirflowInputScene>> InputAdmission =
        new Dictionary<ContinuousWorkInputKind, Action<AirflowSourceDeclaration, AirflowInputScene>>
        {
            {
                ContinuousWorkInputKind.Store, static (source, scene) =>
                {
                    if (!scene.Stores.ContainsKey(source.Input.Store)) throw new ArgumentException("Unresolved airflow store.");
                }
            },
            {
                ContinuousWorkInputKind.Electrical, static (source, scene) =>
                {
                    if (!scene.Nodes.TryGetValue(source.Input.Electrical, out var consumer) || !SupplyNodeRoutes.CarriesLoads(consumer.Kind) ||
                        consumer.ContinuousWork.IsDefault || !consumer.ContinuousWork.Contains(source.Id))
                        throw new ArgumentException("Unresolved exact airflow electrical consumer.");
                }
            },
            {
                ContinuousWorkInputKind.Coordinate, static (source, scene) =>
                {
                    var input = source.Input;
                    if (!scene.Hinges.TryGetValue(input.Coordinate, out var hinge) || !scene.Membership.Owns(source.Owner, hinge.BodyB))
                        throw new ArgumentException("Unresolved owned airflow coordinate.");
                    if (scene.Senses.TryGetValue(input.Coordinate, out var sense) && sense != input.Sense)
                        throw new ArgumentException("Conflicting load senses.");
                    scene.Senses[input.Coordinate] = input.Sense;
                }
            },
        }.ToFrozenDictionary();

    private static void Input(AirflowSourceDeclaration source, AirflowInputScene scene)
    {
        if (!InputAdmission.TryGetValue(source.Input.Kind, out var admit)) throw new ArgumentException("Undefined airflow work input.");
        admit(source, scene);
    }
}
