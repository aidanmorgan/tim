using System.Buffers.Binary;
using CuriousContraptions.Gpu;
using Godot;

namespace CuriousContraptions.Tests;

[Collection<NativeSceneCollectionDefinition>]
public sealed class WorkshopSpringboardTests(NativeSceneFixture godot)
{


    [Theory]
    [InlineData(.3)]
    [InlineData(-.5)]
    public void ForgivingSpringForwardReceiverBoundaryUsesCompiledSourceScene(double offset)
    {
        var lesson = PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new PuzzleId("spring_forward"), new(1), WorkshopCadenceSettings.Default(), new(1), new(0f));
        var construction = lesson.WithInstance(RuntimeTestServices.Bundle, WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("spring"), new(3), -3, .8f, 0,
            0, 0, (float)(-Math.Sin(Math.PI / 18)), (float)(Math.Cos(Math.PI / 18))));
        var original = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        var bodies = original.Bodies.ToArray();
        var receiverIndex = Array.FindIndex(bodies, b => b.Id == ((WorkshopGenericInstance)construction.Instances.Single(instance => instance.PartId == new PartId("basket"))).Id);
        var shifted = WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("basket"), new(2), (float)(-.7 + offset), .55f, 0, 0, 0, 0, 1);
        bodies[receiverIndex] = bodies[receiverIndex] with { Cell = shifted.Cell, Local = shifted.Local };
        var scene = new PhysicsSceneDeclaration(original.Document, original.NextIdentity, bodies,
            original.Colliders, original.Materials, original.Sensors, original.Guides,
            original.Triggers, original.ContactWorks, original.OrientationSensors,
            prismatics: original.Prismatics, targetClassCount: original.TargetClassCount);
        Assert.Equal(.3f, ((WorkshopGenericInstance)construction.Instances.Single(instance => instance.PartId == new PartId("basket"))).Parameters[new("capture_margin")]);
        Assert.Equal(12f, ((WorkshopGenericInstance)construction.Instances.Single(instance => instance.PartId == new PartId("basket"))).Parameters[new("force_maximum_acceleration")]);
        var bytes = PhysicsGpuAbi.Admission(scene, new(1),
            new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        // Supplemental immutable-fixture boundary: the player cannot move this locked Receiver, but the compiled scene
        // admits it at the shifted pose. (The former SPRING_COMPILED_FIXTURES export fed the deleted JS-kernel harness.)
        Assert.Equal(scene.World.ByteLength, bytes.Length);
    }


    [Theory]
    [InlineData("spring_forward", "spring_forward")]
    [InlineData("ready_to_rebound", "ready_to_rebound")]
    public void LaunchLessonsPreserveSourceFixturesAssistanceAndNamedCapture(string lessonId, string sourceId)
    {
        var lesson = new PuzzleId(lessonId);
        using var source = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(
            twodog.Engine.ResolveProjectDir(), "content/puzzles.json")));
        var level = source.RootElement.EnumerateArray().Single(x => x.GetProperty("id").GetString() == sourceId);
        var initial = PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, lesson, new(1), WorkshopCadenceSettings.Default(), new(1), new(1f));
        foreach (var (fixture, actual) in level.GetProperty("placements").EnumerateArray()
            .Select(row => row.GetProperty("instance")).Zip(initial.Instances))
        {
            AuthoredContentAssertions.Placement(fixture, actual);
            Assert.True(actual.Locked);
            AuthoredContentAssertions.Profile(fixture.GetProperty("assistance"), actual.PartId switch
            {
                var id when id == new PartId("ball") => initial.Puzzle.PrimaryAssistance,
                var id when id == new PartId("basket") => initial.Puzzle.TargetAssistance,
                var id when id == new PartId("spring") => initial.Puzzle.PlacementAssistance,
                _ => throw new InvalidDataException()
            });
        }
        var ready = lesson == new PuzzleId("ready_to_rebound");
        AuthoredContentAssertions.Profile(level.GetProperty("solution")[0].GetProperty("instance").GetProperty("assistance"),
            ready ? initial.Puzzle.TargetAssistance : initial.Puzzle.PlacementAssistance);
        var inventory = WorkshopInventoryPolicy.Authored(initial.Puzzle);
        Assert.Single(inventory);
        Assert.Equal(PartAllowance.Counted(1), inventory[ready ? new PartId("basket") : new PartId("spring")]);
        IWorkshopInstance placed = ready ? WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("basket"), new(3), 1.8f, 1.3f, 0, 0, 0, 0, 1)
            : WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("spring"), new(3), -3, .8f, 0, 0, 0, (float)(-Math.Sin(Math.PI / 18)), (float)(Math.Cos(Math.PI / 18)));
        var construction = initial.WithInstance(RuntimeTestServices.Bundle, placed); construction.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);
        Assert.Equal(WorkshopGoalKind.Captured, construction.Puzzle.Goal.Kind);
        Assert.Equal(construction.Instances.Single(instance => instance.PartId == new PartId("basket")).Id, construction.Puzzle.Goal.Target);
        foreach (var precision in new float[] { 0f, .45f, 1f })
        {
            var next = PuzzleCatalogue.WithPrecision(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, construction, new(precision));
            var receiver = ((WorkshopGenericInstance)next.Instances.Single(instance => instance.PartId == new PartId("basket")));
            Assert.Equal((float)(precision == 0f ? .3 : precision == 1f ? .02 : .174), receiver.Parameters[new("capture_margin")]);
            Assert.Equal((float)(ready ? 0 : precision == 0f ? 12 : precision == 1f ? 0 : 6.6), receiver.Parameters[new("force_maximum_acceleration")]);
            var saved = new WorkshopSavedConstruction(next, new(4));
            Assert.Equal(saved, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved)));
            Assert.Single(WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, next, new(1,2)).Prismatics.ToArray());
        }
        EditRefusal.Is(WorkshopEditRejection.PuzzleSettings, () => (construction with { Puzzle = construction.Puzzle with { Inventory = new([new(new PartId("spring"), 2)]) } }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        EditRefusal.Is(WorkshopEditRejection.PuzzleSettings, () => (construction with { Puzzle = construction.Puzzle with { PlacementAssistance = default } }).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        if (ready)
        {
            var removed = construction.WithoutInstance(new(3)); removed.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);
            var replaced = removed.WithInstance(RuntimeTestServices.Bundle, WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("basket"), new(4), 1.8f, 1.3f, 0, 0, 0, 0, 1)); replaced.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);
            Assert.Equal(new GpuBodyId(4), replaced.Puzzle.Goal.Target);
            EditRefusal.Is(WorkshopEditRejection.InventoryExceeded, () => replaced.WithInstance(RuntimeTestServices.Bundle, WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("basket"), new(5), 2, 1, 0, 0, 0, 0, 1)).Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle));
        }

    }


    // Story 9A.14: the catalogue resource and its untyped Parameters are gone; a definition carries only its bundle declaration.
    [Fact]
    public void UnsupportedWireTailRejectsBeforeMutation()
    {
        var definition = new PartDefinition(RuntimeTestServices.Bundle, new PartId("spring"), "Springboard", "A springboard.", CuriousContraptions.Abstractions.ElementCategory.Motion,
            Colors.White, "res://elements/Springboard/icon.svg", null, TestBundle.Entry(new PartId("spring")));
        var part = new MachinePart();
        try
        {
            part.Configure(RuntimeTestServices.Core.Presentation, definition);
            Assert.Same(definition, part.Definition);
            var saved = new WorkshopSavedConstruction(Construction(), new(3));
            var accepted = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved);
            foreach (var invalidSettings in new[] {
                Spring(50f, .2f, 0f),
                Spring(1500f, .2f, 0f),
                Spring(400f, -1f, 0f),
                Spring(400f, 10f, 0f),
                Spring(400f, .2f, -.1f),
                Spring(400f, .2f, .5f),
                Spring(float.NaN, .2f, 0f) })
            {
                var malformedConstruction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(),
                    new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1), 0, 4, 0, 0, 0, 0, 1), Board(invalidSettings)));
                var builder = new Google.FlatBuffers.FlatBufferBuilder(512);
                var crOffset = SaveFixture.Record(builder, malformedConstruction);
                var savedBytes = SaveFixture.Finish(builder, crOffset, 3);
                SaveFixture.Refused(invalidSettings.Values.All(float.IsFinite) ? WorkshopSaveRejection.OutOfRange : WorkshopSaveRejection.NonFinite, () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,savedBytes));
                Assert.Equal(saved, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,accepted));
            }
        }
        finally { part.Free(); }
    }
    /// <summary>The Springboard's declared stiffness, damping and preload, unvalidated.</summary>
    private static InstanceParameterCollection Spring(float stiffness, float damping, float compression = 0f) =>
        new([new(new("stiffness"), stiffness), new(new("damping"), damping), new(new("initial_compression"), compression)]);
    /// <summary>An unvalidated board (a forged record), for the save boundary to refuse.</summary>
    private static WorkshopGenericInstance Board(InstanceParameterCollection settings)
    {
        var px = WorkshopInput.Position(0); var py = WorkshopInput.Position(1); var pz = WorkshopInput.Position(0);
        return new(new PartId("spring"), new(2), new(px.Cell, py.Cell, pz.Cell), new(px.Local, py.Local, pz.Local), CanonicalRotation.Identity)
            { Parameters = settings };
    }
    private static WorkshopConstruction Construction(InstanceParameterCollection? settings = null) => new(new(1), WorkshopCadenceSettings.Default(),
        new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1), 0, 4, 0, 0, 0, 0, 1),
            WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("spring"), new(2), 0, 1, 0, 0, 0, 0, 1, settings)));

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(2.5f, -30f)]
    public void CompiledPreloadUsesActualF32PoseAndEightJoules(float height, float angle)
    {
        var q = System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitZ, angle * MathF.PI / 180);
        var board = PlacedParts.Springboard(new(2), 0, (float)(height), 0, (float)(q.X), (float)(q.Y), (float)(q.Z), (float)(q.W), .2f);
        var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new(board));
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1,2));
        var joint = Assert.Single(scene.Prismatics.ToArray());
        var a = scene.Bodies.ToArray().Single(value => value.Id == joint.BodyA);
        var b = scene.Bodies.ToArray().Single(value => value.Id == joint.BodyB);
        static System.Numerics.Vector3 Position(RigidBodyDeclaration body) =>
            new((body.Cell.X + body.Local.X) / 16f, (body.Cell.Y + body.Local.Y) / 16f, (body.Cell.Z + body.Local.Z) / 16f);
        static ConstraintBodyFrame Frame(RigidBodyDeclaration body) => new(Position(body),
            new(body.Rotation.X, body.Rotation.Y, body.Rotation.Z, body.Rotation.W), Position(body));
        Span<PrismaticRow> rows = stackalloc PrismaticRow[PrismaticRows.Count];
        PrismaticRows.Prepare(Frame(a), Frame(b), joint.FrameA, joint.FrameB, joint.Lower, joint.Upper, rows);
        var displacement = rows[(int)PrismaticRowKind.Spring].Error;
        Assert.InRange(.5f * joint.Stiffness * displacement * displacement, 7.99999f, 8.00001f);
        var state = PhysicsGpuAbi.Admission(scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        PhysicsGpuAbi.ValidateCandidate(state, state, new(0), PhysicsInteractionSnapshot.Empty, PhysicsInteractionSnapshot.Empty);
        var bodies = PhysicsGpuAbi.ReadDynamicBodies(state); Assert.Equal(1, bodies.Count);
        var actual = bodies[0];
        Assert.Equal(b.Local, actual.Body.Local); Assert.Equal(b.Rotation, actual.Rotation);
        var saved = new WorkshopSavedConstruction(construction, new(3));
        Assert.Equal(saved, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved)));
    }

    [Fact]
    public void CompilesDistinctPlateIdentityAndFullDynamicPopulation()
    {
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Construction(), new(1, 2));
        var joint = Assert.Single(scene.Prismatics.ToArray());
        Assert.Equal(new GpuBodyId(2), joint.BodyA);
        Assert.Equal(Construction().Instances.Identities[new(2)].Sliders[0].Body, joint.BodyB);
        Assert.DoesNotContain(Construction().Instances, instance => instance.Id == joint.BodyB);
        Assert.Equal(ConnectedCollision.Disabled, joint.Collision);
        Assert.Equal(-.25f, joint.Lower); Assert.Equal(0f, joint.Upper);
        var plate = scene.Bodies.ToArray().Single(body => body.Id == joint.BodyB);
        Assert.Equal(.25f, plate.Mass.Value);
        var bytes = PhysicsGpuAbi.Admission(scene, new(1), new(SimulationCadence.Hz120, PhysicalStepProfile.Canonical480Hz, new(1)));
        var read = PhysicsGpuAbi.ReadDynamicBodies(bytes);
        Assert.Equal(2, read.Count);
        read.ValidateScene(scene, new(1), new(0), new(0));
        var missing = new PhysicsBodyReadSet([read[0]]);
        Assert.Throws<ArgumentException>(() => missing.ValidateScene(scene, new(1), new(0), new(0)));
        Assert.Throws<ArgumentException>(() => new PhysicsBodyReadSet([read[0], read[0]]));
        var foreign = read[1] with { Body = read[1].Body with { Id = new(999) } };
        Assert.Throws<ArgumentException>(() => new PhysicsBodyReadSet([read[0], foreign]).ValidateScene(scene, new(1), new(0), new(0)));
    }

    [Theory]
    [InlineData(120f, 0f)]
    [InlineData(400.00003f, .20000002f)]
    [InlineData(1200f, 8f)]
    public void CurrentSaveAndWirePreserveF32Settings(float stiffness, float damping)
    {
        var construction = Construction(Spring(stiffness, damping));
        var save = new WorkshopSavedConstruction(construction, new(3));
        var encoded = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, save);
        Assert.Equal(save, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,encoded));
        var badConstruction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(),
            new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1), 0, 4, 0, 0, 0, 0, 1), Board(Spring(float.NaN, damping))));
        var builder = new Google.FlatBuffers.FlatBufferBuilder(512);
        var crOffset = SaveFixture.Record(builder, badConstruction);
        var savedBytes = SaveFixture.Finish(builder, crOffset, 3);
        SaveFixture.Refused(WorkshopSaveRejection.NonFinite, () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,savedBytes));
        Assert.Equal(save, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,encoded));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(.1234567f)]
    [InlineData(.2f)]
    public void PreloadResourceSaveAndPhysicalRestPreserveExactF32(float compression)
    {
        var settings = Spring(400, .2f, compression);
        settings.Validate(new PartId("spring"));
        Assert.Equal(compression, settings[new("initial_compression")]);
        var saved = new WorkshopSavedConstruction(Construction(settings), new(3));
        Assert.Equal(saved, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved)));
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, saved.Construction, new(1, 2));
        var plate = scene.Bodies.ToArray().Single(body => body.Id == saved.Construction.Instances.Identities[new(2)].Sliders[0].Body);
        Assert.InRange(MathF.Abs((plate.Cell.Y + plate.Local.Y) / 16f - (1.14f - compression)), 0, 1e-7f);
    }

    [Theory]
    [InlineData(-.000001f)]
    [InlineData(.200001f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void InvalidPreloadRejectsResourceAndSaveBeforeAcceptedStateChanges(float compression)
    {
        Assert.ThrowsAny<ArgumentException>(() => Spring(400, .2f, compression).Validate(new PartId("spring")));
        Assert.ThrowsAny<ArgumentException>(() => PlacedParts.Springboard(new(2), 0, 1, 0, 0, 0, 0, 1, compression));
        var saved = new WorkshopSavedConstruction(Construction(Spring(400, .2f, .2f)), new(3));
        var accepted = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved);
        var badConstruction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(),
            new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"),new(1), 0, 4, 0, 0, 0, 0, 1), Board(Spring(400, .2f, compression))));
        var builder = new Google.FlatBuffers.FlatBufferBuilder(512);
        var crOffset = SaveFixture.Record(builder, badConstruction);
        var savedBytes = SaveFixture.Finish(builder, crOffset, 3);
        SaveFixture.Refused(float.IsFinite(compression) ? WorkshopSaveRejection.OutOfRange : WorkshopSaveRejection.NonFinite, () => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,savedBytes));
        Assert.Equal(saved, WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements,accepted));
    }

    [Fact]
    public void CompiledPopulationsCountBaseAndPlateAndAdmitTheNextPart()
    {
        // 1.4 m apart, so neighbouring 1.3 m plates start clear of each other (1 m apart they started 300 mm inside each other).
        var parts = Enumerable.Range(1, 16).Select(i => (IWorkshopInstance)WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("spring"), new((ulong)i),
            i * 1.4f, 1, 0, 0, 0, 0, 1)).ToArray();
        var construction = new WorkshopConstruction(new(1), WorkshopCadenceSettings.Default(), new(parts));
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, construction, new(1, 2));
        Assert.Equal(33, scene.Bodies.Length); Assert.Equal(16, scene.Prismatics.Length);
        // Story 9R.5b: the retired 16-row prismatic and 33-row body tables no longer refuse the seventeenth Springboard.
        var seventeen = construction.WithInstance(RuntimeTestServices.Bundle, WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("spring"), new(17), 0, 1, 1, 0, 0, 0, 1));
        seventeen.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);
        var grown = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle, seventeen, new(1, 2));
        Assert.Equal(35, grown.Bodies.Length); Assert.Equal(17, grown.Prismatics.Length);
    }

    [Fact]
    public void PalettePreviewHasArtWithoutInventedIdentityAndOwnedPlateResets()
    {
        var registry = new PartRegistry(RuntimeTestServices.Core.Presentation, RuntimeTestServices.Bundle); registry.Load();
        var part = Assert.IsType<MachinePart>(registry.Create(new PartId("spring")));
        try
        {
            godot.Tree.Root.AddChild(part);
            Assert.Empty(DeclaredPorts.Current.Of(new PartId("spring")).ToArray());
            part.EnsureConstructed(); // The real tool preview has no authored identity yet.
            Assert.Equal(0UL, part.AuthoredId.Value);
            Assert.Null(part.PhysicalVisual(default));
            part.AuthoredId = new(2);
            var construction = Construction();
            var owner = construction.Instances.Single(instance => instance.Id == part.AuthoredId);
            var identities = construction.Instances.Identities;
            var plateId = identities[part.AuthoredId].Sliders[0].Body;
            var compiled = WorkshopPhysicalPresentation.IndexInitialBodies(CompiledSceneFixture.Compile(construction).Physics);
            var absent = new Dictionary<GpuBodyId, RigidBodyDeclaration>(compiled);
            Assert.True(absent.Remove(plateId));
            Assert.Throws<ArgumentException>(() => part.StageInstalledPresentation(owner, identities, absent, Transform3D.Identity));
            Assert.Null(part.PhysicalVisual(plateId));
            part.StageInstalledPresentation(owner, identities, compiled, Transform3D.Identity)();
            var plate = Assert.IsAssignableFrom<Node3D>(part.PhysicalVisual(plateId));
            foreach (var offset in new[] { -2, -1, 1, 2, 3, 4, 61 })
            {
                var nonBody = new GpuBodyId(checked((ulong)((long)plateId.Value + offset)));
                Assert.Null(part.PhysicalVisual(nonBody));
                Assert.Same(plate, part.PhysicalVisual(plateId));
            }
            var coil = part.Visual.GetNode<Node3D>("Coil");
            var initialPlate = plate.Transform; var initialCoil = coil.Transform;
            var initial = compiled[plateId];
            var lower = WorkshopInput.Position((initial.Cell.Y + initial.Local.Y) / 16f - .2f);
            new WorkshopPhysicalPresentation().Apply(new([part], []), Transform3D.Identity, new PresentedBodySet(
                [new(plateId, initial.Cell with { Y = lower.Cell }, initial.Local with { Y = lower.Local }, initial.Rotation)]));
            Assert.True(coil.Scale.Y < initialCoil.Basis.Scale.Y);
            part.ResetPhysicalVisuals();
            Assert.Equal(initialPlate, plate.Transform); Assert.Equal(initialCoil, coil.Transform);
            Assert.Same(part, part.PhysicalVisual(part.AuthoredId));
        }
        finally { part.Free(); }
    }

}
