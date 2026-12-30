using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CuriousContraptions;

/// <summary>A socket of the taken tool's kind: the number of its part, and where it is on the page.</summary>
internal readonly record struct SocketSpot(int Part, Vector2 At);

/// <summary>A mark on the page: the sockets it stands for, by their places in the list, and its middle.</summary>
internal readonly record struct SocketMark(ImmutableArray<int> Sockets, Vector2 At);

/// <summary>Where the marks of the sockets stand (player-experience.md, rule 1.5): on their sockets, and apart where they would be too
/// close to be pressed one by one. It knows no part.</summary>
internal static class SocketMarks
{
    /// <summary>A mark stands no farther from its socket than this, unless the player has asked for the points of its part.</summary>
    public const float Farthest = 2 * BenchPoints.Apart;
    private const float FarthestOfSpread = 2.5f * Farthest, Step = BenchPoints.Reach / 2, NameGap = 4;
    private const int Directions = 24;

    /// <summary>The marks of all sockets that can be seen. A part whose points find no room gets one mark for all of them, except the
    /// part that is <paramref name="spread"/>.</summary>
    public static ImmutableArray<SocketMark> Place(BenchPage page, ReadOnlySpan<SocketSpot> sockets, int? spread = null)
    {
        var seen = new List<int>(sockets.Length);
        var wishes = new Places();
        for (var i = 0; i < sockets.Length; i++)
            if (page.IsFree(sockets[i].At)) { seen.Add(i); wishes.Add(sockets[i].At); }
        // The player looks at the points of the spread part. A socket with nothing beside it keeps its place.
        var order = new List<(int Socket, int Rank)>(seen.Count);
        foreach (var i in seen) order.Add((i, sockets[i].Part == spread ? 0 : wishes.Near(sockets[i].At) == 1 ? 1 : 2));
        var (standing, places, alone) = (new Dictionary<int, Vector2>(seen.Count), new Places(), new HashSet<int>());
        foreach (var (socket, rank) in order.OrderBy(one => one.Rank))
        {
            var (part, wish) = sockets[socket];
            if (alone.Contains(part)) continue;
            if (Room(page, places, wish, rank == 0 ? FarthestOfSpread : Farthest) is not { } at)
            {
                alone.Add(part);
                continue;
            }
            standing.Add(socket, at);
            places.Add(at);
        }
        var marks = ImmutableArray.CreateBuilder<SocketMark>(seen.Count);
        foreach (var i in seen) if (!alone.Contains(sockets[i].Part)) marks.Add(new([i], standing[i]));
        if (alone.Count == 0) return marks.ToImmutable();
        foreach (var i in seen) if (alone.Contains(sockets[i].Part) && standing.TryGetValue(i, out var left)) places.Remove(left);
        foreach (var part in alone)
        {
            var own = ImmutableArray.CreateBuilder<int>();
            foreach (var i in seen) if (sockets[i].Part == part) own.Add(i);
            var wish = sockets[own[0]].At;
            var at = Room(page, places, wish, FarthestOfSpread) ?? wish;
            marks.Add(new(own.ToImmutable(), at));
            places.Add(at);
        }
        return marks.ToImmutable();
    }

    /// <summary>Where the names of these marks stand: beside them, clear of each other and of every mark where there is room.</summary>
    public static ImmutableArray<Rect2> Names(BenchPage page, ImmutableArray<SocketMark> marks, ReadOnlySpan<(int Mark, Vector2 Size)> names)
    {
        var taken = marks.Select(mark => new Rect2(mark.At - Vector2.One * BenchPoints.MarkReach, Vector2.One * 2 * BenchPoints.MarkReach)).ToList();
        var middle = Vector2.Zero;
        foreach (var (mark, _) in names) middle += marks[mark].At / names.Length;
        var placed = ImmutableArray.CreateBuilder<Rect2>(names.Length);
        foreach (var (mark, size) in names)
        {
            var sides = Sides(marks[mark].At, marks[mark].At.X >= middle.X, size);
            var place = sides[0];
            foreach (var side in sides)
                if (page.IsFree(side) && !taken.Exists(other => other.Intersects(side))) { place = side; break; }
            placed.Add(place);
            taken.Add(place);
        }
        return placed.MoveToImmutable();
    }

