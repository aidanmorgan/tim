using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CuriousContraptions;

/// <summary>The page in layout units: its size, and what covers the bench on it.</summary>
internal readonly record struct BenchPage(Vector2 Size, ImmutableArray<Rect2> Panels)
{
    public bool IsFree(Rect2 place) => new Rect2(Vector2.Zero, Size).Encloses(place) && !Panels.Any(panel => panel.Intersects(place));
    public bool IsFree(Vector2 at) => new Rect2(Vector2.Zero, Size).HasPoint(at) && !Panels.Any(panel => panel.HasPoint(at));
    public BenchPage With(Rect2 panel) => this with { Panels = Panels.Add(panel) };
}

/// <summary>A part as it is drawn on the page: its convex outline, and the middle of what can be seen of it, if anything can.</summary>
internal readonly record struct BenchShape(ImmutableArray<Vector2> Outline, Vector2? Middle);

/// <summary>A socket to show: where it is on the page, and the size its written name takes.</summary>
internal readonly record struct SocketView(Vector2 Socket, Vector2 Name);

/// <summary>Where the points of one part stand, in the order of its sockets. Either every name has its place beside its point, or none
/// has and <see cref="Rows"/> lists the points above the tools.</summary>
internal readonly record struct PointLayout(Vector2 Middle, ImmutableArray<Vector2> Points, ImmutableArray<Rect2> Names, ImmutableArray<Rect2> Rows);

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
    private const float OutsideOutline = 20, NameGap = 4, Gap = 8, ListColumn = 200, LowPage = 500, UnderTopRow = 60;
    private const int Directions = 36, NearRings = 5, FarRings = 40, SeenGrid = 24;
    // A point leaves its socket's side before it leaves the outline, and leaves the outline before it covers another part's middle.
    private const float RingCost = 200, CoverCost = 10_000;

    /// <summary>The part as the page shows it. The outline is the convex hull of what is drawn.</summary>
    public static BenchShape Shape(BenchPage page, ImmutableArray<Vector2> outline)
    {
        var centre = Centroid(outline);
        if (page.IsFree(centre)) return new(outline, centre);
        var low = outline.Aggregate((a, b) => a.Min(b));
        var step = (outline.Aggregate((a, b) => a.Max(b)) - low) / SeenGrid;
        var seen = new List<Vector2>();
        for (var x = 0; x <= SeenGrid; x++)
            for (var y = 0; y <= SeenGrid; y++)
                if (low + step * new Vector2(x, y) is var at && Contains(outline, at) && page.IsFree(at)) seen.Add(at);
        if (seen.Count == 0) return new(outline, null);
        var middle = seen.Aggregate((a, b) => a + b) / seen.Count;
        return new(outline, seen.MinBy(at => at.DistanceSquaredTo(middle)));
    }

    /// <summary>The points of a part that can be seen, their names, or the list in place of the names. <paramref name="others"/> are the
    /// middles of the other parts, <paramref name="standing"/> the points that already stand on the page, and
    /// <paramref name="toolsTop"/> the upper edge of the tools the list stands above. Null when the points have no room at all.</summary>
    public static PointLayout? Place(BenchPage page, float toolsTop, BenchShape part, ReadOnlySpan<SocketView> sockets,
        ReadOnlySpan<Vector2> others, ReadOnlySpan<Vector2> standing)
    {
        if (part.Middle is not { } middle) return null;
        if (Points(page, part.Outline, middle, sockets, others, standing) is { } points &&
            Names(page, middle, points, sockets, standing) is { } names)
            return new(middle, points, names, []);
        var rows = Rows(page, toolsTop, sockets.Length);
        var beside = page.With(rows.Aggregate((a, b) => a.Merge(b)));
        var left = Shape(beside, part.Outline).Middle ?? middle;
        return Points(beside, part.Outline, left, sockets, others, standing) is { } listed ? new(left, listed, [], rows) : null;
    }

    /// <summary>What a press takes: the nearest shown point within reach, else the nearest middle within reach, else the first part under
    /// it, else the bench. <paramref name="parts"/> stand front to back.</summary>
    public static BenchPress Press(Vector2 at, ReadOnlySpan<Vector2> points, ReadOnlySpan<BenchShape> parts)
    {
        BenchPress taken = new(BenchTarget.Bench, 0);
        var nearest = Reach;
        for (var i = 0; i < points.Length; i++)
            if (at.DistanceTo(points[i]) is var distance && distance <= nearest) (taken, nearest) = (new(BenchTarget.Point, i), distance);
        if (taken.Target == BenchTarget.Point) return taken;
        for (var i = 0; i < parts.Length; i++)
            if (parts[i].Middle is { } middle && at.DistanceTo(middle) is var distance && distance <= nearest)
                (taken, nearest) = (new(BenchTarget.Part, i), distance);
        if (taken.Target == BenchTarget.Part) return taken;
        for (var i = 0; i < parts.Length; i++) if (Contains(parts[i].Outline, at)) return new(BenchTarget.Part, i);
        return taken;
    }

    private readonly record struct Candidate(Vector2 At, float Cost);

    private static ImmutableArray<Vector2>? Points(BenchPage page, ImmutableArray<Vector2> outline, Vector2 middle,
        ReadOnlySpan<SocketView> sockets, ReadOnlySpan<Vector2> others, ReadOnlySpan<Vector2> standing)
    {
        // Nearly always the points find room near the part. Beside an edge or a panel they may have to stand farther off.
        for (var rings = NearRings; rings <= FarRings; rings *= 2)
            if (Points(FreePlaces(page, outline, middle, others, standing, rings), middle, sockets) is { } points) return points;
        return null;
    }

    private static ImmutableArray<Vector2>? Points(List<(Candidate Place, float Direction)> free, Vector2 middle, ReadOnlySpan<SocketView> sockets)
    {
        var choices = new Candidate[sockets.Length][];
        for (var i = 0; i < choices.Length; i++)
        {
            var side = sockets[i].Socket - middle;
            // A socket behind the middle of its part has no side: its point stands above.
            var wanted = side.LengthSquared() < 1 ? -Mathf.Pi / 2 : side.Angle();
            choices[i] = [.. free.Select(place => place.Place with
            {
                Cost = place.Place.Cost + Mathf.RadToDeg(Mathf.Abs(Mathf.AngleDifference(wanted, place.Direction)))
            }).OrderBy(choice => choice.Cost)];
            if (choices[i].Length == 0) return null;
        }
        var search = new Search(choices);
        search.Run(0, 0);
        return search.Best is { } best ? [.. best] : null;
    }

    private static List<(Candidate Place, float Direction)> FreePlaces(BenchPage page, ImmutableArray<Vector2> outline, Vector2 middle,
        ReadOnlySpan<Vector2> others, ReadOnlySpan<Vector2> standing, int rings)
    {
        var mark = new Vector2(MarkReach, MarkReach);
        var places = new List<(Candidate, float)>();
        for (var turn = 0; turn < Directions; turn++)
        {
            var direction = Mathf.Tau * turn / Directions;
            var ray = Vector2.FromAngle(direction);
            var distance = Mathf.Max(Apart, Edge(outline, middle, ray) + OutsideOutline);
            for (var ring = 0; ring < rings; ring++)
            {
                var at = middle + ray * (distance + ring * Reach);
                if (!page.IsFree(new Rect2(at - mark, 2 * mark)) || Near(at, standing, Apart) != 0) continue;
                places.Add((new(at, ring * RingCost + Near(at, others, Reach) * CoverCost), direction));
            }
        }
        return places;
    }

    private static int Near(Vector2 at, ReadOnlySpan<Vector2> places, float reach)
    {
        var count = 0;
        foreach (var place in places) if (at.DistanceTo(place) < reach) count++;
        return count;
    }

    /// <summary>The cheapest places for all sockets together. Each socket's choices are in the order of their cost, so a branch ends as
    /// soon as it cannot become better than the best found.</summary>
    private sealed class Search(Candidate[][] choices)
    {
        private readonly Vector2[] _placed = new Vector2[choices.Length];
        private float _cost = float.PositiveInfinity;
        public Vector2[]? Best { get; private set; }

        public void Run(int socket, float spent)
        {
            if (socket == choices.Length)
            {
                (_cost, Best) = (spent, [.. _placed]);
                return;
            }
            var rest = 0f;
            for (var later = socket + 1; later < choices.Length; later++) rest += choices[later][0].Cost;
            foreach (var choice in choices[socket])
            {
                if (spent + choice.Cost + rest >= _cost) return;
                if (Near(choice.At, _placed.AsSpan(0, socket), Apart) != 0) continue;
                _placed[socket] = choice.At;
                Run(socket + 1, spent + choice.Cost);
            }
        }
    }

    /// <summary>A place for every name, or null when one finds none.</summary>
    private static ImmutableArray<Rect2>? Names(BenchPage page, Vector2 middle, ImmutableArray<Vector2> points,
        ReadOnlySpan<SocketView> sockets, ReadOnlySpan<Vector2> standing)
    {
        var mark = new Vector2(MarkReach, MarkReach);
        Rect2[] marks = [.. points.Concat(standing.ToArray()).Select(point => new Rect2(point - mark, 2 * mark))];
        var choices = new Rect2[points.Length][];
        for (var i = 0; i < choices.Length; i++)
            choices[i] = [.. Sides(points[i], points[i].X >= middle.X, sockets[i].Name)
                .Where(name => page.IsFree(name) && !marks.Any(other => other.Intersects(name)))];
        var names = new Rect2[points.Length];
        return Fits(0) ? [.. names] : null;

        bool Fits(int index)
        {
            if (index == names.Length) return true;
            foreach (var name in choices[index])
            {
                if (names.AsSpan(0, index).ToArray().Any(other => other.Intersects(name))) continue;
                names[index] = name;
                if (Fits(index + 1)) return true;
            }
            return false;
        }
    }

    /// <summary>Away from the part, above, below, towards the part.</summary>
    private static Rect2[] Sides(Vector2 point, bool right, Vector2 size)
    {
        const float clear = MarkReach + NameGap;
        Rect2 Beside(bool toRight) => new(point + new Vector2(toRight ? clear : -clear - size.X, -size.Y / 2), size);
        return [Beside(right), new(point + new Vector2(-size.X / 2, -clear - size.Y), size), new(point + new Vector2(-size.X / 2, clear), size), Beside(!right)];
    }

    private static ImmutableArray<Rect2> Rows(BenchPage page, float toolsTop, int count)
    {
        var fitting = Mathf.Max(1, (int)((toolsTop - Gap - UnderTopRow) / RowHeight));
        var columns = (count + fitting - 1) / fitting;
        var width = Mathf.Min(ListColumn, (page.Size.X - 2 * Gap) / columns);
        var high = Mathf.Min(count, fitting);
        // On a low page the parts stand in the middle and there is room beside them.
        var left = page.Size.Y < LowPage ? Gap : (page.Size.X - width * columns) / 2;
        var corner = new Vector2(left, toolsTop - Gap - high * RowHeight);
        return [.. Enumerable.Range(0, count).Select(i =>
            new Rect2(corner + new Vector2(i / high * width, i % high * RowHeight), new Vector2(width, RowHeight)))];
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

    private static bool Contains(ImmutableArray<Vector2> outline, Vector2 at)
    {
        var (left, right) = (false, false);
        for (var i = 0; i < outline.Length; i++)
        {
            var side = (outline[(i + 1) % outline.Length] - outline[i]).Cross(at - outline[i]);
            left |= side > 0;
            right |= side < 0;
        }
        return !(left && right);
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
