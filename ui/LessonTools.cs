using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Electrical;
using CuriousContraptions.Abstractions.Signal;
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

    /// <summary>The two different parts of this list that show most by themselves once a connection of this kind joins them, as they are when
    /// they are put down (player-experience.md, rule 2.3).</summary>
    public static (PartId Gives, PartId Takes)? BestPair(ElementPortCatalogue ports, WorkshopConnectionDomain domain, IEnumerable<PartId> list) =>
        Best(ports, domain, Pairs(list.SelectMany((part, place) => SocketsAsPlaced(ports, part, new((ulong)place + 1))), domain)) is var (gives, takes)
            ? (gives.Part.PartId, takes.Part.PartId) : null;

    /// <summary>The part of this list that shows most by itself with one of these points, in the same way.</summary>
    public static PartId? BestPartner(ElementPortCatalogue ports, WorkshopConnectionDomain domain, IEnumerable<PartId> list, IReadOnlyCollection<ConnectionSocket> there)
    {
        if (there.Count == 0) return null;
        var last = there.Max(socket => socket.End.Part.Value);
        var sockets = list.SelectMany((part, place) => SocketsAsPlaced(ports, part, new(last + (ulong)place + 1)));
        return BestWith(ports, domain, sockets, there)?.Part.PartId;
    }

    /// <summary>The part of these that shows most by itself with one of these points as soon as one of its settings is changed, and what it has to
    /// be set to. A setting that would switch off a connected socket is no help.</summary>
    public static (PartId Part, ChoicePredicate Needed)? BestSetting(ElementPortCatalogue ports, WorkshopConnectionDomain domain,
        IEnumerable<WorkshopGenericInstance> parts, IReadOnlyCollection<WorkshopConnection> connections, IReadOnlyCollection<ConnectionSocket> there)
    {
        var switchedOn = from part in parts
                         from port in ports.Of(part.PartId).ToArray()
                         where port.Domain == domain && !port.IsAvailable(part)
                         let set = SwitchedOn(part, port)
                         where !CutsOff(set)
                         select new ConnectionSocket(set, port);
        return BestWith(ports, domain, switchedOn, there) is { Port.Availability: { } needed } best ? (best.Part.PartId, needed) : null;

        bool CutsOff(WorkshopGenericInstance set) => ports.Of(set.PartId).ToArray().Any(port => !port.IsAvailable(set)
            && connections.Any(link => (link.Source == set.Id && link.Output == port.Id) || (link.Target == set.Id && link.Input == port.Id)));
    }

    /// <summary>The one of these sockets that shows most by itself with one of those that are there.</summary>
    private static ConnectionSocket? BestWith(ElementPortCatalogue ports, WorkshopConnectionDomain domain, IEnumerable<ConnectionSocket> sockets,
        IReadOnlyCollection<ConnectionSocket> there)
    {
        var withThem = Pairs([.. there, .. sockets], domain).Where(pair => there.Contains(pair.Gives) != there.Contains(pair.Takes));
        return Best(ports, domain, withThem) is var (gives, takes) ? there.Contains(gives) ? takes : gives : null;
    }

    /// <summary>A pair whose taking part shows something goes before one whose does not, then one whose giving part has energy of its own.
    /// Then the one that needs fewer further connections goes first, and then the one that comes first.</summary>
    private static (ConnectionSocket Gives, ConnectionSocket Takes)? Best(ElementPortCatalogue ports, WorkshopConnectionDomain domain,
        IEnumerable<(ConnectionSocket Gives, ConnectionSocket Takes)> pairs) =>
        pairs.Select(pair => ((ConnectionSocket Gives, ConnectionSocket Takes)?)pair)
            .MinBy(pair => (Shows(domain, pair!.Value.Gives, pair.Value.Takes) ? 0 : 1, HasEnergy(pair.Value.Gives.Part) ? 0 : 1, OpenInputs(ports, pair.Value.Gives.Part) + OpenInputs(ports, pair.Value.Takes.Part)));

    /// <summary>Whether the taking part moves, lights up or hangs by this connection alone, as it is declared.</summary>
    private static bool Shows(WorkshopConnectionDomain domain, ConnectionSocket gives, ConnectionSocket takes)
    {
        var declared = DeclaredPhysics.Of(takes.Part.PartId);
        return domain switch
        {
            WorkshopConnectionDomain.Electrical => declared.Electrical?.SupplyGraph.Nodes.OfType<SupplyConsumerDescriptor>()
                .Any(consumer => consumer.Targets.OfType<SupplyDriveTarget>().Any()) == true,
            WorkshopConnectionDomain.Activation => declared.Signal?.Nodes.OfType<SignalIndicatorDescriptor>().Any() == true,
            WorkshopConnectionDomain.Mechanical => declared.Mechanical?.DrivenSurfaces.Count > 0,
            WorkshopConnectionDomain.Rope => (gives.Port?.AttachmentRole, takes.Port?.AttachmentRole) == (RopeAttachmentRole.Anchor, RopeAttachmentRole.Load),
            _ => throw new ArgumentOutOfRangeException(nameof(domain))
        };
    }

    /// <summary>Whether the part brings energy of its own, unlike one that is first turned, blown on or supplied.</summary>
    private static bool HasEnergy(WorkshopGenericInstance part) => DeclaredPhysics.Of(part.PartId).Electrical?.SupplyGraph.Nodes
        .OfType<SupplySourceDescriptor>().Any(source => source.Payment is not SupplySourceShaftDescriptor) == true;

    /// <summary>How many of its sockets take something, as the part is now.</summary>
    private static int OpenInputs(ElementPortCatalogue ports, WorkshopGenericInstance part) =>
        ports.Of(part.PartId).ToArray().Count(port => port.Direction == WorkshopPortDirection.Input && port.IsAvailable(part));

    /// <summary>Every two sockets of different parts of which the first can give to the second.</summary>
    private static IEnumerable<(ConnectionSocket Gives, ConnectionSocket Takes)> Pairs(IEnumerable<ConnectionSocket> sockets, WorkshopConnectionDomain domain)
    {
        var kind = sockets.Where(socket => socket.Port?.Domain == domain && socket.Usable).ToArray();
        return from gives in kind
               from takes in kind
               where gives.End.Part != takes.End.Part && ConnectionSocketRule.Refusal(gives, takes) is null
               select (gives, takes);
    }

    private static List<ConnectionSocket> SocketsOf(ElementPortCatalogue ports, IEnumerable<(PartId Part, bool Two)> parts)
    {
        var sockets = new List<ConnectionSocket>();
        ulong body = 0;
        foreach (var (part, two) in parts)
            for (var copy = 0; copy < (two ? 2 : 1); copy++)
            {
                body++;
                var placed = Placed(part, new(body), InstanceParameterCollection.Defaults(part));
                foreach (var port in ports.Of(part)) sockets.Add(new(SwitchedOn(placed, port), port));
            }
        return sockets;
    }

    private static ConnectionSocket[] SocketsAsPlaced(ElementPortCatalogue ports, PartId part, GpuBodyId body)
    {
        var placed = Placed(part, body, InstanceParameterCollection.Defaults(part));
        return [.. ports.Of(part).ToArray().Select(port => new ConnectionSocket(placed, port))];
    }

    /// <summary>The part with the setting that switches this socket on, whatever is set now: the player can set it.</summary>
    private static WorkshopGenericInstance SwitchedOn(WorkshopGenericInstance part, WorkshopPort port) => port.Availability is { } needed
        ? part with { Parameters = new(part.Parameters.Select(value => value.Key == needed.Parameter ? new(value.Key, needed.Option) : value)) } : part;

    private static WorkshopGenericInstance Placed(PartId part, GpuBodyId body, InstanceParameterCollection values) =>
        new(part, body, default, default, CanonicalRotation.Identity) { Parameters = values };
}
