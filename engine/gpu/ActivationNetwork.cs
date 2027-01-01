using CuriousContraptions.Abstractions;
using System;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Gpu;

/// <summary>Uncommitted scheduled state and the pulses whose remaining targets wait for the tick's physics.</summary>
internal sealed class ActivationSchedule(
    ActivationNetwork network, SimulationTick boundary, IPhysicsSceneDeclaration scene,
    ActivationCheckpoint state, ActivationOccurrence[] deferred) : IActivationSchedule
{
    internal ActivationNetwork Network { get; } = network;
    internal SimulationTick Boundary { get; } = boundary;
    internal IPhysicsSceneDeclaration Scene { get; } = scene;
    public ActivationCheckpoint State { get; } = state;
    public ReadOnlySpan<ActivationOccurrence> Deferred => deferred;
}

/// <summary>One compiled C# discrete network. Catalogue parts declare nodes; none owns a clock or callback. A tick has two stages:
/// what earlier ticks already decided (due timers, last tick's integrity occurrences) before its physics, and what its physics and supply
/// decided after it. The second evaluates every node once, after its same-tick sources, so no result depends on declaration order.</summary>
public sealed class ActivationNetwork : IActivationProgram
{
    private readonly ActivationGraph _graph;
    private readonly ActivationSources _sources;
    private readonly ActivationReadValidation _reads;
    private readonly ActivationWork _work;
    private readonly Dictionary<SupplyNodeId, CompiledSignalContact> _contacts;

    public ActivationNetwork(ReadOnlySpan<ActivationNodeDeclaration> nodes, ReadOnlySpan<ActivationEdge> edges,
        uint substeps = 4, ReadOnlySpan<CompiledSignalContact> contacts = default)
    {
        // Owner decision, 20 Oct 2026: no activation-slot limit, and (Story 9R.5b) no instance or connection bound.
        _graph = new(nodes, edges, substeps);
        _contacts = contacts.ToArray().ToDictionary(contact => contact.Contact);
        if (_contacts.Values.Any(contact => !AdmitsContact(contact)))
            throw new ArgumentException("Declared contact must own an admitted activation state.");
        var origins = new ActivationOrigins(_graph);
        _sources = new(_graph, origins);
        _reads = new(_graph, origins);
        _work = new(_graph);
    }

    public uint Substeps => _graph.Substeps;
    public IEnumerable<CompiledSignalContact> Contacts => _contacts.Values.OrderBy(contact => contact.Contact.Value);
    public ReadOnlySpan<ActivationNodeDeclaration> Nodes => _graph.Nodes;
    public ReadOnlySpan<ActivationEdge> Edges => _graph.Edges;

    /// <summary>A fixed contact names no node; any other names one of its owner's nodes, whose kind presents that state.</summary>
    private bool AdmitsContact(CompiledSignalContact contact)
    {
        if (contact.Contact.Value == 0 || contact.Owner.Value == 0) return false;
        if (contact.State is SignalContactState.Open or SignalContactState.Closed) return contact.Node == default;
        var slot = _graph.Slot(contact.Node);
        return slot >= 0 && _graph.Nodes[slot].Owner == contact.Owner && _graph.Routes[slot].Signal.Contact == contact.State;
    }

    public PhysicsActivationRead Clear() => new(_graph.Nodes.Select(ActivationLatch.Clear).ToArray());
    public PhysicsTimerRead ClearTimers() => new(_graph.Timers.Select(timer => ActivationTimerState.Ready(timer.Node)).ToArray());
    /// <summary>The cleared memory rows: nothing counted, no clock running, no hold pending, no passage made, no supply seen.</summary>
    public PhysicsMemoryRead ClearMemory() => new(_graph.MemoryNodes.Select(ActivationMemory.Clear).ToArray());

    /// <summary>The committed memory row of one node that keeps memory.</summary>
    public ActivationMemory Memory(PhysicsMemoryRead values, ActivationNodeId node)
    {
        ValidateMemory(values);
        var slot = _graph.Slot(node);
        return slot >= 0 && _graph.MemorySlot(slot) is >= 0 and var row ? values[row] : throw new ArgumentException("Memory row not found for node.");
    }

