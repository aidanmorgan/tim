using System;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using Godot;
using ColliderDescriptor = CuriousContraptions.Abstractions.ColliderDescriptor;
using CollisionParticipation = CuriousContraptions.Abstractions.CollisionParticipation;

namespace CuriousContraptions;

/// <summary>What a pointer is on: a surface a part can stand on, or a side too steep for that.</summary>
public enum PointedFace : byte { Top, Side }

/// <summary>The first surface under the pointer: its point, the part it belongs to (no identity for the bench top), whether a part can
/// stand on it, and the level direction in which it faces: outward from a side, towards the player from a top.</summary>
public readonly record struct PointedSurface(Vector3 Point, GpuBodyId Owner, PointedFace Face, Vector3 Facing);

// Putting a part down in the angled view. A part goes only where the pointer is: on the top it points at, at the foot of the side it
// points at, or on the bare bench. Where that place is taken it moves sideways on the same surface, never up onto something else.
public sealed partial class PlacementPose
{
    /// <summary>A pointer ray this near a collider meets it (m).</summary>
    private const float PointerReach = .001f;
    /// <summary>A part stands on a surface that leans up to 60 degrees; a steeper one is a side.</summary>
    private const float StandingLean = .5f;
    /// <summary>The step in which the way out from a side is looked for (m).</summary>
    private const float SideClearance = .05f;
    /// <summary>How often the way down inside a part may meet another side before the last point met is taken.</summary>
    private const int SideSteps = 64;
    /// <summary>How far aside a free place is looked for (m). A place further away is not where the player points.</summary>
    private const float Aside = 2.5f;
    /// <summary>How exactly the height on a sloping or curved top is found (m): a gap no player sees.</summary>
    private const float RiseStep = .001f;
    /// <summary>How much higher the surface under the part's centre may be than the point pointed at (m): half the grid's diagonal up a
    /// slope of 60 degrees.</summary>
    private const float SlopeRise = .15f;
    /// <summary>Half the thickness a stretched bed counts with (m): its top is what a part stands on.</summary>
    private const float BedHalfThickness = .005f;
    /// <summary>A height within this part of a grid step above a grid height is that grid height.</summary>
    private const float GridRounding = .01f;
    /// <summary>A place this near along an axis is the same grid place (m).</summary>
    private const float HalfGrid = Grid * .5f + PointerReach;
    /// <summary>The smallest cell in which two shapes are told apart by distance alone (m), and the most cells looked at.</summary>
    private const float LeastCell = .02f;
    private const int MostCells = 512;
    /// <summary>What a distance must show beyond the bare minimum to count as sure (m): more than its rounding on the largest bench.</summary>
    private const float SureMargin = .0001f;

    /// <summary>The grid steps to every place within <see cref="Aside"/>, nearest first.</summary>
    private static readonly Vector3[] Steps = AsideSteps();

    private static Vector3[] AsideSteps()
    {
        var most = (int)MathF.Round(Aside / Grid);
        var steps = from x in Enumerable.Range(-most, 2 * most + 1)
                    from z in Enumerable.Range(-most, 2 * most + 1)
                    where x * x + z * z <= most * most
                    orderby x * x + z * z
                    select new Vector3(x * Grid, 0f, z * Grid);
        return steps.ToArray();
    }

    /// <summary>One collider of a placed part: posed, as the solid that encloses it (itself unless it is hollow), and its extent.</summary>
    private sealed record Neighbour(GpuBodyId Owner, Posed Shape, Posed Solid, Vector3 Min, Vector3 Max);

    /// <summary>A part being put down, posed with its origin at zero: its colliders, their enclosing solids, its extent, and the first
    /// and last grid places at which its width stays on the bench. <paramref name="Stands"/> is where a dragged part stands now, turned
    /// as it is.</summary>
    private sealed record Standee(Posed[] Shapes, Posed[] Solids, Vector3 Min, Vector3 Max, Vector3 Low, Vector3 High, Neighbour[] Others,
        Vector3? Stands)
    {
        /// <summary>The place where a dragged part stands now, when a grid place is that one. The game holds it there already, so it
        /// always counts as free.</summary>
        public Vector3? Kept(Vector3 place) =>
            Stands is { } now && MathF.Abs(place.X - now.X) <= HalfGrid && MathF.Abs(place.Z - now.Z) <= HalfGrid &&
            MathF.Abs(place.Y - now.Y) <= SlopeRise ? now : null;
        /// <summary>The origin at which the part stands at a point: on the grid, moved inside where its width would pass the bench.</summary>
        public Vector3 At(Vector3 point) => new(Inside(point.X, Low.X, High.X), point.Y - Min.Y, Inside(point.Z, Low.Z, High.Z));
        private static float Inside(float at, float least, float most) => MathF.Max(least, MathF.Min(most, Mathf.Snapped(at, Grid)));
    }

