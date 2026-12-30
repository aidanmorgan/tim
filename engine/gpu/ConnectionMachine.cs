using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CuriousContraptions.Gpu;

/// <summary>A machine prepared to be asked about one more connection: its sockets, its connections, and one law for each kind of
/// connection. The socket-to-socket rule is asked first, so only pairs that could fit an empty machine reach a law.</summary>
internal sealed class ConnectionMachine
{
    private readonly Dictionary<GpuBodyId, ImmutableArray<ConnectionSocket>> _sockets = [];
    private readonly List<ConnectionEnd> _ends = [];
    private readonly Dictionary<(ConnectionEnd First, ConnectionEnd Second), WorkshopConnection> _joined = [];
    private readonly Dictionary<WorkshopConnectionDomain, ConnectionLaw> _laws;
    private readonly WorkshopInstances _instances;

    public ConnectionMachine(ISupplyQueries supply, WorkshopInstances instances, WorkshopConnections connections)
    {
        _instances = instances;
        foreach (var part in instances.Cast<WorkshopGenericInstance>())
        {
            var ports = DeclaredPorts.Current.Of(part.PartId).ToArray();
            ImmutableArray<ConnectionSocket> sockets = ports.Length == 0 ? [new(part, null)] : [.. ports.Select(port => new ConnectionSocket(part, port))];
            _sockets.Add(part.Id, sockets);
            _ends.AddRange(sockets.Select(socket => socket.End));
        }
        _laws = ConnectionDomains.All.ToDictionary(row => row.Domain, row => row.Route.Law(supply, instances));
        foreach (var link in connections) Add(link);
    }

    /// <summary>Every socket of the machine, in stored part order and declared socket order; a part without any is one end without a
    /// socket.</summary>
    public IReadOnlyList<ConnectionEnd> Ends => _ends;

    /// <summary>A part's sockets in declared order; the one place without a socket for a part that declares none, or that the machine does
    /// not have.</summary>
    public IEnumerable<ConnectionEnd> EndsOf(GpuBodyId part) =>
        _sockets.TryGetValue(part, out var sockets) ? sockets.Select(socket => socket.End) : [new(part, default)];

    /// <summary>Why this end takes no further connection, whatever is at the other end; null while it may take one.</summary>
    public WorkshopEditRejection? Full(ConnectionEnd end) => Find(end) is { Port: { } port } socket ? _laws[port.Domain].Full(socket) : null;

    /// <summary>Adds a connection that <see cref="Refusal"/> admits.</summary>
    public void Add(WorkshopConnection link)
    {
        var (first, second) = Ordered(Find(new(link.Source, link.Output))!, Find(new(link.Target, link.Input))!);
        _joined.Add((first.End, second.End), link);
        _laws[link.Domain].Add(first, second, link);
    }

    /// <summary>The answer for two ends to join, with the connection as it would be stored.</summary>
    public ConnectionAnswer Ask(ConnectionPair pair, bool allowed)
    {
        if (Find(pair.One) is not { } one || Find(pair.Other) is not { } other)
            return new([], Refused(WorkshopEditRejection.MalformedConnection, pair.One, pair.Other));
        var (first, second) = Ordered(one, other);
        if (Unfit(first, second, allowed) is { } unfit) return new([], unfit);
        var domain = first.Port!.Value.Domain;
        ConnectionDomains.TryGet(domain, out var route);
        var link = new WorkshopConnection(first.End.Part, first.End.Socket, second.End.Part, second.End.Socket, domain);
        if (route.CarriesLength) link = RopeSections.Leg(_instances, link);
        return Obstacle(first, second, link) is { } refusal ? new([], refusal) : new([link], null);
    }

    /// <summary>Why a stored connection does not fit; null when it does. A record that no pair of sockets could give is
    /// <see cref="WorkshopEditRejection.MalformedConnection"/>, a defect and never an answer to a player.</summary>
    public ConnectionRefusal? Refusal(WorkshopConnection link, bool allowed)
    {
        ConnectionEnd source = new(link.Source, link.Output), target = new(link.Target, link.Input);
        if (!ConnectionDomains.TryGet(link.Domain, out var route) || Find(source) is not { } from || Find(target) is not { } to)
            return Refused(WorkshopEditRejection.MalformedConnection, source, target);
        var (first, second) = Ordered(from, to);
        if (first.Port is { } && second.Port is { } && (second.Gives != first.Gives && from != first || from.Port!.Value.Domain != link.Domain ||
            route.CarriesLength != link.RopeLength.HasValue || link.RopeLength is { } length && !float.IsFinite(length)))
            return Refused(WorkshopEditRejection.MalformedConnection, source, target);
        return Unfit(first, second, allowed) ?? Obstacle(first, second, link);
    }

    /// <summary>The socket an end names; the part's one place without a socket where it declares none; null where the machine has no such
    /// part or socket.</summary>
    private ConnectionSocket? Find(ConnectionEnd end)
    {
        if (!_sockets.TryGetValue(end.Part, out var sockets)) return null;
        if (sockets[0].Port is null) return sockets[0];
        foreach (var socket in sockets) if (socket.End == end) return socket.Usable ? socket : null;
        return null;
    }

    private static (ConnectionSocket First, ConnectionSocket Second) Ordered(ConnectionSocket one, ConnectionSocket other)
    {
        var after = one.Gives != other.Gives ? other.Gives
            : one.End.Part != other.End.Part ? one.End.Part.Value > other.End.Part.Value : one.End.Socket > other.End.Socket;
        return after ? (other, one) : (one, other);
    }

    private static ConnectionRefusal? Unfit(ConnectionSocket first, ConnectionSocket second, bool allowed) =>
        !allowed ? Refused(WorkshopEditRejection.ConnectionsNotAllowed, first.End, second.End)
        : ConnectionSocketRule.Refusal(first, second) is { } unfit ? Refused(unfit.Cause, first.End, second.End, unfit.Fault) : null;

    private ConnectionRefusal? Obstacle(ConnectionSocket first, ConnectionSocket second, WorkshopConnection link)
    {
        if (_joined.TryGetValue((first.End, second.End), out var present))
            return Refused(WorkshopEditRejection.AlreadyConnected, first.End, second.End) with { Connections = [present] };
        return _laws[link.Domain].Obstacle(first, second, link) is { } obstacle
            ? new(obstacle.Cause, first.End, second.End, obstacle.Fault, obstacle.Connections, obstacle.Parts) : null;
    }

    private static ConnectionRefusal Refused(WorkshopEditRejection cause, ConnectionEnd first, ConnectionEnd second,
        ConnectionFault fault = ConnectionFault.Neither) => new(cause, first, second, fault, [], []);
}
