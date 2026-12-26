using System.Collections.Generic;

namespace CuriousContraptions.Gpu;

/// <summary>The first and the newest entries of a list that goes on for as long as the page is open. The store is fixed: when it is full,
/// a new entry takes the place of the oldest but the first, so the page's memory does not grow with the time it is played. The first is
/// kept because the first fault of a burst is the one that tells the cause.</summary>
public sealed class NewestRecords<T>
{
    private const int Limit = 128;
    private readonly (ulong Ordinal, T Entry)[] _kept = new (ulong, T)[Limit];
    private (ulong Ordinal, T Entry) _first;
    private int _next, _count;

    /// <summary>Keeps the entry, which is newer than all others.</summary>
    public void Add(ulong ordinal, T entry)
    {
        if (_count == 0) _first = (ordinal, entry);
        _kept[_next] = (ordinal, entry);
        _next = (_next + 1) % Limit;
        if (_count < Limit) _count++;
    }

    /// <summary>The entries that are kept, after that ordinal, oldest first.</summary>
    public IEnumerable<(ulong Ordinal, T Entry)> After(ulong ordinal)
    {
        var oldest = (_next - _count + Limit) % Limit;
        if (_count == Limit && _kept[oldest].Ordinal != _first.Ordinal && _first.Ordinal > ordinal) yield return _first;
        for (var index = 0; index < _count; index++)
        {
            var kept = _kept[(oldest + index) % Limit];
            if (kept.Ordinal > ordinal) yield return kept;
        }
    }
}
