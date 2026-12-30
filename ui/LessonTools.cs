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

    /// <summary>The first two different parts of this list that a connection of this kind can join.</summary>
    public static (PartId One, PartId Other)? FirstPair(ElementPortCatalogue ports, WorkshopConnectionDomain domain, IEnumerable<PartId> list) =>
        Pairs(SocketsOf(ports, list.Select(part => (part, false))), domain)
            .Select(pair => ((PartId, PartId)?)(pair.First.Part.PartId, pair.Second.Part.PartId)).FirstOrDefault();

    /// <summary>Every two sockets of different parts that fit, the earlier part first.</summary>
    private static IEnumerable<(ConnectionSocket First, ConnectionSocket Second)> Pairs(List<ConnectionSocket> sockets, WorkshopConnectionDomain domain)
    {
        var kind = sockets.Where(socket => socket.Port?.Domain == domain && socket.Usable).ToArray();
        return from first in kind
               from second in kind
               where first.End.Part.Value < second.End.Part.Value &&
                   (ConnectionSocketRule.Refusal(first, second) is null || ConnectionSocketRule.Refusal(second, first) is null)
               select (first, second);
    }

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

    /// <summary>The part with the setting that switches this socket on, whatever is set now: the player can set it.</summary>
    private static WorkshopGenericInstance SwitchedOn(PartId part, GpuBodyId body, WorkshopPort port)
    {
        var values = InstanceParameterCollection.Defaults(part);
        if (port.Availability is { } needed)
            values = new(values.Select(value => value.Key == needed.Parameter ? new(value.Key, needed.Option) : value));
        return new(part, body, default, default, CanonicalRotation.Identity) { Parameters = values };
    }
}
