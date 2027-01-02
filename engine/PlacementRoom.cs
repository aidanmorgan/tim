using System;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions;

// What becomes of a part that is changed where it stands: whether it stays on the bench, and what it then reaches into.
public sealed partial class PlacementPose
{
    /// <summary>Whether a changed part passes no side of the bench further than it did before. A part that hangs over the edge already may
    /// therefore still be changed, as long as it hangs over no further.</summary>
    public bool KeepsToBench(IWorkshopInstance before, IWorkshopInstance after)
    {
        if (PastBench(after) is not { } now) return true;
        var was = PastBench(before) ?? (Vector3.Zero, Vector3.Zero);
        return NoFurther(was.Below, now.Below) && NoFurther(was.Beyond, now.Beyond);

        bool NoFurther(Vector3 then, Vector3 here) => Allowed(then.X, here.X) && Allowed(then.Y, here.Y) && Allowed(then.Z, here.Z);
        bool Allowed(float then, float here) => here <= MathF.Max(0f, then) + ContactSlop;
    }

    /// <summary>The placed parts that a changed part lies in, beyond the slop of a mere touch. None when it takes the room that it took
    /// before. A part that it is joined to at a snap socket does not count: the two are meant to fit into each other there.</summary>
    public GpuBodyId[] Inside(IReadOnlyDictionary<PartId, PartDefinition> definitions, IReadOnlyList<IWorkshopInstance> placed,
        IWorkshopInstance before, IWorkshopInstance after)
    {
        ArgumentNullException.ThrowIfNull(placed);
        var shapes = ShapesOf(after);
        if (Extent(shapes) == Extent(ShapesOf(before))) return [];
        return [.. OnBench(placed, after.Id).Shapes.GroupBy(shape => shape.Owner)
            .Where(other => Taken(shapes, Vector3.Zero, [.. other], ContactSlop)).Select(other => other.Key)
            .Where(other => !SnapSockets.AreJoined(definitions, after, placed.Single(instance => instance.Id == other)))];
    }

    /// <summary>How far a part reaches past the sides of the bench, or null when it has no shape.</summary>
    private (Vector3 Below, Vector3 Beyond)? PastBench(IWorkshopInstance part)
    {
        if (ShapesOf(part) is not { Length: > 0 } shapes) return null;
        var (min, max) = Extent(shapes);
        return PastBench(min, max);
    }

    private Posed[] ShapesOf(IWorkshopInstance part)
    {
        if (!DeclaredPhysics.Contains(part.PartId)) return [];
        var (position, turn) = SnapSockets.Pose(part);
        return PoseBodies(DeclaredPhysics.Of(part.PartId), DeclaredPhysics.Parameters(part), position, turn);
    }
}
