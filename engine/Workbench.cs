using Godot;
using System;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>The picture of the bench: the rows of <see cref="WorkbenchSolids"/>, which are also its solids.</summary>
public static class Workbench
{
    /// <summary>Draws every solid of the bench under <paramref name="stage"/>.</summary>
    public static void Draw(Node3D stage)
    {
        foreach (var solid in WorkbenchSolids.Rows)
        {
            var (at, colour) = (Vector(solid.At), Colour(solid.Colour));
            _ = solid.Kind switch
            {
                ColliderShapeKind.Box => WorkshopArtwork.Box(stage, Vector(solid.HalfExtents) * 2, colour, at),
                ColliderShapeKind.Sphere => WorkshopArtwork.Sphere(stage, solid.Radius.Value, colour, at),
                ColliderShapeKind.Plane or ColliderShapeKind.Cylinder or ColliderShapeKind.Tube or ColliderShapeKind.Torus or
                    ColliderShapeKind.Frustum or _ => throw new InvalidOperationException($"The bench has no picture for a {solid.Kind}.")
            };
        }
    }

    /// <summary>The corners of the deck's upper side.</summary>
    public static Vector3[] Corners { get; } = [.. new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) }.Select(side =>
        Vector(WorkbenchSolids.Deck.At) + Vector(WorkbenchSolids.Deck.HalfExtents) * new Vector3(side.Item1, 1, side.Item2))];

    /// <summary>A place inside the wood, where nothing is seen.</summary>
    public static Vector3 Inside { get; } = Vector(WorkbenchSolids.Base.At);

    /// <summary>Whether a point lies over the bench top.</summary>
    public static bool Over(Vector3 point) => MathF.Abs(point.X) <= WorkbenchSolids.Deck.HalfExtents.X &&
        MathF.Abs(point.Z) <= WorkbenchSolids.Deck.HalfExtents.Z;

    /// <summary>A way along the bench from its middle, no longer than to its edge. So far can the camera go, and some of the bench stays on the
    /// page.</summary>
    public static Vector3 Within(Vector3 way) => new(Mathf.Clamp(way.X, -WorkbenchSolids.Deck.HalfExtents.X, WorkbenchSolids.Deck.HalfExtents.X), 0,
        Mathf.Clamp(way.Z, -WorkbenchSolids.Deck.HalfExtents.Z, WorkbenchSolids.Deck.HalfExtents.Z));

    private static Vector3 Vector(MetreVector value) => new(value.X, value.Y, value.Z);

    private static Color Colour(WorkbenchColour role) => role switch
    {
        WorkbenchColour.Base => new("#b77c42"),
        WorkbenchColour.Deck => new("#ead39b"),
        WorkbenchColour.Stud => new("#9c743f"),
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "The bench has no such colour.")
    };
}
