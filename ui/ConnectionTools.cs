using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>Where the rope ends that the click before this one has finished. Ropes laid without a break, each from the knot where the one before it
/// ends, are one step of Undo.</summary>
/// <param name="Before">The machine that Undo brings back, by its number.</param>
internal readonly record struct RopeKnot(ConnectionEnd At, ConstructionRevision Before);

/// <summary>The strand in hand.</summary>
/// <param name="Start">The point where it begins.</param>
/// <param name="Legs">What is laid over guides already, in the order of laying. Only the page knows of these legs.</param>
/// <param name="RowBegan">The machine that Undo brings back when this rope goes on from the knot of the one before it.</param>
internal sealed record StrandHand(ConnectionEnd Start, ImmutableArray<ConnectionPair> Legs, ConstructionRevision? RowBegan)
{
    /// <summary>The point from which it goes to the pointer.</summary>
    public ConnectionEnd End => Legs.IsEmpty ? Start : Legs[^1].Other;
    /// <summary>The points that it lies over, from <see cref="Start"/> to <see cref="End"/>.</summary>
    public IEnumerable<ConnectionEnd> Points => Legs.Select(leg => leg.Other).Prepend(Start);
}

/// <summary>Which tools for connections there are here, which one the player has taken, and the strand in hand.</summary>
internal sealed class ConnectionTools
{
    private RopeKnot? _knot;

    public ImmutableArray<WorkshopConnectionDomain> Shown { get; private set; } = [];
    public WorkshopConnectionDomain? Taken { get; private set; }
    public StrandHand? Hand { get; private set; }
    /// <summary>The point from which the strand in hand goes to the pointer.</summary>
    public ConnectionEnd? Held => Hand?.End;
    /// <summary>The part whose points show their names, because the player has to choose between them.</summary>
    public GpuBodyId? Named { get; private set; }
    /// <summary>The strand as the machine checks it. The hand keeps what it had until the machine has answered.</summary>
    public StrandHand? Sent { get; private set; }
    /// <summary>Whether the last thing done with this strand was a laying that the machine has refused.</summary>
    public bool Refused { get; private set; }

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
        (Hand, Named, Refused, _knot) = (hand, null, false, null);
    }

    public void Name(GpuBodyId part) => Named = part;

    /// <summary>Begins a click on a point or a part, and returns the knot of the rope that the click before it has finished.</summary>
    public RopeKnot? NextClick()
    {
        var knot = _knot;
        (Refused, _knot) = (false, null);
        return knot;
    }

    public void Send(StrandHand laid) => Sent = laid;

    /// <summary>The machine has answered. Only an accepted strand leaves the hand.</summary>
    /// <param name="knot">Where an accepted rope ends, for the next click.</param>
    public void Answered(bool accepted, RopeKnot? knot)
    {
        Sent = null;
        if (accepted) LetGo();
        (Refused, _knot) = (!accepted, knot);
    }

    /// <summary>Empties the hand, without a word of what was in it. The tool stays.</summary>
    public void LetGo() => (Hand, Named, Refused, _knot) = (null, null, false, null);

    public void PutAway()
    {
        LetGo();
        Taken = null;
    }
}
