using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>Whether the two ends of a rope are loads that will hang from it. An end is a load if the part that it is tied to is not fixed and
/// weighs more than the air lifts (<see cref="RopeLoad"/>). The start of a Run asks it here of the compiled scene.</summary>
internal static class RopeEnds
{
    public static RopeLoads Of(IPhysicsSceneDeclaration scene, TensileSpanDeclaration first, TensileSpanDeclaration last) =>
        first.Complete && Falls(scene, first.BodyA) && Falls(scene, last.BodyB) ? RopeLoads.Hang : RopeLoads.Held;

    private static bool Falls(IPhysicsSceneDeclaration scene, GpuBodyId tied)
    {
        var bodies = scene.Bodies;
        var owner = bodies[scene.Layout.GetBodySlot(bodies[scene.Layout.GetBodySlot(tied)].Owner)];
        if (owner.Motion != RigidMotionKind.Dynamic) return false;
        var lift = 0f;
        foreach (var load in scene.AmbientLoads) if (load.Body == owner.Id) lift += load.Acceleration.Y;
        return RopeLoad.Falls(owner.Gravity.Y, lift);
    }
}
