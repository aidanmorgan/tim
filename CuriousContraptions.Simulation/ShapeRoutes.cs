using System;
using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation;

/// <summary>A narrowphase contact function for one ordered pair of collider shapes.</summary>
internal delegate void PairCollide(SimCollider first, SimCollider second, float margin, List<ContactPoint> contacts);

/// <summary>A collider's tight box T: the box of its material at its current pose (ENGINE-SPATIAL-QUERIES D3, D7).</summary>
internal delegate void ColliderBounds(SimCollider collider, out Vector3 min, out Vector3 max);

/// <summary>A collider's crossings of the segment from <c>from</c> along <c>d</c> (ENGINE-SPATIAL-QUERIES D9).</summary>
internal delegate void ColliderCrossings(SimCollider collider, Vector3 from, Vector3 d, QueryResults<SegmentCrossing> results);

/// <summary>A contact side's rolling geometry (Physics Core, rolling resistance).</summary>
internal delegate WorkshopConstraintSolver.RollingSurface ColliderRolling(ContactPoint point, SimCollider collider, bool sideA);

/// <summary>How the hollow contact query's candidates against this partner become contacts: a sphere's are point contacts that keep
/// every candidate; a plane's, box's or cylinder's are reduced to four side points; another hollow solid's keep every candidate (four
/// thin-wall drops crossed with the reduction, measured, Hollow SDF Geometry §3).</summary>
internal enum HollowPartnerManifold : byte { Point, Reduced, Complete }

/// <summary>One simulation collider kind's row (S6f, owner decision 24h): its kind, whether it is a true hollow kind (from its
/// geometry row's profile), its hollow-partner manifold, containing-ball extent, support point, tight bounds, rolling geometry, segment
/// crossings and signed distance. A kind a column does not serve has a refusing function there.</summary>
internal sealed record SimShapeRow(ColliderShapeKind Kind, bool Hollow, HollowPartnerManifold PartnerManifold,
    Func<SimCollider, float> Extent, Func<SimCollider, Vector3, Vector3> Support, ColliderBounds Bounds, ColliderRolling Rolling,
    ColliderCrossings Crossings, Func<SimCollider, Vector3, float> SignedDistance);

/// <summary>One ordered shape pair's narrowphase cell: its contact function, called with the pair swapped when the function takes the
/// second collider first.</summary>
internal readonly record struct PairCell(PairCollide Collide, bool Swapped);

/// <summary>The simulation's collider shape tables: one row per <see cref="ColliderShapeKind"/> and one narrowphase cell per ordered pair of
/// kinds (Box2D v3's registered pair functions). Every pair with a hollow side meets through the hollow contact query with the hollow
/// collider second (the first collider's when both are hollow). An undefined kind is refused.</summary>
internal static class ShapeRoutes
{
    private const int Count = (int)ColliderShapeKind.Frustum + 1;

    /// <summary>The plane collider's tight box is its half-space within this distance of its point on each axis (D7).</summary>
    public const float PlaneHalfWidth = 100f;

    private static readonly SimShapeRow[] Rows =
    [
        Solid(ColliderShapeKind.Sphere, HollowPartnerManifold.Point, c => c.Radius,
            (c, d) => c.Position + c.Radius * d, SphereBounds, (_, c, _) => WorkshopConstraintSolver.SphereRolling(c), SegmentCrossings.Sphere),
        Solid(ColliderShapeKind.Box, HollowPartnerManifold.Reduced, c => MathF.Sqrt(c.Hx * c.Hx + c.Hy * c.Hy + c.Hz * c.Hz),
            BoxSupport, BoxBounds, (_, _, _) => default, SegmentCrossings.Box),
        Solid(ColliderShapeKind.Plane, HollowPartnerManifold.Reduced, _ => 0f,
            (_, _) => throw new ArgumentException("A finite body requires finite support geometry."), PlaneBounds,
            (_, _, _) => default, SegmentCrossings.Plane, SegmentCrossings.PlaneDistance),
        Solid(ColliderShapeKind.Cylinder, HollowPartnerManifold.Reduced, c => MathF.Sqrt(c.Radius * c.Radius + c.Hy * c.Hy),
            WorkshopCollisionKernels.CylinderSupport, CylinderBounds, WorkshopConstraintSolver.CylinderRolling, SegmentCrossings.Cylinder),
        HollowRow(ColliderShapeKind.Tube),
        HollowRow(ColliderShapeKind.Torus),
        HollowRow(ColliderShapeKind.Frustum)
    ];

