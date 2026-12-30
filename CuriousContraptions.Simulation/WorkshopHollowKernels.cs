using System;
using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Simulation;

// ---- engine-hollow-shapes: the true hollow kinds (owner decision "true hollow shapes", 25 Oct 2026) ----
// A Tube, Frustum or Torus collider is read only through its posed HollowSolid (engine/gpu/HollowGeometry.cs): its exact signed
// distance field, its support point and its rim circles. The query is independent of either body's motion mode.
internal static partial class WorkshopCollisionKernels
{
    /// <summary>The posed solid of a hollow collider (its lanes as admitted); a solid kind has no hollow profile and is refused.</summary>
    internal static HollowSolid Hollow(SimCollider c) =>
        new(c.Shape, c.Position, c.U0, c.U1, c.U2, c.Radius, c.Hx, c.Hy, c.Hz);

    /// <summary>The radius of a ball about the collider's centre that contains it.</summary>
    internal static float HollowReach(SimCollider c) => Hollow(c).Reach;


    /// <summary>Whether two posed colliders interpenetrate by more than <paramref name="slop"/> (m): a pair with a hollow collider
    /// through the shared placement guard (<see cref="HollowContactQuery.Overlaps"/>), any other pair through the narrowphase's
    /// contact gaps at margin 0 (<see cref="GenerateManifold"/>). Colliders whose containing balls are apart cannot interpenetrate.
    /// Admission's initial overlap rule (Scene Graph &amp; Compilation §1); never called per tick.</summary>
    internal static bool Interpenetrates(SimCollider a, SimCollider b, float slop, List<ContactPoint> scratch)
    {
        if (Vector3.Distance(a.Position, b.Position) > ColliderExtent(a) + ColliderExtent(b)) return false;
        if (ShapeRoutes.Row(a.Shape).Hollow) return HollowContactQuery.Overlaps(Partner(b), Hollow(a), slop);
        if (ShapeRoutes.Row(b.Shape).Hollow) return HollowContactQuery.Overlaps(Partner(a), Hollow(b), slop);
        scratch.Clear();
        GenerateManifold(a, b, 0f, scratch);
        foreach (var point in scratch)
            if (point.Gap < -slop) return true;
        return false;
    }

    /// <summary>The narrowphase cell of every pair with a hollow side: the partner (any kind) against the hollow collider.</summary>
    internal static void CollideHollow(SimCollider partner, SimCollider collider, float margin, List<ContactPoint> contacts)
    {
        var manifold = ShapeRoutes.Row(partner.Shape).PartnerManifold;
        Span<HollowContact> candidates = stackalloc HollowContact[HollowContactQuery.Capacity];
        var count = HollowContactQuery.Measure(Partner(partner), Hollow(collider), margin, candidates);
        var first = contacts.Count;
        for (var i = 0; i < count; i++)
        {
            var point = candidates[i];
            contacts.Add(manifold == HollowPartnerManifold.Point
                ? MakeContact(partner.Body, collider.Body, partner, collider, point.Normal, point.Point, point.Gap, point.Feature)
                : CylinderContact(partner, collider, point.Normal, point.Point, point.Gap, point.Feature,
                    point.Support == HollowContactSupport.Axis ? ContactSupport.Axis : ContactSupport.Material, ContactSupport.Material));
        }
        // No measured scene has shown the reduction drop a loaded region of a solid partner; a solid pressed into two opposed regions of
        // a thin hollow collider at once, both loaded, is unproven (ENGINE-TUNNEL-QUALIFICATION).
        if (manifold == HollowPartnerManifold.Reduced) ReduceSideManifold(contacts, first);
    }

    /// <summary>A hollow point lying within this distance of another hollow collider's surface lies on their shared seam (m).</summary>
    internal const float SeamTolerance = 1e-3f;


