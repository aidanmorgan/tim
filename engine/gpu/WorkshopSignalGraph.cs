using System;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Gpu;

public readonly record struct ResolvedSignalNode(GpuBodyId Owner, SignalNodeDescriptor Declaration, ActivationNodeId Id);
/// <summary>One resolved delivery: the source terminal's kind, the target terminal and the position of the input it names.</summary>
public readonly record struct ResolvedSignalEdge(ActivationNodeId Source, PortSignalKind Kind, ActivationNodeId Target, SignalTerminal Input, int InputOrdinal);

/// <summary>Resolves package-local and public routes into one canonical delivery graph.</summary>
public sealed class WorkshopSignalGraph
{
    private readonly record struct LocalEdge((GpuBodyId Owner, SignalNodeId Local) Source, PortSignalKind Kind,
        (GpuBodyId Owner, SignalNodeId Local) Target, SignalTerminal Input, int InputOrdinal);
    private sealed record LocalGraph(Dictionary<(GpuBodyId Owner, SignalNodeId Local), SignalNodeDescriptor> Nodes,
        HashSet<LocalEdge> Edges);

    public IReadOnlyList<ResolvedSignalNode> Nodes { get; }
    public IReadOnlyList<ResolvedSignalEdge> Edges { get; }

    public WorkshopSignalGraph(WorkshopInstances instances, WorkshopConnections connections)
    {
        var graph = Resolve(instances.ToDictionary(owner => owner.Id, owner => owner.PartId), connections);
        ActivationNodeId Id((GpuBodyId Owner, SignalNodeId Local) key) => instances.Identities[key.Owner].Signals[key.Local].Node;
        Nodes = graph.Nodes.Select(node => new ResolvedSignalNode(node.Key.Owner, node.Value, Id(node.Key))).ToArray();
        Edges = graph.Edges.Select(edge => new ResolvedSignalEdge(Id(edge.Source), edge.Kind, Id(edge.Target), edge.Input, edge.InputOrdinal))
            .OrderBy(edge => edge.Source.Value).ThenBy(edge => edge.Target.Value).ThenBy(edge => edge.Input).ThenBy(edge => edge.InputOrdinal).ToArray();
    }

    /// <summary>The typed edit rejection a signal topology refusal reaches the editor as. Every defined refusal has one; an undefined
    /// value is a defect.</summary>
    public static WorkshopEditRejection Rejection(SignalTopologyRejection refusal) => refusal switch
    {
        SignalTopologyRejection.InvalidDelivery => WorkshopEditRejection.MalformedConnection,
        SignalTopologyRejection.LevelFanIn => WorkshopEditRejection.LevelInputFollowsOneLevel,
        SignalTopologyRejection.LevelOntoPulses => WorkshopEditRejection.LevelIntoPulsedInput,
        SignalTopologyRejection.InstantaneousCycle => WorkshopEditRejection.NonmonotoneFeedback,
        _ => throw new InvalidOperationException("Undefined signal refusal.")
    };

    private static LocalGraph Resolve(Dictionary<GpuBodyId, PartId> parts, WorkshopConnections connections)
    {
        var nodes = new Dictionary<(GpuBodyId Owner, SignalNodeId Local), SignalNodeDescriptor>();
        foreach (var owner in parts)
            foreach (var node in DeclaredPhysics.Of(owner.Value).Signal?.Nodes ?? [])
                nodes.Add((owner.Key, node.Id), node);
        var edges = new HashSet<LocalEdge>();
        void Add(GpuBodyId from, SignalEndpoint output, GpuBodyId to, SignalEndpoint input)
        {
            if (!nodes.TryGetValue((from, output.Node), out var source) ||
                !nodes.TryGetValue((to, input.Node), out var target) ||
                !SignalTerminals.CanConnect(source, output, target, input) ||
                SignalTerminals.Kind(source, output) is not { } kind || SignalTerminals.InputOrdinal(target, input) is not { } ordinal)
                throw new WorkshopEditRejectedException(WorkshopEditRejection.MalformedConnection, "Unsupported signal terminal.");
            edges.Add(new((from, output.Node), kind, (to, input.Node), input.Terminal, ordinal));
        }
        foreach (var owner in parts)
            foreach (var edge in DeclaredPhysics.Of(owner.Value).Signal?.Edges ?? [])
                Add(owner.Key, edge.Source, owner.Key, edge.Target);
        foreach (var link in connections.Where(link => link.Domain == WorkshopConnectionDomain.Activation))
            Add(link.Source, Endpoint(parts[link.Source], link.Output), link.Target, Endpoint(parts[link.Target], link.Input));
        var graph = new LocalGraph(nodes, edges);
        ValidateTopology(graph);
        return graph;
    }

    private static void ValidateTopology(LocalGraph graph)
    {
        var slots = graph.Nodes.Keys.Select((key, slot) => (key, slot)).ToDictionary(pair => pair.key, pair => pair.slot);
        try
        {
            _ = SignalTopology.Validate(graph.Nodes.Select(node => new SignalTopologyNode(slots[node.Key],
                SignalDescriptorRoute.Delays(node.Value))).ToArray(),
                graph.Edges.Select(edge => new SignalTopologyEdge(slots[edge.Source], slots[edge.Target], edge.Input,
                    edge.Kind == PortSignalKind.Level, edge.InputOrdinal)).ToArray());
        }
        catch (SignalTopologyException error)
        {
            throw new WorkshopEditRejectedException(Rejection(error.Reason), error.Message);
        }
    }

    private static SignalEndpoint Endpoint(PartId part, PortId port)
    {
        var bindings = DeclaredPhysics.Of(part).Signal?.Ports ?? [];
        foreach (var binding in bindings) if (binding.Port == port) return binding.Endpoint;
        throw new WorkshopEditRejectedException(WorkshopEditRejection.MalformedConnection, "Unbound signal port.");
    }
}
