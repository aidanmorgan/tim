using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using CuriousContraptions.Abstractions.Electrical;

namespace CuriousContraptions.Gpu;

/// <summary>What one supply node kind is: the terminals it exposes (an <see cref="SupplyTerminal.Output"/> supplies, every other
/// terminal is an input it takes), the declaration fields only it carries (a source, an operation, a coordinate contact, loads:
/// drives, timed transmissions, storages and continuous work, or the energy store it puts on the route), and whether a second
/// supplier is refused.</summary>
public sealed record SupplyNodeRoute(FrozenSet<SupplyTerminal> Terminals, bool CarriesSource, bool CarriesOperation,
    bool CarriesCoordinateContact, bool CarriesLoads, bool SinglySupplied, bool CarriesStore)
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
                CarriesCoordinateContact: false, CarriesLoads: false, SinglySupplied: false, CarriesStore: false),
            [SupplyNodeKind.Contact] = new([SupplyTerminal.Output, SupplyTerminal.PowerIn], CarriesSource: false, CarriesOperation: false,
                CarriesCoordinateContact: true, CarriesLoads: false, SinglySupplied: false, CarriesStore: false),
            [SupplyNodeKind.Consumer] = new([SupplyTerminal.PowerIn], CarriesSource: false, CarriesOperation: false,
                CarriesCoordinateContact: false, CarriesLoads: true, SinglySupplied: true, CarriesStore: false),
            [SupplyNodeKind.LogicGate] = new([SupplyTerminal.Output, SupplyTerminal.PowerIn, SupplyTerminal.Input],
                CarriesSource: false, CarriesOperation: true, CarriesCoordinateContact: false, CarriesLoads: false, SinglySupplied: false,
                CarriesStore: false),
            [SupplyNodeKind.Store] = new([SupplyTerminal.Output], CarriesSource: false, CarriesOperation: false,
                CarriesCoordinateContact: false, CarriesLoads: false, SinglySupplied: false, CarriesStore: true),
            [SupplyNodeKind.Junction] = new([SupplyTerminal.Output, SupplyTerminal.PowerIn], CarriesSource: false, CarriesOperation: false,
                CarriesCoordinateContact: false, CarriesLoads: false, SinglySupplied: false, CarriesStore: false),
        }.ToFrozenDictionary();

    public static bool TryGet(SupplyNodeKind kind, out SupplyNodeRoute route) => Routes.TryGetValue(kind, out route!);

    /// <summary>Whether <paramref name="kind"/> has a row and that row carries a source.</summary>
    public static bool CarriesSource(SupplyNodeKind kind) => TryGet(kind, out var route) && route.CarriesSource;

    /// <summary>Whether <paramref name="kind"/> has a row and that row carries a logic operation.</summary>
    public static bool CarriesOperation(SupplyNodeKind kind) => TryGet(kind, out var route) && route.CarriesOperation;

    /// <summary>Whether <paramref name="kind"/> has a row and that row carries loads.</summary>
    public static bool CarriesLoads(SupplyNodeKind kind) => TryGet(kind, out var route) && route.CarriesLoads;

    /// <summary>Whether <paramref name="kind"/> has a row and that row carries an energy store.</summary>
    public static bool CarriesStore(SupplyNodeKind kind) => TryGet(kind, out var route) && route.CarriesStore;

    /// <summary>The one supply edge rule: the source kind supplies and the target kind takes the edge's input terminal.</summary>
    public static bool Connects(SupplyNodeKind source, SupplyNodeKind target, SupplyTerminal input) =>
        TryGet(source, out var from) && from.Supplies && TryGet(target, out var to) && to.Takes(input);
}

/// <summary>What one supply consumer kind targets: the identity its consumer names, how a raw identity becomes that consumer, whether
/// it is an actuator drive slot, whether that slot reports moving contact and a prismatic motor, and the coordinate kind it drives
/// (none for a timed transmission).</summary>
public sealed record SupplyConsumerRoute(Func<SupplyConsumer, ulong> Target, Func<ulong, SupplyConsumer> Of, bool ActuatorDrive,
    bool ReportsMovingContact, CuriousContraptions.Abstractions.CoordinateKind? Coordinate);

