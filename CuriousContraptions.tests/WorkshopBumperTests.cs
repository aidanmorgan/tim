using System.Buffers.Binary;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

public sealed class WorkshopBumperTests
{

    [Theory]
    [InlineData("bumper_depth", "bumper_depth")]
    [InlineData("wall_and_bumper", "wall_and_bumper")]
    public void AdvancedLessonsPreserveSourceFixturesProfilesInventoryAndSave(
        string lessonId, string sourceId)
    {
        var lesson = new PuzzleId(lessonId);
        using var source = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(
            twodog.Engine.ResolveProjectDir(), "content/puzzles.json")));
        var level = source.RootElement.EnumerateArray().Single(value => value.GetProperty("id").GetString() == sourceId);
        var construction = PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, lesson, new(1), WorkshopCadenceSettings.Default(), new(1), new(0f));
        Assert.Equal(WorkshopGoalKind.Captured, construction.Puzzle.Goal.Kind);
        Assert.Equal(new GpuBodyId(1), construction.Puzzle.Goal.Body);
        Assert.Equal(new GpuBodyId(2), construction.Puzzle.Goal.Target);
        var fixtures = level.GetProperty("placements").EnumerateArray().Select(row => row.GetProperty("instance")).ToArray();
        AuthoredContentAssertions.Placement(fixtures[0], Payloads.First(construction));
        AuthoredContentAssertions.Placement(fixtures[1], ((WorkshopGenericInstance)construction.Instances.Single(instance => instance.PartId == new PartId("basket"))));
        Assert.True(Payloads.First(construction).Locked && ((WorkshopGenericInstance)construction.Instances.Single(instance => instance.PartId == new PartId("basket"))).Locked);
        AuthoredContentAssertions.Profile(fixtures[0].GetProperty("assistance"), construction.Puzzle.PrimaryAssistance);
        AuthoredContentAssertions.Profile(fixtures[1].GetProperty("assistance"), construction.Puzzle.TargetAssistance);
        var solution = level.GetProperty("solution").EnumerateArray().Select(row => row.GetProperty("instance")).ToArray();
        AuthoredContentAssertions.Profile(solution.Single(value => value.GetProperty("part").GetString() == "bumper").GetProperty("assistance"),
            construction.Puzzle.PlacementAssistance);
        var inventory = WorkshopInventoryPolicy.Authored(construction.Puzzle);
        Assert.Equal(PartAllowance.Counted(1), inventory[new PartId("bumper")]);
        var bumper = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("bumper"), new(3), 0, 1.5f, 0, 0, 0, 0, 1);
        var placed = construction.WithInstance(RuntimeTestServices.Bundle, bumper);
        var wall = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("wall"), new(4), -1, 4, 0, 0, 0, 0, 1, WallFixture.Values(.4f, 6, 1.5f));
        if (lesson == new PuzzleId("wall_and_bumper"))
        {
            Assert.Equal(2, inventory.Count);
            Assert.Equal(PartAllowance.Counted(1), inventory[new PartId("wall")]);
            Assert.Equal(1, level.GetProperty("inventory").EnumerateArray().Single(row => row.GetProperty("part").GetString() == "wall").GetProperty("count").GetInt32());
            AuthoredContentAssertions.Profile(solution.Single(value => value.GetProperty("part").GetString() == "wall").GetProperty("assistance"),
                construction.Puzzle.SecondaryAssistance);
            placed = placed.WithInstance(RuntimeTestServices.Bundle, wall);
            EditRefusal.Is(WorkshopEditRejection.InventoryExceeded, () => placed.WithInstance(RuntimeTestServices.Bundle, wall with { Id = new(5) }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        }
        else
        {
            Assert.Single(inventory);
            Assert.Equal(default, construction.Puzzle.SecondaryAssistance);
            EditRefusal.Is(WorkshopEditRejection.InventoryUnsupported, () => placed.WithInstance(RuntimeTestServices.Bundle, wall).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        }
        placed.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);
        EditRefusal.Is(WorkshopEditRejection.InventoryExceeded, () => placed.WithInstance(RuntimeTestServices.Bundle, bumper with { Id = new(5) }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        EditRefusal.Is(WorkshopEditRejection.InventoryUnsupported, () => placed.WithInstance(RuntimeTestServices.Bundle, bumper with { Locked = true }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        EditRefusal.Is(WorkshopEditRejection.FixedPart, () => placed.WithInstance(RuntimeTestServices.Bundle, Payloads.First(construction) with { Locked = false }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        EditRefusal.Is(WorkshopEditRejection.PuzzleSettings, () => (placed with { Puzzle = placed.Puzzle with { Inventory = new(placed.Puzzle.Inventory.Select(row => row with { Count = row.Count + 1 })) } }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        EditRefusal.Is(WorkshopEditRejection.PuzzleSettings, () => (placed with { Puzzle = placed.Puzzle with { PlacementAssistance = PuzzleCatalogue.Definition(new("first_principles")).Placement } }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        foreach (var precision in new float[] { 0f, .45f, 1f })
        {
            var next = PuzzleCatalogue.WithPrecision(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, placed, new(precision));
            var expected = precision == 0f ? (.3,3,.15,12) : precision == 1f ? (.02,1.5,.35,0) : (.174,2.325,.24,6.6);
            Assert.Equal((float)expected.Item1,((WorkshopGenericInstance)next.Instances.Single(instance => instance.PartId == new PartId("basket"))).Parameters[new("capture_margin")]);
            Assert.Equal((float)expected.Item2,((WorkshopGenericInstance)next.Instances.Single(instance => instance.PartId == new PartId("basket"))).Parameters[new("capture_speed_limit")]);
            Assert.Equal((float)expected.Item3,((WorkshopGenericInstance)next.Instances.Single(instance => instance.PartId == new PartId("basket"))).Parameters[new("capture_dwell")]);
            Assert.Equal((float)expected.Item4,((WorkshopGenericInstance)next.Instances.Single(instance => instance.PartId == new PartId("basket"))).Parameters[new("force_maximum_acceleration")]);
            var save = new WorkshopSavedConstruction(next, new(6));
            var bytes = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, save);
            Assert.Equal(save, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,bytes));
            Assert.Equal(bumper, next.Instances.Single(value => value.Id == bumper.Id));
            Assert.Single(WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, next, new(1, 2)).ContactWorks.ToArray());
        }
    }


    [Theory]
    [InlineData("bumper_depth")]
    [InlineData("wall_and_bumper")]
    public void AdvancedLessonSaveAndCommandRejectMalformedIdentityProfileAndInventory(string lessonId)
    {
        var lesson = new PuzzleId(lessonId);
        var construction = PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, lesson, new(1), WorkshopCadenceSettings.Default(), new(1), new(.45f));
        var saved = new WorkshopSavedConstruction(construction,new(3));
        var original = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved);
        var command = new WorkshopCommand(new(1),WorkshopCommandKind.Construct,new(1),new(1),CompiledSceneFixture.Compile(construction),
            Session:new(1,2),Cadence:new(1),Projection:new(1));
        var wire = WorkshopWireFlatBuffers.EncodeCommand(command);
        var malformedPuzzles = new[]
        {
            construction.Puzzle! with { Id = new PuzzleId("unknown") },
            construction.Puzzle! with { Inventory = new(construction.Puzzle.Inventory.Select(row => row with { Count = row.Count + 1 })) },
            construction.Puzzle! with { Precision = new(float.NaN) },
            construction.Puzzle! with { PlacementAssistance = PuzzleCatalogue.Definition(new("first_principles")).Placement }
        };

        foreach (var badPuzzle in malformedPuzzles)
        {
            var badConstruction = construction with { Puzzle = badPuzzle };
            var builder = new Google.FlatBuffers.FlatBufferBuilder(512);
            var crOffset = SaveFixture.Record(builder, badConstruction);
            var badSave = SaveFixture.Finish(builder, crOffset, 3);
            // Extensible unknown identities use the authored puzzle refusal; nonfinite precision is a structural refusal.
            if (float.IsNaN(badPuzzle.Precision.Value)) SaveFixture.Refused(WorkshopSaveRejection.NonFinite, () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,badSave));
            else EditRefusal.Is(WorkshopEditRejection.PuzzleSettings, () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,badSave));


            // The wire encoder validates the construction it carries: a puzzle rule's typed refusal, or for a
            // non-finite precision the structural bound (an argument guard).
            var refused = Assert.ThrowsAny<ArgumentException>(() => CompiledSceneFixture.Compile(badConstruction));
            Assert.Equal(float.IsNaN(badPuzzle.Precision.Value) ? typeof(ArgumentException) : typeof(WorkshopEditRejectedException), refused.GetType());
        }
        Assert.Equal(saved, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,original));
        var decoded = WorkshopWireFlatBuffers.DecodeCommand(wire);
        Assert.Equal(command with { Scene = null }, decoded with { Scene = null });
        Assert.Equal(command.Scene!.Identity, decoded.Scene!.Identity);
        Assert.Equal(command.Scene.Physics.Bodies.ToArray(), decoded.Scene.Physics.Bodies.ToArray());
        Assert.Equal(command.Scene.Owners.ToArray(), decoded.Scene.Owners.ToArray());
    }





    [Fact]
    public void SidekickKeepsSourceProfilesAndAtomicInventory()
    {
        using var source = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(twodog.Engine.ResolveProjectDir(), "content/puzzles.json")));
        var level = source.RootElement.EnumerateArray().Single(value => value.GetProperty("id").GetString() == "bumper_sidekick");
        Assert.Equal(1, level.GetProperty("inventory").EnumerateArray().Single(row => row.GetProperty("part").GetString() == "bumper").GetProperty("count").GetInt32());
        var construction = PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new("bumper_sidekick"), new(1), WorkshopCadenceSettings.Default(), new(1), new(0f));
        Assert.Equal(WorkshopGoalKind.Captured, construction.Puzzle.Goal.Kind);
        AuthoredContentAssertions.Profile(level.GetProperty("placements")[0].GetProperty("instance").GetProperty("assistance"), construction.Puzzle.PrimaryAssistance);
        AuthoredContentAssertions.Profile(level.GetProperty("placements")[1].GetProperty("instance").GetProperty("assistance"), construction.Puzzle.TargetAssistance);
        AuthoredContentAssertions.Profile(level.GetProperty("solution")[0].GetProperty("instance").GetProperty("assistance"), construction.Puzzle.PlacementAssistance);
        AuthoredContentAssertions.Placement(level.GetProperty("placements")[0].GetProperty("instance"), Payloads.First(construction));
        Assert.True(Payloads.First(construction).Locked);
        AuthoredContentAssertions.Placement(level.GetProperty("placements")[1].GetProperty("instance"), ((WorkshopGenericInstance)construction.Instances.Single(instance => instance.PartId == new PartId("basket"))));
        var bumper = new WorkshopGenericInstance(new PartId("bumper"), new(3), new(-51, 24, 0), default, CanonicalRotation.Identity)
            { Parameters = InstanceParameterCollection.Defaults(new PartId("bumper")) };
        var placed = construction.WithInstance(RuntimeTestServices.Bundle, bumper); placed.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);
        EditRefusal.Is(WorkshopEditRejection.InventoryExceeded, () => placed.WithInstance(RuntimeTestServices.Bundle, bumper with { Id = new(4) }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        EditRefusal.Is(WorkshopEditRejection.PuzzleSettings, () => (placed with { Puzzle = placed.Puzzle with { PlacementAssistance = PuzzleCatalogue.Definition(new("first_principles")).Placement } }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        var unpaid = placed.WithInstance(RuntimeTestServices.Bundle, bumper with { Parameters = new([new(new("strength"), 0f)]) }); unpaid.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);
        Assert.Equal(0f, Assert.Single(WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, unpaid, new(1, 2)).EnergyStores.ToArray()).InitialEnergy.Value);
        foreach (var precision in new float[] { 0f, .45f, 1f })
        {
            var next = PuzzleCatalogue.WithPrecision(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, placed, new(precision)); next.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);
            var saved = new WorkshopSavedConstruction(next, new(4));
            Assert.Equal(saved, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved)));
        }

    }

    [Fact]
    public void PaidGpuRecordReadsF32WorkAndRejectsPadding()
    {
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Construction(8f), new(1, 2));
        var bytes = PhysicsGpuAbi.Admission(scene, new(1),
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        var before = PhysicsGpuAbi.ReadContactWorks(bytes, PhysicsInteractionSnapshot.Empty);
        var owner = scene.World.ContactWorkOffset(0);
        var collider = Array.FindIndex(scene.Colliders.ToArray(), value => value.Body == new GpuBodyId(2));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(88), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(owner + PhysicsGpuAbi.ContactWorkOccurrenceCountOffset), 1);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(scene.World.EnergyStoreOffset(0) + PhysicsGpuAbi.EnergyStoreBalanceOffset), 20f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(scene.World.EnergyStoreOffset(0) + PhysicsGpuAbi.EnergyStoreReleasedOffset), 12f);
        var occurrence = new ContactWorkOccurrence(new(0), new(checked((uint)collider)), new(1), 1, 1, 0,
            new(4.000001f), new(12f), ContactWorkEffect.Paid);
        var interactions = new PhysicsInteractionSnapshot(PhysicsInteractionSnapshot.Empty.Captures,
            PhysicsInteractionSnapshot.Empty.Works.Add(new(scene.ContactWorks[0].Id, new(1)), occurrence),
            PhysicsInteractionSnapshot.Empty.Integrity, PhysicsInteractionSnapshot.Empty.Touches, PhysicsPassageState.Empty);
        var paid = PhysicsGpuAbi.ReadContactWorks(bytes, interactions);
        paid.ValidateAdvance(before);
        Assert.Equal(20f, PhysicsGpuAbi.ReadEnergyStores(bytes)[0].Energy.Value);
        Assert.Equal(12f, paid.Occurrence(0).Debit.Value);
        Assert.Equal(4.000001f, paid.Occurrence(0).ApproachSpeed.Value);
        Assert.Equal(ContactWorkEffect.Paid, paid.Occurrence(0).Effect);
        bytes[owner + PhysicsGpuAbi.ContactWorkPaddingOffset] = 1;
        Assert.Throws<ArgumentException>(() => PhysicsGpuAbi.ReadContactWorks(bytes, interactions));
    }

    private static WorkshopConstruction Construction(float strength) => new(new(1), WorkshopCadenceSettings.Default(),
        new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1), 0, 6, 0, 0, 0, 0, 1),
            PlacedParts.Bumper(new(2), 0, 4, 0, strength: (float)strength)));

    [Fact]
    public void SourceSphereAndExplicitPreloadCompileAsGenericDeclarations()
    {
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Construction(8f), new(1, 2));
        // The head sphere and (engine-hollow-shapes) the upper ring: the drawn TorusMesh (inner 0.472, outer 0.508) at y 0.43, a
        // solid tube of radius 0.018 about a 0.49 m centreline.
        var bumper = scene.Colliders.ToArray().Where(x => x.Body == new GpuBodyId(2)).ToArray();
        Assert.Equal([ColliderShapeKind.Sphere, ColliderShapeKind.Torus, ColliderShapeKind.Cylinder], bumper.Select(x => x.Shape).ToArray());
        var ring = bumper[1];
        // Each lane is one f32 sum or difference of two scene numbers: within 1e-6 m of its doc value.
        Assert.Equal(.49f, ring.Radius.Value, 1e-6f);
        Assert.Equal(.018f, ring.HalfExtents.Y, 1e-6f);
        Assert.Equal((0f, ColliderDeclaration.FullSweep, .43f), (ring.HalfExtents.X, ring.HalfExtents.Z, ring.Pose.Translation.Y));
        var sphere = bumper[0];
        Assert.Equal(ColliderShapeKind.Sphere, sphere.Shape);
        Assert.Equal(new Metres(.65f), sphere.Radius);
        Assert.Equal(RigidLocalPose.Identity, sphere.Pose);
        var material = Assert.Single(scene.Materials.ToArray(), x => x.Id == sphere.Material);
        Assert.Equal(new Restitution(1f), material.Restitution);
        Assert.Equal(new LinearSpeed(.1f), material.BounceThreshold);
        Assert.Equal(new FrictionCoefficient(.3f), material.Friction);
        var work = Assert.Single(scene.ContactWorks.ToArray());
        Assert.Equal(new GpuBodyId(2), work.Owner);
        Assert.Equal(new BodyTargetSet(BodyTargetKind.AllDynamic, default), work.Targets);
        Assert.True(work.Targets.Contains(new(1), scene.Bodies.ToArray().Single(body => body.Id == new GpuBodyId(1)).Classes));
        Assert.Equal(new ContactSpeed(8f), work.TargetSpeed);
        // CAT-015 §8: the preload is the launch balance 1 kg · strength², 64 J at the default 8 m/s.
        Assert.Equal(new Joules(64), Assert.Single(scene.EnergyStores.ToArray()).InitialEnergy);
        Assert.Equal(new ContactSpeed(.05f), work.Threshold);
        Assert.Equal(72u, work.CooldownPhysicalSteps);
    }

    // The saved Bumper is its declared strength only: the store is derived on compile, so a forged typed field, an undeclared
    // "preload" parameter, an out-of-range, nonfinite, missing or duplicate strength is refused, never loaded.
    [Fact]
    public void ConstructionRoundTripPreservesTheStrengthAndRefusesForgedStores()
    {
        foreach (var strength in new float[] { 0f, 8f, 20f })
        {
            var save = new WorkshopSavedConstruction(Construction(strength), new(3));
            var bytes = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, save);
            Assert.Equal(save, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,bytes));
            var bumper = Assert.IsType<WorkshopGenericInstance>(save.Construction.Instances[1]);
            Assert.Equal((float)strength, Assert.Single(bumper.Parameters).Value);
            Assert.Equal(1f * strength * strength, // CAT-015 §8: preload 1 kg · strength²
                Assert.Single(WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, save.Construction, new(1, 2)).EnergyStores.ToArray()).InitialEnergy.Value);
        }
        foreach (var parameters in new (string, float)[][]
        {
            [("strength", 8f), ("preload", 17f)], [("strength", 20.5f)], [("strength", -.01f)], [], [("strength", 8f), ("strength", 8f)]
        })
            SaveFixture.Refused(WorkshopSaveRejection.OutOfRange, () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,
                PayloadInstanceTests.GenericSave("bumper", parameters)));
        SaveFixture.Refused(WorkshopSaveRejection.NonFinite, () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,
            PayloadInstanceTests.GenericSave("bumper", [("strength", float.NaN)])));
        Assert.Equal(8f, Assert.IsType<WorkshopGenericInstance>(Assert.Single(WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,
            PayloadInstanceTests.GenericSave("bumper", [("strength", 8f)])).Construction.Instances)).Parameters[new("strength")]);
    }

    // The scene declaration admits a work on any admitted owner, the dynamic ball as well as the static bumper (ENGINE-CONTACT-
    // OBSERVATIONS D2), and refuses one naming its owner as its target (the ball or the bumper), the ball's work naming the static
    // bumper, an unknown owner, a cooldown under the minimum or an unknown store. Failure excluded: a static-owner refusal left at the
    // declaration, or an invalid work admitted.
    [Fact]
    public void WorkRequiresAnAdmittedOwnerADynamicTargetAndUniqueOwnership()
    {
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Construction(8f), new(1, 2));
        var work = scene.ContactWorks[0];
        PhysicsSceneDeclaration Declare(ContactWorkDeclaration declared) => new(scene.Document, scene.NextIdentity,
            scene.Bodies, scene.Colliders, scene.Materials, scene.Sensors, scene.Guides, scene.Triggers, [declared], energyStores: scene.EnergyStores,
            targetClassCount: scene.TargetClassCount);
        foreach (var invalid in new[] {
            work with { Owner = new(1), Targets = new(BodyTargetKind.NamedBody, new(1)) }, work with { Targets = new(BodyTargetKind.NamedBody, work.Owner) },
            work with { Owner = new(1), Targets = new(BodyTargetKind.NamedBody, work.Owner) },
            work with { Owner = new(99) }, work with { CooldownPhysicalSteps = 0 },
            work with { Store = new(999) } })
            Assert.Throws<ArgumentException>(() => Declare(invalid));
        Assert.Equal(new GpuBodyId(1), Assert.Single(Declare(work with { Owner = new(1) }).ContactWorks.ToArray()).Owner);
        var composed = new PhysicsSceneDeclaration(scene.Document, scene.NextIdentity + 1,
            scene.Bodies, scene.Colliders, scene.Materials, scene.Sensors, scene.Guides, scene.Triggers,
            [work, work with { Id = new(scene.NextIdentity) }], energyStores: scene.EnergyStores,
            targetClassCount: scene.TargetClassCount);
        Assert.Equal(2, composed.ContactWorks.Length);
        Assert.Equal(work.Store, composed.ContactWorks[1].Store);
    }

    [Fact]
    public void StrengthBoundariesAndPopulationRejectAtomically()
    {
        foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, -.01f, MathF.BitIncrement(20f) })
            Assert.ThrowsAny<ArgumentException>(() => PlacedParts.Bumper(new(2), 0, 4, 0, strength: invalid));
        foreach (var valid in new[] { 0f, 20f })
            Assert.Equal(valid, ((WorkshopGenericInstance)PlacedParts.Bumper(new(2), 0, 4, 0, strength: valid)).Parameters[new("strength")]);
        var construction = Construction(8f);
        var bumper = Assert.IsType<WorkshopGenericInstance>(construction.Instances[1]);
        construction.WithInstance(RuntimeTestServices.Bundle, bumper with { Id = new(3) }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle); // No per-kind bumper count in free play.
        Assert.False(DeclaredPorts.Current.Has(new PartId("bumper"), new PortId("ActivationOut"),
            WorkshopConnectionDomain.Activation, WorkshopPortDirection.Output));
    }
}
