using CuriousContraptions.Abstractions;
using System;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Gpu;

/// <summary>Admits one committed discrete checkpoint against its network and tick. Every rule is local: a row against its node's
/// declaration, its own latch, its direct sources and the tick. How the state came about is the evaluation's business, not the read's.</summary>
internal sealed class ActivationReadValidation(ActivationGraph graph, ActivationOrigins origins)
{
    public void ValidateActivations(PhysicsActivationRead activations)
    {
        // The read values own validated copies; installation adds the population and identity checks.
        if (activations.Count != graph.Nodes.Length) throw new ArgumentException("Discrete checkpoint population changed.");
        for (var slot = 0; slot < graph.Nodes.Length; slot++)
            if (activations[slot].Node != graph.Nodes[slot].Id || activations[slot].Owner != graph.Nodes[slot].Owner)
                throw new ArgumentException("Activation checkpoint identity changed.");
    }

    public void ValidatePopulation(PhysicsActivationRead activations, PhysicsTimerRead timers)
    {
        ValidateActivations(activations);
        if (timers.Count != graph.Timers.Length) throw new ArgumentException("Discrete checkpoint population changed.");
        for (var i = 0; i < graph.Timers.Length; i++)
            if (timers[i].Node != graph.Timers[i].Node) throw new ArgumentException("Timer checkpoint identity changed.");
    }

    /// <summary>The memory rows belong to exactly this network's nodes that keep memory, in node order.</summary>
    public void ValidateMemory(PhysicsMemoryRead memory)
    {
        if (memory.Count != graph.MemoryNodes.Length) throw new ArgumentException("Activation memory population changed.");
        for (var i = 0; i < graph.MemoryNodes.Length; i++)
            if (memory[i].Node != graph.MemoryNodes[i].Id || memory[i].Kind != graph.MemoryNodes[i].Kind)
                throw new ArgumentException("Activation memory identity changed.");
    }

    public void Validate(ActivationCheckpoint checkpoint, SimulationTick tick, uint substeps, IPhysicsSceneDeclaration scene)
    {
        ValidatePopulation(checkpoint.Activations, checkpoint.Timers);
        ValidateMemory(checkpoint.Memory);
        if (substeps != graph.Substeps) throw new ArgumentException("Activation clock changed.");
        var end = ActivationTime.Boundary(tick, substeps);
        for (var slot = 0; slot < graph.Nodes.Length; slot++)
        {
            var latch = checkpoint.Activations[slot];
            if (latch.Phase == ActivationPhase.Latched) ValidateLatched(slot, latch.Occurrence, checkpoint, tick, end, scene);
            else if (HoldsPulse(graph.Routes[slot]) && Lost(slot, checkpoint)) throw new ArgumentException("Activation output was lost.");
            else if (graph.Routes[slot].ClearsEachTick && Requested(slot, checkpoint, end)) throw new ArgumentException("A physical request was lost.");
            if (graph.Routes[slot].TakesLevels) ValidateLevel(slot, latch, checkpoint);
            if (graph.TimerSlot(slot) is >= 0 and var timer)
                ValidateTimer(slot, graph.Timers[timer], checkpoint, latch, tick, end, scene);
            if (graph.MemorySlot(slot) is >= 0 and var row) ValidateRow(slot, checkpoint.Memory[row], latch, tick, end, scene);
            if (graph.Routes[slot].Input == ActivationInput.Count) ValidateCount(slot, checkpoint);
        }
    }

    /// <summary>Whether a node's latch is a pulse it was sent and holds past the tick.</summary>
    private static bool HoldsPulse(ActivationNodeRoute route) =>
        route.Input == ActivationInput.Memory || route.Input == ActivationInput.FirstOccurrence && !route.ClearsEachTick;

