using System;
using System.Runtime.CompilerServices;

namespace CuriousContraptions.Gpu;

/// <summary>Committed phase of one declared oscillator node: Stopped while unsupplied (no due tick), Running with a due tick.</summary>
public enum OscillatorPhase : uint { Stopped = 0, Running = 1 }

/// <summary>Committed discrete memory of one pulse-count or oscillator node (Story 9R.1 D3). It lives in the committed checkpoint:
/// the Core activation network reads the committed row and returns the candidate's, so a superseded candidate never
/// changes it, and admission (Reset) publishes it cleared. A pulse-count node keeps its count and the time of the last counted input
/// (its emission is its Latched activation); an oscillator keeps its pulse count, its phase and its next due tick; a contact-load level
/// keeps the due tick of its release hold (Story 9R.5).</summary>
public readonly record struct ActivationMemory(ActivationNodeId Node, ActivationNodeKind Kind, uint Count, ActivationTime Last,
    OscillatorPhase Phase, ulong DueTick, ActivationOccurrence Dispatched = default, PassageSequence PassageSequence = default)
{
    /// <summary>One canonical delivery counts even when another emitter has the same time; uint state saturates.</summary>


    public static ActivationMemory Clear(ActivationNodeDeclaration node) =>
        new(node.Id, node.Kind, 0, default, OscillatorPhase.Stopped, 0);

    public void Validate()
    {
        if (Node.Value == 0 || !ActivationNodeRoute.TryGet(Kind, out var route) || route.ValidateMemory is not { } validate || !ClosedSet.IsDefined(Phase))
            throw new ArgumentException("Invalid activation memory.");
        Last.Validate();
        validate(in this);
    }

    internal static void ValidatePassage(in ActivationMemory memory)
    {
        if (memory.Count != 0 || memory.Last != default || memory.Phase != OscillatorPhase.Stopped || memory.DueTick != 0)
            throw new ArgumentException("Passage memory holds only its latest dispatched occurrence.");
        if ((memory.Dispatched == default) != (memory.PassageSequence.Value == 0))
            throw new ArgumentException("Passage sequence and occurrence must be present together.");
        if (memory.Dispatched == default) return;
        memory.Dispatched.Validate();
        if (memory.Dispatched.Kind != ActivationOccurrenceKind.Passage || memory.Dispatched.Emitter != memory.Node)
            throw new ArgumentException("Foreign passage cursor.");
    }

    /// <summary>An integrity source keeps the number of pulses it has dispatched this Run and the latest of them.</summary>
    internal static void ValidateIntegrity(in ActivationMemory memory)
    {
        if (memory.PassageSequence.Value != 0 || memory.Last != default || memory.Phase != OscillatorPhase.Stopped || memory.DueTick != 0)
            throw new ArgumentException("Integrity memory holds only its pulse count and latest pulse.");
        if ((memory.Dispatched == default) != (memory.Count == 0))
            throw new ArgumentException("Integrity pulse count and latest pulse must be present together.");
        if (memory.Dispatched == default) return;
        memory.Dispatched.Validate();
        if (memory.Dispatched.Kind != ActivationOccurrenceKind.Integrity || memory.Dispatched.Emitter != memory.Node)
            throw new ArgumentException("Foreign integrity pulse.");
    }

    private static void RequireNoPassage(in ActivationMemory memory)
    {
        if (memory.Dispatched != default || memory.PassageSequence.Value != 0)
            throw new ArgumentException("Unexpected passage cursor.");
    }

    internal static void ValidateCount(in ActivationMemory memory)
    {
        RequireNoPassage(in memory);
        if (memory.Phase != OscillatorPhase.Stopped || memory.DueTick != 0)
            throw new ArgumentException("A pulse count's memory has no oscillator phase.");
    }

    internal static void ValidateLoad(in ActivationMemory memory)
    {
        RequireNoPassage(in memory);
        if (memory.Count != 0 || memory.Last != default || memory.Phase != OscillatorPhase.Stopped)
            throw new ArgumentException("A contact-load level's memory holds only its release tick.");
    }

    internal static void ValidateOscillator(in ActivationMemory memory)
    {
        RequireNoPassage(in memory);
        if (memory.Last != default || (memory.Phase == OscillatorPhase.Running) != (memory.DueTick != 0))
            throw new ArgumentException("An oscillator's memory is Running exactly while it has a due tick.");
    }
}

/// <summary>One copied population of committed pulse-count and oscillator memory rows, ordered by node id, sized exactly from the
/// compiled network.</summary>
public readonly struct PhysicsMemoryRead
{
    private readonly ActivationMemory[]? _values;
    public int Count => _values?.Length ?? 0;
    public PhysicsMemoryRead(ReadOnlySpan<ActivationMemory> values)
    {
        _values = values.ToArray();
        for (var i = 0; i < _values.Length; i++)
        {
            _values[i].Validate();
            if (i != 0 && _values[i - 1].Node.Value >= _values[i].Node.Value)
                throw new ArgumentException("Activation memory identities must be unique and ordered.");
        }
    }
    public ActivationMemory this[int index] => index >= 0 && index < Count ?
        _values![index] : throw new ArgumentOutOfRangeException(nameof(index));

    public bool HasSameBits(PhysicsMemoryRead other)
    {
        if (Count != other.Count) return false;
        for (var i = 0; i < Count; i++)
            if (this[i] != other[i] || !F32Bits.Equal(this[i].Last.Phase, other[i].Last.Phase)) return false;
        return true;
    }
}