    // The colliders of an unchanged bench, and the last answer: the preview asks the same question on every frame. A bench is compared
    // by reference, because every edit gives a new list.
    private sealed record Bench(IReadOnlyList<IWorkshopInstance> Placed, GpuBodyId Candidate, Neighbour[] Shapes, (Vector3 Position, Quaternion Rotation)? Stands);
    private sealed record Question(Bench Bench, SnapMover Candidate, PointedSurface Pointed, float Raised, Quaternion Rotation);
    private sealed record Answered(Question Question, ComposedPlacement Answer);
    private Bench? _bench;
    private Answered? _last;

    /// <summary>The first surface that the pointer's ray meets: another part's, or the bench top's level. A side that faces its own
    /// part's inside, as a basket's far wall does, leads down to the surface inside. Null for a ray that does not look down.</summary>
    /// <param name="hiding">The colliders from <see cref="Hiding"/> that the ray passes through. One that it no longer meets is taken
    /// out, and counts again from then on.</param>
    public PointedSurface? Under(IReadOnlyList<IWorkshopInstance> placed, GpuBodyId candidate, Vector3 origin, Vector3 direction,
        HashSet<int>? hiding = null)
    {
        ArgumentNullException.ThrowIfNull(placed);
        var ray = direction.Normalized();
        if (!(ray.Y < 0f)) return null;
        var shapes = OnBench(placed, candidate).Shapes;
        hiding?.RemoveWhere(index => Met([shapes[index]], origin, ray, float.PositiveInfinity) is null);
        var viewer = Level(-ray, Vector3.Back);
        var pointed = First(shapes, origin, ray, viewer, hiding);
        for (var step = 0; step < SideSteps && pointed.Face == PointedFace.Side; step++)
        {
            var own = Array.FindAll(shapes, shape => shape.Owner == pointed.Owner);
            var clear = pointed.Point + pointed.Facing * SideClearance;
            if (Met(own, clear, pointed.Facing, float.PositiveInfinity) is null) break;
            pointed = First(shapes, clear, Vector3.Down, viewer);
        }
        return pointed;
    }

    /// <summary>The colliders of an unchanged bench, by their order, that hide a point from a viewer: the part grabbed there stands
    /// behind them, so a drag that begins at the point looks through them.</summary>
    public HashSet<int> Hiding(IReadOnlyList<IWorkshopInstance> placed, GpuBodyId candidate, Vector3 origin, Vector3 point)
    {
        ArgumentNullException.ThrowIfNull(placed);
        var shapes = OnBench(placed, candidate).Shapes;
        var way = point - origin;
        return [.. Enumerable.Range(0, shapes.Length).Where(index =>
            Met([shapes[index]], origin, way.Normalized(), way.Length()) is { } met && met.Point.DistanceTo(point) > GridRounding)];
    }

    /// <summary>The pose of a part put down on the surface under the pointer. On a top it stands on that top; on a side, at the foot of
    /// that part, on the side pointed at and beyond everything that sticks out there; on the bench, on the bench. A ledge with no room
    /// for the part counts as part of the side. Where the place is taken the part moves to the nearest free place on the same surface,
    /// and is refused with <see cref="PlacementRefusal.NoRoom"/> when none is within reach. <paramref name="raised"/> holds it above
    /// its place at a grid height. A snap socket in reach joins it, as on every placement path.</summary>
    public ComposedPlacement PutDown(IReadOnlyDictionary<PartId, PartDefinition> definitions, IReadOnlyList<IWorkshopInstance> placed,
        SnapMover candidate, PointedSurface pointed, float raised, Quaternion rotation)
    {
        ArgumentNullException.ThrowIfNull(placed);
        var question = new Question(OnBench(placed, candidate.Body), candidate, pointed, raised, rotation.Normalized());
        if (_last is { } last && ReferenceEquals(last.Question.Bench, question.Bench) && last.Question == question) return last.Answer;
        var answer = Answer(definitions, question);
        _last = new(question, answer);
        return answer;
    }