    private static readonly PairCell[] Pairs = BuildPairs();

    /// <summary>The kind's row; an undefined value is refused as an unsupported shape.</summary>
    public static SimShapeRow Row(ColliderShapeKind kind) =>
        (uint)kind < Count ? Rows[(int)kind] : throw new ArgumentException("Unsupported shape.");

    /// <summary>The ordered pair's narrowphase cell; an undefined value is refused as an unsupported shape.</summary>
    public static PairCell Pair(ColliderShapeKind a, ColliderShapeKind b) =>
        (uint)a < Count && (uint)b < Count ? Pairs[(int)a * Count + (int)b] : throw new ArgumentException("Unsupported shape.");

    private static SimShapeRow Solid(ColliderShapeKind kind, HollowPartnerManifold manifold, Func<SimCollider, float> extent,
        Func<SimCollider, Vector3, Vector3> support, ColliderBounds bounds, ColliderRolling rolling, ColliderCrossings crossings,
        Func<SimCollider, Vector3, float>? signedDistance = null) =>
        new(kind, ShapeGeometry.Row(kind).Profile is not null, manifold, extent, support, bounds, rolling, crossings,
            signedDistance ?? SegmentCrossings.MaterialDistance);

    private static SimShapeRow HollowRow(ColliderShapeKind kind) =>
        Solid(kind, HollowPartnerManifold.Complete, WorkshopCollisionKernels.HollowReach,
            (c, d) => WorkshopCollisionKernels.Hollow(c).SupportNear(d, c.Position), HollowBounds,
            (p, c, _) => WorkshopConstraintSolver.HollowRolling(p, c), SegmentCrossings.March);

    private static PairCell[] BuildPairs()
    {
        var cells = new PairCell[Count * Count];
        foreach (var a in Rows)
            foreach (var b in Rows)
                if (a.Hollow || b.Hollow)
                    cells[(int)a.Kind * Count + (int)b.Kind] = new(WorkshopCollisionKernels.CollideHollow, a.Hollow);
        Cell(cells, ColliderShapeKind.Sphere, ColliderShapeKind.Sphere, WorkshopCollisionKernels.CollideSphereSphere);
        Cell(cells, ColliderShapeKind.Sphere, ColliderShapeKind.Plane, WorkshopCollisionKernels.CollideSpherePlane);
        Cell(cells, ColliderShapeKind.Box, ColliderShapeKind.Sphere, WorkshopCollisionKernels.CollideBoxSphere);
        Cell(cells, ColliderShapeKind.Box, ColliderShapeKind.Plane, WorkshopCollisionKernels.CollideBoxPlane);
        Cell(cells, ColliderShapeKind.Box, ColliderShapeKind.Box, WorkshopCollisionKernels.CollideBoxBox);
        Cell(cells, ColliderShapeKind.Cylinder, ColliderShapeKind.Plane, WorkshopCollisionKernels.CollideCylinderPlane);
        Cell(cells, ColliderShapeKind.Cylinder, ColliderShapeKind.Sphere, WorkshopCollisionKernels.CollideCylinderSphere);
        Cell(cells, ColliderShapeKind.Cylinder, ColliderShapeKind.Box, WorkshopCollisionKernels.CollideCylinderBox);
        Cell(cells, ColliderShapeKind.Cylinder, ColliderShapeKind.Cylinder, WorkshopCollisionKernels.CollideCylinderCylinder);
        // Two planes are both static: the pair makes no contact.
        cells[(int)ColliderShapeKind.Plane * Count + (int)ColliderShapeKind.Plane] = new(NoContact, false);
        return cells;
    }

