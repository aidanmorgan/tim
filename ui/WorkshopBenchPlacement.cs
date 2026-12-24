using CuriousContraptions.Gpu;
using Godot;
using System;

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
        _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal, "Only a refused pose has a refusal message.")
    };
}
