using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>Which ends of a rope fall when the Run starts, from the compiled scene. An end falls if the part that it is tied to is not fixed
/// and weighs more than the air lifts (<see cref="FallingEnds.Falls"/>). A rope with an open end holds nothing, so none of its ends counts.</summary>
internal static class RopeEnds
{
    public static FallingEnds Of(IPhysicsSceneDeclaration scene, TensileSpanDeclaration first, TensileSpanDeclaration last) =>
        first.Complete ? new(Falls(scene, first.BodyA), Falls(scene, last.BodyB)) : default;

    private static bool Falls(IPhysicsSceneDeclaration scene, GpuBodyId tied)
    {
        var bodies = scene.Bodies;
        var owner = bodies[scene.Layout.GetBodySlot(bodies[scene.Layout.GetBodySlot(tied)].Owner)];
        if (owner.Motion != RigidMotionKind.Dynamic) return false;
        var lift = 0f;
        foreach (var load in scene.AmbientLoads) if (load.Body == owner.Id) lift += load.Acceleration.Y;
        return FallingEnds.Falls(owner.Gravity.Y, lift);
    }
}
