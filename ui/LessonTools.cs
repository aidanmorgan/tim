using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>Which kinds of connection the parts of a machine and of its list can make: those of which two declared sockets of different parts
/// fit. It asks the one rule about sockets and knows no part.</summary>
internal static class LessonTools
{
    /// <summary>The kinds in the order of their tools. <paramref name="parts"/> says of each part whether there can be two of it.</summary>
    public static ImmutableArray<WorkshopConnectionDomain> For(ElementPortCatalogue ports, IEnumerable<(PartId Part, bool Two)> parts)
    {
        var sockets = SocketsOf(ports, parts);
        return [.. ConnectionKinds.InToolOrder.Where(domain => Pairs(sockets, domain).Any())];
    }

    /// <summary>The first two different parts of this list that a connection of this kind can join as soon as they are put down.</summary>
    public static (PartId One, PartId Other)? FirstPair(ElementPortCatalogue ports, WorkshopConnectionDomain domain, IEnumerable<PartId> list) =>
        Pairs(list.SelectMany((part, place) => SocketsAsPlaced(ports, part, new((ulong)place + 1))), domain)
            .Select(pair => ((PartId, PartId)?)(pair.First.Part.PartId, pair.Second.Part.PartId)).FirstOrDefault();

    /// <summary>The first part of this list that a connection of this kind can join to one of these points as soon as it is put down.</summary>
    public static PartId? FirstPartner(ElementPortCatalogue ports, WorkshopConnectionDomain domain, IEnumerable<PartId> list, IReadOnlyCollection<ConnectionSocket> there)
    {
        if (there.Count == 0) return null;
        var next = new GpuBodyId(there.Max(socket => socket.End.Part.Value) + 1);
        return list.Where(part => SocketsAsPlaced(ports, part, next).Any(socket => IsOf(socket, domain) && there.Any(point => Fit(point, socket))))
            .Select(part => (PartId?)part).FirstOrDefault();
    }

    /// <summary>Every two sockets of different parts that fit, the earlier part first.</summary>
    private static IEnumerable<(ConnectionSocket First, ConnectionSocket Second)> Pairs(IEnumerable<ConnectionSocket> sockets, WorkshopConnectionDomain domain)
    {
        var kind = sockets.Where(socket => IsOf(socket, domain)).ToArray();
        return from first in kind
               from second in kind
               where first.End.Part.Value < second.End.Part.Value && Fit(first, second)
               select (first, second);
    }

    private static bool IsOf(ConnectionSocket socket, WorkshopConnectionDomain domain) => socket.Port?.Domain == domain && socket.Usable;

    private static bool Fit(ConnectionSocket one, ConnectionSocket other) =>
        ConnectionSocketRule.Refusal(one, other) is null || ConnectionSocketRule.Refusal(other, one) is null;

    private static List<ConnectionSocket> SocketsOf(ElementPortCatalogue ports, IEnumerable<(PartId Part, bool Two)> parts)
    {
        var sockets = new List<ConnectionSocket>();
        ulong body = 0;
        foreach (var (part, two) in parts)
            for (var copy = 0; copy < (two ? 2 : 1); copy++)
            {
                body++;
                foreach (var port in ports.Of(part)) sockets.Add(new(SwitchedOn(part, new(body), port), port));
            }
        return sockets;
    }

    private static ConnectionSocket[] SocketsAsPlaced(ElementPortCatalogue ports, PartId part, GpuBodyId body)
    {
        var placed = Placed(part, body, InstanceParameterCollection.Defaults(part));
        return [.. ports.Of(part).ToArray().Select(port => new ConnectionSocket(placed, port))];
    }

    /// <summary>The part with the setting that switches this socket on, whatever is set now: the player can set it.</summary>
    private static WorkshopGenericInstance SwitchedOn(PartId part, GpuBodyId body, WorkshopPort port)
    {
        var values = InstanceParameterCollection.Defaults(part);
        if (port.Availability is { } needed)
            values = new(values.Select(value => value.Key == needed.Parameter ? new(value.Key, needed.Option) : value));
        return Placed(part, body, values);
    }

    private static WorkshopGenericInstance Placed(PartId part, GpuBodyId body, InstanceParameterCollection values) =>
        new(part, body, default, default, CanonicalRotation.Identity) { Parameters = values };
}
