using System;
using System.Linq;
using System.Collections.Immutable;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;

namespace CuriousContraptions.Gpu;

public readonly record struct SupplyNodeId(ulong Value);

public enum SupplyNodeKind { Source, Contact, Consumer, LogicGate }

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

public readonly record struct SupplyNodeDeclaration(SupplyNodeId Id, GpuBodyId Owner, SupplyNodeKind Kind,
    ElectricalSourceId Source = default, ImmutableArray<SupplyConsumer> Consumers = default, LogicGateOperation? Operation = null,
    ImmutableArray<EnergyStoreId> Storages = default, PrismaticEndpointContact? CoordinateContact = null,
    ImmutableArray<AirflowSourceId> ContinuousWork = default);
public readonly record struct SupplyEdge(SupplyNodeId Source, SupplyNodeId Target, SupplyTerminal Input);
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
/// route to that drive is closed, the sources that pay it (Multi-Domain §1, drive request); empty when its route is open.</summary>
public readonly record struct SupplyResolution(int[][] DriveSources, bool[] StorageRoutes, ElectricalLogicRead[] Logic, SupplyOutputRead Outputs, bool[] Transmissions,
    PrismaticCommandInput[] PrismaticCommands);
