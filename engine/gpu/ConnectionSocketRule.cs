using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Signal;

namespace CuriousContraptions.Gpu;

/// <summary>One declared socket of a part, with the signal node or supply node its package binds it to; no port for a part that declares
/// none.</summary>
internal sealed class ConnectionSocket
{
    public WorkshopGenericInstance Part { get; }
    public WorkshopPort? Port { get; }
    public ConnectionEnd End { get; }
    /// <summary>Whether this is the end that gives (<c>PortDirection.Output</c>).</summary>
    public bool Gives { get; }
    public (SignalNodeDescriptor Node, SignalEndpoint Endpoint)? Signal { get; }
    public SupplyEndpoint? Supply { get; }
    /// <summary>Whether the package binds the socket to something its kind can use.</summary>
    public bool Usable { get; }

    public ConnectionSocket(WorkshopGenericInstance part, WorkshopPort? port)
    {
        (Part, Port, End) = (part, port, new(part.Id, port?.Id ?? default));
        if (port is not { } declared) return;
        Gives = declared.Direction == WorkshopPortDirection.Output;
        var entry = DeclaredPhysics.Of(part.PartId);
        if (entry.Signal is { } signal && signal.Ports.FirstOrDefault(binding => binding.Port == declared.Id) is { } bound &&
            signal.Nodes.FirstOrDefault(node => node.Id == bound.Endpoint.Node) is { } node)
            Signal = (node, bound.Endpoint);
        if (WorkshopSupplyCompiler.TryEndpoint(entry, declared.Id, out var endpoint)) Supply = endpoint;
        Usable = ConnectionDomains.TryGet(declared.Domain, out var route) && route.Usable(this);
    }
}

/// <summary>What two sockets say of each other before any machine is asked: kind, direction, whether each is switched on, and what the
/// signal terminals admit. It reads declarations only.</summary>
internal static class ConnectionSocketRule
{
    /// <summary>Why these sockets never fit, and which end is at fault; null when an empty machine would take them. The giving end comes
    /// first.</summary>
    public static (WorkshopEditRejection Cause, ConnectionFault Fault)? Refusal(ConnectionSocket first, ConnectionSocket second)
    {
        if (first.Port is not { } from) return (WorkshopEditRejection.PartHasNoSocket, ConnectionFault.First);
        if (second.Port is not { } to) return (WorkshopEditRejection.PartHasNoSocket, ConnectionFault.Second);
        if (from.Domain != to.Domain || !ConnectionDomains.TryGet(from.Domain, out var route))
            return (WorkshopEditRejection.SocketKindDiffers, ConnectionFault.Neither);
        if (from.Direction != route.From || to.Direction != route.To) return (WorkshopEditRejection.SocketDirectionSame, ConnectionFault.Neither);
        if (!from.IsAvailable(first.Part)) return (WorkshopEditRejection.InactivePort, ConnectionFault.First);
        if (!to.IsAvailable(second.Part)) return (WorkshopEditRejection.InactivePort, ConnectionFault.Second);
        if (first.Part.Id == second.Part.Id && !route.SelfConnects) return (WorkshopEditRejection.SamePart, ConnectionFault.Neither);
        return route.Pair(first, second) is { } cause ? (cause, ConnectionFault.Second) : null;
    }

    /// <summary>What the signal terminals admit: a level needs an input that takes one, and a pulse an input that takes pulses.</summary>
    public static WorkshopEditRejection? Signals(ConnectionSocket first, ConnectionSocket second)
    {
        var (source, output) = first.Signal!.Value;
        var (target, input) = second.Signal!.Value;
        return SignalTerminals.CanConnect(source, output, target, input) ? null
            : SignalTerminals.Kind(source, output) == PortSignalKind.Level ? WorkshopEditRejection.LevelDrivesLevelInputOnly
            : WorkshopEditRejection.PulseIntoLevelInput;
    }

    /// <summary>Two declared turning scales whose ratio no f32 holds are a package defect.</summary>
    public static WorkshopEditRejection? Drives(ConnectionSocket first, ConnectionSocket second)
    {
        var ratio = first.Port!.Value.CoordinatePerRadian / second.Port!.Value.CoordinatePerRadian;
        return float.IsFinite(ratio) && ratio != 0f ? null : WorkshopEditRejection.MalformedConnection;
    }

    public static bool SignalUsable(ConnectionSocket socket) => socket.Signal is { } bound &&
        SignalTerminals.Kind(bound.Node, bound.Endpoint) is not null &&
        SignalTerminals.Direction(bound.Endpoint.Terminal) == (socket.Gives ? PortDirection.Output : PortDirection.Input);

    public static bool SupplyUsable(ConnectionSocket socket) => socket.Supply is { } endpoint &&
        endpoint.Terminal == SupplyTerminal.Output == socket.Gives;

    public static bool RopeUsable(ConnectionSocket socket) => socket.Port is { AttachmentRole: not RopeAttachmentRole.None };

    public static bool DriveUsable(ConnectionSocket socket) => socket.Port is { Coordinate: { Kind: CoordinateKind.Revolute, Index: >= 0 } coordinate } port &&
        coordinate.Index < (DeclaredPhysics.Of(socket.Part.PartId).Mechanical?.Hinges.Count ?? 0) &&
        float.IsFinite(port.CoordinatePerRadian) && port.CoordinatePerRadian != 0f;
}
