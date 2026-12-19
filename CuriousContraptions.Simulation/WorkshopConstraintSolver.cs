using System;
using System.Collections.Generic;
using System.Numerics;
using CuriousContraptions.Gpu;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Simulation;

/// <summary>The contact quantities the row assembly (L4), L7's clamps and the contact observations share: the substep, the contact and
/// velocity envelopes, a contact point's Jacobian, a pair's restitution and bounce threshold and the rolling geometry rule. The kernel
/// (<c>Rows</c>) solves every row; nothing here solves one.</summary>
internal static class WorkshopConstraintSolver
{
    /// <summary>The physical substep h (s), 1 / WorkshopCadenceSettings.PhysicalFrequency: the one value every row, including the revolute
    /// friction bound (RevoluteRows.FrictionImpulseLimit), is solved over.</summary>
    public const float SubstepSeconds = RevoluteRows.SubstepSeconds;
    public const float ContactSlop = PhysicalTolerance.ContactSeparationMetres;
    /// <summary>The narrowphase's fixed contact margin (m), to which L3 adds each pair's relative motion over the substep: the reach
    /// within which a pair's points enter the manifold. Not the speculative slop s_slop of the contact rows
    /// (<c>Rows.ContactRowAssembly.SpeculativeSlop</c>).</summary>
    public const float NarrowphaseMargin = 0.004f;
    public const float MaxLinearSpeed = 64f;
    public const float MaxAngularSpeed = 128f;
    public const float SpeedClamp = 64f * (1f - (1f / 1048576f));
    public const float SpinClamp = 128f * (1f - (1f / 1048576f));

