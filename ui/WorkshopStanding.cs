using System;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

// A part grows and shrinks around its own middle. What it stands on stays where it is, so the page moves the part up or down with its foot.
public partial class Workshop
{
    /// <summary><paramref name="changed"/> at the height where it stands on what <paramref name="placed"/> stood on. A part that was held in
    /// the air keeps its height, unless it has grown down into what is below it.</summary>
    private IWorkshopInstance StandAsBefore(IWorkshopInstance placed, IWorkshopInstance changed)
    {
        if (placed is not WorkshopGenericInstance before || changed is not WorkshopGenericInstance resized ||
            before.Parameters.Equals(resized.Parameters)) return changed;
        var (position, turn) = SnapSockets.Pose(before);
        var deeper = World.Placement.Footing(MoverOf(resized), turn) - World.Placement.Footing(MoverOf(before), turn);
        if (deeper == 0f) return resized;
        var (_, raised) = World.Placement.Held(World.Construction.Instances, MoverOf(before), position, turn);
        var stands = position.Y - raised + deeper;
        var (cell, local) = WorkshopInput.Position(raised > 0f ? MathF.Max(position.Y, stands) : stands);
        return resized with { Cell = resized.Cell with { Y = cell }, Local = resized.Local with { Y = local } };
    }

    private static SnapMover MoverOf(WorkshopGenericInstance part) => new(part.PartId, part.Id, part.Locked, part.Parameters);
}
