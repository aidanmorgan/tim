using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>What one connection domain is: the declared simulation domain its ports carry, the port directions it starts and ends at,
/// whether a part may connect to itself, whether the link carries a length, whether a package binds a socket to something the domain can
/// use, what two sockets say of each other, and the law of a machine's connections of this domain.</summary>
internal sealed record ConnectionDomainRoute(SimulationDomain Declared, WorkshopPortDirection From, WorkshopPortDirection To,
    bool SelfConnects, bool CarriesLength, Func<ConnectionSocket, bool> Usable,
    Func<ConnectionSocket, ConnectionSocket, WorkshopEditRejection?> Pair, Func<ISupplyQueries, WorkshopInstances, ConnectionLaw> Law);

/// <summary>The connection domain table: one row per <see cref="WorkshopConnectionDomain"/>, read by port admission and
/// <see cref="ConnectionAdmission"/>. A new connected domain is one row.</summary>
internal static class ConnectionDomains
{
    private static readonly FrozenDictionary<WorkshopConnectionDomain, ConnectionDomainRoute> Routes =
        new Dictionary<WorkshopConnectionDomain, ConnectionDomainRoute>
        {
            [WorkshopConnectionDomain.Activation] = new(SimulationDomain.Signal, WorkshopPortDirection.Output, WorkshopPortDirection.Input,
                SelfConnects: true, CarriesLength: false, ConnectionSocketRule.SignalUsable, ConnectionSocketRule.Signals,
                static (_, instances) => new SignalLaw(instances)),
            [WorkshopConnectionDomain.Electrical] = new(SimulationDomain.Electrical, WorkshopPortDirection.Output, WorkshopPortDirection.Input,
                SelfConnects: true, CarriesLength: false, ConnectionSocketRule.SupplyUsable, static (_, _) => null,
                static (supply, instances) => new SupplyLaw(supply, instances)),
            [WorkshopConnectionDomain.Rope] = new(SimulationDomain.Rope, WorkshopPortDirection.Bidirectional, WorkshopPortDirection.Bidirectional,
                SelfConnects: false, CarriesLength: true, ConnectionSocketRule.RopeUsable, static (_, _) => null,
                static (_, instances) => new RopeLaw(instances)),
            [WorkshopConnectionDomain.Mechanical] = new(SimulationDomain.Mechanical, WorkshopPortDirection.Output, WorkshopPortDirection.Input,
                SelfConnects: false, CarriesLength: false, ConnectionSocketRule.DriveUsable, ConnectionSocketRule.Drives,
                static (_, _) => new DriveLaw()),
        }.ToFrozenDictionary();

    public static IEnumerable<(WorkshopConnectionDomain Domain, ConnectionDomainRoute Route)> All => Routes.Select(row => (row.Key, row.Value));

    /// <summary>The inverse of the declared column: the connection domain that connects ports of each declared domain.</summary>
    private static readonly FrozenDictionary<SimulationDomain, WorkshopConnectionDomain> Declared =
        Routes.ToFrozenDictionary(route => route.Value.Declared, route => route.Key);

    public static bool TryGet(WorkshopConnectionDomain domain, out ConnectionDomainRoute route) => Routes.TryGetValue(domain, out route!);

    /// <summary>The connection domain that connects ports declaring <paramref name="declared"/>; false for a domain the engine does
    /// not connect.</summary>
    public static bool TryGetDeclared(SimulationDomain declared, out WorkshopConnectionDomain domain) => Declared.TryGetValue(declared, out domain);
}

/// <summary>What one engine port direction is: the declared direction it admits, and whether a connection may start or end at it.</summary>
internal sealed record WorkshopPortDirectionRoute(PortDirection Declared, bool StartsConnection, bool EndsConnection);

/// <summary>The engine port direction table: one row per <see cref="WorkshopPortDirection"/>.</summary>
internal static class WorkshopPortDirections
{
    private static readonly FrozenDictionary<WorkshopPortDirection, WorkshopPortDirectionRoute> Routes =
        new Dictionary<WorkshopPortDirection, WorkshopPortDirectionRoute>
        {
            [WorkshopPortDirection.Input] = new(PortDirection.Input, StartsConnection: false, EndsConnection: true),
            [WorkshopPortDirection.Output] = new(PortDirection.Output, StartsConnection: true, EndsConnection: false),
            [WorkshopPortDirection.Bidirectional] = new(PortDirection.Bidirectional, StartsConnection: true, EndsConnection: true),
        }.ToFrozenDictionary();

    private static readonly FrozenDictionary<PortDirection, WorkshopPortDirection> Declared =
        Routes.ToFrozenDictionary(route => route.Value.Declared, route => route.Key);

    public static bool TryGet(WorkshopPortDirection direction, out WorkshopPortDirectionRoute route) => Routes.TryGetValue(direction, out route!);

    /// <summary>The engine direction of a declared direction; false for a direction the engine does not connect.</summary>
    public static bool TryGetDeclared(PortDirection declared, out WorkshopPortDirection direction) => Declared.TryGetValue(declared, out direction);

    /// <summary>Whether a connection may start at a port of <paramref name="direction"/>.</summary>
    public static bool StartsConnection(WorkshopPortDirection direction) => TryGet(direction, out var route) && route.StartsConnection;

    /// <summary>Whether a connection may end at a port of <paramref name="direction"/>.</summary>
    public static bool EndsConnection(WorkshopPortDirection direction) => TryGet(direction, out var route) && route.EndsConnection;
}

/// <summary>The engine signal kind table: one row per <see cref="WorkshopSignalKind"/>, naming the declared kind it admits.</summary>
internal static class WorkshopSignalKinds
{
    private static readonly FrozenDictionary<WorkshopSignalKind, PortSignalKind> Routes =
        new Dictionary<WorkshopSignalKind, PortSignalKind>
        {
            [WorkshopSignalKind.Pulse] = PortSignalKind.Pulse,
            [WorkshopSignalKind.Level] = PortSignalKind.Level,
        }.ToFrozenDictionary();

    private static readonly FrozenDictionary<PortSignalKind, WorkshopSignalKind> Declared =
        Routes.ToFrozenDictionary(route => route.Value, route => route.Key);

    public static bool TryGet(WorkshopSignalKind kind, out PortSignalKind declared) => Routes.TryGetValue(kind, out declared);

    /// <summary>The engine signal kind of a declared kind; false for an undefined kind.</summary>
    public static bool TryGetDeclared(PortSignalKind declared, out WorkshopSignalKind kind) => Declared.TryGetValue(declared, out kind);
}
