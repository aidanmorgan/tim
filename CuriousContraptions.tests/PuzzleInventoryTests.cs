using System.Text.Json.Nodes;
using CuriousContraptions.Gpu;
using ExternalObject = CuriousContraptions.Tests.WorkshopObservationTests.ExternalObject;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-CAPABILITY-INSTANCES Q8: a puzzle carries every authored inventory row end to end. Admission counts each row
/// against its own part, a save keeps every row, the construction observation lists every row, and a save whose rows differ from
/// its catalogue's is refused. The fixture is the authored first_principles lesson (ramp × 2) with a second row, wall × 1, admitted
/// by the real catalogue reader. What the list of saves does with such a save is
/// PalettePlacementTests.ASaveWhoseInventoryDiffersFromItsCatalogueIsOnlyCountedAndLeavesTheBenchUnchanged.</summary>
public sealed class PuzzleInventoryTests
{
    // The page offers this lesson, so a save of it can be in the list.
    private static readonly PuzzleId Lesson = new("first_principles");
    internal static readonly PartId Ramp = new("ramp");
    internal static readonly PartId Wall = new("wall");
    private static ulong _next = 5000;

    internal static Dictionary<PuzzleId, PuzzleDefinition> TwoRowCatalogue()
    {
        var content = JsonNode.Parse(File.ReadAllText(Path.Combine(twodog.Engine.ResolveProjectDir(), "content/puzzles.json")))!.AsArray();
        var lesson = content.Single(item => item!["id"]!.GetValue<string>() == Lesson.Value)!.DeepClone();
        var wall = lesson["inventory"]![0]!.DeepClone();
        wall["part"] = Wall.Value;
        wall["count"] = 1;
        lesson["inventory"]!.AsArray().Add(wall);
        return PuzzleCatalogue.ReadDefinitions(RuntimeTestServices.Core, RuntimeTestServices.Bundle, new JsonArray(lesson).ToJsonString());
    }

    internal static WorkshopConstruction Create(uint revision = 1) => PuzzleCatalogue.Create(RuntimeTestServices.Core.Supply,
        RuntimeTestServices.Bundle, Lesson, new(revision), WorkshopCadenceSettings.Default(), new(1000), new(.45f));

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

    /// <summary>The construction observation the e2e harness reads lists both rows, in authored order, each with its part and count.</summary>
    [Fact]
    public void TheConstructionObservationListsEveryRowInAuthoredOrder()
    {
        using var catalogue = PuzzleCatalogue.Scoped(TwoRowCatalogue());
        var lesson = Create(revision: 2);
        var command = new WorkshopCommand(new(7), WorkshopCommandKind.Construct, new(2), new(3), CompiledSceneFixture.Compile(lesson),
            Session: new(101, 206));
        using var projected = WorkshopObservationProjection.Construction<ExternalObject>(new(command.Scene!.Identity,
            command with { Scene = null }, lesson));
        var puzzle = Assert.IsType<ExternalObject>(projected.Fields["puzzle"]);
        Assert.Collection(Assert.IsType<ExternalObject>(puzzle.Fields["inventory"]).Items,
            row => { Assert.Equal(Ramp.Value, row.Fields["part"]); Assert.Equal(2u, row.Fields["count"]); },
            row => { Assert.Equal(Wall.Value, row.Fields["part"]); Assert.Equal(1u, row.Fields["count"]); });
    }

    public enum SavedRows { UndeclaredPart, CountAboveCatalogue, RowMissing, DifferentDeclaredPart, Reordered }

    /// <summary>A save naming an element the bundle does not declare stops at save prevalidation. Every other difference from the
    /// catalogue's rows names real elements, passes prevalidation and is refused by the catalogue's own comparison of the rows.</summary>
    [Theory]
    [InlineData(SavedRows.UndeclaredPart)]
    [InlineData(SavedRows.CountAboveCatalogue)]
    [InlineData(SavedRows.RowMissing)]
    [InlineData(SavedRows.DifferentDeclaredPart)]
    [InlineData(SavedRows.Reordered)]
    public void ASaveWhoseRowsDifferFromItsCatalogueIsRefused(SavedRows damage)
    {
        using var catalogue = PuzzleCatalogue.Scoped(TwoRowCatalogue());
        var lesson = Create();
        PuzzleInventoryRow[] rows = damage switch
        {
            SavedRows.UndeclaredPart => [new(Ramp, 2), new(new PartId("no_such_element"), 1)],
            SavedRows.CountAboveCatalogue => [new(Ramp, 2), new(Wall, 2)],
            SavedRows.RowMissing => [new(Ramp, 2)],
            SavedRows.DifferentDeclaredPart => [new(Ramp, 2), new(new PartId("spring"), 1)],
            SavedRows.Reordered => [new(Wall, 1), new(Ramp, 2)],
            _ => throw new ArgumentOutOfRangeException(nameof(damage)),
        };
        var forged = SaveFixture.Forged(lesson with { Puzzle = lesson.Puzzle with { Inventory = new(rows) } }, _next);
        if (damage == SavedRows.UndeclaredPart)
            Assert.Contains("'no_such_element'", SaveFixture.Refused(WorkshopSaveRejection.UnknownElement, () => Load(forged)).Message,
                StringComparison.Ordinal);
        else
            Assert.Equal("Authored puzzle settings changed.", EditRefusal.Is(WorkshopEditRejection.PuzzleSettings, () => Load(forged)).Message);
        // Control: the same lesson saved with its catalogue's rows loads.
        Assert.Equal(lesson.Puzzle.Inventory, Load(SaveFixture.Forged(lesson, _next)).Construction.Puzzle.Inventory);
    }
}
