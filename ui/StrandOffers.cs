using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>Which points of one machine the strand in hand fits, worked out a portion at a time, so that a large machine does not hold up
/// the page.</summary>
internal sealed class StrandOffers(ISupplyQueries supply, WorkshopConstruction machine, ConnectionEnd held)
{
    private readonly IEnumerator<ConnectionOffer> _waiting = ConnectionAdmission.Prepare(supply, machine).Offers(held).GetEnumerator();
    private readonly Dictionary<ConnectionEnd, bool> _judged = [];

    /// <summary>How many points have been judged.</summary>
    public int Count => _judged.Count;

    public bool IsFor(WorkshopConstruction other, ConnectionEnd end) => held == end &&
        ReferenceEquals(machine.Instances, other.Instances) && ReferenceEquals(machine.Connections, other.Connections);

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
