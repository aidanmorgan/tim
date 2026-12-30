using System;
using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;


/// <summary>Continuous translation of actual material, including hollow surfaces and nested solids (Physics Core §3.3).
/// A sphere is every point within its radius of its centre, so its pairs measure the other solid's distance from that centre. Every other
/// pair divides one solid's surface: interval radii use analytic patch derivative bounds and the signed distance field's unit Lipschitz
/// bound, and an interval is discarded only when every point is separated by the shared contact margin. For its first
/// <see cref="NearestPoints"/> points the interval nearest the other solid is divided first, which finds a thin overlap; a pair still
/// open is divided anew, widest interval first, so a search that stops at <see cref="PointLimit"/> points knows how deep an overlap it
/// can have missed.</summary>
public sealed class MaterialSweepQuery
{
    /// <summary>The most points one question measures. Proving a clearance takes more the nearer it is to the contact margin, without
    /// end; at this limit a question costs a few milliseconds.</summary>
    public const int PointLimit = 1 << 14;

    /// <summary>How many of them a division spends nearest interval first, before it starts anew. An overlap 0.1 mm thick on a 1 m face
    /// lies some 13 halvings of each side deep, two points each; the rest is for ways that turn out wrong.</summary>
    public const int NearestPoints = 512;

    /// <summary>The overlap an <see cref="Overlaps"/> question may leave out when it reaches <see cref="PointLimit"/>: no point of the
    /// divided surface lies this deep in the other solid.</summary>
    public const float GrazeMetres = .01f;

    private const int TimeSteps = 32;
    private const float GoldenSection = .618034f;

    /// <summary>Which open interval a division takes next: the one whose parent's centre lies nearest the target, or the widest.</summary>
    private enum Division { Nearest, Widest }

    private readonly PriorityQueue<Cell, float> _pending = new();
    private long _limit;
    private readonly record struct Cell(int Face, float U0, float U1, float V0, float V1, float T0, float T1);

    /// <summary>The surface points this query has measured since it was made; a reader takes the difference over the calls it measures.</summary>
    public long Measured { get; private set; }

    /// <summary>Whether a solid meets another anywhere along a translation. An answer not reached within the limit is unresolved.</summary>
    public MaterialQueryResult Sweep(HollowPartner moving, HollowPartner obstacle, Vector3 translation) =>
        Search(moving, obstacle, translation, out _);

    /// <summary>Whether two solids at rest overlap. A search that reaches the limit having shown that any overlap is shallower than
    /// <see cref="GrazeMetres"/> answers clear.</summary>
    public MaterialQueryResult Overlaps(HollowPartner region, HollowPartner solid)
    {
        var result = Search(region, solid, Vector3.Zero, out var depth);
        return result == MaterialQueryResult.Unresolved && depth <= GrazeMetres ? MaterialQueryResult.Clear : result;
    }

    /// <summary>The one search behind both questions; <paramref name="depth"/> is the greatest depth an unresolved answer leaves open.</summary>
    private MaterialQueryResult Search(HollowPartner moving, HollowPartner obstacle, Vector3 translation, out float depth)
    {
        depth = float.PositiveInfinity;
        if (!Finite(translation)) throw new ArgumentException("Translation must be finite.", nameof(translation));
        if (moving.Shape == ColliderShapeKind.Plane) throw new ArgumentException("A swept body must be finite.", nameof(moving));
        if (obstacle.Shape == ColliderShapeKind.Plane)
        {
            var support = MaterialSupport.Point(moving, -obstacle.U1);
            var gap = Vector3.Dot(support - obstacle.Position, obstacle.U1) + MathF.Min(0f, Vector3.Dot(translation, obstacle.U1));
            return gap > PhysicalTolerance.ContactSeparationMetres ? MaterialQueryResult.Clear : MaterialQueryResult.Intersecting;
        }
        _limit = Measured + PointLimit;
        if (moving.Shape == ColliderShapeKind.Sphere) return SpherePair(moving, obstacle, translation);
        if (obstacle.Shape == ColliderShapeKind.Sphere) return SpherePair(obstacle, moving, -translation);
        if (Apart(moving, obstacle, translation) || InHole(moving, obstacle, translation) || InHole(obstacle, moving, -translation))
            return MaterialQueryResult.Clear;
        if (CentreMeets(moving, obstacle, translation) || CentreMeets(obstacle, moving, -translation)) return MaterialQueryResult.Intersecting;
        var (source, target, way) = PointsToGraze(moving) <= PointsToGraze(obstacle)
            ? (moving, obstacle, translation) : (obstacle, moving, -translation);
        var near = Boundary(source, target, way, Division.Nearest, Measured + NearestPoints, out _);
        return near == MaterialQueryResult.Unresolved ? Boundary(source, target, way, Division.Widest, _limit, out depth) : near;
    }

