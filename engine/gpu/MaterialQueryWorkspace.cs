using System;
using System.Numerics;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>Demand-grown geometry scratch owned by one execution context, never shared across concurrent callers.</summary>
public sealed class MaterialQueryWorkspace
{
    private readonly MaterialSweepQuery _sweep = new();
    private readonly CylindricalContainmentQuery _containment = new();

    public MaterialQueryResult SweepMaterial(HollowPartner moving, HollowPartner obstacle, Vector3 translation) =>
        _sweep.Sweep(moving, obstacle, translation);

    /// <summary>Whether a solid is in a region (<see cref="MaterialSweepQuery.Overlaps"/>).</summary>
    public MaterialQueryResult OverlapsMaterial(HollowPartner region, HollowPartner solid) => _sweep.Overlaps(region, solid);

    /// <summary>The surface points this workspace's sweeps have measured (<see cref="MaterialSweepQuery.Measured"/>).</summary>
    public long SweepPoints => _sweep.Measured;

    /// <summary>Complete material containment in a chamber region (ENGINE-CAPABILITY-INSTANCES D14), with its boundary allowance: a
    /// cylinder through its exact query; a box by the material's support along each of its six face normals, exact because a box is
    /// convex, so it holds the material exactly when it holds the material's convex hull.</summary>
    public MaterialContainmentResult ContainsMaterial(HollowPartner region, HollowPartner shape, float allowance) => region.Shape switch
    {
        ColliderShapeKind.Cylinder => _containment.Contains(region, shape, allowance),
        ColliderShapeKind.Box => BoxContains(region, shape, allowance),
        _ => throw new ArgumentException("Containment requires a box or cylindrical region.")
    };

    private static MaterialContainmentResult BoxContains(HollowPartner region, HollowPartner shape, float allowance)
    {
        if (!float.IsFinite(allowance) || allowance < 0f) throw new ArgumentException("Containment requires a nonnegative allowance.");
        var x = Slab(region.U0, region.Hx); var y = Slab(region.U1, region.Hy); var z = Slab(region.U2, region.Hz);
        if (x == MaterialContainmentResult.Outside || y == MaterialContainmentResult.Outside || z == MaterialContainmentResult.Outside)
            return MaterialContainmentResult.Outside;
        return x == MaterialContainmentResult.Unresolved || y == MaterialContainmentResult.Unresolved ||
            z == MaterialContainmentResult.Unresolved ? MaterialContainmentResult.Unresolved : MaterialContainmentResult.Inside;

        MaterialContainmentResult Slab(Vector3 axis, float half)
        {
            var high = Vector3.Dot(MaterialSupport.Point(shape, axis) - region.Position, axis);
            var low = Vector3.Dot(MaterialSupport.Point(shape, -axis) - region.Position, axis);
            if (!float.IsFinite(high) || !float.IsFinite(low)) return MaterialContainmentResult.Unresolved;
            return high <= half + allowance && low >= -half - allowance ? MaterialContainmentResult.Inside : MaterialContainmentResult.Outside;
        }
    }
}
