using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>Passage scenes stepped by the production engine. A compiled construction keeps every authored row (the passage apertures,
/// colliders, materials and mass); one dynamic body is launched: placed at a position, given a velocity, and made weightless and
/// drag-free, so its path is the straight line the scene sets up. Initial pose and velocity are typed declaration inputs.</summary>
internal static class PassageWorlds
{
    /// <summary>The compiled scene with <paramref name="body"/> at <paramref name="position"/> moving at <paramref name="velocity"/>;
    /// <paramref name="apertures"/> replaces the compiled apertures when given, and <paramref name="frameColliders"/> false removes
    /// the colliders of every aperture's frame body (an aperture law case where a collar would deflect the body).</summary>
    public static LawWorld Launched(IPhysicsSceneDeclaration compiled, GpuBodyId body, Vector3 position, Vector3 velocity,
        SimulationCadence cadence = SimulationCadence.Hz120, PassageSensorDeclaration[]? apertures = null, bool frameColliders = true) =>
        Launched(compiled, [(body, position, velocity)], cadence, apertures, frameColliders);

    /// <summary>The compiled scene with each listed body launched.</summary>
    public static LawWorld Launched(IPhysicsSceneDeclaration compiled, (GpuBodyId Body, Vector3 Position, Vector3 Velocity)[] launches,
        SimulationCadence cadence = SimulationCadence.Hz120, PassageSensorDeclaration[]? apertures = null, bool frameColliders = true)
    {
        RigidBodyDeclaration Launch(RigidBodyDeclaration row)
        {
            if (!launches.Any(launch => launch.Body == row.Id)) return row;
            var (_, position, velocity) = launches.Single(launch => launch.Body == row.Id);
            var x = WorkshopInput.Position(position.X); var y = WorkshopInput.Position(position.Y); var z = WorkshopInput.Position(position.Z);
            return row with
            {
                Cell = new(x.Cell, y.Cell, z.Cell), Local = new(x.Local, y.Local, z.Local),
                Velocity = new(velocity.X, velocity.Y, velocity.Z), Gravity = default, LinearDrag = new(0f)
            };
        }
        var bodies = compiled.Bodies.ToArray().Select(Launch).ToArray();
        var passages = apertures ?? compiled.PassageSensors.ToArray();
        var frames = passages.Select(aperture => aperture.Frame).ToHashSet();
        var colliders = compiled.Colliders.ToArray().Where(row => frameColliders || !frames.Contains(row.Body)).ToArray();
        var scene = new PhysicsSceneDeclaration(compiled.Document, compiled.NextIdentity, bodies, colliders, compiled.Materials,
            compiled.Sensors, compiled.Guides, ambientLoads: compiled.AmbientLoads, passageSensors: passages,
            targetClassCount: compiled.TargetClassCount);
        return new(scene, PhysicsGpuAbi.Admission(scene, new(1), new(cadence, PhysicalStepProfile.Canonical480Hz, new(1))), cadence);
    }

    /// <summary>Every passage occurrence the Run publishes over <paramref name="ticks"/>, in commit order, and its last state.</summary>
    public static (List<PassageSensorRead> Fired, LawState End) Run(LawWorld world, int ticks)
    {
        var fired = new List<PassageSensorRead>();
        var end = world.Step(ticks, (_, state) => fired.AddRange(state.Interactions.Passages.Fired));
        return (fired, end);
    }
}
