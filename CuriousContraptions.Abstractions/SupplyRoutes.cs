using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using CuriousContraptions.Abstractions.Electrical;

namespace CuriousContraptions.Gpu;

/// <summary>What one supply node kind is: the terminals it exposes (an <see cref="SupplyTerminal.Output"/> supplies, every other
/// terminal is an input it takes), the declaration fields only it carries, and whether a second supplier is refused.</summary>
public sealed record SupplyNodeRoute(FrozenSet<SupplyTerminal> Terminals, bool CarriesSource, bool CarriesOperation,
    bool CarriesCoordinateContact, bool SinglySupplied)
{
    /// <summary>Whether the kind drives other nodes through its output terminal.</summary>
    public bool Supplies => Terminals.Contains(SupplyTerminal.Output);

    /// <summary>Whether an edge may end on this kind's <paramref name="input"/> terminal.</summary>
    public bool Takes(SupplyTerminal input) => input != SupplyTerminal.Output && Terminals.Contains(input);
}

/// <summary>The supply node kind table: one row per <see cref="SupplyNodeKind"/>, read by topology validation, graph admission, the
/// terminal contract and compiled-scene ownership.</summary>
public static class SupplyNodeRoutes
{
    private static readonly FrozenDictionary<SupplyNodeKind, SupplyNodeRoute> Routes =
        new Dictionary<SupplyNodeKind, SupplyNodeRoute>
        {
            [SupplyNodeKind.Source] = new([SupplyTerminal.Output], CarriesSource: true, CarriesOperation: false,
                CarriesCoordinateContact: false, SinglySupplied: false),
            [SupplyNodeKind.Contact] = new([SupplyTerminal.Output, SupplyTerminal.PowerIn], CarriesSource: false, CarriesOperation: false,
                CarriesCoordinateContact: true, SinglySupplied: false),
            [SupplyNodeKind.Consumer] = new([SupplyTerminal.PowerIn], CarriesSource: false, CarriesOperation: false,
                CarriesCoordinateContact: false, SinglySupplied: true),
            [SupplyNodeKind.LogicGate] = new([SupplyTerminal.Output, SupplyTerminal.PowerIn, SupplyTerminal.FirstIn, SupplyTerminal.SecondIn],
                CarriesSource: false, CarriesOperation: true, CarriesCoordinateContact: false, SinglySupplied: false),
        }.ToFrozenDictionary();

    public static bool TryGet(SupplyNodeKind kind, out SupplyNodeRoute route) => Routes.TryGetValue(kind, out route!);

    /// <summary>The one supply edge rule: the source kind supplies and the target kind takes the edge's input terminal.</summary>
    public static bool Connects(SupplyNodeKind source, SupplyNodeKind target, SupplyTerminal input) =>
        TryGet(source, out var from) && from.Supplies && TryGet(target, out var to) && to.Takes(input);
}

/// <summary>What one supply consumer kind targets: the identity its consumer names, how a raw identity becomes that consumer, whether
/// it is an actuator drive slot, and whether that slot reports moving contact and a prismatic motor.</summary>
public sealed record SupplyConsumerRoute(Func<SupplyConsumer, ulong> Target, Func<ulong, SupplyConsumer> Of, bool ActuatorDrive,
    bool ReportsMovingContact);

/// <summary>The supply consumer kind table: one row per <see cref="SupplyConsumerKind"/>.</summary>
public static class SupplyConsumerRoutes
{
    // Read every tick by each committed actuator observation, so the rows are stored densely.
    private static readonly CuriousContraptions.Abstractions.DenseRoutes<SupplyConsumerKind, SupplyConsumerRoute> Routes = new(
        new Dictionary<SupplyConsumerKind, SupplyConsumerRoute>
        {
            [SupplyConsumerKind.PrismaticDrive] = new(static consumer => consumer.PrismaticJoint.Value,
                static id => SupplyConsumer.Prismatic(new(id)), ActuatorDrive: true, ReportsMovingContact: true),
            [SupplyConsumerKind.RevoluteDrive] = new(static consumer => consumer.RevoluteJoint.Value,
                static id => SupplyConsumer.Revolute(new(id)), ActuatorDrive: true, ReportsMovingContact: false),
            [SupplyConsumerKind.MechanicalTransmission] = new(static consumer => consumer.TransmissionId.Value,
                static id => SupplyConsumer.Transmission(new(id)), ActuatorDrive: false, ReportsMovingContact: false),
        });

    public static bool TryGet(SupplyConsumerKind kind, out SupplyConsumerRoute route) => Routes.TryGet(kind, out route!);
}

/// <summary>What one two-input logic operation computes, and whether more powered inputs can never unpower its output.</summary>
public sealed record LogicGateRoute(Func<bool, bool, bool> Evaluate, bool Monotone);

/// <summary>The logic gate operation table: one row per <see cref="LogicGateOperation"/>.</summary>
public static class LogicGateRoutes
{
    private static readonly FrozenDictionary<LogicGateOperation, LogicGateRoute> Routes =
        new Dictionary<LogicGateOperation, LogicGateRoute>
        {
            [LogicGateOperation.And] = new(static (first, second) => first && second, Monotone: true),
            [LogicGateOperation.Nand] = new(static (first, second) => !(first && second), Monotone: false),
            [LogicGateOperation.Nor] = new(static (first, second) => !(first || second), Monotone: false),
            [LogicGateOperation.Or] = new(static (first, second) => first || second, Monotone: true),
            [LogicGateOperation.Xor] = new(static (first, second) => first != second, Monotone: false),
        }.ToFrozenDictionary();

    public static bool TryGet(LogicGateOperation operation, out LogicGateRoute route) => Routes.TryGetValue(operation, out route!);
}
