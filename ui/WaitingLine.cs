using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace CuriousContraptions;

/// <summary>What waits for the one machine: first in, first out. One is under way and the others wait until it is wholly over.</summary>
internal sealed class WaitingLine<T> where T : class
{
    private readonly List<T> _waiting = new(4);

    public T? UnderWay { get; private set; }
    public T? Next => _waiting.Count == 0 ? null : _waiting[0];
    public T? Last => _waiting.Count == 0 ? null : _waiting[^1];
    public bool IsEmpty => UnderWay is null && _waiting.Count == 0;
    /// <summary>All that has no answer yet, the one under way first.</summary>
    public IReadOnlyList<T> Unanswered => UnderWay is { } first ? [first, .. _waiting] : _waiting;
    public bool Waits(Predicate<T> which) => _waiting.Exists(which);

    public void Add(T next) => _waiting.Add(next);

    /// <summary>Takes the first one, unless another is still under way.</summary>
    public bool TryTakeNext([NotNullWhen(true)] out T? next)
    {
        next = null;
        if (UnderWay is not null || _waiting.Count == 0) return false;
        next = UnderWay = _waiting[0];
        _waiting.RemoveAt(0);
        return true;
    }

    public void Over() => UnderWay = null;

    /// <summary>Takes these out of the line. The one under way goes on.</summary>
    public T[] Drop(Predicate<T> which)
    {
        var dropped = _waiting.Where(waiting => which(waiting)).ToArray();
        _waiting.RemoveAll(which);
        return dropped;
    }
}
