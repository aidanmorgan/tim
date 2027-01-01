using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using Godot;
using ColliderDescriptor = CuriousContraptions.Abstractions.ColliderDescriptor;
using CollisionParticipation = CuriousContraptions.Abstractions.CollisionParticipation;
using GeometryPositions = CuriousContraptions.Abstractions.GeometryPositions;

namespace CuriousContraptions;

/// <summary>What a pointer is on: a surface a part can stand on, or a side too steep for that.</summary>
public enum PointedFace : byte { Top, Side }

/// <summary>The first surface under the pointer: its point, the part it belongs to (no identity for the bench top), whether a part can
/// stand on it, and the level direction in which it faces: outward from a side, towards the player from a top. During a small drag
/// <paramref name="Seen"/> is the direction in which the player looks at the point.</summary>
public readonly record struct PointedSurface(Vector3 Point, GpuBodyId Owner, PointedFace Face, Vector3 Facing, Vector3 Seen = default)
{
    /// <summary>Whether this is a small drag: the part stays on this very surface, also where the point is past its edge.</summary>
    public bool Only => Seen != Vector3.Zero;
}

/// <summary>The surface a part stood on when it was grabbed, and the parts that hid that place from the player. A drag looks through
/// them, each until the pointer has left it.</summary>
public sealed record GrabbedFoot(PointedSurface Foot, HashSet<GpuBodyId> Hiding)
{
    /// <summary>Whether this drag has once gone further from the foot than a small drag. From then on the pointer decides, also when it
    /// comes back, so that nothing changes to and fro at the limit and a low part close by can be reached.</summary>
    public bool Left { get; internal set; }
}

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
    /// <summary>How exactly the height on a sloping or curved top is found, and how far a lifted part stands clear of it (m): together a gap no
    /// player sees.</summary>
    private const float RiseStep = .0005f;
    /// <summary>What a part comes to when it sinks this much further is what it stands on (m): more than the two steps a lifted part may stand clear.</summary>
    private const float TouchReach = RiseStep * 3f;
    /// <summary>How much higher the surface under the part's centre may be than the point pointed at (m): half the grid's diagonal up a
    /// slope of 60 degrees.</summary>
    private const float SlopeRise = .15f;
    /// <summary>A drag that ends no further than this from the foot, on the level of the foot (m), is a small one and stays on the surface the
    /// part stands on, whatever the pointer meets before it: what lies beside a part in the picture may stand metres before it.</summary>
    private const float SmallDrag = .3f;
    /// <summary>A stretched bed counts as this thick to each side of its middle (m): its top is what a part stands on.</summary>
    private const float BedHalfThickness = .005f;
    /// <summary>The most a part is lifted off the point pointed at to stand clear of the part it stands on (m), as a ball between the arms
    /// of a scoop or on a slope. A part that must rise further has no room there.</summary>
    private const float LargestLift = .25f;
    /// <summary>A height within this part of a grid step above a grid height is that grid height.</summary>
    private const float GridRounding = .01f;
    /// <summary>A place this near along an axis is the same grid place (m).</summary>
    private const float HalfGrid = Grid * .5f + PointerReach;
    /// <summary>The smallest cell in which two shapes are told apart by distance alone (m), and the most cells looked at.</summary>
    private const float LeastCell = .02f;
    private const int MostCells = 512;
    /// <summary>The most cells of a first look at two shapes, and of a look at one place aside.</summary>
    private const int FewCells = 64;
    /// <summary>How many points at which a place was taken are kept to be asked first at the next place.</summary>
    private const int MostClose = 4;
    /// <summary>What a distance must show beyond the bare minimum to count as sure (m): more than its rounding on the largest bench.</summary>
    private const float SureMargin = .0001f;

    /// <summary>How many grid steps <see cref="Aside"/> is, and the steps to every place within it, nearest first.</summary>
    private const int MostSteps = (int)(Aside / Grid + .5f);
    private static readonly (int X, int Z)[] Steps = AsideSteps();

    private static (int X, int Z)[] AsideSteps()
    {
        var steps = from x in Enumerable.Range(-MostSteps, 2 * MostSteps + 1)
                    from z in Enumerable.Range(-MostSteps, 2 * MostSteps + 1)
                    where x * x + z * z <= MostSteps * MostSteps
                    orderby x * x + z * z
                    select (x, z);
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
        /// always counts as free, also where it is lifted to stand clear.</summary>
        public Vector3? Kept(Vector3 place) =>
            Stands is { } now && MathF.Abs(place.X - now.X) <= HalfGrid && MathF.Abs(place.Z - now.Z) <= HalfGrid &&
            MathF.Abs(place.Y - now.Y) <= LargestLift + PointerReach ? now : null;
        /// <summary>The place where a dragged part stands now, when a point of the surface below lies straight under it.</summary>
        public Vector3? Home(Vector3 below) => Stands is { } now && below.X == now.X && below.Z == now.Z ? now : null;
        /// <summary>The origin at which the part stands at a point: on the grid, moved inside where its width would pass the bench.</summary>
        public Vector3 At(Vector3 point) => new(Inside(point.X, Low.X, High.X), point.Y - Min.Y, Inside(point.Z, Low.Z, High.Z));
        /// <summary>Whether the part's width stays on the bench at a place.</summary>
        public bool Fits(Vector3 place) => place.X >= Low.X - PointerReach && place.X <= High.X + PointerReach &&
            place.Z >= Low.Z - PointerReach && place.Z <= High.Z + PointerReach;
        private static float Inside(float at, float least, float most) => MathF.Max(least, MathF.Min(most, Mathf.Snapped(at, Grid)));
    }

    // The colliders of an unchanged bench, and the last answer: the preview asks the same question on every frame. A bench is compared
    // by reference, because every edit gives a new list.
    private sealed record Bench(IReadOnlyList<IWorkshopInstance> Placed, GpuBodyId Candidate, Neighbour[] Shapes, (Vector3 Position, Quaternion Rotation)? Stands);
    private sealed record Question(Bench Bench, SnapMover Candidate, PointedSurface Pointed, float Raised, Quaternion Rotation);
    /// <summary>One search for a place: the question, the steps still to do, and the answer once it is found.</summary>
    private sealed class Search(Question question, IEnumerable<ComposedPlacement?> steps)
    {
        private readonly IEnumerator<ComposedPlacement?> _steps = steps.GetEnumerator();
        public Question Question => question;
        public ComposedPlacement? Answer { get; private set; }

        /// <summary>Goes on with the search where it stopped, at least one step, until it has the answer or the time is over.</summary>
        public void Continue(TimeSpan time)
        {
            var start = Stopwatch.GetTimestamp();
            while (Answer is null)
            {
                if (!_steps.MoveNext()) throw new InvalidOperationException("A search for a place ended without an answer.");
                Answer = _steps.Current;
                if (Stopwatch.GetElapsedTime(start) >= time) return;
            }
        }
    }
    private Bench? _bench;
    private Search? _last;
    /// <summary>Whether a part fits, as it is turned, at the places among hollow parts that a search has looked at.</summary>
    private sealed record Judged(Bench Bench, SnapMover Candidate, Quaternion Rotation, Dictionary<Vector3I, bool> Places);
    private Judged? _judged;

    private Dictionary<Vector3I, bool> JudgedPlaces(Question question)
    {
        if (_judged is not { } known || !ReferenceEquals(known.Bench, question.Bench) || known.Candidate != question.Candidate ||
            known.Rotation != question.Rotation)
            _judged = known = new(question.Bench, question.Candidate, question.Rotation, []);
        return known.Places;
    }

    /// <summary>The first surface that the pointer's ray meets: another part's, or the bench top's level. A side that faces its own
    /// part's inside, as a basket's far wall does, leads down to the surface inside. Null for a ray that does not look down.</summary>
    /// <param name="grabbed">For a drag, what <see cref="Grab"/> gave. Until the pointer has once left the foot it means the surface the part
    /// stands on and no other. From then on the ray passes through the parts that hid the foot; one that it no longer comes near is
    /// taken out, and counts again from then on.</param>
    /// <param name="far">Whether the pointer of a drag is so far from where it was pressed that the player means another place. Only then,
    /// and further than a small drag on the level of the foot, has it left the foot.</param>
    public PointedSurface? Under(IReadOnlyList<IWorkshopInstance> placed, GpuBodyId candidate, Vector3 origin, Vector3 direction,
        GrabbedFoot? grabbed = null, bool far = false)
    {
        ArgumentNullException.ThrowIfNull(placed);
        var ray = direction.Normalized();
        if (!(ray.Y < 0f)) return null;
        var shapes = OnBench(placed, candidate).Shapes;
        var viewer = Level(-ray, Vector3.Back);
        if (grabbed is not { Foot: var foot, Hiding: var hiding }) return Inward(shapes, First(shapes, origin, ray, viewer), viewer);
        var level = origin + ray * ((foot.Point.Y - origin.Y) / ray.Y);
        var moved = level.DistanceTo(foot.Point);
        grabbed.Left |= far && moved > SmallDrag;
        var end = origin + ray * ((BenchLow.Y - origin.Y) / ray.Y);
        hiding.RemoveWhere(part => !Near(Array.FindAll(shapes, shape => shape.Owner == part), origin, end));
        if (!grabbed.Left)
        {
            var on = Inward(shapes, foot, foot.Facing);
            return on with { Point = level with { Y = on.Point.Y }, Seen = ray };
        }
        var pointed = First(Array.FindAll(shapes, shape => !hiding.Contains(shape.Owner)), origin, ray, viewer);
        if (!hiding.Contains(foot.Owner) || pointed.Point.Y > foot.Point.Y + PointerReach) return Inward(shapes, pointed, viewer);
        // The surface at the height of the foot, also where the part stands behind a wall of what it stands on, as in a Basket.
        var seen = Array.FindAll(shapes, shape => shape.Owner == foot.Owner || !hiding.Contains(shape.Owner));
        return Inward(shapes, First(seen, level + Vector3.Up * SlopeRise, Vector3.Down, viewer), viewer);
    }

    /// <summary>Whether a pointer's ray, down to the bench at <paramref name="end"/>, passes the box around a part's colliders: a pointer in an
    /// opening of a part has not left that part.</summary>
    private static bool Near(Neighbour[] own, Vector3 from, Vector3 end)
    {
        var (low, high) = (own[0].Min, own[0].Max);
        foreach (var shape in own) (low, high) = (low.Min(shape.Min), high.Max(shape.Max));
        return new Aabb(low, high - low).IntersectsSegment(from, end);
    }

    /// <summary>The surface that a pointed one means: a side that faces its own part's inside leads down to the surface inside.</summary>
    private PointedSurface Inward(Neighbour[] shapes, PointedSurface pointed, Vector3 viewer)
    {
        for (var step = 0; step < SideSteps && pointed.Face == PointedFace.Side; step++)
        {
            var own = Array.FindAll(shapes, shape => shape.Owner == pointed.Owner);
            var clear = pointed.Point + pointed.Facing * SideClearance;
            if (Met(own, clear, pointed.Facing, float.PositiveInfinity) is null) break;
            pointed = First(shapes, clear, Vector3.Down, viewer);
        }
        return pointed;
    }

    /// <summary>The start of a drag: the surface the part stands on, and the parts that hide that place from a viewer.</summary>
    public GrabbedFoot Grab(IReadOnlyList<IWorkshopInstance> placed, GpuBodyId candidate, Vector3 origin, PointedSurface foot)
    {
        ArgumentNullException.ThrowIfNull(placed);
        var way = foot.Point - origin;
        var before = OnBench(placed, candidate).Shapes.Where(shape =>
            Met([shape], origin, way.Normalized(), way.Length()) is { } met && met.Point.DistanceTo(foot.Point) > GridRounding);
        return new(foot, [.. before.Select(shape => shape.Owner)]);
    }

    /// <summary>The pose of a part put down on the surface under the pointer. On a top it stands on that top; on a side, at the foot of
    /// that part, on the side pointed at and beyond everything that sticks out there; on the bench, on the bench. A ledge with no room
    /// for the part counts as part of the side. Where the place is taken the part moves to the nearest free place on the same surface,
    /// and is refused with <see cref="PlacementRefusal.NoRoom"/> when none is within reach. <paramref name="raised"/> holds it above
    /// its place at a grid height. A snap socket in reach joins it, as on every placement path.</summary>
    public ComposedPlacement PutDown(IReadOnlyDictionary<PartId, PartDefinition> definitions, IReadOnlyList<IWorkshopInstance> placed,
        SnapMover candidate, PointedSurface pointed, float raised, Quaternion rotation)
    {
        return PutDown(definitions, placed, candidate, pointed, raised, rotation, TimeSpan.MaxValue)!.Value;
    }

    /// <summary>The same answer for a preview, which asks on every frame: the search, first at the place pointed at, goes on for
    /// <paramref name="time"/>, from where the last call with the same question stopped. Null while it is not finished.</summary>
    public ComposedPlacement? PutDown(IReadOnlyDictionary<PartId, PartDefinition> definitions, IReadOnlyList<IWorkshopInstance> placed,
        SnapMover candidate, PointedSurface pointed, float raised, Quaternion rotation, TimeSpan time)
    {
        ArgumentNullException.ThrowIfNull(placed);
        var question = new Question(OnBench(placed, candidate.Body), candidate, pointed, raised, rotation.Normalized());
        var search = _last is { } last && ReferenceEquals(last.Question.Bench, question.Bench) && last.Question == question
            ? last : new(question, Answer(definitions, question));
        _last = null; // A search that fails is not gone on with.
        search.Continue(time);
        _last = search;
        return search.Answer;
    }

    /// <summary>The steps of the search: null where it may pause, then the answer.</summary>
    private IEnumerable<ComposedPlacement?> Answer(IReadOnlyDictionary<PartId, PartDefinition> definitions, Question question)
    {
        var (bench, candidate, pointed, raised, rotation) = question;
        if (Stander(bench, candidate, rotation) is not { } part)
        {
            yield return new(new(Mathf.Snapped(pointed.Point.X, Grid), pointed.Point.Y + raised, Mathf.Snapped(pointed.Point.Z, Grid)), rotation,
                null, PlacementRefusal.None);
            yield break;
        }
        var ways = new List<(PointedSurface On, Vector3? Stand)>();
        var wanted = Vector3.Zero;
        foreach (var at in Wanted(part, pointed, raised, ways))
            if (at is { } aim) wanted = aim;
            else yield return null;
        // A part held in the air is over the point pointed at, or where that is taken over its place at the foot.
        var held = raised > 0f ? Clear(part, part.At(pointed.Point) with { Y = wanted.Y }) ?? Clear(part, wanted) : null;
        wanted = held ?? wanted;
        foreach (var near in Joined(definitions, question, wanted))
        {
            yield return near;
            if (near is not null) yield break;
        }
        var place = held;
        if (place is null)
            foreach (var found in Places(part, question, wanted, ways))
            {
                place = found;
                if (place is not null) break;
                yield return null;
            }
        if (place is not { } stand)
        {
            // A small drag with no other place on the part's own surface leaves the part where it stands.
            yield return pointed.Only && part.Stands is { } now ? new(now, rotation, null, PlacementRefusal.None)
                : new(wanted, rotation, null, PlacementRefusal.NoRoom);
            yield break;
        }
        if (stand != wanted)
            foreach (var near in Joined(definitions, question, stand))
            {
                yield return near;
                if (near is not null) yield break;
            }
        // Only the lowest point of a part comes to the height of the point pointed at, so a wide one may still hang over what is below.
        if (raised <= 0f && stand != part.Stands)
        {
            var sunk = 0f;
            foreach (var step in Sink(part, stand))
                if (step is { } by) sunk = by;
                else yield return null;
            stand += Vector3.Down * sunk;
        }
        yield return new(stand, rotation, null,
            Within(Array.ConvertAll(part.Shapes, shape => shape.Moved(stand))) ? PlacementRefusal.None : PlacementRefusal.OutsideBench);
    }

    /// <summary>The pose of a part that a snap socket in reach of a place joins, where its drawn shapes fit there. Null is a pause.</summary>
    private IEnumerable<ComposedPlacement?> Joined(IReadOnlyDictionary<PartId, PartDefinition> definitions, Question question, Vector3 at)
    {
        var (bench, candidate, _, _, rotation) = question;
        if (SnapSockets.Find(definitions, bench.Placed, candidate, at, rotation) is not { } joined) yield break;
        var shapes = PoseBodies(candidate, joined.Position, joined.Rotation);
        var pose = new ComposedPlacement(joined.Position, joined.Rotation, joined, Within(shapes) ? PlacementRefusal.None : PlacementRefusal.SnapOutsideBench);
        foreach (var free in Free(shapes, Vector3.Zero, bench.Shapes, ContactSlop))
            if (free is null) yield return null;
            else if (free.Value) yield return pose;
    }

    /// <summary>A place where a dragged part stands already, or one where the drawn shapes fit, or none.</summary>
    private Vector3? Clear(Standee part, Vector3 at) =>
        part.Kept(at) ?? (Taken(part.Shapes, at, part.Others, ContactSlop * .5f) ? null : at);

    /// <summary>The free places for a part, best first. Moving aside, a part first goes past a hollow one, and into or under it only where there
    /// is no other room. Null is a pause.</summary>
    private IEnumerable<Vector3?> Places(Standee part, Question question, Vector3 wanted, List<(PointedSurface On, Vector3? Stand)> ways)
    {
        var (raised, pointed, hollow) = (question.Raised > 0f, question.Pointed, new List<HollowPlace>());
        var first = raised ? Beside(part, wanted, on: null, front: null, hollow) : pointed.Only ? OnOwnTop(part, pointed) : Place(part, ways, hollow);
        return first.Concat(InHollow(hollow, JudgedPlaces(question))).Concat(raised && pointed.Only ? Back(part, wanted) : []);
    }

    /// <summary>The surface below a placed part, and how far above it the part is held (m): the way the part, with all its shapes, sinks
    /// straight down before one of them touches something. What it touches there is the part below. Less than half a grid step is no
    /// height a player chose: that part stands. <see cref="PutDown"/> at that surface, raised as far, gives the part its place back.</summary>
    public (PointedSurface Below, float Raised) Held(IReadOnlyList<IWorkshopInstance> placed, SnapMover candidate, Vector3 position, Quaternion rotation)
    {
        ArgumentNullException.ThrowIfNull(placed);
        var bench = OnBench(placed, candidate.Body);
        if (Stander(bench, candidate, rotation.Normalized()) is not { } part) return (First(bench.Shapes, position, Vector3.Down, Vector3.Back), 0f);
        var sunk = Sink(part, position).Last()!.Value;
        var stand = position + Vector3.Down * sunk;
        var foot = stand with { Y = stand.Y + part.Min.Y };
        var touched = Array.FindAll(part.Others, other => Taken(part.Shapes, stand + Vector3.Down * TouchReach, [other], ContactSlop * .5f));
        // The point is on what it touches, under its centre; a part that hangs over an edge has none there, and keeps the height of its foot.
        var below = new PointedSurface(foot with { Y = BenchLow.Y }, default, PointedFace.Top, Vector3.Back);
        if (touched.Length > 0 && foot.Y > BenchLow.Y + TouchReach)
        {
            var own = Array.FindAll(part.Others, other => Array.Exists(touched, touch => touch.Owner == other.Owner));
            below = Met(own, stand with { Y = stand.Y + part.Max.Y }, Vector3.Down, part.Max.Y - part.Min.Y + LargestLift) is { } under
                ? below with { Point = under.Point, Owner = under.Owner } : below with { Point = foot, Owner = touched[0].Owner };
        }
        return (below, sunk > Grid * .5f ? sunk : 0f);
    }

    /// <summary>How far a part at a place sinks straight down before one of its shapes touches another part or the bench top (m). Null is a
    /// pause.</summary>
    private IEnumerable<float?> Sink(Standee part, Vector3 from)
    {
        var most = from.Y + part.Min.Y - BenchLow.Y;
        var (sunk, touch, blocked) = (0f, MathF.Min(TouchReach, most), false);
        if (most <= RiseStep)
        {
            yield return 0f; // It is on the bench.
            yield break;
        }
        while (true)
        {
            foreach (var free in Free(part.Shapes, from + Vector3.Down * touch, part.Others, ContactSlop * .5f))
                if (free is null) yield return null;
                else blocked = !free.Value;
            if (blocked) break;
            sunk = touch;
            if (sunk >= most) break;
            touch = MathF.Min(sunk + SideClearance, most);
        }
        if (!blocked || sunk == 0f)
        {
            yield return sunk;
            yield break;
        }
        while (touch - sunk > RiseStep)
        {
            var middle = (sunk + touch) * .5f;
            foreach (var free in Free(part.Shapes, from + Vector3.Down * middle, part.Others, ContactSlop * .5f))
                if (free is null) yield return null;
                else if (free.Value) sunk = middle;
                else touch = middle;
        }
        // As far from what is below as a part that is lifted clear of it.
        yield return MathF.Max(0f, sunk - RiseStep);
    }

    /// <summary>The height of a part's origin when it stands on the bench top (m).</summary>
    public float Footing(SnapMover candidate, Quaternion rotation) =>
        DeclaredPhysics.Contains(candidate.Part) && PoseBodies(candidate, Vector3.Zero, rotation.Normalized()) is { Length: > 0 } shapes
            ? BenchLow.Y - Extent(shapes).Min.Y : BenchLow.Y;

    /// <summary>The place at the pointer itself, on the grid and inside the bench, whatever stands there: where a part in hand is shown while
    /// the search for a place that is free still goes on.</summary>
    public Vector3 Aim(IReadOnlyList<IWorkshopInstance> placed, SnapMover candidate, PointedSurface pointed, float raised, Quaternion rotation)
    {
        ArgumentNullException.ThrowIfNull(placed);
        return Stander(OnBench(placed, candidate.Body), candidate, rotation.Normalized()) is { } part ? Raise(part.At(pointed.Point), raised) : pointed.Point;
    }

    private static Vector3 Raise(Vector3 at, float raised) =>
        raised > 0f ? at with { Y = MathF.Ceiling((at.Y + raised) / Grid - GridRounding) * Grid } : at;

    private static Vector3 Level(Vector3 direction, Vector3 otherwise) =>
        direction with { Y = 0f } is var level && level.LengthSquared() > 1e-6f ? level.Normalized() : otherwise;

    /// <summary>The place asked for, from which the height control counts: null for a pause, then that place. A part held in the air keeps its
    /// height during a small drag. For a new place the surfaces on the way down to it go to <paramref name="ways"/>.</summary>
    private IEnumerable<Vector3?> Wanted(Standee part, PointedSurface pointed, float raised, List<(PointedSurface On, Vector3? Stand)> ways)
    {
        if (pointed.Only && raised > 0f)
        {
            yield return part.Stands is { } hangs ? part.At(pointed.Point) with { Y = hangs.Y } : Raise(part.At(pointed.Point), raised);
            yield break;
        }
        if (pointed.Only)
        {
            foreach (var near in Tops(part, pointed))
            {
                yield return near is { } top ? part.Home(top) ?? part.At(top) : null;
                if (near is not null) yield break;
            }
            yield return part.At(pointed.Point);
            yield break;
        }
        foreach (var step in Ways(part, pointed))
        {
            if (step is { } way) ways.Add(way);
            yield return null;
        }
        var stand = ways[^1].Stand ?? part.At(pointed.Point);
        var sunk = 0f;
        if (raised > 0f)
            foreach (var step in Sink(part, stand))
                if (step is { } by) sunk = by;
                else yield return null;
        yield return Raise(stand + Vector3.Down * sunk, raised);
    }

    /// <summary>The surfaces the part may stand on, from the one pointed at down to the first with room on it, each with the place there
    /// when only that surface's own part is in the way. That last place is the one from which the height control counts. Null is a
    /// pause.</summary>
    private IEnumerable<(PointedSurface On, Vector3? Stand)?> Ways(Standee part, PointedSurface pointed)
    {
        while (true)
        {
            Vector3? stand = null;
            if (pointed.Face == PointedFace.Top)
                foreach (var step in Rise(part, pointed))
                    if (step is { } risen) stand = risen.At;
                    else yield return null;
            yield return (pointed, stand);
            if (stand is not null) yield break;
            pointed = Foot(part.Others, pointed);
        }
    }

    /// <summary>The place on the first of the surfaces with room, or none. As in every search below, null is a pause before the next step.</summary>
    private IEnumerable<Vector3?> Place(Standee part, List<(PointedSurface On, Vector3? Stand)> ways, List<HollowPlace> hollow)
    {
        for (var index = 0; index < ways.Count; index++)
        {
            var (on, stand) = ways[index];
            if (on.Face == PointedFace.Side) continue;
            if (stand is { } place)
                foreach (var free in Free(part.Shapes, place, Array.FindAll(part.Others, other => other.Owner != on.Owner), ContactSlop * .5f))
                    if (free is null) yield return null;
                    else if (free.Value) yield return place;
            if (stand is { } standing && part.Kept(standing) is { } now) yield return now;
            foreach (var beside in Beside(part, part.At(on.Point), on, index > 0 ? on.Point : null, hollow)) yield return beside;
        }
    }

    /// <summary>For a small drag, the free place on the part's own surface at which the spot the player holds is nearest to the pointer, as the
    /// player sees it. The place where the part stands is always free, so there is one. Null is a pause.</summary>
    private IEnumerable<Vector3?> OnOwnTop(Standee part, PointedSurface pointed)
    {
        var others = Array.FindAll(part.Others, other => other.Owner != pointed.Owner);
        foreach (var near in Tops(part, pointed))
        {
            yield return near is { } spot ? part.Home(spot) : null;
            if (near is not { } top) continue;
            Vector3? stand = null;
            foreach (var step in Rise(part, pointed with { Point = top, Face = PointedFace.Top }))
                if (step is { } risen) stand = risen.At;
                else yield return null;
            if (stand is not { } place) continue;
            foreach (var free in Free(part.Shapes, place, others, ContactSlop * .5f)) yield return free is true ? place : null;
        }
    }

    /// <summary>For a small drag, the points of the part's own surface under the grid places, at about the height of its foot, and the point
    /// below the part itself: nearest first to the pointer as the player sees it, that is to the line of sight. Null is a pause.</summary>
    private IEnumerable<Vector3?> Tops(Standee part, PointedSurface pointed)
    {
        var (level, sight) = (pointed.Point.Y, pointed.Seen);
        var own = Array.FindAll(part.Others, other => other.Owner == pointed.Owner);
        Vector3? Top(Vector3 at) => First(own, at with { Y = level + SlopeRise }, Vector3.Down, pointed.Facing) is var top &&
            top.Owner == pointed.Owner && top.Face == PointedFace.Top && MathF.Abs(top.Point.Y - level) <= SlopeRise ? top.Point : null;
        float Away(Vector3 point) => (point - pointed.Point).Cross(sight).Length();
        // From far away the grid places along a slanting edge are all about as near, so a place at the edge counts from the edge beside it.
        float Reach(Vector3 top)
        {
            var reach = Away(top);
            foreach (var axis in new[] { Vector3.Right, Vector3.Back })
            {
                var seen = axis - sight * axis.Dot(sight);
                var step = axis * Math.Clamp((pointed.Point - top).Dot(seen) / seen.LengthSquared(), -Grid, Grid);
                if (Top(top + step) is not null) continue;
                var (on, off) = (0f, 1f);
                while ((off - on) * Grid > RiseStep)
                {
                    var middle = (on + off) * .5f;
                    if (Top(top + step * middle) is null) off = middle; else on = middle;
                }
                reach = MathF.Min(reach, Away(top + step * on));
            }
            return reach;
        }
        IEnumerable<float> Along(float least, float most, Func<Neighbour, float> low, Func<Neighbour, float> high)
        {
            var first = (int)MathF.Ceiling(MathF.Max(least, own.Length == 0 ? least : own.Min(low)) / Grid - GridRounding);
            var last = (int)MathF.Floor(MathF.Min(most, own.Length == 0 ? most : own.Max(high)) / Grid + GridRounding);
            return Enumerable.Range(first, Math.Max(0, last - first + 1)).Select(step => step * Grid);
        }
        // The place where the part stands ends the search, so no place further away is looked at.
        var home = part.Stands is { } now ? now with { Y = level } : (Vector3?)null;
        var most = home is { } start ? Away(start) : float.PositiveInfinity;
        var found = new PriorityQueue<Vector3, float>();
        if (home is { } below) found.Enqueue(below, most);
        // How much nearer a place may count than its point on the level of the foot is.
        const float nearer = Grid + SlopeRise;
        var places = from x in Along(part.Low.X, part.High.X, shape => shape.Min.X, shape => shape.Max.X)
                     from z in Along(part.Low.Z, part.High.Z, shape => shape.Min.Z, shape => shape.Max.Z)
                     let place = new Vector3(x, level, z)
                     let away = Away(place) - nearer
                     where away < most && !(home is { } stood && MathF.Abs(x - stood.X) <= HalfGrid && MathF.Abs(z - stood.Z) <= HalfGrid)
                     orderby away
                     select (place, away);
        foreach (var (place, away) in places)
        {
            while (found.TryPeek(out var near, out var reach) && reach <= away)
            {
                found.Dequeue();
                yield return near;
            }
            yield return null;
            if (Top(place) is { } top) found.Enqueue(top, Reach(top));
        }
        while (found.TryDequeue(out var near, out _)) yield return near;
    }

    /// <summary>For a small drag of a part held in the air, with no free place within reach of the pointer: the search again from further and
    /// further back towards the place where the part is, so that it does not go past free places.</summary>
    private IEnumerable<Vector3?> Back(Standee part, Vector3 from)
    {
        while (part.Stands is { } now && now with { Y = from.Y } is var home && from != home)
        {
            from = from.MoveToward(home, Aside);
            foreach (var beside in Beside(part, from, on: null, front: null, [])) yield return beside;
        }
    }

    /// <summary>Whether <see cref="Taken"/> is false, with a pause after each shape and before each of the dear tests.</summary>
    private IEnumerable<bool?> Free(Posed[] shapes, Vector3 move, Neighbour[] others, float slop)
    {
        var pairs = new List<(Posed Moved, Posed Other)>();
        var taken = false;
        for (var shape = 0; !taken && shape < shapes.Length; shape++)
        {
            if (NotSettled([shapes[shape]], move, others, slop) is { } left) pairs.AddRange(left);
            else taken = true;
            yield return null;
        }
        for (var pair = 0; !taken && pair < pairs.Count; pair++)
        {
            yield return null;
            taken = Overlap(pairs[pair], slop, MostCells);
        }
        yield return !taken;
    }

    /// <summary>Where a part stands on a top, or null where it has no room there.</summary>
    private readonly record struct Standing(Vector3? At);

    /// <summary>The part's place on the top pointed at, lifted by at most <see cref="LargestLift"/> until it is clear of the part it stands
    /// on. None for a ledge with no room: a place there would be over another surface than the one pointed at. Null is a pause.</summary>
    private IEnumerable<Standing?> Rise(Standee part, PointedSurface pointed)
    {
        var at = part.At(pointed.Point);
        var own = Array.FindAll(part.Others, other => other.Owner == pointed.Owner);
        foreach (var free in Free(part.Shapes, at, own, ContactSlop * .5f))
        {
            yield return free is true ? new Standing(at) : null;
            if (free is true) yield break;
        }
        var under = First(own, new(at.X, pointed.Point.Y + LargestLift + PointerReach, at.Z), Vector3.Down, pointed.Facing);
        if (under.Point.Y - pointed.Point.Y <= SlopeRise)
            foreach (var lift in Lift(part, at, own))
            {
                yield return lift is { } clear ? new Standing(at + Vector3.Up * clear) : null;
                if (lift is not null) yield break;
            }
        yield return new Standing(null);
    }

    /// <summary>The lift, up to <see cref="LargestLift"/>, that takes the part clear of <paramref name="own"/>, or none. The colliders are
    /// cleared one after the other, so that each search asks about one pair only, the highest first, which mostly clears the others too. A
    /// hollow part in hand counts as solid here: it is lifted over what stands below it, and <see cref="Sink"/> then takes it down around
    /// that where it fits. Its own shapes must be clear at that height too. Null is a pause.</summary>
    private IEnumerable<float?> Lift(Standee part, Vector3 at, Neighbour[] own)
    {
        var lift = 0f;
        foreach (var other in own.OrderByDescending(other => other.Max.Y))
            foreach (var shape in part.Solids)
            {
                bool Blocked(float by) => Taken([shape], at + Vector3.Up * by, [other], ContactSlop * .5f);
                if (!Blocked(lift)) continue;
                yield return null;
                if (Blocked(LargestLift)) yield break;
                var free = LargestLift;
                while (free - lift > RiseStep)
                {
                    yield return null;
                    var middle = lift + (free - lift) * .5f;
                    if (Blocked(middle)) lift = middle; else free = middle;
                }
                lift = free;
            }
        // The last height found free may be a hair from the wall, where the start of a Run measures the pose a little differently.
        lift += RiseStep;
        Posed[] all = [.. part.Solids, .. part.Shapes.Where(shape => shape.Row.Hollow)];
        foreach (var free in Free(all, at + Vector3.Up * lift, own, ContactSlop * .5f)) yield return free is true ? lift : null;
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

    /// <summary>A solid of the part in hand and one on the bench that it may meet when it moves aside, and the ways aside between which
    /// their extents meet. Two upright boxes overlap wherever their extents do.</summary>
    private sealed record Pair(Posed Solid, Posed Drawn, Neighbour Other, bool Boxes, Vector3 Low, Vector3 High)
    {
        public bool Hollow => Drawn.Row.Hollow || Other.Shape.Row.Hollow;
        /// <summary>Points of the drawn shape, before it moves aside, at which it was in the other one or too close to it at some place.
        /// Most places near that one fail at the same points, so these are asked first.</summary>
        public Queue<Vector3> Close { get; } = new(MostClose);
    }

    /// <summary>A place aside that only the solids around hollow parts take, and whether it lies behind the side pointed at.</summary>
    private readonly record struct HollowPlace(Vector3 At, Vector3 Aside, List<Pair> Pairs, bool Behind);

    /// <summary>The nearest free grid place around <paramref name="at"/> on the same level, with the surface <paramref name="on"/> under
    /// the part's centre where it is given. A place on the outer side of <paramref name="front"/>, the foot pointed at, comes before
    /// one behind it. A hollow part counts as the solid around it; the places that only such a solid takes go to <paramref name="hollow"/>.
    /// The search runs while the pointer moves, so what boxes alone decide is marked on the grid first.</summary>
    private IEnumerable<Vector3?> Beside(Standee part, Vector3 at, PointedSurface? on, Vector3? front, List<HollowPlace> hollow)
    {
        var (taken, boxed, solids, hollows) = InTheWay(part, at);
        // What lies at the level the part stands on: the only shapes that can be under its centre there.
        var level = on is { } stood ? Array.FindAll(part.Others, other =>
            other.Min.Y <= stood.Point.Y + PointerReach * 2f && other.Max.Y >= stood.Point.Y - PointerReach) : [];
        Vector3? behind = null;
        foreach (var (x, z) in Steps)
        {
            var aside = new Vector3(x * Grid, 0f, z * Grid);
            var place = at + aside;
            // Whatever stands in the place where a dragged part is, that place is free.
            if (part.Kept(place) is { } now) yield return now;
            if (taken[Mark(x, z)] || !part.Fits(place)) continue;
            yield return null;
            var hidden = front is { } foot && (place - foot).Dot(on!.Value.Facing) < 0f;
            if (hidden && behind is not null) continue;
            if (on is { } surface && !Over(level, surface, place)) continue;
            if (solids.Exists(pair => Meet(pair, aside))) continue;
            if (boxed[Mark(x, z)] || hollows.Exists(pair => !pair.Boxes && Meet(pair, aside)))
                hollow.Add(new(place, aside, hollows, hidden));
            else if (!hidden) yield return place;
            else behind = place;
        }
        yield return behind;
    }

    /// <summary>What a part meets when it moves aside: the steps that boxes alone take, by a solid part and by the solid around a hollow one, and
    /// the pairs that are asked at every step.</summary>
    private readonly record struct Obstacles(bool[] Taken, bool[] Boxed, List<Pair> Solids, List<Pair> Hollows);

    /// <summary>The place in <see cref="Obstacles.Taken"/> of a step aside.</summary>
    private static int Mark(int x, int z) => (x + MostSteps) * (2 * MostSteps + 1) + z + MostSteps;

    private Obstacles InTheWay(Standee part, Vector3 at)
    {
        const int steps = (2 * MostSteps + 1) * (2 * MostSteps + 1);
        var found = new Obstacles(new bool[steps], new bool[steps], [], []);
        for (var i = 0; i < part.Solids.Length; i++)
        {
            var solid = part.Solids[i].Moved(at);
            var (min, max) = Extent([solid]);
            foreach (var other in part.Others)
            {
                // Two upright boxes overlap by more than the forgiven depth exactly where their extents do; all others are asked in turn.
                var boxes = Upright(solid) && Upright(other.Solid);
                var forgiven = Vector3.One * (boxes ? ContactSlop * .5f : 0f);
                var (low, high) = (other.Min - max + forgiven, other.Max - min - forgiven);
                if (low.Y >= 0f || high.Y <= 0f || low.X >= Aside || high.X <= -Aside || low.Z >= Aside || high.Z <= -Aside) continue;
                var pair = new Pair(solid, part.Shapes[i].Moved(at), other, boxes, low, high);
                if (pair.Hollow) found.Hollows.Add(pair);
                else if (!boxes) found.Solids.Add(pair);
                if (boxes) MarkBetween(pair.Hollow ? found.Boxed : found.Taken, low, high);
            }
        }
        return found;
    }

    private static void MarkBetween(bool[] marks, Vector3 low, Vector3 high)
    {
        for (var x = Math.Max(-MostSteps, (int)MathF.Floor(low.X / Grid) + 1); x <= MostSteps && x * Grid < high.X; x++)
            for (var z = Math.Max(-MostSteps, (int)MathF.Floor(low.Z / Grid) + 1); z <= MostSteps && z * Grid < high.Z; z++)
                marks[Mark(x, z)] = true;
    }

    /// <summary>Whether the enclosing solids of a pair overlap when the part has moved aside.</summary>
    private bool Meet(Pair pair, Vector3 aside) =>
        aside.X > pair.Low.X && aside.X < pair.High.X && aside.Z > pair.Low.Z && aside.Z < pair.High.Z &&
        (pair.Boxes || Overlaps(pair.Solid.Moved(aside), pair.Other.Solid, ContactSlop * .5f));

    /// <summary>Whether a box stands along the world's axes, so that it fills its extent.</summary>
    private static bool Upright(Posed solid) => ReferenceEquals(solid.Row, BoxRow) && Along(solid.X) && Along(solid.Y);

    private static bool Along(Vector3 axis) => MathF.Max(MathF.Abs(axis.X), MathF.Max(MathF.Abs(axis.Y), MathF.Abs(axis.Z))) > .999999f;

    /// <summary>Whether a place is over the surface a part is put down on, and not over another one at that height.</summary>
    private bool Over(Neighbour[] level, PointedSurface surface, Vector3 place)
    {
        var here = Array.FindAll(level, other => place.X >= other.Min.X && place.X <= other.Max.X && place.Z >= other.Min.Z && place.Z <= other.Max.Z);
        if (here.Length == 0) return surface.Owner == default;
        var below = First(here, place with { Y = surface.Point.Y + PointerReach * 2f }, Vector3.Down, surface.Facing);
        return below.Owner == surface.Owner && below.Face == PointedFace.Top && MathF.Abs(below.Point.Y - surface.Point.Y) <= PointerReach;
    }

    /// <summary>The nearest of the places that only the solids around hollow parts take at which distance alone shows the drawn shapes
    /// apart: the exact test is too dear for a search. Those before the side pointed at come first. A place is judged once while the bench
    /// and the part in hand stay as they are: a pointer that moves on asks for mostly the same places again.</summary>
    private IEnumerable<Vector3?> InHollow(List<HollowPlace> places, Dictionary<Vector3I, bool> judged)
    {
        // Only a point in the other shape itself: near it, the cells may still show the two apart, and the verdict on a place must not
        // depend on the places looked at before.
        bool Inside(Pair pair, Vector3 aside)
        {
            foreach (var point in pair.Close)
                if (geometry.SurfaceDistance(pair.Other.Shape.Partner, Numeric(point + aside), out _, out _) <= 0f) return true;
            return false;
        }
        bool Apart(Pair pair, Vector3 aside)
        {
            var most = FewCells;
            if (SurelyApart(pair.Drawn.Moved(aside), pair.Other.Shape, ref most, out var close) == true) return true;
            if (pair.Close.Count == MostClose) pair.Close.Dequeue();
            pair.Close.Enqueue(close - aside);
            return false;
        }
        foreach (var place in places.OrderBy(place => place.Behind))
        {
            var spot = (Vector3I)(place.At / ContactSlop).Round();
            if (!judged.TryGetValue(spot, out var free))
            {
                yield return null;
                var (pairs, aside) = (place.Pairs, place.Aside);
                var blocking = pairs.FindIndex(pair => Meet(pair, aside) && Inside(pair, aside));
                if (blocking < 0) blocking = pairs.FindIndex(pair => Meet(pair, aside) && !Apart(pair, aside));
                judged[spot] = free = blocking < 0;
                // What is in the way here is most often in the way at the next place too.
                if (!free) (pairs[0], pairs[blocking]) = (pairs[blocking], pairs[0]);
            }
            if (free) yield return place.At;
        }
    }

    /// <summary>Whether the shapes, moved, overlap one of the others by more than <paramref name="slop"/>.</summary>
    private bool Taken(Posed[] shapes, Vector3 move, Neighbour[] others, float slop) =>
        NotSettled(shapes, move, others, slop) is not { } pairs || pairs.Exists(pair => Overlap(pair, slop, MostCells));

    /// <summary>The pairs of hollow shapes that <see cref="Overlap"/> must still decide, or null when the shapes, moved, surely overlap one
    /// of the others. The exact test of a hollow shape is by far the dearest: it runs last, and only for shapes whose enclosing solids
    /// overlap. That of two hollow shapes costs up to a thousand times more again, so those pairs are left, when a first look at each
    /// of them has not found one that surely overlaps.</summary>
    private List<(Posed Moved, Posed Other)>? NotSettled(Posed[] shapes, Vector3 move, Neighbour[] others, float slop)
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
                if (!shape.Row.Hollow && !other.Shape.Row.Hollow) return null;
                hollow.Add((moved, other.Shape));
            }
        }
        static bool Both((Posed Moved, Posed Other) pair) => pair.Moved.Row.Hollow && pair.Other.Row.Hollow;
        if (hollow.Exists(pair => !Both(pair) && Overlap(pair, slop, FewCells))) return null;
        var both = hollow.FindAll(Both);
        return both.Exists(pair => SurelyApart(pair.Moved, pair.Other, FewCells) == false) ? null : both;
    }

    /// <summary>The exact test, asked only where distances in at most <paramref name="cells"/> cells do not already tell.</summary>
    private bool Overlap((Posed Moved, Posed Other) pair, float slop, int cells) =>
        SurelyApart(pair.Moved, pair.Other, cells) is { } apart ? !apart : Overlaps(pair.Moved, pair.Other, slop);

    private bool? SurelyApart(Posed one, Posed other, ref int most, out Vector3 close)
    {
        var ((min, max), (otherMin, otherMax)) = (Extent([one]), Extent([other]));
        return SurelyApart(one.Partner, other.Partner, min.Max(otherMin), max.Min(otherMax), ref most, out close);
    }

    private bool? SurelyApart(Posed one, Posed other, int most) => SurelyApart(one, other, ref most, out _);

    /// <summary>Whether two hollow shapes are surely apart (true) or surely overlap (false), told by distances alone, which cost next to
    /// nothing: the space both may share, from <paramref name="low"/> to <paramref name="high"/>, is halved until every cell is further
    /// from one of the shapes than it is large, or until a surface point of the one is found deeper inside the other than the game
    /// forgives. Null for a close case: only the exact test decides it.</summary>
    public bool? SurelyApart(HollowPartner one, HollowPartner other, Vector3 low, Vector3 high)
    {
        var most = MostCells;
        return SurelyApart(one, other, low, high, ref most, out _);
    }

    /// <param name="most">The most cells to look at, and on return how many of them were left.</param>
    /// <param name="close">Where the answer is not true, the surface point of the first shape that was last looked at.</param>
    private bool? SurelyApart(HollowPartner one, HollowPartner other, Vector3 low, Vector3 high, ref int most, out Vector3 close)
    {
        close = default;
        var cells = new Stack<(Vector3 Centre, Vector3 HalfSize)>();
        cells.Push(((low + high) * .5f, (high - low) * .5f));
        while (cells.TryPop(out var cell))
        {
            if (most <= 0) return null;
            most--;
            var (centre, half) = cell;
            var reach = half.Length();
            if (geometry.SurfaceDistance(one, Numeric(centre), out var surface, out _) > reach + SureMargin ||
                geometry.SurfaceDistance(other, Numeric(centre), out _, out _) > reach + SureMargin) continue;
            close = ToGodot(surface);
            if (geometry.SurfaceDistance(other, surface, out _, out _) < -ContactSlop - SureMargin) return false;
            if (reach < LeastCell) return null;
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
    private PointedSurface First(Neighbour[] shapes, Vector3 origin, Vector3 ray, Vector3 viewer)
    {
        var reach = (BenchLow.Y - origin.Y) / ray.Y;
        return Met(shapes, origin, ray, reach) is { } met
            ? new(met.Point, met.Owner, met.Outward.Y < StandingLean ? PointedFace.Side : PointedFace.Top,
                met.Outward.Y < StandingLean ? Level(met.Outward, viewer) : viewer)
            : new((origin + ray * reach) with { Y = BenchLow.Y }, default, PointedFace.Top, viewer);
    }

    /// <summary>The first surface point a ray meets within its reach, that surface's outward normal and its part. Each step along the ray
    /// is the collider's own distance, so it never passes a surface. A collider that holds the ray's start is not in its way.</summary>
    private (Vector3 Point, Vector3 Outward, GpuBodyId Owner)? Met(Neighbour[] shapes, Vector3 origin, Vector3 ray, float reach)
    {
        (Vector3 Point, Vector3 Outward, GpuBodyId Owner)? first = null;
        foreach (var (owner, shape, _, _, _) in shapes)
        {
            var middle = (shape.Centre - origin).Dot(ray);
            if ((origin + ray * middle).DistanceTo(shape.Centre) > shape.Reach + PointerReach) continue;
            var end = MathF.Min(reach, middle + shape.Reach + PointerReach);
            for (var at = MathF.Max(0f, middle - shape.Reach - PointerReach); at <= end;)
            {
                var distance = geometry.SurfaceDistance(shape.Partner, Numeric(origin + ray * at), out var surface, out var normal);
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
        // As far past the bench as Within allows, less what the pose at the grid place may round.
        var past = Vector3.One * (ContactSlop * .5f);
        var low = ((BenchLow - past - min) / Grid).Ceil() * Grid;
        var high = ((BenchHigh + past - max) / Grid).Floor() * Grid;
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
        var values = bundle.Parameters(entry, parameters);
        var bodies = WorkshopPhysicsCompiler.AssembleInitialBodies(WorkshopPhysicsCompiler.InitialPose.Capture(Numeric(position),
            new(rotation.X, rotation.Y, rotation.Z, rotation.W)), values, mechanical.Sliders, GeometryPositions.Hinges(entry, values)).Slots;
        for (var i = 1; i < bodies.Length; i++)
        {
            var turn = bodies[i].Orientation;
            found.AddRange(Pose(Solids(bundle.BodyColliders(entry, new(i), parameters)), ToGodot(bodies[i].Position), new(turn.X, turn.Y, turn.Z, turn.W)));
        }
        return [.. found];
    }
}