    /// <summary>The authored count target selected by exact pulse-count node ID.</summary>
    public uint GetPulseCountTarget(ActivationNodeId node) =>
        _graph.Slot(node) is >= 0 and var slot && _graph.Routes[slot].Input == ActivationInput.Count
            ? _graph.Nodes[slot].TargetCount : throw new ArgumentException("Pulse-count node not found.");

    /// <summary>The exact memory node's committed state: On is Latched with the Set occurrence, Off is Clear.</summary>
    public SimulationMemoryPhase MemoryPhase(PhysicsActivationRead values, ActivationNodeId node)
    {
        _reads.ValidateActivations(values);
        return _graph.Slot(node) is >= 0 and var slot && _graph.Routes[slot].Input == ActivationInput.Memory
            ? values[slot].Phase == ActivationPhase.Latched ? SimulationMemoryPhase.On : SimulationMemoryPhase.Off
            : throw new ArgumentException("Memory node not found.");
    }

    /// <summary>Whether a declared supply contact is closed in the committed state, whatever supply reaches it.</summary>
    public bool ContactClosed(PhysicsActivationRead values, PhysicsTimerRead timers, SupplyNodeId id)
    {
        _reads.ValidatePopulation(values, timers);
        if (!_contacts.TryGetValue(id, out var contact)) throw new ArgumentException("Owner has no declared supplied contact.");
        return contact.State switch
        {
            SignalContactState.Open => false,
            SignalContactState.Closed => true,
            SignalContactState.TimerCounting => timers[_graph.TimerSlot(_graph.Slot(contact.Node))].Phase == ActivationTimerPhase.Counting,
            SignalContactState.Latched or SignalContactState.Asserted =>
                values[_graph.Slot(contact.Node)].Phase == ActivationPhase.Latched,
            _ => throw new InvalidOperationException($"Undefined supplied contact state {contact.State}.")
        };
    }

    public void ValidateMemory(PhysicsMemoryRead memory) => _reads.ValidateMemory(memory);

    public void ValidateRead(ActivationCheckpoint checkpoint, SimulationTick tick, uint substeps, IPhysicsSceneDeclaration scene) =>
        _reads.Validate(checkpoint, tick, substeps, scene);

    /// <summary>The admitted state: everything clear except the levels, which take the state the authored world gives them. A threshold
    /// whose observation already stands at its on level starts asserted, without its hold, and nothing pulses. A threshold over a scalar
    /// that only a tick measures stays clear until the first tick starts it in the same way.</summary>
    public ActivationCheckpoint Admit(ReadOnlySpan<ObservationRead> observations)
    {
        _work.Begin(new(Clear(), ClearTimers(), ClearMemory()));
        var boundary = new SimulationTick(0);
        foreach (var (slot, value) in Observed(observations))
            if (!MeasuredByTick(slot)) StartThreshold(slot, value, boundary);
        Sweep(boundary);
        return _work.Checkpoint() with { Transitions = default };
    }

    private bool MeasuredByTick(int slot) => _graph.Nodes[slot].Threshold!.Value.Observation.MeasuredByTick;

    /// <summary>Gives a threshold its first level from the first value its scalar has. It is a starting state and no crossing: it waits
    /// for no hold, pulses nothing and records no change.</summary>
    private void StartThreshold(int slot, float value, SimulationTick boundary)
    {
        var node = _graph.Nodes[slot];
        if (node.Threshold!.Value.Reaches(value))
            _work.Values[slot] = ActivationLatch.From(node, Originate(slot, ActivationOccurrenceKind.LevelCrossed, boundary));
    }

