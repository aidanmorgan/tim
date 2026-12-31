using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CuriousContraptions;

/// <summary>The page in layout units: its size, and what covers the bench on it.</summary>
internal readonly record struct BenchPage(Vector2 Size, ImmutableArray<Rect2> Panels)
{
    /// <summary>Whether the other page has the same size and the same panels, in a list of its own or not.</summary>
    public bool IsSameAs(BenchPage other) => Size == other.Size && Panels.SequenceEqual(other.Panels);

    public bool IsFree(Rect2 place)
    {
        if (!new Rect2(Vector2.Zero, Size).Encloses(place)) return false;
        foreach (var panel in Panels) if (panel.Intersects(place)) return false;
        return true;
    }

    public bool IsFree(Vector2 at)
    {
        if (!new Rect2(Vector2.Zero, Size).HasPoint(at)) return false;
        foreach (var panel in Panels) if (panel.HasPoint(at)) return false;
        return true;
    }
}

/// <summary>A part as it is drawn on the page: its convex outline, and the middle of what can be seen of it, if anything can.</summary>
internal readonly record struct BenchShape(ImmutableArray<Vector2> Outline, Vector2? Middle);

internal enum BenchTarget { Bench, Part, Point }

/// <summary>What a press on the bench means, with the place of the point or part in the list it was asked about.</summary>
internal readonly record struct BenchPress(BenchTarget Target, int Index);

/// <summary>What a press on the bench takes (player-experience.md, rules 2 and 5), and where words at the pointer stand. It knows no part
/// and changes nothing.</summary>
internal static class BenchPoints
{
    /// <summary>A press this near takes a point or a part's middle.</summary>
    public const float Reach = 24;
    /// <summary>Two points no closer than this have places to press that do not overlap.</summary>
    public const float Apart = 2 * Reach;
    /// <summary>The drawn mark reaches this far from its middle to each side.</summary>
    public const float MarkReach = 17;
    /// <summary>Words at the pointer stand this far from it, so that it does not cover them.</summary>
    public const float FingerClear = 28;
    private const int SeenGrid = 12;

    /// <summary>The part as the page shows it. The outline is the convex hull of what is drawn; a part with nothing drawn has none.</summary>
    public static BenchShape Shape(BenchPage page, ImmutableArray<Vector2> outline)
    {
        if (outline.IsEmpty) return new(outline, null);
        var centre = Centroid(outline);
        if (page.IsFree(centre)) return new(outline, centre);
        var low = outline.Aggregate((a, b) => a.Min(b));
        var step = (outline.Aggregate((a, b) => a.Max(b)) - low) / SeenGrid;
        var seen = new List<Vector2>();
        for (var x = 0; x <= SeenGrid; x++)
            for (var y = 0; y <= SeenGrid; y++)
                if (low + step * new Vector2(x, y) is var at && page.IsFree(at) && Contains(outline, at)) seen.Add(at);
        if (seen.Count == 0) return new(outline, null);
        var middle = seen.Aggregate((a, b) => a + b) / seen.Count;
        return new(outline, seen.MinBy(at => at.DistanceSquaredTo(middle)));
    }

    /// <summary>What a press takes: the nearest shown point within reach, else the nearest middle within reach, else the first part under
    /// it, else the bench. Points and parts stand front to back, and at one distance the front one is taken.</summary>
    public static BenchPress Press(Vector2 at, ReadOnlySpan<Vector2> points, ReadOnlySpan<BenchShape> parts)
    {
        BenchPress taken = new(BenchTarget.Bench, 0);
        var nearest = float.PositiveInfinity;
        for (var i = 0; i < points.Length; i++)
            if (at.DistanceTo(points[i]) is var distance && distance <= Reach && distance < nearest)
                (taken, nearest) = (new(BenchTarget.Point, i), distance);
        if (taken.Target == BenchTarget.Point) return taken;
        for (var i = 0; i < parts.Length; i++)
            if (parts[i].Middle is { } middle && at.DistanceTo(middle) is var distance && distance <= Reach && distance < nearest)
                (taken, nearest) = (new(BenchTarget.Part, i), distance);
        if (taken.Target == BenchTarget.Part) return taken;
        for (var i = 0; i < parts.Length; i++) if (Contains(parts[i].Outline, at)) return new(BenchTarget.Part, i);
        return taken;
    }

    /// <summary>Where the words about what a press would take stand: above the pointer, clear of it and of the mark beside it. At the top
    /// edge they stand beside the pointer, on the side with more room, and where neither side holds them below it. A mark farther away does
    /// not draw them from the pointer: they take the first of these places that does not cover it, and only where it leaves none, in a
    /// corner of the page, one past the mark.</summary>
    public static Rect2 AtFinger(Vector2 page, Vector2 finger, Vector2? mark, Vector2 words)
    {
        var at = mark ?? finger;
        var pastMark = PlacesAround(page, finger, finger.Min(at), finger.Max(at), words);
        var places = finger.DistanceTo(at) <= FingerClear ? pastMark : [.. PlacesAround(page, finger, finger, finger, words), .. pastMark];
        var onPage = new Rect2(Vector2.Zero, page).Grow(.01f);
        Rect2[] whole = [.. places.Where(way => onPage.Encloses(way)).DefaultIfEmpty(places[^1])];
        return whole.FirstOrDefault(way => mark is not { } shown || !way.Grow(MarkReach).HasPoint(shown), whole[0]);
    }

    /// <summary>The places for words around the box from low to high, the best first: above it, on the side with more room, on the other, below.</summary>
    private static Rect2[] PlacesAround(Vector2 page, Vector2 finger, Vector2 low, Vector2 high, Vector2 words)
    {
        var place = (finger - words / 2).Clamp(Vector2.Zero, (page - words).Max(Vector2.Zero));
        Rect2 left = new(low.X - FingerClear - words.X, place.Y, words), right = new(high.X + FingerClear, place.Y, words);
        Rect2 above = new(place.X, low.Y - FingerClear - words.Y, words), below = new(place.X, high.Y + FingerClear, words);
        return page.X - high.X >= low.X ? [above, right, left, below] : [above, left, right, below];
    }

    private static Vector2 Centroid(ImmutableArray<Vector2> outline)
    {
        var origin = outline[0];
        var (sum, area) = (Vector2.Zero, 0f);
        for (var i = 1; i + 1 < outline.Length; i++)
        {
            var (a, b) = (outline[i] - origin, outline[i + 1] - origin);
            var part = a.Cross(b);
            (sum, area) = (sum + (a + b) / 3 * part, area + part);
        }
        // A part seen as a line or a dot has no area.
        return Mathf.Abs(area) < 1e-3f ? outline.Aggregate((a, b) => a + b) / outline.Length : origin + sum / area;
    }

    /// <summary>Whether a place is inside a convex outline. An outline without area contains nothing.</summary>
    private static bool Contains(ImmutableArray<Vector2> outline, Vector2 at)
    {
        var (left, right) = (false, false);
        for (var i = 0; i < outline.Length; i++)
        {
            var side = (outline[(i + 1) % outline.Length] - outline[i]).Cross(at - outline[i]);
            left |= side > 0;
            right |= side < 0;
        }
        return left != right;
    }
}
