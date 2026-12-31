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

/// <summary>A name to put on the page.</summary>
/// <param name="Mark">The place of its mark among the marks.</param>
/// <param name="Kept">The direction from its mark in which it stands already, as <see cref="SocketName.Direction"/> gave it.</param>
internal readonly record struct NameWish(int Mark, Vector2 Size, int? Kept = null);

/// <summary>Where the name of a mark stands on the page, and the end at the name of a line to its mark; none where the name plainly stands
/// beside it.</summary>
/// <param name="Direction">The direction from the mark, for the next picture.</param>
internal readonly record struct SocketName(Rect2 Place, Vector2? Lead, int Direction);

/// <summary>Where the marks of the sockets stand (player-experience.md, rule 1.5): on their sockets, and apart where they would be too
/// close to be pressed one by one. It knows no part.</summary>
internal static class SocketMarks
{
    /// <summary>A mark stands no farther from its socket than this, unless the player has asked for the points of its part.</summary>
    public const float Farthest = 2 * BenchPoints.Apart;
    private const float FarthestOfSpread = 2.5f * Farthest, Step = BenchPoints.Reach / 2, NameGap = 4, NameStep = 8, FarthestName = FarthestOfSpread;
    /// <summary>A name rather stands this much farther away than beside another mark.</summary>
    private const float Doubt = 60;
    /// <summary>More than any other place costs: a line runs under another name only where there is no other place at all.</summary>
    private const float Tangle = 2 * (FarthestName + Doubt);
    /// <summary>A name stays in its direction while its place costs less than this. More than <see cref="Doubt"/>, so that a mark which passes
    /// by does not send it to the other side: it has a line to its own.</summary>
    private const float Staying = 80;
    private const int Directions = 24;
    /// <summary>The directions round a mark, counted from the right: outwards first and then to both sides of that in turn, upwards before
    /// downwards.</summary>
    private static readonly ImmutableArray<int> FromTheRight = [.. Enumerable.Range(0, Directions).Select(turn => (turn % 2 == 0 ? Directions - turn / 2 : (turn + 1) / 2) % Directions)];
    private static readonly ImmutableArray<int> FromTheLeft = [.. FromTheRight.Select(direction => (Directions + Directions / 2 - direction) % Directions)];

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

    /// <summary>Where the names of these marks stand: beside them on the outer side, or as near as they are clear of each other and of every
    /// mark. One that stands off, or beside another mark too, gets a line to its own, which runs under another name only where nothing else is left. A name that is on the page already keeps its direction
    /// while it is clear there, so that the player does not lose it when the view turns.</summary>
    public static ImmutableArray<SocketName> Names(BenchPage page, ImmutableArray<SocketMark> marks, ReadOnlySpan<NameWish> names)
    {
        var taken = marks.Select(mark => new Rect2(mark.At - Vector2.One * BenchPoints.MarkReach, Vector2.One * 2 * BenchPoints.MarkReach)).ToList();
        var middle = Vector2.Zero;
        foreach (var wish in names) middle += marks[wish.Mark].At / names.Length;
        var (placed, standing) = (new SocketName?[names.Length], new List<(Rect2 Place, Vector2 At)>(names.Length));
        // Those that can stay go first, so that none of them loses its place to one that looks for another.
        for (var i = 0; i < names.Length; i++)
            if (names[i].Kept is { } kept) Put(i, marks[names[i].Mark].At, NameOf(marks, names[i], [kept], Staying, IsFree, IsTangled));
        for (var i = 0; i < names.Length; i++)
        {
            if (placed[i] is not null) continue;
            var (at, onTheLeft) = (marks[names[i].Mark].At, marks[names[i].Mark].At.X < middle.X);
            var outward = onTheLeft ? Directions / 2 : 0;
            Put(i, at, NameOf(marks, names[i], onTheLeft ? FromTheLeft : FromTheRight, float.PositiveInfinity, IsFree, IsTangled)
                ?? new(Beside(at, outward, 0, names[i].Size), null, outward));
        }
        return [.. placed.Select(name => name!.Value)];

        bool IsFree(Rect2 place) => page.IsFree(place) && !taken.Exists(other => other.Intersects(place));
        // A line that goes in under another name reads as the line of that one.
        bool IsTangled(Rect2 place, Vector2 at) =>
            standing.Exists(other => Crosses(other.Place, at, NearestIn(place, at)) || Crosses(place, other.At, NearestIn(other.Place, other.At)));
        void Put(int i, Vector2 at, SocketName? name)
        {
            placed[i] = name;
            if (name is not { } put) return;
            taken.Add(put.Place);
            standing.Add((put.Place, at));
        }
    }

    /// <summary>Whether the straight line between two points goes through this box.</summary>
    private static bool Crosses(Rect2 box, Vector2 from, Vector2 to)
    {
        var (enter, leave) = (0f, 1f);
        for (var axis = 0; axis < 2; axis++)
        {
            var (start, way) = (from[axis], to[axis] - from[axis]);
            if (Mathf.IsZeroApprox(way))
            {
                if (start < box.Position[axis] || start > box.End[axis]) return false;
                continue;
            }
            var (one, other) = ((box.Position[axis] - start) / way, (box.End[axis] - start) / way);
            enter = Mathf.Max(enter, Mathf.Min(one, other));
            leave = Mathf.Min(leave, Mathf.Max(one, other));
        }
        return enter <= leave;
    }

    /// <summary>The nearest free place for this name in one of these directions, if there is one for less than <paramref name="most"/>. Standing
    /// beside another mark counts as standing off a little, because the name then takes a line to be read right.</summary>
    private static SocketName? NameOf(ImmutableArray<SocketMark> marks, NameWish wish, ImmutableArray<int> directions, float most,
        Predicate<Rect2> isFree, Func<Rect2, Vector2, bool> isTangled)
    {
        var (own, size) = (wish.Mark, wish.Size);
        var at = marks[own].At;
        var (best, cost) = ((SocketName?)null, most);
        for (var gap = 0f; gap <= FarthestName && gap < cost; gap += NameStep)
            foreach (var direction in directions)
            {
                var place = Beside(at, direction, gap, size);
                if (!isFree(place)) continue;
                var doubtful = marks.Where((_, mark) => mark != own).Any(other => Away(place, other.At) < 2 * Away(place, at));
                var price = gap + (doubtful ? Doubt : 0) + (isTangled(place, at) ? Tangle : 0);
                if (price >= cost) continue;
                cost = price;
                best = new(place, doubtful || gap > 0 ? NearestIn(place, at) : null, direction);
            }
        return best;
    }

    /// <summary>A box of this size in this direction from a point, clear of the mark there and so much farther away.</summary>
    private static Rect2 Beside(Vector2 at, int towards, float gap, Vector2 size)
    {
        var direction = Vector2.FromAngle(Mathf.Tau * towards / Directions);
        var onSquare = direction / Mathf.Max(Mathf.Abs(direction.X), Mathf.Abs(direction.Y));
        var middle = at + onSquare * (Vector2.One * (BenchPoints.MarkReach + NameGap + gap) + size / 2);
        return new(middle - size / 2, size);
    }

    private static Vector2 NearestIn(Rect2 place, Vector2 at) => at.Clamp(place.Position, place.End);

    private static float Away(Rect2 place, Vector2 at) => at.DistanceTo(NearestIn(place, at));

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
