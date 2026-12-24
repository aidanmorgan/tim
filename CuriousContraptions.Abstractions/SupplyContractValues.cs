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

/// <summary>One declared input of a logic node, local to its package; a node's inputs are told apart by these ids, never by role.</summary>
public readonly record struct LocalSupplyInputId
{
    public string Value { get; }
    public LocalSupplyInputId(string value) { ArgumentException.ThrowIfNullOrWhiteSpace(value); Value = value; }
}

/// <summary>A supply node's terminals: its <see cref="Output"/>, its energy <see cref="PowerIn"/>, and the declared condition inputs of a
/// logic node, each one <see cref="Input"/> named by its <see cref="LocalSupplyInputId"/>.</summary>
public enum SupplyTerminal : byte { Output = 0, PowerIn = 1, Input = 2 }

/// <summary>One terminal of one node. <see cref="Input"/> names the logic node's declared input when <see cref="Terminal"/> is
/// <see cref="SupplyTerminal.Input"/>, and is null on every other terminal.</summary>
public readonly record struct SupplyEndpoint(LocalSupplyNodeId Node, SupplyTerminal Terminal, LocalSupplyInputId? Input = null);
public readonly record struct SupplyConnection(SupplyEndpoint Source, SupplyEndpoint Target);
public readonly record struct SupplyPortBinding(PortId Port, SupplyEndpoint Endpoint);
public sealed record SupplyGraphDescriptor(IReadOnlyList<SupplyNodeDescriptor> Nodes,
    IReadOnlyList<SupplyConnection> Edges, IReadOnlyList<SupplyPortBinding> Ports);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "Capability")]
[JsonDerivedType(typeof(SupplySourceDescriptor), "Source")]
[JsonDerivedType(typeof(SupplyContactDescriptor), "Contact")]
[JsonDerivedType(typeof(SupplyLogicDescriptor), "Logic")]
[JsonDerivedType(typeof(SupplyConsumerDescriptor), "Consumer")]
[JsonDerivedType(typeof(SupplyStoreDescriptor), "Store")]
[JsonDerivedType(typeof(SupplyJunctionDescriptor), "Junction")]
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
public sealed record SupplySourceDescriptor(LocalSupplyNodeId Id, SupplySourcePayment Payment) : SupplyNodeDescriptor(Id)
{
    private protected override CuriousContraptions.Gpu.SupplyNodeKind? DeclaredKind => CuriousContraptions.Gpu.SupplyNodeKind.Source;
}
/// <summary>An energy store on a supply route (D1): one of the element's own energy stores, powered while that store passes the payable
/// test at tick start. A drive whose closed route reaches it is paid from the store's balance.</summary>
public sealed record SupplyStoreDescriptor(LocalSupplyNodeId Id, CuriousContraptions.Gpu.LocalEnergyStoreId Store) : SupplyNodeDescriptor(Id)
{
    private protected override CuriousContraptions.Gpu.SupplyNodeKind? DeclaredKind => CuriousContraptions.Gpu.SupplyNodeKind.Store;
}

/// <summary>How a Source pays its grants (D4), by the keys of the element's own parameters: every kind has a power limit
/// (<see cref="PowerLimit"/>, Real, Watt) and an enable state (<see cref="Enable"/>, a Choice of exactly <c>Disabled</c>,
/// <c>Enabled</c>). Only the kinds declared here name a payment kind; a derived record created by a caller remains unsupported.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "Payment")]
[JsonDerivedType(typeof(SupplySourceStoreDescriptor), "Store")]
[JsonDerivedType(typeof(SupplySourceUnlimitedDescriptor), "Unlimited")]
[JsonDerivedType(typeof(SupplySourceShaftDescriptor), "Shaft")]
public abstract record SupplySourcePayment(ParameterId PowerLimit, ParameterId Enable)
{
    private protected virtual CuriousContraptions.Gpu.ElectricalSourcePayment? DeclaredKind => null;

