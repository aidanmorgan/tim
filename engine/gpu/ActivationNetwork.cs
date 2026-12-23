using CuriousContraptions.Abstractions;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Collections.Frozen;
using System.Linq;
using System.Runtime.CompilerServices;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Gpu;

/// <summary>Uncommitted scheduled state and due occurrences awaiting their post-physics destinations.</summary>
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

/// <summary>One bounded C# discrete network. Catalogue parts declare nodes; none owns a clock or callback.</summary>
public sealed class ActivationNetwork : IActivationProgram
{
    private readonly ActivationNodeDeclaration[] _nodes;
    private readonly ActivationNodeRoute[] _routes;
    private readonly RouteInput[] _inputs;
    private readonly ValidateLatched[] _latched;
    private readonly ActivationEdge[] _edges;
    private readonly System.Collections.Generic.Dictionary<SupplyNodeId, CompiledSignalContact> _contacts;
    private readonly ActivationTimerDeclaration[] _timers;
    private readonly uint _substeps;
    // Declaration data only: the memory-row index of each node (-1 for a node without committed memory).
    private readonly int[] _memorySlots;
    private readonly ActivationNodeDeclaration[] _memoryNodes;
    // Story 9R.5b: Consume's working tables, sized from this compiled network once (per Run, never per tick) instead of stack
    // allocations that grow with an unbounded population. Consume clears each before use; the pending queue grows on demand.
    private readonly ActivationLatch[] _scratchValues;
    private readonly ActivationTimerState[] _scratchTimers;
    private readonly ActivationMemory[] _scratchRows;
    private readonly MemoryRequest[] _memoryCommands;
    private readonly ActivationOccurrence[] _memorySetBy;
    private ActivationOccurrence[] _pending;
    // Story 9A.22: the Physical stage's transitions, cleared at each Consume and copied into its checkpoint.
    private readonly List<ActivationTransition> _transitions = new(32);
    public uint Substeps => _substeps;
    public IEnumerable<CompiledSignalContact> Contacts => _contacts.Values.OrderBy(contact => contact.Contact.Value);
    public ReadOnlySpan<ActivationNodeDeclaration> Nodes => _nodes;
    public ReadOnlySpan<ActivationEdge> Edges => _edges;

    public ActivationNetwork(ReadOnlySpan<ActivationNodeDeclaration> nodes, ReadOnlySpan<ActivationEdge> edges,
        uint substeps = 4, ReadOnlySpan<CompiledSignalContact> contacts = default)
    {
        _ = ActivationTime.Boundary(new(0), substeps); _substeps = substeps;
        // Owner decision, 20 Oct 2026: no activation-slot limit, and (Story 9R.5b) no instance or connection bound.
        _nodes = nodes.ToArray(); _edges = edges.ToArray();
        _contacts = contacts.ToArray().ToDictionary(contact => contact.Contact);
        ValidateContactBindings(contacts.Length);
        Array.Sort(_nodes, (a,b) => a.Id.Value.CompareTo(b.Id.Value));
        _routes = new ActivationNodeRoute[_nodes.Length];
        _inputs = new RouteInput[_nodes.Length];
        _latched = new ValidateLatched[_nodes.Length];
        _timers = ValidateNodeDeclarations();
        _memorySlots = new int[_nodes.Length];
        var memoryNodes = new List<ActivationNodeDeclaration>(16);
        for (var i = 0; i < _nodes.Length; i++)
        {
            _memorySlots[i] = _routes[i].Memory ? memoryNodes.Count : -1;
            if (_memorySlots[i] >= 0) memoryNodes.Add(_nodes[i]);
        }
        _memoryNodes = memoryNodes.ToArray();
        _scratchValues = new ActivationLatch[_nodes.Length];
        _scratchTimers = new ActivationTimerState[_timers.Length];
        _scratchRows = new ActivationMemory[_memoryNodes.Length];
        _memoryCommands = new MemoryRequest[_nodes.Length];
        _memorySetBy = new ActivationOccurrence[_nodes.Length];
        _pending = new ActivationOccurrence[32];
        ValidateEdges();
        Array.Sort(_edges, (a,b) => a.Source != b.Source ? a.Source.Value.CompareTo(b.Source.Value) :
            a.Target != b.Target ? a.Target.Value.CompareTo(b.Target.Value) : a.Input.CompareTo(b.Input));
    }
    private void ValidateContactBindings(int count)
    {
        if (_contacts.Count != count || _contacts.Values.Any(contact => contact.Contact.Value == 0 || !ClosedSet.IsDefined(contact.State) || !_nodes.Any(node => node.Id == contact.Node && node.Owner == contact.Owner &&
                ActivationNodeRoute.TryGet(node.Kind, out var route) && route.Signal.Contact == contact.State)))
            throw new ArgumentException("Declared contact must own an admitted activation state.");
    }

    private ActivationTimerDeclaration[] ValidateNodeDeclarations()
    {
        var triggers = new HashSet<GpuContactTriggerId>(4);
        var sensors = new HashSet<GpuOrientationSensorId>(4);
        var passages = new HashSet<GpuPassageSensorId>(4);
        var loads = new HashSet<GpuContactLoadSensorId>(4);
        var integrity = new HashSet<IntegrityObservationId>(4);
        var timers = new List<ActivationTimerDeclaration>(4);
        for (var i = 0; i < _nodes.Length; i++)
        {
            var node = _nodes[i];
            if (node.Id.Value == 0 || node.Owner.Value == 0 || !ActivationNodeRoute.TryGet(node.Kind, out var route) ||
                (i != 0 && _nodes[i - 1].Id == node.Id) || InvalidTimerEnums(node) ||
                InvalidSensorIdentity(node, route.Sensor, triggers, sensors, passages, loads, integrity) || InvalidNodeState(node, route.Fields))
                throw new ArgumentException("Invalid activation node declaration.");
            _routes[i] = route;
            _inputs[i] = InputRoutes[route.Input];
            _latched[i] = LatchedRoutes[node.Kind];
            if (route.Input == ActivationInput.Timer)
            {
                var timer = new ActivationTimerDeclaration(node.Id, node.DurationTicks, node.Completion, node.Boundary, node.ElapsedSignal);
                timer.Validate();
                timers.Add(timer);
            }
        }
        return timers.ToArray();
    }

    private static bool InvalidTimerEnums(in ActivationNodeDeclaration node) =>
        node.Kind != ActivationNodeKind.Timer &&
        (!ClosedSet.IsDefined(node.Completion) || !ClosedSet.IsDefined(node.Boundary) || !ClosedSet.IsDefined(node.ElapsedSignal));

    private void ValidateEdges()
    {
        var links = new HashSet<ActivationEdge>(16);
        foreach (var edge in _edges)
            if (edge.Source == edge.Target || !links.Add(edge) || !AdmitsEdge(edge))
                throw new ArgumentException("Unsupported activation edge.");
        for (var i = 0; i < _nodes.Length; i++)
            if (_routes[i].Input == ActivationInput.FollowLevel && CountInputs(_nodes[i].Id) != 1)
                throw new ArgumentException("A level activation follows exactly one level source.");
        SignalTopology.Validate(_nodes.Select((node, slot) => new SignalTopologyNode(slot,
            _routes[slot].Signal.Delayed)).ToArray(),
            _edges.Select(edge => new SignalTopologyEdge(Slot(edge.Source), Slot(edge.Target),
                PortRoles.TryGetInput(edge.Input, out var terminal) ? terminal : throw new ArgumentException("Unsupported terminal."),
                _routes[Slot(edge.Source)].Signal.Output == PortSignalKind.Level)).ToArray());
    }

    private int CountInputs(ActivationNodeId target)
    {
        var count = 0;
        foreach (var edge in _edges) if (edge.Target == target) count++;
        return count;
    }

    private bool AdmitsEdge(ActivationEdge edge)
    {
        var source = Slot(edge.Source);
        var target = Slot(edge.Target);
        if (source < 0 || target < 0 || _routes[source].Signal.OutputWhen(_nodes[source].ElapsedSignal) is not { } output) return false;
        var input = _routes[target].Input;
        if (input == ActivationInput.None || (output == PortSignalKind.Level) != (input == ActivationInput.FollowLevel))
            return false;
        // A latch takes its set and reset terminals; every other input takes the plain activation input.
        return PortRoles.TryGetInput(edge.Input, out var terminal) &&
            (terminal == SignalTerminal.Input) != (input == ActivationInput.Memory);
    }

    private static bool InvalidSensorIdentity(ActivationNodeDeclaration node, ActivationSensor sensor,
        HashSet<GpuContactTriggerId> triggers, HashSet<GpuOrientationSensorId> orientations,
        HashSet<GpuPassageSensorId> passages, HashSet<GpuContactLoadSensorId> loads, HashSet<IntegrityObservationId> integrity) =>
        !AdmitsSensor(node.Trigger, sensor == ActivationSensor.Contact, triggers) ||
        !AdmitsSensor(node.Sensor, sensor == ActivationSensor.Orientation, orientations) ||
        !AdmitsSensor(node.Passage, sensor == ActivationSensor.Passage, passages) ||
        !AdmitsSensor(node.ContactLoad, sensor == ActivationSensor.ContactLoad, loads) ||
        !AdmitsSensor(node.Integrity, sensor == ActivationSensor.Integrity, integrity);

    private static bool AdmitsSensor<T>(T id, bool required, HashSet<T> seen) where T : struct, IEquatable<T> =>
        required ? !id.Equals(default) && seen.Add(id) : id.Equals(default);

    private static bool InvalidNodeState(ActivationNodeDeclaration node, ActivationFields fields) =>
        !AdmitsRequest(node, fields.HasFlag(ActivationFields.Request)) ||
        (node.ReleaseHoldTicks != 0) != fields.HasFlag(ActivationFields.Hold) ||
        (node.DurationTicks != 0) != fields.HasFlag(ActivationFields.Duration) ||
        (node.TargetCount != 0) != fields.HasFlag(ActivationFields.Count) ||
        (node.IntervalTicks != 0) != fields.HasFlag(ActivationFields.Interval) ||
        (node.PowerProvider.Value != 0 && !fields.HasFlag(ActivationFields.Provider));

    private static bool AdmitsRequest(ActivationNodeDeclaration node, bool required) => required
        ? node.RequestTarget.IsValid && node.RequestOperation is { } request && ClosedSet.IsDefined(request)
        : node.RequestTarget == default && !node.RequestOperation.HasValue;

    public static SignalNodeKind Operation(ActivationNodeKind kind) =>
        ActivationNodeRoute.TryGet(kind, out var route) ? route.Operation : throw new ArgumentOutOfRangeException(nameof(kind));

    private void ValidateCommittedMemory(ActivationCheckpoint checkpoint, SimulationTick tick, ActivationTime end, IPhysicsSceneDeclaration scene)
    {
        var memory = checkpoint.Memory;
        ValidateMemory(memory);
        for (var i = 0; i < memory.Count; i++)
        {
            var row = memory[i];
            if (row.Last > end) throw new ArgumentException("Future counted input.");
            if (row.Dispatched != default) ValidateOccurrenceOwnership(row.Dispatched, end, scene);
            var slot = Slot(row.Node);
            var latch = checkpoint.Activations[slot];
            ValidateMemoryEmission(slot, latch, row, checkpoint, new(tick.Value, true, scene));
        }
    }

    private void ValidateMemoryEmission(int slot, ActivationLatch latch, ActivationMemory memory,
        ActivationCheckpoint checkpoint, EmissionWindow window)
    {
        if (!EvidenceRoutes.TryGetValue(memory.Kind, out var evidence)) return;
        if (latch.Phase == ActivationPhase.Clear)
        {
            if (evidence.Earned(_nodes[slot], memory)) throw new ArgumentException("Earned activation output was lost.");
            return;
        }
        var first = latch.Occurrence;
        if (!evidence.Supports(this, slot, first, first, memory, window))
            throw new ArgumentException("Activation memory does not support its emitted pulse.");
        if (memory.Kind == ActivationNodeKind.PulseCount && !SourceSupports(slot, first, checkpoint, window))
            throw new ArgumentException("Pulse-count activation does not own its emission.");
    }

    public PhysicsActivationRead Clear()
    {
        var values = new ActivationLatch[_nodes.Length];
        for (var i = 0; i < _nodes.Length; i++) values[i] = ActivationLatch.Clear(_nodes[i]);
        return new(values);
    }
    public PhysicsTimerRead ClearTimers()
    {
        var values = new ActivationTimerState[_timers.Length];
        for (var i = 0; i < _timers.Length; i++) values[i] = ActivationTimerState.Ready(_timers[i].Node);
        return new(values);
    }
    /// <summary>The admitted memory rows: every pulse-count node at count 0 with no counted input, every oscillator Stopped with no due tick, every passage cursor empty.</summary>
    public PhysicsMemoryRead ClearMemory()
    {
        var values = new ActivationMemory[_memoryNodes.Length];
        for (var i = 0; i < _memoryNodes.Length; i++) values[i] = ActivationMemory.Clear(_memoryNodes[i]);
        return new(values);
    }

    /// <summary>Queues one pending occurrence, growing the queue when a tick's fanout exceeds it (no fanout capacity).</summary>
    private void Push(ref int count, ActivationOccurrence occurrence)
    {
        var required = (long)count + 1;
        if (required > Array.MaxLength) throw new WorkshopStorageException("Activation queue storage is not representable.");
        if (required > 3L * _pending.Length / 4)
        {
            var capacity = (int)Math.Min(Array.MaxLength, Math.Max(2L * _pending.Length, (4L * required + 2) / 3));
            if (capacity != _pending.Length) Array.Resize(ref _pending, capacity);
        }
        _pending[count++] = occurrence;
    }
    /// <summary>The committed memory row selected by exact node ID (pulse count, oscillator or passage cursor; the network holds none).</summary>
    public ActivationMemory Memory(PhysicsMemoryRead values, ActivationNodeId node)
    {
        ValidateMemory(values);
        for (var i = 0; i < _memoryNodes.Length; i++)
            if (_memoryNodes[i].Id == node) return values[i];
        throw new ArgumentException("Memory row not found for node.");
    }
    /// <summary>The authored count target selected by exact pulse-count node ID.</summary>
    public uint GetPulseCountTarget(ActivationNodeId node)
    {
        for (var i = 0; i < _nodes.Length; i++)
            if (_nodes[i].Id == node && _nodes[i].Kind == ActivationNodeKind.PulseCount)
                return _nodes[i].TargetCount;
        throw new ArgumentException("Pulse-count node not found.");
    }
    /// <summary>The exact memory node's committed state: On is Latched with the Set occurrence, Off is Clear.</summary>
    public SimulationMemoryPhase MemoryPhase(PhysicsActivationRead values, ActivationNodeId node)
    {
        ValidatePopulation(values, ClearTimers());
        for (var i = 0; i < _nodes.Length; i++)
            if (_nodes[i].Id == node && _nodes[i].Kind == ActivationNodeKind.Memory)
                return values[i].Phase == ActivationPhase.Latched ? SimulationMemoryPhase.On : SimulationMemoryPhase.Off;
        throw new ArgumentException("Memory node not found.");
    }
    /// <summary>A switched contact (memory, pulse-count or contact-load level) is closed exactly while its committed value is Latched.</summary>
    public bool ContactClosed(PhysicsActivationRead values, PhysicsTimerRead timers, SupplyNodeId id)
    {
        ValidatePopulation(values, timers);
        if (!_contacts.TryGetValue(id, out var contact)) throw new ArgumentException("Owner has no declared supplied contact.");
        return contact.State == SignalContactState.TimerCounting
            ? timers[TimerSlot(contact.Node)].Phase == ActivationTimerPhase.Counting
            : values[Slot(contact.Node)].Phase == ActivationPhase.Latched;
    }
    private enum EvaluationStage { Scheduled, Physical }

