using System;
using System.Linq;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Collections.Generic;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Gpu;

/// <summary>Declared topology shared by physical supply projection and source provenance queries.</summary>
public sealed class SupplyTopology : ISupplyTopology
{
    public System.Collections.Generic.IReadOnlyList<SupplyNodeDeclaration> Nodes { get; }
    public System.Collections.Generic.IReadOnlyList<SupplyEdge> Edges { get; }
    public SupplyTopology(SupplyNodeDeclaration[] nodes, SupplyEdge[] edges)
    {
        Validate(nodes, edges);
        Nodes = Array.AsReadOnly((SupplyNodeDeclaration[])nodes.Clone());
        Edges = Array.AsReadOnly((SupplyEdge[])edges.Clone());
    }
    private static void Validate(SupplyNodeDeclaration[] nodes, SupplyEdge[] edges)
    {
        var slots = new Dictionary<SupplyNodeId, int>();
        var sources = new HashSet<ElectricalSourceId>();
        var stores = new HashSet<EnergyStoreId>();
        for (var i = 0; i < nodes.Length; i++)
        {
            var node = nodes[i];
            if (node.Id.Value == 0 || node.Owner.Value == 0 || !SupplyNodeRoutes.TryGet(node.Kind, out var route) || !slots.TryAdd(node.Id, i))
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
            if (node.CoordinateContact is { } contact &&
                (!route.CarriesCoordinateContact || contact.Joint.Value == 0 || !ClosedSet.IsDefined(contact.Endpoint)))
                throw new ArgumentException("A coordinate contact requires a defined endpoint and exact joint.");
        }
        ValidateEdges(nodes, edges, slots);
        ValidateStoreRoutes(nodes, edges, slots);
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

    /// <summary>D2's two store-route refusals, on every graph any path builds (the editor's, the compiler's and every decoded scene's
    /// supply graph): a node with drive consumers that can reach more than one store node
    /// (<see cref="SupplyTopologyRefusal.DriveStores"/>; D1 gives a drive one store payer), and a storage, continuous-work or
    /// standing-draw consumer that a store node can reach (<see cref="SupplyTopologyRefusal.StoreRouteTarget"/>; a store feeds drives
    /// and reading consumers only).</summary>
    private static void ValidateStoreRoutes(SupplyNodeDeclaration[] nodes, SupplyEdge[] edges, Dictionary<SupplyNodeId, int> slots)
    {
        foreach (var node in nodes)
        {
            var drives = !node.Consumers.IsDefaultOrEmpty;
            var targets = !node.Storages.IsDefaultOrEmpty || !node.ContinuousWork.IsDefaultOrEmpty || node.StandingDraw.Value != 0f;
            if (!drives && !targets) continue;
            var stores = Upstream(node.Id, edges).Count(id => SupplyNodeRoutes.CarriesStore(nodes[slots[id]].Kind));
            if (stores > 1 && drives)
                throw new SupplyTopologyException(SupplyTopologyRefusal.DriveStores, "A drive can be paid by at most one energy store.");
            if (stores > 0 && targets)
                throw new SupplyTopologyException(SupplyTopologyRefusal.StoreRouteTarget,
                    "An energy store on a route feeds drives and reading consumers only, not storage, standing draws or continuous work.");
        }
    }

    private static void ValidateEdges(SupplyNodeDeclaration[] nodes, SupplyEdge[] edges, Dictionary<SupplyNodeId, int> slots)
    {
        var seen = new HashSet<SupplyEdge>();
        var consumers = new HashSet<SupplyNodeId>();
        foreach (var edge in edges)
        {
            if (!slots.TryGetValue(edge.Source, out var from) || !slots.TryGetValue(edge.Target, out var to) || from == to ||
                !seen.Add(edge) || !SupplyNodeRoutes.Connects(nodes[from].Kind, nodes[to].Kind, edge.Input) ||
                !DeclaredOrdinal(edge, nodes[to]))
                throw new SupplyTopologyException(SupplyTopologyRefusal.InvalidConnection, "Unsupported or duplicate resolved supply edge.");
            if (SupplyNodeRoutes.TryGet(nodes[to].Kind, out var target) && target.SinglySupplied && !consumers.Add(edge.Target))
                throw new SupplyTopologyException(SupplyTopologyRefusal.InputSupplied, "Consumer already has a supplier.");
        }
        var predecessors = nodes.Select(node => edges.Where(edge => edge.Target == node.Id)
            .Select(edge => slots[edge.Source]).ToArray()).ToArray();
        foreach (var component in SupplyCycles.Components(predecessors))
            if (SupplyCycles.Cyclic(component, predecessors) && component.Any(slot => !SupplyCycles.Monotone(nodes[slot].Operation)))
            {
                var loop = component.Select(slot => nodes[slot].Owner).Where(owner => owner.Value != 0).Distinct().OrderBy(owner => owner.Value).ToArray();
                if (loop.Length > 0)
                {
                    const int LoopPartsNamed = 4;
                    var named = string.Join(", ", loop.Take(LoopPartsNamed).Select(owner => owner.Value));
                    var rest = loop.Length > LoopPartsNamed ? $" and {loop.Length - LoopPartsNamed} more." : ".";
                    throw new SupplyTopologyException(SupplyTopologyRefusal.NonmonotoneFeedback,
                        $"Break the wire loop through parts {named}{rest} This gate's output cannot feed its own inputs.");
                }
                throw new SupplyTopologyException(SupplyTopologyRefusal.NonmonotoneFeedback,
                    "Break the wire loop through the nonmonotone supply capability.");
            }
    }

    /// <summary>Whether an edge's input ordinal names one of its target's declared inputs on an Input terminal, and is 0 on every other
    /// terminal.</summary>
    private static bool DeclaredOrdinal(SupplyEdge edge, SupplyNodeDeclaration target) =>
        edge.Input == SupplyTerminal.Input ? (uint)edge.InputOrdinal < (uint)target.InputCount : edge.InputOrdinal == 0;

    public ElectricalSourceId[] UpstreamSources(SupplyNodeId target)
    {
        var upstream = Upstream(target, Edges);
        return Nodes.Where(node => SupplyNodeRoutes.CarriesSource(node.Kind) && upstream.Contains(node.Id))
            .Select(node => node.Source).OrderBy(source => source.Value).ToArray();
    }

    /// <summary>Every node with a PowerIn path over <paramref name="edges"/> to <paramref name="target"/>, the target included: the one
    /// walk the upstream source read and the store-route refusals use.</summary>
    private static HashSet<SupplyNodeId> Upstream(SupplyNodeId target, IReadOnlyList<SupplyEdge> edges)
    {
        var seen = new HashSet<SupplyNodeId>(16);
        var pending = new Queue<SupplyNodeId>(16); pending.Enqueue(target);
        while (pending.TryDequeue(out var current))
            if (seen.Add(current)) foreach (var edge in edges) if (edge.Target == current && edge.Input == SupplyTerminal.PowerIn) pending.Enqueue(edge.Source);
        return seen;
    }
}

/// <summary>One immutable, declared electrical graph. Reachability is recomputed from enabled sources each tick.</summary>
public sealed class CompiledSupplyGraph : ICompiledSupplyGraph
{
    private readonly SupplyNodeDeclaration[] _nodes;
    private readonly SupplyEdge[] _edges;
    public ReadOnlySpan<SupplyEdge> Edges => _edges;
    private readonly int[] _sources;
    private readonly int[] _stores;
    private readonly float[] _storeCapacities;
    private readonly int[] _storageRoutes;
    private readonly int[] _standingDrawRoutes;
    private readonly int[][] _consumers;
    private readonly int[][] _transmissionConsumers;
    private readonly (PrismaticConstraintId Joint, int Positive, int Negative)[] _commands;
    private readonly (int Source, SupplyTerminal Input, int Ordinal)[][] _inputs;
    /// <summary>Each logic node's last resolved powered words, reused while its powered set is unchanged so a steady tick allocates no
    /// words. A slot is written with a complete immutable value, so a racing reader sees one whole value or the other, never a mix.
    /// </summary>
    private readonly ImmutableArray<uint>[] _words;
    private readonly int[][] _components;
    private readonly bool[] _cyclic;
    private readonly PowerLaw[] _laws;
    private readonly LogicGateRoute?[] _gates;
    public ReadOnlySpan<SupplyNodeDeclaration> Nodes => _nodes;
    /// <summary>The number of drive slots a resolution closes or opens: every admitted prismatic slot first, then every admitted
    /// revolute slot, each in its table's identity order. A joint without a drive keeps an always-open slot.</summary>
    public int DriveSlots { get; }
    public int TransmissionSlots { get; }
    public CompiledSupplyGraph(ReadOnlySpan<SupplyNodeDeclaration> nodes, ReadOnlySpan<SupplyEdge> edges,
        ReadOnlySpan<ElectricalSourceDeclaration> sources, ReadOnlySpan<PrismaticConstraintDeclaration> prismatics,
        ReadOnlySpan<PrismaticDriveDeclaration> prismaticDrives, ReadOnlySpan<RevoluteConstraintDeclaration> revolutes,
        ReadOnlySpan<RevoluteDriveDeclaration> revoluteDrives, ReadOnlySpan<ElectricalStorageBinding> bindings,
        ReadOnlySpan<EnergyStoreDeclaration> storages, ReadOnlySpan<MechanicalTransmissionDeclaration> transmissions = default,
        ReadOnlySpan<StandingDrawBinding> standingDraws = default)
    {
        // Every typed topology refusal (an invalid edge, a doubly supplied input, the D2 store routes) reaches the caller as itself,
        // except NonmonotoneFeedback, which keeps the graph's S5 message.
        SupplyTopology topology;
        try
        {
            topology = new SupplyTopology(nodes.ToArray(), edges.ToArray());
        }
        catch (SupplyTopologyException ex) when (ex.Reason == SupplyTopologyRefusal.NonmonotoneFeedback)
        {
            throw new ArgumentException("A nonmonotone electrical gate lies on a directed cycle.", ex);
        }
        _nodes = nodes.ToArray(); _edges = edges.ToArray();
        _sources = new int[nodes.Length]; _consumers = new int[nodes.Length][]; _transmissionConsumers = new int[nodes.Length][];
        _stores = new int[nodes.Length]; _storeCapacities = new float[nodes.Length];
        DriveSlots = prismatics.Length + revolutes.Length;
        TransmissionSlots = transmissions.Length;
        Array.Fill(_sources, -1);
        _laws = new PowerLaw[nodes.Length]; _gates = new LogicGateRoute?[nodes.Length];
        var slots = new System.Collections.Generic.Dictionary<SupplyNodeId,int>(16);
        var inputs = new System.Collections.Generic.List<(int Source, SupplyTerminal Input, int Ordinal)>[nodes.Length];
        var seenConsumers = new System.Collections.Generic.HashSet<SupplyConsumer>(4);
        var context = new AdmissionContext(sources, seenConsumers, prismatics, prismaticDrives, revolutes, revoluteDrives, transmissions);
        for (var i=0;i<nodes.Length;i++)
        {
            inputs[i] = new(4);
            (_sources[i], _consumers[i], _transmissionConsumers[i]) = AdmitNode(nodes[i], i, slots, context, out _laws[i]);
            (_stores[i], _storeCapacities[i]) = StoreSlot(nodes[i], storages);
            _gates[i] = GateOf(nodes[i]);
        }
        // Every declared drive and timed transmission is consumed by exactly one consumer node (uniqueness checked above).
        var commands = new List<(PrismaticConstraintId, int, int)>();
        foreach (var drive in prismaticDrives)
            if (drive.Selection == PrismaticTargetSelection.Directional)
            {
                if (!slots.TryGetValue(drive.Positive, out var positive) || !slots.TryGetValue(drive.Negative, out var negative))
                    throw new ArgumentException("Directional drive names no admitted command node.");
                commands.Add((drive.Joint, positive, negative));
            }
        _commands = commands.ToArray();
        foreach (var drive in prismaticDrives)
            if (!seenConsumers.Contains(SupplyConsumer.Prismatic(drive.Joint)))
                throw new ArgumentException("A declared prismatic drive has no consumer node.");
        foreach (var drive in revoluteDrives)
            if (!seenConsumers.Contains(SupplyConsumer.Revolute(drive.Joint)))
                throw new ArgumentException("A declared revolute drive has no consumer node.");
        foreach (var transmission in transmissions)
            if (transmission.CloseSeconds > 0f && !seenConsumers.Contains(SupplyConsumer.Transmission(transmission.Id)))
                throw new ArgumentException("A declared timed mechanical transmission has no consumer node.");
        _storageRoutes = AdmitStorageTargets(nodes, bindings, storages, slots);
        _standingDrawRoutes = AdmitStandingDraws(nodes, standingDraws, slots, topology);
        AdmitEdges(edges, slots, inputs);
        _inputs=inputs.Select(list=>list.ToArray()).ToArray();
        _words = new ImmutableArray<uint>[nodes.Length];
        var predecessors=_inputs.Select(list=>list.Select(edge=>edge.Source).ToArray()).ToArray();
        _components=SupplyCycles.Components(predecessors);
        _cyclic=new bool[_components.Length];
        for(var c=0;c<_components.Length;c++)
        {
            _cyclic[c]=SupplyCycles.Cyclic(_components[c],predecessors);
            // Connection validation refuses these loops first; reaching here is a defect, never a refusal.
            if(_cyclic[c] && _components[c].Any(i=>!SupplyCycles.Monotone(_nodes[i].Operation)))
                throw new ArgumentException("A nonmonotone electrical gate lies on a directed cycle.");
        }
    }
    /// <summary>The operation row a logic gate node evaluates; null for every other kind (SupplyTopology has refused an undefined one).</summary>
    private static LogicGateRoute? GateOf(SupplyNodeDeclaration node) =>
        node.Operation is { } operation && LogicGateRoutes.TryGet(operation, out var gate) ? gate : null;