/// <summary>The supply consumer kind table: one row per <see cref="SupplyConsumerKind"/>. It is the one owner of the relation between
/// consumer kinds and coordinate kinds; <see cref="TryGetDrive"/> reads it backwards.</summary>
public static class SupplyConsumerRoutes
{
    private static readonly Dictionary<SupplyConsumerKind, SupplyConsumerRoute> Rows = new()
    {
        [SupplyConsumerKind.PrismaticDrive] = new(static consumer => consumer.PrismaticJoint.Value,
            static id => SupplyConsumer.Prismatic(new(id)), ActuatorDrive: true, ReportsMovingContact: true,
            CuriousContraptions.Abstractions.CoordinateKind.Prismatic),
        [SupplyConsumerKind.RevoluteDrive] = new(static consumer => consumer.RevoluteJoint.Value,
            static id => SupplyConsumer.Revolute(new(id)), ActuatorDrive: true, ReportsMovingContact: false,
            CuriousContraptions.Abstractions.CoordinateKind.Revolute),
        [SupplyConsumerKind.MechanicalTransmission] = new(static consumer => consumer.TransmissionId.Value,
            static id => SupplyConsumer.Transmission(new(id)), ActuatorDrive: false, ReportsMovingContact: false, Coordinate: null),
    };

    // Read every tick by each committed actuator observation, so the rows are stored densely.
    private static readonly CuriousContraptions.Abstractions.DenseRoutes<SupplyConsumerKind, SupplyConsumerRoute> Routes = new(Rows);

    private static readonly FrozenDictionary<CuriousContraptions.Abstractions.CoordinateKind, SupplyConsumerKind> Drives = DriveOfCoordinate();

    public static bool TryGet(SupplyConsumerKind kind, out SupplyConsumerRoute route) => Routes.TryGet(kind, out route!);

    /// <summary>The coordinate kind <paramref name="kind"/> drives; null for a kind with no row or no coordinate.</summary>
    public static CuriousContraptions.Abstractions.CoordinateKind? CoordinateOf(SupplyConsumerKind kind) =>
        TryGet(kind, out var route) ? route.Coordinate : null;

    /// <summary>The drive consumer kind of the coordinate kind <paramref name="coordinate"/>: the consumer row whose coordinate it is.</summary>
    public static bool TryGetDrive(CuriousContraptions.Abstractions.CoordinateKind coordinate, out SupplyConsumerKind consumer) =>
        Drives.TryGetValue(coordinate, out consumer);

    /// <summary>The inverse of the rows' coordinate column, built once with Add, so a coordinate kind that two consumer kinds claim is
    /// refused when the table is built.</summary>
    private static FrozenDictionary<CuriousContraptions.Abstractions.CoordinateKind, SupplyConsumerKind> DriveOfCoordinate()
    {
        var drives = new Dictionary<CuriousContraptions.Abstractions.CoordinateKind, SupplyConsumerKind>();
        foreach (var (kind, route) in Rows)
            if (route.Coordinate is { } coordinate) drives.Add(coordinate, kind);
        return drives.ToFrozenDictionary();
    }
}

/// <summary>A logic operation over a node's powered inputs, one entry per declared input in declaration order.</summary>
public delegate bool LogicGateEvaluation(ReadOnlySpan<bool> inputs);

/// <summary>What one logic operation computes over any number of inputs, and whether more powered inputs can never unpower its
/// output.</summary>
public sealed record LogicGateRoute(LogicGateEvaluation Evaluate, bool Monotone);

/// <summary>The logic gate operation table: one row per <see cref="LogicGateOperation"/>. Xor is exactly one powered input (D6), which
/// for two inputs is A ≠ B.</summary>
public static class LogicGateRoutes
{
    /// <summary>The most inputs one logic node may declare: eight powered words. Far above any machine a player builds; it bounds what
    /// a declaration, an edit or a decoded scene can make a tick evaluate and allocate (ENGINE-CAPABILITY-INSTANCES B1 review, blind F1,
    /// decided 21 Dec 2026 by the coordinator under owner delegation).</summary>
    public const int MaximumInputs = 256;

    private static readonly FrozenDictionary<LogicGateOperation, LogicGateRoute> Routes =
        new Dictionary<LogicGateOperation, LogicGateRoute>
        {
            [LogicGateOperation.And] = new(static inputs => !inputs.Contains(false), Monotone: true),
            [LogicGateOperation.Nand] = new(static inputs => inputs.Contains(false), Monotone: false),
            [LogicGateOperation.Nor] = new(static inputs => !inputs.Contains(true), Monotone: false),
            [LogicGateOperation.Or] = new(static inputs => inputs.Contains(true), Monotone: true),
            [LogicGateOperation.Xor] = new(static inputs => inputs.Count(true) == 1, Monotone: false),
        }.ToFrozenDictionary();

    public static bool TryGet(LogicGateOperation operation, out LogicGateRoute route) => Routes.TryGetValue(operation, out route!);
}