    /// <summary>A sphere moving along a translation relative to another solid: they meet when the solid's distance from the centre's path
    /// comes within the radius and the contact margin.</summary>
    private MaterialQueryResult SpherePair(HollowPartner sphere, HollowPartner solid, Vector3 translation)
    {
        var reach = sphere.Radius + PhysicalTolerance.ContactSeparationMetres;
        if (translation != Vector3.Zero && ShapeGeometry.Row(solid.Shape).Profile is not null)
            return HollowPath(sphere.Position, solid, translation, reach);
        var distance = translation == Vector3.Zero ? Distance(solid, sphere.Position) : ConvexPath(sphere.Position, solid, translation);
        return !float.IsFinite(distance) ? MaterialQueryResult.Unresolved :
            distance <= reach ? MaterialQueryResult.Intersecting : MaterialQueryResult.Clear;
    }

    /// <summary>A convex solid's least distance from a path. The distance is convex along it, so a fixed number of golden-section steps
    /// closes on the minimum.</summary>
    private float ConvexPath(Vector3 start, HollowPartner solid, Vector3 translation)
    {
        float low = 0f, high = 1f;
        var (first, second) = (high - GoldenSection, low + GoldenSection);
        var atFirst = Distance(solid, start + first * translation);
        var atSecond = Distance(solid, start + second * translation);
        for (var step = 0; step < TimeSteps; step++)
        {
            if (atFirst <= atSecond)
            {
                (high, second, atSecond) = (second, first, atFirst);
                first = high - GoldenSection * (high - low);
                atFirst = Distance(solid, start + first * translation);
            }
            else
            {
                (low, first, atFirst) = (first, second, atSecond);
                second = low + GoldenSection * (high - low);
                atSecond = Distance(solid, start + second * translation);
            }
        }
        return MathF.Min(atFirst, atSecond);
    }

    /// <summary>Whether a path comes within reach of a hollow solid, by dividing the path: a part whose middle is farther than the reach
    /// plus half the part's length holds no point within it.</summary>
    private MaterialQueryResult HollowPath(Vector3 start, HollowPartner solid, Vector3 translation, float reach)
    {
        var length = translation.Length();
        _pending.Clear();
        Push(new(0, 0f, 0f, 0f, 0f, 0f, 1f), .5f * length);
        while (_pending.TryDequeue(out var cell, out _))
        {
            if (Measured >= _limit) return MaterialQueryResult.Unresolved;
            var t = .5f * (cell.T0 + cell.T1);
            var distance = Distance(solid, start + t * translation);
            if (!float.IsFinite(distance)) return MaterialQueryResult.Unresolved;
            if (distance <= reach) return MaterialQueryResult.Intersecting;
            var radius = .5f * (cell.T1 - cell.T0) * length;
            if (distance - radius > reach) continue;
            if (t == cell.T0 || t == cell.T1) return MaterialQueryResult.Unresolved;
            Push(cell with { T0 = t }, .5f * radius); Push(cell with { T1 = t }, .5f * radius);
        }
        return MaterialQueryResult.Clear;
    }

