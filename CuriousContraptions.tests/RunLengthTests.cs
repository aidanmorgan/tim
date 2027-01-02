using System.Buffers.Binary;
using System.Text.Json.Nodes;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Google.FlatBuffers;
using CadenceSettingsRecord = CuriousContraptions.Wire.CadenceSettingsRecord;
using ConstructionRecord = CuriousContraptions.Wire.ConstructionRecord;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-RUN-LENGTH: a level declares how long its Run lasts, and every limit that compares with the Run reads that
/// declaration. The world row places its level in a <see cref="MachineWorld"/>, so the class shares the native scene
/// collection.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class RunLengthTests(NativeSceneFixture godot)
{
    private static WorkshopConstruction Level(float seconds, SimulationCadence cadence = SimulationCadence.Hz120) => new(new(2),
        WorkshopCadenceSettings.Default() with { Simulation = cadence, RunLength = new(seconds) }, WorkshopInstances.Empty);

    /// <summary>Two levels built one after the other in one session, over the real compile, wire, worker and Animation consumer. Each
    /// Run ends at its own level's length, at either end of the cadence range, and Reset keeps it. Defect: a limit that ignores the
    /// level ends both at 30 s (0.5 s and 31 s are correct); one kept from the session or the level before ends the second at 0.5 s.
    /// A Run that ends early refuses an advance before the length is played; one that ends late accepts another after it.</summary>
    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz240)]
    public async Task EachLevelsRunEndsAtItsOwnDeclaredLength(SimulationCadence cadence)
    {
        await using var harness = await WorkshopIntegrationHarness.Initialized(WorkshopCadenceSettings.Default() with { Simulation = cadence });
        var revision = harness.Construction.Revision.Value;
        foreach (var seconds in new[] { .5f, 31f })
        {
            var built = await harness.Execute(WorkshopCommandKind.Construct, Level(seconds, cadence) with { Revision = new(++revision) });
            Assert.Equal(WorkshopCommandOutcome.Applied, built.Result.Outcome);
            await PlayWholeRun(harness, seconds);
            Assert.Equal(WorkshopSimulationPhase.Completed, (await harness.CompleteRun()).Phase);
            await harness.Reset();
            Assert.Equal(seconds, harness.Schedule.Settings.RunLength.Seconds);
        }
        // The Run after a Reset is the same level's Run.
        await PlayWholeRun(harness, 31f);
    }

    private static async Task PlayWholeRun(WorkshopIntegrationHarness harness, float seconds)
    {
        await harness.Run();
        await harness.Advance((int)(seconds * harness.Schedule.Settings.SimulationRate.Numerator));
        Assert.Equal(WorkshopRejection.WrongPhase, (await harness.Simulation.Advance()).Reason);
    }

    /// <summary>A 2 s level's goal must hold for less than its Run: 2 s can never be met and is refused where content is read, where
    /// the level is compiled and where a save is loaded, each before anything is installed; 1.5 s is admitted by all three. A check
    /// against a fixed 30 s would admit the 2 s hold and ship a level nobody can solve.</summary>
    [Fact]
    public void AGoalHoldNotShorterThanTheRunIsRefused()
    {
        var core = RuntimeTestServices.Core;
        var bundle = RuntimeTestServices.Bundle;
        var id = new PuzzleId("delayed_signal");
        var definition = PuzzleCatalogue.ReadDefinitions(core, bundle, Content(id, 2f, 1.5f))[id];
        var solvable = definition.CreateSolution(bundle, new(1), WorkshopCadenceSettings.Default(), new(1), new(.45f));
        Assert.Equal(2f, solvable.Settings.RunLength.Seconds);
        var impossible = solvable with { Puzzle = solvable.Puzzle with { Goal = solvable.Puzzle.Goal with { MinimumDuration = new(2f) } } };

        var content = Assert.Throws<InvalidDataException>(() => PuzzleCatalogue.ReadDefinitions(core, bundle, Content(id, 2f, 2f)));
        Assert.Equal(AdmissionRefusal.GoalHoldNotShorterThanRun, Assert.IsType<AdmissionRefusedException>(content.InnerException).Reason);

        Assert.NotEmpty(WorkshopActivationCompiler.Compile(core, bundle, solvable, definition).Nodes.ToArray());
        Assert.Equal(AdmissionRefusal.GoalHoldNotShorterThanRun, Assert.Throws<AdmissionRefusedException>(() =>
            WorkshopSceneCompiler.Compile(core, bundle, impossible, new(101, 206), new(1))).Reason);

        WorkshopSavePrevalidation.Check(core.Supply, WorkshopSaveCodec.Open(core.Codecs.Commands, SaveFixture.Forged(solvable, 101)), SaveFixture.Elements);
        var refused = SaveFixture.Refused(WorkshopSaveRejection.OutOfRange, () => Load(SaveFixture.Forged(impossible, 101)));
        Assert.Contains("whole Run", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>The admitted lengths are above 0 and at most 300 s. Construction, content, save load and the worker's own command
    /// decode each refuse the same values with a typed reason and admit the boundary. A boundary that lets one through gives a level a
    /// Run that ends at once or never.</summary>
    [Theory]
    [InlineData(.01f, null, null)]
    [InlineData(300f, null, null)]
    [InlineData(0f, AdmissionRefusal.RunLengthOutsideRange, WorkshopSaveRejection.OutOfRange)]
    [InlineData(-1f, AdmissionRefusal.RunLengthOutsideRange, WorkshopSaveRejection.OutOfRange)]
    [InlineData(300.0001f, AdmissionRefusal.RunLengthOutsideRange, WorkshopSaveRejection.OutOfRange)]
    [InlineData(float.NaN, AdmissionRefusal.NonFiniteRunLength, WorkshopSaveRejection.NonFinite)]
    [InlineData(float.PositiveInfinity, AdmissionRefusal.NonFiniteRunLength, WorkshopSaveRejection.NonFinite)]
    public void EveryBoundaryAdmitsTheSameLengths(float seconds, AdmissionRefusal? refusal, WorkshopSaveRejection? saveRefusal)
    {
        var core = RuntimeTestServices.Core;
        var bundle = RuntimeTestServices.Bundle;
        var level = Level(seconds);
        var saved = SaveFixture.Forged(level, 1);
        var id = new PuzzleId("first_principles");
        if (refusal is not { } reason)
        {
            level.Validate(core.Supply, bundle);
            Assert.Equal(seconds, PuzzleCatalogue.ReadDefinitions(core, bundle, Content(id, seconds))[id].RunLength.Seconds);
            Assert.Equal(level, Load(saved).Construction);
            Assert.Equal(seconds, WorkerCommand(seconds).Scene!.Settings.RunLength.Seconds);
            return;
        }
        Assert.Equal(reason, Assert.Throws<AdmissionRefusedException>(() => level.Validate(core.Supply, bundle)).Reason);
        if (float.IsFinite(seconds)) // JSON has no spelling for the others
        {
            var content = Assert.Throws<InvalidDataException>(() => PuzzleCatalogue.ReadDefinitions(core, bundle, Content(id, seconds)));
            Assert.Equal(reason, Assert.IsType<AdmissionRefusedException>(content.InnerException).Reason);
        }
        SaveFixture.Refused(saveRefusal!.Value, () => Load(saved));
        // The worker refuses the whole command as a wire fault, which carries the level's own reason.
        var worker = Assert.Throws<WireFaultException>(() => WorkerCommand(seconds));
        Assert.Equal(reason, Assert.IsType<AdmissionRefusedException>(worker.InnerException).Reason);
    }

    /// <summary>A level or a save that declares no length is refused, never given 30 s: a longer level whose length was forgotten would
    /// ship, or load, with a Run too short to solve it.</summary>
    [Fact]
    public void ALevelOrASaveWithoutARunLengthIsRefused()
    {
        var content = Assert.Throws<InvalidDataException>(() =>
            PuzzleCatalogue.ReadDefinitions(RuntimeTestServices.Core, RuntimeTestServices.Bundle, Content(new("first_principles"), null)));
        Assert.Equal(AdmissionRefusal.RunLengthOutsideRange, Assert.IsType<AdmissionRefusedException>(content.InnerException).Reason);

        var settings = WorkshopCadenceSettings.Default();
        var builder = new FlatBufferBuilder(128);
        ConstructionRecord.StartConstructionRecord(builder);
        ConstructionRecord.AddAtmosphere(builder, (uint)AtmospherePreset.Standard);
        ConstructionRecord.AddRevision(builder, 1);
        ConstructionRecord.AddSettings(builder, CadenceSettingsRecord.CreateCadenceSettingsRecord(builder, (uint)settings.Simulation,
            (uint)settings.Physical, (uint)settings.Animation, (uint)settings.Presentation, settings.PresentationRate.Numerator,
            settings.PresentationRate.Denominator));
        var bytes = SaveFixture.Finish(builder, ConstructionRecord.EndConstructionRecord(builder), 1);
        Assert.Contains("Run length", SaveFixture.Refused(WorkshopSaveRejection.MissingField, () => Load(bytes)).Message, StringComparison.Ordinal);
    }

    /// <summary>The player presses Reset just before the Run ends by itself, on a page so slow that the Run's end comes first. Defect:
    /// the worker refuses the Reset, because it names the Run that has ended, and the press does nothing.</summary>
    [Fact]
    public async Task AResetThatMeetsTheRunsOwnEndStillReturnsToTheBench()
    {
        await using var transport = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        var world = RuntimeTestServices.CreateWorld();
        world.Registry.Load();
        godot.Tree.Root.AddChild(world);
        try
        {
            await world.InitializeWorkshop(() => Task.FromResult<IWorkshopClient>(transport.Client));
            Assert.Equal(WorkshopCommandOutcome.Applied, (await world.ReplaceConstruction(Level(.5f))).Result.Outcome);
            Assert.Equal(WorkshopCommandOutcome.Applied, (await world.RunWorkshop()).Result.Outcome);
            await transport.Advance(checked((int)world.Construction.Settings.RunTickLimit));

            transport.HoldNextDispatch = true;
            var reset = world.ResetWorkshop();
            await transport.CompleteRun();
            Assert.Equal(WorkshopSimulationPhase.Completed, transport.SimulationPhase);
            transport.ReleaseDispatch();

            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None), (await reset).Result);
            Assert.Equal(WorkshopSimulationPhase.Building, world.WorkshopPhase);
            Assert.Equal(0, world.Ticks);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { godot.Tree.Root.RemoveChild(world); world.Free(); }
    }

    /// <summary>A level placed in the running session's world keeps its own length through install, Run, Reset, Save and Load, and the
    /// level after it brings its own. Defect: the session's settings overwrite the level's, so a 45 s level installs, saves and loads
    /// as 30 s.</summary>
    [Fact]
    public async Task TheWorldKeepsALevelsLengthThroughResetSaveAndLoad()
    {
        await using var transport = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        var world = RuntimeTestServices.CreateWorld();
        world.Registry.Load();
        godot.Tree.Root.AddChild(world);
        try
        {
            await world.InitializeWorkshop(() => Task.FromResult<IWorkshopClient>(transport.Client));
            await Install(Level(45f), 45f);
            Assert.Equal(WorkshopCommandOutcome.Applied, (await world.RunWorkshop()).Result.Outcome);
            await transport.Advance(3);
            Assert.Equal(WorkshopCommandOutcome.Applied, (await world.ResetWorkshop()).Result.Outcome);
            Assert.Equal(45f, world.Construction.Settings.RunLength.Seconds);
            var saved = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(world.Construction, new(1)));

            await Install(Level(30f), 30f);
            await Install(Load(saved).Construction, 45f);
            Assert.Empty(godot.Errors.Drain());
        }
        finally { godot.Tree.Root.RemoveChild(world); world.Free(); }

        async Task Install(WorkshopConstruction level, float seconds)
        {
            Assert.Equal(new WorkshopCommandResult(WorkshopCommandOutcome.Applied, WorkshopRejection.None),
                (await world.ReplaceConstruction(level)).Result);
            Assert.Equal(seconds, world.Construction.Settings.RunLength.Seconds);
            Assert.Equal(seconds, transport.InstalledScene.Settings.RunLength.Seconds);
            Assert.Equal(seconds, transport.Schedule.Settings.RunLength.Seconds);
        }
    }

    private static WorkshopSavedConstruction Load(byte[] bytes) => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands,
        RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, bytes);

    /// <summary>The shipped catalogue with one level's declared length, or none, and its goal hold when given.</summary>
    private static string Content(PuzzleId id, float? runSeconds, float? holdSeconds = null)
    {
        var json = JsonNode.Parse(File.ReadAllText(Path.Combine(twodog.Engine.ResolveProjectDir(), "content/puzzles.json")))!.AsArray();
        var level = json.Single(item => item!["id"]!.GetValue<string>() == id.Value)!;
        if (runSeconds is { } length) level["run_seconds"] = length;
        else level.AsObject().Remove("run_seconds");
        if (holdSeconds is { } hold) level["goal"]!["minimum_seconds"] = hold;
        return json.ToJsonString();
    }

    /// <summary>The worker's decode of a Construct command whose one Run length is replaced on the wire: the sender refuses to compile an
    /// invalid level, so only a damaged command carries one.</summary>
    private static WorkshopCommand WorkerCommand(float seconds)
    {
        const float marker = 17.28125f;
        var packet = WorkshopWireFlatBuffers.EncodeCommand(new(new(1), WorkshopCommandKind.Construct, new(1), default,
            CompiledSceneFixture.Compile(Level(marker)), Session: new(101, 206), Cadence: new(1), Projection: new(1)));
        var pattern = new byte[sizeof(float)];
        BinaryPrimitives.WriteSingleLittleEndian(pattern, marker);
        var at = packet.AsSpan().IndexOf(pattern);
        Assert.True(at >= 0);
        Assert.Equal(-1, packet.AsSpan(at + 1).IndexOf(pattern));
        BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(at), seconds);
        return WorkshopWireFlatBuffers.DecodeCommand(packet);
    }
}