    /// <summary>The engine side of each supply node kind: how its declaration is admitted against the physics tables, and the law that
    /// powers it within a tick. One law serves every kind: a node that propagates is powered when its PowerIn is, its contact (if its
    /// row is gated by one) is closed, and its logic operation (if it carries one) holds on its condition inputs. A source does not
    /// propagate; it is powered only by its enable and charge. A store node does not propagate either; its committed store powers it.</summary>
    private sealed record NodeBehaviour(AdmitKind Admit, PowerLaw Law);
    private delegate (int SourceSlot, int[] Consumers, int[] TransmissionConsumers) AdmitKind(SupplyNodeDeclaration node, AdmissionContext context);
    private readonly record struct PowerLaw(bool Propagates, bool GatedByContact);

    private static readonly FrozenDictionary<SupplyNodeKind, NodeBehaviour> Behaviours =
        new Dictionary<SupplyNodeKind, NodeBehaviour>
        {
            [SupplyNodeKind.Source] = new(AdmitSource, new(Propagates: false, GatedByContact: false)),
            [SupplyNodeKind.Contact] = new(AdmitContact, new(Propagates: true, GatedByContact: true)),
            [SupplyNodeKind.Consumer] = new(AdmitConsumers, new(Propagates: true, GatedByContact: false)),
            [SupplyNodeKind.LogicGate] = new(AdmitContact, new(Propagates: true, GatedByContact: false)),
            [SupplyNodeKind.Store] = new(AdmitStore, new(Propagates: false, GatedByContact: false)),
            [SupplyNodeKind.Junction] = new(AdmitContact, new(Propagates: true, GatedByContact: false)),
        }.ToFrozenDictionary();

