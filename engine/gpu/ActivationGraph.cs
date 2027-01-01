using CuriousContraptions.Abstractions;
using System;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Gpu;

/// <summary>One edge as its target reads it: the source node's slot, the terminal and the declared input it arrives at.</summary>
internal readonly record struct ActivationInputEdge(int Source, SignalTerminal Terminal, int Ordinal);

/// <summary>One edge as its source feeds it.</summary>
internal readonly record struct ActivationOutputEdge(int Target, SignalTerminal Terminal, int Ordinal);

/// <summary>The admitted declaration of one compiled network: its nodes by ascending identity (a node's slot), their routes, their edges
/// in both directions, the order that evaluates every node after its same-tick sources, and the timer and memory row of each node.</summary>
internal sealed class ActivationGraph
{
    private readonly Dictionary<ActivationNodeId, int> _slots;
    private readonly Dictionary<(ActivationSensor Sensor, ulong Id), int> _sensors = [];
    private readonly int[] _timerSlots, _memorySlots;
    private readonly bool[] _keeps;
    private readonly ActivationInputEdge[][] _inputs;
    private readonly ActivationOutputEdge[][] _outputs;

    public ActivationGraph(ReadOnlySpan<ActivationNodeDeclaration> nodes, ReadOnlySpan<ActivationEdge> edges, uint substeps)
    {
        _ = ActivationTime.Boundary(new(0), substeps); Substeps = substeps;
        Nodes = nodes.ToArray();
        Array.Sort(Nodes, static (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        Routes = new ActivationNodeRoute[Nodes.Length];
        _slots = new(Nodes.Length);
        for (var slot = 0; slot < Nodes.Length; slot++) Routes[slot] = Admit(slot);
        _timerSlots = Rows(static route => route.Input == ActivationInput.Timer, out var timers);
        _memorySlots = Rows(static route => route.HasMemory, out var memory);
        Timers = timers.Select(node => new ActivationTimerDeclaration(node.Id, node.DurationTicks, node.Completion, node.Boundary,
            node.ElapsedSignal)).ToArray();
        foreach (var timer in Timers) timer.Validate();
        MemoryNodes = memory;
        Edges = edges.ToArray();
        Array.Sort(Edges, static (a, b) => a.Source != b.Source ? a.Source.Value.CompareTo(b.Source.Value) :
            a.Target != b.Target ? a.Target.Value.CompareTo(b.Target.Value) :
            a.Input != b.Input ? a.Input.CompareTo(b.Input) : a.InputOrdinal.CompareTo(b.InputOrdinal));
        Order = AdmitEdges();
        _inputs = Nodes.Select(node => Edges.Where(edge => edge.Target == node.Id)
            .Select(edge => new ActivationInputEdge(_slots[edge.Source], Terminal(edge), edge.InputOrdinal)).ToArray()).ToArray();
        _outputs = Nodes.Select(node => Edges.Where(edge => edge.Source == node.Id)
            .Select(edge => new ActivationOutputEdge(_slots[edge.Target], Terminal(edge), edge.InputOrdinal)).ToArray()).ToArray();
        foreach (var slot in Enumerable.Range(0, Nodes.Length))
            if (Routes[slot].Input == ActivationInput.FollowLevel && _inputs[slot].Length != 1)
                throw new ArgumentException("A level activation follows exactly one level source.");
        _keeps = Routes.Select((route, slot) => !route.Mutable ||
            route.Signal.Resets && !_inputs[slot].Any(input => input.Terminal == SignalTerminal.Reset)).ToArray();
    }

    public uint Substeps { get; }
    public ActivationNodeDeclaration[] Nodes { get; }
    public ActivationNodeRoute[] Routes { get; }
    public ActivationEdge[] Edges { get; }
    public ActivationTimerDeclaration[] Timers { get; }
    public ActivationNodeDeclaration[] MemoryNodes { get; }
    /// <summary>Every node's slot, each after the sources whose output reaches it in the same tick.</summary>
    public int[] Order { get; }

    public ReadOnlySpan<ActivationInputEdge> Inputs(int slot) => _inputs[slot];
    public ReadOnlySpan<ActivationOutputEdge> Outputs(int slot) => _outputs[slot];

    /// <summary>The node's slot, or −1 when this network does not declare it.</summary>
    public int Slot(ActivationNodeId id) => _slots.TryGetValue(id, out var slot) ? slot : -1;
    /// <summary>The slot of the node that reads the sensor <paramref name="id"/>, or −1.</summary>
    public int SensorSlot(ActivationSensor sensor, ulong id) => _sensors.TryGetValue((sensor, id), out var slot) ? slot : -1;
    /// <summary>The node's timer row, or −1.</summary>
    public int TimerSlot(int slot) => _timerSlots[slot];
    /// <summary>The node's memory row, or −1.</summary>
    public int MemorySlot(int slot) => _memorySlots[slot];
    /// <summary>Whether the node's latch, once set, stays set for the whole Run: its kind never clears, or clears only on a Reset that no
    /// edge feeds.</summary>
    public bool Keeps(int slot) => _keeps[slot];

    /// <summary>A boolean node's operation over its inputs' levels. An input no edge feeds reads false.</summary>
    public bool Combine(int slot, ReadOnlySpan<ActivationLatch> values)
    {
        Span<bool> levels = stackalloc bool[LogicGateRoutes.MaximumInputs];
        levels.Clear();
        foreach (var input in _inputs[slot]) levels[input.Ordinal] = values[input.Source].Phase == ActivationPhase.Latched;
        _ = LogicGateRoutes.TryGet(Nodes[slot].Operation!.Value, out var operation); // Admission checked the operation.
        return operation.Evaluate(levels[..Nodes[slot].InputCount]);
    }

    /// <summary>The physical identity a node reads through its route's sensor; 0 for a node without one.</summary>
    public ulong SensorId(int slot) => SensorId(Nodes[slot], Routes[slot].Sensor);

    private static ulong SensorId(in ActivationNodeDeclaration node, ActivationSensor sensor) => sensor switch
    {
        ActivationSensor.Contact => node.Trigger.Value,
        ActivationSensor.Orientation => node.Sensor.Value,
        ActivationSensor.Passage => node.Passage.Value,
        ActivationSensor.Integrity => node.Integrity.Value,
        ActivationSensor.None => 0,
        _ => throw new ArgumentOutOfRangeException(nameof(sensor), sensor, null)
    };

    private int[] Rows(Func<ActivationNodeRoute, bool> selects, out ActivationNodeDeclaration[] owners)
    {
        var rows = new int[Nodes.Length];
        var selected = new List<ActivationNodeDeclaration>(16);
        for (var slot = 0; slot < Nodes.Length; slot++)
        {
            rows[slot] = selects(Routes[slot]) ? selected.Count : -1;
            if (rows[slot] >= 0) selected.Add(Nodes[slot]);
        }
        owners = selected.ToArray();
        return rows;
    }

    private ActivationNodeRoute Admit(int slot)
    {
        var node = Nodes[slot];
        if (node.Id.Value == 0 || node.Owner.Value == 0 || !ActivationNodeRoute.TryGet(node.Kind, out var route) ||
            !_slots.TryAdd(node.Id, slot) || !AdmitsTimer(node, route) || !AdmitsSensors(node, route.Sensor, slot) ||
            !AdmitsFields(node, route.Fields))
            throw new ArgumentException("Invalid activation node declaration.");
        if (node.Threshold is { } threshold && threshold.Admit(Substeps) is { } refusal) throw new AdmissionRefusedException(refusal);
        return route;
    }

    private static bool AdmitsTimer(in ActivationNodeDeclaration node, ActivationNodeRoute route) =>
        route.Input == ActivationInput.Timer ||
        ClosedSet.IsDefined(node.Completion) && ClosedSet.IsDefined(node.Boundary) && ClosedSet.IsDefined(node.ElapsedSignal);

    /// <summary>A node names exactly its own route's sensor, and no two nodes read one.</summary>
    private bool AdmitsSensors(in ActivationNodeDeclaration node, ActivationSensor required, int slot)
    {
        foreach (var sensor in Enum.GetValues<ActivationSensor>())
        {
            var id = SensorId(node, sensor);
            if ((id != 0) != (sensor == required && sensor != ActivationSensor.None)) return false;
            if (id != 0 && !_sensors.TryAdd((sensor, id), slot)) return false;
        }
        return true;
    }

    private bool AdmitsFields(in ActivationNodeDeclaration node, ActivationFields fields) =>
        AdmitsRequest(node, fields.HasFlag(ActivationFields.Request)) &&
        (node.DurationTicks == 0 || fields.HasFlag(ActivationFields.Duration)) &&
        (ulong)node.DurationTicks * Substeps <= RunLength.Maximum.PhysicalOrdinalLimit &&
        (node.TargetCount != 0) == fields.HasFlag(ActivationFields.Count) &&
        (node.IntervalTicks != 0) == fields.HasFlag(ActivationFields.Interval) &&
        (node.Supply.Value != 0) == fields.HasFlag(ActivationFields.Supply) &&
        node.Threshold.HasValue == fields.HasFlag(ActivationFields.Threshold) &&
        AdmitsPolarity(node.Edge, fields.HasFlag(ActivationFields.Edge)) &&
        AdmitsOperation(node, fields.HasFlag(ActivationFields.Operation));

    private static bool AdmitsPolarity(EdgePolarity? polarity, bool required) =>
        required ? polarity is { } declared && ClosedSet.IsDefined(declared) : polarity is null;

    private static bool AdmitsOperation(in ActivationNodeDeclaration node, bool required) => required
        ? node.Operation is { } operation && LogicGateRoutes.TryGet(operation, out _) && node.InputCount is >= 2 and <= LogicGateRoutes.MaximumInputs
        : node.Operation is null && node.InputCount == 0;

    private static bool AdmitsRequest(in ActivationNodeDeclaration node, bool required) => required
        ? node.RequestTarget.IsValid && node.RequestOperation is { } request && ClosedSet.IsDefined(request)
        : node.RequestTarget == default && !node.RequestOperation.HasValue;

    private int[] AdmitEdges()
    {
        var links = new HashSet<ActivationEdge>(16);
        foreach (var edge in Edges)
            if (!links.Add(edge) || !AdmitsEdge(edge)) throw new ArgumentException("Unsupported activation edge.");
        return SignalTopology.Validate(
            Nodes.Select((_, slot) => new SignalTopologyNode(slot, Routes[slot].Signal.Delayed)).ToArray(),
            Edges.Select(edge => new SignalTopologyEdge(_slots[edge.Source], _slots[edge.Target], Terminal(edge),
                Routes[_slots[edge.Target]].TakesLevels, edge.InputOrdinal)).ToArray());
    }

    private bool AdmitsEdge(in ActivationEdge edge)
    {
        var source = Slot(edge.Source);
        var target = Slot(edge.Target);
        if (source < 0 || target < 0 || !PortRoles.TryGetInput(edge.Input, out var terminal)) return false;
        var route = Routes[target];
        return Emits(source, route.TakesLevels) && AdmitsTerminal(route, terminal) &&
            edge.InputOrdinal >= 0 && edge.InputOrdinal < Math.Max(1, Nodes[target].InputCount);
    }

    /// <summary>Whether a node has the output an edge needs: a level, or a pulse. A threshold's pulse is its declared crossing.</summary>
    private bool Emits(int slot, bool level)
    {
        var output = Routes[slot].Signal.OutputWhen(Nodes[slot].ElapsedSignal);
        return level ? output == PortSignalKind.Level : output == PortSignalKind.Pulse || Nodes[slot].Threshold?.Crossing is not null;
    }

    private static bool AdmitsTerminal(ActivationNodeRoute route, SignalTerminal terminal) => terminal switch
    {
        SignalTerminal.Input => route.Input is not (ActivationInput.None or ActivationInput.Memory),
        SignalTerminal.Set => route.Signal.Sets,
        SignalTerminal.Reset => route.Signal.Resets,
        SignalTerminal.Output or SignalTerminal.Crossing => false,
        _ => throw new ArgumentOutOfRangeException(nameof(terminal), terminal, null)
    };

    private static SignalTerminal Terminal(in ActivationEdge edge) =>
        PortRoles.TryGetInput(edge.Input, out var terminal) ? terminal : throw new ArgumentException("Unsupported activation edge.");
}
