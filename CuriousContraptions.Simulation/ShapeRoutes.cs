using System;
using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation;

/// <summary>A narrowphase contact function for one ordered pair of collider shapes.</summary>
internal delegate void PairCollide(SimCollider first, SimCollider second, float margin, List<ContactPoint> contacts);

/// <summary>A collider's broadphase bounds, fattened by <c>fat</c> (m); a static plane's top is its height plus <c>slop</c>.</summary>
internal delegate void ColliderBounds(SimCollider collider, float fat, float slop, out Vector3 min, out Vector3 max);

/// <summary>A contact side's rolling geometry (Physics Core, rolling resistance).</summary>
internal delegate WorkshopConstraintSolver.RollingSurface ColliderRolling(ContactPoint point, SimCollider collider, bool sideA);

/// <summary>How the hollow contact query's candidates against this partner become contacts: a sphere's are point contacts that keep
/// every candidate; a plane's, box's or cylinder's are reduced to four side points; another hollow solid's keep every candidate (four
/// thin-wall drops crossed with the reduction, measured, Hollow SDF Geometry §3).</summary>
internal enum HollowPartnerManifold : byte { Point, Reduced, Complete }

/// <summary>One simulation collider kind's row (S6f, owner decision 24h): its physics kind, whether it is a true hollow kind (from its
/// geometry row's profile), its hollow-partner manifold, containing-ball extent, support point, broadphase bounds and rolling geometry.
/// A kind a column does not serve has a refusing function there.</summary>
internal sealed record SimShapeRow(ShapeKind Kind, ColliderShapeKind PhysicsKind, bool Hollow, HollowPartnerManifold PartnerManifold,
    Func<SimCollider, float> Extent, Func<SimCollider, Vector3, Vector3> Support, ColliderBounds Bounds, ColliderRolling Rolling);

/// <summary>One ordered shape pair's narrowphase cell: its contact function, called with the pair swapped when the function takes the
/// second collider first.</summary>
internal readonly record struct PairCell(PairCollide Collide, bool Swapped);

/// <summary>The simulation's collider shape tables: one row per <see cref="ShapeKind"/> and one narrowphase cell per ordered pair of
/// kinds (Box2D v3's registered pair functions). Every pair with a hollow side meets through the hollow contact query with the hollow
/// collider second (the first collider's when both are hollow). An undefined kind is refused.</summary>
internal static class ShapeRoutes
{
    private const int Count = (int)ShapeKind.Frustum + 1;

    private static readonly SimShapeRow[] Rows =
    [
        Solid(ShapeKind.Sphere, ColliderShapeKind.Sphere, HollowPartnerManifold.Point, c => c.Radius,
            (c, d) => c.Position + c.Radius * d, SphereBounds, (_, c, _) => WorkshopConstraintSolver.SphereRolling(c)),
        Solid(ShapeKind.Box, ColliderShapeKind.Box, HollowPartnerManifold.Reduced, c => MathF.Sqrt(c.Hx * c.Hx + c.Hy * c.Hy + c.Hz * c.Hz),
            BoxSupport, BoxBounds, (_, _, _) => default),
        Solid(ShapeKind.Plane, ColliderShapeKind.Plane, HollowPartnerManifold.Reduced, _ => 0f,
            (_, _) => throw new ArgumentException("A finite body requires finite support geometry."), PlaneBounds,
            (_, _, _) => default),
        Solid(ShapeKind.Cylinder, ColliderShapeKind.Cylinder, HollowPartnerManifold.Reduced, c => MathF.Sqrt(c.Radius * c.Radius + c.Hy * c.Hy),
            WorkshopCollisionKernels.CylinderSupport, CylinderBounds, WorkshopConstraintSolver.CylinderRolling),
        HollowRow(ShapeKind.Tube, ColliderShapeKind.Tube),
        HollowRow(ShapeKind.Torus, ColliderShapeKind.Torus),
        HollowRow(ShapeKind.Frustum, ColliderShapeKind.Frustum)
    ];

    private static readonly PairCell[] Pairs = BuildPairs();

    /// <summary>The kind's row; an undefined value is refused as an unsupported shape.</summary>
    public static SimShapeRow Row(ShapeKind kind) =>
        (uint)kind < Count ? Rows[(int)kind] : throw new ArgumentException("Unsupported shape.");

    /// <summary>The ordered pair's narrowphase cell; an undefined value is refused as an unsupported shape.</summary>
    public static PairCell Pair(ShapeKind a, ShapeKind b) =>
        (uint)a < Count && (uint)b < Count ? Pairs[(int)a * Count + (int)b] : throw new ArgumentException("Unsupported shape.");

    private static SimShapeRow Solid(ShapeKind kind, ColliderShapeKind physics, HollowPartnerManifold manifold, Func<SimCollider, float> extent,
        Func<SimCollider, Vector3, Vector3> support, ColliderBounds bounds, ColliderRolling rolling) =>
        new(kind, physics, ShapeGeometry.Row(physics).Profile is not null, manifold, extent, support, bounds, rolling);

    private static SimShapeRow HollowRow(ShapeKind kind, ColliderShapeKind physics) =>
        Solid(kind, physics, HollowPartnerManifold.Complete, WorkshopCollisionKernels.HollowReach,
            (c, d) => WorkshopCollisionKernels.Hollow(c).SupportNear(d, c.Position), HollowBounds,
            (p, c, _) => WorkshopConstraintSolver.HollowRolling(p, c));

