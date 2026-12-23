using System;
using System.Collections.Generic;

namespace CuriousContraptions.Abstractions;

public enum TargetSelectorKind : byte
{
    AllDynamic = 0,
    Classes = 1,
    Named = 2
}

/// <summary>Which dynamic bodies a capability acts on: all of them, the bodies of any of the declared <see cref="Classes"/> (D13), or
/// one named body.</summary>
public readonly record struct TargetSelector(TargetSelectorKind Kind = TargetSelectorKind.AllDynamic, string? NamedTarget = null,
    IReadOnlyList<TargetClassId>? Classes = null)
{
    public static TargetSelector AllDynamic => new(TargetSelectorKind.AllDynamic);
    public static TargetSelector OfClasses(params TargetClassId[] classes)
    {
        ArgumentNullException.ThrowIfNull(classes);
        return new(TargetSelectorKind.Classes, Classes: classes);
    }
    public static TargetSelector Named(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new(TargetSelectorKind.Named, name);
    }
}
