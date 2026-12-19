using System;
using System.Linq;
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
        for (var i = 0; i < nodes.Length; i++)
        {
            var node = nodes[i];
            if (node.Id.Value == 0 || node.Owner.Value == 0 || !Enum.IsDefined(node.Kind) || !slots.TryAdd(node.Id, i))
                throw new ArgumentException("A supply node requires a unique identity and defined kind.");
            if ((node.Kind == SupplyNodeKind.Source) != (node.Source.Value != 0) ||
                node.Kind == SupplyNodeKind.Source && !sources.Add(node.Source))
                throw new ArgumentException("A source capability requires a unique source.");
            if ((node.Kind == SupplyNodeKind.LogicGate) != node.Operation.HasValue ||
                node.Operation is { } operation && !Enum.IsDefined(operation))
                throw new ArgumentException("A logic capability requires a defined operation.");
            if (node.CoordinateContact is { } contact &&
                (node.Kind != SupplyNodeKind.Contact || contact.Joint.Value == 0 || !Enum.IsDefined(contact.Endpoint)))
                throw new ArgumentException("A coordinate contact requires a defined endpoint and exact joint.");
        }
        ValidateEdges(nodes, edges, slots);
    }

    private static void ValidateEdges(SupplyNodeDeclaration[] nodes, SupplyEdge[] edges, Dictionary<SupplyNodeId, int> slots)
    {
        var seen = new HashSet<SupplyEdge>();
        var consumers = new HashSet<SupplyNodeId>();
        foreach (var edge in edges)
        {
            if (!slots.TryGetValue(edge.Source, out var from) || !slots.TryGetValue(edge.Target, out var to) || from == to ||
                !seen.Add(edge) || nodes[from].Kind == SupplyNodeKind.Consumer || nodes[to].Kind == SupplyNodeKind.Source ||
                (edge.Input != SupplyTerminal.PowerIn && (nodes[to].Kind != SupplyNodeKind.LogicGate ||
                    edge.Input is not (SupplyTerminal.FirstIn or SupplyTerminal.SecondIn))))
                throw new SupplyTopologyException(SupplyTopologyRefusal.InvalidConnection, "Unsupported or duplicate resolved supply edge.");
            if (nodes[to].Kind == SupplyNodeKind.Consumer && !consumers.Add(edge.Target))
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

    public ElectricalSourceId[] UpstreamSources(SupplyNodeId target)
    {
        var seen=new System.Collections.Generic.HashSet<SupplyNodeId>(16);
        var pending=new System.Collections.Generic.Queue<SupplyNodeId>(16); pending.Enqueue(target);
        while(pending.TryDequeue(out var current))
            if(seen.Add(current)) foreach(var edge in Edges) if(edge.Target==current && edge.Input==SupplyTerminal.PowerIn) pending.Enqueue(edge.Source);
        return Nodes.Where(node=>node.Kind==SupplyNodeKind.Source && seen.Contains(node.Id))
            .Select(node=>node.Source).OrderBy(source=>source.Value).ToArray();
    }
}

/// <summary>One immutable, declared electrical graph. Reachability is recomputed from enabled sources each tick.</summary>
public sealed class CompiledSupplyGraph : ICompiledSupplyGraph
{
    private readonly SupplyNodeDeclaration[] _nodes;
    private readonly SupplyEdge[] _edges;
    public ReadOnlySpan<SupplyEdge> Edges => _edges;
    private readonly int[] _sources;
    private readonly int[] _storageRoutes;
    private readonly int[][] _consumers;
    private readonly int[][] _transmissionConsumers;
    private readonly (PrismaticConstraintId Joint, int Positive, int Negative)[] _commands;
    private readonly (int Source, SupplyTerminal Input)[][] _inputs;
    private readonly int[][] _components;
    private readonly bool[] _cyclic;
    public ReadOnlySpan<SupplyNodeDeclaration> Nodes => _nodes;
    /// <summary>The number of drive slots a resolution closes or opens: every admitted prismatic slot first, then every admitted
    /// revolute slot, each in its table's identity order. A joint without a drive keeps an always-open slot.</summary>
    public int DriveSlots { get; }
    public int TransmissionSlots { get; }
    public CompiledSupplyGraph(ReadOnlySpan<SupplyNodeDeclaration> nodes, ReadOnlySpan<SupplyEdge> edges,
        ReadOnlySpan<ElectricalSourceDeclaration> sources, ReadOnlySpan<PrismaticConstraintDeclaration> prismatics,
        ReadOnlySpan<PrismaticDriveDeclaration> prismaticDrives, ReadOnlySpan<RevoluteConstraintDeclaration> revolutes,
        ReadOnlySpan<RevoluteDriveDeclaration> revoluteDrives, ReadOnlySpan<ElectricalStorageBinding> bindings,
        ReadOnlySpan<EnergyStoreDeclaration> storages, ReadOnlySpan<MechanicalTransmissionDeclaration> transmissions = default)
    {
        try
        {
            _ = new SupplyTopology(nodes.ToArray(), edges.ToArray());
        }
        catch (SupplyTopologyException ex) when (ex.Reason == SupplyTopologyRefusal.NonmonotoneFeedback)
        {
            throw new ArgumentException("A nonmonotone electrical gate lies on a directed cycle.", ex);
        }
        catch (SupplyTopologyException ex)
        {
            throw new ArgumentException(ex.Message, ex);
        }
        _nodes = nodes.ToArray(); _edges = edges.ToArray();
        _sources = new int[nodes.Length]; _consumers = new int[nodes.Length][]; _transmissionConsumers = new int[nodes.Length][];
        DriveSlots = prismatics.Length + revolutes.Length;
        TransmissionSlots = transmissions.Length;
        Array.Fill(_sources, -1);
        var slots = new System.Collections.Generic.Dictionary<SupplyNodeId,int>(16);
        var inputs = new System.Collections.Generic.List<(int Source, SupplyTerminal Input)>[nodes.Length];
        var seenConsumers = new System.Collections.Generic.HashSet<SupplyConsumer>(4);
        for (var i=0;i<nodes.Length;i++)
        {
            inputs[i] = new(4);
            (_sources[i], _consumers[i], _transmissionConsumers[i]) = AdmitNode(nodes[i], i, slots, sources, seenConsumers,
                prismatics, prismaticDrives, revolutes, revoluteDrives, transmissions);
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
        AdmitEdges(nodes, edges, slots, inputs);
        _inputs=inputs.Select(list=>list.ToArray()).ToArray();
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
    private static (int SourceSlot, int[] Consumers, int[] TransmissionConsumers) AdmitNode(
        SupplyNodeDeclaration node,
        int slot,
        Dictionary<SupplyNodeId, int> slots,
        ReadOnlySpan<ElectricalSourceDeclaration> sources,
        HashSet<SupplyConsumer> seenConsumers,
        ReadOnlySpan<PrismaticConstraintDeclaration> prismatics,
        ReadOnlySpan<PrismaticDriveDeclaration> prismaticDrives,
        ReadOnlySpan<RevoluteConstraintDeclaration> revolutes,
        ReadOnlySpan<RevoluteDriveDeclaration> revoluteDrives,
        ReadOnlySpan<MechanicalTransmissionDeclaration> transmissions)
    {
        if (!Enum.IsDefined(node.Kind) || !slots.TryAdd(node.Id, slot) ||
            node.Id.Value == 0 || node.Owner.Value == 0)
            throw new ArgumentException("Electrical graph node requires a unique admitted owner and defined kind.");
        if ((node.Kind == SupplyNodeKind.LogicGate) != node.Operation.HasValue ||
            (node.Operation is { } operation && !Enum.IsDefined(operation)))
            throw new ArgumentException("Electrical logic operation is not admitted.");
        if (node.Kind == SupplyNodeKind.Source)
        {
            var sourceIndex = -1;
            for (var s = 0; s < sources.Length; s++)
                if (sources[s].Id == node.Source && sources[s].Owner == node.Owner) sourceIndex = s;
            if (sourceIndex < 0 || !node.Consumers.IsDefaultOrEmpty || !node.Storages.IsDefaultOrEmpty || !node.ContinuousWork.IsDefaultOrEmpty)
                throw new ArgumentException("Electrical source node is not admitted.");
            return (sourceIndex, [], []);
        }
        if (node.Kind is SupplyNodeKind.Contact or SupplyNodeKind.LogicGate)
        {
            if (node.CoordinateContact is { } endpoint &&
                !prismatics.ToArray().Any(joint => joint.Id == endpoint.Joint))
                throw new ArgumentException("A coordinate contact names no admitted joint.");
            if (node.Source != default || !node.Consumers.IsDefaultOrEmpty || !node.Storages.IsDefaultOrEmpty || !node.ContinuousWork.IsDefaultOrEmpty)
                throw new ArgumentException("Electrical contact cannot carry a source or drive consumers.");
            return (-1, [], []);
        }
        var (drives, timed) = AdmitConsumers(node, seenConsumers, prismatics, prismaticDrives, revolutes, revoluteDrives, transmissions);
        return (-1, drives, timed);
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
                if (node.Kind != SupplyNodeKind.Consumer || !found || !targets.TryAdd(storage, node.Id))
                    throw new ArgumentException("A storage consumer requires a unique owned store.");
            }
        var routes = new int[bindings.Length];
        for (var i = 0; i < bindings.Length; i++)
            if (!targets.TryGetValue(bindings[i].Storage, out var route) || route != bindings[i].Route ||
                !slots.TryGetValue(route, out routes[i]))
                throw new ArgumentException("A storage binding requires its exact consumer node.");
        return routes;
    }

    private static int ResolveConsumerSlot(SupplyConsumer consumer,
        ReadOnlySpan<PrismaticConstraintDeclaration> prismatics, ReadOnlySpan<PrismaticDriveDeclaration> prismaticDrives,
        ReadOnlySpan<RevoluteConstraintDeclaration> revolutes, ReadOnlySpan<RevoluteDriveDeclaration> revoluteDrives)
    {
        // A consumer names one owned joint that declares a drive of its kind; its slot is the joint's drive slot.
        var slot = -1;
        var supplied = false;
        switch (consumer.Kind)
        {
            case SupplyConsumerKind.PrismaticDrive:
                for (var c=0;c<prismatics.Length;c++)
                    if (prismatics[c].Id==consumer.PrismaticJoint) slot=c;
                foreach(var drive in prismaticDrives) if(drive.Joint==consumer.PrismaticJoint) supplied=true;
                break;
            case SupplyConsumerKind.RevoluteDrive:
                for (var r=0;r<revolutes.Length;r++)
                    if (revolutes[r].Id==consumer.RevoluteJoint) slot=prismatics.Length+r;
                foreach(var drive in revoluteDrives) if(drive.Joint==consumer.RevoluteJoint) supplied=true;
                break;
            default:
                throw new ArgumentException("Electrical consumer names an undefined drive kind.");
        }
        if (slot<0 || !supplied)
            throw new ArgumentException("Electrical consumer names no driven joint its node owns.");
        return slot;
    }

    private static void AdmitEdges(ReadOnlySpan<SupplyNodeDeclaration> nodes, ReadOnlySpan<SupplyEdge> edges,
        System.Collections.Generic.Dictionary<SupplyNodeId, int> slots,
        System.Collections.Generic.List<(int Source, SupplyTerminal Input)>[] inputs)
    {
        var seenEdges=new System.Collections.Generic.HashSet<SupplyEdge>(16);
        foreach(var edge in edges)
        {
            if(!slots.TryGetValue(edge.Source,out var from) || !slots.TryGetValue(edge.Target,out var to) || from==to ||
                !seenEdges.Add(edge) || nodes[from].Kind==SupplyNodeKind.Consumer || nodes[to].Kind==SupplyNodeKind.Source ||
                (edge.Input != SupplyTerminal.PowerIn &&
                    (nodes[to].Kind != SupplyNodeKind.LogicGate || edge.Input is not (SupplyTerminal.FirstIn or SupplyTerminal.SecondIn))))
                throw new ArgumentException("Electrical graph edge is unsupported or duplicated.");
            inputs[to].Add((from,edge.Input));
        }
    }

    private static (int[] Drives, int[] Transmissions) AdmitConsumers(SupplyNodeDeclaration node, System.Collections.Generic.HashSet<SupplyConsumer> seenConsumers,
        ReadOnlySpan<PrismaticConstraintDeclaration> prismatics, ReadOnlySpan<PrismaticDriveDeclaration> prismaticDrives,
        ReadOnlySpan<RevoluteConstraintDeclaration> revolutes, ReadOnlySpan<RevoluteDriveDeclaration> revoluteDrives,
        ReadOnlySpan<MechanicalTransmissionDeclaration> transmissions)
    {
        if (node.Source != default) throw new ArgumentException("Electrical consumer cannot declare a source.");
        var admitted = new System.Collections.Generic.List<int>(4);
        var timedTransmissions = new System.Collections.Generic.List<int>(2);
        if (!node.Consumers.IsDefaultOrEmpty) foreach (var consumer in node.Consumers)
        {
            if (consumer.Kind == SupplyConsumerKind.MechanicalTransmission)
            {
                var slot = ResolveTransmissionSlot(node.Owner, consumer.TransmissionId, transmissions);
                if (!seenConsumers.Add(consumer))
                    throw new ArgumentException("Electrical consumer names a driven target more than once.");
                timedTransmissions.Add(slot);
            }
            else
            {
                var slot = ResolveConsumerSlot(consumer, prismatics, prismaticDrives, revolutes, revoluteDrives);
                if (!seenConsumers.Add(consumer))
                    throw new ArgumentException("Electrical consumer names a driven joint more than once.");
                admitted.Add(slot);
            }
        }
        return (admitted.ToArray(), timedTransmissions.ToArray());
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

    public ElectricalLogicRead[] NeutralReads() => _nodes.Where(node=>node.Kind==SupplyNodeKind.LogicGate)
        .OrderBy(node=>node.Id.Value).Select(node=>new ElectricalLogicRead(node.Id,node.Owner,ElectricalInputState.Neither,false,false)).ToArray();
    public SupplyResolution Resolve(WorkshopTickControls controls, Func<SupplyNodeId,bool> contactClosed, PhysicsElectricalRead electrical)
    {
        ArgumentNullException.ThrowIfNull(contactClosed);
        if (electrical.Count != controls.SourceEnable.Length)
            throw new ArgumentException("Supply source population differs from controls.");
        var powered = Powered(controls, contactClosed, electrical);
        var sourceCount = controls.SourceEnable.Length;
        var paying = PayingSources(powered, sourceCount);
        var driveSources=new int[DriveSlots][];
        Array.Fill(driveSources, []);
        var closedTransmissions = new bool[TransmissionSlots];
        var logic=new System.Collections.Generic.List<ElectricalLogicRead>(4);
        for(var i=0;i<_nodes.Length;i++)
        {
            if (powered[i] && _consumers[i].Length > 0)
            {
                var payers = Enumerable.Range(0, sourceCount).Where(s => paying[i*sourceCount+s]).ToArray();
                foreach (var consumer in _consumers[i]) driveSources[consumer]=payers;
            }
            foreach (var transmission in _transmissionConsumers[i]) closedTransmissions[transmission] = powered[i];
            if(_nodes[i].Kind==SupplyNodeKind.LogicGate)
                logic.Add(new(_nodes[i].Id,_nodes[i].Owner,
                    (Input(i,SupplyTerminal.FirstIn) ? ElectricalInputState.FirstOnly : ElectricalInputState.Neither) |
                    (Input(i,SupplyTerminal.SecondIn) ? ElectricalInputState.SecondOnly : ElectricalInputState.Neither),
                    Input(i,SupplyTerminal.PowerIn),powered[i]));
        }
        return new(driveSources,_storageRoutes.Select(slot => powered[slot]).ToArray(),logic.OrderBy(row=>row.Node.Value).ToArray(),
            new SupplyOutputRead(_nodes.Select((node, i) => new SupplyOutput(node.Id, powered[i], Input(i, SupplyTerminal.PowerIn))).ToArray()),
            closedTransmissions, _commands.Select(command => new PrismaticCommandInput(command.Joint,
                Command(powered[command.Positive], powered[command.Negative]))).ToArray());
        bool Input(int node, SupplyTerminal socket) => PoweredInput(powered, node, socket);
    }

    /// <summary>Whether node <paramref name="node"/>'s <paramref name="socket"/> has a powered input.</summary>
    private bool PoweredInput(bool[] powered, int node, SupplyTerminal socket) =>
        _inputs[node].Any(edge => edge.Input == socket && powered[edge.Source]);

    /// <summary>Each node's powered state for the candidate tick: a source by its enable and whether it is charged (Multi-Domain §1,
    /// empty source), a contact by its
    /// closure and its PowerIn, and every other node by its rule. Components in evaluation order: every input of a component is settled
    /// before it is visited. A singleton is evaluated once. A cycle holds only monotone rules, so it settles at its least fixed point
    /// from unpowered. No previous tick feeds this candidate's solution.</summary>
    private bool[] Powered(WorkshopTickControls controls, Func<SupplyNodeId,bool> contactClosed, PhysicsElectricalRead electrical)
    {
        var powered = new bool[_nodes.Length];
        var contacts = new bool[_nodes.Length];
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
            if (_nodes[i].Kind==SupplyNodeKind.Contact) contacts[i]=contactClosed(_nodes[i].Id);
        }
        for (var c=0;c<_components.Length;c++)
        {
            var changed = true;
            while (changed)
            {
                changed=false;
                foreach (var i in _components[c])
                    if (!powered[i] && _nodes[i].Kind!=SupplyNodeKind.Source && Active(i)) { powered[i]=true; changed=_cyclic[c]; }
            }
        }
        return powered;
        bool Input(int node, SupplyTerminal socket) => PoweredInput(powered, node, socket);
        bool Active(int i) => _nodes[i].Kind switch
        {
            SupplyNodeKind.Contact => Input(i,SupplyTerminal.PowerIn) && contacts[i],
            SupplyNodeKind.Consumer => Input(i,SupplyTerminal.PowerIn),
            SupplyNodeKind.LogicGate => Input(i,SupplyTerminal.PowerIn) && Evaluate(_nodes[i].Operation!.Value,
                Input(i,SupplyTerminal.FirstIn),Input(i,SupplyTerminal.SecondIn)),
            _ => throw new ArgumentException("Unsupported electrical node.")
        };
    }

    /// <summary>The sources that pay each powered node (Multi-Domain §1, drive request), indexed node × source: only the PowerIn energy
    /// path pays, never a logic gate's FirstIn or SecondIn condition. A source node pays itself; any other powered node is paid by the
    /// union of its powered PowerIn predecessors' payers, settled in the same component order, a cycle at its least fixed point.</summary>
    private bool[] PayingSources(bool[] powered, int sourceCount)
    {
        var paying = new bool[_nodes.Length * sourceCount];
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
                    foreach (var edge in _inputs[i])
                        if (edge.Input==SupplyTerminal.PowerIn && powered[edge.Source])
                            for (var s=0;s<sourceCount;s++)
                                if (paying[edge.Source*sourceCount+s]) changed |= Pay(i, s);
                }
                changed &= _cyclic[c];
            }
        }
        return paying;
        bool Pay(int node, int source)
        {
            if (paying[node*sourceCount+source]) return false;
            paying[node*sourceCount+source] = true;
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

    public static bool Evaluate(LogicGateOperation operation, bool first, bool second) => operation switch
    {
        LogicGateOperation.And => first && second,
        LogicGateOperation.Nand => !(first && second),
        LogicGateOperation.Nor => !(first || second),
        LogicGateOperation.Or => first || second,
        LogicGateOperation.Xor => first != second,
        _ => throw new ArgumentOutOfRangeException(nameof(operation))
    };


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
            switch (row.Lane)
            {
                case CuriousContraptions.Abstractions.RunControlLane.SourceEnable: values[row.LaneIndex] = value.Enable; break;
                case CuriousContraptions.Abstractions.RunControlLane.RevoluteDriveTarget: targets[row.LaneIndex] = value.Scalar; break;
                default: throw new ArgumentOutOfRangeException(nameof(held), row.Lane, "Undefined run-control lane.");
            }
        return new(values) { DriveTarget = targets };
    }
    public static PhysicsTickInputs Compose(ICompiledSupplyGraph graph, WorkshopTickControls controls, Func<SupplyNodeId, bool> contactClosed, PhysicsElectricalRead electrical,
        ReadOnlySpan<AirflowSourceDeclaration> airflow = default, Func<ActivationNodeId, bool>? latched = null)
    {
        var resolved=graph.Resolve(controls,contactClosed,electrical);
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
            StorageRoutes = resolved.StorageRoutes,
            AirflowEnabled = enabled,
            Cuts = controls.Cuts,
            Guides = controls.Guides,
            DriveTarget = controls.DriveTarget,
            TransmissionClosed = resolved.Transmissions,
            PrismaticCommands = resolved.PrismaticCommands
        };
    }
}