    /// <summary>Whether node <paramref name="node"/> is powered from its powered inputs under its row's law.</summary>
    private bool Propagates(int node, bool[] powered, bool[] contacts, Span<bool> inputs) =>
        _laws[node].Propagates && PoweredInput(powered, node, SupplyTerminal.PowerIn) &&
        (!_laws[node].GatedByContact || contacts[node]) &&
        (_gates[node] is not { } gate || gate.Evaluate(PoweredInputs(powered, node, inputs)));

    /// <summary>The engine side of each supply consumer kind: the slot its target resolves to, whether that slot is a timed
    /// transmission rather than a drive, and the refusal of a second consumer of the same target.</summary>
    private sealed record ConsumerAdmission(ResolveConsumer Resolve, bool Timed, string Duplicate);
    private delegate int ResolveConsumer(SupplyConsumer consumer, GpuBodyId owner, AdmissionContext context);

    private static readonly FrozenDictionary<SupplyConsumerKind, ConsumerAdmission> ConsumerAdmissions =
        new Dictionary<SupplyConsumerKind, ConsumerAdmission>
        {
            [SupplyConsumerKind.PrismaticDrive] = new(static (consumer, _, context) => PrismaticSlot(consumer, context), Timed: false,
                "Electrical consumer names a driven joint more than once."),
            [SupplyConsumerKind.RevoluteDrive] = new(static (consumer, _, context) => RevoluteSlot(consumer, context), Timed: false,
                "Electrical consumer names a driven joint more than once."),
            [SupplyConsumerKind.MechanicalTransmission] = new(static (consumer, owner, context) =>
                ResolveTransmissionSlot(owner, consumer.TransmissionId, context.Transmissions), Timed: true,
                "Electrical consumer names a driven target more than once."),
        }.ToFrozenDictionary();

