using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CuriousContraptions.Abstractions.Signal;

/// <summary>Why a signal graph is refused. <see cref="LevelFanIn"/>: a further delivery into an input that follows a level.
/// <see cref="LevelOntoPulses"/>: a level into an input that already receives pulses.</summary>
public enum SignalTopologyRejection { InvalidDelivery, LevelFanIn, InstantaneousCycle, LevelOntoPulses }
public sealed class SignalTopologyException(SignalTopologyRejection reason, string message) : ArgumentException(message)
{
    public SignalTopologyRejection Reason { get; } = reason;
}

public readonly record struct SignalTopologyNode(int Slot, bool Delayed);
public readonly record struct SignalTopologyEdge(int SourceSlot, int TargetSlot, SignalTerminal Input, bool Level, int InputOrdinal = 0);

/// <summary>Why one more delivery does not fit a signal graph, and the slots that make it so: the input's present sources for
/// <see cref="SignalTopologyRejection.LevelFanIn"/> and <see cref="SignalTopologyRejection.LevelOntoPulses"/>, the loop for
/// <see cref="SignalTopologyRejection.InstantaneousCycle"/>, and none for a delivery no graph admits.</summary>
public readonly record struct SignalEdgeRefusal(SignalTopologyRejection Reason, ImmutableArray<int> Slots);

/// <summary>The signal laws, asked of one more delivery (<see cref="Refusal"/>) on the graph grown so far (<see cref="Add"/>). A delivery
/// that does not fit one graph fits no larger one, so a whole graph is admitted exactly when each delivery fits those before it.</summary>
public sealed class SignalAdmission
{
    private readonly Dictionary<int, SignalTopologyNode> _nodes;
    private readonly HashSet<SignalTopologyEdge> _edges = [];
    private readonly Dictionary<(int Target, SignalTerminal Input, int Ordinal), List<SignalTopologyEdge>> _inputs = [];
    /// <summary>The deliveries that arrive in the tick they leave: a delayed node's output orders nothing.</summary>
    private readonly Dictionary<int, List<int>> _targets = [];
    private readonly Dictionary<int, List<int>> _sources = [];

    public SignalAdmission(IEnumerable<SignalTopologyNode> nodes) => _nodes = nodes.ToDictionary(node => node.Slot);

    public bool Contains(SignalTopologyEdge edge) => _edges.Contains(edge);

    /// <summary>Why <paramref name="edge"/> does not fit the present graph; null when it fits. The graph does not change.</summary>
    public SignalEdgeRefusal? Refusal(SignalTopologyEdge edge)
    {
        if (!_nodes.TryGetValue(edge.SourceSlot, out var source) || !_nodes.ContainsKey(edge.TargetSlot) || edge.InputOrdinal < 0 ||
            SignalTerminals.Direction(edge.Input) != PortDirection.Input || _edges.Contains(edge))
            return new(SignalTopologyRejection.InvalidDelivery, []);
        if (_inputs.TryGetValue((edge.TargetSlot, edge.Input, edge.InputOrdinal), out var present) &&
            (edge.Level || present.Any(delivery => delivery.Level)))
            return new(present.Any(delivery => delivery.Level) ? SignalTopologyRejection.LevelFanIn : SignalTopologyRejection.LevelOntoPulses,
                [.. present.Select(delivery => delivery.SourceSlot)]);
        if (source.Delayed) return null;
        var downstream = Reached(edge.TargetSlot, _targets);
        if (!downstream.Contains(edge.SourceSlot)) return null;
        downstream.IntersectWith(Reached(edge.SourceSlot, _sources));
        return new(SignalTopologyRejection.InstantaneousCycle, [.. downstream.Order()]);
    }

    /// <summary>Adds a delivery that <see cref="Refusal"/> admits.</summary>
    public void Add(SignalTopologyEdge edge)
    {
        if (Refusal(edge) is { } refusal)
            throw new SignalTopologyException(refusal.Reason, refusal.Reason switch
            {
                SignalTopologyRejection.InvalidDelivery => "Invalid or duplicate signal delivery.",
                SignalTopologyRejection.InstantaneousCycle => "Instantaneous signal cycle.",
                SignalTopologyRejection.LevelFanIn or SignalTopologyRejection.LevelOntoPulses => "A level input takes exactly one source.",
                _ => throw new InvalidOperationException($"Undefined signal topology rejection {refusal.Reason}."),
            });
        _edges.Add(edge);
        ListOf(_inputs, (edge.TargetSlot, edge.Input, edge.InputOrdinal)).Add(edge);
        if (_nodes[edge.SourceSlot].Delayed) return;
        ListOf(_targets, edge.SourceSlot).Add(edge.TargetSlot);
        ListOf(_sources, edge.TargetSlot).Add(edge.SourceSlot);
    }

    /// <summary>Every node's slot after each node whose output reaches it in the same tick.</summary>
    public int[] Order()
    {
        var waiting = _nodes.Keys.ToDictionary(slot => slot, slot => _sources.TryGetValue(slot, out var sources) ? sources.Count : 0);
        var ready = new Queue<int>(waiting.Where(pair => pair.Value == 0).Select(pair => pair.Key));
        var order = new List<int>(_nodes.Count);
        while (ready.TryDequeue(out var slot))
        {
            order.Add(slot);
            if (!_targets.TryGetValue(slot, out var targets)) continue;
            foreach (var target in targets)
                if (--waiting[target] == 0) ready.Enqueue(target);
        }
        return order.ToArray();
    }

    private static List<TItem> ListOf<TKey, TItem>(Dictionary<TKey, List<TItem>> lists, TKey key) where TKey : notnull
    {
        if (!lists.TryGetValue(key, out var list)) lists.Add(key, list = []);
        return list;
    }

    private static HashSet<int> Reached(int start, Dictionary<int, List<int>> next)
    {
        var reached = new HashSet<int> { start };
        var pending = new Stack<int>([start]);
        while (pending.TryPop(out var slot))
            if (next.TryGetValue(slot, out var others))
                foreach (var other in others)
                    if (reached.Add(other)) pending.Push(other);
        return reached;
    }
}

/// <summary>Canonical delivery cardinality, instantaneous-cycle admission and evaluation order shared by authoring and workers.</summary>
public static class SignalTopology
{
    /// <summary>Admits the graph and returns its nodes' slots in evaluation order: every node after each node whose output reaches it in
    /// the same tick. A delayed node's output reaches its targets in a later tick, so it orders nothing, and a loop through one, its own
    /// self-edge included, is admitted.</summary>
    public static int[] Validate(IReadOnlyList<SignalTopologyNode> nodes, IReadOnlyList<SignalTopologyEdge> edges)
    {
        var admission = new SignalAdmission(nodes);
        foreach (var edge in edges) admission.Add(edge);
        return admission.Order();
    }
}
