using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Godot;
using System;
using System.Linq;

namespace CuriousContraptions;

/// <summary>Capture the chosen part and compose the complete bench construction for submission.</summary>
public static class WorkshopBenchPlacement
{
    public static WorkshopConstruction Propose(MachineWorld world, PartId part, GpuBodyId body, Vector3 position, Quaternion rotation,
        Vector3? dimensions)
    {
        ArgumentNullException.ThrowIfNull(world);
        var proposed = world.Construction.WithInstance(world.Bundle, world.CaptureInstance(part, body, position, rotation, dimensions));
        proposed.Validate(world.Core.Supply, world.Bundle);
        return proposed;
    }

    public static string RefusalMessage(PlacementRefusal refusal) => refusal switch
    {
        PlacementRefusal.OutsideBench => "Placement rejected: the part would reach outside the bench there.",
        PlacementRefusal.SnapOutsideBench => "Placement rejected: joining the other part there would take this part outside the bench.",
        PlacementRefusal.RestOutsideBench => "Placement rejected: resting there would lift the part outside the bench.",
        PlacementRefusal.IntoPart => "Placement rejected: resting there would push the part into another part.",
        PlacementRefusal.NoRoom => "There is no room for this part here. Point at a free place, or move something first.",
        _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal, "Only a refused pose has a refusal message.")
    };

    /// <summary>The player's text for an edit refused because two bodies start inside each other: both parts by name, the edited one
    /// first. Null when <paramref name="refusal"/> names no such pair.</summary>
    public static string? OverlapMessage(MachineWorld world, WorkshopConstruction proposed, Exception refusal)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (refusal is not WorkshopEditRejectedException { InnerException: AdmissionRefusedException { Overlap: { } overlap } }) return null;
        var (edited, other) = (proposed.Instances.Single(part => part.Id == overlap.First), proposed.Instances.Single(part => part.Id == overlap.Second));
        if (world.Construction.Instances.Any(part => part.Equals(edited))) (edited, other) = (other, edited);
        string Title(IWorkshopInstance part) => world.Registry.Definitions[part.PartId].Title;
        return $"That does not fit: the {Title(edited)} would overlap {(edited.PartId == other.PartId ? "another" : "the")} {Title(other)}.";
    }
}
