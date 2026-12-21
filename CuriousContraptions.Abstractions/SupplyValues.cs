using System;
using System.Linq;
using System.Collections.Immutable;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;

namespace CuriousContraptions.Gpu;

public readonly record struct SupplyNodeId(ulong Value);

/// <summary>The supply node kinds. A junction passes its PowerIn to its Output unconditionally, so one supplied input fans out to
/// several internal nodes.</summary>
public enum SupplyNodeKind { Source, Contact, Consumer, LogicGate, Store, Junction }

/// <summary>Which kind of declared actuator or transmission a consumer node's route enables.</summary>
public enum SupplyConsumerKind : uint { PrismaticDrive, RevoluteDrive, MechanicalTransmission }

/// <summary>A typed reference from a consumer node to one driven joint or timed mechanical transmission. Only the static factories
/// construct one, so a kind always carries its own identity type; the other identities are unset.</summary>
public readonly record struct SupplyConsumer
{
    private SupplyConsumer(SupplyConsumerKind kind, PrismaticConstraintId prismaticJoint, RevoluteConstraintId revoluteJoint,
        MechanicalTransmissionId transmissionId)
    {
        Kind = kind; PrismaticJoint = prismaticJoint; RevoluteJoint = revoluteJoint; TransmissionId = transmissionId;
    }

    public SupplyConsumerKind Kind { get; }
    /// <summary>The driven prismatic, for <see cref="SupplyConsumerKind.PrismaticDrive"/>; unset otherwise.</summary>
    public PrismaticConstraintId PrismaticJoint { get; }
    /// <summary>The driven revolute, for <see cref="SupplyConsumerKind.RevoluteDrive"/>; unset otherwise.</summary>
    public RevoluteConstraintId RevoluteJoint { get; }
    /// <summary>The timed mechanical transmission, for <see cref="SupplyConsumerKind.MechanicalTransmission"/>; unset otherwise.</summary>
    public MechanicalTransmissionId TransmissionId { get; }

    public static SupplyConsumer Prismatic(PrismaticConstraintId joint) => new(SupplyConsumerKind.PrismaticDrive, joint, default, default);
    public static SupplyConsumer Revolute(RevoluteConstraintId joint) => new(SupplyConsumerKind.RevoluteDrive, default, joint, default);
    public static SupplyConsumer Transmission(MechanicalTransmissionId transmission) =>
        new(SupplyConsumerKind.MechanicalTransmission, default, default, transmission);
}

public readonly record struct PrismaticEndpointContact(PrismaticConstraintId Joint, CoordinateEndpoint Endpoint);

/// <summary>One compiled supply node. <see cref="Store"/> is the energy store a <see cref="SupplyNodeKind.Store"/> node puts on its
/// route, and unset on every other kind. <see cref="StandingDraw"/> is a consumer's standing draw (D5), 0 W when it has none.
/// <see cref="InputCount"/> is a logic node's number of declared condition inputs (two or more, D6), and 0 on every other kind.</summary>
public readonly record struct SupplyNodeDeclaration(SupplyNodeId Id, GpuBodyId Owner, SupplyNodeKind Kind,
    ElectricalSourceId Source = default, ImmutableArray<SupplyConsumer> Consumers = default, LogicGateOperation? Operation = null,
    ImmutableArray<EnergyStoreId> Storages = default, PrismaticEndpointContact? CoordinateContact = null,
    ImmutableArray<AirflowSourceId> ContinuousWork = default, EnergyStoreId Store = default, Watts StandingDraw = default,
    int InputCount = 0);

/// <summary>One compiled supply edge into its target's <see cref="Input"/> terminal. <see cref="InputOrdinal"/> is the declared input's
/// position in the target logic node's inputs when that terminal is <see cref="SupplyTerminal.Input"/>, and 0 on every other terminal.</summary>
public readonly record struct SupplyEdge(SupplyNodeId Source, SupplyNodeId Target, SupplyTerminal Input, int InputOrdinal = 0);
public readonly record struct SupplyOutput(SupplyNodeId Provider, bool Powered, bool Supplied);

/// <summary>Effective outputs of the admitted supply graph at one phase boundary.</summary>
public readonly struct SupplyOutputRead
{
    private readonly SupplyOutput[]? _rows;
    public SupplyOutputRead(ReadOnlySpan<SupplyOutput> rows)
    {
        var seen = new System.Collections.Generic.HashSet<SupplyNodeId>();
        foreach (var row in rows)
            if (row.Provider.Value == 0 || !seen.Add(row.Provider))
                throw new ArgumentException("Supply outputs require unique declared providers.");
        _rows = rows.ToArray();
    }
    public bool IsPowered(SupplyNodeId provider) => Selected(provider).Powered;
    public bool IsSupplied(SupplyNodeId provider) => Selected(provider).Supplied;
    private SupplyOutput Selected(SupplyNodeId provider)
    {
        if (provider.Value == 0) return default;
        foreach (var row in _rows ?? [])
            if (row.Provider == provider) return row;
        throw new ArgumentException("Selected supply provider is missing.");
    }
}
/// <summary>One tick's supply solution. <see cref="DriveSources"/>: per drive slot, the admitted source indices (ascending) whose PowerIn
/// route to that drive is closed, the sources that pay it (Multi-Domain §1, drive request); empty when its route is open.
/// <see cref="DriveStores"/>: per drive slot, the world slot of the energy store whose powered store node its closed PowerIn route
/// reaches (D1; compilation refuses a drive that can reach two), or −1. <see cref="StandingDrawRoutes"/>: per standing-draw binding
/// (D5), in binding order, whether its consumer's route is powered.</summary>
public readonly record struct SupplyResolution(int[][] DriveSources, int[] DriveStores, bool[] StorageRoutes, ElectricalLogicRead[] Logic,
    SupplyOutputRead Outputs, bool[] Transmissions, PrismaticCommandInput[] PrismaticCommands, bool[] StandingDrawRoutes);