    private ComposedPlacement Answer(IReadOnlyDictionary<PartId, PartDefinition> definitions, Question question)
    {
        var (bench, candidate, pointed, raised, rotation) = question;
        if (Stander(bench, candidate, rotation) is not { } part)
            return new(new(Mathf.Snapped(pointed.Point.X, Grid), pointed.Point.Y + raised, Mathf.Snapped(pointed.Point.Z, Grid)), rotation, null,
                PlacementRefusal.None);
        ComposedPlacement? Joined(Vector3 at)
        {
            if (SnapSockets.Find(definitions, bench.Placed, candidate, at, rotation) is not { } joined) return null;
            var shapes = PoseBodies(candidate, joined.Position, joined.Rotation);
            if (Taken(shapes, Vector3.Zero, bench.Shapes, ContactSlop)) return null;
            return new(joined.Position, joined.Rotation, joined, Within(shapes) ? PlacementRefusal.None : PlacementRefusal.SnapOutsideBench);
        }
        var ways = Ways(part, pointed);
        var wanted = Raise(ways[^1].Stand!.Value, raised);
        if (Joined(wanted) is { } near) return near;
        var place = raised > 0f ? Taken(part.Shapes, wanted, part.Others, ContactSlop * .5f) ? Beside(part, wanted, on: null, front: null) : wanted
            : Place(part, ways);
        if (place is not { } stand) return new(wanted, rotation, null, PlacementRefusal.NoRoom);
        return Joined(stand) ?? new(stand, rotation, null,
            Within(Array.ConvertAll(part.Shapes, shape => shape.Moved(stand))) ? PlacementRefusal.None : PlacementRefusal.OutsideBench);
    }

    /// <summary>The surface below a placed part, and how far above its standing place there it is held (m): zero for one that stands.
    /// <see cref="PutDown"/> at that surface, raised as far, gives the part its place back.</summary>
    public (PointedSurface Below, float Raised) Held(IReadOnlyList<IWorkshopInstance> placed, SnapMover candidate, Vector3 position, Quaternion rotation)
    {
        ArgumentNullException.ThrowIfNull(placed);
        var bench = OnBench(placed, candidate.Body);
        var part = Stander(bench, candidate, rotation.Normalized());
        var below = First(bench.Shapes, position with { Y = position.Y + (part?.Min.Y ?? 0f) }, Vector3.Down, Vector3.Back);
        var raised = part is null ? 0f : position.Y - Ways(part, below)[^1].Stand!.Value.Y;
        return (below, raised > Grid * .5f ? raised : 0f);
    }

    /// <summary>The height of a part's origin when it stands on the bench top (m).</summary>
    public float Footing(SnapMover candidate, Quaternion rotation) =>
        DeclaredPhysics.Contains(candidate.Part) && PoseBodies(candidate, Vector3.Zero, rotation.Normalized()) is { Length: > 0 } shapes
            ? BenchLow.Y - Extent(shapes).Min.Y : BenchLow.Y;

    private static Vector3 Raise(Vector3 at, float raised) =>
        raised > 0f ? at with { Y = MathF.Ceiling((at.Y + raised) / Grid - GridRounding) * Grid } : at;

    private static Vector3 Level(Vector3 direction, Vector3 otherwise) =>
        direction with { Y = 0f } is var level && level.LengthSquared() > 1e-6f ? level.Normalized() : otherwise;

    /// <summary>The surfaces the part may stand on, from the one pointed at down to the first with room on it, each with the place there
    /// when only that surface's own part is in the way. That last place is the one from which the height control counts.</summary>
    private List<(PointedSurface On, Vector3? Stand)> Ways(Standee part, PointedSurface pointed)
    {
        var ways = new List<(PointedSurface On, Vector3? Stand)>();
        while (true)
        {
            var stand = pointed.Face == PointedFace.Top ? Rise(part, pointed) : null;
            ways.Add((pointed, stand));
            if (stand is not null) return ways;
            pointed = Foot(part.Others, pointed);
        }
    }

