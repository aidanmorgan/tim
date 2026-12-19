using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Abstractions;

/// <summary>What one port role is: the domain and direction a port declaring it must have, and, for an activation input, the signal
/// terminal its edges arrive at.</summary>
public sealed record PortRoleRoute(SimulationDomain Domain, PortDirection Direction, SignalTerminal? Input = null);

/// <summary>The port role table: one row per <see cref="PortRole"/>, read by port admission, package validation and the activation
/// network's terminal mapping in both directions.</summary>
public static class PortRoles
{
    private static readonly FrozenDictionary<PortRole, PortRoleRoute> Routes =
        new Dictionary<PortRole, PortRoleRoute>
        {
            [PortRole.ActivationOut] = new(SimulationDomain.Signal, PortDirection.Output),
            [PortRole.ActivationIn] = new(SimulationDomain.Signal, PortDirection.Input, SignalTerminal.Input),
            [PortRole.SetIn] = new(SimulationDomain.Signal, PortDirection.Input, SignalTerminal.Set),
            [PortRole.ResetIn] = new(SimulationDomain.Signal, PortDirection.Input, SignalTerminal.Reset),
            [PortRole.Supply] = new(SimulationDomain.Electrical, PortDirection.Output),
            [PortRole.PowerIn] = new(SimulationDomain.Electrical, PortDirection.Input),
            [PortRole.FirstIn] = new(SimulationDomain.Electrical, PortDirection.Input),
            [PortRole.SecondIn] = new(SimulationDomain.Electrical, PortDirection.Input),
            [PortRole.Tie] = new(SimulationDomain.Rope, PortDirection.Bidirectional),
            [PortRole.TieA] = new(SimulationDomain.Rope, PortDirection.Bidirectional),
            [PortRole.TieB] = new(SimulationDomain.Rope, PortDirection.Bidirectional),
            [PortRole.Drive] = new(SimulationDomain.Mechanical, PortDirection.Output),
            [PortRole.DriveIn] = new(SimulationDomain.Mechanical, PortDirection.Input),
        }.ToFrozenDictionary();

    /// <summary>The inverse of the activation input column: the role whose edges arrive at each signal input terminal.</summary>
    private static readonly FrozenDictionary<SignalTerminal, PortRole> InputRoles =
        Routes.Where(route => route.Value.Input.HasValue).ToFrozenDictionary(route => route.Value.Input!.Value, route => route.Key);

    public static bool TryGet(PortRole role, out PortRoleRoute route) => Routes.TryGetValue(role, out route!);

    /// <summary>The activation input terminal <paramref name="role"/> delivers to, when it is an activation input role.</summary>
    public static bool TryGetInput(PortRole role, out SignalTerminal terminal)
    {
        terminal = default;
        if (!Routes.TryGetValue(role, out var route) || route.Input is not { } input) return false;
        terminal = input;
        return true;
    }

    /// <summary>The activation input role whose edges arrive at <paramref name="terminal"/>.</summary>
    public static bool TryGetInputRole(SignalTerminal terminal, out PortRole role) => InputRoles.TryGetValue(terminal, out role);
}

/// <summary>What one simulation domain's ports carry: a signal kind, a rope attachment role, or a revolute coordinate (with its ratio
/// and optional rim).</summary>
public sealed record SimulationDomainRoute(bool CarriesSignalKind, bool CarriesRopeAttachment, bool CarriesCoordinate);

/// <summary>The simulation domain table: one row per single domain a package may declare. <see cref="SimulationDomain.None"/> and
/// combinations have no row.</summary>
public static class SimulationDomains
{
    private static readonly FrozenDictionary<SimulationDomain, SimulationDomainRoute> Routes =
        new Dictionary<SimulationDomain, SimulationDomainRoute>
        {
            [SimulationDomain.Mechanical] = new(CarriesSignalKind: false, CarriesRopeAttachment: false, CarriesCoordinate: true),
            [SimulationDomain.Electrical] = new(CarriesSignalKind: false, CarriesRopeAttachment: false, CarriesCoordinate: false),
            [SimulationDomain.Signal] = new(CarriesSignalKind: true, CarriesRopeAttachment: false, CarriesCoordinate: false),
            [SimulationDomain.Fluid] = new(CarriesSignalKind: false, CarriesRopeAttachment: false, CarriesCoordinate: false),
            [SimulationDomain.Audio] = new(CarriesSignalKind: false, CarriesRopeAttachment: false, CarriesCoordinate: false),
            [SimulationDomain.Rope] = new(CarriesSignalKind: false, CarriesRopeAttachment: true, CarriesCoordinate: false),
        }.ToFrozenDictionary();

    public static bool TryGet(SimulationDomain domain, out SimulationDomainRoute route) => Routes.TryGetValue(domain, out route!);

    /// <summary>Whether a port of <paramref name="domain"/> declares its signal kind; false for a value with no row.</summary>
    public static bool CarriesSignalKind(SimulationDomain domain) => TryGet(domain, out var route) && route.CarriesSignalKind;

    /// <summary>Whether a port of <paramref name="domain"/> declares a rope attachment role; false for a value with no row.</summary>
    public static bool CarriesRopeAttachment(SimulationDomain domain) => TryGet(domain, out var route) && route.CarriesRopeAttachment;

    /// <summary>Whether a port of <paramref name="domain"/> declares a revolute coordinate, its ratio and optionally a rim; false for a
    /// value with no row.</summary>
    public static bool CarriesCoordinate(SimulationDomain domain) => TryGet(domain, out var route) && route.CarriesCoordinate;
}
