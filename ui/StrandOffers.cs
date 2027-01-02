using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>What the strand in hand fits on one machine, with its legs laid there. The points are worked out a portion at a time, so that a
/// large machine does not hold up the page.</summary>
internal sealed class StrandOffers
{
    private readonly IEnumerator<ConnectionOffer> _waiting;
    private readonly Dictionary<ConnectionEnd, bool> _judged = [];
    private readonly WorkshopConstruction _bench;
    private readonly StrandHand _hand;

    public StrandOffers(ISupplyQueries supply, WorkshopConstruction bench, StrandHand hand)
    {
        (_bench, _hand, Legs) = (bench, hand, hand.Legs);
        var empty = ConnectionAdmission.Prepare(supply, bench);
        var laid = empty.Ask(Legs.AsSpan());
        Refusal = laid.Refusal;
        while (!laid.Fits)
        {
            Legs = Legs.RemoveAt(Legs.Length - 1);
            laid = empty.Ask(Legs.AsSpan());
        }
        Machine = laid.Connections.IsEmpty ? bench : bench with { Connections = new([.. bench.Connections, .. laid.Connections]) };
        Admission = laid.Connections.IsEmpty ? empty : ConnectionAdmission.Prepare(supply, Machine);
        _waiting = Admission.Offers(hand.End).GetEnumerator();
    }

    /// <summary>The legs of the hand, up to the first that does not fit this machine.</summary>
    public ImmutableArray<ConnectionPair> Legs { get; }
    /// <summary>Why not all legs of the hand fit; null when they do.</summary>
    public ConnectionRefusal? Refusal { get; }
    /// <summary>The machine with <see cref="Legs"/>, which the page alone knows.</summary>
    public WorkshopConstruction Machine { get; }
    public ConnectionAdmission Admission { get; }

    /// <summary>How many points have been judged.</summary>
    public int Count => _judged.Count;

    public bool IsFor(WorkshopConstruction bench, StrandHand hand) => ReferenceEquals(_hand, hand) &&
        ReferenceEquals(_bench.Instances, bench.Instances) && ReferenceEquals(_bench.Connections, bench.Connections);

    /// <summary>Whether the strand fits there; null while that is not known.</summary>
    public bool? Fits(ConnectionEnd end) => _judged.TryGetValue(end, out var fits) ? fits : null;

    /// <summary>Judges at least one point more, and goes on for about this long.</summary>
    public void Judge(TimeSpan most)
    {
        var began = Stopwatch.GetTimestamp();
        while (_waiting.MoveNext())
        {
            _judged[_waiting.Current.Other] = _waiting.Current.Answer.Fits;
            if (Stopwatch.GetElapsedTime(began) >= most) return;
        }
    }
}