    /// <summary>Stages already-due timer transitions and deliveries before the electrical/physical solve. The input checkpoint is immutable.</summary>
    public IActivationSchedule AdvanceScheduled(ActivationCheckpoint committed, SimulationTick boundary, IPhysicsSceneDeclaration scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var state = Consume(committed.Activations, committed.Timers, [], boundary, [], [], default, committed.Memory, [],
            [], EvaluationStage.Scheduled, [], scene, out var deferred);
        return new ActivationSchedule(this, boundary, scene, state, deferred);
    }

    /// <summary>Consumes the tick's physical reads. <paramref name="integrity"/> lists the integrity occurrences committed in the
    /// previous tick, of every observer; each one an integrity node names pulses once at this tick's boundary (Sensors §3, D4).</summary>
    public ActivationCheckpoint ConsumeScheduled(IActivationSchedule scheduled, ReadOnlySpan<ContactTriggerRead> events,
        SimulationTick boundary, ReadOnlySpan<OrientationSensorRead> orientations, ReadOnlySpan<PassageSensorRead> passages,
        SupplyOutputRead supply, ReadOnlySpan<ContactLoadSensorRead> contactLoads, ReadOnlySpan<IntegrityOccurrenceRead> integrity)
    {
        if (scheduled is not ActivationSchedule token || token.Network != this || token.Boundary != boundary)
            throw new ArgumentException("Activation schedule differs from its producing network or boundary.");
        return Consume(token.State.Activations, token.State.Timers, events, boundary, orientations, passages, supply,
            token.State.Memory, contactLoads, integrity, EvaluationStage.Physical, token.Deferred, token.Scene, out _);
    }