    /// <summary>The nearest free place to the socket, farther from its neighbours rather than nearer.</summary>
    private static Vector2? Room(BenchPage page, Places places, Vector2 socket, float farthest)
    {
        if (places.HasRoom(socket)) return socket;
        var away = places.Away(socket);
        Span<Vector2> directions = stackalloc Vector2[Directions];
        for (var turn = 0; turn < Directions; turn++)
        {
            var side = turn % 2 == 0 ? turn / 2 : -(turn + 1) / 2;
            directions[turn] = Vector2.FromAngle(away + Mathf.Tau * side / Directions);
        }
        for (var distance = Step; distance <= farthest; distance += Step)
            foreach (var direction in directions)
            {
                var at = socket + direction * distance;
                if (places.HasRoom(at) && page.IsFree(new Rect2(at - Vector2.One * BenchPoints.MarkReach, Vector2.One * 2 * BenchPoints.MarkReach))) return at;
            }
        return null;
    }

    /// <summary>Away from the part, above, below, towards the part.</summary>
    private static Rect2[] Sides(Vector2 point, bool right, Vector2 size)
    {
        const float clear = BenchPoints.MarkReach + NameGap;
        Rect2 Beside(bool toRight) => new(point + new Vector2(toRight ? clear : -clear - size.X, -size.Y / 2), size);
        return [Beside(right), new(point + new Vector2(-size.X / 2, -clear - size.Y), size), new(point + new Vector2(-size.X / 2, clear), size), Beside(!right)];
    }

    /// <summary>Places on the page in squares, so that a crowd is found without looking at every mark.</summary>
    private sealed class Places
    {
        // A little less than the distance, so that a place worked out at just that distance does not count as too near.
        private const float TooNear = BenchPoints.Apart - .01f;
        // A place's own square first: in a crowd the neighbour that is too near is nearly always there.
        private static readonly Vector2I[] Squares =
            [new(0, 0), new(-1, 0), new(1, 0), new(0, -1), new(0, 1), new(-1, -1), new(1, -1), new(-1, 1), new(1, 1)];
        private readonly Dictionary<Vector2I, List<Vector2>> _squares = [];

        public void Add(Vector2 at)
        {
            if (!_squares.TryGetValue(Square(at), out var square)) _squares.Add(Square(at), square = []);
            square.Add(at);
        }

        public void Remove(Vector2 at) => _squares[Square(at)].Remove(at);

        /// <summary>How many of the places are too near to this one.</summary>
        public int Near(Vector2 at)
        {
            var count = 0;
            foreach (var other in Around(at)) if (at.DistanceTo(other) < TooNear) count++;
            return count;
        }

        /// <summary>Whether none of the places is too near to this one. A crowd asks this for thousands of places at each press, so it ends at the first.</summary>
        public bool HasRoom(Vector2 at)
        {
            var middle = Square(at);
            foreach (var beside in Squares)
                if (_squares.TryGetValue(middle + beside, out var square))
                    foreach (var other in square) if (at.DistanceSquaredTo(other) < TooNear * TooNear) return false;
            return true;
        }

        /// <summary>The direction away from the places around this one; up where they stand all around it.</summary>
        public float Away(Vector2 at)
        {
            var away = Vector2.Zero;
            foreach (var other in Around(at)) if (at.DistanceTo(other) < TooNear) away += at - other;
            return away.LengthSquared() < 1 ? -Mathf.Pi / 2 : away.Angle();
        }

        private static Vector2I Square(Vector2 at) => (Vector2I)(at / BenchPoints.Apart).Floor();

        private IEnumerable<Vector2> Around(Vector2 at)
        {
            var middle = Square(at);
            foreach (var beside in Squares)
                if (_squares.TryGetValue(middle + beside, out var square))
                    foreach (var other in square) yield return other;
        }
    }
}
