using CuriousContraptions.Bundle;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;

namespace CuriousContraptions.Gpu;

/// <summary>The current authored catalogue. Planned content is indexed but never constructed.</summary>
public static class PuzzleCatalogue
{
    private static IReadOnlyDictionary<PuzzleId, PuzzleDefinition>? _definitions;
    private static IReadOnlyDictionary<PuzzleId, PuzzleDefinition> Definitions => _definitions ?? throw new InvalidOperationException("Puzzle catalogue is not installed.");
    public static IReadOnlyList<PuzzleId> Playable => Definitions.Values.OrderBy(value => value.Presentation.Order).Select(value => value.Entry.Id).ToArray();

    internal static PuzzleDefinition Definition(PuzzleId id) =>
        Definitions.TryGetValue(id, out var definition) ? definition :
            throw new WorkshopEditRejectedException(WorkshopEditRejection.PuzzleSettings, "Unknown or unavailable puzzle.");

    public static PuzzlePresentation Presentation(PuzzleId id) => Definition(id).Presentation;

    /// <summary>Whether a player may connect parts here: always in the Free Workshop, and in a puzzle whose definition allows it.</summary>
    internal static bool AllowsConnections(WorkshopPuzzle puzzle, PuzzleDefinition? definition = null) =>
        !puzzle.Id.IsAuthored || (definition ?? Definition(puzzle.Id)).ConnectionsAllowed;

    /// <summary>Whether a player may choose the air here: only in the Free Workshop. A puzzle has the air that its definition declares.</summary>
    internal static bool AllowsAtmosphere(WorkshopPuzzle puzzle) => !puzzle.Id.IsAuthored;

    /// <summary>The air of a level before the player has changed anything.</summary>
    internal static AtmospherePreset AtmosphereAtFirst(PuzzleId level) => level.IsAuthored ? Definition(level).Atmosphere : AtmospherePreset.Standard;

    public static WorkshopConstruction Create(ISupplyQueries supply, IBundleServices bundle, PuzzleId id, ConstructionRevision revision,
        WorkshopCadenceSettings settings, GpuBodyId first, PuzzlePrecision precision) =>
        Create(Definition(id), supply, bundle, revision, settings, first, precision);

    internal static WorkshopConstruction Create(PuzzleDefinition definition, ISupplyQueries supply, IBundleServices bundle,
        ConstructionRevision revision, WorkshopCadenceSettings settings, GpuBodyId first, PuzzlePrecision precision)
    {
        var instances = definition.CreateInstances(bundle, first, precision);
        var identities = definition.Placements.Select((row, index) =>
            KeyValuePair.Create(row.Slot, instances[index].Id)).ToDictionary();
        if (!definition.GoalTarget.IsFixed)
            identities.Add(definition.Goal.Target, new(checked(first.Value + (ulong)instances.Length)));
        var interactionBody = definition.InteractionTarget is { } targetSlot && identities.TryGetValue(targetSlot, out var targetBody)
            ? targetBody : default;
        var puzzle = new WorkshopPuzzle(definition.Entry.Id, WorkshopPlacementMode.Manual, precision, definition.CarriedInventory(), definition.CreateGoal(identities),
            definition.Primary, definition.Target, definition.Placement,
            InteractionTarget: interactionBody);
        var construction = new WorkshopConstruction(revision, settings with { RunLength = definition.RunLength }, new(instances.ToArray()), puzzle,
            Atmosphere: definition.Atmosphere);
        construction.Validate(supply, bundle, definition);
        return construction;
    }

    /// <summary>The canonical authored solution, using the same instance and connection admission as playable construction.</summary>
    public static WorkshopConstruction CreateSolution(ISupplyQueries supply, IBundleServices bundle, PuzzleId id, ConstructionRevision revision,
        WorkshopCadenceSettings settings, GpuBodyId first, PuzzlePrecision precision) =>
        CreateSolution(Definition(id), supply, bundle, revision, settings, first, precision);

    internal static WorkshopConstruction CreateSolution(PuzzleDefinition definition, ISupplyQueries supply, IBundleServices bundle,
        ConstructionRevision revision, WorkshopCadenceSettings settings, GpuBodyId first, PuzzlePrecision precision)
    {
        var construction = definition.CreateSolution(bundle, revision, settings, first, precision);
        construction.Validate(supply, bundle, definition);
        return construction;
    }

