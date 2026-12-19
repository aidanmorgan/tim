using System;
using System.Numerics;

namespace CuriousContraptions.Gpu;

/// <summary>Analytic material boundary patches and derivative bounds for finite admitted collider shapes, each kind's from its
/// geometry row (<see cref="ShapeGeometry"/>).</summary>
internal readonly struct MaterialSurface(HollowPartner shape, int face)
{
    public static int Count(HollowPartner s) => ShapeGeometry.Row(s.Shape).SurfaceCount(s);

    public Vector2 DerivativeBounds => ShapeGeometry.Row(shape.Shape).DerivativeBounds(shape, face);

    public Vector3 Point(float u, float v) => ShapeGeometry.Row(shape.Shape).SurfacePoint(shape, face, u, v);

    internal static Vector2 BoxBounds(HollowPartner s, int face)
    {
        var sizes = new Vector3(s.Hx, s.Hy, s.Hz);
        return (face / 2) switch { 0 => new(2f * sizes.Y, 2f * sizes.Z),
            1 => new(2f * sizes.X, 2f * sizes.Z), _ => new(2f * sizes.X, 2f * sizes.Y) };
    }

    internal static Vector2 SphereBounds(HollowPartner s) => new(MathF.Tau * s.Radius, MathF.PI * s.Radius);

    internal static Vector2 TorusBounds(HollowPartner s, int face)
    {
        var sweep = s.Hz == ColliderDeclaration.FullSweep ? MathF.Tau : s.Hz;
        return face < 2 ? new(sweep * (s.Radius + s.Hy), MathF.Tau * (face == 0 ? s.Hy : s.Hx))
            : new(MathF.Tau * s.Hy, s.Hy - s.Hx);
    }

    internal static Vector2 CylinderBounds(HollowPartner s, int face) => RevolvedBounds(s, s.Radius, face > 0);

    internal static Vector2 TubeBounds(HollowPartner s, int face) => RevolvedBounds(s, s.Radius, face > 1);

    internal static Vector2 FrustumBounds(HollowPartner s, int face) => RevolvedBounds(s, s.Hz, face > 1);

    /// <summary>A revolved straight profile from radius r_0 at −h to <paramref name="top"/> at +h: its circumference and either a cap's
    /// radial span or the side generator's length.</summary>
    private static Vector2 RevolvedBounds(HollowPartner s, float top, bool cap)
    {
        var maximum = MathF.Max(s.Radius, top);
        return new(MathF.Tau * maximum, cap ? maximum : MathF.Sqrt(4f * s.Hy * s.Hy + (top - s.Radius) * (top - s.Radius)));
    }

    internal static Vector3 BoxPoint(HollowPartner s, int face, float u, float v)
    {
        var a = 2f * u - 1f; var b = 2f * v - 1f; var sign = face % 2 == 0 ? -1f : 1f;
        return s.Position + ((face / 2) switch
        {
            0 => sign * s.Hx * s.U0 + a * s.Hy * s.U1 + b * s.Hz * s.U2,
            1 => a * s.Hx * s.U0 + sign * s.Hy * s.U1 + b * s.Hz * s.U2,
            _ => a * s.Hx * s.U0 + b * s.Hy * s.U1 + sign * s.Hz * s.U2
        });
    }

    internal static Vector3 SpherePoint(HollowPartner s, float u, float v)
    {
        var latitude = MathF.PI * (v - .5f);
        return s.Position + s.Radius * (MathF.Cos(latitude) * Radial(s, MathF.Tau * u) + MathF.Sin(latitude) * s.U1);
    }

    internal static Vector3 CylinderPoint(HollowPartner s, int face, float u, float v)
    {
        var radius = face == 0 ? s.Radius : v * s.Radius;
        var height = face == 0 ? (2f * v - 1f) * s.Hy : face == 1 ? -s.Hy : s.Hy;
        return s.Position + radius * Radial(s, MathF.Tau * u) + height * s.U1;
    }

    private static Vector3 Radial(HollowPartner s, float angle) => MathF.Cos(angle) * s.U0 + MathF.Sin(angle) * s.U2;
}
