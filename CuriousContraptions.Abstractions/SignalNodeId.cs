using System;
using System.Diagnostics.CodeAnalysis;

namespace CuriousContraptions.Abstractions;

/// <summary>A package-local signal capability identity, independent of its public sockets.</summary>
public readonly record struct SignalNodeId : IComparable<SignalNodeId>
{
    public string Value { get; }
    public SignalNodeId(string value)
    {
        if (!Admits(value)) throw new ArgumentException("A signal node identity must name a node.", nameof(value));
        Value = value;
    }
    /// <summary>Whether text names a node. The constructor refuses exactly the text this rejects, so a boundary can refuse it
    /// with its own typed reason before constructing.</summary>
    public static bool Admits([NotNullWhen(true)] string? value) => !string.IsNullOrWhiteSpace(value);
    public bool IsSpecified() => Value is not null;
    public int CompareTo(SignalNodeId other) => string.Compare(Value, other.Value, StringComparison.Ordinal);
    public static bool operator <(SignalNodeId left, SignalNodeId right) => left.CompareTo(right) < 0;
    public static bool operator <=(SignalNodeId left, SignalNodeId right) => left.CompareTo(right) <= 0;
    public static bool operator >(SignalNodeId left, SignalNodeId right) => left.CompareTo(right) > 0;
    public static bool operator >=(SignalNodeId left, SignalNodeId right) => left.CompareTo(right) >= 0;
}