    public static WorkshopConstruction WithInstance(IBundleServices bundle, WorkshopConstruction construction, IWorkshopInstance instance)
    {
        if (!construction.Puzzle.Id.IsAuthored)
            return construction with { Instances = construction.Instances.With(instance) };
        return WithInstance(bundle, Definition(construction.Puzzle.Id), construction, instance);
    }

    internal static WorkshopConstruction WithInstance(IBundleServices bundle, PuzzleDefinition definition,
        WorkshopConstruction construction, IWorkshopInstance instance)
    {
        var row = definition.Inventory.SingleOrDefault(row => row.Part == instance.PartId);
        if (row is null) return construction with { Instances = construction.Instances.With(instance) };
        instance = row.Configure(bundle, instance, construction.Puzzle.Precision);
        var result = construction with { Instances = construction.Instances.With(instance) };
        // The live proposal either retargets to its inventory goal or stages a change
        // that the full authored validator refuses for marked spare stock.
        if (definition.GoalTarget.Use(row) != AuthoredInventoryUse.Ordinary)
            result = result with { Puzzle = result.Puzzle with
            {
                Goal = GoalRoute.Get(result.Puzzle.Goal.Kind).Retarget(result.Puzzle.Goal, instance.Id, definition.Goal)
            } };
        return result;
    }

    public static WorkshopConstruction WithPrecision(ISupplyQueries supply, IBundleServices bundle, WorkshopConstruction construction, PuzzlePrecision precision) =>
        WithPrecision(supply, bundle, Definition(construction.Puzzle.Id), construction, precision);

    internal static WorkshopConstruction WithPrecision(ISupplyQueries supply, IBundleServices bundle, PuzzleDefinition definition,
        WorkshopConstruction construction, PuzzlePrecision precision)
    {
        var sourceIndex = Array.FindIndex(definition.Placements.ToArray(), row => row.Slot == definition.Goal.Source);
        var source = FixtureAnchor(construction);
        var fixtures = definition.CreateInstances(bundle, new(checked(source - (ulong)sourceIndex)), precision);
        var result = construction with { Puzzle = construction.Puzzle with { Precision = precision } };
        foreach (var fixture in fixtures) result = result with { Instances = result.Instances.With(fixture) };
        foreach (var instance in result.Instances.ToArray())
            if (fixtures.All(fixture => fixture.Id != instance.Id)) result = WithInstance(bundle, definition, result, instance);
        result.Validate(supply, bundle, definition);
        return result;
    }

    internal static void Validate(IBundleServices bundle, WorkshopPuzzle puzzle, WorkshopConstruction construction,
        PuzzleDefinition definition)
    {
        PhysicsDeclarationBounds.Range(puzzle.Precision.Value, 0f, 1f);
        var goal = puzzle.Goal.ValidateRoute();
        if (!HasDeclaredSettings(puzzle, construction, definition))
            Reject(WorkshopEditRejection.PuzzleSettings, "Authored puzzle settings changed.");
        var sourceIndex = Array.FindIndex(definition.Placements.ToArray(), row => row.Slot == definition.Goal.Source);
        var source = new GpuBodyId(FixtureAnchor(construction));
        if (source.Value <= (ulong)sourceIndex) Reject(WorkshopEditRejection.FixedPart, "Invalid authored owner range.");
        var first = new GpuBodyId(source.Value - (ulong)sourceIndex);
        var expected = definition.CreateInstances(bundle, first, puzzle.Precision);
        var ids = definition.Placements.Select((row, index) =>
            KeyValuePair.Create(row.Slot, expected[index].Id)).ToDictionary();
        if (!definition.GoalTarget.IsFixed)
            ids.Add(definition.Goal.Target, goal.Target(puzzle.Goal));
        if (definition.CreateGoal(ids) != puzzle.Goal)
            Reject(WorkshopEditRejection.PuzzleSettings, "Authored goal changed.");
        var expectedInteraction = definition.InteractionTarget is { } targetSlot && ids.TryGetValue(targetSlot, out var targetBody)
            ? targetBody : default;
        if (puzzle.InteractionTarget != expectedInteraction)
            Reject(WorkshopEditRejection.PuzzleSettings, "Authored interaction target changed.");
        foreach (var fixture in expected)
        {
            var matches = construction.Instances.Where(instance => instance.Id == fixture.Id).ToArray();
            if (matches.Length != 1 || !matches[0].Equals(fixture))
                Reject(WorkshopEditRejection.FixedPart, "Fixed authored declaration changed.");
        }
        var placed = construction.Instances.Where(instance => expected.All(fixture => fixture.Id != instance.Id)).ToArray();
        ValidateInventory(bundle, definition, puzzle.Precision, placed);
        if (definition.GoalTarget.FirstMarkedPart is { } marked)
        {
            var targets = placed.Where(instance => instance.PartId == marked).ToArray();
            if (targets.Length != 0 && (targets.Length != 1 || targets[0].Id != ids[definition.Goal.Target]))
                Reject(WorkshopEditRejection.PuzzleSettings, "Placed goal owner changed.");
        }
    }

