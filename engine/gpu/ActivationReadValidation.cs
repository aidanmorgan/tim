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
            if (latch.Phase == ActivationPhase.Latched) ValidateLatched(slot, latch.Occurrence, tick, end, scene);
            if (graph.Routes[slot].TakesLevels) ValidateLevel(slot, latch, checkpoint);
            if (graph.TimerSlot(slot) is >= 0 and var timer)
                ValidateTimer(slot, graph.Timers[timer], checkpoint.Timers[timer], latch, tick, end, scene);
            if (graph.MemorySlot(slot) is >= 0 and var row) ValidateRow(slot, checkpoint.Memory[row], latch, tick, end, scene);
        }
    }

    private int ValidateOccurrence(in ActivationOccurrence occurrence, ActivationTime end, IPhysicsSceneDeclaration scene)
    {
        if (occurrence.Time > end) throw new ArgumentException("Future activation read.");
        var emitter = graph.Slot(occurrence.Emitter);
        if (emitter < 0 || !ActivationOccurrenceRoute.TryGet(occurrence.Kind, out var route) || graph.Nodes[emitter].Kind != route.Emitter)
            throw new ArgumentException("Foreign activation emitter.");
        origins.Validate(occurrence, emitter, scene);
        return emitter;
    }

    /// <summary>A node that emits holds its own pulse; a node that takes pulses holds one a declared edge delivers.</summary>
    private void ValidateLatched(int slot, in ActivationOccurrence occurrence, SimulationTick tick, ActivationTime end,
        IPhysicsSceneDeclaration scene)
    {
        var emitter = ValidateOccurrence(occurrence, end, scene);
        var route = graph.Routes[slot];
        if (tick.Value == 0 && route.Signal.Output != PortSignalKind.Level && !route.TakesLevels || tick.Value == 0 && route.Input == ActivationInput.Memory)
            throw new ArgumentException("Admission retained an activation.");
        if (route.TakesLevels) return;
        var terminal = route.Input == ActivationInput.Memory ? SignalTerminal.Set : SignalTerminal.Input;
        if (route.Input is ActivationInput.FirstOccurrence or ActivationInput.Memory)
        {
            if (!Delivers(emitter, slot, terminal)) throw new ArgumentException("Activation target differs from its routed source.");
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

    private void ValidateTimer(int slot, ActivationTimerDeclaration timer, ActivationTimerState state, ActivationLatch latch,
        SimulationTick tick, ActivationTime end, IPhysicsSceneDeclaration scene)
    {
        const string differs = "Timer read differs from its declaration, input or deadline.";
        var latched = latch.Phase == ActivationPhase.Latched;
        if (latched && timer.ElapsedSignal != TimerElapsedSignal.Activation) throw new ArgumentException("Silent timer retained an output.");
        if (state.Phase == ActivationTimerPhase.Ready)
        {
            if (latched && timer.Completion == TimerCompletionPolicy.Latch) throw new ArgumentException(differs);
            return;
        }
        var input = ValidateOccurrence(state.Input, end, scene);
        if (tick.Value == 0 || !Delivers(input, slot, SignalTerminal.Input) ||
            !ActivationTimerTransitions.TryDeadline(state.Input.Time, timer.DurationTicks, graph.Substeps, out var start, out var due) ||
            state.StartedTick != start || state.DueTick != due)
            throw new ArgumentException(differs);
        var finished = state.Phase == ActivationTimerPhase.Finished;
        // A counting timer is still ahead of its due tick, or at it when its input fell inside this tick.
        if (finished ? timer.Completion != TimerCompletionPolicy.Latch || due > tick.Value : due < tick.Value)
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
        if (fields.HasFlag(ActivationMemoryFields.LastInput)) ValidateCount(node, row, latch);
        else if (fields.HasFlag(ActivationMemoryFields.Count) || fields.HasFlag(ActivationMemoryFields.Sequence))
        {
            if (latched != (row.Count != 0 || row.PassageSequence.Value != 0)) throw new ArgumentException("A source's pulse and its number differ.");
        }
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

    private static void ValidateCount(in ActivationNodeDeclaration node, ActivationMemory row, ActivationLatch latch)
    {
        var latched = latch.Phase == ActivationPhase.Latched;
        if (row.Count > node.TargetCount || latched != (row.Count == node.TargetCount) || latched && latch.Occurrence.Time != row.Last ||
            row.Count == 0 && row.Last != default)
            throw new ArgumentException("Pulse-count activation differs from its count.");
    }

    private static void ValidateThreshold(ThresholdDeclaration threshold, ActivationMemory row, bool asserted, SimulationTick tick)
    {
        var hold = asserted ? threshold.ReleaseHoldTicks : threshold.AssertHoldTicks;
        if (row.DueTick != 0 && (row.DueTick <= tick.Value || row.DueTick > tick.Value - 1 + hold))
            throw new ArgumentException("A threshold's pending change lies outside its hold.");
        if (row.Previous && (asserted || threshold.Rearm is null || row.DueTick != 0))
            throw new ArgumentException("A threshold waits to re-arm without a release.");
    }
}