    private Vector3? Place(Standee part, List<(PointedSurface On, Vector3? Stand)> ways)
    {
        for (var index = 0; index < ways.Count; index++)
        {
            var (on, stand) = ways[index];
            if (on.Face == PointedFace.Side) continue;
            if (stand is { } place && !Taken(part.Shapes, place, Array.FindAll(part.Others, other => other.Owner != on.Owner), ContactSlop * .5f))
                return place;
            if (stand is { } taken && part.Kept(taken) is { } now) return now;
            if (Beside(part, part.At(on.Point), on, index > 0 ? on.Point : null) is { } beside) return beside;
        }
        return null;
    }

    /// <summary>The part's place on the top pointed at, lifted until it is clear of the part it stands on: by at most half its own
    /// height, as between the arms of a scoop, or else over the collider pointed at, as on a slope. Null for a ledge with no room: a
    /// place there would be over another surface than the one pointed at.</summary>
    private Vector3? Rise(Standee part, PointedSurface pointed)
    {
        var at = part.At(pointed.Point);
        var own = Array.FindAll(part.Others, other => other.Owner == pointed.Owner);
        if (!Taken(part.Shapes, at, own, ContactSlop * .5f)) return at;
        var top = pointed.Point.Y;
        foreach (var shape in own)
            if (geometry.SurfaceDistance(shape.Shape.Partner, Numeric(pointed.Point), out _, out _) <= PointerReach * 2f) top = MathF.Max(top, shape.Max.Y);
        // Whether the part, lifted that far, would still be over the surface pointed at.
        bool Over(float most) =>
            First(own, new(at.X, pointed.Point.Y + most + PointerReach, at.Z), Vector3.Down, pointed.Facing).Point.Y - pointed.Point.Y <= SlopeRise;
        var (little, whole) = ((part.Max.Y - part.Min.Y) * .5f, top - pointed.Point.Y + RiseStep);
        var lift = (Over(little) ? Lift(part, at, own, little) : null) ?? (Over(whole) ? Lift(part, at, own, whole) : null);
        return lift is { } clear ? at + Vector3.Up * clear : null;
    }

    /// <summary>The lift, up to <paramref name="most"/>, that takes the part clear of <paramref name="own"/>. The colliders are cleared one after
    /// the other, so that each search asks about one pair only. A hollow part in hand counts as solid here: it is lifted over what
    /// stands below it, not down around it.</summary>
    private float? Lift(Standee part, Vector3 at, Neighbour[] own, float most)
    {
        var lift = 0f;
        foreach (var shape in part.Solids)
            foreach (var other in own)
            {
                bool Blocked(float by) => Taken([shape], at + Vector3.Up * by, [other], ContactSlop * .5f);
                if (!Blocked(lift)) continue;
                if (Blocked(most)) return null;
                var free = most;
                while (free - lift > RiseStep)
                {
                    var middle = lift + (free - lift) * .5f;
                    if (Blocked(middle)) lift = middle; else free = middle;
                }
                lift = free;
            }
        return Taken(part.Solids, at + Vector3.Up * lift, own, ContactSlop * .5f) ? null : lift;
    }

    /// <summary>The surface at the foot of the part pointed at: straight out from the point until nothing of that part is above or below,
    /// then what lies at or below its lowest point there.</summary>
    private PointedSurface Foot(Neighbour[] shapes, PointedSurface pointed)
    {
        var own = Array.FindAll(shapes, shape => shape.Owner == pointed.Owner);
        var (low, high) = (own.Min(shape => shape.Min.Y), own.Max(shape => shape.Max.Y) + SideClearance);
        var clear = pointed.Point;
        do clear += pointed.Facing * SideClearance;
        while (Met(own, clear with { Y = high }, Vector3.Down, high - low) is not null);
        return First(Array.FindAll(shapes, shape => shape.Owner != pointed.Owner), clear with { Y = low + PointerReach * 2f }, Vector3.Down, pointed.Facing)
            with { Facing = pointed.Facing };
    }

