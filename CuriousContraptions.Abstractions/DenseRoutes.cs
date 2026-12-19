using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.CompilerServices;

namespace CuriousContraptions.Abstractions;

/// <summary>A closed enum's route table read on a per-tick path: one row per value, stored at the value's unsigned integer so a lookup
/// is an array index. The key enum's underlying type must be <see cref="byte"/>, <see cref="ushort"/> or <see cref="uint"/>; any other
/// is refused when the table is built. A value with no row (an undefined one, inside or beyond the stored range) finds none, and its
/// site answers with its own miss branch.</summary>
public sealed class DenseRoutes<TKey, TRow> where TKey : unmanaged, Enum where TRow : class
{
    private readonly TRow?[] _rows;

    public DenseRoutes(IReadOnlyDictionary<TKey, TRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Type.GetTypeCode(typeof(TKey)) is not (TypeCode.Byte or TypeCode.UInt16 or TypeCode.UInt32))
            throw new NotSupportedException(
                $"A dense route table needs an enum over byte, ushort or uint; {typeof(TKey).Name} is over {Type.GetTypeCode(typeof(TKey))}.");
        var length = rows.Count == 0 ? 0ul : rows.Keys.Max(Index) + 1ul;
        if (length > (ulong)Array.MaxLength)
            throw new ArgumentOutOfRangeException(nameof(rows), $"A {typeof(TKey).Name} route key is beyond the dense table range.");
        _rows = new TRow?[(int)length];
        foreach (var (key, row) in rows) _rows[Index(key)] = row;
    }

    public bool TryGet(TKey key, [MaybeNullWhen(false)] out TRow row)
    {
        var index = Index(key);
        row = index < (uint)_rows.Length ? _rows[index] : null;
        return row is not null;
    }

    /// <summary>The key's unsigned integer value; the constructor admits only the three unsigned widths read here.</summary>
    private static uint Index(TKey key) => Unsafe.SizeOf<TKey>() switch
    {
        1 => Unsafe.As<TKey, byte>(ref key),
        2 => Unsafe.As<TKey, ushort>(ref key),
        _ => Unsafe.As<TKey, uint>(ref key),
    };
}