    /// <summary>The declared physics tables a node's admission reads.</summary>
    private readonly ref struct AdmissionContext
    {
        public AdmissionContext(ReadOnlySpan<ElectricalSourceDeclaration> sources, HashSet<SupplyConsumer> seenConsumers,
            ReadOnlySpan<PrismaticConstraintDeclaration> prismatics, ReadOnlySpan<PrismaticDriveDeclaration> prismaticDrives,
            ReadOnlySpan<RevoluteConstraintDeclaration> revolutes, ReadOnlySpan<RevoluteDriveDeclaration> revoluteDrives,
            ReadOnlySpan<MechanicalTransmissionDeclaration> transmissions)
        {
            Sources = sources; SeenConsumers = seenConsumers; Prismatics = prismatics; PrismaticDrives = prismaticDrives;
            Revolutes = revolutes; RevoluteDrives = revoluteDrives; Transmissions = transmissions;
        }
        public ReadOnlySpan<ElectricalSourceDeclaration> Sources { get; }
        public HashSet<SupplyConsumer> SeenConsumers { get; }
        public ReadOnlySpan<PrismaticConstraintDeclaration> Prismatics { get; }
        public ReadOnlySpan<PrismaticDriveDeclaration> PrismaticDrives { get; }
        public ReadOnlySpan<RevoluteConstraintDeclaration> Revolutes { get; }
        public ReadOnlySpan<RevoluteDriveDeclaration> RevoluteDrives { get; }
        public ReadOnlySpan<MechanicalTransmissionDeclaration> Transmissions { get; }
    }

    private static (int SourceSlot, int[] Consumers, int[] TransmissionConsumers) AdmitNode(SupplyNodeDeclaration node, int slot,
        Dictionary<SupplyNodeId, int> slots, AdmissionContext context, out PowerLaw law)
    {
        // SupplyTopology has already refused an undefined kind, a missing or repeated identity, a missing owner and an operation on
        // the wrong kind, so only the table's own miss branch stays here.
        if (!Behaviours.TryGetValue(node.Kind, out var behaviour))
            throw new ArgumentException("Electrical graph node requires a unique admitted owner and defined kind.");
        slots.Add(node.Id, slot);
        law = behaviour.Law;
        return behaviour.Admit(node, context);
    }

    private static (int, int[], int[]) AdmitSource(SupplyNodeDeclaration node, AdmissionContext context)
    {
        var sourceIndex = -1;
        for (var s = 0; s < context.Sources.Length; s++)
            if (context.Sources[s].Id == node.Source && context.Sources[s].Owner == node.Owner) sourceIndex = s;
        if (sourceIndex < 0 || !node.Consumers.IsDefaultOrEmpty || !node.Storages.IsDefaultOrEmpty || !node.ContinuousWork.IsDefaultOrEmpty)
            throw new ArgumentException("Electrical source node is not admitted.");
        return (sourceIndex, [], []);
    }

