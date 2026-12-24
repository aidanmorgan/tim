using CuriousContraptions.Abstractions;
using System;
using System.Collections.Generic;
using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Gpu;

public enum SimulationCadence : uint { Hz60 = 1, Hz120 = 2, Hz240 = 3 }

public enum ActivationOccurrenceKind : uint { Contact = 1, TimerElapsed = 2, Orientation = 3, Passage = 4, ThresholdReached = 5, OscillatorTick = 6, LevelCrossed = 7, Integrity = 8, SupplyEdge = 9, LevelCombined = 10 }
public enum ActivationOccurrenceTiming : byte { CanFollowCause, AtCause, AtBoundary }

[Flags]
public enum ActivationProvenance : byte { None = 0, Contact = 1, Orientation = 2, Passage = 4, Node = 16, Integrity = 32 }

/// <summary>What one occurrence kind is. <see cref="OriginatesCause"/>: its emitter is itself the cause it names (a clock, a threshold,
/// an edge or a boolean node), so its cause is a node cause. <see cref="PrecedesPhysics"/>: its cause committed in an earlier tick, so a
/// physical request it reaches acts in the tick that routes it.</summary>
public readonly record struct ActivationOccurrenceRoute(ActivationNodeKind Emitter, ActivationOccurrenceTiming Timing,
    ActivationProvenance Provenance, bool Repeats = false, bool RequiresReadBody = false, bool OriginatesCause = false,
    bool PrecedesPhysics = false)
{
    private const ActivationProvenance Routed = ActivationProvenance.Contact | ActivationProvenance.Orientation |
        ActivationProvenance.Passage | ActivationProvenance.Integrity | ActivationProvenance.Node;

    private static readonly (ActivationOccurrenceKind Kind, ActivationOccurrenceRoute Route)[] Routes =
    [
        default, // Zero has no occurrence.
        (ActivationOccurrenceKind.Contact, new(ActivationNodeKind.ContactSource, ActivationOccurrenceTiming.AtCause,
            ActivationProvenance.Contact, RequiresReadBody: true)),
        (ActivationOccurrenceKind.TimerElapsed, new(ActivationNodeKind.Timer, ActivationOccurrenceTiming.AtBoundary, Routed, Repeats: true)),
        (ActivationOccurrenceKind.Orientation, new(ActivationNodeKind.OrientationSource, ActivationOccurrenceTiming.AtCause,
            ActivationProvenance.Orientation, RequiresReadBody: true)),
        (ActivationOccurrenceKind.Passage, new(ActivationNodeKind.PassageSource, ActivationOccurrenceTiming.AtCause,
            ActivationProvenance.Passage, Repeats: true, RequiresReadBody: true)),
        (ActivationOccurrenceKind.ThresholdReached, new(ActivationNodeKind.PulseCount, ActivationOccurrenceTiming.CanFollowCause,
            Routed, Repeats: true)),
        (ActivationOccurrenceKind.OscillatorTick, new(ActivationNodeKind.Oscillator, ActivationOccurrenceTiming.AtCause,
            ActivationProvenance.Node, Repeats: true, OriginatesCause: true)),
        (ActivationOccurrenceKind.LevelCrossed, new(ActivationNodeKind.Threshold, ActivationOccurrenceTiming.AtCause,
            ActivationProvenance.Node, Repeats: true, OriginatesCause: true)),
        // An integrity pulse is the occurrence's committed state read in the next tick: it falls at that tick's boundary, after its
        // cause (the occurrence's own substep in the tick before).
        (ActivationOccurrenceKind.Integrity, new(ActivationNodeKind.IntegritySource, ActivationOccurrenceTiming.AtBoundary,
            ActivationProvenance.Integrity, Repeats: true, PrecedesPhysics: true)),
        (ActivationOccurrenceKind.SupplyEdge, new(ActivationNodeKind.Edge, ActivationOccurrenceTiming.AtCause,
            ActivationProvenance.Node, Repeats: true, OriginatesCause: true)),
        (ActivationOccurrenceKind.LevelCombined, new(ActivationNodeKind.Boolean, ActivationOccurrenceTiming.AtCause,
            ActivationProvenance.Node, Repeats: true, OriginatesCause: true)),
    ];

    /// <summary>Whether a node of <paramref name="kind"/> emits occurrences that name itself as their cause.</summary>
    public static bool Originates(ActivationNodeKind kind)
    {
        foreach (var (_, route) in Routes)
            if (route.OriginatesCause && route.Emitter == kind) return true;
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryGet(ActivationOccurrenceKind kind, out ActivationOccurrenceRoute route)
    {
        var slot = (uint)kind;
        if (slot < (uint)Routes.Length && kind != 0)
        {
            ref readonly var row = ref Routes[slot];
            route = row.Route;
            return row.Kind == kind;
        }
        route = default;
        return false;
    }
}

public enum ActivationCauseKind : uint { Unknown = 0, Physical = 1, Node = 2 }
public enum ActivationTimerPhase : uint { Ready, Counting, Finished }

/// <summary>Canonical physical boundary time, also used for integer-boundary controller outputs.</summary>
public readonly record struct ActivationTime(uint Ordinal, float Phase) : IComparable<ActivationTime>
{
    public void Validate()
    {
        if (!PhysicalPhase.IsAdmitted(Ordinal, Phase))
            throw new ArgumentException("Invalid activation occurrence time.");
    }
    public int CompareTo(ActivationTime other) =>
        Ordinal != other.Ordinal ? Ordinal.CompareTo(other.Ordinal) : Phase.CompareTo(other.Phase);
    public static bool operator <(ActivationTime left, ActivationTime right) => left.CompareTo(right) < 0;
    public static bool operator <=(ActivationTime left, ActivationTime right) => left.CompareTo(right) <= 0;
    public static bool operator >(ActivationTime left, ActivationTime right) => left.CompareTo(right) > 0;
    public static bool operator >=(ActivationTime left, ActivationTime right) => left.CompareTo(right) >= 0;
    public ulong CeilingTick(uint substeps)
    {
        Validate(); ValidateSubsteps(substeps);
        var tick = Ordinal / substeps;
        return checked((ulong)tick + (Ordinal % substeps != 0 || Phase > 0f ? 1UL : 0UL));
    }
    public static ActivationTime Boundary(SimulationTick tick, uint substeps)
    {
        ValidateSubsteps(substeps);
        return new(checked((uint)(tick.Value * substeps)), 0f);
    }
    private static void ValidateSubsteps(uint value)
    {
        if (value is not (2 or 4 or 8)) throw new ArgumentException("Unsupported activation clock.");
    }
}

/// <summary>Typed provenance survives routing and delay without impersonating the delayed occurrence.</summary>
public readonly record struct ActivationCause(GpuEventSourceId Source, GpuBodyId Body,
    GpuColliderId Collider, ActivationTime Time, ContactSpeed ApproachSpeed, ActivationCauseKind Kind)
{
    public void Validate()
    {
        Time.Validate();
        if (Source.Value == 0 || Body.Value == 0 || Kind is not (ActivationCauseKind.Physical or ActivationCauseKind.Node) ||
            (Kind == ActivationCauseKind.Physical ? Collider.Value == 0 : Collider.Value != 0 || ApproachSpeed.Value != 0f || Time.Phase != 0f) ||
            !float.IsFinite((float)ApproachSpeed.Value) || (float)ApproachSpeed.Value < 0f || (float)ApproachSpeed.Value > 4096f)
            throw new ArgumentException("Invalid activation provenance.");
    }
}

public readonly record struct ActivationOccurrence(ActivationOccurrenceKind Kind, ActivationNodeId Emitter,
    ActivationTime Time, ActivationCause Cause)
{
    public void Validate() => _ = ValidateRoute();

    private ActivationOccurrenceRoute ValidateRoute()
    {
        Time.Validate();
        return ValidateAfterTime();
    }

    internal ActivationOccurrenceRoute ValidateAfterTime()
    {
        Cause.Validate();
        if (!ActivationOccurrenceRoute.TryGet(Kind, out var route) || Emitter.Value == 0 || Time < Cause.Time ||
            (route.Timing == ActivationOccurrenceTiming.AtCause && Time != Cause.Time) ||
            (route.Timing == ActivationOccurrenceTiming.AtBoundary && Time.Phase != 0f))
            throw new ArgumentException("Invalid activation occurrence.");
        return route;
    }
}

/// <summary>The admitted timer completions, one row per policy and elapsed signal: when the timer elapses within a tick, and the phase it
/// takes then. A latching timer always signals; a rearming one may, and is ready again either way.</summary>
public readonly record struct TimerCompletionRoute(TimerBoundary Boundary, ActivationTimerPhase Result)
{
    private static readonly FrozenDictionary<(TimerCompletionPolicy, TimerElapsedSignal), TimerCompletionRoute> Routes =
        new Dictionary<(TimerCompletionPolicy, TimerElapsedSignal), TimerCompletionRoute>
        {
            [(TimerCompletionPolicy.Latch, TimerElapsedSignal.Activation)] = new(TimerBoundary.BeforePhysics, ActivationTimerPhase.Finished),
            [(TimerCompletionPolicy.Rearm, TimerElapsedSignal.None)] = new(TimerBoundary.BeforeNetworks, ActivationTimerPhase.Ready),
            [(TimerCompletionPolicy.Rearm, TimerElapsedSignal.Activation)] = new(TimerBoundary.BeforePhysics, ActivationTimerPhase.Ready),
        }.ToFrozenDictionary();

    public static bool TryGet(TimerCompletionPolicy policy, TimerElapsedSignal elapsed, out TimerCompletionRoute route) =>
        Routes.TryGetValue((policy, elapsed), out route);
    public static bool Admits(TimerCompletionPolicy policy, TimerBoundary boundary, TimerElapsedSignal elapsed) =>
        TryGet(policy, elapsed, out var route) && route.Boundary == boundary;
}

/// <summary>One compiled timer. A zero duration is a zero delay: the timer is due at the first boundary strictly after its start.</summary>
public readonly record struct ActivationTimerDeclaration(ActivationNodeId Node, uint DurationTicks,
    TimerCompletionPolicy Completion = TimerCompletionPolicy.Latch,
    TimerBoundary Boundary = TimerBoundary.BeforePhysics,
    TimerElapsedSignal ElapsedSignal = TimerElapsedSignal.Activation)
{
    public void Validate()
    {
        if (Node.Value == 0 || !TimerCompletionRoute.Admits(Completion, Boundary, ElapsedSignal)) throw new ArgumentException("Invalid timer declaration.");
    }
}

/// <summary>Immutable candidate state. No timer mutates or publishes itself.</summary>
public readonly record struct ActivationTimerState(ActivationNodeId Node, ActivationTimerPhase Phase,
    ulong StartedTick, ulong DueTick, ActivationOccurrence Input)
{
    public static ActivationTimerState Ready(ActivationNodeId node) => new(node, ActivationTimerPhase.Ready, 0, 0, default);
    public void Validate()
    {
        if (Node.Value == 0 || !ClosedSet.IsDefined(Phase)) throw new ArgumentException("Invalid timer state.");
        if (Phase == ActivationTimerPhase.Ready)
        {
            if (StartedTick != 0 || DueTick != 0 || Input != default)
                throw new ArgumentException("Ready timer retained a countdown.");
        }
        else
        {
            Input.Validate();
            if (DueTick < StartedTick) throw new ArgumentException("Timer deadline precedes its start.");
        }
    }

}

/// <summary>One copied timer observation population in the committed world read, sized exactly from the compiled network.</summary>
public readonly struct PhysicsTimerRead
{
    private readonly ActivationTimerState[]? _values;
    public int Count => _values?.Length ?? 0;
    public PhysicsTimerRead(ReadOnlySpan<ActivationTimerState> values)
    {
        _values = values.ToArray();
        for (var i = 0; i < _values.Length; i++)
        {
            _values[i].Validate();
            if (i != 0 && _values[i - 1].Node.Value >= _values[i].Node.Value)
                throw new ArgumentException("Timer identities must be unique and ordered.");
        }
    }
    public ActivationTimerState this[int index] => index >= 0 && index < Count ?
        _values![index] : throw new ArgumentOutOfRangeException(nameof(index));
}