    private int ValidateOccurrence(in ActivationOccurrence occurrence, ActivationTime end, IPhysicsSceneDeclaration scene)
    {
        if (occurrence.Time > end) throw new ArgumentException("Future activation read.");
        var emitter = graph.Slot(occurrence.Emitter);
        if (emitter < 0 || !ActivationOccurrenceRoute.TryGet(occurrence.Kind, out var route) || graph.Nodes[emitter].Kind != route.Emitter)
            throw new ArgumentException("Foreign activation emitter.");
        origins.Validate(occurrence, emitter, scene);
        return emitter;
    }

    /// <summary>A node that emits holds its own pulse; a node that takes pulses holds one a declared edge delivers and its emitter
    /// shows.</summary>
    private void ValidateLatched(int slot, in ActivationOccurrence occurrence, ActivationCheckpoint checkpoint, SimulationTick tick,
        ActivationTime end, IPhysicsSceneDeclaration scene)
    {
        var emitter = ValidateOccurrence(occurrence, end, scene);
        var route = graph.Routes[slot];
        if (tick.Value == 0 && route.Signal.Output != PortSignalKind.Level && !route.TakesLevels || tick.Value == 0 && route.Input == ActivationInput.Memory)
            throw new ArgumentException("Admission retained an activation.");
        if (route.TakesLevels) return;
        var terminal = route.Input == ActivationInput.Memory ? SignalTerminal.Set : SignalTerminal.Input;
        if (route.Input is ActivationInput.FirstOccurrence or ActivationInput.Memory)
        {
            if (!Delivers(emitter, slot, terminal) || !Emitted(emitter, occurrence, graph.Keeps(slot), checkpoint) ||
                route.Input == ActivationInput.Memory && ResetSince(slot, occurrence.Time, checkpoint))
                throw new ArgumentException("Activation target differs from its routed source.");
        }
        else if (emitter != slot) throw new ArgumentException("Activation does not own its emission.");
        if (route.ClearsEachTick && occurrence.Time.Ordinal + graph.Substeps < end.Ordinal)
            throw new ArgumentException("A physical request outlived its tick.");
    }

    private bool Delivers(int source, int target, SignalTerminal terminal)
    {
        foreach (var input in graph.Inputs(target))
            if (input.Source == source && input.Terminal == terminal) return true;
        return false;
    }

    /// <summary>Whether a pulse a node holds agrees with its emitter's own latch. An emitter that keeps its latch shows its first pulse;
    /// any other shows its latest, or none once it has cleared. <paramref name="first"/> says that the holder keeps the first pulse it
    /// was sent, so that no pulse of the emitter came before it; any other holder may have taken a later one.</summary>
    private bool Emitted(int emitter, in ActivationOccurrence held, bool first, ActivationCheckpoint checkpoint)
    {
        var own = checkpoint.Activations[emitter];
        if (own.Phase == ActivationPhase.Clear) return !graph.Keeps(emitter);
        if (graph.Keeps(emitter)) return first ? held == own.Occurrence : held.Time >= own.Occurrence.Time;
        return !first || held.Time <= own.Occurrence.Time;
    }

    /// <summary>Whether no direct source of a node can have pulsed it.</summary>
    private bool Unfed(int slot, ActivationCheckpoint checkpoint)
    {
        foreach (var input in graph.Inputs(slot))
            if (input.Terminal != SignalTerminal.Reset &&
                (!graph.Keeps(input.Source) || checkpoint.Activations[input.Source].Phase == ActivationPhase.Latched)) return false;
        return true;
    }

    /// <summary>Whether a node that shows no pulse must have taken one: a direct source is latched, and it latches only by a pulse, while
    /// a level may have stood since admission; and no Reset wired to the node can have pulsed.</summary>
    private bool Lost(int slot, ActivationCheckpoint checkpoint)
    {
        var sent = false;
        foreach (var input in graph.Inputs(slot))
        {
            var latched = checkpoint.Activations[input.Source].Phase == ActivationPhase.Latched;
            if (input.Terminal != SignalTerminal.Reset) sent |= latched && graph.Routes[input.Source].Signal.Output != PortSignalKind.Level;
            else if (latched || !graph.Keeps(input.Source)) return false;
        }
        return sent;
    }