    private static (int, int[], int[]) AdmitContact(SupplyNodeDeclaration node, AdmissionContext context)
    {
        if (node.CoordinateContact is { } endpoint && !context.Prismatics.ToArray().Any(joint => joint.Id == endpoint.Joint))
            throw new ArgumentException("A coordinate contact names no admitted joint.");
        if (node.Source != default || !node.Consumers.IsDefaultOrEmpty || !node.Storages.IsDefaultOrEmpty || !node.ContinuousWork.IsDefaultOrEmpty)
            throw new ArgumentException("Electrical contact cannot carry a source or drive consumers.");
        return (-1, [], []);
    }

    /// <summary>A store node carries only its energy store; SupplyTopology has refused one without a store or with another's.</summary>
    private static (int, int[], int[]) AdmitStore(SupplyNodeDeclaration node, AdmissionContext context)
    {
        if (node.Source != default || !node.Consumers.IsDefaultOrEmpty || !node.Storages.IsDefaultOrEmpty || !node.ContinuousWork.IsDefaultOrEmpty)
            throw new ArgumentException("Electrical store node carries only its store.");
        return (-1, [], []);
    }

    /// <summary>A store node's world store slot and declared capacity: its store's rank by identity among the admitted stores, which is
    /// the order of the world's store rows (their identities ascend with their slots). Every other kind has slot −1.</summary>
    private static (int Slot, float Capacity) StoreSlot(SupplyNodeDeclaration node, ReadOnlySpan<EnergyStoreDeclaration> storages)
    {
        if (!SupplyNodeRoutes.CarriesStore(node.Kind)) return (-1, 0f);
        var (slot, capacity, found) = (0, 0f, false);
        foreach (var store in storages)
        {
            if (store.Id.Value < node.Store.Value) slot++;
            else if (store.Id == node.Store) (capacity, found) = (store.Capacity.Value, true);
        }
        return found ? (slot, capacity) : throw new ArgumentException("A store node names no admitted energy store.");
    }

    private static int[] AdmitStorageTargets(ReadOnlySpan<SupplyNodeDeclaration> nodes,
        ReadOnlySpan<ElectricalStorageBinding> bindings, ReadOnlySpan<EnergyStoreDeclaration> storages,
        Dictionary<SupplyNodeId, int> slots)
    {
        var targets = new Dictionary<EnergyStoreId, SupplyNodeId>();
        foreach (var node in nodes)
            foreach (var storage in node.Storages.IsDefault ? [] : node.Storages)
            {
                var found = false;
                foreach (var declaration in storages)
                    if (declaration.Id == storage) found = true;
                if (!SupplyNodeRoutes.CarriesLoads(node.Kind) || !found || !targets.TryAdd(storage, node.Id))
                    throw new ArgumentException("A storage consumer requires a unique owned store.");
            }
        var routes = new int[bindings.Length];
        for (var i = 0; i < bindings.Length; i++)
            if (!targets.TryGetValue(bindings[i].Storage, out var route) || route != bindings[i].Route ||
                !slots.TryGetValue(route, out routes[i]))
                throw new ArgumentException("A storage binding requires its exact consumer node.");
        return routes;
    }

    /// <summary>Each standing-draw binding's consumer node slot (D5): the binding names a node that declares a standing draw of its
    /// exact power, and a node's draw is bound at most once (the supply plan refuses a second binding of one route). The bound source
    /// is the one source with a PowerIn path to that node, or the binding is refused (<see cref="SupplyTopologyRefusal.StandingDrawSource"/>):
    /// a draw is paid by the source that powers its route, never by one it cannot reach or one of two that can. The compiler derives
    /// the binding (<see cref="WorkshopSupplyCompiler.StandingDrawBindings"/>); admission validates it for every graph, decoded ones included.</summary>
    private static int[] AdmitStandingDraws(ReadOnlySpan<SupplyNodeDeclaration> nodes, ReadOnlySpan<StandingDrawBinding> draws,
        Dictionary<SupplyNodeId, int> slots, SupplyTopology topology)
    {
        var routes = new int[draws.Length];
        for (var i = 0; i < draws.Length; i++)
        {
            if (!slots.TryGetValue(draws[i].Route, out routes[i]) || nodes[routes[i]].StandingDraw != draws[i].Power)
                throw new ArgumentException("A standing-draw binding requires its exact consumer node.");
            var upstream = topology.UpstreamSources(draws[i].Route);
            if (upstream.Length != 1 || upstream[0] != draws[i].Source)
                throw new SupplyTopologyException(SupplyTopologyRefusal.StandingDrawSource,
                    "A standing-draw binding must name the one source its consumer's route reaches.");
        }
        return routes;
    }

    private static int PrismaticSlot(SupplyConsumer consumer, AdmissionContext context)
    {
        var slot = -1;
        var supplied = false;
        for (var c = 0; c < context.Prismatics.Length; c++)
            if (context.Prismatics[c].Id == consumer.PrismaticJoint) slot = c;
        foreach (var drive in context.PrismaticDrives) if (drive.Joint == consumer.PrismaticJoint) supplied = true;
        return DrivenSlot(slot, supplied);
    }

