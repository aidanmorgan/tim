using Godot;
using System;
using System.Collections.Generic;

namespace CuriousContraptions;

/// <summary>Where the camera looks and how high its picture is, so that everything named stands inside the free part of the page.</summary>
internal readonly record struct OpeningView(Vector3 Focus, float Height)
{
    private const float Lowest = 13.8f, Highest = 22f, Margin = 1.06f;

    /// <summary><paramref name="view"/> is the camera's turn: X to the right and Y up on the page.</summary>
    public static OpeningView Of(Basis view, IReadOnlyCollection<Vector3> shown, PageLayout layout)
    {
        if (shown.Count == 0) throw new ArgumentException("An opening view needs something to show.", nameof(shown));
        var (low, high) = (Vector2.Inf, -Vector2.Inf);
        foreach (var point in shown)
        {
            var at = new Vector2(point.Dot(view.X), point.Dot(view.Y));
            (low, high) = (low.Min(at), high.Max(at));
        }
        var size = (high - low) * Margin / layout.Bench.Size * layout.Page.Y;
        var middle = (low + high) / 2;
        return new(view.X * middle.X + view.Y * middle.Y, Mathf.Clamp(Mathf.Max(size.X, size.Y), Lowest, Highest));
    }
}