    /// <summary>The nearest free grid place around <paramref name="at"/> on the same level, with the surface <paramref name="on"/> under
    /// the part's centre where it is given. A place on the outer side of <paramref name="front"/>, the foot pointed at, comes before
    /// one behind it. A hollow part counts as solid here: a part moves aside past a pipe, not into it.</summary>
    private Vector3? Beside(Standee part, Vector3 at, PointedSurface? on, Vector3? front)
    {
        // The surface below only touches the part, so the space looked at reaches a little under it.
        var (low, high) = (at + part.Min - new Vector3(Aside, Grid, Aside), at + part.Max + new Vector3(Aside, 0f, Aside));
        var near = Array.FindAll(part.Others, other => Meets(low, high, other.Min, other.Max));
        Vector3? behind = null;
        foreach (var step in Steps)
        {
            var place = at + step;
            if (place.X < part.Low.X - PointerReach || place.X > part.High.X + PointerReach ||
                place.Z < part.Low.Z - PointerReach || place.Z > part.High.Z + PointerReach) continue;
            if (part.Kept(place) is { } now) return now;
            var hidden = front is { } foot && (place - foot).Dot(on!.Value.Facing) < 0f;
            if (hidden && behind is not null) continue;
            if (Array.Exists(part.Solids, solid => TakenBySolid(solid.Moved(place), near))) continue;
            if (on is { } level)
            {
                var below = First(near, place with { Y = level.Point.Y + PointerReach * 2f }, Vector3.Down, level.Facing);
                if (below.Owner != level.Owner || below.Face != PointedFace.Top || MathF.Abs(below.Point.Y - level.Point.Y) > PointerReach) continue;
            }
            if (!hidden) return place;
            behind = place;
        }
        return behind;
    }

    private bool TakenBySolid(Posed solid, Neighbour[] others)
    {
        var (min, max) = Extent([solid]);
        foreach (var other in others)
            if (Meets(min, max, other.Min, other.Max) && Overlaps(solid, other.Solid, ContactSlop * .5f)) return true;
        return false;
    }

    /// <summary>Whether the shapes, moved, overlap one of the others by more than <paramref name="slop"/>. The exact test of a hollow
    /// shape is by far the dearest: it runs last, and only for shapes whose enclosing solids overlap. That of two hollow shapes costs
    /// up to a thousand times more again, so those pairs come after all others.</summary>
    private bool Taken(Posed[] shapes, Vector3 move, Neighbour[] others, float slop)
    {
        var hollow = new List<(Posed Moved, Posed Other)>();
        foreach (var shape in shapes)
        {
            var moved = shape.Moved(move);
            var (min, max) = Extent([moved]);
            foreach (var other in others)
            {
                if (!Meets(min, max, other.Min, other.Max)) continue;
                if (!Overlaps(shape.Row.Hollow ? Solid(moved) : moved, other.Solid, slop)) continue;
                if (!shape.Row.Hollow && !other.Shape.Row.Hollow) return true;
                hollow.Add((moved, other.Shape));
            }
        }
        static bool Both((Posed Moved, Posed Other) pair) => pair.Moved.Row.Hollow && pair.Other.Row.Hollow;
        return hollow.OrderBy(Both)
            .Any(pair => Both(pair) && SurelyApart(pair.Moved, pair.Other) is { } apart ? !apart : Overlaps(pair.Moved, pair.Other, slop));
    }

    private bool? SurelyApart(Posed one, Posed other)
    {
        var ((min, max), (otherMin, otherMax)) = (Extent([one]), Extent([other]));
        return SurelyApart(one.Partner, other.Partner, min.Max(otherMin), max.Min(otherMax));
    }