    /// <summary>A surface feature buried in another rigidly co-owned surface is not a boundary of their union.
    /// Static surfaces share the world frame, including snapped parts with different authored owners.
    /// Independent moving bodies never share this union. The nearer supporting contact must remain.</summary>
    public static void RemoveInternalFeatures(List<ContactManifold> manifolds, List<ContactPoint> contacts, ManifoldNeighbours neighbours)
    {
        neighbours.Index(manifolds);
        var removed = false;
        for (var m = 0; m < manifolds.Count; m++)
        {
            var points = manifolds[m].Points;
            for (var i = points.Count - 1; i >= 0; i--)
            {
                var current = points[i];
                var buried = IsInternalFeature(manifolds, neighbours, m, current);
                if (!buried) continue;
                points.RemoveAt(i);
                removed = true;
            }
        }
        if (!removed) return;
        manifolds.RemoveAll(manifold => manifold.Points.Count == 0);
        contacts.Clear();
        foreach (var manifold in manifolds) contacts.AddRange(manifold.Points);
    }

    /// <summary>The distances cost far more than finding a neighbour, and most points have none, so each is measured only once a
    /// neighbour's nearer contact asks for it.</summary>
    private static bool IsInternalFeature(List<ContactManifold> manifolds, ManifoldNeighbours neighbours, int m, ContactPoint current)
    {
        for (var side = 0; side < 2; side++)
        {
            var surface = side == 0 ? current.ColA : current.ColB;
            var partner = side == 0 ? current.B : current.A;
            if (surface.Shape == ColliderShapeKind.Plane) continue;
            Vector3? witness = null;
            foreach (var o in neighbours.Of(partner))
            {
                if (o == m || manifolds[o].Points.Count == 0) continue;
                var otherPoints = manifolds[o].Points;
                var first = otherPoints[0];
                var other = first.A == partner ? first.ColB : first.B == partner ? first.ColA : null;
                if (other is null || other == surface || other.Shape == ColliderShapeKind.Plane) continue;
                if (other.Body != surface.Body &&
                    !(other.Body.Motion == RigidMotionKind.Static && surface.Body.Motion == RigidMotionKind.Static)) continue;
                var nearest = float.PositiveInfinity;
                foreach (var point in otherPoints) nearest = MathF.Min(nearest, point.Gap);
                if (!(current.Gap > nearest + 1e-6f)) continue;
                if (witness is not { } touched)
                {
                    HollowContactQuery.SurfaceDistance(Partner(surface), current.Point, out touched, out _);
                    witness = touched;
                }
                if (HollowContactQuery.SurfaceDistance(Partner(other), touched, out _, out _) <= SeamTolerance) return true;
            }
        }
        return false;
    }

    /// <summary>One rigid pair's same-material witnesses share a coupled normal support set.</summary>
    public static void GroupRigidSupports(List<ContactManifold> manifolds, List<ContactPoint> contacts, List<ContactManifold> pool)
    {
        foreach (var point in contacts)
        {
            if (point.A.Id <= point.B.Id) continue;
            (point.A, point.B) = (point.B, point.A);
            (point.ColA, point.ColB) = (point.ColB, point.ColA);
            (point.SupportA, point.SupportB) = (point.SupportB, point.SupportA);
            (point.FaceA, point.FaceB) = (point.FaceB, point.FaceA);
            point.Nx = -point.Nx; point.Ny = -point.Ny; point.Nz = -point.Nz;
        }
        manifolds.Clear();
        foreach (var point in contacts)
        {
            ContactManifold? match = null;
            foreach (var manifold in manifolds)
            {
                var first = manifold.Points[0];
                if (point.A != first.A || point.B != first.B ||
                    point.ColA.MaterialSlot != first.ColA.MaterialSlot || point.ColB.MaterialSlot != first.ColB.MaterialSlot) continue;
                match = manifold;
                break;
            }
            if (match is null)
            {
                while (pool.Count <= manifolds.Count) pool.Add(new ContactManifold());
                match = pool[manifolds.Count];
                match.Points.Clear();
                manifolds.Add(match);
            }
            match.Points.Add(point);
        }
        foreach (var manifold in manifolds)
        {
            var group = manifold.Points;
            group.Sort((a, b) =>
            {
                var x = a.Px.CompareTo(b.Px); if (x != 0) return x;
                var y = a.Py.CompareTo(b.Py); if (y != 0) return y;
                return a.Pz.CompareTo(b.Pz);
            });
        }
        contacts.Clear();
        foreach (var manifold in manifolds) contacts.AddRange(manifold.Points);
    }

    internal static HollowPartner Partner(SimCollider collider) => new(collider.Shape,
        collider.Position, collider.U0, collider.U1, collider.U2, collider.Radius, collider.Hx, collider.Hy, collider.Hz);

}
