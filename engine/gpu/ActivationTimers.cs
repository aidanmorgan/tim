using CuriousContraptions.Abstractions.Signal;
using System;

namespace CuriousContraptions.Gpu;

public static class ActivationTimerTransitions
{
    /// <summary>A duration in whole ticks, rounded up so a delay never ends early. Zero stays zero: the timer elapses at the next boundary.</summary>
    public static uint Duration(float seconds, SimulationCadence cadence)
    {
        if (!float.IsFinite(seconds) || seconds < 0f) throw new ArgumentException("Invalid timer duration.");
        var rate = cadence switch
        {
            SimulationCadence.Hz60 => 60f,
            SimulationCadence.Hz120 => 120f,
            SimulationCadence.Hz240 => 240f,
            _ => throw new ArgumentException("Unsupported timer cadence.")
        };
        return checked((uint)MathF.Ceiling(seconds * rate));
    }
    public static ActivationTimerState Trigger(this ActivationTimerState state, ActivationTimerDeclaration declaration, ActivationOccurrence occurrence, uint substeps)
    {
        state.Validate(); declaration.Validate(); occurrence.Validate();
        if (state.Node != declaration.Node) throw new ArgumentException("Timer declaration does not own this state.");
        if (state.Phase != ActivationTimerPhase.Ready) return state;
        if (!TryDeadline(occurrence.Time, declaration.DurationTicks, substeps, out var start, out var due))
            throw new OverflowException();
        return new(state.Node, ActivationTimerPhase.Counting, start, due, occurrence);
    }
    /// <summary>The tick a timer starts at, the first boundary at or after its input, and the tick it is due: its duration later, and
    /// always a boundary strictly after the input, so a zero delay started on a boundary waits for the next one.</summary>
    internal static bool TryDeadline(ActivationTime input, uint duration, uint substeps, out ulong start, out ulong due)
    {
        start = input.CeilingTick(substeps);
        due = start + (duration == 0 && start * substeps == input.Ordinal && input.Phase == 0f ? 1 : duration);
        return due <= uint.MaxValue / substeps;
    }

    public static ActivationTimerState Complete(this ActivationTimerState state, ActivationTimerDeclaration declaration, SimulationTick boundary, uint substeps, out ActivationOccurrence? occurrence)
    {
        state.Validate(); declaration.Validate();
        if (state.Node != declaration.Node) throw new ArgumentException("Timer declaration does not own this state.");
        _ = ActivationTime.Boundary(boundary, substeps); occurrence = null;
        if (state.Phase != ActivationTimerPhase.Counting) return state;
        var result = PhaseFromDeadline(declaration, state.DueTick, boundary);
        if (result == ActivationTimerPhase.Counting) return state;
        if (declaration.ElapsedSignal == TimerElapsedSignal.Activation)
        {
            occurrence = state.Elapsed(substeps);
            occurrence.Value.Validate();
        }
        return result == ActivationTimerPhase.Ready ? ActivationTimerState.Ready(state.Node) : state with { Phase = result };
    }

    internal static ActivationTimerPhase PhaseFromDeadline(ActivationTimerDeclaration declaration, ulong due, SimulationTick boundary)
    {
        if (boundary.Value < due) return ActivationTimerPhase.Counting;
        _ = TimerCompletionRoute.TryGet(declaration.Completion, declaration.ElapsedSignal, out var route); // The declaration admitted the tuple.
        return route.Result;
    }

    internal static ActivationOccurrence Elapsed(this ActivationTimerState state, uint substeps) =>
        new(ActivationOccurrenceKind.TimerElapsed, state.Node, ActivationTime.Boundary(new(state.DueTick), substeps), state.Input.Cause);
}