    private float Distance(HollowPartner solid, Vector3 point)
    {
        Measured++;
        return HollowContactQuery.SurfaceDistance(solid, point, out _, out _);
    }

    /// <summary>Whether some direction proves the pair clear: along it the solids' supports stay more than the contact margin apart
    /// throughout the translation. The directions are both solids' axes, the translation and their cross products, and the way from one
    /// centre to the other across each solid's axis. They decide a pair that faces each other flat or round side to round side however
    /// small its clearance, where dividing the surfaces would take millions of points.</summary>
    private static bool Apart(HollowPartner moving, HollowPartner obstacle, Vector3 translation)
    {
        var between = moving.Position - obstacle.Position;
        if (Along(Across(between, moving.U1)) || Along(Across(between, obstacle.U1))) return true;
        ReadOnlySpan<Vector3> axes = [moving.U0, moving.U1, moving.U2, obstacle.U0, obstacle.U1, obstacle.U2, translation];
        for (var i = 0; i < axes.Length; i++)
        {
            if (Along(axes[i])) return true;
            for (var j = i + 1; j < axes.Length; j++)
                if (Along(Vector3.Cross(axes[i], axes[j]))) return true;
        }
        return false;

        static Vector3 Across(Vector3 way, Vector3 axis) => way - Vector3.Dot(way, axis) * axis;

        bool Along(Vector3 axis)
        {
            var length = axis.Length();
            return length > 1e-6f && (Beyond(axis / length) || Beyond(-axis / length));
        }

        bool Beyond(Vector3 direction) =>
            Vector3.Dot(MaterialSupport.Point(moving, -direction) - MaterialSupport.Point(obstacle, direction), direction) +
            MathF.Min(0f, Vector3.Dot(translation, direction)) > PhysicalTolerance.ContactSeparationMetres;
    }

    /// <summary>Whether a solid stays in another's hole throughout the translation: no material of a ring, tube or cone lies nearer its
    /// axis than its hole's radius (<see cref="ShapeGeometry.Hole"/>), and the solid's reach from that axis, greatest at an end of the
    /// translation because a distance from a line is convex, stays more than the contact margin inside it.</summary>
    private static bool InHole(HollowPartner solid, HollowPartner around, Vector3 translation)
    {
        var room = ShapeGeometry.Hole(around) - PhysicalTolerance.ContactSeparationMetres;
        return room > 0f && CylindricalContainmentQuery.Reach(around, solid) < room &&
            CylindricalContainmentQuery.Reach(around, solid with { Position = solid.Position + translation }) < room;
    }

    /// <summary>Whether the centre of any of the source's patches, halfway along the translation, lies in the target's material. Asked of
    /// both solids first, it finds a solid well inside the other at once, and it is the only question a solid wholly inside the other's
    /// material needs.</summary>
    private bool CentreMeets(HollowPartner source, HollowPartner target, Vector3 translation)
    {
        for (var face = 0; face < MaterialSurface.Count(source); face++)
        {
            var point = new MaterialSurface(source, face).Point(.5f, .5f) + (translation == Vector3.Zero ? 0f : .5f) * translation;
            if (Distance(target, point) <= PhysicalTolerance.ContactSeparationMetres) return true;
        }
        return false;
    }

    /// <summary>Whether two finite solids at rest are answered in every position: one of them is a sphere, or the centres of both solids'
    /// patches, the <see cref="NearestPoints"/> and the division of the solid that takes fewer points fit in one question.</summary>
    public static bool AlwaysAnswers(HollowPartner first, HollowPartner second)
    {
        var divided = Math.Min(PointsToGraze(first), PointsToGraze(second));
        return divided == 0 || divided + NearestPoints + MaterialSurface.Count(first) + MaterialSurface.Count(second) <= PointLimit;
    }