    private static int RevoluteSlot(SupplyConsumer consumer, AdmissionContext context)
    {
        var slot = -1;
        var supplied = false;
        for (var r = 0; r < context.Revolutes.Length; r++)
            if (context.Revolutes[r].Id == consumer.RevoluteJoint) slot = context.Prismatics.Length + r;
        foreach (var drive in context.RevoluteDrives) if (drive.Joint == consumer.RevoluteJoint) supplied = true;
        return DrivenSlot(slot, supplied);
    }

    /// <summary>A consumer names one owned joint that declares a drive of its kind; its slot is the joint's drive slot.</summary>
    private static int DrivenSlot(int slot, bool supplied) =>
        slot >= 0 && supplied ? slot : throw new ArgumentException("Electrical consumer names no driven joint its node owns.");

    /// <summary>Each edge as an input of its target node. SupplyTopology has already refused an unknown endpoint, a self edge, a
    /// duplicate and an edge the node rows do not connect.</summary>
    private static void AdmitEdges(ReadOnlySpan<SupplyEdge> edges, System.Collections.Generic.Dictionary<SupplyNodeId, int> slots,
        System.Collections.Generic.List<(int Source, SupplyTerminal Input, int Ordinal)>[] inputs)
    {
        foreach(var edge in edges) inputs[slots[edge.Target]].Add((slots[edge.Source],edge.Input,edge.InputOrdinal));
    }

    private static (int SourceSlot, int[] Drives, int[] Transmissions) AdmitConsumers(SupplyNodeDeclaration node, AdmissionContext context)
    {
        if (node.Source != default) throw new ArgumentException("Electrical consumer cannot declare a source.");
        var admitted = new List<int>(4);
        var timedTransmissions = new List<int>(2);
        if (!node.Consumers.IsDefaultOrEmpty) foreach (var consumer in node.Consumers)
        {
            if (!ConsumerAdmissions.TryGetValue(consumer.Kind, out var admission))
                throw new ArgumentException("Electrical consumer names an undefined drive kind.");
            var slot = admission.Resolve(consumer, node.Owner, context);
            if (!context.SeenConsumers.Add(consumer)) throw new ArgumentException(admission.Duplicate);
            (admission.Timed ? timedTransmissions : admitted).Add(slot);
        }
        return (-1, admitted.ToArray(), timedTransmissions.ToArray());
    }

    private static int ResolveTransmissionSlot(GpuBodyId owner, MechanicalTransmissionId id,
        ReadOnlySpan<MechanicalTransmissionDeclaration> transmissions)
    {
        for (var i = 0; i < transmissions.Length; i++)
        {
            var transmission = transmissions[i];
            if (transmission.Id == id)
            {
                if (transmission.Owner == owner && transmission.CloseSeconds > 0f) return i;
                break;
            }
        }
        throw new ArgumentException("Electrical consumer names no timed mechanical transmission its node owns.");
    }

    public ElectricalLogicRead[] NeutralReads()
    {
        var reads = new List<ElectricalLogicRead>(4);
        for (var i = 0; i < _nodes.Length; i++)
            if (_gates[i] is not null)
                reads.Add(new(_nodes[i].Id, _nodes[i].Owner, _nodes[i].InputCount, ElectricalLogicRead.Words(new bool[_nodes[i].InputCount]),
                    false, false));
        reads.Sort(static (left, right) => left.Node.Value.CompareTo(right.Node.Value));
        return reads.ToArray();
    }
    public SupplyResolution Resolve(WorkshopTickControls controls, Func<SupplyNodeId,bool> contactClosed, PhysicsElectricalRead electrical,
        PhysicsEnergyStoreRead stores)
    {
        ArgumentNullException.ThrowIfNull(contactClosed);
        if (electrical.Count != controls.SourceEnable.Length)
            throw new ArgumentException("Supply source population differs from controls.");
        var powered = Powered(controls, contactClosed, electrical, stores);
        var sourceCount = controls.SourceEnable.Length;
        var payerCount = sourceCount + stores.Count;
        var paying = Payers(powered, sourceCount, payerCount);
        var driveSources=new int[DriveSlots][];
        Array.Fill(driveSources, []);
        var driveStores = new int[DriveSlots];
        Array.Fill(driveStores, -1);
        var closedTransmissions = new bool[TransmissionSlots];
        var logic=new System.Collections.Generic.List<ElectricalLogicRead>(4);
        // Scratch bounded by the declared maximum (topology validation): on the stack, so a tick allocates none and concurrent solves
        // of one graph share no buffer.
        Span<bool> inputs = stackalloc bool[LogicGateRoutes.MaximumInputs];
        Span<uint> words = stackalloc uint[ElectricalLogicRead.WordCount(LogicGateRoutes.MaximumInputs)];
        for(var i=0;i<_nodes.Length;i++)
        {
            if (powered[i] && _consumers[i].Length > 0)
            {
                var payers = Enumerable.Range(0, sourceCount).Where(s => paying[i*payerCount+s]).ToArray();
                var store = StorePayer(paying, i, sourceCount, payerCount);
                foreach (var consumer in _consumers[i]) (driveSources[consumer], driveStores[consumer]) = (payers, store);
            }
            foreach (var transmission in _transmissionConsumers[i]) closedTransmissions[transmission] = powered[i];
            if(_gates[i] is not null)
                logic.Add(new(_nodes[i].Id,_nodes[i].Owner,_nodes[i].InputCount,
                    PoweredWords(i,PoweredInputs(powered,i,inputs),words),Input(i,SupplyTerminal.PowerIn),powered[i]));
        }
        logic.Sort(static (left, right) => left.Node.Value.CompareTo(right.Node.Value));
        return new(driveSources,driveStores,_storageRoutes.Select(slot => powered[slot]).ToArray(),logic.ToArray(),
            new SupplyOutputRead(_nodes.Select((node, i) => new SupplyOutput(node.Id, powered[i], Input(i, SupplyTerminal.PowerIn))).ToArray()),
            closedTransmissions, _commands.Select(command => new PrismaticCommandInput(command.Joint,
                Command(powered[command.Positive], powered[command.Negative]))).ToArray(),
            _standingDrawRoutes.Select(slot => powered[slot]).ToArray());
        bool Input(int node, SupplyTerminal socket) => PoweredInput(powered, node, socket);
    }