    /// <summary>Whether two hollow shapes are surely apart (true) or surely overlap (false), told by distances alone, which cost next to
    /// nothing: the space both may share, from <paramref name="low"/> to <paramref name="high"/>, is halved until every cell is further
    /// from one of the shapes than it is large, or until a surface point of the one is found deeper inside the other than the game
    /// forgives. Null for a close case: only the exact test decides it.</summary>
    public bool? SurelyApart(HollowPartner one, HollowPartner other, Vector3 low, Vector3 high)
    {
        var cells = new Stack<(Vector3 Centre, Vector3 Half)>();
        cells.Push(((low + high) * .5f, (high - low) * .5f));
        for (var looked = 0; cells.TryPop(out var cell); looked++)
        {
            var (centre, half) = cell;
            var reach = half.Length();
            if (geometry.SurfaceDistance(one, Numeric(centre), out var surface, out _) > reach + SureMargin ||
                geometry.SurfaceDistance(other, Numeric(centre), out _, out _) > reach + SureMargin) continue;
            if (geometry.SurfaceDistance(other, surface, out _, out _) < -ContactSlop - SureMargin) return false;
            if (reach < LeastCell || looked >= MostCells) return null;
            var axis = (int)half.MaxAxisIndex();
            var part = Vector3.Zero;
            part[axis] = half[axis] * .5f;
            cells.Push((centre - part, half - part));
            cells.Push((centre + part, half - part));
        }
        return true;
    }

    private static bool Meets(Vector3 min, Vector3 max, Vector3 otherMin, Vector3 otherMax) =>
        min.X < otherMax.X && max.X > otherMin.X && min.Y < otherMax.Y && max.Y > otherMin.Y && min.Z < otherMax.Z && max.Z > otherMin.Z;

    /// <summary>The solid that encloses a shape: the shape itself, or for a hollow one the box along its own axes.</summary>
    private static Posed Solid(Posed shape)
    {
        if (!shape.Row.Hollow) return shape;
        var (centre, half) = (shape.Centre, Vector3.Zero);
        for (var i = 0; i < 3; i++)
        {
            var axis = shape.Axis(i);
            var (ahead, behind) = (shape.SupportDistance(axis), shape.SupportDistance(-axis));
            centre += axis * ((ahead - behind) * .5f);
            half[i] = (ahead + behind) * .5f;
        }
        return new(shape.Geometry, BoxRow, centre, shape.X, shape.Y, shape.Z, half, 0f);
    }

    /// <summary>The first surface a downward ray meets, or the bench top's level where it meets no part.</summary>
    private PointedSurface First(Neighbour[] shapes, Vector3 origin, Vector3 ray, Vector3 viewer, HashSet<int>? hiding = null)
    {
        var reach = (BenchLow.Y - origin.Y) / ray.Y;
        return Met(shapes, origin, ray, reach, hiding) is { } met
            ? new(met.Point, met.Owner, met.Outward.Y < StandingLean ? PointedFace.Side : PointedFace.Top,
                met.Outward.Y < StandingLean ? Level(met.Outward, viewer) : viewer)
            : new((origin + ray * reach) with { Y = BenchLow.Y }, default, PointedFace.Top, viewer);
    }

    /// <summary>The first surface point a ray meets within its reach, that surface's outward normal and its part. Each step along the ray
    /// is the collider's own distance, so it never passes a surface. A collider that holds the ray's start is not in its way, and of one
    /// that hides the point looked at only what lies behind its first wall is met.</summary>
    private (Vector3 Point, Vector3 Outward, GpuBodyId Owner)? Met(Neighbour[] shapes, Vector3 origin, Vector3 ray, float reach,
        HashSet<int>? hiding = null)
    {
        (Vector3 Point, Vector3 Outward, GpuBodyId Owner)? first = null;
        for (var index = 0; index < shapes.Length; index++)
        {
            var (owner, shape, _, _, _) = shapes[index];
            var (through, inside) = (hiding?.Contains(index) == true, false);
            var middle = (shape.Centre - origin).Dot(ray);
            if ((origin + ray * middle).DistanceTo(shape.Centre) > shape.Reach + PointerReach) continue;
            var end = MathF.Min(reach, middle + shape.Reach + PointerReach);
            for (var at = MathF.Max(0f, middle - shape.Reach - PointerReach); at <= end;)
            {
                var distance = geometry.SurfaceDistance(shape.Partner, Numeric(origin + ray * at), out var surface, out var normal);
                if (through && (inside || distance <= PointerReach))
                {
                    (inside, through) = (true, distance <= PointerReach);
                    at += MathF.Max(PointerReach, MathF.Abs(distance));
                    continue;
                }
                if (distance < -PointerReach) break;
                if (distance <= PointerReach)
                {
                    (reach, first) = (at, (ToGodot(surface), ToGodot(normal), owner));
                    break;
                }
                at += distance;
            }
        }
        return first;
    }

