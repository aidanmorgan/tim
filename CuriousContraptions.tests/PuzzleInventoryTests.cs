using System.Text.Json.Nodes;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-CAPABILITY-INSTANCES Q8: a puzzle carries every authored inventory row end to end. Admission counts each row
/// against its own part, a save keeps every row, and a save whose rows differ from its catalogue's is refused. The fixture is the
/// authored first_principles lesson (ramp × 2) with a second row, wall × 1, admitted by the real catalogue reader.</summary>
public sealed class PuzzleInventoryTests
{
    private static readonly PuzzleId Lesson = new("two_row_inventory");
    private static readonly PartId Ramp = new("ramp");
    private static readonly PartId Wall = new("wall");
    private static ulong _next = 5000;

    private static Dictionary<PuzzleId, PuzzleDefinition> TwoRowCatalogue()
    {
        var content = JsonNode.Parse(File.ReadAllText(Path.Combine(twodog.Engine.ResolveProjectDir(), "content/puzzles.json")))!.AsArray();
        var lesson = content.Single(item => item!["id"]!.GetValue<string>() == "first_principles")!.DeepClone();
        lesson["id"] = Lesson.Value;
        var wall = lesson["inventory"]![0]!.DeepClone();
        wall["part"] = Wall.Value;
        wall["count"] = 1;
        lesson["inventory"]!.AsArray().Add(wall);
        return PuzzleCatalogue.ReadDefinitions(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new JsonArray(lesson).ToJsonString());
    }

    private static WorkshopConstruction Create() => PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle,
        Lesson, new(1), WorkshopCadenceSettings.Default(), new(1000), new(.45f));

    // Placed identities sit above the fixture's so each placement appends.
    private static WorkshopGenericInstance Part(PartId part, int i) =>
        WorkshopInput.Generic(RuntimeTestServices.Bundle, part, new(_next++), (float)(-6 + i * .4), 2, -2, 0, 0, 0, 1);

    private static void Validate(WorkshopConstruction construction) =>
        construction.Validate(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle);

    private static WorkshopSavedConstruction Load(byte[] bytes) => WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands,
        RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, SaveFixture.Elements, bytes);

    [Fact]
    public void EachRowAdmitsItsOwnCountAndASaveKeepsEveryRow()
    {
        using var catalogue = PuzzleCatalogue.Scoped(TwoRowCatalogue());
        var lesson = Create();
        Assert.Equal([new PuzzleInventoryRow(Ramp, 2), new PuzzleInventoryRow(Wall, 1)], lesson.Puzzle.Inventory);

        var built = lesson.WithInstance(RuntimeTestServices.Bundle, Part(Ramp, 0)).WithInstance(RuntimeTestServices.Bundle, Part(Ramp, 1))
            .WithInstance(RuntimeTestServices.Bundle, Part(Wall, 2));
        Validate(built);
        Assert.Equal(2, built.Instances.Count(instance => instance.PartId == Ramp && !instance.Locked));
        Assert.Equal(1, built.Instances.Count(instance => instance.PartId == Wall));
        // Each row counts only its own part: a third ramp and a second wall are each over their own row.
        EditRefusal.Is(WorkshopEditRejection.InventoryExceeded, () => Validate(built.WithInstance(RuntimeTestServices.Bundle, Part(Ramp, 3))));
        EditRefusal.Is(WorkshopEditRejection.InventoryExceeded, () => Validate(built.WithInstance(RuntimeTestServices.Bundle, Part(Wall, 4))));

        var saved = new WorkshopSavedConstruction(built, new(_next));
        var loaded = Load(WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, saved));
        Assert.Equal([new PuzzleInventoryRow(Ramp, 2), new PuzzleInventoryRow(Wall, 1)], loaded.Construction.Puzzle.Inventory);
        Assert.Equal(saved, loaded);
    }

    public enum SavedRows { UndeclaredPart, CountAboveCatalogue, RowMissing }

    /// <summary>The Workshop's Load decodes a save before it submits anything (ui/Workshop.cs LoadSaveAsync), so a decode refusal
    /// changes nothing: the refused save yields no construction and the catalogue still admits its own rows.</summary>
    [Theory]
    [InlineData(SavedRows.UndeclaredPart)]
    [InlineData(SavedRows.CountAboveCatalogue)]
    [InlineData(SavedRows.RowMissing)]
    public void ASaveWhoseRowsDifferFromItsCatalogueIsRefused(SavedRows damage)
    {
        using var catalogue = PuzzleCatalogue.Scoped(TwoRowCatalogue());
        var lesson = Create();
        PuzzleInventoryRow[] rows = damage switch
        {
            SavedRows.UndeclaredPart => [new(Ramp, 2), new(new PartId("no_such_element"), 1)],
            SavedRows.CountAboveCatalogue => [new(Ramp, 2), new(Wall, 2)],
            SavedRows.RowMissing => [new(Ramp, 2)],
            _ => throw new ArgumentOutOfRangeException(nameof(damage)),
        };
        var forged = SaveFixture.Forged(lesson with { Puzzle = lesson.Puzzle with { Inventory = new(rows) } }, _next);
        if (damage == SavedRows.UndeclaredPart)
            Assert.Contains("'no_such_element'", SaveFixture.Refused(WorkshopSaveRejection.UnknownElement, () => Load(forged)).Message,
                StringComparison.Ordinal);
        else
            EditRefusal.Is(WorkshopEditRejection.PuzzleSettings, () => Load(forged));
        // Control: the same lesson saved with its catalogue's rows loads.
        Assert.Equal(lesson.Puzzle.Inventory, Load(SaveFixture.Forged(lesson, _next)).Construction.Puzzle.Inventory);
    }

    /// <summary>A refused inflated-row load leaves a running simulation of the lesson exactly as it was, and it goes on advancing.</summary>
    [Fact]
    public async Task ARefusedInventoryLoadLeavesTheLiveSimulationUnchanged()
    {
        using var catalogue = PuzzleCatalogue.Scoped(TwoRowCatalogue());
        // Revision 2: the construction follows the simulation's empty initial scene at revision 1.
        var lesson = PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, Lesson, new(2), WorkshopCadenceSettings.Default(),
            new(1000), new(.45f));
        await using var device = new WorkshopGpuDevice(new CuriousContraptions.Simulation.BrowserGpuTransport(new CuriousContraptions.Abstractions.EventRingPublication()), new(101, 206));
        await using var simulation = new WorkshopSimulation(device, new WorkshopPhysicsEngineTests.StepClock(), CompiledSceneFixture.Compile(new(new(1), WorkshopCadenceSettings.Default(), WorkshopInstances.Empty)),
            new(1), new WorkshopPhysicsEngineTests.NoInstallation(), GpuDeviceOwnership.Borrowed);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Initialize()).Outcome);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Construct(CompiledSceneFixture.Compile(lesson))).Outcome);
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Run()).Outcome);
        for (var tick = 0; tick < 3; tick++) Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Advance()).Outcome);
        var before = simulation.Committed;
        var forged = SaveFixture.Forged(lesson with { Puzzle = lesson.Puzzle with { Inventory = new([new(Ramp, 2), new(Wall, 2)]) } }, _next);
        EditRefusal.Is(WorkshopEditRejection.PuzzleSettings, () => Load(forged));
        NoFixedCapacityTests.AssertSameState(before, simulation.Committed, "the live simulation after a refused inventory load");
        Assert.Equal(WorkshopCommandOutcome.Applied, (await simulation.Advance()).Outcome);
        Assert.Equal(before.Tick.Value + 1, simulation.Committed.Tick.Value);
    }
}
