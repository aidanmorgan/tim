using Godot;
using System;
using System.Linq;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>Visible adapter for canonical deck support and finite workbench extents (f32 metres).</summary>
public static class Workbench
{
    public readonly record struct RenderBox(Vector3 At, Vector3 HalfExtent);
    public static readonly RenderBox Base = new(new(0, -.7f, 0), new(8.5f, .175f, 5f));
    public static readonly RenderBox Deck = new(
        new(0, WorkshopConstruction.WorkbenchSurface.Value - .03f, 0),
        new(8.4f, .03f, 4.9f));

    /// <summary>The corners of the deck's upper side.</summary>
    public static Vector3[] Corners { get; } = [.. new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) }.Select(side =>
        Deck.At + Deck.HalfExtent * new Vector3(side.Item1, 1, side.Item2))];
    /// <summary>Whether a point lies over the drawn bench top.</summary>
    public static bool Over(Vector3 point) => MathF.Abs(point.X) <= Deck.HalfExtent.X && MathF.Abs(point.Z) <= Deck.HalfExtent.Z;
}
