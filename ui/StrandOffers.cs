using System;
using System.Collections.Generic;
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
        (_bench, _hand) = (bench, hand);
        var empty = ConnectionAdmission.Prepare(supply, bench);
        var laid = empty.Ask(hand.Legs.AsSpan());
        // Whatever changes the parts or the connections puts the strand in hand down first, and is not done if that is refused.
        if (laid.Refusal is { } refusal) throw new InvalidOperationException($"A leg of the strand in hand does not fit the machine any more: {refusal.Cause}.");
        Machine = laid.Connections.IsEmpty ? bench : bench with { Connections = new([.. bench.Connections, .. laid.Connections]) };
        Admission = laid.Connections.IsEmpty ? empty : ConnectionAdmission.Prepare(supply, Machine);
        _waiting = Admission.Offers(hand.End).GetEnumerator();
    }

    /// <summary>The machine with the legs of the hand, which the page alone knows.</summary>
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