    /// <summary>The factor that brings (x, y, z) within <paramref name="limit"/>: 1 inside it, 0 when a lane is not finite
    /// (a NaN or infinite vector has no direction to keep).</summary>
    public static float EnvelopeScale(float x, float y, float z, float limit)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z)) return 0f;
        var length = MathF.Sqrt(x * x + y * y + z * z);
        if (!(length > limit)) return 1f;
        if (float.IsFinite(length)) return limit / length;
        // Finite lanes whose squared length overflows f32 still clamp along their direction: measure the length relative to the
        // largest lane.
        var largest = MathF.Max(MathF.Abs(x), MathF.Max(MathF.Abs(y), MathF.Abs(z)));
        x /= largest; y /= largest; z /= largest;
        return limit / largest / MathF.Sqrt(x * x + y * y + z * z);
    }

    /// <summary><paramref name="v"/> brought within <paramref name="limit"/> by <see cref="EnvelopeScale"/>; a zero scale assigns zero,
    /// since NaN or infinity times 0 would stay NaN.</summary>
    public static Vector3 Clamped(Vector3 v, float limit)
    {
        var k = EnvelopeScale(v.X, v.Y, v.Z, limit);
        return k == 0f ? Vector3.Zero : v * k;
    }

    /// <summary>Clamp 1 on a body (Physics Core §7 Max Speeds): its velocity and spin each brought within their clamp by
    /// <see cref="Clamped"/>, the one clamp rule.</summary>
    public static void ClampVelocity(SimBody b)
    {
        var v = Clamped(new(b.Vx, b.Vy, b.Vz), SpeedClamp);
        var w = Clamped(new(b.Wx, b.Wy, b.Wz), SpinClamp);
        b.Vx = v.X; b.Vy = v.Y; b.Vz = v.Z;
        b.Wx = w.X; b.Wy = w.Y; b.Wz = w.Z;
    }

    /// <summary>The contact's row along <paramref name="direction"/>: each body's arm is the contact point less its centre of mass.</summary>
    public static ImpulseJacobian ContactRow(ContactPoint c, Vector3 direction) =>
        new(c.A, direction, Vector3.Cross(c.Point - c.A.CentreOfMass, direction),
            c.B, -direction, -Vector3.Cross(c.Point - c.B.CentreOfMass, direction));

    /// <summary>A collider pair's restitution e, the product of its two colliders' restitutions (L4's contact rows).</summary>
    public static float PairRestitution(SimCollider a, SimCollider b) => a.Restitution * b.Restitution;

    /// <summary>A collider pair's bounce threshold, the larger of its two colliders' (Physics Core §5.6 item 4).</summary>
    public static float PairBounceThreshold(SimCollider a, SimCollider b) => MathF.Max(a.BounceThreshold, b.BounceThreshold);

    /// <summary>The rolling geometry rule (Physics Core §5.6 item 2), L4's rolling rows' (<c>Rows.ContactRowAssembly</c>).</summary>
    internal enum RollingSupport : byte { Flat, Line, Point }
    internal readonly record struct RollingSurface(float Arm, Vector3 Axis, RollingSupport Support);

    internal static RollingSurface SupportFootprint(List<ContactPoint> points, Vector3 normal, Span<Vector3> projected)
    {
        if (points.Count == 0) return new(0, Vector3.Zero, RollingSupport.Point);
        var scale = 0f;
        for (var i = 0; i < points.Count; i++)
        {
            var point = points[i];
            var p = Vector3.Abs(point.Point);
            scale = MathF.Max(scale, MathF.Max(p.X + p.Y + p.Z,
                MathF.Max(WorkshopCollisionKernels.ColliderExtent(point.ColA), WorkshopCollisionKernels.ColliderExtent(point.ColB))));
            var offset = point.Point - points[0].Point;
            projected[i] = offset - Vector3.Dot(offset, normal) * normal;
        }
        var resolution = PhysicalTolerance.ContactSupportResolutionMetres(scale, ContactSlop);
        var squaredResolution = resolution * resolution;
        var longest = 0f; var first = 0; var second = 0;
        for (var i = 0; i < projected.Length; i++)
            for (var j = i + 1; j < projected.Length; j++)
            {
                var squared = Vector3.DistanceSquared(projected[i], projected[j]);
                if (squared <= longest) continue;
                longest = squared; first = i; second = j;
            }
        if (longest <= squaredResolution) return new(0, Vector3.Zero, RollingSupport.Point);
        var axis = Vector3.Normalize(projected[second] - projected[first]);
        foreach (var point in projected)
        {
            var offset = point - projected[first];
            var across = offset - Vector3.Dot(offset, axis) * axis;
            if (across.LengthSquared() > squaredResolution) return default;
        }
        return new(0, axis, RollingSupport.Line);
    }

    internal static RollingSurface CombineRolling(RollingSurface a, RollingSurface b)
    {
        if (a.Support == RollingSupport.Flat) return b;
        if (b.Support == RollingSupport.Flat) return a;
        var arm = MathF.Max(a.Arm, b.Arm);
        if (a.Support == RollingSupport.Point || b.Support == RollingSupport.Point)
            return new(arm, Vector3.Zero, RollingSupport.Point);
        var dot = Vector3.Dot(a.Axis, b.Axis);
        return MathF.Abs(dot) >= WorkshopCollisionKernels.LineAlignment
            ? new(arm, Vector3.Normalize(dot >= 0f ? a.Axis + b.Axis : a.Axis - b.Axis), RollingSupport.Line)
            : new(arm, Vector3.Zero, RollingSupport.Point);
    }

    // One geometry rule: a point support rolls about both tangents, a line about
    // its curved direction's perpendicular axis, and a flat support contributes none.
    internal static RollingSurface RollingGeometry(ContactPoint p, SimCollider collider, bool sideA) =>
        ShapeRoutes.Row(collider.Shape).Rolling(p, collider, sideA);

    /// <summary>A sphere rolls about both tangents with its radius as the arm.</summary>
    internal static RollingSurface SphereRolling(SimCollider collider) => new(collider.Radius, Vector3.Zero, RollingSupport.Point);

    /// <summary>A cylinder rolls about its axis on a curved-side (axis-supported) contact; a cap contact is flat.</summary>
    internal static RollingSurface CylinderRolling(ContactPoint p, SimCollider collider, bool sideA) =>
        (sideA ? p.SupportA : p.SupportB) == ContactSupport.Axis ? new(collider.Radius, collider.U1, RollingSupport.Line) : default;

    /// <summary>A hollow solid's rolling geometry from the curvature of its surface at the contact.</summary>
    internal static RollingSurface HollowRolling(ContactPoint p, SimCollider collider)
    {
        var hollow = WorkshopCollisionKernels.Hollow(collider);
        hollow.Distance(p.Point, out var surface, out var outward, out var feature);
        if (feature is HollowSurface.Start or HollowSurface.End) return default;
        var delta = surface - collider.Position;
        var radial = delta - Vector3.Dot(delta, collider.U1) * collider.U1;
        var rho = radial.Length();
        if (!(rho > 0f)) return default;
        radial /= rho;
        var azimuth = Vector3.Cross(collider.U1, radial);
        var meridian = Vector3.Cross(outward, azimuth);
        var tubeRadius = feature == HollowSurface.Bore ? collider.Hx : collider.Hy;
        var meridional = hollow.Annular ? (feature == HollowSurface.Bore ? -1f : 1f) / tubeRadius : 0f;
        // The outer surface's convex half is closed: where its circumferential curvature reaches zero (a ring lying flat touches its
        // tube's lowest circle) it takes the convex half's limit, an infinite radius that the reach caps. A witness within the contact
        // support resolution of that boundary, measured along the profile's arc, lies on it: its reconstruction cannot place it on
        // either side.
        var magnitude = Vector3.Abs(p.Point);
        var resolution = PhysicalTolerance.ContactSupportResolutionMetres(
            MathF.Max(magnitude.X + magnitude.Y + magnitude.Z, WorkshopCollisionKernels.ColliderExtent(collider)), ContactSlop);
        var radialShare = Vector3.Dot(outward, radial);
        if (meridional < 0f || radialShare < -resolution * meridional) return default;
        var first = CappedRadius(MathF.Max(0f, radialShare) / rho, hollow.Reach);
        var second = meridional > 0f ? CappedRadius(meridional, hollow.Reach) : 0f;
        return CurvedSurface(first, second, collider.U1, meridian, p.Normal);
    }

    /// <summary>A principal curvature's rolling radius, capped at the collider's reach (a flat direction takes the cap).</summary>
    private static float CappedRadius(float curvature, float reach) => curvature * reach <= 1f ? reach : 1f / curvature;

    /// <summary>A hollow surface's rolling support from its two principal radii: both curved, a point; one curved, a line along the flat
    /// direction (the axis, or across the meridian); neither, none.</summary>
    private static RollingSurface CurvedSurface(float first, float second, Vector3 axis, Vector3 meridian, Vector3 normal)
    {
        if (first > 0f && second > 0f) return new(MathF.Max(first, second), Vector3.Zero, RollingSupport.Point);
        if (first > 0f) return new(first, axis, RollingSupport.Line);
        if (second > 0f) return new(second, Vector3.Normalize(Vector3.Cross(meridian, normal)), RollingSupport.Line);
        return default;
    }
}