    /// <summary>A solid pair's function, registered for its own order and, for two different kinds, swapped for the reverse order. A
    /// pair of one kind keeps declaration order.</summary>
    private static void Cell(PairCell[] cells, ColliderShapeKind first, ColliderShapeKind second, PairCollide collide)
    {
        cells[(int)second * Count + (int)first] = new(collide, true);
        cells[(int)first * Count + (int)second] = new(collide, false);
    }

    private static void NoContact(SimCollider first, SimCollider second, float margin, List<ContactPoint> contacts) { }

    private static Vector3 BoxSupport(SimCollider c, Vector3 direction) => c.Position +
        (Vector3.Dot(direction, c.U0) >= 0f ? c.Hx : -c.Hx) * c.U0 +
        (Vector3.Dot(direction, c.U1) >= 0f ? c.Hy : -c.Hy) * c.U1 +
        (Vector3.Dot(direction, c.U2) >= 0f ? c.Hz : -c.Hz) * c.U2;

    private static void PlaneBounds(SimCollider c, out Vector3 min, out Vector3 max) => PlaneBox(c.Position, c.U1, out min, out max);

    /// <summary>The box of the cube <paramref name="point"/> ± <see cref="PlaneHalfWidth"/> intersected with the half-space
    /// n·(x − p) ≤ 0, per axis in closed form (D7): along axis k, the extreme coordinate reachable with every other axis at the cube face
    /// that lowers n·(x − p) most.</summary>
    public static void PlaneBox(Vector3 point, Vector3 normal, out Vector3 min, out Vector3 max)
    {
        const float w = PlaneHalfWidth;
        var total = MathF.Abs(normal.X) + MathF.Abs(normal.Y) + MathF.Abs(normal.Z);
        var (lowX, highX) = PlaneAxis(normal.X, total);
        var (lowY, highY) = PlaneAxis(normal.Y, total);
        var (lowZ, highZ) = PlaneAxis(normal.Z, total);
        min = point + new Vector3(lowX, lowY, lowZ);
        max = point + new Vector3(highX, highY, highZ);

        static (float Low, float High) PlaneAxis(float n, float total)
        {
            var bound = w * (total - MathF.Abs(n));
            return n > 0f ? (-w, MathF.Min(w, bound / n)) : n < 0f ? (MathF.Max(-w, bound / n), w) : (-w, w);
        }
    }

    private static void SphereBounds(SimCollider c, out Vector3 min, out Vector3 max)
    {
        var r = new Vector3(c.Radius);
        (min, max) = (c.Position - r, c.Position + r);
    }

    private static void BoxBounds(SimCollider c, out Vector3 min, out Vector3 max)
    {
        var extent = new Vector3(
            c.Hx * MathF.Abs(c.U0.X) + c.Hy * MathF.Abs(c.U1.X) + c.Hz * MathF.Abs(c.U2.X),
            c.Hx * MathF.Abs(c.U0.Y) + c.Hy * MathF.Abs(c.U1.Y) + c.Hz * MathF.Abs(c.U2.Y),
            c.Hx * MathF.Abs(c.U0.Z) + c.Hy * MathF.Abs(c.U1.Z) + c.Hz * MathF.Abs(c.U2.Z));
        (min, max) = (c.Position - extent, c.Position + extent);
    }

    /// <summary>The cylinder: its exact rotated extents h |a_i| + r √(1 − a_i²).</summary>
    private static void CylinderBounds(SimCollider c, out Vector3 min, out Vector3 max)
    {
        var extent = new Vector3(WorkshopCollisionKernels.CylinderProjection(c, Vector3.UnitX),
            WorkshopCollisionKernels.CylinderProjection(c, Vector3.UnitY), WorkshopCollisionKernels.CylinderProjection(c, Vector3.UnitZ));
        (min, max) = (c.Position - extent, c.Position + extent);
    }

    /// <summary>Shared conservative bounds enclose every posed hollow collider and partial sweep.</summary>
    private static void HollowBounds(SimCollider c, out Vector3 min, out Vector3 max) => WorkshopCollisionKernels.Hollow(c).Bounds(out min, out max);
}
