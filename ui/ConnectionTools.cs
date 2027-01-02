using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>What a strand that the player has just laid leaves for the next one. Ropes laid without a break, each from the knot where the one
/// before it ends, are one step of Undo.</summary>
internal sealed class LaidStrand
{
    /// <summary>Where a rope ends; null until that is known, and for what is no rope.</summary>
    public ConnectionEnd? Knot { get; set; }
    /// <summary>The machine that Undo brings back, by its number; null until the strand is laid.</summary>
    public ConstructionRevision? Before { get; set; }
}

/// <summary>The strand in hand.</summary>
/// <param name="Start">The point where it begins.</param>
/// <param name="Legs">What is laid over guides already, in the order of laying. Only the page knows of these legs.</param>
/// <param name="After">The strand that the press before this one has laid; null when the player has done something else since.</param>
internal sealed record StrandHand(ConnectionEnd Start, ImmutableArray<ConnectionPair> Legs, LaidStrand? After)
{
    /// <summary>The point from which it goes to the pointer.</summary>
    public ConnectionEnd End => Legs.IsEmpty ? Start : Legs[^1].Other;
    /// <summary>The points that it lies over, from <see cref="Start"/> to <see cref="End"/>.</summary>
    public IEnumerable<ConnectionEnd> Points => Legs.Select(leg => leg.Other).Prepend(Start);
    /// <summary>The machine that Undo brings back when this rope goes on from the knot of the one before it.</summary>
    public ConstructionRevision? RowBegan => After is { Knot: { } knot } row && knot == Start ? row.Before : null;
}

/// <summary>Which tools for connections there are here, which one the player has taken, and the strand in hand.</summary>
internal sealed class ConnectionTools
{
    public ImmutableArray<WorkshopConnectionDomain> Shown { get; private set; } = [];
    public WorkshopConnectionDomain? Taken { get; private set; }
    public StrandHand? Hand { get; private set; }
    /// <summary>The point from which the strand in hand goes to the pointer.</summary>
    public ConnectionEnd? Held => Hand?.End;
    /// <summary>The part whose points show their names, because the player has to choose between them.</summary>
    public GpuBodyId? Named { get; private set; }
    /// <summary>Rises with everything the player does with a tool or the strand. While it stays the same he has begun nothing else.</summary>
    public int Changes { get; private set; }

    /// <summary>Another machine brings its own tools, and none is taken.</summary>
    public void Offer(ImmutableArray<WorkshopConnectionDomain> shown)
    {
        PutAway();
        Shown = shown;
    }

    public void Take(WorkshopConnectionDomain domain)
    {
        if (!Shown.Contains(domain)) throw new ArgumentOutOfRangeException(nameof(domain));
        LetGo();
        Taken = domain;
    }

    public void Hold(StrandHand hand)
    {
        if (Taken is null) throw new InvalidOperationException("A strand needs its tool.");
        (Hand, Named, Changes) = (hand, null, Changes + 1);
    }

    public void Name(GpuBodyId part) => (Named, Changes) = (part, Changes + 1);

    /// <summary>Empties the hand, without a word of what was in it. The tool stays.</summary>
    public void LetGo() => (Hand, Named, Changes) = (null, null, Changes + 1);

    public void PutAway()
    {
        LetGo();
        Taken = null;
    }
}
