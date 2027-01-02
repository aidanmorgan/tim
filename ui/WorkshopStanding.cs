using System;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

// A part grows and shrinks around its own middle. What it stands on stays where it is, so the page moves the part up or down with its foot.
public partial class Workshop
{
    /// <summary><paramref name="changed"/> at the height where it stands on what <paramref name="placed"/> stood on. A part that was held in
    /// the air keeps its height, unless it has grown down into what is below it.</summary>
    private WorkshopGenericInstance StandAsBefore(WorkshopGenericInstance placed, WorkshopGenericInstance changed)
    {
        if (placed.Parameters.Equals(changed.Parameters)) return changed;
        var (position, turn) = SnapSockets.Pose(placed);
        var deeper = World.Placement.Footing(MoverOf(changed), turn) - World.Placement.Footing(MoverOf(placed), turn);
        if (deeper == 0f) return changed;
        var (_, raised) = World.Placement.Held(World.Construction.Instances, MoverOf(placed), position, turn);
        var stands = position.Y - raised + deeper;
        var (cell, local) = WorkshopInput.Position(raised > 0f ? MathF.Max(position.Y, stands) : stands);
        return changed with { Cell = changed.Cell with { Y = cell }, Local = changed.Local with { Y = local } };
    }

    private static SnapMover MoverOf(WorkshopGenericInstance part) => new(part.PartId, part.Id, part.Locked, part.Parameters);
}