    private Standee? Stander(Bench bench, SnapMover candidate, Quaternion rotation)
    {
        // An undeclared part, or one without a collider, has no geometry to stand; capturing it is the placement's own typed refusal.
        if (!DeclaredPhysics.Contains(candidate.Part) || PoseBodies(candidate, Vector3.Zero, rotation) is not { Length: > 0 } shapes) return null;
        var (min, max) = Extent(shapes);
        var low = ((BenchLow - min) / Grid - Vector3.One * GridRounding).Ceil() * Grid;
        var high = ((BenchHigh - max) / Grid + Vector3.One * GridRounding).Floor() * Grid;
        var stands = bench.Stands is { } now && MathF.Abs(now.Rotation.Dot(rotation)) > 1f - 1e-6f ? now.Position : (Vector3?)null;
        return new(shapes, Array.ConvertAll(shapes, Solid), min, max, low, high, bench.Shapes, stands);
    }

    private Bench OnBench(IReadOnlyList<IWorkshopInstance> placed, GpuBodyId candidate)
    {
        if (_bench is { } known && ReferenceEquals(known.Placed, placed) && known.Candidate == candidate) return known;
        var found = new List<Neighbour>(64);
        (Vector3 Position, Quaternion Rotation)? stands = null;
        foreach (var instance in placed)
        {
            var (position, turn) = SnapSockets.Pose(instance);
            if (instance.Id == candidate)
            {
                stands = (position, turn);
                continue;
            }
            foreach (var shape in PoseBodies(DeclaredPhysics.Of(instance.PartId), DeclaredPhysics.Parameters(instance), position, turn))
            {
                var (min, max) = Extent([shape]);
                found.Add(new(instance.Id, shape, Solid(shape), min, max));
            }
        }
        var bench = new Bench(placed, candidate, [.. found], stands);
        _bench = bench;
        return bench;
    }

    private Posed[] PoseBodies(SnapMover part, Vector3 position, Quaternion rotation) =>
        PoseBodies(DeclaredPhysics.Of(part.Part), part.Parameters?.ToBundleValues(), position, rotation);

    /// <summary>The colliders of every body of a part, its moving pieces included, posed as the compiler poses them for the start of a
    /// Run, and a stretched bed as the thin box it rests in. A collider that takes no part in collisions is left out.</summary>
    private Posed[] PoseBodies(BundleEntry entry, IReadOnlyDictionary<string, float>? parameters, Vector3 position, Quaternion rotation)
    {
        static ColliderDescriptor[] Solids(IReadOnlyList<ColliderDescriptor> colliders) =>
            [.. colliders.Where(collider => collider.Participation == CollisionParticipation.Enabled)];
        var root = Pose(Solids(bundle.Colliders(entry, parameters)), position, rotation);
        if (entry.Mechanical is not { } mechanical) return root;
        var found = new List<Posed>(root);
        if (mechanical.CompliantSurface is { } bed)
            found.Add(new(geometry, BoxRow, position + rotation * new Vector3(0f, bed.RestHeight - BedHalfThickness, 0f), rotation * Vector3.Right,
                rotation * Vector3.Up, rotation * Vector3.Back, new(bed.HalfExtents.X, BedHalfThickness, bed.HalfExtents.Y), 0f));
        var bodies = WorkshopPhysicsCompiler.AssembleInitialBodies(WorkshopPhysicsCompiler.InitialPose.Capture(Numeric(position),
            new(rotation.X, rotation.Y, rotation.Z, rotation.W)), bundle.Parameters(entry, parameters), mechanical.Sliders, mechanical.Hinges).Slots;
        for (var i = 1; i < bodies.Length; i++)
        {
            var turn = bodies[i].Orientation;
            found.AddRange(Pose(Solids(bundle.BodyColliders(entry, new(i), parameters)), ToGodot(bodies[i].Position), new(turn.X, turn.Y, turn.Z, turn.W)));
        }
        return [.. found];
    }
}
