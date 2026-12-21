using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using ClosedSet = CuriousContraptions.Gpu.ClosedSet;

namespace CuriousContraptions.Bundle;

internal static class DrivenSurfaceValidation
{
    public static IEnumerable<BundleError> Validate(BundleEntry entry)
    {
        if (entry.Mechanical is not { } mechanical) yield break;
        var ids = new HashSet<LocalDrivenSurfaceId>();
        var faces = new HashSet<(PackageBodyIndex, BodyColliderIndex, BoxFace)>();
        foreach (var surface in mechanical.DrivenSurfaces)
        {
            var path = entry.Metadata.Id + ".DrivenSurfaces";
            if (surface.Id.Value == 0 || !ids.Add(surface.Id) ||
                !faces.Add((surface.Carrier, surface.Collider, surface.Face)))
                yield return new(BundleErrorCode.DuplicateId, path);
            if (!ClosedSet.IsDefined(surface.Face) || surface.Source.Kind != CoordinateKind.Revolute ||
                surface.Source.Index < 0 || surface.Source.Index >= mechanical.Hinges.Count)
                yield return new(BundleErrorCode.OutOfRange, path + ".SourceOrFace");
            var colliders = PackageBodyGeometry.Colliders(entry, surface.Carrier);
            if (colliders is null || surface.Collider.Value < 0 || surface.Collider.Value >= colliders.Count)
            {
                yield return new(BundleErrorCode.UnresolvedReference, path + ".Collider");
                continue;
            }
            var collider = colliders[surface.Collider.Value];
            if (collider.ShapeKind != ColliderShapeKind.Box ||
                !ValidDirection(surface, collider.Rotation))
                yield return new(BundleErrorCode.OutOfRange, path + ".Geometry");
            if (!ValidTravel(surface.TravelPerRadian, entry.Metadata.Parameters))
                yield return new(BundleErrorCode.OutOfRange, path + ".TravelPerRadian");
        }
    }

    private static bool ValidDirection(DrivenSurfaceDescriptor surface, Quaternion rotation)
    {
        if (!ClosedSet.IsDefined(surface.Face)) return false;
        var length = surface.LocalDirection.LengthSquared();
        var normal = Vector3.Transform(BoxFaces.Normal(surface.Face), rotation);
        return float.IsFinite(length) && MathF.Abs(length - 1f) <= 1e-4f &&
            MathF.Abs(Vector3.Dot(normal, surface.LocalDirection)) <= 1e-4f;
    }

    private static bool ValidTravel(MechanicalValue travel, IReadOnlyList<ParameterDescriptor> parameters) =>
        MechanicalValueDomain.PlainBuildOnly(travel, parameters, ParameterUnit.MetrePerRadian, MechanicalValueDomain.NonZeroFinite,
            MechanicalValueDomain.NonZeroRange);
}
