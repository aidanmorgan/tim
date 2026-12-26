using Godot;

namespace CuriousContraptions.Tests;

/// <summary>The game has its own physics, in a worker. Godot's own must not run beside it: it would step an empty world 120 times a second,
/// and in the browser, where the engine has no threads, every step would take memory that is never given back.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class EnginePhysicsOffTests(NativeSceneFixture godot)
{
    [Fact]
    public void TheGameStartsWithoutGodotsPhysics()
    {
        Assert.NotNull(godot.Tree);
        // A physics engine that runs gives every new body an identity. The one that does nothing gives none.
        Assert.False(PhysicsServer3D.BodyCreate().IsValid);
        Assert.False(PhysicsServer2D.BodyCreate().IsValid);
    }

    [Fact]
    public void NoMachineIsLargeEnoughToBeCulledBySeveralThreads()
    {
        Assert.NotNull(godot.Tree);
        // One wound spring is drawn as 80 pieces, so a bench of 142 of them as about 11,000. A million is far beyond that.
        Assert.True(ProjectSettings.GetSetting("rendering/limits/spatial_indexer/threaded_cull_minimum_instances").AsInt32() >= 1_000_000);
    }
}
