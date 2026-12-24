using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Signal;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace CuriousContraptions.Gpu;

/// <summary>One pulse waiting at a node: the terminal it arrived at and the occurrence it carries.</summary>
internal readonly record struct ActivationDelivery(SignalTerminal Terminal, ActivationOccurrence Occurrence);

/// <summary>One network's working state for one evaluation, sized once from its graph and refilled by <see cref="Begin"/>, so a
/// discarded candidate leaves nothing behind. Nothing here is committed: the network returns copies.</summary>
internal sealed class ActivationWork
{
    private static readonly Comparison<(int Slot, ActivationOccurrence Pulse)> ArrivalOrder = static (a, b) => Compare(a.Pulse, b.Pulse);
    private static readonly Comparison<ActivationDelivery> DeliveryOrder = static (a, b) => Compare(a.Occurrence, b.Occurrence);
    private readonly ActivationGraph _graph;
    private readonly List<ActivationDelivery>[] _inboxes;
    private readonly List<(int Slot, ActivationOccurrence Pulse)> _arrivals = new(32);
    private readonly List<ActivationTransition> _transitions = new(32);
    private readonly ActivationTime?[] _elapsed;

    public ActivationWork(ActivationGraph graph)
    {
        _graph = graph;
        Values = new ActivationLatch[graph.Nodes.Length];
        Timers = new ActivationTimerState[graph.Timers.Length];
        Rows = new ActivationMemory[graph.MemoryNodes.Length];
        _elapsed = new ActivationTime?[graph.Nodes.Length];
        _inboxes = new List<ActivationDelivery>[graph.Nodes.Length];
        for (var slot = 0; slot < _inboxes.Length; slot++) _inboxes[slot] = new(2);
    }

    public ActivationLatch[] Values { get; }
    public ActivationTimerState[] Timers { get; }
    public ActivationMemory[] Rows { get; }

    public void Begin(ActivationCheckpoint checkpoint)
    {
        for (var slot = 0; slot < Values.Length; slot++) Values[slot] = checkpoint.Activations[slot];
        for (var i = 0; i < Timers.Length; i++) Timers[i] = checkpoint.Timers[i];
        for (var i = 0; i < Rows.Length; i++) Rows[i] = checkpoint.Memory[i];
        foreach (var inbox in _inboxes) inbox.Clear();
        _arrivals.Clear(); _transitions.Clear(); Array.Clear(_elapsed);
    }

    public ActivationCheckpoint Checkpoint() =>
        new(new(Values), new(Timers), new(Rows), new(CollectionsMarshal.AsSpan(_transitions)));

    /// <summary>Queues a pulse of a node that no signal input feeds.</summary>
    public void Arrive(int slot, ActivationOccurrence pulse) => _arrivals.Add((slot, pulse));

    /// <summary>The queued pulses, earliest first, then by emitter, cause body and collider.</summary>
    public ReadOnlySpan<(int Slot, ActivationOccurrence Pulse)> Arrivals()
    {
        _arrivals.Sort(ArrivalOrder);
        return CollectionsMarshal.AsSpan(_arrivals);
    }

    /// <summary>The pulses waiting at a node, in the same order.</summary>
    public ReadOnlySpan<ActivationDelivery> Inbox(int slot)
    {
        _inboxes[slot].Sort(DeliveryOrder);
        return CollectionsMarshal.AsSpan(_inboxes[slot]);
    }

    /// <summary>Hands a pulse to each target that takes pulses and that <paramref name="reaches"/> selects.</summary>
    public void Deliver(int slot, in ActivationOccurrence pulse, Func<ActivationNodeDeclaration, ActivationNodeRoute, ActivationOccurrence, bool>? reaches = null)
    {
        foreach (var output in _graph.Outputs(slot))
        {
            var route = _graph.Routes[output.Target];
            if (!route.TakesLevels && (reaches is null || reaches(_graph.Nodes[output.Target], route, pulse)))
                _inboxes[output.Target].Add(new(output.Terminal, pulse));
        }
    }

    /// <summary>Records a node's pulse: its first latches the node, and every one is a transition of the tick.</summary>
    public void Emit(int slot, in ActivationOccurrence pulse)
    {
        if (Values[slot].Phase == ActivationPhase.Clear) Values[slot] = ActivationLatch.From(_graph.Nodes[slot], pulse);
        else if (!ActivationOccurrenceRoute.TryGet(pulse.Kind, out var route) || !route.Repeats)
            throw new ArgumentException("Duplicate source emission.");
        var row = _graph.MemorySlot(slot);
        _transitions.Add(new(ActivationTransitionKind.Emitted, pulse.Emitter, pulse, row >= 0 ? Rows[row].Count : 0, ActivationPhase.Latched));
    }

    /// <summary>Sets a node's level, asserted by <paramref name="occurrence"/> or released, and records the change.</summary>
    public void SetLevel(int slot, bool asserted, in ActivationOccurrence occurrence, float observed = 0f)
    {
        var node = _graph.Nodes[slot];
        Values[slot] = asserted ? ActivationLatch.From(node, occurrence) : ActivationLatch.Clear(node);
        _transitions.Add(new(ActivationTransitionKind.LevelChanged, node.Id, asserted ? occurrence : default, 0, Values[slot].Phase, observed));
    }

    /// <summary>Marks when a timer elapsed within this tick: it was still counting at any earlier time, so an earlier input finds it busy.</summary>
    public void MarkElapsed(int slot, ActivationTime time) => _elapsed[slot] = time;
    public bool WasBusy(int slot, ActivationTime time) => _elapsed[slot] is { } elapsed && time < elapsed;

    private static int Compare(in ActivationOccurrence a, in ActivationOccurrence b)
    {
        var time = a.Time.CompareTo(b.Time);
        if (time != 0) return time;
        var emitter = a.Emitter.Value.CompareTo(b.Emitter.Value);
        if (emitter != 0) return emitter;
        var body = a.Cause.Body.Value.CompareTo(b.Cause.Body.Value);
        return body != 0 ? body : a.Cause.Collider.Value.CompareTo(b.Cause.Collider.Value);
    }
}
