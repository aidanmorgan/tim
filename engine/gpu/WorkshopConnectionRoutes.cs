using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>The facts one connection's domain rule reads: the declared ports, both parts, the link, and the coordinate roles already
/// driven by earlier mechanical links of the same construction.</summary>
internal readonly record struct ConnectionCheck(ElementPortCatalogue Ports, PartId Source, PartId Target, WorkshopConnection Link,
    HashSet<(GpuBodyId, CoordinateReference)> MechanicalOutputs, HashSet<(GpuBodyId, CoordinateReference)> MechanicalInputs);

/// <summary>What one connection domain is: the declared simulation domain its ports carry, the port directions it starts and ends at,
/// whether a part may connect to itself, whether the link carries a length, and its domain rule.</summary>
internal sealed record ConnectionDomainRoute(SimulationDomain Declared, WorkshopPortDirection From, WorkshopPortDirection To,
    bool SelfConnects, bool CarriesLength, System.Action<ConnectionCheck> Rule);

/// <summary>The connection domain table: one row per <see cref="WorkshopConnectionDomain"/>, read by port admission and connection
/// validation. A new connected domain is one row.</summary>
internal static class ConnectionDomains
{
    private static readonly FrozenDictionary<WorkshopConnectionDomain, ConnectionDomainRoute> Routes =
        new Dictionary<WorkshopConnectionDomain, ConnectionDomainRoute>
        {
            [WorkshopConnectionDomain.Activation] = new(SimulationDomain.Signal, WorkshopPortDirection.Output, WorkshopPortDirection.Input,
                SelfConnects: true, CarriesLength: false, WorkshopConnections.ValidateActivation),
            [WorkshopConnectionDomain.Electrical] = new(SimulationDomain.Electrical, WorkshopPortDirection.Output, WorkshopPortDirection.Input,
                SelfConnects: true, CarriesLength: false, WorkshopConnections.ValidateElectrical),
            [WorkshopConnectionDomain.Rope] = new(SimulationDomain.Rope, WorkshopPortDirection.Bidirectional, WorkshopPortDirection.Bidirectional,
                SelfConnects: false, CarriesLength: true, WorkshopConnections.ValidateRope),
            [WorkshopConnectionDomain.Mechanical] = new(SimulationDomain.Mechanical, WorkshopPortDirection.Output, WorkshopPortDirection.Input,
                SelfConnects: false, CarriesLength: false, WorkshopConnections.ValidateMechanical),
        }.ToFrozenDictionary();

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
