using System;
using System.Linq;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>What an edit does to the ropes it touches (player-experience.md, "How long a strand is", rules 4, 5 and 8). It asks for the machine before
/// and after, never for the kind of edit.</summary>
public static class RopeLengths
{
    /// <summary>A rope at most this much longer than its way in metres is as short as fits: half of the last digit that a player reads.</summary>
    private const float Unreadable = .005f;

    /// <summary>The machine after the edit with its ropes as long as they must be. A rope with the same legs and the same way keeps its length,
    /// stored ones included. In every other rope a leg of a rope that was longer than its way keeps its length, and each other leg, a new one
    /// too, is as short as fits. If the legs together are then shorter than their way, the rope is exactly as long as its way, and
    /// <c>Grew</c> says so.</summary>
    public static (WorkshopConstruction Construction, bool Grew) Follow(ICoreGeometry geometry, WorkshopConstruction before, WorkshopConstruction after)
    {
        var earlier = Routes(before).Select(rope => (Rope: rope, Ways: RopeSections.AsShortAsFits(geometry, before.Instances, rope))).ToArray();
        var loose = earlier.Where(was => was.Rope.MaximumLength > was.Ways.Sum() + Unreadable).SelectMany(was => was.Rope.Spans).ToHashSet();
        var links = after.Connections.ToArray();
        var grew = false;
        foreach (var route in Routes(after))
        {
            var ways = RopeSections.AsShortAsFits(geometry, after.Instances, route);
            if (earlier.Any(was => was.Rope.Spans.SequenceEqual(route.Spans) && was.Ways.SequenceEqual(ways))) continue;
            var lengths = route.Spans.Select((leg, at) => loose.Contains(leg) ? leg.RopeLength!.Value : ways[at]).ToArray();
            if (lengths.Sum() < ways.Sum()) (lengths, grew) = (ways, true);
            for (var leg = 0; leg < lengths.Length; leg++)
                links[Array.IndexOf(links, route.Spans[leg])] = route.Spans[leg] with { RopeLength = lengths[leg] };
        }
        return (after with { Connections = new(links) }, grew);
    }

    private static RopeTopology.Route[] Routes(WorkshopConstruction construction) => RopeTopology.Compile(construction.Connections, end =>
        DeclaredPorts.Current.Attachment(construction.Instances.Single(part => part.Id == end.Body).PartId, end.Socket));
}
