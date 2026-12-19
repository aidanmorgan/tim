using System;
using System.Numerics;

namespace CuriousContraptions.Gpu;

/// <summary>Actual outer material support, shared by chamber extents and continuous plane clearance; each kind's rule is its geometry
/// row's (<see cref="ShapeGeometry"/>).</summary>
public static class MaterialSupport
{
    public static Vector3 Point(HollowPartner shape, Vector3 direction)
    {
        if (!(direction.LengthSquared() > 0f) || !float.IsFinite(direction.LengthSquared()))
            throw new ArgumentException("Support direction must be finite and nonzero.", nameof(direction));
        return ShapeGeometry.Row(shape.Shape).Support(shape, direction);
    }

    internal static Vector3 Sphere(HollowPartner shape, Vector3 direction) => shape.Position + shape.Radius * Vector3.Normalize(direction);

    internal static Vector3 Box(HollowPartner shape, Vector3 direction) => shape.Position +
        Sign(Vector3.Dot(direction, shape.U0)) * shape.Hx * shape.U0 + Sign(Vector3.Dot(direction, shape.U1)) * shape.Hy * shape.U1 +
        Sign(Vector3.Dot(direction, shape.U2)) * shape.Hz * shape.U2;

    internal static Vector3 Cylinder(HollowPartner shape, Vector3 direction)
    {
        var radial = Vector3.Dot(direction, shape.U0) * shape.U0 + Vector3.Dot(direction, shape.U2) * shape.U2;
        if (radial.LengthSquared() > 0f) radial = Vector3.Normalize(radial);
        return shape.Position + Sign(Vector3.Dot(direction, shape.U1)) * shape.Hy * shape.U1 + shape.Radius * radial;
    }

    private static float Sign(float value) => value > 0f ? 1f : value < 0f ? -1f : 0f;
}
