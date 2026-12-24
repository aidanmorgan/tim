using System.Collections.Generic;

namespace CuriousContraptions.Gpu;

/// <summary>The newest entries of a list that goes on for as long as the page is open. The store is fixed: when it is full, a new entry
/// takes the place of the oldest, so the page's memory does not grow with the time it is played.</summary>
public sealed class NewestRecords<T>
{
    /// <summary>Holds one whole recorded Run, whose poses and step times are at most 118 captures.</summary>
    private const int Limit = 128;
    private readonly (ulong Ordinal, T Entry)[] _kept = new (ulong, T)[Limit];
    private int _next, _count;

    /// <summary>Keeps the entry, which is newer than all others. True when <paramref name="oldest"/> had to go for it.</summary>
    public bool Add(ulong ordinal, T entry, out T oldest)
    {
        oldest = _kept[_next].Entry;
        _kept[_next] = (ordinal, entry);
        _next = (_next + 1) % Limit;
        if (_count == Limit) return true;
        _count++;
        return false;
    }

    /// <summary>The entries that are kept, after that ordinal, oldest first.</summary>
    public IEnumerable<(ulong Ordinal, T Entry)> After(ulong ordinal)
    {
        for (var index = 0; index < _count; index++)
        {
            var kept = _kept[(_next - _count + index + Limit) % Limit];
            if (kept.Ordinal > ordinal) yield return kept;
        }
    }
}
