using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CuriousContraptions;

/// <summary>The page in layout units: its size, and what covers the bench on it.</summary>
internal readonly record struct BenchPage(Vector2 Size, ImmutableArray<Rect2> Panels)
{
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

/// <summary>A socket to show: where it is on the page, and the size its written name takes.</summary>
internal readonly record struct SocketView(Vector2 Socket, Vector2 Name);

/// <summary>A point that stands on the page with its name: the place of its socket among the sockets shown, and where both stand.</summary>
internal readonly record struct StandingPoint(int Socket, Vector2 At, Rect2 Name);

/// <summary>How the sockets of one part are shown: as points with their names, or in a list that stands for all of them and scrolls where
/// it is lower than its rows. <paramref name="Looks"/> counts the places that were looked at.</summary>
internal readonly record struct PointLayout(Vector2? Middle, ImmutableArray<StandingPoint> Points, Rect2? List, int Looks);

internal enum BenchTarget { Bench, Part, Point }

/// <summary>What a press on the bench means, with the place of the point or part in the list it was asked about.</summary>
internal readonly record struct BenchPress(BenchTarget Target, int Index);

/// <summary>Where the points of a part stand on the page and what a press takes (player-experience.md, rules 1 and 2). It knows no part
/// and changes nothing.</summary>
internal static class BenchPoints
{
    /// <summary>A finger is twice this wide: a press this near takes a point or a part's middle.</summary>
    public const float Reach = 24;
    /// <summary>Two points no closer than this have places to press that do not overlap.</summary>
    public const float Apart = 2 * Reach;
    /// <summary>The drawn mark reaches this far from its middle to each side.</summary>
    public const float MarkReach = 17;
    public const float RowHeight = 40;
    /// <summary>Words at the finger stand this far from its middle, so that it does not cover them.</summary>
    public const float FingerClear = 28;
    private const float OutsideOutline = 20, NameGap = 4, Gap = 8, ListWidth = 200, UnderTopRow = 60;
    private const int Directions = 36, Rings = 8, SeenGrid = 12;
    // A point leaves its socket's side before it leaves the outline, and leaves the outline before it covers another part's middle.
    // It stays in its direction until another is better by more than Settled degrees.
    private const float RingCost = 200, CoverCost = 10_000, Settled = 15;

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

    /// <summary>How the sockets of a part are shown when it is selected and when a movement of the view has ended: every point with its
    /// name, or the list alone. <paramref name="others"/> are the middles of the other parts, <paramref name="standing"/> the points of
    /// another part that stand on the page, <paramref name="low"/> the upper edge of the controls at the bottom, and
    /// <paramref name="shown"/> how the part is shown already.</summary>
    public static PointLayout Place(BenchPage page, float low, BenchShape part, ReadOnlySpan<SocketView> sockets,
        ReadOnlySpan<Vector2> others, ReadOnlySpan<Vector2> standing, PointLayout? shown = null)
    {
        var looks = 0;
        var points = Stand(page, part, sockets, others, standing, shown, ref looks);
        return points.Length == sockets.Length
            ? new(part.Middle, points, null, looks)
            : new(part.Middle, [], ListPlace(page, low, sockets.Length, part.Middle, standing, ref looks), looks);
    }

    /// <summary>How they are shown while the view moves: in the same form. A list keeps its place; a point without room is left out
    /// until the movement ends.</summary>
    public static PointLayout Follow(BenchPage page, BenchShape part, ReadOnlySpan<SocketView> sockets,
        ReadOnlySpan<Vector2> others, ReadOnlySpan<Vector2> standing, PointLayout shown)
    {
        var looks = 0;
        return shown.List.HasValue
            ? shown with { Middle = part.Middle, Looks = 0 }
            : new(part.Middle, Stand(page, part, sockets, others, standing, shown, ref looks), null, looks);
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

    /// <summary>Where the words about what a press would take stand: above the finger, clear of it and of the mark beside it. At the top edge
    /// they stand beside the finger, on the side with more room, and where neither side holds them below it.</summary>
    public static Rect2 AtFinger(Vector2 page, Vector2 finger, Vector2? mark, Vector2 words)
    {
        var (low, high) = mark is { } at ? (finger.Min(at), finger.Max(at)) : (finger, finger);
        var place = (finger - words / 2).Clamp(Vector2.Zero, (page - words).Max(Vector2.Zero));
        if (low.Y - FingerClear - words.Y is var above && above >= 0) return new(new(place.X, above), words);
        var (left, right) = (low.X - FingerClear, page.X - high.X - FingerClear);
        if (Mathf.Max(left, right) < words.X) return new(new(place.X, high.Y + FingerClear), words);
        return new(new(right >= left ? high.X + FingerClear : left - words.X, place.Y), words);
    }

    private readonly record struct FreePlace(Vector2 At, float Direction, float Cost);

    /// <summary>The points that find room, each with its name. The sockets choose one after the other the cheapest place that is left for
    /// both, and none chooses twice, so the work grows with their number.</summary>
    private static ImmutableArray<StandingPoint> Stand(BenchPage page, BenchShape part, ReadOnlySpan<SocketView> sockets,
        ReadOnlySpan<Vector2> others, ReadOnlySpan<Vector2> standing, PointLayout? shown, ref int looks)
    {
        if (part.Middle is not { } middle) return [];
        var free = FreePlaces(page, part.Outline, middle, others, standing);
        var points = ImmutableArray.CreateBuilder<StandingPoint>(sockets.Length);
        var taken = new List<Rect2>(standing.Length + 2 * sockets.Length);
        foreach (var at in standing) taken.Add(Mark(at));
        for (var socket = 0; socket < sockets.Length; socket++)
        {
            var side = sockets[socket].Socket - middle;
            // A socket behind the middle of its part has no side: its point stands above.
            var wanted = side.LengthSquared() < 1 ? -Mathf.Pi / 2 : side.Angle();
            var settled = Direction(shown, socket);
            (StandingPoint? best, var least) = (null, float.PositiveInfinity);
            foreach (var place in free)
            {
                looks++;
                var cost = place.Cost + Mathf.RadToDeg(Mathf.Abs(Mathf.AngleDifference(wanted, place.Direction)));
                if (settled is { } kept && Mathf.Abs(Mathf.AngleDifference(kept, place.Direction)) < Mathf.Pi / Directions) cost -= Settled;
                if (cost >= least || Crowded(place.At, points) || Overlaps(taken, Mark(place.At))) continue;
                if (NamePlace(page, taken, place.At, place.At.X >= middle.X, sockets[socket].Name) is { } name)
                    (best, least) = (new(socket, place.At, name), cost);
            }
            if (best is not { } point) continue;
            points.Add(point);
            taken.Add(Mark(point.At));
            taken.Add(point.Name);
        }
        return points.ToImmutable();
    }

    private static Rect2 Mark(Vector2 at) => new(at - new Vector2(MarkReach, MarkReach), new(2 * MarkReach, 2 * MarkReach));

    private static List<FreePlace> FreePlaces(BenchPage page, ImmutableArray<Vector2> outline, Vector2 middle,
        ReadOnlySpan<Vector2> others, ReadOnlySpan<Vector2> standing)
    {
        var places = new List<FreePlace>(Directions * Rings);
        for (var turn = 0; turn < Directions; turn++)
        {
            var direction = Mathf.Tau * turn / Directions;
            var ray = Vector2.FromAngle(direction);
            var distance = Mathf.Max(Apart, Edge(outline, middle, ray) + OutsideOutline);
            for (var ring = 0; ring < Rings; ring++)
            {
                var at = middle + ray * (distance + ring * Reach);
                if (!page.IsFree(Mark(at)) || Near(at, standing, Apart) != 0) continue;
                places.Add(new(at, direction, ring * RingCost + Near(at, others, Reach) * CoverCost));
            }
        }
        return places;
    }

    private static bool Crowded(Vector2 at, ImmutableArray<StandingPoint>.Builder points)
    {
        foreach (var point in points) if (at.DistanceTo(point.At) < Apart) return true;
        return false;
    }

    private static Rect2? NamePlace(BenchPage page, List<Rect2> taken, Vector2 point, bool right, Vector2 size)
    {
        foreach (var name in Sides(point, right, size)) if (page.IsFree(name) && !Overlaps(taken, name)) return name;
        return null;
    }

    private static float? Direction(PointLayout? shown, int socket)
    {
        if (shown is { Middle: { } middle } layout)
            foreach (var point in layout.Points) if (point.Socket == socket) return (point.At - middle).Angle();
        return null;
    }

    private static int Near(Vector2 at, ReadOnlySpan<Vector2> places, float reach)
    {
        var count = 0;
        foreach (var place in places) if (at.DistanceTo(place) < reach) count++;
        return count;
    }

    private static bool Overlaps(List<Rect2> taken, Rect2 place)
    {
        foreach (var other in taken) if (other.Intersects(place)) return true;
        return false;
    }

    /// <summary>Away from the part, above, below, towards the part.</summary>
    private static Rect2[] Sides(Vector2 point, bool right, Vector2 size)
    {
        const float clear = MarkReach + NameGap;
        Rect2 Beside(bool toRight) => new(point + new Vector2(toRight ? clear : -clear - size.X, -size.Y / 2), size);
        return [Beside(right), new(point + new Vector2(-size.X / 2, -clear - size.Y), size), new(point + new Vector2(-size.X / 2, clear), size), Beside(!right)];
    }

    /// <summary>The highest list, and then the lowest place for it, that covers neither the part's middle nor a standing point. Where no
    /// place is clear it is one row high, to cover little: standing points, and where the panels leave no room a panel. It never covers
    /// the middle: it is less than half as wide as the page, so one side is always clear of it.</summary>
    private static Rect2 ListPlace(BenchPage page, float low, int count, Vector2? middle, ReadOnlySpan<Vector2> standing, ref int looks)
    {
        var width = Mathf.Min(ListWidth, page.Size.X / 2 - Gap - MarkReach);
        var room = Mathf.Max(RowHeight, low - Gap - UnderTopRow);
        Vector2[] part = middle is { } shown ? [shown] : [];
        var farther = middle is { } at && at.X < page.Size.X / 2 ? page.Size.X - Gap - width : Gap;
        return ClearPlace(page, low, width, Mathf.Clamp((int)(room / RowHeight), 1, count), [.. part, .. standing], middle, ref looks) ??
            ClearPlace(page, low, width, 1, part, middle, ref looks) ??
            new(farther, Mathf.Max(0, low - Gap - RowHeight), width, RowHeight);
    }

    /// <summary>The highest list, and then the lowest place for it, that is clear of all these points; of two sides the one farther from the
    /// part. A clear list can be moved down, and to one side, until something stops it. So if any place is clear, one is that touches a
    /// panel, a point or the edge of its room on both axes, and no other place is looked at. Room to a panel is kept where there is any.</summary>
    private static Rect2? ClearPlace(BenchPage page, float low, float width, int most, Vector2[] points, Vector2? middle, ref int looks)
    {
        for (var rows = most; rows > 0; rows--)
            foreach (var gap in (ReadOnlySpan<float>)[Gap, 0])
            {
                var size = new Vector2(width, rows * RowHeight);
                var lowest = low - gap - size.Y;
                var lefts = page.Panels.SelectMany(panel => new[] { panel.End.X + gap, panel.Position.X - gap - width })
                    .Concat(points.SelectMany(at => new[] { at.X + MarkReach, at.X - MarkReach - width })).Append(gap).Append(page.Size.X - gap - width)
                    .Distinct().OrderByDescending(left => middle is { } part ? Mathf.Abs(left + width / 2 - part.X) : -left).ToArray();
                var tops = page.Panels.Select(panel => panel.Position.Y - gap - size.Y).Concat(points.Select(at => at.Y - MarkReach - size.Y))
                    .Append(lowest).Where(top => top >= UnderTopRow && top <= lowest).Distinct().OrderDescending().ToArray();
                foreach (var top in tops)
                    foreach (var left in lefts)
                    {
                        looks++;
                        var list = new Rect2(new(left, top), size);
                        // Rounding must not lose a place that touches: a little less than the gap, and than a mark.
                        if (!page.IsFree(list.Grow(gap * .9f))) continue;
                        var clear = list.Grow(MarkReach - .5f);
                        if (!points.Any(clear.HasPoint)) return list;
                    }
            }
        return null;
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

    /// <summary>How far the outline reaches from a place inside it in one direction.</summary>
    private static float Edge(ImmutableArray<Vector2> outline, Vector2 from, Vector2 ray)
    {
        var reach = 0f;
        for (var i = 0; i < outline.Length; i++)
        {
            var start = outline[i] - from;
            var edge = outline[(i + 1) % outline.Length] - outline[i];
            var turn = ray.Cross(edge);
            if (Mathf.Abs(turn) < 1e-6f) continue;
            var (along, across) = (start.Cross(edge) / turn, start.Cross(ray) / turn);
            if (across is >= 0 and <= 1) reach = Mathf.Max(reach, along);
        }
        return reach;
    }
}
