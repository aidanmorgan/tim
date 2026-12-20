using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

internal static class ActivationTestTicks
{
    internal static IPhysicsSceneDeclaration EmptyScene { get; } =
        CompiledSceneFixture.Compile(new(new(1), WorkshopCadenceSettings.Default(), WorkshopInstances.Empty)).Physics;

    internal static IPhysicsSceneDeclaration ContactScene(params GpuBodyId[] owners)
    {
        IWorkshopInstance Part(string id, GpuBodyId body, float x) =>
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new(id), body, x, 3, 0, 0, 0, 0, 1);
        var parts = owners.Select((owner, index) => Part("switch", owner, index * 4f)).Append(Part("ball", new(99), -4f)).ToArray();
        return CompiledSceneFixture.Compile(new(new(1), WorkshopCadenceSettings.Default(), new(parts))).Physics;
    }

    internal static GpuContactTriggerId ContactId(IPhysicsSceneDeclaration scene, GpuBodyId owner) =>
        Assert.Single(scene.Triggers.ToArray(), trigger => trigger.Owner == owner).Id;

    internal static ContactTriggerRead Hit(IPhysicsSceneDeclaration scene, GpuBodyId owner, uint ordinal) =>
        new(ContactId(scene, owner), owner, new(99), 1,
            scene.Colliders.ToArray().First(row => row.Body == owner).Id, ordinal, 0, new(2));

    internal static ActivationCheckpoint Advance(IActivationProgram network, IPhysicsSceneDeclaration scene,
        ActivationCheckpoint committed,
        ReadOnlySpan<ContactTriggerRead> events, SimulationTick boundary, ReadOnlySpan<OrientationSensorRead> orientations,
        ReadOnlySpan<PassageSensorRead> passages = default, SupplyOutputRead supply = default,
        ReadOnlySpan<ContactLoadSensorRead> contactLoads = default, ReadOnlySpan<IntegrityOccurrenceRead> integrity = default)
    {
        var scheduled = network.AdvanceScheduled(committed, boundary, scene);
        return network.ConsumeScheduled(scheduled, events, boundary, orientations, passages, supply, contactLoads, integrity);
    }
}