    /// <summary>The world store slot of the one store node that pays node <paramref name="node"/>, or −1. Compilation refuses a drive
    /// that can reach two store nodes (D2), so reaching two here is a defect, never a refusal.</summary>
    private static int StorePayer(bool[] paying, int node, int sourceCount, int payerCount)
    {
        var store = -1;
        for (var p = sourceCount; p < payerCount; p++)
            if (paying[node * payerCount + p])
                store = store < 0 ? p - sourceCount : throw new InvalidOperationException("A drive's route reaches two store nodes.");
        return store;
    }

    /// <summary>Whether node <paramref name="node"/>'s <paramref name="socket"/> has a powered input.</summary>
    private bool PoweredInput(bool[] powered, int node, SupplyTerminal socket)
    {
        foreach (var edge in _inputs[node])
            if (edge.Input == socket && powered[edge.Source]) return true;
        return false;
    }

    /// <summary>Node <paramref name="node"/>'s declared inputs, each powered when any of its edges comes from a powered node, written into
    /// the front of <paramref name="buffer"/>.</summary>
    private ReadOnlySpan<bool> PoweredInputs(bool[] powered, int node, Span<bool> buffer)
    {
        var inputs = buffer[.._nodes[node].InputCount];
        inputs.Clear();
        foreach (var edge in _inputs[node])
            if (edge.Input == SupplyTerminal.Input && powered[edge.Source]) inputs[edge.Ordinal] = true;
        return inputs;
    }

    /// <summary>Logic node <paramref name="node"/>'s powered words for <paramref name="inputs"/>, written through the front of
    /// <paramref name="scratch"/>: its last words when they are unchanged, otherwise a new immutable value it keeps.</summary>
    private ImmutableArray<uint> PoweredWords(int node, ReadOnlySpan<bool> inputs, Span<uint> scratch)
    {
        var words = scratch[..ElectricalLogicRead.WordCount(inputs.Length)];
        ElectricalLogicRead.WriteWords(inputs, words);
        var last = _words[node];
        if (last.AsSpan().SequenceEqual(words)) return last;
        return _words[node] = ImmutableArray.Create<uint>(words);
    }

    /// <summary>Each node's powered state for the candidate tick: a source by its enable and whether it is charged (Multi-Domain §1,
    /// empty source), a store node by whether its committed store passes the payable test (D1), a contact by its closure and its
    /// PowerIn, and every other node by its rule. Components in evaluation order: every input of a component is settled before it is
    /// visited. A singleton is evaluated once. A cycle holds only monotone rules, so it settles at its least fixed point from
    /// unpowered. No previous tick feeds this candidate's solution.</summary>
    private bool[] Powered(WorkshopTickControls controls, Func<SupplyNodeId,bool> contactClosed, PhysicsElectricalRead electrical,
        PhysicsEnergyStoreRead stores)
    {
        var powered = new bool[_nodes.Length];
        var contacts = new bool[_nodes.Length];
        Span<bool> inputs = stackalloc bool[LogicGateRoutes.MaximumInputs];
        for (var i=0;i<_nodes.Length;i++)
        {
            if (_sources[i] >= 0)
            {
                var slot = _sources[i];
                var source = electrical[slot];
                if (source.Id != _nodes[i].Source || source.Owner != _nodes[i].Owner)
                    throw new ArgumentException("Supply source identity changed.");
                powered[i] = controls.SourceEnable[slot] == ElectricalEnable.Enabled && source.Charged;
            }
            if (_stores[i] >= 0) powered[i] = StorePowered(i, stores);
            if (_laws[i].GatedByContact) contacts[i]=contactClosed(_nodes[i].Id);
        }
        for (var c=0;c<_components.Length;c++)
        {
            var changed = true;
            while (changed)
            {
                changed=false;
                foreach (var i in _components[c])
                    if (!powered[i] && Propagates(i, powered, contacts, inputs)) { powered[i]=true; changed=_cyclic[c]; }
            }
        }
        return powered;
    }

