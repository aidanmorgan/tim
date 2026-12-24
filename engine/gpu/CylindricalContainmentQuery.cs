using System;
using System.Numerics;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>Complete material containment in a finite cylindrical region, with independently authored boundary allowance. The distance
/// from an axis is convex, so a solid reaches farthest from it on a corner or a rim, and that farthest reach
/// (<see cref="ShapeGeometryRow.RadialReach"/>) decides without dividing a surface.</summary>
public static class CylindricalContainmentQuery
{
    /// <summary>Halvings of the quarter turn that holds a rim's farthest point: the angle to an f32's precision.</summary>
    private const int RimSteps = 24;

    /// <summary>Below this sine a rim's plane is square to the axis, and any direction across the axis serves as its widest.</summary>
    private const float SquareSine = 1e-4f;

    public static bool Contains(HollowPartner region, HollowPartner shape, float allowance)
    {
        if (region.Shape != ColliderShapeKind.Cylinder || !float.IsFinite(allowance) || allowance < 0f)
            throw new ArgumentException("Containment requires a finite cylindrical region and nonnegative allowance.");
        var high = Vector3.Dot(MaterialSupport.Point(shape, region.U1) - region.Position, region.U1);
        var low = Vector3.Dot(MaterialSupport.Point(shape, -region.U1) - region.Position, region.U1);
        return high <= region.Hy + allowance && low >= -region.Hy - allowance && Reach(region, shape) <= region.Radius + allowance;
    }

    /// <summary>The farthest distance of a solid's material from the axis (position and U1) of <paramref name="axis"/>.</summary>
    internal static float Reach(HollowPartner axis, HollowPartner shape) => ShapeGeometry.Row(shape.Shape).RadialReach(axis, shape);

    internal static float Sphere(HollowPartner axis, HollowPartner shape) => Radial(axis, shape.Position) + shape.Radius;

    internal static float Box(HollowPartner axis, HollowPartner shape)
    {
        var reach = 0f;
        for (var x = -1; x <= 1; x += 2)
            for (var y = -1; y <= 1; y += 2)
                for (var z = -1; z <= 1; z += 2)
                    reach = MathF.Max(reach, Radial(axis, shape.Position + x * shape.Hx * shape.U0 + y * shape.Hy * shape.U1 + z * shape.Hz * shape.U2));
        return reach;
    }

    /// <summary>A solid of revolution between two rims: its outer radii at −h and +h.</summary>
    internal static float Rims(HollowPartner axis, HollowPartner shape, float bottom, float top) => MathF.Max(
        Rim(axis, shape.Position - shape.Hy * shape.U1, shape.U1, bottom),
        Rim(axis, shape.Position + shape.Hy * shape.U1, shape.U1, top));

    /// <summary>A torus is every point within its tube's radius of its centreline, so it reaches the tube's radius beyond a point of the
    /// centreline that is farther from the axis than its neighbours: at most two (<see cref="Farthest"/>). A segment holds those its
    /// sweep reaches, and otherwise reaches farthest on the rim of an end.</summary>
    internal static float Torus(HollowPartner axis, HollowPartner shape)
    {
        var (far, other) = Farthest(axis, shape.Position, shape.U1, shape.Radius);
        var full = shape.Hz == ColliderDeclaration.FullSweep;
        var reach = full ? 0f : MathF.Max(End(0f), End(shape.Hz));
        if (Holds(far)) reach = MathF.Max(reach, Centreline(far));
        if (other is { } second && Holds(second)) reach = MathF.Max(reach, Centreline(second));
        return reach;

        float Centreline(Vector3 direction) => Radial(axis, shape.Position + shape.Radius * direction) + shape.Hy;

        float End(float angle)
        {
            var (sin, cos) = MathF.SinCos(angle);
            return Rim(axis, shape.Position + shape.Radius * (cos * shape.U0 + sin * shape.U2), cos * shape.U2 - sin * shape.U0, shape.Hy);
        }

        bool Holds(Vector3 direction)
        {
            if (full) return true;
            var angle = MathF.Atan2(Vector3.Dot(direction, shape.U2), Vector3.Dot(direction, shape.U0));
            return (angle < 0f ? angle + MathF.Tau : angle) <= shape.Hz;
        }
    }

    private static float Rim(HollowPartner axis, Vector3 centre, Vector3 normal, float radius) =>
        Radial(axis, centre + radius * Farthest(axis, centre, normal, radius).Direction);

    /// <summary>The directions from a circle's centre to its points farther from the axis than their neighbours: the farthest, and the
    /// second when there is one. Seen along the axis the circle is an ellipse. With the angle taken from its long axis, on the side to
    /// which its centre is offset, the distance rises to the farthest point and falls after it within the first quarter turn. The
    /// second lies in the next quarter, when the offset lies inside the ellipse's evolute.</summary>
    private static (Vector3 Direction, Vector3? Other) Farthest(HollowPartner axis, Vector3 centre, Vector3 normal, float radius)
    {
        var cross = Vector3.Cross(normal, axis.U1);
        var wide = cross.Length() > SquareSine ? Vector3.Normalize(cross) : axis.U0;
        var narrow = Vector3.Cross(normal, wide);
        var offset = centre - axis.Position;
        offset -= Vector3.Dot(offset, axis.U1) * axis.U1;
        if (Vector3.Dot(offset, wide) < 0f) wide = -wide;
        if (Vector3.Dot(offset, narrow) < 0f) narrow = -narrow;
        var (a, b) = (Vector3.Dot(offset, wide), Vector3.Dot(offset, narrow));
        var along = Vector3.Dot(narrow, axis.U1);
        // How much more the circle spreads along its long axis than along its short one.
        var spread = radius * along * along;
        var second = MathF.Pow(a, 2f / 3f) + MathF.Pow(b, 2f / 3f) < MathF.Pow(spread, 2f / 3f)
            ? Between(MathF.PI - MathF.Atan2(MathF.Cbrt(b), MathF.Cbrt(a)), MathF.PI) : (Vector3?)null;
        return (Between(0f, MathF.PI / 2f), second);

        Vector3 Between(float low, float high)
        {
            for (var step = 0; step < RimSteps; step++)
            {
                var middle = .5f * (low + high);
                var (sin, cos) = MathF.SinCos(middle);
                // The rate at which the squared distance grows with the angle, over twice the radius.
                if (b * cos - a * sin - spread * sin * cos > 0f) low = middle;
                else high = middle;
            }
            var (s, c) = MathF.SinCos(low);
            return c * wide + s * narrow;
        }
    }

    private static float Radial(HollowPartner axis, Vector3 point)
    {
        var delta = point - axis.Position;
        return (delta - Vector3.Dot(delta, axis.U1) * axis.U1).Length();
    }
}
