using System;
using System.Numerics;

namespace CuriousContraptions.Gpu;

/// <summary>Whether the material of two finite shapes, solid or hollow, overlaps by more than a slop, told from their surfaces: where it
/// does, some of the one's surface lies in the other's material, and where the one's material passes through the other or is wholly
/// inside it, that surface may be far from every corner, edge and rim. One law for every kind, from its geometry row
/// (<see cref="ShapeGeometry"/>).</summary>
internal static class MaterialOverlapQuery
{
    /// <summary>The largest patch of a surface that is judged by its middle alone (m, middle to corner). Curved surfaces 0.3 m in radius that
    /// are 1 mm into each other share a spot 5 cm wide, so such a patch lies in it; what is less is a contact, for the contact candidates.</summary>
    private const float SmallPatch = .01f;
    /// <summary>More cells than one patch can leave open: a side of 32 m halved to <see cref="SmallPatch"/>, twelve times each way.</summary>
    private const int MostOpen = 32;

    private readonly record struct Cell(float U0, float U1, float V0, float V1);

    /// <summary>Whether a plane surely parts the shapes, but for the slop: square to an axis of one of them, to both their main axes, or
    /// to the line between their centres. Most parts that touch are told here.</summary>
    public static bool Parted(HollowPartner one, HollowPartner other, float slop)
    {
        var between = other.Position - one.Position;
        ReadOnlySpan<Vector3> directions = [one.U0, one.U1, one.U2, other.U0, other.U1, other.U2, between, Vector3.Cross(one.U1, other.U1),
            between - Vector3.Dot(between, one.U1) * one.U1, between - Vector3.Dot(between, other.U1) * other.U1];
        foreach (var direction in directions)
        {
            var length = direction.Length();
            if (!(length > 1e-4f)) continue;
            var way = Vector3.Dot(direction, between) < 0f ? -direction / length : direction / length;
            if (Vector3.Dot(MaterialSupport.Point(one, way), way) - Vector3.Dot(MaterialSupport.Point(other, -way), way) <= slop) return true;
        }
        return false;
    }

    /// <summary>Whether a point of the first shape's surface lies deeper than the slop in the other's material. A patch is halved until its
    /// middle is further from that material than the patch is large, or until it is a <see cref="SmallPatch"/>.</summary>
    public static bool SurfaceIn(HollowPartner shape, HollowPartner other, float slop)
    {
        Span<Cell> open = stackalloc Cell[MostOpen];
        for (var face = 0; face < MaterialSurface.Count(shape); face++)
        {
            var surface = new MaterialSurface(shape, face);
            var size = surface.DerivativeBounds * .5f;
            if (size.X == 0f || size.Y == 0f) continue; // No surface: the bore of a solid ring.
            var left = 0;
            open[left++] = new(0f, 1f, 0f, 1f);
            while (left > 0)
            {
                var cell = open[--left];
                var (u, v) = (.5f * (cell.U0 + cell.U1), .5f * (cell.V0 + cell.V1));
                var (alongU, alongV) = ((cell.U1 - cell.U0) * size.X, (cell.V1 - cell.V0) * size.Y);
                var distance = HollowContactQuery.SurfaceDistance(other, surface.Point(u, v), out _, out _);
                if (distance < -slop) return true;
                var reach = MathF.Sqrt(alongU * alongU + alongV * alongV);
                if (distance >= reach - slop || reach <= SmallPatch) continue;
                (open[left++], open[left++]) = alongU >= alongV
                    ? (cell with { U0 = u }, cell with { U1 = u }) : (cell with { V0 = v }, cell with { V1 = v });
            }
        }
        return false;
    }
}
