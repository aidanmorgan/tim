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

    /// <summary>The supply of every supply node that the network's clocks and edge nodes watch, all powered or all dead.</summary>
    internal static SupplyOutputRead Supply(IActivationProgram network, bool powered) =>
        new([.. network.Nodes.ToArray().Select(node => node.Supply).Where(id => id.Value != 0).Distinct()
            .Select(id => new SupplyOutput(id, powered, powered))]);

    /// <summary>The scheduled stage of a tick whose predecessor broke nothing.</summary>
    internal static IActivationSchedule AdvanceScheduled(this IActivationProgram network, ActivationCheckpoint committed,
        SimulationTick boundary, IPhysicsSceneDeclaration scene) => network.AdvanceScheduled(committed, boundary, scene, []);

    /// <summary>One whole tick. <paramref name="integrity"/> holds the occurrences the previous tick committed.</summary>
    internal static ActivationCheckpoint Advance(IActivationProgram network, IPhysicsSceneDeclaration scene,
        ActivationCheckpoint committed,
        ReadOnlySpan<ContactTriggerRead> events, SimulationTick boundary, ReadOnlySpan<OrientationSensorRead> orientations,
        ReadOnlySpan<PassageSensorRead> passages = default, SupplyOutputRead supply = default,
        ReadOnlySpan<ObservationRead> observations = default, ReadOnlySpan<IntegrityOccurrenceRead> integrity = default)
    {
        var scheduled = network.AdvanceScheduled(committed, boundary, scene, integrity);
        return network.ConsumeScheduled(scheduled, events, boundary, orientations, passages, supply, observations);
    }
}