    private ActivationCheckpoint Consume(PhysicsActivationRead committed, PhysicsTimerRead committedTimers,
        ReadOnlySpan<ContactTriggerRead> events, SimulationTick boundary, ReadOnlySpan<OrientationSensorRead> orientations,
        ReadOnlySpan<PassageSensorRead> passages, SupplyOutputRead supply,
        PhysicsMemoryRead memory, ReadOnlySpan<ContactLoadSensorRead> contactLoads, ReadOnlySpan<IntegrityOccurrenceRead> integrity,
        EvaluationStage stage,
        ReadOnlySpan<ActivationOccurrence> scheduledOccurrences, IPhysicsSceneDeclaration scene, out ActivationOccurrence[] deferredOccurrences)
    {
        ValidatePopulation(committed, committedTimers);
        ValidateMemory(memory);
        var end = ActivationTime.Boundary(boundary, _substeps);
        ValidateStageInputs(stage, new(committed, committedTimers, memory), scheduledOccurrences, boundary, end, scene);
        // Every table is sized from this compiled network's own population (no fixed activation, contact or orientation table);
        // the working tables are this network's own, cleared here.
        Span<ActivationMemory> rows = _scratchRows; rows.Clear();
        for (var i = 0; i < memory.Count; i++) rows[i] = memory[i];
        Span<ActivationLatch> values = _scratchValues; values.Clear();
        Span<ActivationTimerState> timers = _scratchTimers; timers.Clear();
        for (var i = 0; i < committed.Count; i++)
            values[i] = _routes[i].ClearsEachTick ? ActivationLatch.Clear(_nodes[i]) : committed[i];
        for (var i = 0; i < committedTimers.Count; i++) timers[i] = committedTimers[i];
        Array.Clear(_pending);
        _transitions.Clear();
        // Requests routed to each memory node within this tick; they resolve once at the boundary below.
        Span<MemoryRequest> memoryCommands = _memoryCommands; memoryCommands.Clear();
        Span<ActivationOccurrence> memorySetBy = _memorySetBy; memorySetBy.Clear();
        var count = 0;
        var deferred = stage == EvaluationStage.Scheduled ? new List<ActivationOccurrence>(32) : null;
        foreach (var occurrence in scheduledOccurrences) Push(ref count, occurrence);
        QueueContacts(events, values, end, scene, ref count);
        QueueOrientations(orientations, values, end, stage, scene, ref count);
        QueuePassages(passages, values, memory, rows, end, scene, ref count);
        QueueIntegrity(integrity, rows, end, scene, ref count);
        if (stage == EvaluationStage.Physical) CommitContactLoads(values, rows, contactLoads, boundary, end, scene);
        QueueTimedOccurrences(timers, rows, supply, boundary, stage, ref count);
        RouteOccurrences(values, rows, timers, memoryCommands, memorySetBy, boundary, stage, scheduledOccurrences, deferred, ref count);
        // Every request routed this tick resolves at the boundary: Reset dominates, otherwise Set, otherwise memory holds.
        for (var i = 0; i < _nodes.Length; i++)
        {
            if (_routes[i].Input != ActivationInput.Memory) continue;
            var current = values[i].Phase == ActivationPhase.Latched ? SimulationMemoryPhase.On : SimulationMemoryPhase.Off;
            var next = (memoryCommands[i] & MemoryRequest.Reset) != 0 ? SimulationMemoryPhase.Off :
                (memoryCommands[i] & MemoryRequest.Set) != 0 ? SimulationMemoryPhase.On : current;
            if (next == current) continue;
            values[i] = next == SimulationMemoryPhase.On ? ActivationLatch.From(_nodes[i], memorySetBy[i]) : ActivationLatch.Clear(_nodes[i]);
            _transitions.Add(new(ActivationTransitionKind.LevelChanged, _nodes[i].Id, values[i].Phase == ActivationPhase.Latched ? memorySetBy[i] : default,
                0, values[i].Phase));
        }
        // A level ActivationOut (memory, a held contact load): each level activation mirrors its source's settled value on the same boundary.
        foreach (var edge in _edges)
        {
            var source = Slot(edge.Source);
            if (_routes[source].Signal.Output != PortSignalKind.Level) continue;
            var target = Slot(edge.Target);
            values[target] = values[source].Phase == ActivationPhase.Latched
                ? ActivationLatch.From(_nodes[target], values[source].Occurrence) : ActivationLatch.Clear(_nodes[target]);
        }
        deferredOccurrences = deferred?.ToArray() ?? [];
        return new(new(values[.._nodes.Length]), new(timers[.._timers.Length]), new(rows[.._memoryNodes.Length]),
            new(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_transitions)));
    }

    private void ValidateStageInputs(EvaluationStage stage, ActivationCheckpoint checkpoint,
        ReadOnlySpan<ActivationOccurrence> occurrences, SimulationTick boundary, ActivationTime end, IPhysicsSceneDeclaration scene)
    {
        if (stage == EvaluationStage.Scheduled)
        {
            ValidateDueTimers(checkpoint, boundary, end, scene);
            return;
        }
        for (var i = 0; i < occurrences.Length; i++)
        {
            ValidateDeferredOccurrence(checkpoint, occurrences[i], boundary, end, scene);
            for (var prior = 0; prior < i; prior++)
                if (occurrences[prior].Emitter == occurrences[i].Emitter)
                    throw new ArgumentException("Duplicate source emission.");
        }
    }

    private void ValidateDueTimers(ActivationCheckpoint checkpoint, SimulationTick boundary,
        ActivationTime end, IPhysicsSceneDeclaration scene)
    {
        for (var i = 0; i < checkpoint.Timers.Count; i++)
        {
            var state = checkpoint.Timers[i];
            if (state.Phase != ActivationTimerPhase.Counting || state.DueTick > boundary.Value) continue;
            var declared = _timers[i];
            if (!MatchesTimerDeadline(state, declared, _substeps))
                throw new ArgumentException("Scheduled timer input differs from its routed source or deadline.");
            ValidateOccurrenceOwnership(state.Input, end, scene);
            if (!HasTimerInput(state, declared, checkpoint, new(boundary.Value, false, scene)))
                throw new ArgumentException("Scheduled timer input differs from its routed source or deadline.");
        }
    }

    // Only installed reads identify the checkpoint's observed boundary. A scheduling boundary
    // bounds past emissions but may be later than the checkpoint being advanced.
    private readonly record struct EmissionWindow(ulong Tick, bool Observed, IPhysicsSceneDeclaration Scene)
    {
        public bool ContainsCurrent(ActivationTime time, uint substeps)
        {
            if (!Observed) return false;
            var end = (uint)Tick * substeps; // Installed admission already checked that its boundary fits.
            return time <= new ActivationTime(end, 0) &&
                (Tick == 0 || time > new ActivationTime(end - substeps, 0));
        }
    }

    private bool HasTimerInput(ActivationTimerState state, ActivationTimerDeclaration declared,
        ActivationCheckpoint checkpoint, EmissionWindow window) =>
        declared.Completion == TimerCompletionPolicy.Rearm
            ? HasRearmingInput(state, checkpoint, window)
            : MatchInput(state.Node, checkpoint, state.Input, window) == InputMatch.Exact;

    private bool HasRearmingInput(ActivationTimerState state, ActivationCheckpoint checkpoint, EmissionWindow window) =>
        HasEmittedInput(state.Node, state.Input, PortRole.ActivationIn, checkpoint, window) &&
        !HasWinningCurrentInput(state.Node, PortRole.ActivationIn, state.Input, checkpoint, window, rearming: true);

    private bool HasEmittedInput(ActivationNodeId target, ActivationOccurrence input, PortRole role,
        ActivationCheckpoint checkpoint, EmissionWindow window) =>
        HasRoutedInput(target, input.Emitter, role) && SourceSupports(Slot(input.Emitter), input, checkpoint, window);

    private enum WitnessStatus : byte { Unknown, Visiting, Admitted, Refused }

    private struct WitnessSlot
    {
        public int Pending;
        public WitnessStatus Status;
    }

    private bool SourceSupports(int slot, ActivationOccurrence input, ActivationCheckpoint checkpoint, EmissionWindow window)
    {
        if (!TrySourceLatch(slot, input, checkpoint.Activations, window.Scene, out var route, out var first)) return false;
        if (!SupportsSourcePulse(slot, route.Emitter, first, input, checkpoint, window)) return false;
        if (!NeedsAncestry(route.Emitter)) return true;

        // Timer and pulse-count nodes each retain one emission. Cache only those visited during
        // this proof. A forged cyclic dependency cannot supply evidence for itself.
        var size = _nodes.Length;
        WitnessSlot[]? rented = null;
        Span<WitnessSlot> storage = size <= 64
            ? stackalloc WitnessSlot[size]
            : (rented = ArrayPool<WitnessSlot>.Shared.Rent(size)).AsSpan(0, size);
        try
        {
            return ProveAncestry(slot, checkpoint, window, storage);
        }
        finally
        {
            if (rented is not null) ArrayPool<WitnessSlot>.Shared.Return(rented);
        }
    }

    private static bool NeedsAncestry(ActivationNodeKind kind) =>
        kind is ActivationNodeKind.Timer or ActivationNodeKind.PulseCount;

    private bool ProveAncestry(int slot, ActivationCheckpoint checkpoint, EmissionWindow window,
        Span<WitnessSlot> evidence)
    {
        evidence.Clear();
        var depth = 0;
        evidence[0].Pending = slot;
        while (depth >= 0)
        {
            var current = evidence[depth].Pending;
            evidence[current].Status = WitnessStatus.Visiting;
            var pulse = checkpoint.Activations[current].Occurrence;
            var admitted = _nodes[current].Kind == ActivationNodeKind.Timer
                ? ProveElapsed(current, pulse, checkpoint, window, evidence, out var dependency)
                : ProveThreshold(current, pulse, checkpoint, window, evidence, out dependency);
            if (dependency >= 0)
            {
                evidence[++depth].Pending = dependency;
                continue;
            }
            evidence[current].Status = admitted ? WitnessStatus.Admitted : WitnessStatus.Refused;
            depth--;
        }
        return evidence[slot].Status == WitnessStatus.Admitted;
    }

    private bool ProveElapsed(int slot, ActivationOccurrence output, ActivationCheckpoint checkpoint, EmissionWindow window,
        ReadOnlySpan<WitnessSlot> evidence, out int dependency)
    {
        dependency = -1;
        if (!TryElapsedInput(slot, output, checkpoint.Timers, out var input) ||
            !HasRoutedInput(output.Emitter, input.Emitter, PortRole.ActivationIn)) return false;
        if (!CheckSource(Slot(input.Emitter), input, checkpoint, window, evidence, out dependency)) return false;
        var earlier = HasProvenEarlierInputs(output.Emitter, input, checkpoint, window, evidence, out dependency);
        return dependency < 0 && !earlier;
    }

    private bool ProveThreshold(int slot, ActivationOccurrence output, ActivationCheckpoint checkpoint, EmissionWindow window,
        ReadOnlySpan<WitnessSlot> evidence, out int dependency)
    {
        dependency = -1;
        var rawRoot = ThresholdRawRoot(output);
        foreach (var edge in _edges)
        {
            if (edge.Target != output.Emitter) continue;
            var source = Slot(edge.Source);
            var input = PulseCountInput(source, rawRoot, output, checkpoint.Activations);
            if (input == default) continue;
            var admitted = CheckSource(source, input, checkpoint, window, evidence, out dependency);
            if (dependency >= 0) return false;
            if (!admitted || !CouldReachThreshold(slot, input, checkpoint, window)) continue;
            var earlier = HasProvenEarlierInputs(output.Emitter, input, checkpoint, window, evidence, out dependency,
                _nodes[slot].TargetCount);
            if (dependency >= 0) return false;
            if (!earlier) return true;
        }
        return false;
    }

    private bool CouldReachThreshold(int slot, ActivationOccurrence crossing, ActivationCheckpoint checkpoint, EmissionWindow window)
    {
        var target = _nodes[slot];
        if (target.TargetCount <= 1) return true; // The crossing witness supplies that input.
        ulong remaining = target.TargetCount;
        foreach (var edge in _edges)
        {
            if (edge.Target != target.Id) continue;
            var upperBound = MaxInputsBy(Slot(edge.Source), crossing, checkpoint, window);
            if (upperBound >= remaining) return true;
            remaining -= upperBound;
        }
        return false;
    }

    private ulong MaxInputsBy(int slot, ActivationOccurrence crossing, ActivationCheckpoint checkpoint, EmissionWindow window)
    {
        var latch = checkpoint.Activations[slot];
        if (latch.Phase != ActivationPhase.Latched || latch.Occurrence.Time > crossing.Time) return 0;
        var first = latch.Occurrence;
        if (EvidenceRoutes.TryGetValue(_nodes[slot].Kind, out var route))
            return route.UpperReceipts(this, slot, first, crossing, checkpoint, window);
        return IsSingleReceipt(first.Kind) ? SingleReceiptUpper(this, slot, first, crossing, checkpoint, window) : 0;
    }

    private static ulong SingleReceiptUpper(ActivationNetwork network, int slot, ActivationOccurrence first,
        ActivationOccurrence crossing, ActivationCheckpoint checkpoint, EmissionWindow window)
    {
        return network.ProvenPhysicalQueuePrecedence(crossing, first, checkpoint, window) ? 0UL : 1UL;
    }

    private ulong MaxClockInputsBy(int slot, ActivationOccurrence first, ActivationOccurrence crossing,
        ActivationCheckpoint checkpoint, EmissionWindow window)
    {
        var availableOrdinals = (ulong)crossing.Time.Ordinal - first.Time.Ordinal;
        var atCrossing = first with { Time = crossing.Time, Cause = first.Cause with { Time = crossing.Time } };
        // A Clock can join an equal-time queue only on its generated boundary.
        if (crossing.Time.Ordinal % _substeps == 0 && crossing.Time.Phase == 0f &&
            ProvenPhysicalQueuePrecedence(crossing, atCrossing, checkpoint, window))
        {
            if (availableOrdinals == 0) return 0;
            availableOrdinals--;
        }
        var interval = (ulong)_nodes[slot].IntervalTicks * _substeps;
        return Math.Min(EmissionMemory(slot, checkpoint.Memory).Count, 1UL + availableOrdinals / interval);
    }

    private ulong MaxPassagesBy(int slot, ActivationOccurrence first, ActivationOccurrence crossing,
        ActivationCheckpoint checkpoint, EmissionWindow window)
    {
        var memory = EmissionMemory(slot, checkpoint.Memory);
        var last = memory.Dispatched;
        // Even a historical exact first receipt cannot be the second input from its own wire.
        if (crossing == first) return Math.Min(memory.PassageSequence.Value, 1UL);
        // Only a current first and cursor place all of this source's receipts in one queue.
        if (BothCurrent(first, last, window) && ProvenPhysicalQueuePrecedence(crossing, first, checkpoint, window)) return 0;
        var after = last.Time > crossing.Time || ProvenPhysicalQueuePrecedence(crossing, last, checkpoint, window);
        return memory.PassageSequence.Value != 0 && after ? memory.PassageSequence.Value - 1 : memory.PassageSequence.Value;
    }

    private ActivationOccurrence PulseCountInput(int source, int rawRoot, ActivationOccurrence threshold, PhysicsActivationRead values)
    {
        var actual = values[source].Occurrence;
        var direct = ReconstructRawCause(source, rawRoot, threshold, values);
        if (direct != default) return direct;
        if (actual.Kind is ActivationOccurrenceKind.TimerElapsed or ActivationOccurrenceKind.ThresholdReached &&
            actual.Time == threshold.Time && actual.Cause == threshold.Cause) return actual;
        return RepeatedBoundaryPulse(source, threshold, values);
    }

    // A repeating boundary-timed source keeps its first pulse latched while later pulses land at later boundaries with their
    // own causes. A threshold stamped at a boundary whose cause this source senses names that source's pulse at the same
    // stamp; CheckSource then proves the pulse from the source's evidence route.
    private ActivationOccurrence RepeatedBoundaryPulse(int source, ActivationOccurrence threshold, PhysicsActivationRead values)
    {
        var kind = values[source].Kind;
        return ActivationOccurrenceRoute.TryGet(kind, out var route) && route.Timing == ActivationOccurrenceTiming.AtBoundary &&
            route.Repeats && threshold.Time.Phase == 0f && threshold.Time.Ordinal % _substeps == 0 &&
            PulseCountRootSlot(threshold.Cause) == source
            ? new(kind, _nodes[source].Id, threshold.Time, threshold.Cause)
            : default;
    }

    private ActivationOccurrence ReconstructRawCause(int slot, int rawRoot, ActivationOccurrence descendant, PhysicsActivationRead values)
    {
        if (slot != rawRoot) return default;
        var kind = values[slot].Kind;
        return Prequeued(kind) ? new(kind, _nodes[slot].Id, descendant.Time, descendant.Cause) : default;
    }

    private int ThresholdRawRoot(ActivationOccurrence threshold) =>
        threshold.Kind == ActivationOccurrenceKind.ThresholdReached && threshold.Time == threshold.Cause.Time
            ? PulseCountRootSlot(threshold.Cause) : -1;

    private bool CheckSource(int slot, ActivationOccurrence input, ActivationCheckpoint checkpoint, EmissionWindow window,
        ReadOnlySpan<WitnessSlot> evidence, out int dependency)
    {
        dependency = -1;
        if (evidence.IsEmpty) return SourceSupports(slot, input, checkpoint, window);
        if (!TrySourceLatch(slot, input, checkpoint.Activations, window.Scene, out var route, out var first) ||
            !SupportsSourcePulse(slot, route.Emitter, first, input, checkpoint, window)) return false;
        if (!NeedsAncestry(route.Emitter)) return true;
        var status = evidence[slot].Status;
        if (status == WitnessStatus.Unknown) dependency = slot;
        return status == WitnessStatus.Admitted;
    }

    private bool TrySourceLatch(int slot, ActivationOccurrence input, PhysicsActivationRead values,
        IPhysicsSceneDeclaration scene, out ActivationOccurrenceRoute route, out ActivationOccurrence first)
    {
        first = default;
        if (!ActivationOccurrenceRoute.TryGet(input.Kind, out route) || slot < 0 ||
            _nodes[slot].Id != input.Emitter || _nodes[slot].Kind != route.Emitter)
            return false;
        var source = values[slot];
        if (source.Phase != ActivationPhase.Latched) return false;
        first = source.Occurrence;
        return first.Emitter == input.Emitter && first.Kind == input.Kind && first.Time <= input.Time &&
            OriginRefusalFor(input, slot, route, scene) == OriginRefusal.None &&
            (first == input || OriginRefusalFor(first, slot, route, scene) == OriginRefusal.None);
    }

    private bool SupportsSourcePulse(int slot, ActivationNodeKind kind, ActivationOccurrence first, ActivationOccurrence input,
        ActivationCheckpoint checkpoint, EmissionWindow window)
    {
        if (!EvidenceRoutes.TryGetValue(kind, out var evidence)) return IsSingleReceipt(first.Kind) && first == input;
        return evidence.Supports(this, slot, first, input, EmissionMemory(slot, checkpoint.Memory), window);
    }

    private delegate bool EmissionEvidence(ActivationNetwork network, int slot, ActivationOccurrence first,
        ActivationOccurrence input, ActivationMemory memory, EmissionWindow window);

    private delegate ActivationOccurrence CurrentEmission(ActivationNetwork network, int slot, ActivationOccurrence first,
        ActivationMemory memory, EmissionWindow window);

    private delegate ulong ReceiptUpperBound(ActivationNetwork network, int slot, ActivationOccurrence first,
        ActivationOccurrence crossing, ActivationCheckpoint checkpoint, EmissionWindow window);

    private delegate ulong AdditionalEarlierReceipts(ActivationNetwork network, int slot, ActivationOccurrence first,
        ActivationOccurrence crossing, ActivationCheckpoint checkpoint, EmissionWindow window, bool firstCounted);

    private readonly record struct SourceEvidence(Func<ActivationNodeDeclaration, ActivationMemory, bool> Earned,
        EmissionEvidence Supports, ReceiptUpperBound UpperReceipts, AdditionalEarlierReceipts MoreEarlierReceipts,
        CurrentEmission? Current = null);

    private static readonly FrozenDictionary<ActivationNodeKind, SourceEvidence> EvidenceRoutes =
        new Dictionary<ActivationNodeKind, SourceEvidence>
        {
            [ActivationNodeKind.PassageSource] = new(static (_, memory) => memory.PassageSequence.Value != 0,
                PassageCanHaveEmitted,
                static (network, slot, first, crossing, checkpoint, window) => network.MaxPassagesBy(slot, first, crossing, checkpoint, window),
                CountMorePassagesBefore, static (_, _, _, memory, _) => memory.Dispatched),
            [ActivationNodeKind.Oscillator] = new(static (_, memory) => memory.Count != 0, ClockCanHaveEmitted,
                static (network, slot, first, crossing, checkpoint, window) => network.MaxClockInputsBy(slot, first, crossing, checkpoint, window),
                CountStoppedClockReceiptsBefore, CurrentClockPulse),
            // The occurrence format permits repeats, but a pulse-count node emits once at the threshold.
            [ActivationNodeKind.PulseCount] = new(PulseCountEarned, PulseCountCanHaveEmitted, SingleReceiptUpper, NoAdditionalProvenReceipts),
            [ActivationNodeKind.IntegritySource] = new(static (_, memory) => memory.Count != 0, IntegrityCanHaveEmitted,
                static (network, slot, first, crossing, checkpoint, _) => network.MaxIntegrityPulsesBy(slot, first, crossing, checkpoint),
                NoAdditionalProvenReceipts, static (_, _, _, memory, _) => memory.Dispatched),
        }.ToFrozenDictionary();

    private static bool IsSingleReceipt(ActivationOccurrenceKind kind) =>
        ActivationOccurrenceRoute.TryGet(kind, out var route) && !route.Repeats;

    // These routes retain no additional receipt that proves an earlier delivery.
    private static ulong NoAdditionalProvenReceipts(ActivationNetwork network, int slot, ActivationOccurrence first,
        ActivationOccurrence crossing, ActivationCheckpoint checkpoint, EmissionWindow window, bool firstCounted) => 0;

    private static ulong CountStoppedClockReceiptsBefore(ActivationNetwork network, int slot, ActivationOccurrence first,
        ActivationOccurrence crossing, ActivationCheckpoint checkpoint, EmissionWindow window, bool firstCounted)
    {
        if (!firstCounted || !window.ContainsCurrent(crossing.Time, network._substeps)) return 0;
        var memory = network.EmissionMemory(slot, checkpoint.Memory);
        // Source admission already bounded the count by the first tick and minimum interval.
        // A stopped observed boundary emitted nothing, so every counted pulse predates this input.
        return memory.Phase == OscillatorPhase.Stopped ? memory.Count - 1UL : 0;
    }

    private static bool PulseCountEarned(ActivationNodeDeclaration node, ActivationMemory memory) => memory.Count >= node.TargetCount;

    private static bool PulseCountCanHaveEmitted(ActivationNetwork network, int slot, ActivationOccurrence first,
        ActivationOccurrence input, ActivationMemory memory, EmissionWindow window) =>
        first == input && PulseCountEarned(network._nodes[slot], memory) && memory.Last >= first.Time &&
        // Installed admission reports its existing memory diagnostic after timer checks.
        (window.Observed || memory.Last <= ActivationTime.Boundary(new(window.Tick), network._substeps));

    private ActivationMemory EmissionMemory(int slot, PhysicsMemoryRead memory)
    {
        // Other memory validation follows latch and timer admission.
        if (memory.Count != _memoryNodes.Length) throw new ArgumentException("Activation memory population changed.");
        var row = memory[_memorySlots[slot]];
        if (row.Node != _nodes[slot].Id || row.Kind != _nodes[slot].Kind)
            throw new ArgumentException("Activation memory identity changed.");
        return row;
    }

    private static bool PassageCanHaveEmitted(ActivationNetwork network, int slot, ActivationOccurrence first,
        ActivationOccurrence input, ActivationMemory memory, EmissionWindow window)
    {
        var last = memory.Dispatched;
        if (input.Time > last.Time) return false;
        // A timestamp in the observed boundary cannot have been delivered earlier. A historical
        // equal time can instead come from separate Physical stages and only proves the count.
        if (window.ContainsCurrent(first.Time, network._substeps) && Compare(input, first) < 0) return false;
        if (ConflictingPassageObservation(first, input) || ConflictingPassageObservation(last, input) ||
            ConflictingPassageObservation(first, last)) return false;
        if (last == first) return input == first && memory.PassageSequence.Value == 1;
        var required = input == first || input == last ? 2UL : 3UL;
        return memory.PassageSequence.Value >= required && network.SupportsPassageCursor(slot, last, first, input, window);
    }

    // A tracker aperture and pair have one observation at a given full physical time.
    private static bool SamePassageObservation(ActivationOccurrence first, ActivationOccurrence second) =>
        first.Kind == ActivationOccurrenceKind.Passage && second.Kind == first.Kind && first.Emitter == second.Emitter &&
        ComparePassageObservations(first, second) == 0;

    private static int ComparePassageObservations(ActivationOccurrence first, ActivationOccurrence second) =>
        PassageSensorRead.CompareWithinAperture(first.Time, first.Cause.Body, first.Cause.Collider,
            second.Time, second.Cause.Body, second.Cause.Collider);

    private static bool ConflictingPassageObservation(ActivationOccurrence known, ActivationOccurrence claimed) =>
        known != claimed && SamePassageObservation(known, claimed);

    private static ulong CountMorePassagesBefore(ActivationNetwork network, int slot, ActivationOccurrence first,
        ActivationOccurrence expected, ActivationCheckpoint checkpoint, EmissionWindow window, bool firstCounted)
    {
        var memory = network.EmissionMemory(slot, checkpoint.Memory);
        var last = memory.Dispatched;
        if (last == default || SamePassageObservation(first, last) || !network.SourceSupports(slot, last, checkpoint, window)) return 0;
        var currentBatch = firstCounted && network.BothCurrent(first, last, window);
        // A current first and cursor bound the entire batch, whose tracker order
        // agrees with the queue comparator. An old first leaves intervening receipts unknown.
        if (currentBatch && last == expected) return memory.PassageSequence.Value - 2;
        if (!network.PrecedesInput(last, expected, checkpoint, window, permanent: false)) return 0;
        return currentBatch ? memory.PassageSequence.Value - 1 : 1;
    }

    private bool SupportsPassageCursor(int slot, ActivationOccurrence last, ActivationOccurrence first,
        ActivationOccurrence input, EmissionWindow window)
    {
        if (last == first || last == input) return true;
        return last.Time <= ActivationTime.Boundary(new(window.Tick), _substeps) &&
            ActivationOccurrenceRoute.TryGet(last.Kind, out var route) &&
            OriginRefusalFor(last, slot, route, window.Scene) == OriginRefusal.None;
    }

    /// <summary>An integrity source's pulses are its first (the latch), its latest (the memory cursor) and, from a count of three, any
    /// declared-origin pulse between them (the source latch already checked the origin). No pulse predates the first or follows the
    /// latest.</summary>
    private static bool IntegrityCanHaveEmitted(ActivationNetwork network, int slot, ActivationOccurrence first,
        ActivationOccurrence input, ActivationMemory memory, EmissionWindow window)
    {
        var last = memory.Dispatched;
        if (memory.Count == 0 || input.Time < first.Time || input.Time > last.Time || first.Time > last.Time) return false;
        if (last == first) return input == first && memory.Count == 1;
        return memory.Count >= (input == first || input == last ? 2u : 3u);
    }

    /// <summary>An upper bound on the pulses an integrity source delivered by <paramref name="crossing"/>: every dispatched pulse, less
    /// the latest when it falls after the crossing.</summary>
    private ulong MaxIntegrityPulsesBy(int slot, ActivationOccurrence first, ActivationOccurrence crossing, ActivationCheckpoint checkpoint)
    {
        var memory = EmissionMemory(slot, checkpoint.Memory);
        if (crossing == first) return Math.Min(memory.Count, 1u);
        return memory.Dispatched.Time > crossing.Time ? memory.Count - 1UL : memory.Count;
    }

    private static bool ClockCanHaveEmitted(ActivationNetwork network, int slot, ActivationOccurrence first,
        ActivationOccurrence input, ActivationMemory memory, EmissionWindow window)
    {
        var interval = network._nodes[slot].IntervalTicks;
        // The oscillator route owns exact integer boundaries.
        var firstTick = first.Time.Ordinal / network._substeps;
        var claimed = input.Time.Ordinal / network._substeps;
        if (firstTick < interval || memory.Count == 0) return false;
        if (input != first && (memory.Count < 2 || claimed - firstTick < interval)) return false;
        var latest = LatestClockPulse(memory, interval, window);
        if (claimed > latest) return false;
        // Interruptions can shift phase, but each gap still takes at least one whole interval.
        var capacity = 1 + (claimed - firstTick) / interval + (latest - claimed) / interval;
        return memory.Count <= capacity;
    }

    private static ulong LatestClockPulse(ActivationMemory memory, uint interval, EmissionWindow window) =>
        memory.Phase == OscillatorPhase.Stopped
            ? window.Tick - (window.Observed && window.Tick > 0 ? 1UL : 0UL)
            : Math.Min(window.Tick, memory.DueTick >= interval ? memory.DueTick - interval : 0);

    private static ActivationOccurrence CurrentClockPulse(ActivationNetwork network, int slot, ActivationOccurrence first,
        ActivationMemory memory, EmissionWindow window)
    {
        var interval = network._nodes[slot].IntervalTicks;
        var firstTick = first.Time.Ordinal / network._substeps;
        if (memory.Phase != OscillatorPhase.Running || memory.Count == 0 || memory.DueTick != window.Tick + interval ||
            window.Tick < firstTick || window.Tick - firstTick != (memory.Count - 1UL) * interval)
            return default;
        // Only the minimum possible gap across every counted pulse proves a current repeat.
        // A shifted phase can reach the same next deadline on restart without firing now.
        return network.ClockAtBoundary(first, window);
    }

    private ActivationOccurrence ClockAtBoundary(ActivationOccurrence first, EmissionWindow window)
    {
        var time = ActivationTime.Boundary(new(window.Tick), _substeps);
        return first with { Time = time, Cause = first.Cause with { Time = time } };
    }

    private void ValidateDeferredOccurrence(ActivationCheckpoint checkpoint,
        ActivationOccurrence occurrence, SimulationTick boundary, ActivationTime end, IPhysicsSceneDeclaration scene)
    {
        if (!ActivationOccurrenceRoute.TryGet(occurrence.Kind, out var route))
            throw new ArgumentException("Invalid activation occurrence.");
        var emitter = RequireOccurrenceEmitter(occurrence.Emitter, route.Emitter);
        occurrence.Validate();
        if (occurrence.Time > end) throw new ArgumentException("Future activation read.");
        if (_routes[emitter].Signal.OutputWhen(_nodes[emitter].ElapsedSignal) != PortSignalKind.Pulse ||
            (route.Timing == ActivationOccurrenceTiming.AtBoundary && occurrence.Time.Ordinal % _substeps != 0))
            throw new ArgumentException("Invalid scheduled activation occurrence.");
        ValidateOrigin(occurrence, emitter, route, scene);
        if (occurrence.Kind != ActivationOccurrenceKind.TimerElapsed)
            throw new ArgumentException("Invalid scheduled activation occurrence.");
        if (checkpoint.Activations[emitter].Phase != ActivationPhase.Clear) throw new ArgumentException("Duplicate source emission.");
        ValidateScheduledCompletion(checkpoint, occurrence, boundary, scene);
    }

    private void ValidateScheduledCompletion(ActivationCheckpoint checkpoint,
        ActivationOccurrence occurrence, SimulationTick boundary, IPhysicsSceneDeclaration scene)
    {
        var slot = TimerSlot(occurrence.Emitter);
        var state = checkpoint.Timers[slot];
        var declared = _timers[slot];
        if (state.Phase != ActivationTimerPhase.Finished || state.DueTick > boundary.Value ||
            !MatchesTimerDeadline(state, declared, _substeps) || !HasTimerInput(state, declared, checkpoint, new(boundary.Value, false, scene)) ||
            !MatchesElapsedOutput(declared, state, occurrence))
            throw new ArgumentException("Scheduled timer pulse differs from its routed completion.");
    }

    private GpuEventSourceId SensorSource(int slot, ActivationSensor sensor) => sensor switch
    {
        ActivationSensor.Contact => new(_nodes[slot].Trigger.Value),
        ActivationSensor.Orientation => new(_nodes[slot].Sensor.Value),
        ActivationSensor.Passage => new(_nodes[slot].Passage.Value),
        ActivationSensor.ContactLoad => new(_nodes[slot].ContactLoad.Value),
        ActivationSensor.Integrity => new(_nodes[slot].Integrity.Value),
        _ => default
    };

    private bool IsOwnSensorSource(GpuEventSourceId source, int slot, ActivationSensor sensor) =>
        _routes[slot].Sensor != sensor || source == SensorSource(slot, sensor);

    /// <summary>Whether a passage node of this network routes sensor <paramref name="id"/>: the network keeps only the ids it routes,
    /// and the physics scene owns the declarations.</summary>
    private bool HasPassageSource(GpuPassageSensorId id)
    {
        for (var slot = 0; slot < _nodes.Length; slot++)
            if (_routes[slot].Sensor == ActivationSensor.Passage && _nodes[slot].Passage == id) return true;
        return false;
    }

    private void QueueContacts(ReadOnlySpan<ContactTriggerRead> events, Span<ActivationLatch> values, ActivationTime end,
        IPhysicsSceneDeclaration scene, ref int count)
    {
        for (var i = 0; i < events.Length; i++)
        {
            var item = events[i]; var slot = -1;
            for (var j = 0; j < _nodes.Length; j++)
                if (_routes[j].Sensor == ActivationSensor.Contact && _nodes[j].Trigger == item.Id) slot = j;
            if (slot < 0 || item.OccurrenceCount > 1)
                throw new ArgumentException("Unowned contact occurrence.");
            for (var j = 0; j < i; j++) if (events[j].Id == item.Id)
                throw new ArgumentException("Duplicate contact occurrence batch.");
            if (item.OccurrenceCount == 0) continue;
            var time = new ActivationTime(item.EventOrdinal, item.EventPhase);
            var occurrence = new ActivationOccurrence(ActivationOccurrenceKind.Contact, _nodes[slot].Id, time,
                new(new(item.Id.Value), item.Target, item.Collider, time, item.ApproachSpeed, ActivationCauseKind.Physical));
            var route = ValidateSensorTime(occurrence, end, "Future contact occurrence.");
            if (AdmitContactPulse(item.Owner, occurrence, values[slot], slot, route, scene)) Push(ref count, occurrence);
        }
    }

    private bool AdmitContactPulse(GpuBodyId owner, ActivationOccurrence pulse, ActivationLatch latch, int slot,
        ActivationOccurrenceRoute route, IPhysicsSceneDeclaration scene)
    {
        var replay = latch.Phase == ActivationPhase.Latched;
        if (replay && (pulse.Time < latch.Occurrence.Time ||
            (pulse.Time == latch.Occurrence.Time && pulse != latch.Occurrence)))
            throw new ArgumentException("Stale or changed occurrence.");
        if (owner != _nodes[slot].Owner) throw new ArgumentException("Activation cause differs from the declared contact.");
        ValidateOrigin(pulse, slot, route, scene);
        return !replay;
    }

    private void QueueOrientations(ReadOnlySpan<OrientationSensorRead> orientations, Span<ActivationLatch> values, ActivationTime end, EvaluationStage stage,
        IPhysicsSceneDeclaration scene, ref int count)
    {
        // Every orientation source must be read each tick: a missing read would silently leave its owner unlatched.
        for (var i = 0; i < _nodes.Length; i++)
        {
            if (stage != EvaluationStage.Physical || _routes[i].Sensor != ActivationSensor.Orientation) continue;
            var found = false;
            for (var j = 0; j < orientations.Length; j++) if (orientations[j].Id == _nodes[i].Sensor) found = true;
            if (!found) throw new ArgumentException("Orientation sensor read is missing.");
        }
        // A fired orientation sensor is sticky within its world: the committed latch and the read must agree exactly.
        for (var i = 0; i < orientations.Length; i++)
        {
            var item = orientations[i]; var slot = -1;
            for (var j = 0; j < _nodes.Length; j++)
                if (_routes[j].Sensor == ActivationSensor.Orientation && _nodes[j].Sensor == item.Id) slot = j;
            if (slot < 0 || !ClosedSet.IsDefined(item.Phase))
                throw new ArgumentException("Unowned orientation occurrence.");
            for (var j = 0; j < i; j++) if (orientations[j].Id == item.Id)
                throw new ArgumentException("Duplicate orientation occurrence batch.");
            if (item.Phase == OrientationSensorPhase.Armed)
            {
                if (values[slot].Phase == ActivationPhase.Latched) throw new ArgumentException("Orientation sensor regressed.");
                continue;
            }
            var time = new ActivationTime(item.EventOrdinal, item.EventPhase);
            var occurrence = new ActivationOccurrence(ActivationOccurrenceKind.Orientation, _nodes[slot].Id, time,
                new(new(item.Id.Value), item.Body, item.Collider, time, new(0f), ActivationCauseKind.Physical));
            var route = ValidateSensorTime(occurrence, end, "Future orientation occurrence.");
            if (AdmitOrientationPulse(occurrence, values[slot], slot, route, scene)) Push(ref count, occurrence);
        }
    }

    private bool AdmitOrientationPulse(ActivationOccurrence pulse, ActivationLatch latch, int slot,
        ActivationOccurrenceRoute route, IPhysicsSceneDeclaration scene)
    {
        var replay = latch.Phase == ActivationPhase.Latched;
        if (replay && latch.Occurrence != pulse) throw new ArgumentException("Changed orientation occurrence.");
        if (OriginRefusalFor(pulse, slot, route, scene) != OriginRefusal.None)
            throw new ArgumentException("Unowned orientation occurrence.");
        return !replay;
    }

    private void QueuePassages(ReadOnlySpan<PassageSensorRead> passages, ReadOnlySpan<ActivationLatch> values,
        PhysicsMemoryRead committed, Span<ActivationMemory> rows, ActivationTime end, IPhysicsSceneDeclaration scene, ref int count)
    {
        for (var i = 0; i < passages.Length; i++)
        {
            var item = passages[i]; var slot = -1;
            for (var j = 0; j < _nodes.Length; j++)
                if (_routes[j].Sensor == ActivationSensor.Passage && _nodes[j].Passage == item.Id) slot = j;
            if (slot < 0 || !ClosedSet.IsDefined(item.Phase))
                throw new ArgumentException("Unowned passage occurrence.");
            if (item.Phase != PassageSensorPhase.Fired || item.Sequence.Value == 0 ||
                !PassageFrameMatches(scene, item))
                throw new ArgumentException("Invalid passage occurrence identity.");
            var time = new ActivationTime(item.EventOrdinal, item.EventPhase);
            var occurrence = new ActivationOccurrence(ActivationOccurrenceKind.Passage, _nodes[slot].Id, time,
                new(new(item.Id.Value), item.Body, item.Collider, time, new(item.Speed.Value), ActivationCauseKind.Physical));
            var route = ValidateSensorTime(occurrence, end, "Future passage occurrence.");
            var memorySlot = _memorySlots[slot];
            var prior = rows[memorySlot];
            var entryCursor = committed[memorySlot].Dispatched;
            if (!AdmitPassagePulse(occurrence, item.Sequence, prior, values[slot].Occurrence, entryCursor, slot, route, scene, count))
                continue;
            rows[memorySlot] = prior with { Dispatched = occurrence, PassageSequence = item.Sequence };
            Push(ref count, occurrence);
        }
    }

    /// <summary>The occurrence names its aperture's declared frame body in the physics scene.</summary>
    private static bool PassageFrameMatches(IPhysicsSceneDeclaration scene, PassageSensorRead item)
    {
        foreach (var sensor in scene.PassageSensors)
            if (sensor.Id == item.Id) return sensor.Frame == item.Frame;
        return false;
    }

    private bool AdmitPassagePulse(ActivationOccurrence pulse, PassageSequence sequence, ActivationMemory prior,
        ActivationOccurrence first, ActivationOccurrence entryCursor, int slot, ActivationOccurrenceRoute route,
        IPhysicsSceneDeclaration scene, int count)
    {
        var replay = sequence == prior.PassageSequence;
        if (replay && pulse != prior.Dispatched) throw new ArgumentException("Changed passage replay.");
        if (!replay && (IsStalePassage(pulse, sequence, prior, first, entryCursor) ||
            (pulse.Time == prior.Dispatched.Time && ReversesPassageBatch(pulse, prior.Dispatched, count))))
            throw new ArgumentException("Stale, gapped or duplicate passage occurrence.");
        if (OriginRefusalFor(pulse, slot, route, scene) != OriginRefusal.None)
            throw new ArgumentException("Invalid passage occurrence identity.");
        return !replay;
    }

    private static bool IsStalePassage(ActivationOccurrence pulse, PassageSequence sequence, ActivationMemory prior,
        ActivationOccurrence first, ActivationOccurrence entryCursor) =>
        prior.PassageSequence.Value == ulong.MaxValue || sequence.Value != prior.PassageSequence.Value + 1 ||
        (prior.Dispatched != default && pulse.Time < prior.Dispatched.Time) ||
        SamePassageObservation(first, pulse) || SamePassageObservation(prior.Dispatched, pulse) ||
        // A legitimate new receipt in this batch cannot erase the known entry observation.
        (entryCursor != prior.Dispatched && SamePassageObservation(entryCursor, pulse));

    private bool ReversesPassageBatch(ActivationOccurrence pulse, ActivationOccurrence previous, int count)
    {
        if (ComparePassageObservations(pulse, previous) >= 0) return false;
        // The historical cursor can share the time with a later independent batch.
        for (var i = 0; i < count; i++)
            if (SamePassageObservation(_pending[i], previous)) return true;
        return false;
    }

    /// <summary>Queues one pulse per integrity occurrence an integrity node names, at this tick's boundary (D4): the previous tick
    /// committed the occurrence, so the pulse follows its cause by one tick. An observer with no node publishes only its record. Each
    /// node counts its pulses this Run; an occurrence must carry the next number, so a gapped or repeated read is refused.</summary>
    private void QueueIntegrity(ReadOnlySpan<IntegrityOccurrenceRead> occurrences, Span<ActivationMemory> rows, ActivationTime end,
        IPhysicsSceneDeclaration scene, ref int count)
    {
        for (var i = 0; i < occurrences.Length; i++)
        {
            var item = occurrences[i]; var slot = -1;
            for (var j = 0; j < _nodes.Length; j++)
                if (_routes[j].Sensor == ActivationSensor.Integrity && _nodes[j].Integrity == item.Observer) slot = j;
            if (slot < 0) continue;
            if (item.Ordinal > end.Ordinal - _substeps || item.Ordinal + 2 * _substeps <= end.Ordinal)
                throw new ArgumentException("Integrity occurrence is not the previous tick's.");
            var cause = new ActivationTime(item.Ordinal, 0f);
            var occurrence = new ActivationOccurrence(ActivationOccurrenceKind.Integrity, _nodes[slot].Id, end,
                new(new(item.Observer.Value), item.Other, StrikerCollider(scene, item.Other), cause, default, ActivationCauseKind.Physical));
            var route = ValidateSensorTime(occurrence, end, "Future integrity occurrence.");
            var memorySlot = _memorySlots[slot];
            var prior = rows[memorySlot];
            if (item.Number != prior.Count + 1) throw new ArgumentException("Stale or gapped integrity occurrence.");
            ValidateOrigin(occurrence, slot, route, scene);
            rows[memorySlot] = prior with { Count = item.Number, Dispatched = occurrence };
            Push(ref count, occurrence);
        }
    }

    private static ActivationOccurrenceRoute ValidateSensorTime(ActivationOccurrence occurrence, ActivationTime end, string future)
    {
        occurrence.Validate();
        if (occurrence.Time > end) throw new ArgumentException(future);
        _ = ActivationOccurrenceRoute.TryGet(occurrence.Kind, out var route);
        return route;
    }

    private void QueueTimedOccurrences(Span<ActivationTimerState> timers, Span<ActivationMemory> rows, SupplyOutputRead supply, SimulationTick boundary, EvaluationStage stage, ref int count)
    {
        for (var pass = 0; pass < 2; pass++)
            for (var i = 0; i < _timers.Length; i++)
            {
                if (_timers[i].Boundary != (pass == 0 ? TimerBoundary.BeforeNetworks : TimerBoundary.BeforePhysics)) continue;
                timers[i] = timers[i].Complete(_timers[i], boundary, _substeps, out var elapsed);
                if (elapsed is { } occurrence) Push(ref count, occurrence);
            }
        for (var i = 0; i < _nodes.Length; i++)
        {
            if (stage != EvaluationStage.Physical || (_routes[i].Fields & ActivationFields.Interval) == 0) continue;
            var node = _nodes[i];
            var isPowered = supply.IsPowered(node.PowerProvider);

            var slot = _memorySlots[i];
            if (!isPowered)
            {
                rows[slot] = rows[slot] with { Phase = OscillatorPhase.Stopped, DueTick = 0 };
                continue;
            }

            if (rows[slot].Phase == OscillatorPhase.Stopped)
                rows[slot] = rows[slot] with { Phase = OscillatorPhase.Running,
                    DueTick = checked((boundary.Value <= 1 ? 0 : boundary.Value) + node.IntervalTicks) };

            if (boundary.Value == rows[slot].DueTick)
            {
                rows[slot] = rows[slot] with { Count = checked(rows[slot].Count + 1), DueTick = checked(rows[slot].DueTick + node.IntervalTicks) };

                var time = ActivationTime.Boundary(boundary, _substeps);
                var cause = new ActivationCause(new(node.Id.Value), node.Owner, default, time, new(0f), ActivationCauseKind.Node);
                var occurrence = new ActivationOccurrence(ActivationOccurrenceKind.OscillatorTick, node.Id, time, cause);
                occurrence.Validate();
                Push(ref count, occurrence);
            }
        }
    }

    private void RouteOccurrences(Span<ActivationLatch> values, Span<ActivationMemory> rows, Span<ActivationTimerState> timers, Span<MemoryRequest> memoryCommands, Span<ActivationOccurrence> memorySetBy, SimulationTick boundary, EvaluationStage stage, ReadOnlySpan<ActivationOccurrence> scheduledOccurrences, List<ActivationOccurrence>? deferred, ref int count)
    {
        var state = new InputState(values, rows, timers, memoryCommands, memorySetBy, boundary);
        while (count != 0)
        {
            var occurrence = PopFirst(ref count);
            var source = Slot(occurrence.Emitter);
            if (stage == EvaluationStage.Physical) Emit(source, occurrence, values, rows);
            deferred?.Add(occurrence);
            foreach (var edge in _edges)
            {
                if (edge.Source != occurrence.Emitter) continue;
                var target = Slot(edge.Target);
                var early = _routes[target].Input == ActivationInput.Timer && _nodes[target].Boundary == TimerBoundary.BeforeNetworks;
                if (!RoutesInStage(stage, early, occurrence, scheduledOccurrences)) continue;
                _inputs[target](this, target, edge.Input, occurrence, ref state, ref count);
            }
        }
    }

    private ActivationOccurrence PopFirst(ref int count)
    {
        var first = 0;
        for (var i = 1; i < count; i++) if (Compare(_pending[i], _pending[first]) < 0) first = i;
        var occurrence = _pending[first];
        _pending[first] = _pending[--count];
        return occurrence;
    }

    private void Emit(int source, ActivationOccurrence occurrence, Span<ActivationLatch> values, Span<ActivationMemory> rows)
    {
        var phase = values[source].Phase;
        if (phase == ActivationPhase.Clear)
            values[source] = ActivationLatch.From(_nodes[source], occurrence);
        else if (!AdmitsRepeat(occurrence.Kind))
            throw new ArgumentException("Duplicate source emission.");

        var memory = _memorySlots[source];
        _transitions.Add(new(ActivationTransitionKind.Emitted, occurrence.Emitter, occurrence,
            memory >= 0 ? rows[memory].Count : 0, ActivationPhase.Latched));
    }

    private static bool AdmitsRepeat(ActivationOccurrenceKind occurrence) =>
        ActivationOccurrenceRoute.TryGet(occurrence, out var route) && route.Repeats;

    private static bool RoutesInStage(EvaluationStage stage, bool early, ActivationOccurrence occurrence,
        ReadOnlySpan<ActivationOccurrence> scheduled) =>
        stage == EvaluationStage.Scheduled ? early : !early || !scheduled.Contains(occurrence);

    private readonly ref struct InputState(Span<ActivationLatch> values, Span<ActivationMemory> rows,
        Span<ActivationTimerState> timers, Span<MemoryRequest> requests, Span<ActivationOccurrence> setBy, SimulationTick boundary)
    {
        public readonly Span<ActivationLatch> Values = values;
        public readonly Span<ActivationMemory> Rows = rows;
        public readonly Span<ActivationTimerState> Timers = timers;
        public readonly Span<MemoryRequest> Requests = requests;
        public readonly Span<ActivationOccurrence> SetBy = setBy;
        public readonly SimulationTick Boundary = boundary;
    }

    private delegate void RouteInput(ActivationNetwork network, int target, PortRole role, ActivationOccurrence occurrence,
        ref InputState state, ref int count);

    private static readonly FrozenDictionary<ActivationInput, RouteInput> InputRoutes =
        new Dictionary<ActivationInput, RouteInput>
        {
            [ActivationInput.None] = RefusePulse,
            [ActivationInput.FirstOccurrence] = FirstInput,
            [ActivationInput.Count] = Count,
            [ActivationInput.Timer] = TriggerTimer,
            [ActivationInput.Memory] = MemoryInput,
            [ActivationInput.FollowLevel] = RefusePulse,
        }.ToFrozenDictionary();

    private static void RefusePulse(ActivationNetwork network, int target, PortRole role, ActivationOccurrence occurrence,
        ref InputState state, ref int count) => throw new ArgumentException("Undeclared timer node.");

    private static void FirstInput(ActivationNetwork network, int target, PortRole role, ActivationOccurrence occurrence,
        ref InputState state, ref int count)
    {
        if (state.Values[target].Phase == ActivationPhase.Clear)
            state.Values[target] = ActivationLatch.From(network._nodes[target], occurrence);
    }

    private static void MemoryInput(ActivationNetwork network, int target, PortRole role, ActivationOccurrence occurrence,
        ref InputState state, ref int count)
    {
        if (role == PortRole.ResetIn) state.Requests[target] |= MemoryRequest.Reset;
        else if ((state.Requests[target] & MemoryRequest.Set) == 0 || Compare(occurrence, state.SetBy[target]) < 0)
        {
            state.Requests[target] |= MemoryRequest.Set;
            state.SetBy[target] = occurrence;
        }
    }

    private static void Count(ActivationNetwork network, int target, PortRole role, ActivationOccurrence occurrence,
        ref InputState state, ref int count)
    {
        var slot = network._memorySlots[target];
        var node = network._nodes[target];
        var transition = state.Rows[slot].CountInput(node.TargetCount, occurrence.Time);
        state.Rows[slot] = transition.Memory;
        if (!transition.Crossed || state.Values[target].Phase != ActivationPhase.Clear) return;
        var reached = new ActivationOccurrence(ActivationOccurrenceKind.ThresholdReached, node.Id, occurrence.Time, occurrence.Cause);
        state.Values[target] = ActivationLatch.From(node, reached);
        network.Push(ref count, reached);
    }

    private static void TriggerTimer(ActivationNetwork network, int target, PortRole role, ActivationOccurrence occurrence,
        ref InputState state, ref int count)
    {
        var index = network.TimerSlot(network._nodes[target].Id);
        var declaration = network._timers[index];
        state.Timers[index] = state.Timers[index].Trigger(declaration, occurrence, network._substeps);
        state.Timers[index] = state.Timers[index].Complete(declaration, state.Boundary, network._substeps, out var elapsed);
        if (elapsed is { } due) network.Push(ref count, due);
    }

    /// <summary>Story 9R.4 D3 with the Story 9R.5 release hold: every contact-load level follows its own row's committed phase on this
    /// boundary. A Loaded tick keeps (or starts, at this boundary, with no dwell) a Latched level and commits its release due at
    /// boundary + ReleaseHoldTicks in the node's memory row. Any other phase keeps the level until that due boundary, then clears the
    /// level and the hold. With n ticks since the last Loaded tick the level is high while n &lt; ReleaseHoldTicks. Every row must be
    /// read each tick, exactly once.</summary>
    private void CommitContactLoads(Span<ActivationLatch> values, Span<ActivationMemory> rows, ReadOnlySpan<ContactLoadSensorRead> contactLoads,
        SimulationTick boundary, ActivationTime end, IPhysicsSceneDeclaration scene)
    {
        RequireContactLoads(contactLoads);
        for (var i = 0; i < contactLoads.Length; i++)
        {
            var item = contactLoads[i];
            var slot = LoadSlot(item.Sensor);
            if (slot < 0 || !ClosedSet.IsDefined(item.Phase)) throw new ArgumentException("Unowned contact-load read.");
            for (var j = 0; j < i; j++) if (contactLoads[j].Sensor == item.Sensor)
                throw new ArgumentException("Duplicate contact-load read.");
            var memory = _memorySlots[slot];
            CommitContactLoad(slot, ref values[slot], ref rows[memory], item, boundary, end, scene);
        }
    }

    private void RequireContactLoads(ReadOnlySpan<ContactLoadSensorRead> loads)
    {
        for (var i = 0; i < _nodes.Length; i++)
        {
            if (_routes[i].Sensor != ActivationSensor.ContactLoad) continue;
            var found = false;
            foreach (var row in loads) if (row.Sensor == _nodes[i].ContactLoad) { found = true; break; }
            if (!found) throw new ArgumentException("Contact-load read is missing.");
        }
    }

    private int LoadSlot(GpuContactLoadSensorId sensor)
    {
        for (var i = 0; i < _nodes.Length; i++)
            if (_routes[i].Sensor == ActivationSensor.ContactLoad && _nodes[i].ContactLoad == sensor) return i;
        return -1;
    }

    private void CommitContactLoad(int slot, ref ActivationLatch value, ref ActivationMemory row,
        ContactLoadSensorRead item, SimulationTick boundary, ActivationTime end, IPhysicsSceneDeclaration scene)
    {
        var node = _nodes[slot];
        var latched = value.Phase == ActivationPhase.Latched;
        var due = row.DueTick;
        var hold = node.ReleaseHoldTicks;
        if (latched != (due != 0) || due != 0 && (due < boundary.Value || due > boundary.Value - 1 + hold))
            throw new ArgumentException("Contact-load release hold differs from its committed level.");
        var occurrence = new ActivationOccurrence(ActivationOccurrenceKind.ContactLoad, node.Id, end,
            new(new(item.Sensor.Value), item.Frame, item.Region, end, new(0f), ActivationCauseKind.Physical));
        ValidateLoadOrigin(occurrence, slot, scene);
        if (item.Phase != ContactLoadPhase.Loaded)
        {
            if (latched && boundary.Value >= due)
            {
                value = ActivationLatch.Clear(node);
                row = ActivationMemory.Clear(node);
                _transitions.Add(new(ActivationTransitionKind.LevelChanged, node.Id, default, 0, ActivationPhase.Clear));
            }
            return;
        }

        row = row with { DueTick = checked(boundary.Value + hold) };
        if (latched) return;
        value = ActivationLatch.From(node, occurrence);
        _transitions.Add(new(ActivationTransitionKind.LevelChanged, node.Id, occurrence, 0, ActivationPhase.Latched));
    }

    private void ValidateLoadOrigin(ActivationOccurrence occurrence, int slot, IPhysicsSceneDeclaration scene)
    {
        occurrence.Validate();
        _ = ActivationOccurrenceRoute.TryGet(occurrence.Kind, out var route);
        ValidateOrigin(occurrence, slot, route, scene);
    }

    /// <summary>The memory rows belong to exactly this network's pulse-count, oscillator and passage nodes, in node order.</summary>
    public void ValidateMemory(PhysicsMemoryRead memory)
    {
        if (memory.Count != _memoryNodes.Length) throw new ArgumentException("Activation memory population changed.");
        for (var i = 0; i < _memoryNodes.Length; i++)
        {
            if (memory[i].Node != _memoryNodes[i].Id || memory[i].Kind != _memoryNodes[i].Kind)
                throw new ArgumentException("Activation memory identity changed.");
        }
    }

    private void ValidatePopulation(PhysicsActivationRead activations, PhysicsTimerRead timers)
    {
        // The read values own validated copies; installation adds the population and identity checks.
        if (activations.Count != _nodes.Length || timers.Count != _timers.Length)
            throw new ArgumentException("Discrete checkpoint population changed.");
        for (var i = 0; i < _nodes.Length; i++)
        {
            if (activations[i].Node != _nodes[i].Id || activations[i].Owner != _nodes[i].Owner)
                throw new ArgumentException("Activation checkpoint identity changed.");
        }
        for (var i = 0; i < _timers.Length; i++)
        {
            if (timers[i].Node != _timers[i].Node) throw new ArgumentException("Timer checkpoint identity changed.");
        }
    }

    public void ValidateRead(ActivationCheckpoint checkpoint, SimulationTick tick, uint substeps, IPhysicsSceneDeclaration scene)
    {
        ValidatePopulation(checkpoint.Activations, checkpoint.Timers);
        if (substeps != _substeps) throw new ArgumentException("Activation clock changed.");
        var end = ActivationTime.Boundary(tick, substeps);
        ValidateLatchedRead(checkpoint, tick, end, scene);
        for (var i = 0; i < _timers.Length; i++)
            ValidateTimerRead(checkpoint.Timers[i], _timers[i], checkpoint, tick, end, scene);
        ValidateCommittedMemory(checkpoint, tick, end, scene);
    }

    private void ValidateLatchedRead(ActivationCheckpoint checkpoint, SimulationTick tick, ActivationTime end, IPhysicsSceneDeclaration scene)
    {
        var values = checkpoint.Activations;
        var window = new EmissionWindow(tick.Value, true, scene);
        for (var i = 0; i < _nodes.Length; i++)
        {
            var value = values[i];
            if (tick.Value == 0 && value.Phase != ActivationPhase.Clear)
                throw new ArgumentException("Admission retained an activation.");
            if (value.Phase == ActivationPhase.Clear) continue;
            var route = ValidateOccurrenceOwnership(value.Occurrence, end, scene);
            _latched[i](this, _nodes[i], value.Occurrence, route, checkpoint, window);
        }
        ValidateClearRead(checkpoint, window);
    }

    private void ValidateClearRead(ActivationCheckpoint checkpoint, EmissionWindow window)
    {
        var values = checkpoint.Activations;
        for (var i = 0; i < _nodes.Length; i++)
        {
            if (values[i].Phase != ActivationPhase.Clear) continue;
            var node = _nodes[i];
            if (FollowsInput(_routes[i]) && MatchInput(node.Id, checkpoint, default, window) != InputMatch.Missing)
                throw new ArgumentException("Activation output was lost.");
            if (_routes[i].ClearsEachTick && HasCurrentInput(node.Id, PortRole.ActivationIn, checkpoint, window))
                throw new ArgumentException("Physical request output was lost.");
            if (_routes[i].Input == ActivationInput.Memory && HasCurrentInput(node.Id, PortRole.SetIn, checkpoint, window) &&
                !MayHaveReset(node.Id, checkpoint, window))
                throw new ArgumentException("Memory output was lost after a routed Set.");
        }
    }

    private static bool FollowsInput(ActivationNodeRoute route) =>
        route.Input == ActivationInput.FollowLevel || RetainsFirstInput(route);

    private static bool RetainsFirstInput(ActivationNodeRoute route) =>
        route.Input == ActivationInput.FirstOccurrence && !route.ClearsEachTick;

    private delegate void ValidateLatched(ActivationNetwork network, ActivationNodeDeclaration node,
        ActivationOccurrence occurrence, ActivationOccurrenceRoute route, ActivationCheckpoint checkpoint, EmissionWindow window);

    private static readonly FrozenDictionary<ActivationNodeKind, ValidateLatched> LatchedRoutes =
        new Dictionary<ActivationNodeKind, ValidateLatched>
        {
            [ActivationNodeKind.ContactSource] = SelfOwned("Physical activation does not own its trigger."),
            [ActivationNodeKind.OrientationSource] = SelfOwned("Orientation activation does not own its sensor."),
            [ActivationNodeKind.PassageSource] = SelfOwned("Passage activation does not own its sensor."),
            [ActivationNodeKind.ContactLoadSource] = SelfOwned("Contact-load level does not own its row."),
            [ActivationNodeKind.IntegritySource] = SelfOwned("Integrity activation does not own its observer."),
            [ActivationNodeKind.PulseCount] = SelfOwned("Pulse-count activation does not own its emission."),
            [ActivationNodeKind.Oscillator] = SelfOwned("Oscillator activation does not own its emission."),
            [ActivationNodeKind.Memory] = RequireSet,
            [ActivationNodeKind.PhysicalRequest] = RequireCurrentRequest,
            [ActivationNodeKind.StickyFirstInput] = RequireFollowedRead,
            [ActivationNodeKind.Level] = RequireFollowedRead,
            [ActivationNodeKind.Timer] = static (_, _, _, _, _, _) => { }, // The transition is validated with its timer row.
        }.ToFrozenDictionary();

    private static ValidateLatched SelfOwned(string reason) => (_, node, occurrence, route, _, _) =>
    {
        if (route.Emitter != node.Kind || occurrence.Emitter != node.Id) throw new ArgumentException(reason);
    };

    private static void RequireSet(ActivationNetwork network, ActivationNodeDeclaration node, ActivationOccurrence occurrence,
        ActivationOccurrenceRoute _, ActivationCheckpoint checkpoint, EmissionWindow window)
    {
        const string unownedSet = "Memory state is not owned by a routed Set.";
        if (!network.HasEmittedInput(node.Id, occurrence, PortRole.SetIn, checkpoint, window))
            throw new ArgumentException(unownedSet);
        if (network.HasCurrentInput(node.Id, PortRole.ResetIn, checkpoint, window))
            throw new ArgumentException("Memory retained output after a routed Reset.");
        if (network.HasWinningCurrentInput(node.Id, PortRole.SetIn, occurrence, checkpoint, window))
            throw new ArgumentException(unownedSet);
    }

    private static void RequireCurrentRequest(ActivationNetwork network, ActivationNodeDeclaration node, ActivationOccurrence occurrence,
        ActivationOccurrenceRoute _, ActivationCheckpoint checkpoint, EmissionWindow window)
    {
        if (!network.HasEmittedInput(node.Id, occurrence, PortRole.ActivationIn, checkpoint, window) ||
            (!window.ContainsCurrent(occurrence.Time, network._substeps) && !network.CanArriveLate(occurrence)) ||
            network.HasWinningCurrentInput(node.Id, PortRole.ActivationIn, occurrence, checkpoint, window))
            throw new ArgumentException("Physical request is not owned by a routed occurrence.");
    }

    private bool HasCurrentInput(ActivationNodeId target, PortRole role, ActivationCheckpoint checkpoint, EmissionWindow window)
    {
        foreach (var edge in _edges)
            if (edge.Target == target && edge.Input == role && TryCurrentPulse(edge.Source, checkpoint, window, out _))
                return true;
        return false;
    }

    private bool MayHaveReset(ActivationNodeId target, ActivationCheckpoint checkpoint, EmissionWindow window)
    {
        foreach (var edge in _edges)
        {
            if (edge.Target != target || edge.Input != PortRole.ResetIn) continue;
            var slot = Slot(edge.Source);
            var source = checkpoint.Activations[slot];
            if (source.Phase == ActivationPhase.Latched && CouldDeliverReset(slot, source.Occurrence, checkpoint, window))
                return true;
        }
        return false;
    }

    private bool CouldDeliverReset(int slot, ActivationOccurrence first, ActivationCheckpoint checkpoint, EmissionWindow window)
    {
        if (window.ContainsCurrent(first.Time, _substeps) || CanArriveLate(first)) return true;
        return first.Kind == ActivationOccurrenceKind.OscillatorTick &&
            SourceSupports(slot, ClockAtBoundary(first, window), checkpoint, window);
    }

    private bool HasWinningCurrentInput(ActivationNodeId target, PortRole role, ActivationOccurrence expected,
        ActivationCheckpoint checkpoint, EmissionWindow window, bool rearming = false)
    {
        foreach (var edge in _edges)
        {
            if (edge.Target != target || edge.Input != role ||
                (edge.Source == expected.Emitter && expected.Kind != ActivationOccurrenceKind.Passage)) continue;
            if (role == PortRole.SetIn)
            {
                if (HasWinningSetAlternative(edge.Source, expected, checkpoint, window)) return true;
            }
            else if (TryRacingPulse(edge.Source, expected, checkpoint, window, out var actual) &&
                WinsFirstInput(actual, expected, checkpoint, window, rearming)) return true;
        }
        return false;
    }

    private bool HasWinningSetAlternative(ActivationNodeId emitter, ActivationOccurrence expected,
        ActivationCheckpoint checkpoint, EmissionWindow window)
    {
        var slot = Slot(emitter);
        var first = checkpoint.Activations[slot].Occurrence;
        var exact = ReconstructRawCause(slot, ThresholdRawRoot(expected), expected, checkpoint.Activations);
        if (SetContenderWins(slot, first, expected, checkpoint, window)) return true;
        if (exact != first && SetContenderWins(slot, exact, expected, checkpoint, window)) return true;
        return TryCurrentPulse(emitter, checkpoint, window, out var current) && current != first && current != exact &&
            WinsSetInKnownDelivery(current, expected, checkpoint, window);
    }

    private bool SetContenderWins(int slot, ActivationOccurrence contender, ActivationOccurrence expected,
        ActivationCheckpoint checkpoint, EmissionWindow window) =>
        contender != default && WinsSetInKnownDelivery(contender, expected, checkpoint, window) &&
        SourceSupports(slot, contender, checkpoint, window);

    private bool WinsFirstInput(ActivationOccurrence actual, ActivationOccurrence expected,
        ActivationCheckpoint checkpoint, EmissionWindow window, bool rearming) =>
        (rearming && IsProvenScheduledBeforePhysical(actual, expected, checkpoint, window)) ||
        PrecedesInput(actual, expected, checkpoint, window, permanent: false);

    private bool WinsSetInKnownDelivery(ActivationOccurrence actual, ActivationOccurrence expected,
        ActivationCheckpoint checkpoint, EmissionWindow window) =>
        Compare(actual, expected) < 0 &&
        (BothCurrent(actual, expected, window) || SharesProvenDelivery(actual, expected, checkpoint));

    private bool BothCurrent(ActivationOccurrence actual, ActivationOccurrence expected, EmissionWindow window) =>
        window.ContainsCurrent(actual.Time, _substeps) && window.ContainsCurrent(expected.Time, _substeps);

    private bool SharesProvenDelivery(ActivationOccurrence actual, ActivationOccurrence expected, ActivationCheckpoint checkpoint) =>
        actual.Time == expected.Time &&
        (RequiredPredecessor(actual, expected, checkpoint) || RequiredPredecessor(expected, actual, checkpoint) ||
            JointTimerOutputs(actual, expected, checkpoint) || BothExactClockDeliveries(actual, expected));

    private bool TryRacingPulse(ActivationNodeId emitter, ActivationOccurrence expected, ActivationCheckpoint checkpoint,
        EmissionWindow window, out ActivationOccurrence occurrence)
    {
        var slot = Slot(emitter);
        var exact = ReconstructRawCause(slot, ThresholdRawRoot(expected), expected, checkpoint.Activations);
        if (exact != default && SourceSupports(slot, exact, checkpoint, window))
        {
            occurrence = exact;
            return true;
        }
        if (TryCurrentPulse(emitter, checkpoint, window, out occurrence)) return true;
        occurrence = checkpoint.Activations[slot].Occurrence;
        // A necessary equal-time predecessor or a timer with the same unique trigger
        // shares this delivery even when both nominal stamps are older.
        return SharesProvenDelivery(occurrence, expected, checkpoint) && SourceSupports(slot, occurrence, checkpoint, window);
    }

    private static bool BothExactClockDeliveries(ActivationOccurrence actual, ActivationOccurrence expected) =>
        HasExactClockDelivery(actual) && HasExactClockDelivery(expected);

    private bool TryCurrentPulse(ActivationNodeId emitter, ActivationCheckpoint checkpoint, EmissionWindow window,
        out ActivationOccurrence occurrence)
    {
        var slot = Slot(emitter);
        var latch = checkpoint.Activations[slot];
        occurrence = latch.Occurrence;
        if (latch.Phase != ActivationPhase.Latched) return false;
        if (window.ContainsCurrent(occurrence.Time, _substeps) && SourceSupports(slot, occurrence, checkpoint, window)) return true;
        if (!EvidenceRoutes.TryGetValue(_nodes[slot].Kind, out var evidence) || evidence.Current is not { } current ||
            !ActivationOccurrenceRoute.TryGet(occurrence.Kind, out var route) || _nodes[slot].Kind != route.Emitter) return false;
        occurrence = current(this, slot, occurrence, EmissionMemory(slot, checkpoint.Memory), window);
        return occurrence != default && window.ContainsCurrent(occurrence.Time, _substeps) &&
            SourceSupports(slot, occurrence, checkpoint, window);
    }

    private bool HasRoutedInput(ActivationNodeId target, ActivationNodeId source, PortRole role)
    {
        foreach (var edge in _edges)
            if (edge.Target == target && edge.Source == source && edge.Input == role) return true;
        return false;
    }

    private static void RequireFollowedRead(ActivationNetwork network, ActivationNodeDeclaration node,
        ActivationOccurrence occurrence, ActivationOccurrenceRoute _, ActivationCheckpoint checkpoint, EmissionWindow window)
    {
        if (network.MatchInput(node.Id, checkpoint, occurrence, window) != InputMatch.Exact)
            throw new ArgumentException("Activation target differs from its routed source.");
    }

    private static bool MatchesTimerDeadline(ActivationTimerState state, ActivationTimerDeclaration declared, uint substeps)
    {
        return ActivationTimerTransitions.TryDeadline(state.Input.Time, declared.DurationTicks, substeps, out var start, out var due) &&
            state.StartedTick == start && state.DueTick == due;
    }

    private void ValidateRearmingTimer(ActivationTimerState state, ActivationTimerDeclaration declared,
        ActivationCheckpoint checkpoint, SimulationTick tick, ActivationTime end, IPhysicsSceneDeclaration scene)
    {
        var slot = Slot(state.Node);
        if (checkpoint.Activations[slot] != ActivationLatch.Clear(_nodes[slot]))
            throw new ArgumentException("Silent timer retained an output.");
        if (state.Phase == ActivationTimerPhase.Ready)
        {
            if (HasCurrentInput(state.Node, PortRole.ActivationIn, checkpoint, new(tick.Value, true, scene)))
                throw new ArgumentException("Rearming timer read differs from its declaration or deadline.");
            return;
        }
        ValidateOccurrenceOwnership(state.Input, end, scene);
        if (!HasTimerInput(state, declared, checkpoint, new(tick.Value, true, scene)) || state.Phase != ActivationTimerPhase.Counting ||
            !MatchesTimerDeadline(state, declared, _substeps) ||
            ActivationTimerTransitions.PhaseFromDeadline(declared, state.DueTick, tick) != ActivationTimerPhase.Counting)
            throw new ArgumentException("Rearming timer read differs from its declaration or deadline.");
    }

    private void ValidateTimerRead(ActivationTimerState state, ActivationTimerDeclaration declared,
        ActivationCheckpoint checkpoint, SimulationTick tick, ActivationTime end, IPhysicsSceneDeclaration scene)
    {
        var slot = Slot(state.Node);
        if (declared.Completion == TimerCompletionPolicy.Rearm)
        {
            ValidateRearmingTimer(state, declared, checkpoint, tick, end, scene);
            return;
        }
        var values = checkpoint.Activations;
        var input = MatchInput(state.Node, checkpoint, state.Input, new(tick.Value, true, scene));
        if (input == InputMatch.Missing)
        {
            if (state != ActivationTimerState.Ready(state.Node) || values[slot].Phase != ActivationPhase.Clear)
                throw new ArgumentException("Disconnected timer retained state.");
            return;
        }
        if (state.Phase != ActivationTimerPhase.Ready) ValidateOccurrenceOwnership(state.Input, end, scene);
        var phase = ActivationTimerTransitions.PhaseFromDeadline(declared, state.DueTick, tick);
        if (input != InputMatch.Exact || !MatchesTimerDeadline(state, declared, _substeps) || state.Phase != phase)
            throw new ArgumentException("Timer read differs from its declaration, input or deadline.");
        var output = values[slot];
        if (!MatchesTimerOutput(slot, declared, state, output)) throw new ArgumentException("Timer completion output changed.");
    }

    private bool MatchesTimerOutput(int slot, ActivationTimerDeclaration declared, ActivationTimerState state, ActivationLatch output) =>
        state.Phase == ActivationTimerPhase.Finished
            ? output.Phase == ActivationPhase.Latched && MatchesElapsedOutput(declared, state, output.Occurrence)
            : output == ActivationLatch.Clear(_nodes[slot]);

    private bool TryElapsedInput(int slot, ActivationOccurrence occurrence, PhysicsTimerRead timers, out ActivationOccurrence input)
    {
        var index = TimerSlot(_nodes[slot].Id);
        var state = timers[index];
        var declaration = _timers[index];
        input = state.Input;
        return state.Phase == ActivationTimerPhase.Finished && input.Time < occurrence.Time &&
            MatchesTimerDeadline(state, declaration, _substeps) && MatchesElapsedOutput(declaration, state, occurrence);
    }

    private bool MatchesElapsedOutput(ActivationTimerDeclaration declared, ActivationTimerState state, ActivationOccurrence occurrence) =>
        declared.ElapsedSignal == TimerElapsedSignal.Activation && state.Elapsed(_substeps) == occurrence;

    private ActivationOccurrenceRoute ValidateOccurrenceOwnership(ActivationOccurrence occurrence, ActivationTime end, IPhysicsSceneDeclaration scene)
    {
        // Population validation already admitted the occurrence and its provenance shape.
        _ = ActivationOccurrenceRoute.TryGet(occurrence.Kind, out var route);
        if (occurrence.Time.CompareTo(end) > 0) throw new ArgumentException("Future activation read.");
        var emitter = RequireOccurrenceEmitter(occurrence.Emitter, route.Emitter);
        ValidateOrigin(occurrence, emitter, route, scene);
        return route;
    }

    private enum OriginRefusal : byte
    {
        None, Node, PhysicalNode, Contact, Orientation, Passage, ContactLoad, Integrity, Unknown, Target, Collider
    }

    private void ValidateOrigin(ActivationOccurrence occurrence, int emitter, ActivationOccurrenceRoute route, IPhysicsSceneDeclaration scene)
    {
        var refusal = OriginRefusalFor(occurrence, emitter, route, scene);
        if (refusal == OriginRefusal.None) return;
        throw new ArgumentException(refusal switch
        {
            OriginRefusal.Node => "Activation cause names no originating node.",
            OriginRefusal.PhysicalNode => "Scheduled node output has physical provenance.",
            OriginRefusal.Contact => "Activation cause differs from the declared contact.",
            OriginRefusal.Orientation => "Activation cause differs from the declared orientation sensor.",
            OriginRefusal.Passage => "Activation cause differs from the declared passage sensor.",
            OriginRefusal.ContactLoad => "Activation cause differs from the declared contact-load row.",
            OriginRefusal.Integrity => "Activation cause differs from the declared integrity observer.",
            OriginRefusal.Target => "Activation cause target is not dynamic.",
            OriginRefusal.Collider => "Activation cause collider is unowned.",
            _ => "Activation cause names no declared source."
        });
    }

    private OriginRefusal OriginRefusalFor(ActivationOccurrence occurrence, int emitter, ActivationOccurrenceRoute route,
        IPhysicsSceneDeclaration scene)
    {
        if (occurrence.Cause.Kind == ActivationCauseKind.Node)
            return OwnsNodeCause(occurrence, emitter, route) ? OriginRefusal.None : OriginRefusal.Node;
        if (route.Provenance == ActivationProvenance.Node) return OriginRefusal.PhysicalNode;
        return PhysicalOriginRefusal(occurrence, emitter, route, scene);
    }

    private int RequireOccurrenceEmitter(ActivationNodeId node, ActivationNodeKind kind)
    {
        var emitter = Slot(node);
        if (emitter < 0 || _nodes[emitter].Kind != kind) throw new ArgumentException("Foreign activation emitter.");
        return emitter;
    }

    private static OriginRefusal PhysicalBodyRefusal(ActivationCause cause, IPhysicsSceneDeclaration scene,
        GpuBodyId colliderOwner, bool contactLoad = false)
    {
        var dynamicTarget = false;
        foreach (var body in scene.Bodies)
            if (body.Id == cause.Body && body.Motion == RigidMotionKind.Dynamic) dynamicTarget = true;
        if (!dynamicTarget && !contactLoad) return OriginRefusal.Target;
        foreach (var collider in scene.Colliders)
            if (collider.Id == cause.Collider && collider.Body == colliderOwner) return OriginRefusal.None;
        return OriginRefusal.Collider;
    }

    private bool OwnsNodeCause(ActivationOccurrence occurrence, int emitter, ActivationOccurrenceRoute route)
    {
        var origin = Slot(new(occurrence.Cause.Source.Value));
        return origin >= 0 && _nodes[origin].Kind == ActivationNodeKind.Oscillator &&
            _nodes[origin].Owner == occurrence.Cause.Body &&
            occurrence.Cause.Time.Ordinal % _substeps == 0 && occurrence.Cause.Time.Phase == 0 &&
            (route.Provenance & ActivationProvenance.Node) != 0 &&
            (route.Timing != ActivationOccurrenceTiming.AtCause || origin == emitter);
    }

    private bool OwnsContactCause(ActivationOccurrence occurrence, int emitter, ContactTriggerDeclaration contact,
        IPhysicsSceneDeclaration scene, ActivationOccurrenceRoute route)
    {
        var admittedTarget = false;
        foreach (var body in scene.Bodies)
            if (body.Id == occurrence.Cause.Body && body.Motion == RigidMotionKind.Dynamic &&
                contact.Targets.Contains(body.Id, body.Payload)) admittedTarget = true;
        return (route.Provenance & ActivationProvenance.Contact) != 0 && admittedTarget &&
            occurrence.Cause.ApproachSpeed.Value >= contact.Threshold.Value &&
            (route.Emitter != ActivationNodeKind.ContactSource || _nodes[emitter].Owner == contact.Owner) &&
            IsOwnSensorSource(occurrence.Cause.Source, emitter, ActivationSensor.Contact);
    }

    private static OriginRefusal ContactColliderRefusal(ActivationCause cause, IPhysicsSceneDeclaration scene, GpuBodyId owner)
    {
        foreach (var collider in scene.Colliders)
            if (collider.Id == cause.Collider && PhysicsGpuAbi.ImpactColliderAdmitted(collider.Id, collider.Body == owner, collider.Participation))
                return OriginRefusal.None;
        return OriginRefusal.Collider;
    }

    private bool OwnsOrientationCause(ActivationOccurrence occurrence, int emitter, OrientationSensorDeclaration turned,
        ActivationOccurrenceRoute route) =>
        (route.Provenance & ActivationProvenance.Orientation) != 0 && turned.Body == occurrence.Cause.Body &&
        occurrence.Cause.ApproachSpeed.Value == 0f && IsOwnSensorSource(occurrence.Cause.Source, emitter, ActivationSensor.Orientation);

    private bool OwnsPassageCause(ActivationOccurrence occurrence, int emitter, ActivationOccurrenceRoute route) =>
        (route.Provenance & ActivationProvenance.Passage) != 0 &&
        IsOwnSensorSource(occurrence.Cause.Source, emitter, ActivationSensor.Passage);

    private bool OwnsLoadCause(ActivationOccurrence occurrence, int emitter, ContactLoadSensorDeclaration row,
        ActivationOccurrenceRoute route) =>
        (route.Provenance & ActivationProvenance.ContactLoad) != 0 &&
        IsOwnSensorSource(occurrence.Cause.Source, emitter, ActivationSensor.ContactLoad) &&
        _nodes[emitter].Owner == row.Frame && occurrence.Cause.Body == row.Frame && occurrence.Cause.Collider == row.Region;

    /// <summary>An integrity pulse's cause names its node's own observer, a declared body other than the observer's owner, that body's
    /// lowest-id collider (the pair groups by body, so the body's first collider stands for it) and no approach speed.</summary>
    private bool OwnsIntegrityCause(ActivationOccurrence occurrence, int emitter, ContactIntegrityDeclaration observer,
        IPhysicsSceneDeclaration scene, ActivationOccurrenceRoute route)
    {
        var cause = occurrence.Cause;
        return (route.Provenance & ActivationProvenance.Integrity) != 0 && cause.Body != observer.Owner &&
            cause.Collider != default && cause.Collider == StrikerCollider(scene, cause.Body) && cause.ApproachSpeed.Value == 0f &&
            IsOwnSensorSource(cause.Source, emitter, ActivationSensor.Integrity);
    }

    /// <summary>The lowest-id collider of <paramref name="body"/>, or none when the scene declares it no collider.</summary>
    private static GpuColliderId StrikerCollider(IPhysicsSceneDeclaration scene, GpuBodyId body)
    {
        GpuColliderId first = default;
        foreach (var collider in scene.Colliders)
            if (collider.Body == body && (first == default || collider.Id.Value < first.Value)) first = collider.Id;
        return first;
    }

    private OriginRefusal PhysicalOriginRefusal(ActivationOccurrence occurrence, int emitter, ActivationOccurrenceRoute route,
        IPhysicsSceneDeclaration scene)
    {
        // One allocated source ID names at most one trigger or sensor.
        var cause = occurrence.Cause;
        foreach (var contact in scene.Triggers)
            if (contact.Id.Value == cause.Source.Value)
                return OwnsContactCause(occurrence, emitter, contact, scene, route)
                    ? ContactColliderRefusal(cause, scene, contact.Owner) : OriginRefusal.Contact;
        foreach (var turned in scene.OrientationSensors)
            if (turned.Id.Value == cause.Source.Value)
                return OwnsOrientationCause(occurrence, emitter, turned, route)
                    ? SelectedColliderRefusal(cause, scene, ActivationSensor.Orientation) : OriginRefusal.Orientation;
        if (HasPassageSource(new(cause.Source.Value)))
            return OwnsPassageCause(occurrence, emitter, route)
                ? SelectedColliderRefusal(cause, scene, ActivationSensor.Passage) : OriginRefusal.Passage;
        foreach (var load in scene.ContactLoadSensors)
            if (load.Id.Value == cause.Source.Value)
                return OwnsLoadCause(occurrence, emitter, load, route)
                    ? PhysicalBodyRefusal(cause, scene, load.Frame, contactLoad: true) : OriginRefusal.ContactLoad;
        foreach (var observer in scene.IntegrityObservers)
            if (observer.Id.Value == cause.Source.Value)
                return OwnsIntegrityCause(occurrence, emitter, observer, scene, route) ? OriginRefusal.None : OriginRefusal.Integrity;
        return OriginRefusal.Unknown;
    }

    private static OriginRefusal SelectedColliderRefusal(ActivationCause cause, IPhysicsSceneDeclaration scene, ActivationSensor sensor)
    {
        var body = PhysicalBodyRefusal(cause, scene, cause.Body);
        if (body != OriginRefusal.None) return body;
        return UsesSelectedCollider(cause, scene, sensor) ? OriginRefusal.None : OriginRefusal.Collider;
    }

    private static bool UsesSelectedCollider(ActivationCause cause, IPhysicsSceneDeclaration scene, ActivationSensor sensor) =>
        SensorColliderSelection.ForBody(scene, cause.Body, sensor) == cause.Collider;

    private enum InputMatch { Missing, Different, Exact }

    private InputMatch MatchInput(ActivationNodeId target, ActivationCheckpoint checkpoint,
        ActivationOccurrence expected, EmissionWindow window)
    {
        var match = InputMatch.Missing;
        foreach (var edge in _edges)
        {
            if (edge.Target != target) continue;
            var slot = Slot(edge.Source);
            var source = checkpoint.Activations[slot];
            if (source.Phase != ActivationPhase.Latched) continue;
            if (source.Occurrence == expected)
            {
                // Installed admission checks each retained source before returning the read.
                // Due preflight must establish that evidence here.
                if (!window.Observed && !SourceSupports(slot, expected, checkpoint, window)) return InputMatch.Different;
                match = InputMatch.Exact;
                break;
            }
            match = InputMatch.Different;
        }
        if (match == InputMatch.Exact && HasProvenEarlierInputs(target, expected, checkpoint, window, [], out _))
            return InputMatch.Different;
        return match;
    }

    private bool HasProvenEarlierInputs(ActivationNodeId target, ActivationOccurrence expected, ActivationCheckpoint checkpoint,
        EmissionWindow window, ReadOnlySpan<WitnessSlot> evidence, out int dependency, uint required = 1)
    {
        dependency = -1;
        foreach (var edge in _edges)
        {
            if (edge.Target != target) continue;
            var earlier = CountEarlierReceipts(Slot(edge.Source), expected, checkpoint, window, evidence, required, out dependency);
            if (dependency >= 0) return false;
            if (earlier >= required) return true;
            required -= (uint)earlier;
        }
        return false;
    }

    private ulong CountEarlierReceipts(int slot, ActivationOccurrence expected, ActivationCheckpoint checkpoint, EmissionWindow window,
        ReadOnlySpan<WitnessSlot> evidence, uint required, out int dependency)
    {
        dependency = -1;
        var first = checkpoint.Activations[slot].Occurrence;
        if (first == default) return 0;
        var firstCounted = PrecedesInput(first, expected, checkpoint, window, permanent: true) &&
            CheckSource(slot, first, checkpoint, window, evidence, out dependency);
        var count = firstCounted ? 1UL : 0UL;
        if (dependency >= 0 || count >= required) return count;
        if (EvidenceRoutes.TryGetValue(_nodes[slot].Kind, out var route))
            count += route.MoreEarlierReceipts(this, slot, first, expected, checkpoint, window, firstCounted);
        return count;
    }

    private bool PrecedesInput(ActivationOccurrence actual, ActivationOccurrence expected,
        ActivationCheckpoint checkpoint, EmissionWindow window, bool permanent)
    {
        if (actual == expected || actual.Time > expected.Time) return false;
        if (permanent && ProvesEarlierPermanentInput(actual, expected)) return true;
        if (RequiredPredecessor(actual, expected, checkpoint)) return true;
        if (JointTimerOutputs(actual, expected, checkpoint)) return Compare(actual, expected) < 0;
        // Physical inputs stamped within the observed boundary had to enter its
        // prequeue. Earlier stamps alone do not establish a past delivery or phase.
        return ProvenPhysicalQueuePrecedence(actual, expected, checkpoint, window);
    }

    private static bool ProvesEarlierPermanentInput(ActivationOccurrence actual, ActivationOccurrence expected) =>
        (actual.Emitter == expected.Emitter && actual.Kind == expected.Kind) ||
        (HasExactClockDelivery(actual) && actual.Time < expected.Time);

    private bool ProvenPhysicalQueuePrecedence(ActivationOccurrence actual, ActivationOccurrence expected,
        ActivationCheckpoint checkpoint, EmissionWindow window)
    {
        if (Prequeued(actual.Kind) && Prequeued(expected.Kind))
            return Compare(actual, expected) < 0 &&
                (BothCurrent(actual, expected, window) || BothClocks(actual, expected));
        if (Prequeued(actual.Kind) && IsJointRawDerivation(expected, actual, window))
            return PrequeuedBeforeDerivation(actual, expected, checkpoint);
        if (Prequeued(expected.Kind) && IsJointRawDerivation(actual, expected, window))
            return DerivationBeforeBarrier(actual, expected, checkpoint);
        return ShareDerivationQueue(actual, expected, window) && DerivationBeforeDerivation(actual, expected, checkpoint);
    }

    private bool ShareDerivationQueue(ActivationOccurrence first, ActivationOccurrence second, EmissionWindow window) =>
        first.Kind == ActivationOccurrenceKind.ThresholdReached && second.Kind == first.Kind &&
        first.Time == first.Cause.Time && second.Time == second.Cause.Time &&
        (BothCurrent(first, second, window) || (first.Time == second.Time && BothExactClockDeliveries(first, second)));

    private bool PrequeuedBeforeDerivation(ActivationOccurrence raw, ActivationOccurrence derived, ActivationCheckpoint checkpoint)
    {
        var root = ReconstructedRoot(derived, checkpoint.Activations);
        return root != default && (Compare(raw, derived) < 0 || Compare(raw, root) < 0 ||
            TracePulseCountInputs(derived, root.Emitter, checkpoint, ceiling: raw) == PulseCountPaths.AfterCeiling);
    }

    private bool DerivationBeforeBarrier(ActivationOccurrence derived, ActivationOccurrence barrier,
        ActivationCheckpoint checkpoint, ActivationOccurrence sharedRoot = default)
    {
        var root = ReconstructedRoot(derived, checkpoint.Activations);
        // The shared ancestor has already run for both branches. Every possible
        // path after it must run before this barrier.
        var upstream = sharedRoot == default ? root : sharedRoot;
        return upstream != default && Compare(derived, barrier) < 0 &&
            TracePulseCountInputs(derived, upstream.Emitter, checkpoint, ceiling: barrier, sharedRoot: sharedRoot) == PulseCountPaths.Through;
    }

    private bool DerivationBeforeDerivation(ActivationOccurrence actual, ActivationOccurrence expected,
        ActivationCheckpoint checkpoint)
    {
        var root = ReconstructedRoot(expected, checkpoint.Activations);
        if (root == default) return false;
        var sharedRoot = root == ReconstructedRoot(actual, checkpoint.Activations) ? root : default;
        var barrier = sharedRoot == default && Compare(root, expected) > 0 ? root : expected;
        if (BeforeDerivedBarrier(actual, barrier, checkpoint, sharedRoot)) return true;
        for (var i = 0; i < checkpoint.Activations.Count; i++)
        {
            var candidate = checkpoint.Activations[i].Occurrence;
            if (candidate.Kind != ActivationOccurrenceKind.ThresholdReached || candidate.Time != expected.Time ||
                Compare(candidate, barrier) <= 0 || !RequiredPredecessor(candidate, expected, checkpoint)) continue;
            if (BeforeDerivedBarrier(actual, candidate, checkpoint, sharedRoot)) return true;
        }
        return false;
    }

    private bool BeforeDerivedBarrier(ActivationOccurrence actual, ActivationOccurrence barrier,
        ActivationCheckpoint checkpoint, ActivationOccurrence sharedRoot)
    {
        if (DerivationBeforeBarrier(actual, barrier, checkpoint, sharedRoot)) return true;
        if (sharedRoot == default || barrier.Kind != ActivationOccurrenceKind.ThresholdReached) return false;
        for (var i = 0; i < checkpoint.Activations.Count; i++)
        {
            var ancestor = checkpoint.Activations[i].Occurrence;
            if (SharesRequiredPulseCount(ancestor, actual, barrier, checkpoint) &&
                DerivationBeforeBarrier(actual, barrier, checkpoint, ancestor)) return true;
        }
        return false;
    }

    private bool SharesRequiredPulseCount(ActivationOccurrence ancestor, ActivationOccurrence actual,
        ActivationOccurrence barrier, ActivationCheckpoint checkpoint) =>
        ancestor.Kind == ActivationOccurrenceKind.ThresholdReached && ancestor != actual && ancestor != barrier &&
        ancestor.Time == actual.Time && RequiredPredecessor(ancestor, actual, checkpoint) &&
        RequiredPredecessor(ancestor, barrier, checkpoint);

    private static bool BothClocks(ActivationOccurrence first, ActivationOccurrence second) =>
        first.Kind == ActivationOccurrenceKind.OscillatorTick && second.Kind == ActivationOccurrenceKind.OscillatorTick;

    private bool IsJointRawDerivation(ActivationOccurrence pulse, ActivationOccurrence raw, EmissionWindow window) =>
        pulse.Kind == ActivationOccurrenceKind.ThresholdReached && pulse.Time == pulse.Cause.Time &&
        (BothCurrent(pulse, raw, window) || (raw.Kind == ActivationOccurrenceKind.OscillatorTick && HasExactClockDelivery(pulse)));

    private ActivationOccurrence ReconstructedRoot(ActivationOccurrence pulse, PhysicsActivationRead values)
    {
        var slot = ThresholdRawRoot(pulse);
        return slot < 0 ? default : ReconstructRawCause(slot, slot, pulse, values);
    }

    private static bool HasExactClockDelivery(ActivationOccurrence occurrence) =>
        occurrence.Kind == ActivationOccurrenceKind.OscillatorTick ||
        (occurrence.Kind == ActivationOccurrenceKind.ThresholdReached &&
            occurrence.Cause.Kind == ActivationCauseKind.Node && occurrence.Cause.Time == occurrence.Time);

    private bool IsProvenScheduledBeforePhysical(ActivationOccurrence actual, ActivationOccurrence expected,
        ActivationCheckpoint checkpoint, EmissionWindow window) =>
        actual.Kind == ActivationOccurrenceKind.TimerElapsed && BothCurrent(actual, expected, window) &&
        (Prequeued(expected.Kind) || expected.Kind == ActivationOccurrenceKind.ThresholdReached) &&
        TryTimerInput(actual.Emitter, checkpoint, out var input) &&
        (HasExactClockDelivery(input) || PriorClockBoundaryProvesArming(input, actual.Time, checkpoint, window));

    private bool PriorClockBoundaryProvesArming(ActivationOccurrence input, ActivationTime deadline,
        ActivationCheckpoint checkpoint, EmissionWindow window)
    {
        // An elapsed antecedent may itself catch up late. A proven intervening
        // physical boundary forces every already-armed Clock-rooted deadline
        // in the necessary chain to have been delivered before this deadline.
        if (!HasNecessaryClockRoot(input, checkpoint)) return false;
        for (var slot = 0; slot < _nodes.Length; slot++)
        {
            if (_nodes[slot].Kind != ActivationNodeKind.Oscillator) continue;
            var witness = checkpoint.Activations[slot].Occurrence;
            if (witness.Time >= input.Time && witness.Time < deadline &&
                SourceSupports(slot, witness, checkpoint, window)) return true;
        }
        return false;
    }

    private bool HasNecessaryClockRoot(ActivationOccurrence input, ActivationCheckpoint checkpoint)
    {
        for (var remaining = _nodes.Length; remaining > 0; remaining--)
        {
            if (HasExactClockDelivery(input)) return true;
            if (input.Kind == ActivationOccurrenceKind.ThresholdReached &&
                !TryNecessaryElapsed(input, checkpoint, out input)) return false;
            if (input.Kind != ActivationOccurrenceKind.TimerElapsed ||
                !TryTimerInput(input.Emitter, checkpoint, out input)) return false;
        }
        return false;
    }

    private bool TryNecessaryElapsed(ActivationOccurrence threshold, ActivationCheckpoint checkpoint, out ActivationOccurrence elapsed)
    {
        foreach (var declaration in _timers)
        {
            var candidate = checkpoint.Activations[Slot(declaration.Node)].Occurrence;
            if (candidate.Kind != ActivationOccurrenceKind.TimerElapsed ||
                candidate.Time != threshold.Time || candidate.Cause != threshold.Cause) continue;
            if (TracePulseCountInputs(threshold, candidate.Emitter, checkpoint) != PulseCountPaths.Through) continue;
            elapsed = candidate;
            return true;
        }
        elapsed = default;
        return false;
    }

    private bool RequiredPredecessor(ActivationOccurrence actual, ActivationOccurrence expected, ActivationCheckpoint checkpoint) =>
        expected.Kind == ActivationOccurrenceKind.ThresholdReached && actual.Cause == expected.Cause &&
        (Prequeued(actual.Kind) || TracePulseCountInputs(expected, actual.Emitter, checkpoint) == PulseCountPaths.Through);

    private static bool Prequeued(ActivationOccurrenceKind kind) =>
        kind is not ActivationOccurrenceKind.ContactLoad &&
        ActivationOccurrenceRoute.TryGet(kind, out var route) && route.Timing == ActivationOccurrenceTiming.AtCause;

    private bool JointTimerOutputs(ActivationOccurrence first, ActivationOccurrence second, ActivationCheckpoint checkpoint)
    {
        if (first.Kind != ActivationOccurrenceKind.TimerElapsed || second.Kind != ActivationOccurrenceKind.TimerElapsed ||
            !TryTimerInput(first.Emitter, checkpoint, out var input)) return false;
        // One unique delivery starts both latch timers. The shorter timer either completes
        // first or joins the same catch-up queue with the earlier due stamp.
        return input.Kind != ActivationOccurrenceKind.Passage &&
            TryTimerInput(second.Emitter, checkpoint, out var other) && other == input;
    }

    private bool TryTimerInput(ActivationNodeId emitter, ActivationCheckpoint checkpoint, out ActivationOccurrence input)
    {
        input = default;
        var slot = Slot(emitter);
        if (slot < 0 || _nodes[slot].Kind != ActivationNodeKind.Timer) return false;
        var state = checkpoint.Timers[TimerSlot(emitter)];
        if (state.Phase != ActivationTimerPhase.Finished) return false;
        input = state.Input;
        return true;
    }

    // Contacts, passages and timer completions can first arrive with an older
    // stamp. A threshold can inherit it through a proved route.
    private bool CanArriveLate(ActivationOccurrence occurrence) => occurrence.Kind switch
    {
        ActivationOccurrenceKind.Contact or ActivationOccurrenceKind.Passage or ActivationOccurrenceKind.TimerElapsed => true,
        ActivationOccurrenceKind.ThresholdReached => occurrence.Time > occurrence.Cause.Time || HasLateRawRoot(occurrence.Cause),
        _ => false
    };

    private bool HasLateRawRoot(ActivationCause cause)
    {
        var slot = PulseCountRootSlot(cause);
        return slot >= 0 && _routes[slot].Sensor is ActivationSensor.Contact or ActivationSensor.Passage;
    }

    private int PulseCountRootSlot(ActivationCause cause)
    {
        if (cause.Kind == ActivationCauseKind.Node)
        {
            var oscillator = Slot(new(cause.Source.Value));
            return oscillator >= 0 && _nodes[oscillator].Kind == ActivationNodeKind.Oscillator ? oscillator : -1;
        }
        for (var slot = 0; slot < _nodes.Length; slot++)
            if (SensorSource(slot, _routes[slot].Sensor) == cause.Source) return slot;
        return -1;
    }

    [Flags]
    private enum PulseCountPaths : byte { None = 0, Through = 1, Bypass = 2, AfterCeiling = 4 }

    private PulseCountPaths TracePulseCountInputs(ActivationOccurrence descendant, ActivationNodeId upstream, ActivationCheckpoint checkpoint,
        ActivationOccurrence ceiling = default, ActivationOccurrence sharedRoot = default)
    {
        var slot = Slot(descendant.Emitter);
        if (slot < 0 || _nodes[slot].Kind != ActivationNodeKind.PulseCount) return PulseCountPaths.None;
        // The traversal is local to this proof and stores no delivery history. Only equal-time
        // derived observations need it. The admitted zero-delay pulse-count subgraph is acyclic.
        var size = checked(_nodes.Length * 2);
        int[]? rented = null;
        Span<int> storage = size <= 128 ? stackalloc int[size] : (rented = ArrayPool<int>.Shared.Rent(size));
        try
        {
            return TracePulseCountInputs(slot, upstream, descendant, checkpoint.Activations,
                storage[.._nodes.Length], storage.Slice(_nodes.Length, _nodes.Length), ceiling, sharedRoot);
        }
        finally
        {
            if (rented is not null) ArrayPool<int>.Shared.Return(rented);
        }
    }

    private PulseCountPaths TracePulseCountInputs(int descendant, ActivationNodeId upstream, ActivationOccurrence threshold,
        PhysicsActivationRead activations, Span<int> pending, Span<int> seen, ActivationOccurrence ceiling, ActivationOccurrence sharedRoot)
    {
        seen.Clear();
        var rawRoot = ThresholdRawRoot(threshold);
        var paths = PulseCountPaths.None;
        var count = 0;
        AddPulseCountPath(descendant, pending, seen, ref count);
        while (count != 0)
        {
            var target = _nodes[pending[--count]].Id;
            foreach (var edge in _edges)
            {
                if (edge.Target != target) continue;
                var slot = Slot(edge.Source);
                // Consider every retained input that could have supplied this exact cause
                // and stamp. A purely structural bypass cannot supply an observed pulse.
                var input = PulseCountInput(slot, rawRoot, threshold, activations);
                if (input == default) continue;
                if (ceiling != default && input != sharedRoot && Compare(input, ceiling) >= 0) { paths |= PulseCountPaths.AfterCeiling; continue; }
                if (edge.Source == upstream) { paths |= PulseCountPaths.Through; continue; }
                if (_nodes[slot].Kind == ActivationNodeKind.PulseCount)
                    AddPulseCountPath(slot, pending, seen, ref count);
                else paths |= PulseCountPaths.Bypass;
            }
        }
        return paths;
    }

    private static void AddPulseCountPath(int slot, Span<int> pending, Span<int> seen, ref int count)
    {
        if (seen[slot] != 0) return;
        seen[slot] = 1;
        pending[count++] = slot;
    }

    private int Slot(ActivationNodeId id)
    {
        for (var i = 0; i < _nodes.Length; i++) if (_nodes[i].Id == id) return i;
        return -1;
    }
    private int TimerSlot(ActivationNodeId id)
    {
        for (var i = 0; i < _timers.Length; i++) if (_timers[i].Node == id) return i;
        throw new ArgumentException("Undeclared timer node.");
    }
    private static int Compare(ActivationOccurrence a, ActivationOccurrence b)
    {
        var time = a.Time.CompareTo(b.Time);
        if (time != 0) return time;
        var emitter = a.Emitter.Value.CompareTo(b.Emitter.Value);
        if (emitter != 0) return emitter;
        var body = a.Cause.Body.Value.CompareTo(b.Cause.Body.Value);
        return body != 0 ? body : a.Cause.Collider.Value.CompareTo(b.Cause.Collider.Value);
    }
}

/// <summary>Catalogue boundary supplies declarations; no per-part controller callback.</summary>
