using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>A scene's interned target classes (ENGINE-CAPABILITY-INSTANCES D13): the distinct classes its parts' bodies declare, in
/// ordinal name order, so class i is bit i of a <see cref="TargetMask"/>. A selector naming a class no body declares contributes no
/// bit, so it admits nothing; there is no class ceiling.</summary>
public sealed class TargetClassTable
{
    private readonly ImmutableDictionary<string, int> _bits;

    public TargetClassTable(IEnumerable<TargetClassId> declared)
    {
        ArgumentNullException.ThrowIfNull(declared);
        Classes = [.. declared.Select(name => name.Value).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(name => new TargetClassId(name))];
        _bits = Classes.Select((name, bit) => (name.Value, bit)).ToImmutableDictionary(row => row.Value, row => row.bit, StringComparer.Ordinal);
    }

    public ImmutableArray<TargetClassId> Classes { get; }

    public int Count => Classes.Length;

    /// <summary>The mask of the named classes present in the scene: empty when none is.</summary>
    public TargetMask Mask(IReadOnlyList<TargetClassId>? classes)
    {
        if (classes is null || classes.Count == 0) return TargetMask.Empty;
        var words = new uint[TargetMask.WordCount(Count)];
        foreach (var name in classes)
            if (name.Value is not null && _bits.TryGetValue(name.Value, out var bit)) words[bit / 32] |= 1u << (bit % 32);
        return new(words);
    }
}
