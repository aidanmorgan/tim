using System;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>What Undo has taken back, in the player's words (player-experience.md, rule 2.7). It is read from the two machines, so every
/// change has its words without saying them itself.</summary>
internal static class UndoWords
{
    /// <param name="undone">The machine with the change.</param>
    /// <param name="back">The machine before the change, which is on the bench again.</param>
    /// <param name="title">The name of a part.</param>
    /// <param name="sockets">The names of the ends of a connection between two parts of that machine.</param>
    /// <param name="strandOf">The whole strand with this connection on one of these machines. A rope is laid and taken away with all its legs.</param>
    public static string Of(WorkshopConstruction undone, WorkshopConstruction back, Func<PartId, string> title, SocketWords sockets,
        Func<WorkshopConnection, WorkshopConstruction, Workshop.ChosenStrand> strandOf) =>
        $"Undone: {OfParts(undone.Instances, back.Instances, title) ?? OfConnections(undone, back, sockets, strandOf)
            ?? (undone.Atmosphere != back.Atmosphere ? "atmosphere changed" : "the last change")}.";

    private static string? OfParts(WorkshopInstances undone, WorkshopInstances back, Func<PartId, string> title)
    {
        if (undone.FirstOrDefault(part => back.All(other => other.Id != part.Id)) is { } placed) return $"{title(placed.PartId)} placed";
        if (back.FirstOrDefault(part => undone.All(other => other.Id != part.Id)) is { } removed) return $"{title(removed.PartId)} removed";
        if (undone.Zip(back).FirstOrDefault(pair => !pair.First.Equals(pair.Second)) is not ({ } after, { } before)) return null;
        // A part that stands on the bench gets another place with another size, so the settings come first.
        var set = after is WorkshopGenericInstance now && before is WorkshopGenericInstance was && !now.Parameters.Equals(was.Parameters);
        var done = set ? "changed" : after.Cell != before.Cell || after.Local != before.Local ? "moved" : after.Rotation != before.Rotation ? "turned" : "changed";
        return $"{title(after.PartId)} {done}";
    }

    private static string? OfConnections(WorkshopConstruction undone, WorkshopConstruction back, SocketWords sockets,
        Func<WorkshopConnection, WorkshopConstruction, Workshop.ChosenStrand> strandOf)
    {
        var made = undone.Connections.Where(link => !back.Connections.Any(link.Joins)).ToArray();
        if (made.Length > 0)
        {
            var strands = made.Select(link => strandOf(link, undone)).Distinct().ToArray();
            if (strands.Length > 1) return $"{strands.Length} {ConnectionKinds.Of(made[0].Domain).Strand}s connected"; // Only ropes are laid in a row.
            // A rope that was there already and only went on is named by what it got.
            return sockets.WasConnected(strands[0].Legs.Length == made.Length ? strands[0].Whole : made[0]);
        }
        foreach (var dropped in back.Connections)
            if (!undone.Connections.Any(dropped.Joins)) return sockets.WasDisconnected(strandOf(dropped, back).Whole);
        return null;
    }
}
