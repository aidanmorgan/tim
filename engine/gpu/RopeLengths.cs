using System;
using System.Linq;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>What an edit does to the ropes it touches (player-experience.md, "How long a strand is", rule 4). It asks for the machine before
/// and after, never for the kind of edit.</summary>
public static class RopeLengths
{
    /// <summary>A rope at most this much longer than its way in metres is as short as fits: half of the last digit that a player reads.</summary>
    private const float Unreadable = .005f;

    /// <summary>The machine after the edit with its ropes as long as they must be. A rope whose way did not change keeps its length, stored
    /// ones included. One that was as short as fits stays so, and so begins a new one. A longer one keeps its length, unless its way is now
    /// longer still: then it is exactly as long as its way, and <c>Grew</c> says so.</summary>
    public static (WorkshopConstruction Construction, bool Grew) Follow(ICoreGeometry geometry, WorkshopConstruction before, WorkshopConstruction after)
    {
        var earlier = Routes(before);
        var links = after.Connections.ToArray();
        var grew = false;
        foreach (var route in Routes(after))
        {
            var ways = RopeSections.AsShortAsFits(geometry, after.Instances, route);
            if (earlier.FirstOrDefault(rope => rope.Spans.SequenceEqual(route.Spans)) is { } same)
            {
                var was = RopeSections.AsShortAsFits(geometry, before.Instances, same);
                if (was.SequenceEqual(ways)) continue;
                if (route.MaximumLength > was.Sum() + Unreadable)
                {
                    if (route.MaximumLength >= ways.Sum()) continue;
                    grew = true;
                }
            }
            for (var leg = 0; leg < ways.Length; leg++)
                links[Array.IndexOf(links, route.Spans[leg])] = route.Spans[leg] with { RopeLength = ways[leg] };
        }
        return (after with { Connections = new(links) }, grew);
    }

    private static RopeTopology.Route[] Routes(WorkshopConstruction construction) => RopeTopology.Compile(construction.Connections, end =>
        DeclaredPorts.Current.Attachment(construction.Instances.Single(part => part.Id == end.Body).PartId, end.Socket));
}