    /// <summary>The stage before the electrical and physical solve, over state that earlier ticks committed: each due timer completes, and
    /// each integrity occurrence of the previous tick pulses its node. Their pulses reach the timers that complete before the networks,
    /// and an integrity pulse the physical requests, at once; every other target waits in the returned schedule. A request latched by the
    /// last tick stays latched here, so this tick's physics takes both. The committed checkpoint is not changed.</summary>
    public IActivationSchedule AdvanceScheduled(ActivationCheckpoint committed, SimulationTick boundary, IPhysicsSceneDeclaration scene,
        ReadOnlySpan<IntegrityOccurrenceRead> integrity)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _reads.ValidatePopulation(committed.Activations, committed.Timers);
        ValidateMemory(committed.Memory);
        _work.Begin(committed);
        for (var i = 0; i < _graph.Timers.Length; i++)
        {
            _work.Timers[i] = _work.Timers[i].Complete(_graph.Timers[i], boundary, Substeps, out var elapsed);
            if (elapsed is { } pulse) _work.Arrive(_graph.Slot(pulse.Emitter), pulse);
        }
        _sources.Integrity(integrity, _work, ActivationTime.Boundary(boundary, Substeps), scene);
        var arrivals = _work.Arrivals();
        var deferred = new ActivationOccurrence[arrivals.Length];
        for (var i = 0; i < arrivals.Length; i++)
        {
            deferred[i] = arrivals[i].Pulse;
            _work.Deliver(arrivals[i].Slot, arrivals[i].Pulse, PrecedesPhysics);
        }
        foreach (var slot in _graph.Order) if (!_work.Inbox(slot).IsEmpty) Evaluate(slot, boundary);
        return new ActivationSchedule(this, boundary, scene, _work.Checkpoint(), deferred);
    }

    /// <summary>Whether a scheduled pulse acts on a target before the tick's physics.</summary>
    private static bool PrecedesPhysics(ActivationNodeDeclaration target, ActivationNodeRoute route, ActivationOccurrence pulse) =>
        route.Input == ActivationInput.Timer && target.Boundary == TimerBoundary.BeforeNetworks ||
        route.ClearsEachTick && ActivationOccurrenceRoute.TryGet(pulse.Kind, out var kind) && kind.PrecedesPhysics;

    private static bool FollowsPhysics(ActivationNodeDeclaration target, ActivationNodeRoute route, ActivationOccurrence pulse) =>
        !PrecedesPhysics(target, route, pulse);

    /// <summary>The stage after the physical solve. It takes the supply the candidate world resolves to and that world's value of every
    /// threshold's scalar.</summary>
    public ActivationCheckpoint ConsumeScheduled(IActivationSchedule scheduled, ReadOnlySpan<ContactTriggerRead> events,
        SimulationTick boundary, ReadOnlySpan<OrientationSensorRead> orientations, ReadOnlySpan<PassageSensorRead> passages,
        SupplyOutputRead supply, ReadOnlySpan<ObservationRead> observations)
    {
        if (scheduled is not ActivationSchedule token || token.Network != this || token.Boundary != boundary)
            throw new ArgumentException("Activation schedule differs from its producing network or boundary.");
        var end = ActivationTime.Boundary(boundary, Substeps);
        _work.Begin(token.State);
        // The requests this tick's physics took are spent.
        for (var slot = 0; slot < _graph.Nodes.Length; slot++)
            if (_graph.Routes[slot].ClearsEachTick) _work.Values[slot] = ActivationLatch.Clear(_graph.Nodes[slot]);
        foreach (var pulse in token.Deferred)
        {
            var slot = _graph.Slot(pulse.Emitter);
            if (pulse.Kind == ActivationOccurrenceKind.TimerElapsed) _work.MarkElapsed(slot, pulse.Time);
            _work.Emit(slot, pulse);
            _work.Deliver(slot, pulse, FollowsPhysics);
        }
        _sources.Contacts(events, _work, end, token.Scene);
        _sources.Orientations(orientations, _work, end, token.Scene);
        _sources.Passages(passages, token.State.Memory, _work, end, token.Scene);
        for (var slot = 0; slot < _graph.Nodes.Length; slot++) AdvanceSupplied(slot, supply, boundary);
        foreach (var (slot, pulse) in _work.Arrivals())
        {
            _work.Emit(slot, pulse);
            _work.Deliver(slot, pulse);
        }
        foreach (var (slot, value) in Observed(observations))
            if (boundary.Value == 1 && MeasuredByTick(slot)) StartThreshold(slot, value, boundary);
            else AdvanceThreshold(slot, value, boundary);
        Sweep(boundary);
        return _work.Checkpoint();
    }

    private void Sweep(SimulationTick boundary)
    {
        foreach (var slot in _graph.Order) Evaluate(slot, boundary);
    }

    /// <summary>Pairs every threshold node with its one read of the tick, in node order.</summary>
    private List<(int Slot, float Value)> Observed(ReadOnlySpan<ObservationRead> observations)
    {
        var values = new List<(int Slot, float Value)>(observations.Length);
        foreach (var read in observations)
        {
            var slot = _graph.Slot(read.Node);
            if (slot < 0 || _graph.Nodes[slot].Threshold is null) throw new ArgumentException("Unowned observation read.");
            if (!float.IsFinite(read.Value)) throw new ArgumentException("An observed scalar is not finite.");
            values.Add((slot, read.Value));
        }
        values.Sort(static (a, b) => a.Slot.CompareTo(b.Slot));
        for (var i = 1; i < values.Count; i++)
            if (values[i - 1].Slot == values[i].Slot) throw new ArgumentException("Duplicate observation read.");
        if (values.Count != _graph.Nodes.Count(static node => node.Threshold.HasValue)) throw new ArgumentException("Observation read is missing.");
        return values;
    }

    private ActivationOccurrence Originate(int slot, ActivationOccurrenceKind kind, SimulationTick boundary)
    {
        var node = _graph.Nodes[slot];
        var time = ActivationTime.Boundary(boundary, Substeps);
        return new(kind, node.Id, time, new(new(node.Id.Value), node.Owner, default, time, new(0f), ActivationCauseKind.Node));
    }

    /// <summary>The nodes that watch a supply node of their package: a clock runs while it is powered, an edge node pulses when its power
    /// changes. The first tick of a Run only records the power an edge node finds.</summary>
    private void AdvanceSupplied(int slot, SupplyOutputRead supply, SimulationTick boundary)
    {
        var node = _graph.Nodes[slot];
        if (node.Supply.Value == 0) return;
        var powered = supply.IsPowered(node.Supply);
        ref var row = ref _work.Rows[_graph.MemorySlot(slot)];
        if (node.Edge is not { } polarity) { AdvanceClock(slot, powered, ref row, boundary); return; }
        var changed = powered != row.Previous && boundary.Value > 1;
        row = row with { Previous = powered };
        if (changed && EdgePolarities.Selects(polarity, powered))
            _work.Arrive(slot, Originate(slot, ActivationOccurrenceKind.SupplyEdge, boundary));
    }

    private void AdvanceClock(int slot, bool powered, ref ActivationMemory row, SimulationTick boundary)
    {
        if (!powered)
        {
            row = row with { Phase = OscillatorPhase.Stopped, DueTick = 0 };
            return;
        }
        var interval = _graph.Nodes[slot].IntervalTicks;
        if (row.Phase == OscillatorPhase.Stopped)
            row = row with { Phase = OscillatorPhase.Running, DueTick = checked((boundary.Value <= 1 ? 0 : boundary.Value) + interval) };
        if (boundary.Value != row.DueTick) return;
        row = row with { Count = checked(row.Count + 1), DueTick = checked(row.DueTick + interval) };
        _work.Arrive(slot, Originate(slot, ActivationOccurrenceKind.OscillatorTick, boundary));
    }

    /// <summary>One threshold's rule for one tick. The change a contrary value asks for waits until its hold after the last tick that did
    /// not ask for it; a tick that stops asking drops the wait. After a release the re-arm level blocks the next assertion.</summary>
    private void AdvanceThreshold(int slot, float value, SimulationTick boundary)
    {
        var threshold = _graph.Nodes[slot].Threshold!.Value;
        ref var row = ref _work.Rows[_graph.MemorySlot(slot)];
        var asserted = _work.Values[slot].Phase == ActivationPhase.Latched;
        var blocked = row.Previous && !threshold.Rearms(value);
        if (!(asserted ? threshold.Releases(value) : !blocked && threshold.Reaches(value)))
        {
            row = row with { DueTick = 0, Previous = blocked };
            return;
        }
        var due = row.DueTick != 0 ? row.DueTick
            : checked(boundary.Value - 1 + (asserted ? threshold.ReleaseHoldTicks : threshold.AssertHoldTicks));
        if (boundary.Value < due)
        {
            row = row with { DueTick = due, Previous = blocked };
            return;
        }
        row = row with { DueTick = 0, Previous = asserted && !threshold.Rearms(value) };
        var crossing = Originate(slot, ActivationOccurrenceKind.LevelCrossed, boundary);
        _work.SetLevel(slot, !asserted, crossing, value);
        if (threshold.Pulses(!asserted)) _work.Deliver(slot, crossing);
    }

    private void Evaluate(int slot, SimulationTick boundary)
    {
        switch (_graph.Routes[slot].Input)
        {
            case ActivationInput.FirstOccurrence: TakeFirst(slot); break;
            case ActivationInput.Count: Count(slot); break;
            case ActivationInput.Timer: TriggerTimer(slot); break;
            case ActivationInput.Memory: Remember(slot); break;
            case ActivationInput.FollowLevel: Follow(slot); break;
            case ActivationInput.CombineLevels: Combine(slot, boundary); break;
            case ActivationInput.None: break; // A source, a clock or a threshold takes no input.
            default: throw new InvalidOperationException($"Undefined activation input {_graph.Routes[slot].Input}.");
        }
    }

    private void TakeFirst(int slot)
    {
        var inbox = _work.Inbox(slot);
        if (!inbox.IsEmpty && _work.Values[slot].Phase == ActivationPhase.Clear)
            _work.Values[slot] = ActivationLatch.From(_graph.Nodes[slot], inbox[0].Occurrence);
    }

    /// <summary>Resolves a tick's count and reset requests once: any reset leaves the count at 0 with nothing emitted; otherwise each input
    /// counts until the target, and reaching it emits once.</summary>
    private void Count(int slot)
    {
        var node = _graph.Nodes[slot];
        ref var row = ref _work.Rows[_graph.MemorySlot(slot)];
        var inbox = _work.Inbox(slot);
        foreach (var input in inbox)
            if (input.Terminal == SignalTerminal.Reset)
            {
                row = ActivationMemory.Clear(node);
                _work.Values[slot] = ActivationLatch.Clear(node);
                return;
            }
        foreach (var input in inbox)
        {
            if (row.Count == node.TargetCount) return;
            row = row with { Count = row.Count + 1, Last = input.Occurrence.Time };
            if (row.Count != node.TargetCount) continue;
            var reached = new ActivationOccurrence(ActivationOccurrenceKind.ThresholdReached, node.Id, input.Occurrence.Time, input.Occurrence.Cause);
            _work.Emit(slot, reached);
            _work.Deliver(slot, reached);
        }
    }

    private void TriggerTimer(int slot)
    {
        var index = _graph.TimerSlot(slot);
        foreach (var input in _work.Inbox(slot))
            if (!_work.WasBusy(slot, input.Occurrence.Time))
                _work.Timers[index] = _work.Timers[index].Trigger(_graph.Timers[index], input.Occurrence, Substeps);
    }

    /// <summary>A memory node's requests of a tick resolve once: any Reset dominates, otherwise the earliest Set, otherwise it holds.</summary>
    private void Remember(int slot)
    {
        ActivationOccurrence? set = null;
        var reset = false;
        foreach (var input in _work.Inbox(slot))
            if (input.Terminal == SignalTerminal.Reset) reset = true;
            else set ??= input.Occurrence;
        var on = _work.Values[slot].Phase == ActivationPhase.Latched;
        if (reset && on) _work.SetLevel(slot, false, default);
        else if (!reset && !on && set is { } setBy) _work.SetLevel(slot, true, setBy);
    }

    private void Follow(int slot)
    {
        var source = _work.Values[_graph.Inputs(slot)[0].Source];
        _work.Values[slot] = source.Phase == ActivationPhase.Latched
            ? ActivationLatch.From(_graph.Nodes[slot], source.Occurrence) : ActivationLatch.Clear(_graph.Nodes[slot]);
    }

    private void Combine(int slot, SimulationTick boundary)
    {
        var asserted = _graph.Combine(slot, _work.Values);
        if (asserted != (_work.Values[slot].Phase == ActivationPhase.Latched))
            _work.SetLevel(slot, asserted, Originate(slot, ActivationOccurrenceKind.LevelCombined, boundary));
    }
}
