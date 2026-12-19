using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.CompilerServices;

namespace CuriousContraptions.Abstractions;

/// <summary>A closed enum's route table read on a per-tick path: one row per value, stored by the value's integer so a lookup is an
/// array index. A value with no row (an undefined one) finds none, and its site answers with its own miss branch.</summary>
public sealed class DenseRoutes<TKey, TRow> where TKey : unmanaged, Enum where TRow : class
{
    private readonly TRow?[] _rows;

    public DenseRoutes(IReadOnlyDictionary<TKey, TRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Keys.Any(key => Index(key) < 0))
            throw new ArgumentOutOfRangeException(nameof(rows), "A route key must be a non-negative enum value.");
        _rows = new TRow?[rows.Count == 0 ? 0 : rows.Keys.Max(Index) + 1];
        foreach (var (key, row) in rows) _rows[Index(key)] = row;
    }

    public bool TryGet(TKey key, [MaybeNullWhen(false)] out TRow row)
    {
        var index = (uint)Index(key);
        row = index < (uint)_rows.Length ? _rows[index] : null;
        return row is not null;
    }

    /// <summary>The key's integer value; a value outside the int range reads as negative and finds no row.</summary>
    private static int Index(TKey key) => Unsafe.SizeOf<TKey>() switch
    {
        1 => Unsafe.As<TKey, byte>(ref key),
        2 => Unsafe.As<TKey, ushort>(ref key),
        4 => Unsafe.As<TKey, int>(ref key),
        _ => throw new NotSupportedException("Route keys are enums of at most 32 bits."),
    };
}