    /// <summary>Whether the machine carries the stock, length of the Run, air and assistance that the puzzle declares.</summary>
    private static bool HasDeclaredSettings(WorkshopPuzzle puzzle, WorkshopConstruction construction, PuzzleDefinition definition) =>
        puzzle.Id == definition.Entry.Id && puzzle.Placement == WorkshopPlacementMode.Manual &&
        puzzle.Inventory == definition.CarriedInventory() &&
        construction.Settings.RunLength == definition.RunLength && construction.Atmosphere == definition.Atmosphere &&
        puzzle.PrimaryAssistance == definition.Primary && puzzle.TargetAssistance == definition.Target &&
        puzzle.PlacementAssistance == definition.Placement;

    private static ulong FixtureAnchor(WorkshopConstruction construction) =>
        GoalRoute.Get(construction.Puzzle.Goal.Kind).Anchor(construction);

    private static void ValidateInventory(IBundleServices bundle, PuzzleDefinition definition, PuzzlePrecision precision, IWorkshopInstance[] placed)
    {
        foreach (var instance in placed)
            if (instance.Locked || !definition.Inventory.Any(row => row.Part == instance.PartId))
                Reject(WorkshopEditRejection.InventoryUnsupported, "Unsupported authored inventory.");
        foreach (var instance in placed)
        {
            var row = definition.Inventory.Single(row => row.Part == instance.PartId);
            if (!instance.Equals(row.Configure(bundle, instance, precision)))
                Reject(WorkshopEditRejection.PuzzleSettings, "Authored inventory assistance changed.");
        }
        foreach (var row in definition.Inventory)
            if (placed.Count(instance => instance.PartId == row.Part) > row.Count)
                Reject(WorkshopEditRejection.InventoryExceeded, "Authored inventory exhausted.");
    }

    private static void Reject(WorkshopEditRejection reason, string message) =>
        throw new WorkshopEditRejectedException(reason, message);

    public static void Install(ICoreServices core, IBundleServices bundle)
    {
        using var stream = typeof(PuzzleCatalogue).Assembly.GetManifestResourceStream("CuriousContraptions.Puzzles.json")
            ?? throw new InvalidDataException("Missing authored puzzle resource.");
        using var reader = new StreamReader(stream);
        _definitions = ReadDefinitions(core, bundle, reader.ReadToEnd()).ToImmutableDictionary();
    }

    /// <summary>Installs admitted <paramref name="definitions"/> as the catalogue until the returned scope is disposed, which restores
    /// the catalogue it replaced, as <see cref="DeclaredPorts"/> scopes a port catalogue.</summary>
    internal static IDisposable Scoped(IReadOnlyDictionary<PuzzleId, PuzzleDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        var scope = new Scope(_definitions);
        _definitions = definitions.ToImmutableDictionary();
        return scope;
    }

    private sealed class Scope(IReadOnlyDictionary<PuzzleId, PuzzleDefinition>? previous) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _definitions = previous;
        }
    }

    internal static Dictionary<PuzzleId, PuzzleDefinition> ReadDefinitions(ICoreServices core, IBundleServices bundle, string json)
    {
        var entries = PuzzleContentReader.ReadIndex(json);
        var definitions = new Dictionary<PuzzleId, PuzzleDefinition>(16);
        foreach (var entry in entries.Where(entry => entry.Availability == PuzzleAvailability.Playable))
        {
            try { definitions.Add(entry.Id, PuzzleDefinitionReader.Parse(core, bundle, entry)); }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException or WireFaultException)
            {
                throw PuzzleContentReader.Invalid(entry.Id.Value, "declaration", error.Message);
            }
        }
        if (definitions.Count == 0) throw new InvalidDataException("Puzzle catalogue has no playable content.");
        if (definitions.Values.Select(value => value.Presentation.Order).Distinct().Count() != definitions.Count)
            throw new InvalidDataException("Duplicate playable puzzle order.");
        return definitions;
    }
}