    /// <summary>The first pulse of a source that keeps its latch; none while it is clear or when a Reset may have cleared it.</summary>
    private ActivationOccurrence? FirstPulse(int source, ActivationCheckpoint checkpoint) =>
        graph.Keeps(source) && checkpoint.Activations[source] is { Phase: ActivationPhase.Latched } latch ? latch.Occurrence : null;

    /// <summary>Whether a Reset wired to a node pulsed after <paramref name="taken"/>, the date of the input the node still holds. A Reset
    /// wins its tick, so it would have cleared that input; an input that arrived in a later tick is dated no earlier than the
    /// Reset.</summary>
    private bool ResetSince(int slot, ActivationTime taken, ActivationCheckpoint checkpoint)
    {
        foreach (var input in graph.Inputs(slot))
            if (input.Terminal == SignalTerminal.Reset && FirstPulse(input.Source, checkpoint) is { } reset && reset.Time > taken) return true;
        return false;
    }

    /// <summary>Whether a source wired to a physical request first pulsed inside the tick that ends at <paramref name="end"/>, so that the
    /// request must still stand. A pulse that acts before the tick's physics is already spent.</summary>
    private bool Requested(int slot, ActivationCheckpoint checkpoint, ActivationTime end)
    {
        foreach (var input in graph.Inputs(slot))
            if (FirstPulse(input.Source, checkpoint) is { } pulse && pulse.Time.Ordinal + graph.Substeps > end.Ordinal &&
                ActivationOccurrenceRoute.TryGet(pulse.Kind, out var kind) && !kind.PrecedesPhysics) return true;
        return false;
    }

    private void ValidateLevel(int slot, ActivationLatch latch, ActivationCheckpoint checkpoint)
    {
        if (graph.Routes[slot].Input == ActivationInput.CombineLevels)
        {
            if (graph.Combine(slot, checkpoint.Activations.Values) != (latch.Phase == ActivationPhase.Latched) ||
                latch.Phase == ActivationPhase.Latched && latch.Occurrence.Emitter != graph.Nodes[slot].Id)
                throw new ArgumentException("A combined level differs from its inputs.");
            return;
        }
        var source = checkpoint.Activations[graph.Inputs(slot)[0].Source];
        if (latch.Phase != source.Phase || latch.Occurrence != source.Occurrence)
            throw new ArgumentException("Activation target differs from its routed source.");
    }

    private void ValidateTimer(int slot, ActivationTimerDeclaration timer, ActivationCheckpoint checkpoint, ActivationLatch latch,
        SimulationTick tick, ActivationTime end, IPhysicsSceneDeclaration scene)
    {
        const string differs = "Timer read differs from its declaration, input or deadline.";
        var state = checkpoint.Timers[graph.TimerSlot(slot)];
        var latched = latch.Phase == ActivationPhase.Latched;
        if (latched && timer.ElapsedSignal != TimerElapsedSignal.Activation) throw new ArgumentException("Silent timer retained an output.");
        if (latched && Unfed(slot, checkpoint)) throw new ArgumentException(differs);
        if (state.Phase == ActivationTimerPhase.Ready)
        {
            if (timer.Completion == TimerCompletionPolicy.Latch && (latched || Lost(slot, checkpoint))) throw new ArgumentException(differs);
            return;
        }
        var input = ValidateOccurrence(state.Input, end, scene);
        if (tick.Value == 0 || !Delivers(input, slot, SignalTerminal.Input) ||
            !Emitted(input, state.Input, timer.Completion == TimerCompletionPolicy.Latch, checkpoint) ||
            !ActivationTimerTransitions.TryDeadline(state.Input.Time, timer.DurationTicks, graph.Substeps, out var start, out var due) ||
            state.StartedTick != start || state.DueTick != due)
            throw new ArgumentException(differs);
        var finished = state.Phase == ActivationTimerPhase.Finished;
        // Due timers complete before a tick's pulses are routed, so only a pulse routed in this tick can still be counting at its due
        // boundary. Its date is this tick's or, when a timer made it, the boundary before.
        if (finished ? timer.Completion != TimerCompletionPolicy.Latch || due > tick.Value
            : due < tick.Value || due == tick.Value && state.Input.Time < ActivationTime.Boundary(new(tick.Value - 1), graph.Substeps))
            throw new ArgumentException(differs);
        if (timer.Completion == TimerCompletionPolicy.Latch && (latched != finished || latched && latch.Occurrence != state.Elapsed(graph.Substeps)))
            throw new ArgumentException("Timer completion output changed.");
    }

