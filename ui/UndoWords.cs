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
    public static string Of(WorkshopConstruction undone, WorkshopConstruction back, Func<PartId, string> title) =>
        $"Undone: {OfParts(undone.Instances, back.Instances, title) ?? OfConnections(undone, back, title)
            ?? (undone.Atmosphere != back.Atmosphere ? "atmosphere changed" : "the last change")}.";

    private static string? OfParts(WorkshopInstances undone, WorkshopInstances back, Func<PartId, string> title)
    {
        // A press places or removes one part. Only a level that starts again exchanges more of them.
        if (undone.Count(part => back.All(other => other.Id != part.Id)) + back.Count(part => undone.All(other => other.Id != part.Id)) > 1) return "Start again";
        if (undone.FirstOrDefault(part => back.All(other => other.Id != part.Id)) is { } placed) return $"{title(placed.PartId)} placed";
        if (back.FirstOrDefault(part => undone.All(other => other.Id != part.Id)) is { } removed) return $"{title(removed.PartId)} removed";
        if (undone.Zip(back).FirstOrDefault(pair => !pair.First.Equals(pair.Second)) is not ({ } after, { } before)) return null;
        var done = after.Cell != before.Cell || after.Local != before.Local ? "moved" : after.Rotation != before.Rotation ? "turned" : "changed";
        return $"{title(after.PartId)} {done}";
    }

    private static string? OfConnections(WorkshopConstruction undone, WorkshopConstruction back, Func<PartId, string> title)
    {
        string TitleOf(GpuBodyId id) => title(back.Instances.Single(part => part.Id == id).PartId);
        foreach (var made in undone.Connections)
            if (!back.Connections.Any(made.Joins)) return $"{TitleOf(made.Source)} connected to {TitleOf(made.Target)}";
        foreach (var dropped in back.Connections)
            if (!undone.Connections.Any(dropped.Joins)) return $"{TitleOf(dropped.Source)} disconnected from {TitleOf(dropped.Target)}";
        return null;
    }
}