    private static PairCell[] BuildPairs()
    {
        var cells = new PairCell[Count * Count];
        foreach (var a in Rows)
            foreach (var b in Rows)
                if (a.Hollow || b.Hollow)
                    cells[(int)a.Kind * Count + (int)b.Kind] = new(WorkshopCollisionKernels.CollideHollow, a.Hollow);
        Cell(cells, ShapeKind.Sphere, ShapeKind.Sphere, WorkshopCollisionKernels.CollideSphereSphere);
        Cell(cells, ShapeKind.Sphere, ShapeKind.Plane, WorkshopCollisionKernels.CollideSpherePlane);
        Cell(cells, ShapeKind.Box, ShapeKind.Sphere, WorkshopCollisionKernels.CollideBoxSphere);
        Cell(cells, ShapeKind.Box, ShapeKind.Plane, WorkshopCollisionKernels.CollideBoxPlane);
        Cell(cells, ShapeKind.Box, ShapeKind.Box, WorkshopCollisionKernels.CollideBoxBox);
        Cell(cells, ShapeKind.Cylinder, ShapeKind.Plane, WorkshopCollisionKernels.CollideCylinderPlane);
        Cell(cells, ShapeKind.Cylinder, ShapeKind.Sphere, WorkshopCollisionKernels.CollideCylinderSphere);
        Cell(cells, ShapeKind.Cylinder, ShapeKind.Box, WorkshopCollisionKernels.CollideCylinderBox);
        Cell(cells, ShapeKind.Cylinder, ShapeKind.Cylinder, WorkshopCollisionKernels.CollideCylinderCylinder);
        // Two planes are both static: the pair makes no contact.
        cells[(int)ShapeKind.Plane * Count + (int)ShapeKind.Plane] = new(NoContact, false);
        return cells;
    }

    /// <summary>A solid pair's function, registered for its own order and, for two different kinds, swapped for the reverse order. A
    /// pair of one kind keeps declaration order.</summary>
    private static void Cell(PairCell[] cells, ShapeKind first, ShapeKind second, PairCollide collide)
    {
        cells[(int)second * Count + (int)first] = new(collide, true);
        cells[(int)first * Count + (int)second] = new(collide, false);
    }

    private static void NoContact(SimCollider first, SimCollider second, float margin, List<ContactPoint> contacts) { }

    private static Vector3 BoxSupport(SimCollider c, Vector3 direction) => c.Position +
        (Vector3.Dot(direction, c.U0) >= 0f ? c.Hx : -c.Hx) * c.U0 +
        (Vector3.Dot(direction, c.U1) >= 0f ? c.Hy : -c.Hy) * c.U1 +
        (Vector3.Dot(direction, c.U2) >= 0f ? c.Hz : -c.Hz) * c.U2;

    private static void PlaneBounds(SimCollider c, float fat, float slop, out Vector3 min, out Vector3 max)
    {
        min = new Vector3(-100f, -100f, -100f);
        max = new Vector3(100f, c.Py + slop, 100f);
    }

    private static void SphereBounds(SimCollider c, float fat, float slop, out Vector3 min, out Vector3 max)
    {
        var r = c.Radius;
        min = new Vector3(c.Px - r - fat, c.Py - r - fat, c.Pz - r - fat);
        max = new Vector3(c.Px + r + fat, c.Py + r + fat, c.Pz + r + fat);
    }

    private static void BoxBounds(SimCollider c, float fat, float slop, out Vector3 min, out Vector3 max)
    {
        var ex = c.Hx * MathF.Abs(c.U0.X) + c.Hy * MathF.Abs(c.U1.X) + c.Hz * MathF.Abs(c.U2.X);
        var ey = c.Hx * MathF.Abs(c.U0.Y) + c.Hy * MathF.Abs(c.U1.Y) + c.Hz * MathF.Abs(c.U2.Y);
        var ez = c.Hx * MathF.Abs(c.U0.Z) + c.Hy * MathF.Abs(c.U1.Z) + c.Hz * MathF.Abs(c.U2.Z);
        min = new Vector3(c.Px - ex - fat, c.Py - ey - fat, c.Pz - ez - fat);
        max = new Vector3(c.Px + ex + fat, c.Py + ey + fat, c.Pz + ez + fat);
    }

    /// <summary>The cylinder: its exact rotated extents h |a_i| + r √(1 − a_i²).</summary>
    private static void CylinderBounds(SimCollider c, float fat, float slop, out Vector3 min, out Vector3 max)
    {
        var ex = WorkshopCollisionKernels.CylinderProjection(c, Vector3.UnitX);
        var ey = WorkshopCollisionKernels.CylinderProjection(c, Vector3.UnitY);
        var ez = WorkshopCollisionKernels.CylinderProjection(c, Vector3.UnitZ);
        min = new Vector3(c.Px - ex - fat, c.Py - ey - fat, c.Pz - ez - fat);
        max = new Vector3(c.Px + ex + fat, c.Py + ey + fat, c.Pz + ez + fat);
    }

    /// <summary>Shared conservative bounds enclose every posed hollow collider and partial sweep.</summary>
    private static void HollowBounds(SimCollider c, float fat, float slop, out Vector3 min, out Vector3 max)
    {
        WorkshopCollisionKernels.Hollow(c).Bounds(out var low, out var high);
        min = low - new Vector3(fat, fat, fat);
        max = high + new Vector3(fat, fat, fat);
    }
}
