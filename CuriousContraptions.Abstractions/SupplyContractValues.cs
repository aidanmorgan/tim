using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Abstractions.Electrical;

/// <summary>A package-local supply capability, independent of owner identity and public port roles.</summary>
public readonly record struct LocalSupplyNodeId : IComparable<LocalSupplyNodeId>
{
    public string Value { get; }
    public LocalSupplyNodeId(string value) { ArgumentException.ThrowIfNullOrWhiteSpace(value); Value = value; }
    public int CompareTo(LocalSupplyNodeId other) => string.Compare(Value, other.Value, StringComparison.Ordinal);
    public static bool operator <(LocalSupplyNodeId left, LocalSupplyNodeId right) => left.CompareTo(right) < 0;
    public static bool operator <=(LocalSupplyNodeId left, LocalSupplyNodeId right) => left.CompareTo(right) <= 0;
    public static bool operator >(LocalSupplyNodeId left, LocalSupplyNodeId right) => left.CompareTo(right) > 0;
    public static bool operator >=(LocalSupplyNodeId left, LocalSupplyNodeId right) => left.CompareTo(right) >= 0;
}

public readonly record struct LocalContactWorkId
{
    public string Value { get; }
    public LocalContactWorkId(string value) { ArgumentException.ThrowIfNullOrWhiteSpace(value); Value = value; }
}

public enum SupplyTerminal : byte { Output, PowerIn, FirstIn, SecondIn }
public readonly record struct SupplyEndpoint(LocalSupplyNodeId Node, SupplyTerminal Terminal);
public readonly record struct SupplyConnection(SupplyEndpoint Source, SupplyEndpoint Target);
public readonly record struct SupplyPortBinding(PortId Port, SupplyEndpoint Endpoint);
public sealed record SupplyGraphDescriptor(IReadOnlyList<SupplyNodeDescriptor> Nodes,
    IReadOnlyList<SupplyConnection> Edges, IReadOnlyList<SupplyPortBinding> Ports);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "Capability")]
[JsonDerivedType(typeof(SupplySourceDescriptor), "Source")]
[JsonDerivedType(typeof(SupplyContactDescriptor), "Contact")]
[JsonDerivedType(typeof(SupplyLogicDescriptor), "Logic")]
[JsonDerivedType(typeof(SupplyConsumerDescriptor), "Consumer")]
public abstract record SupplyNodeDescriptor(LocalSupplyNodeId Id)
{
    // Only descriptors declared here supply a kind. A derived record created by a caller remains unsupported.
    private protected virtual CuriousContraptions.Gpu.SupplyNodeKind? DeclaredKind => null;

    public bool TryGetKind(out CuriousContraptions.Gpu.SupplyNodeKind kind)
    {
        var declared = DeclaredKind;
        kind = declared.GetValueOrDefault();
        return declared.HasValue;
    }
}
public sealed record SupplySourceDescriptor(LocalSupplyNodeId Id, SupplySourceStoreDescriptor Store) : SupplyNodeDescriptor(Id)
{
    private protected override CuriousContraptions.Gpu.SupplyNodeKind? DeclaredKind => CuriousContraptions.Gpu.SupplyNodeKind.Source;
}
public sealed record SupplyContactDescriptor(LocalSupplyNodeId Id, SupplyContactControl Control) : SupplyNodeDescriptor(Id)
{
    private protected override CuriousContraptions.Gpu.SupplyNodeKind? DeclaredKind => CuriousContraptions.Gpu.SupplyNodeKind.Contact;
}
public sealed record SupplyLogicDescriptor(LocalSupplyNodeId Id, LogicGateOperation Operation) : SupplyNodeDescriptor(Id)
{
    private protected override CuriousContraptions.Gpu.SupplyNodeKind? DeclaredKind => CuriousContraptions.Gpu.SupplyNodeKind.LogicGate;
}
public sealed record SupplyConsumerDescriptor(LocalSupplyNodeId Id, IReadOnlyList<SupplyTarget> Targets) : SupplyNodeDescriptor(Id)
{
    private protected override CuriousContraptions.Gpu.SupplyNodeKind? DeclaredKind => CuriousContraptions.Gpu.SupplyNodeKind.Consumer;
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "Target")]
[JsonDerivedType(typeof(SupplyEnergyStoreTarget), "EnergyStore")]
[JsonDerivedType(typeof(SupplyDriveTarget), "Drive")]
[JsonDerivedType(typeof(SupplyTransmissionTarget), "Transmission")]
[JsonDerivedType(typeof(SupplyContinuousWorkTarget), "ContinuousWork")]
public abstract record SupplyTarget;
public sealed record SupplyContinuousWorkTarget(CuriousContraptions.Gpu.LocalAirflowSourceId Source) : SupplyTarget;
public sealed record SupplyEnergyStoreTarget(CuriousContraptions.Gpu.LocalEnergyStoreId Store) : SupplyTarget;
public sealed record SupplyDriveTarget(CoordinateReference Coordinate) : SupplyTarget;
public sealed record SupplyTransmissionTarget(CuriousContraptions.Abstractions.Mechanical.LocalMechanicalTransmissionId Transmission) : SupplyTarget;

/// <summary>The reusable terminal contract; sockets expose endpoints without selecting a product recipe.</summary>
public static class SupplyTerminals
{
    public static bool Admits(SupplyNodeDescriptor node, SupplyTerminal terminal) =>
        node.TryGetKind(out var kind) && CuriousContraptions.Gpu.SupplyNodeRoutes.TryGet(kind, out var route) && route.Terminals.Contains(terminal);
    public static bool CanConnect(SupplyNodeDescriptor source, SupplyEndpoint output,
        SupplyNodeDescriptor target, SupplyEndpoint input) =>
        output.Terminal == SupplyTerminal.Output && source.TryGetKind(out var from) && target.TryGetKind(out var to) &&
        CuriousContraptions.Gpu.SupplyNodeRoutes.Connects(from, to, input.Terminal);
}

