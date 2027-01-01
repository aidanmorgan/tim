using System;
using System.Numerics;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>Demand-grown geometry scratch owned by one execution context, never shared across concurrent callers.</summary>
public sealed class MaterialQueryWorkspace
{
    private readonly MaterialSweepQuery _sweep = new();

    public MaterialQueryResult SweepMaterial(HollowPartner moving, HollowPartner obstacle, Vector3 translation) =>
        _sweep.Sweep(moving, obstacle, translation);

    /// <summary>Whether a solid is in a region (<see cref="MaterialSweepQuery.Overlaps"/>).</summary>
    public MaterialQueryResult OverlapsMaterial(HollowPartner region, HollowPartner solid) => _sweep.Overlaps(region, solid);

    /// <summary>The surface points this workspace's sweeps have measured (<see cref="MaterialSweepQuery.Measured"/>).</summary>
    public long SweepPoints => _sweep.Measured;

    /// <summary>Complete material containment in a chamber region (ENGINE-CAPABILITY-INSTANCES D14), with its boundary allowance: a
    /// cylinder by the material's farthest reach from its axis (<see cref="CylindricalContainmentQuery"/>); a box by the material's
    /// support along each of its six face normals, exact because a box is convex, so it holds the material exactly when it holds the
    /// material's convex hull.</summary>
    public static bool ContainsMaterial(HollowPartner region, HollowPartner shape, float allowance) => region.Shape switch
    {
        ColliderShapeKind.Cylinder => CylindricalContainmentQuery.Contains(region, shape, allowance),
        ColliderShapeKind.Box => BoxContains(region, shape, allowance),
        ColliderShapeKind.Sphere or ColliderShapeKind.Plane or ColliderShapeKind.Tube or ColliderShapeKind.Torus or ColliderShapeKind.Frustum or _ =>
            throw new ArgumentException($"Containment requires a box or cylindrical region, not {region.Shape}.")
    };

    private static bool BoxContains(HollowPartner region, HollowPartner shape, float allowance)
    {
        if (!float.IsFinite(allowance) || allowance < 0f) throw new ArgumentException("Containment requires a nonnegative allowance.");
        return Slab(region.U0, region.Hx) && Slab(region.U1, region.Hy) && Slab(region.U2, region.Hz);

        bool Slab(Vector3 axis, float half) =>
            Vector3.Dot(MaterialSupport.Point(shape, axis) - region.Position, axis) <= half + allowance &&
            Vector3.Dot(MaterialSupport.Point(shape, -axis) - region.Position, axis) >= -half - allowance;
    }
}