    /// <summary>Whether store node <paramref name="node"/>'s committed store passes the payable test against its declared capacity.</summary>
    private bool StorePowered(int node, PhysicsEnergyStoreRead stores)
    {
        var store = stores[_stores[node]];
        if (store.Id != _nodes[node].Store) throw new ArgumentException("Supply store identity changed.");
        return StorePayable.Payable(store.Balance.Available, _storeCapacities[node]);
    }

    /// <summary>The payers of each powered node (Multi-Domain §1, drive request), indexed node × payer: payers 0 to
    /// <paramref name="sourceCount"/> − 1 are the sources and the rest the world's stores by slot. Only the PowerIn energy path pays,
    /// never a logic node's condition inputs. A source node and a store node pay themselves; any other powered node is paid
    /// by the union of its powered PowerIn predecessors' payers, settled in the same component order, a cycle at its least fixed point.</summary>
    private bool[] Payers(bool[] powered, int sourceCount, int payerCount)
    {
        var paying = new bool[_nodes.Length * payerCount];
        for (var c=0;c<_components.Length;c++)
        {
            var changed = true;
            while (changed)
            {
                changed=false;
                foreach (var i in _components[c])
                {
                    if (!powered[i]) continue;
                    if (_sources[i] >= 0) { changed |= Pay(i, _sources[i]); continue; }
                    if (_stores[i] >= 0) { changed |= Pay(i, sourceCount + _stores[i]); continue; }
                    foreach (var edge in _inputs[i])
                        if (edge.Input==SupplyTerminal.PowerIn && powered[edge.Source])
                            for (var p=0;p<payerCount;p++)
                                if (paying[edge.Source*payerCount+p]) changed |= Pay(i, p);
                }
                changed &= _cyclic[c];
            }
        }
        return paying;
        bool Pay(int node, int payer)
        {
            if (paying[node*payerCount+payer]) return false;
            paying[node*payerCount+payer] = true;
            return true;
        }
    }
    private static PrismaticCommand Command(bool positive, bool negative) =>
        (positive, negative) switch
        {
            (true, true) => PrismaticCommand.Conflict,
            (true, false) => PrismaticCommand.Positive,
            (false, true) => PrismaticCommand.Negative,
            _ => PrismaticCommand.Hold
        };

    public static bool Evaluate(LogicGateOperation operation, ReadOnlySpan<bool> inputs) =>
        LogicGateRoutes.TryGet(operation, out var route) ? route.Evaluate(inputs) : throw new ArgumentOutOfRangeException(nameof(operation));


}

public static class TickControlComposition
{
    /// <summary>The tick's run controls: each source's committed enable from <paramref name="electrical"/> and each drive's committed
    /// target from <paramref name="driveTargets"/>, both read from the committed world, overwritten by the <paramref name="held"/>
    /// run-control rows. A held enable or target is committed by the tick, so it persists until a later tick holds another.</summary>
    public static WorkshopTickControls For(PhysicsElectricalRead electrical, PhysicsDriveTargetRead driveTargets,
        System.Collections.Generic.IEnumerable<(RunControlRow Row, RunControlValue Value)> held)
    {
        ArgumentNullException.ThrowIfNull(held);
        var values = new ElectricalEnable[electrical.Count];
        for (var i = 0; i < values.Length; i++) values[i] = electrical[i].Enabled;
        var targets = driveTargets.TargetSpeeds();
        foreach (var (row, value) in held)
            if (!RunControlLanes.TryApply(row, value, values, targets))
                throw new ArgumentOutOfRangeException(nameof(held), row.Lane, "Undefined run-control lane.");
        return new(values) { DriveTarget = targets };
    }
    public static PhysicsTickInputs Compose(ICompiledSupplyGraph graph, WorkshopTickControls controls, Func<SupplyNodeId, bool> contactClosed, PhysicsElectricalRead electrical,
        PhysicsEnergyStoreRead stores, ReadOnlySpan<AirflowSourceDeclaration> airflow = default, Func<ActivationNodeId, bool>? latched = null)
    {
        var resolved=graph.Resolve(controls,contactClosed,electrical,stores);
        var enabled = new bool[airflow.Length];
        for (var i = 0; i < airflow.Length; i++)
        {
            var source = airflow[i];
            var on = source.InitiallyEnabled;
            if (source.Enable is { } enable)
                on |= (latched ?? throw new ArgumentException("Missing airflow latch projection."))(enable);
            enabled[i] = on && (!ContinuousWorkInputs.PaysFromSupply(source.Input.Kind) ||
                resolved.Outputs.IsPowered(source.Input.Electrical));
        }
        return new(controls.SourceEnable,resolved.DriveSources,resolved.Logic)
        {
            DriveStores = resolved.DriveStores,
            StorageRoutes = resolved.StorageRoutes,
            StandingDrawRoutes = resolved.StandingDrawRoutes,
            AirflowEnabled = enabled,
            Cuts = controls.Cuts,
            Guides = controls.Guides,
            DriveTarget = controls.DriveTarget,
            TransmissionClosed = resolved.Transmissions,
            PrismaticCommands = resolved.PrismaticCommands
        };
    }
}
