using CuriousContraptions.Abstractions;
using CuriousContraptions.Bundle;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace CuriousContraptions.Gpu;

/// <summary>Immutable authored Workshop composition; parts compile declarations for the shared engine.</summary>
public readonly record struct WorkshopConstruction(ConstructionRevision Revision, WorkshopCadenceSettings Settings, WorkshopInstances Instances, WorkshopPuzzle Puzzle = default, WorkshopConnections Connections = null!,
    AtmospherePreset Atmosphere = AtmospherePreset.Standard)
{
    public WorkshopConstruction WithInstance(IBundleServices bundle, IWorkshopInstance instance) =>
        PuzzleCatalogue.WithInstance(bundle, this, instance);
    public WorkshopConnections Connections { get; init; } = Connections ?? WorkshopConnections.Empty;
    public WorkshopConstruction WithoutInstance(GpuBodyId id) => this with { Instances = Instances.Without(id), Connections = Connections.Without(id) };
    public static Acceleration Gravity => new(9.81f);
    public static Metres WorkbenchSurface => new(-0.46f);
    public void Validate(ISupplyQueries supply, IBundleServices bundle) => Validate(supply, bundle, null);

    internal void Validate(ISupplyQueries supply, IBundleServices bundle, PuzzleDefinition? definition)
    {
        if (Revision.Value == 0) throw new ArgumentException("Construction revision must be nonzero.");
        Settings.Validate();
        _ = AtmosphereBoundary.For(Atmosphere);
        ArgumentNullException.ThrowIfNull(Instances);
        Instances.Validate(bundle); ArgumentNullException.ThrowIfNull(Connections);
        ConnectionAdmission.Require(supply, Instances, Connections, PuzzleCatalogue.AllowsConnections(Puzzle, definition));
        if (!Settings.RunLength.AdmitsHold(Puzzle.Goal.MinimumDuration))
            throw new AdmissionRefusedException(AdmissionRefusal.GoalHoldNotShorterThanRun);
        Puzzle.Validate(bundle, this, definition);
    }
}

/// <summary>The colour role of a solid of the bench; the page gives each its palette colour.</summary>
public enum WorkbenchColour : byte { Base, Deck, Stud }

/// <summary>One solid of the bench, level, with its middle at <paramref name="At"/> in the world (m): a sphere of
/// <paramref name="Radius"/> or a box of <paramref name="HalfExtents"/>.</summary>
public readonly record struct WorkbenchSolid(ColliderShapeKind Kind, MetreVector At, Metres Radius, MetreVector HalfExtents, WorkbenchColour Colour);

/// <summary>The bench: the one list of its solids. The compiler makes a collider of each row and the page draws the same rows, so the bench
/// is solid exactly where it is seen.</summary>
public static class WorkbenchSolids
{
    private const float StudX = 8f, StudZ = 4.5f;

    /// <summary>The board that the parts stand on; its top is the bench surface.</summary>
    public static WorkbenchSolid Deck { get; } = Box(WorkshopConstruction.WorkbenchSurface.Value, new(8.4f, .03f, 4.9f), WorkbenchColour.Deck);
    /// <summary>The wooden block under the deck, which it touches.</summary>
    public static WorkbenchSolid Base { get; } = Box(Deck.At.Y - Deck.HalfExtents.Y, new(8.5f, .175f, 5f), WorkbenchColour.Base);
    public static ImmutableArray<WorkbenchSolid> Rows { get; } =
        [Deck, Base, Stud(-StudX, -StudZ), Stud(-StudX, StudZ), Stud(StudX, -StudZ), Stud(StudX, StudZ)];
    /// <summary>The height of the bench's lowest face: what is wholly below it has left the bench.</summary>
    public static Metres Underside => new(Base.At.Y - Base.HalfExtents.Y);

    private static WorkbenchSolid Box(float top, MetreVector half, WorkbenchColour colour) =>
        new(ColliderShapeKind.Box, new(0f, top - half.Y, 0f), default, half, colour);
    private static WorkbenchSolid Stud(float x, float z) =>
        new(ColliderShapeKind.Sphere, new(x, -.43f, z), new(.09f), default, WorkbenchColour.Stud);
}

/// <summary>Canonical f32 authoring helpers; external adapters validate and narrow before calling.</summary>
public static class WorkshopInput
{
    public static WorkshopGenericInstance Generic(IBundleServices bundle, PartId partId, GpuBodyId id, float x, float y, float z,
        float qx, float qy, float qz, float qw, InstanceParameterCollection? parameters = null)
    {
        var px = Position(x); var py = Position(y); var pz = Position(z);
        var result = new WorkshopGenericInstance(partId, id, new(px.Cell, py.Cell, pz.Cell), new(px.Local, py.Local, pz.Local),
            CanonicalRotation.Normalize(Rotation(qx), Rotation(qy), Rotation(qz), Rotation(qw)))
            { Parameters = parameters ?? InstanceParameterCollection.Defaults(partId) };
        result.Validate(bundle); return result;
    }
    internal static (int Cell, float Local) Position(float metres)
    {
        if (!float.IsFinite(metres) || metres < -64 || metres > 64)
            throw new ArgumentOutOfRangeException(nameof(metres));
        var cells = metres * 16;
        var cell = checked((int)MathF.Floor(cells + 0.5f));
        var local = (float)(cells - cell);
        if (local == .5f) { cell++; local = -.5f; }
        return (cell, local);
    }

    private static float Rotation(float value)
    {
        if (!float.IsFinite(value) || value < -1 || value > 1)
            throw new ArgumentOutOfRangeException(nameof(value));
        return (float)value;
    }
}
