using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Gpu;

/// <summary>The supply laws, asked of one more edge (<see cref="Refusal"/>) on the graph grown so far (<see cref="Add"/>). Every supply
/// graph passes here: the editor's question for one connection, and each edge of a whole <see cref="SupplyTopology"/>.</summary>
public sealed class SupplyAdmission : ISupplyAdmission
{
    private readonly SupplyNodeDeclaration[] _nodes;
    private readonly Dictionary<SupplyNodeId, int> _slots = [];
    private readonly HashSet<SupplyEdge> _edges = [];
    private readonly List<int>[] _suppliers;
    private readonly List<int>[] _supplied;
    private readonly List<int>[] _powered;
    /// <summary>Per node, every source and store node with a PowerIn path to it, itself included, in node order.</summary>
    private readonly ImmutableSortedSet<int>[] _payers;

    public SupplyAdmission(IReadOnlyList<SupplyNodeDeclaration> nodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        _nodes = [.. nodes];
        ValidateNodes();
        _suppliers = Lists();
        _supplied = Lists();
        _powered = Lists();
        _payers = [.. _nodes.Select((node, slot) => SupplyNodeRoutes.CarriesSource(node.Kind) || SupplyNodeRoutes.CarriesStore(node.Kind)
            ? ImmutableSortedSet.Create(slot) : ImmutableSortedSet<int>.Empty)];
    }

    private List<int>[] Lists() => [.. _nodes.Select(_ => new List<int>())];

    private void ValidateNodes()
    {
        var sources = new HashSet<ElectricalSourceId>();
        var stores = new HashSet<EnergyStoreId>();
        for (var i = 0; i < _nodes.Length; i++)
        {
            var node = _nodes[i];
            if (node.Id.Value == 0 || node.Owner.Value == 0 || !SupplyNodeRoutes.TryGet(node.Kind, out var route) || !_slots.TryAdd(node.Id, i))
                throw new ArgumentException("A supply node requires a unique identity and defined kind.");
            if (route.CarriesSource != (node.Source.Value != 0) ||
                route.CarriesSource && !sources.Add(node.Source))
                throw new ArgumentException("A source capability requires a unique source.");
            if (route.CarriesStore != (node.Store.Value != 0) || route.CarriesStore && !stores.Add(node.Store))
                throw new ArgumentException("A store capability requires a unique energy store.");
            if (node.StandingDraw.Value != 0f &&
                (!route.CarriesLoads || !float.IsFinite(node.StandingDraw.Value) || node.StandingDraw.Value < 0f))
                throw new ArgumentException("A standing draw requires a consumer and a finite positive power.");
            ValidateLogic(node, route);
        }
    }

    /// <summary>A logic capability's declaration (D6): a defined operation exactly on a kind that carries one, and two to
    /// <see cref="LogicGateRoutes.MaximumInputs"/> declared inputs on it, none on any other kind.</summary>
    private static void ValidateLogic(SupplyNodeDeclaration node, SupplyNodeRoute route)
    {
        if (route.CarriesOperation != node.Operation.HasValue ||
            node.Operation is { } operation && !LogicGateRoutes.TryGet(operation, out _) ||
            (route.CarriesOperation ? node.InputCount < 2 : node.InputCount != 0))
            throw new ArgumentException("A logic capability requires a defined operation and two or more declared inputs.");
        if (node.InputCount > LogicGateRoutes.MaximumInputs)
            throw new SupplyTopologyException(SupplyTopologyRefusal.LogicInputsExceeded,
                $"A logic capability declares at most {LogicGateRoutes.MaximumInputs} inputs.");
    }

    public SupplyEdgeRefusal? Refusal(SupplyEdge edge)
    {
        if (!_slots.TryGetValue(edge.Source, out var from) || !_slots.TryGetValue(edge.Target, out var to) ||
            !SupplyNodeRoutes.Connects(_nodes[from].Kind, _nodes[to].Kind, edge.Input) || !DeclaredOrdinal(edge, _nodes[to]))
            return new(SupplyTopologyRefusal.InvalidConnection, []);
        if (_edges.Contains(edge)) return new(SupplyTopologyRefusal.DuplicateConnection, [edge.Source]);
        if (IsSupplied(edge.Target)) return new(SupplyTopologyRefusal.InputSupplied, [_nodes[_suppliers[to][0]].Id]);
        return Feedback(from, to) ?? (edge.Input == SupplyTerminal.PowerIn ? Payment(from, to) : null);
    }

    public bool IsSupplied(SupplyNodeId target) => _slots.TryGetValue(target, out var slot) && _suppliers[slot].Count != 0 &&
        SupplyNodeRoutes.TryGet(_nodes[slot].Kind, out var route) && route.SinglySupplied;

