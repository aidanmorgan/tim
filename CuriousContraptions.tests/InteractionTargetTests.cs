using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Abstractions.Signal;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;
using Xunit;

namespace CuriousContraptions.Tests;

public sealed class InteractionTargetTests
{
    private const int TicksPerSecond = 120;

    private static WorkshopConstruction Free(params IWorkshopInstance[] instances) =>
        new(new(2), WorkshopCadenceSettings.Default(), new(instances));

    private static byte[] AdmitScene(IPhysicsSceneDeclaration scene) =>
        PhysicsGpuAbi.Admission(scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));

    [Fact]
    public void MultipleEligibleBodies_PreservesExplicitTargetAcrossInstanceOrders_Workshop()
    {
        var ballA = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new GpuBodyId(10), -2, 4, 0, 0, 0, 0, 1);
        var ballB = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new GpuBodyId(20), 2, 4, 0, 0, 0, 0, 1);
        var selector = TargetSelector.Named("20");

        var order1 = new WorkshopInstances(ballA, ballB);
        var order2 = new WorkshopInstances(ballB, ballA);

        var resolved1 = WorkshopPhysicsCompiler.ResolveTarget(selector, default, order1);
        var resolved2 = WorkshopPhysicsCompiler.ResolveTarget(selector, default, order2);

        Assert.Equal(new BodyTargetSet(BodyTargetKind.NamedBody, new GpuBodyId(20)), resolved1);
        Assert.Equal(new BodyTargetSet(BodyTargetKind.NamedBody, new GpuBodyId(20)), resolved2);
    }

    [Theory]
    [InlineData("bumper_sidekick")]
    [InlineData("wall_and_bumper")]
    [InlineData("delayed_signal")]
    public void MultipleEligibleBodies_PreservesExplicitTargetAcrossInstanceOrders_AuthoredPuzzle(string lessonId)
    {
        var level = PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(lessonId), new(1), WorkshopCadenceSettings.Default(), new(1), new(.45f));
        var targetBody = level.Puzzle.InteractionTarget;
        Assert.NotEqual(default, targetBody);

        var ballA = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new GpuBodyId(100), -2, 4, 0, 0, 0, 0, 1);
        var ballB = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new GpuBodyId(200), 2, 4, 0, 0, 0, 0, 1);

        var order1 = new WorkshopInstances(level.Instances.Concat([ballA, ballB]).ToArray());
        var order2 = new WorkshopInstances(level.Instances.Concat([ballB, ballA]).ToArray());

        // Explicit target by ID follows the declaration regardless of instance order
        var explicitSelector = TargetSelector.Named("200");
        Assert.Equal(new BodyTargetSet(BodyTargetKind.NamedBody, new GpuBodyId(200)),
            WorkshopPhysicsCompiler.ResolveTarget(explicitSelector, level.Puzzle, order1));
        Assert.Equal(new BodyTargetSet(BodyTargetKind.NamedBody, new GpuBodyId(200)),
            WorkshopPhysicsCompiler.ResolveTarget(explicitSelector, level.Puzzle, order2));

        // The canonical symbolic target follows the declared interaction body regardless of instance order.
        var puzzleTargetSelector = TargetSelector.Named("interaction_target");
        Assert.Equal(new BodyTargetSet(BodyTargetKind.NamedBody, targetBody),
            WorkshopPhysicsCompiler.ResolveTarget(puzzleTargetSelector, level.Puzzle, order1));
        Assert.Equal(new BodyTargetSet(BodyTargetKind.NamedBody, targetBody),
            WorkshopPhysicsCompiler.ResolveTarget(puzzleTargetSelector, level.Puzzle, order2));
        var retired = Assert.Throws<WorkshopEditRejectedException>(() =>
            WorkshopPhysicsCompiler.ResolveTarget(TargetSelector.Named("puzzle_target"), level.Puzzle, order2));
        Assert.Equal((WorkshopEditRejection.PuzzleSettings, "Unknown named target 'puzzle_target'."), (retired.Reason, retired.Message));

        // Default AllDynamic compiles uniformly to AllDynamic in both Free Workshop and authored puzzles (Requirement D4)
        Assert.Equal(new BodyTargetSet(BodyTargetKind.AllDynamic, default),
            WorkshopPhysicsCompiler.ResolveTarget(TargetSelector.AllDynamic, default, order1));
        Assert.Equal(new BodyTargetSet(BodyTargetKind.AllDynamic, default),
            WorkshopPhysicsCompiler.ResolveTarget(TargetSelector.AllDynamic, level.Puzzle, order1));
        Assert.Equal(new BodyTargetSet(BodyTargetKind.AllDynamic, default),
            WorkshopPhysicsCompiler.ResolveTarget(TargetSelector.AllDynamic, level.Puzzle, order2));
    }

    /// <summary>A class selector compiles to the same class set with or without a puzzle, and that set admits the ball whose package
    /// declares the class.</summary>
    [Fact]
    public void ClassSelector_CompilesUniformlyToItsClassSet()
    {
        var ballA = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new GpuBodyId(10), -2, 4, 0, 0, 0, 0, 1);
        var instances = new WorkshopInstances(ballA);
        var puzzle = new WorkshopPuzzle(new("test"), WorkshopPlacementMode.Manual, new(1f), default, default, default, default, default, InteractionTarget: new GpuBodyId(10));
        var selector = TargetSelector.OfClasses(new TargetClassId("capture-payload"));

        var withoutPuzzle = WorkshopPhysicsCompiler.ResolveTarget(selector, default, instances);
        Assert.Equal(BodyTargetKind.Classes, withoutPuzzle.Kind);
        Assert.True(withoutPuzzle.Contains(ballA.Id, instances.Identities.BodyClasses(ballA.Id)));
        Assert.Equal(withoutPuzzle, WorkshopPhysicsCompiler.ResolveTarget(selector, puzzle, instances));
    }

    [Fact]
    public void ModifiedInteractionTarget_FailsPuzzleValidation()
    {
        var level = PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("bumper_sidekick"), new(1), WorkshopCadenceSettings.Default(), new(1), new(.45f));
        var tampered = level with { Puzzle = level.Puzzle with { InteractionTarget = new GpuBodyId(99999) } };

        var ex = Assert.Throws<WorkshopEditRejectedException>(() => tampered.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        Assert.Equal(WorkshopEditRejection.PuzzleSettings, ex.Reason);
        Assert.Contains("Authored interaction target changed", ex.Message);
    }

    [Fact]
    public void SaveLoadRoundtrip_PreservesInteractionTargetBitExact()
    {
        var level = PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("bumper_sidekick"), new(1), WorkshopCadenceSettings.Default(), new(1), new(.45f));
        Assert.NotEqual(default, level.Puzzle.InteractionTarget);

        var builder = new Google.FlatBuffers.FlatBufferBuilder(1024);
        builder.Finish(WorkshopAuthoringFlatBuffers.EncodeConstructionRecord(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, builder, level).Value);
        var bytes = builder.SizedByteArray();

        var decoded = WorkshopAuthoringFlatBuffers.DecodeConstructionRecord(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle,
            CuriousContraptions.Wire.ConstructionRecord.GetRootAsConstructionRecord(new Google.FlatBuffers.ByteBuffer(bytes)));

        Assert.Equal(level.Puzzle.InteractionTarget, decoded.Puzzle.InteractionTarget);
    }

    [Fact]
    public void NoPayloadMechanism_CompilesRowsInWorkshopAndAuthoredPuzzle()
    {
        var bumper = PlacedParts.Bumper(new(1), 0, 1, 0, 8f);
        var switchPart = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(2), 2, 1, 0, 0, 0, 0, 1);
        var wall = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), new(3), -2, 1, 0, 0, 0, 0, 1, WallFixture.Default);

        var workshopConstruction = Free(bumper, switchPart, wall);
        Assert.Null(Payloads.Find(workshopConstruction));
        var workshopScene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, workshopConstruction, new(1, 2));

        Assert.True(workshopScene.ContactWorks.Length > 0);
        Assert.True(workshopScene.Triggers.Length > 0);
        Assert.Equal(BodyTargetKind.AllDynamic, workshopScene.ContactWorks[0].Targets.Kind);
        Assert.Equal(BodyTargetKind.AllDynamic, workshopScene.Triggers[0].Targets.Kind);

        var dominoLevel = PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("domino_effect"), new(1), WorkshopCadenceSettings.Default(), new(1), new(.45f));
        var instancesWithoutPayload = new WorkshopInstances(bumper, switchPart, wall);
        Assert.Null(Payloads.Find(new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), instancesWithoutPayload)));

        var resolvedWork = WorkshopPhysicsCompiler.ResolveTarget(TargetSelector.AllDynamic, dominoLevel.Puzzle, instancesWithoutPayload);
        var resolvedTrigger = WorkshopPhysicsCompiler.ResolveTarget(TargetSelector.AllDynamic, dominoLevel.Puzzle, instancesWithoutPayload);

        Assert.Equal(BodyTargetKind.AllDynamic, resolvedWork.Kind);
        Assert.Equal(BodyTargetKind.AllDynamic, resolvedTrigger.Kind);
    }

    /// <summary>The shipped Bumper declaration with its one contact work aimed through its declared target selector.</summary>
    private static BundleEntry BumperTargeting(TargetSelector target)
    {
        var entry = DeclaredPhysics.Of(new PartId("bumper"));
        var work = Assert.Single(entry.Mechanical!.ContactWorks) with { Target = target };
        return entry with { Mechanical = entry.Mechanical with { ContactWorks = [work] } };
    }

    /// <summary>The shipped Switch declaration with its one signal contact aimed through its declared target selector.</summary>
    private static BundleEntry SwitchTargeting(TargetSelector target)
    {
        var entry = DeclaredPhysics.Of(new PartId("switch"));
        var contact = Assert.IsType<SignalContactDescriptor>(Assert.Single(entry.Signal!.Nodes));
        return entry with { Signal = entry.Signal with { Nodes = [contact with { Target = target }] } };
    }

    /// <summary>Compiles and admits the construction while the given declaration replaces its shipped entry.</summary>
    private static (IPhysicsSceneDeclaration Scene, byte[] World) CompileAndAdmit(WorkshopConstruction construction, BundleEntry declaration)
    {
        using var scope = DeclaredPhysics.Scoped([declaration]);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        return (scene, AdmitScene(scene));
    }

    [Fact]
    public void NonselectedBodyControl_OnlyTargetBodyTriggersWork()
    {
        var ball1 = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(1), 0, 4.5f, 0, 0, 0, 0, 1);
        var ball2 = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(2), 10, 10, 0, 0, 0, 0, 1);
        var bumper = PlacedParts.Bumper(new(3), 0, 3, 0, 8f);
        var construction = Free(ball1, ball2, bumper);

        // Case A (Non-selected target): Bumper targets Ball 2; Ball 1 hits Bumper -> no work
        var (nonTargetScene, nonTargetWorld) = CompileAndAdmit(construction, BumperTargeting(TargetSelector.Named("2")));
        Assert.Equal(new BodyTargetSet(BodyTargetKind.NamedBody, new GpuBodyId(2)), nonTargetScene.ContactWorks[0].Targets);

        var nonTargetLayout = PhysicsGpuAbi.Layout(nonTargetWorld);
        var nonTargetStore = nonTargetLayout.ContactWorkOffset(0);
        WorkshopPhysicsEngineTests.StepWorld(nonTargetWorld, 2 * TicksPerSecond, (tick, world, interactions) =>
        {
            var available = BinaryPrimitives.ReadSingleLittleEndian(world.AsSpan(nonTargetLayout.EnergyStoreOffset(0) + PhysicsGpuAbi.EnergyStoreBalanceOffset));
            // The default Bumper's whole preload, ½ · 1 kg · (8 m/s)² = 32 J (CAT-015 §8), never touched by a non-target.
            Assert.Equal(32f, available);
            var count = BinaryPrimitives.ReadUInt32LittleEndian(world.AsSpan(nonTargetStore + PhysicsGpuAbi.ContactWorkOccurrenceCountOffset));
            Assert.Equal(0u, count);
        });

        // Case B (Selected target): Bumper targets Ball 1; Ball 1 hits Bumper -> paid work debited
        var (targetScene, targetWorld) = CompileAndAdmit(construction, BumperTargeting(TargetSelector.Named("1")));
        Assert.Equal(new BodyTargetSet(BodyTargetKind.NamedBody, new GpuBodyId(1)), targetScene.ContactWorks[0].Targets);

        var targetLayout = PhysicsGpuAbi.Layout(targetWorld);
        var targetStore = targetLayout.ContactWorkOffset(0);
        var targetPaid = false;
        WorkshopPhysicsEngineTests.StepWorld(targetWorld, 2 * TicksPerSecond, (tick, world, interactions) =>
        {
            var count = BinaryPrimitives.ReadUInt32LittleEndian(world.AsSpan(targetStore + PhysicsGpuAbi.ContactWorkOccurrenceCountOffset));
            if (count > 0) targetPaid = true;
        });
        Assert.True(targetPaid, "the target ball reaches the Bumper and triggers paid work");
        var finalAvailable = BinaryPrimitives.ReadSingleLittleEndian(targetWorld.AsSpan(targetLayout.EnergyStoreOffset(0) + PhysicsGpuAbi.EnergyStoreBalanceOffset));
        Assert.True(finalAvailable < 32f);
    }

    [Fact]
    public void NonselectedBodyControl_OnlyTargetBodyActivatesSwitch()
    {
        var ball1 = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(1), 0, 3f, 0, 0, 0, 0, 1);
        var ball2 = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(2), 10, 10, 0, 0, 0, 0, 1);
        var switchPart = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(3), 0, 1, 0, 0, 0, 0, 1);
        var construction = Free(ball1, ball2, switchPart);

        // Case A (Non-selected target): Switch targets Ball 2; Ball 1 hits Switch -> no activation
        var (nonTargetScene, nonTargetWorld) = CompileAndAdmit(construction, SwitchTargeting(TargetSelector.Named("2")));
        Assert.Equal(new BodyTargetSet(BodyTargetKind.NamedBody, new GpuBodyId(2)), nonTargetScene.Triggers[0].Targets);

        var nonTargetLayout = PhysicsGpuAbi.Layout(nonTargetWorld);
        var nonTargetTriggerOffset = nonTargetLayout.TriggerOffset(0);
        WorkshopPhysicsEngineTests.StepWorld(nonTargetWorld, 2 * TicksPerSecond, (tick, world, interactions) =>
        {
            var count = BinaryPrimitives.ReadUInt32LittleEndian(world.AsSpan(nonTargetTriggerOffset + PhysicsGpuAbi.TriggerCountOffset));
            Assert.Equal(0u, count);
        });

        // Case B (Selected target): Switch targets Ball 1; Ball 1 hits Switch -> activation fires
        var (targetScene, targetWorld) = CompileAndAdmit(construction, SwitchTargeting(TargetSelector.Named("1")));
        Assert.Equal(new BodyTargetSet(BodyTargetKind.NamedBody, new GpuBodyId(1)), targetScene.Triggers[0].Targets);

        var targetLayout = PhysicsGpuAbi.Layout(targetWorld);
        var targetTriggerOffset = targetLayout.TriggerOffset(0);
        var targetFired = false;
        WorkshopPhysicsEngineTests.StepWorld(targetWorld, 2 * TicksPerSecond, (tick, world, interactions) =>
        {
            var count = BinaryPrimitives.ReadUInt32LittleEndian(world.AsSpan(targetTriggerOffset + PhysicsGpuAbi.TriggerCountOffset));
            if (count > 0) targetFired = true;
        });
        Assert.True(targetFired, "the target ball reaches the Switch and triggers activation");
    }

    [Fact]
    public async Task ZeroMatches_DynamicTargetWithZeroDynamicBodiesCompilesAndRuns()
    {
        var bumper = PlacedParts.Bumper(new(1), 0, 3, 0, 8f);
        var switchPart = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("switch"), new(2), 2, 1, 0, 0, 0, 0, 1);
        var wall = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), new(3), 0, 1, 0, 0, 0, 0, 1, WallFixture.Default);

        var construction = Free(bumper, switchPart, wall);
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));

        Assert.Single(scene.ContactWorks.ToArray());
        Assert.Single(scene.Triggers.ToArray());
        Assert.Equal(BodyTargetKind.AllDynamic, scene.ContactWorks[0].Targets.Kind);
        Assert.Equal(BodyTargetKind.AllDynamic, scene.Triggers[0].Targets.Kind);

        var (reads, ledgers) = await WorkshopIntegrationHarness.ObserveAccounting(construction, 60);
        Assert.All(reads, read =>
        {
            Assert.Equal(32f, read.EnergyStores[0].Energy.Value); // the whole 32 J preload (CAT-015 §8)
            for (var i = 0; i < read.Activations.Count; i++)
                Assert.Equal(ActivationPhase.Clear, read.Activations[i].Phase);
        });
        Assert.All(ledgers, ledger => Assert.Equal(0, ledger.OccurrenceCount));
    }

    [Fact]
    public void UnknownNamedTarget_Refusals()
    {
        var ball = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(1), 0, 2, 0, 0, 0, 0, 1);
        var instances = new WorkshopInstances(ball);

        Assert.Throws<ArgumentException>(() => TargetSelector.Named(""));
        Assert.Throws<ArgumentException>(() => TargetSelector.Named("   "));

        var exWorkshop = Assert.Throws<WorkshopEditRejectedException>(() =>
            WorkshopPhysicsCompiler.ResolveNamedTarget("99999", default, instances));
        Assert.Equal(WorkshopEditRejection.PuzzleSettings, exWorkshop.Reason);

        var level = PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("bumper_sidekick"), new(1), WorkshopCadenceSettings.Default(), new(1), new(.45f));
        var exAuthored = Assert.Throws<WorkshopEditRejectedException>(() =>
            WorkshopPhysicsCompiler.ResolveNamedTarget("nonexistent_slot", level.Puzzle, level.Instances));
        Assert.Equal(WorkshopEditRejection.PuzzleSettings, exAuthored.Reason);

        var invalidJson = """
        [
          {
            "id": "bad_target_puzzle",
            "title": "Bad Target",
            "order": 1,
            "goal": { "kind": "captured", "source": "fixture_1", "target": "fixture_2" },
            "interaction_target": "nonexistent_fixture",
            "inventory": [{ "part": "ball", "count": 1 }],
            "placements": [
              { "slot": "fixture_1", "instance": { "part": "ball", "cell": [0, 0, 0], "rotation": [0, 0, 0, 1] } },
              { "slot": "fixture_2", "instance": { "part": "basket", "cell": [0, 0, 0], "rotation": [0, 0, 0, 1] } }
            ],
            "solution": []
          }
        ]
        """;
        Assert.Throws<InvalidDataException>(() => PuzzleContentReader.ReadIndex(invalidJson));
    }
}