    /// <summary>The most points a solid's surface takes before no undecided piece of it reaches wider than <see cref="GrazeMetres"/>; none
    /// for a sphere, which its centre decides. The solid of a pair that takes fewer is divided.</summary>
    private static long PointsToGraze(HollowPartner solid)
    {
        if (solid.Shape == ColliderShapeKind.Sphere) return 0;
        var points = 0L;
        for (var face = 0; face < MaterialSurface.Count(solid); face++)
        {
            var extent = .5f * new Vector3(new MaterialSurface(solid, face).DerivativeBounds, 0f);
            for (var pieces = 1L; Radius(extent) > GrazeMetres; pieces *= 2)
            {
                points += pieces;
                extent = extent.X >= extent.Y ? extent with { X = .5f * extent.X } : extent with { Y = .5f * extent.Y };
            }
        }
        return points;
    }

    /// <summary>Whether any point of the source's surface meets the target along the translation. One surface decides the pair: solids that
    /// meet, neither wholly inside the other (<see cref="CentreMeets"/>), have points of each one's surface within the margin of the other.
    /// A patch's u and v directions are perpendicular, so a cell's half diagonal bounds how far its points lie from its centre.
    /// <paramref name="depth"/> is the greatest depth a division stopped at the limit leaves open, known only widest interval first.</summary>
    private MaterialQueryResult Boundary(HollowPartner source, HollowPartner target, Vector3 translation, Division division, long limit,
        out float depth)
    {
        depth = 0f;
        var length = translation.Length();
        _pending.Clear();
        for (var face = 0; face < MaterialSurface.Count(source); face++)
            Push(new(face, 0f, 1f, 0f, 1f, 0f, length > 0f ? 1f : 0f), float.MaxValue);
        while (_pending.TryDequeue(out var cell, out var widest))
        {
            if (Measured >= limit)
            {
                depth = division == Division.Widest ? MathF.Max(depth, -widest) : float.PositiveInfinity;
                return MaterialQueryResult.Unresolved;
            }
            var patch = new MaterialSurface(source, cell.Face);
            var (u, v, t) = (.5f * (cell.U0 + cell.U1), .5f * (cell.V0 + cell.V1), .5f * (cell.T0 + cell.T1));
            var lengths = patch.DerivativeBounds;
            var extent = .5f * new Vector3((cell.U1 - cell.U0) * lengths.X, (cell.V1 - cell.V0) * lengths.Y, (cell.T1 - cell.T0) * length);
            var radius = Radius(extent);
            var distance = Distance(target, patch.Point(u, v) + t * translation);
            if (!float.IsFinite(distance + radius)) { depth = float.PositiveInfinity; continue; }
            if (distance <= PhysicalTolerance.ContactSeparationMetres) return MaterialQueryResult.Intersecting;
            if (distance - radius > PhysicalTolerance.ContactSeparationMetres) continue;
            var (first, second, middle, low, high, half) = extent.X >= extent.Y && extent.X >= extent.Z
                ? (cell with { U0 = u }, cell with { U1 = u }, u, cell.U0, cell.U1, extent with { X = .5f * extent.X })
                : extent.Y >= extent.Z ? (cell with { V0 = v }, cell with { V1 = v }, v, cell.V0, cell.V1, extent with { Y = .5f * extent.Y })
                : (cell with { T0 = t }, cell with { T1 = t }, t, cell.T0, cell.T1, extent with { Z = .5f * extent.Z });
            if (middle == low || middle == high) { depth = MathF.Max(depth, radius); continue; }
            // The queue gives the least key first.
            var key = division == Division.Nearest ? distance : -Radius(half);
            _pending.Enqueue(first, key); _pending.Enqueue(second, key);
        }
        return depth > 0f ? MaterialQueryResult.Unresolved : MaterialQueryResult.Clear;
    }

    /// <summary>How far a cell's points lie from its centre at most, from its half lengths along u, v and the translation.</summary>
    private static float Radius(Vector3 extent) => MathF.Sqrt(extent.X * extent.X + extent.Y * extent.Y) + extent.Z;

    /// <summary>Queues a cell of a radius behind every wider one.</summary>
    private void Push(Cell cell, float radius) => _pending.Enqueue(cell, -radius);

    private static bool Finite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