    public bool TryGetKind(out CuriousContraptions.Gpu.ElectricalSourcePayment kind)
    {
        var declared = DeclaredKind;
        kind = declared.GetValueOrDefault();
        return declared.HasValue;
    }
}

/// <summary>A Source paid from its own finite store: <see cref="Capacity"/> (Real, Joule) and <see cref="InitialCharge"/> (Real, the
/// fraction of capacity held at Run), besides the power limit and enable every source has. Each range lies inside the finite positive
/// f32 domain.</summary>
public sealed record SupplySourceStoreDescriptor(ParameterId Capacity, ParameterId PowerLimit, ParameterId InitialCharge, ParameterId Enable)
    : SupplySourcePayment(PowerLimit, Enable)
{
    private protected override CuriousContraptions.Gpu.ElectricalSourcePayment? DeclaredKind => CuriousContraptions.Gpu.ElectricalSourcePayment.Store;
}

/// <summary>A Source with no store: it offers its power limit × the tick every tick and is always charged; it has no balance to spend.</summary>
public sealed record SupplySourceUnlimitedDescriptor(ParameterId PowerLimit, ParameterId Enable) : SupplySourcePayment(PowerLimit, Enable)
{
    private protected override CuriousContraptions.Gpu.ElectricalSourcePayment? DeclaredKind => CuriousContraptions.Gpu.ElectricalSourcePayment.Unlimited;
}

/// <summary>A Source its shaft pays (ENGINE-SUPPLY-SHAFT-SOURCE S1): one of the element's revolute coordinates
/// (<see cref="Coordinate"/>) and, besides the power limit and enable every source has, its maximum braking torque
/// (<see cref="MaxTorque"/>, Real, NewtonMetre), its cut-in speed (<see cref="CutInSpeed"/>, Real, RadianPerSecond) and its efficiency
/// (<see cref="Efficiency"/>, Real, the fraction of absorbed shaft work it delivers, in (0, 1]). It holds no energy of its own.</summary>
public sealed record SupplySourceShaftDescriptor(CoordinateReference Coordinate, ParameterId PowerLimit, ParameterId MaxTorque,
    ParameterId CutInSpeed, ParameterId Efficiency, ParameterId Enable) : SupplySourcePayment(PowerLimit, Enable)
{
    private protected override CuriousContraptions.Gpu.ElectricalSourcePayment? DeclaredKind => CuriousContraptions.Gpu.ElectricalSourcePayment.Shaft;
}
public sealed record SupplyContactDescriptor(LocalSupplyNodeId Id, SupplyContactControl Control) : SupplyNodeDescriptor(Id)
{
    private protected override CuriousContraptions.Gpu.SupplyNodeKind? DeclaredKind => CuriousContraptions.Gpu.SupplyNodeKind.Contact;
}
/// <summary>An unconditional junction: powered exactly while its PowerIn is, so one supplied input can feed several internal nodes.</summary>
public sealed record SupplyJunctionDescriptor(LocalSupplyNodeId Id) : SupplyNodeDescriptor(Id)
{
    private protected override CuriousContraptions.Gpu.SupplyNodeKind? DeclaredKind => CuriousContraptions.Gpu.SupplyNodeKind.Junction;
}
/// <summary>A boolean node over two or more declared condition inputs (D6), in declaration order; input i is reported at bit i of its
/// committed read. The operation is symmetric, so the order changes no output.</summary>
public sealed record SupplyLogicDescriptor(LocalSupplyNodeId Id, LogicGateOperation Operation, IReadOnlyList<LocalSupplyInputId> Inputs)
    : SupplyNodeDescriptor(Id)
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
[JsonDerivedType(typeof(SupplyStandingDrawTarget), "StandingDraw")]
public abstract record SupplyTarget;
/// <summary>A standing draw (D5): while the consumer's route is powered it requests <see cref="Power"/> (the key of one of the
/// element's own parameters, Real, Watt) × the tick from its one potential source, committed whole at grant.</summary>
public sealed record SupplyStandingDrawTarget(ParameterId Power) : SupplyTarget;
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

