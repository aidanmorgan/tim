using System;
using System.Runtime.CompilerServices;

namespace CuriousContraptions.Gpu;

/// <summary>Committed phase of one declared oscillator node: Stopped while unsupplied (no due tick), Running with a due tick.</summary>
public enum OscillatorPhase : uint { Stopped = 0, Running = 1 }

/// <summary>The memory fields a node kind keeps; every other field of its row is unset.</summary>
[Flags]
public enum ActivationMemoryFields : byte
{
    None = 0, Count = 1, LastInput = 2, Oscillator = 4, Hold = 8, Dispatched = 16, Sequence = 32, Previous = 64
}

/// <summary>Committed discrete memory of one activation node (Story 9R.1 D3). It lives in the committed checkpoint: the Core activation
/// network reads the committed row and returns the candidate's, so a superseded candidate never changes it, and admission (Reset)
/// publishes it cleared. A pulse count keeps its count and the time of the last counted input; an oscillator its pulse count, its phase
/// and its next due tick; a threshold the due tick of a pending change and whether it still waits to re-arm; an edge node whether its
/// supply node was powered (both in <see cref="Previous"/>); a passage or integrity source its latest dispatched pulse and number.</summary>
public readonly record struct ActivationMemory(ActivationNodeId Node, ActivationNodeKind Kind, uint Count, ActivationTime Last,
    OscillatorPhase Phase, ulong DueTick, ActivationOccurrence Dispatched = default, PassageSequence PassageSequence = default,
    bool Previous = false)
{
    public static ActivationMemory Clear(ActivationNodeDeclaration node) =>
        new(node.Id, node.Kind, 0, default, OscillatorPhase.Stopped, 0);

    public void Validate()
    {
        if (Node.Value == 0 || !ActivationNodeRoute.TryGet(Kind, out var route) || !route.HasMemory || !ClosedSet.IsDefined(Phase))
            throw new ArgumentException("Invalid activation memory.");
        Last.Validate();
        if ((Kept() & ~route.Memory) != 0) throw new ArgumentException("Activation memory holds a field its node does not keep.");
        if ((Phase == OscillatorPhase.Running) != (DueTick != 0) && route.Memory.HasFlag(ActivationMemoryFields.Oscillator))
            throw new ArgumentException("An oscillator's memory is Running exactly while it has a due tick.");
        ValidateDispatched(route.Memory);
    }

    /// <summary>The fields this row sets. A due tick is an oscillator's next pulse or a threshold's pending change.</summary>
    private ActivationMemoryFields Kept() =>
        (Count != 0 ? ActivationMemoryFields.Count : 0) |
        (Last != default ? ActivationMemoryFields.LastInput : 0) |
        (Phase != OscillatorPhase.Stopped ? ActivationMemoryFields.Oscillator : 0) |
        (DueTick != 0 && Phase == OscillatorPhase.Stopped ? ActivationMemoryFields.Hold : 0) |
        (Dispatched != default ? ActivationMemoryFields.Dispatched : 0) |
        (PassageSequence.Value != 0 ? ActivationMemoryFields.Sequence : 0) |
        (Previous ? ActivationMemoryFields.Previous : 0);

    /// <summary>A source's latest pulse is its own, and it is present exactly when its number (a passage sequence, or an integrity
    /// source's count) is.</summary>
    private void ValidateDispatched(ActivationMemoryFields fields)
    {
        if (!fields.HasFlag(ActivationMemoryFields.Dispatched)) return;
        var numbered = fields.HasFlag(ActivationMemoryFields.Sequence) ? PassageSequence.Value != 0 : Count != 0;
        if (numbered != (Dispatched != default))
            throw new ArgumentException("A source's latest pulse and its number must be present together.");
        if (Dispatched == default) return;
        Dispatched.Validate();
        if (Dispatched.Emitter != Node || !ActivationOccurrenceRoute.TryGet(Dispatched.Kind, out var route) || route.Emitter != Kind)
            throw new ArgumentException("Foreign dispatched pulse.");
    }
}

/// <summary>One copied population of committed activation memory rows, ordered by node id, sized exactly from the compiled
/// network.</summary>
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