    private void ValidateRow(int slot, ActivationMemory row, ActivationLatch latch, SimulationTick tick, ActivationTime end, IPhysicsSceneDeclaration scene)
    {
        var node = graph.Nodes[slot];
        if (tick.Value == 0 && row != ActivationMemory.Clear(node)) throw new ArgumentException("Admission retained activation memory.");
        if (row.Last > end) throw new ArgumentException("Future counted input.");
        var latched = latch.Phase == ActivationPhase.Latched;
        if (row.Dispatched != default) ValidateDispatched(row, latch, end, scene);
        var fields = graph.Routes[slot].Memory;
        if (!fields.HasFlag(ActivationMemoryFields.LastInput) &&
            (fields.HasFlag(ActivationMemoryFields.Count) || fields.HasFlag(ActivationMemoryFields.Sequence)) &&
            latched != (row.Count != 0 || row.PassageSequence.Value != 0))
            throw new ArgumentException("A source's pulse and its number differ.");
        if (row.Phase == OscillatorPhase.Running && (row.DueTick <= tick.Value || row.DueTick > tick.Value + node.IntervalTicks))
            throw new ArgumentException("An oscillator's next pulse lies outside its interval.");
        if (node.Threshold is { } threshold) ValidateThreshold(threshold, row, latched, tick);
    }

    /// <summary>A source's latest pulse is no earlier than its first, and is its first while it has made only one.</summary>
    private void ValidateDispatched(ActivationMemory row, ActivationLatch latch, ActivationTime end, IPhysicsSceneDeclaration scene)
    {
        _ = ValidateOccurrence(row.Dispatched, end, scene);
        if (latch.Phase != ActivationPhase.Latched || row.Dispatched.Time < latch.Occurrence.Time ||
            (row.Count == 1 || row.PassageSequence.Value == 1) && row.Dispatched != latch.Occurrence)
            throw new ArgumentException("A source's latest pulse differs from its first.");
    }

    private void ValidateCount(int slot, ActivationCheckpoint checkpoint)
    {
        var target = graph.Nodes[slot].TargetCount;
        var row = checkpoint.Memory[graph.MemorySlot(slot)];
        var latch = checkpoint.Activations[slot];
        var latched = latch.Phase == ActivationPhase.Latched;
        if (row.Count > target || latched != (row.Count == target) || latched && latch.Occurrence.Time != row.Last ||
            row.Count == 0 && row.Last != default ||
            (row.Count == 0 ? Lost(slot, checkpoint) : Unfed(slot, checkpoint) || ResetSince(slot, row.Last, checkpoint)))
            throw new ArgumentException("Pulse-count activation differs from its count.");
    }

    private static void ValidateThreshold(ThresholdDeclaration threshold, ActivationMemory row, bool asserted, SimulationTick tick)
    {
        if (asserted && tick.Value == 0 && threshold.Observation.MeasuredByTick)
            throw new ArgumentException("Admission asserted a level that no tick has measured.");
        var hold = asserted ? threshold.ReleaseHoldTicks : threshold.AssertHoldTicks;
        if (row.DueTick != 0 && (row.DueTick <= tick.Value || row.DueTick > tick.Value - 1 + hold))
            throw new ArgumentException("A threshold's pending change lies outside its hold.");
        if (row.Previous && (asserted || threshold.Rearm is null || row.DueTick != 0))
            throw new ArgumentException("A threshold waits to re-arm without a release.");
    }
}
