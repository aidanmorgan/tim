using System;

namespace CuriousContraptions.Abstractions;

/// <summary>A package-defined port identity, converted only at declaration and wire boundaries.</summary>
public readonly record struct PortId : IComparable<PortId>
{
    public string Value { get; }
    public PortId(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value;
    }
    public int CompareTo(PortId other) => string.Compare(Value, other.Value, StringComparison.Ordinal);
    public static bool operator <(PortId left, PortId right) => left.CompareTo(right) < 0;
    public static bool operator <=(PortId left, PortId right) => left.CompareTo(right) <= 0;
    public static bool operator >(PortId left, PortId right) => left.CompareTo(right) > 0;
    public static bool operator >=(PortId left, PortId right) => left.CompareTo(right) >= 0;
    public override string ToString() => Value ?? string.Empty;
}