    public void Add(SupplyEdge edge)
    {
        if (Refusal(edge) is { } refusal) throw Refused(refusal);
        var from = _slots[edge.Source];
        var to = _slots[edge.Target];
        _edges.Add(edge);
        _suppliers[to].Add(from);
        _supplied[from].Add(to);
        if (edge.Input != SupplyTerminal.PowerIn) return;
        _powered[from].Add(to);
        foreach (var node in Reached(to, _powered)) _payers[node] = _payers[node].Union(_payers[from]);
    }

    /// <summary>The sources with a PowerIn path to <paramref name="target"/>, in identity order; none for a node the graph does not
    /// have.</summary>
    public ElectricalSourceId[] Sources(SupplyNodeId target) => _slots.TryGetValue(target, out var slot)
        ? [.. _payers[slot].Where(payer => SupplyNodeRoutes.CarriesSource(_nodes[payer].Kind)).Select(payer => _nodes[payer].Source).OrderBy(source => source.Value)]
        : [];

    /// <summary>Whether an edge's input ordinal names one of its target's declared inputs on an Input terminal, and is 0 on every other
    /// terminal.</summary>
    private static bool DeclaredOrdinal(SupplyEdge edge, SupplyNodeDeclaration target) =>
        edge.Input == SupplyTerminal.Input ? (uint)edge.InputOrdinal < (uint)target.InputCount : edge.InputOrdinal == 0;

    /// <summary>Only monotone rules may share a directed cycle: the loop this edge would close, when a gate that more power can switch off
    /// lies on it.</summary>
    private SupplyEdgeRefusal? Feedback(int from, int to)
    {
        var downstream = Reached(to, _supplied);
        if (!downstream.Contains(from)) return null;
        var upstream = Reached(from, _suppliers).ToHashSet();
        var loop = downstream.Where(upstream.Contains).ToArray();
        return loop.All(slot => SupplyCycles.Monotone(_nodes[slot].Operation)) ? null
            : new(SupplyTopologyRefusal.NonmonotoneFeedback, [.. loop.Select(slot => _nodes[slot].Id)]);
    }

    /// <summary>Who may pay (D1, D2, D5), for every consumer the edge would bring the payers of <paramref name="from"/> to, the nearest
    /// first: one store for a drive; one source and no store for a storage, continuous work or a standing draw. A second payer is told
    /// before a store that no such consumer takes.</summary>
    private SupplyEdgeRefusal? Payment(int from, int to)
    {
        if (_payers[from].IsEmpty) return null;
        SupplyEdgeRefusal? store = null;
        foreach (var slot in Reached(to, _powered))
        {
            var node = _nodes[slot];
            var drives = !node.Consumers.IsDefaultOrEmpty;
            var finite = !node.Storages.IsDefaultOrEmpty || !node.ContinuousWork.IsDefaultOrEmpty || node.StandingDraw.Value != 0f;
            if (!drives && !finite) continue;
            var payers = _payers[slot].Union(_payers[from]);
            var stores = payers.Count(payer => SupplyNodeRoutes.CarriesStore(_nodes[payer].Kind));
            if (drives && stores > 1) return new(SupplyTopologyRefusal.DriveStores, [node.Id]);
            if (finite && payers.Count - stores > 1) return new(SupplyTopologyRefusal.ConsumerSources, [node.Id]);
            if (finite && stores > 0) store ??= new(SupplyTopologyRefusal.StoreRouteTarget, [node.Id]);
        }
        return store;
    }

    /// <summary><paramref name="start"/> and every node a path of <paramref name="next"/> leads to, the nearest first.</summary>
    private static List<int> Reached(int start, List<int>[] next)
    {
        var seen = new bool[next.Length];
        seen[start] = true;
        var reached = new List<int> { start };
        for (var i = 0; i < reached.Count; i++)
            foreach (var node in next[reached[i]])
                if (!seen[node])
                {
                    seen[node] = true;
                    reached.Add(node);
                }
        return reached;
    }

    private static SupplyTopologyException Refused(SupplyEdgeRefusal refusal) => new(refusal.Reason, refusal.Reason switch
    {
        SupplyTopologyRefusal.InvalidConnection => "Unsupported resolved supply edge.",
        SupplyTopologyRefusal.DuplicateConnection => "Duplicate resolved supply edge.",
        SupplyTopologyRefusal.InputSupplied => "Consumer already has a supplier.",
        SupplyTopologyRefusal.NonmonotoneFeedback => "A supply loop through an inverting node never settles.",
        SupplyTopologyRefusal.DriveStores => "A drive can be paid by at most one energy store.",
        SupplyTopologyRefusal.ConsumerSources => "A storage, standing draw or continuous work requires at most one potential power source.",
        SupplyTopologyRefusal.StoreRouteTarget =>
            "An energy store on a route feeds drives and reading consumers only, not storage, standing draws or continuous work.",
        SupplyTopologyRefusal.StandingDrawSource or SupplyTopologyRefusal.LogicInputsExceeded or _ =>
            throw new InvalidOperationException($"{refusal.Reason} does not refuse a supply edge."),
    });
}
