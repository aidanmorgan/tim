using System;
using System.Collections.Generic;
using System.Linq;

namespace CuriousContraptions.Abstractions.Signal;

public enum SignalTopologyRejection { InvalidDelivery, LevelFanIn, InstantaneousCycle }
public sealed class SignalTopologyException(SignalTopologyRejection reason, string message) : ArgumentException(message)
{
    public SignalTopologyRejection Reason { get; } = reason;
}

public readonly record struct SignalTopologyNode(int Slot, bool Delayed);
public readonly record struct SignalTopologyEdge(int SourceSlot, int TargetSlot, SignalTerminal Input, bool Level, int InputOrdinal = 0);

/// <summary>Canonical delivery cardinality, instantaneous-cycle admission and evaluation order shared by authoring and workers.</summary>
public static class SignalTopology
{
    /// <summary>Admits the graph and returns its nodes' slots in evaluation order: every node after each node whose output reaches it in
    /// the same tick. A delayed node's output reaches its targets in a later tick, so it orders nothing, and a loop through one, its own
    /// self-edge included, is admitted.</summary>
    public static int[] Validate(IReadOnlyList<SignalTopologyNode> nodes, IReadOnlyList<SignalTopologyEdge> edges)
    {
        var indexed = nodes.ToDictionary(node => node.Slot);
        var seen = new HashSet<SignalTopologyEdge>();
        foreach (var edge in edges)
            if (!indexed.ContainsKey(edge.SourceSlot) || !indexed.ContainsKey(edge.TargetSlot) || edge.InputOrdinal < 0 ||
                SignalTerminals.Direction(edge.Input) != PortDirection.Input || !seen.Add(edge))
                throw new SignalTopologyException(SignalTopologyRejection.InvalidDelivery, "Invalid or duplicate signal delivery.");
        foreach (var inputs in edges.GroupBy(edge => (edge.TargetSlot, edge.Input, edge.InputOrdinal)))
            if (inputs.Any(edge => edge.Level) && inputs.Count() != 1)
                throw new SignalTopologyException(SignalTopologyRejection.LevelFanIn, "A level input takes exactly one source.");
        return Order(nodes, edges, indexed);
    }

    private static int[] Order(IReadOnlyList<SignalTopologyNode> nodes, IReadOnlyList<SignalTopologyEdge> edges,
        Dictionary<int, SignalTopologyNode> indexed)
    {
        var indegrees = nodes.ToDictionary(node => node.Slot, _ => 0);
        var outgoing = nodes.ToDictionary(node => node.Slot, _ => new List<int>());
        foreach (var edge in edges)
            if (!indexed[edge.SourceSlot].Delayed)
            {
                outgoing[edge.SourceSlot].Add(edge.TargetSlot);
                indegrees[edge.TargetSlot]++;
            }
        var ready = new Queue<int>(indegrees.Where(pair => pair.Value == 0).Select(pair => pair.Key));
        var order = new List<int>(nodes.Count);
        while (ready.TryDequeue(out var node))
        {
            order.Add(node);
            foreach (var target in outgoing[node])
                if (--indegrees[target] == 0) ready.Enqueue(target);
        }
        if (order.Count != nodes.Count) throw new SignalTopologyException(SignalTopologyRejection.InstantaneousCycle, "Instantaneous signal cycle.");
        return order.ToArray();
    }
}
