using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Bundle;

internal static class ClippedExtrusionValidation
{
    public static IEnumerable<BundleError> Validate(BundleEntry entry)
    {
        if (entry.Mechanical is not { } mechanical) yield break;
        if (mechanical.Extrusions is null)
        {
            yield return new(BundleErrorCode.OutOfRange, entry.Metadata.Id + ".Extrusions");
            yield break;
        }
        var written = new HashSet<(PackageBodyIndex, BodyColliderIndex)>();
        foreach (var extrusion in mechanical.Extrusions)
        {
            var path = entry.Metadata.Id + ".Extrusions";
            if (!written.Add((extrusion.MaterialBody, extrusion.Collider)))
                yield return new(BundleErrorCode.DuplicateId, path + ".Collider");
            if (extrusion.Coordinate.Kind != CoordinateKind.Prismatic || extrusion.Coordinate.Index < 0 ||
                extrusion.Coordinate.Index >= mechanical.Sliders.Count || extrusion.ClippingBody.Value != 0 ||
                extrusion.MaterialBody.Value != extrusion.Coordinate.Index + 1)
            {
                yield return new(BundleErrorCode.UnresolvedReference, path + ".CoordinateBodies");
                continue;
            }
            var slider = mechanical.Sliders[extrusion.Coordinate.Index];
            var colliders = PackageBodyGeometry.Colliders(entry, extrusion.MaterialBody) ?? [];
            if (extrusion.Collider.Value < 0 || extrusion.Collider.Value >= colliders.Count)
            {
                yield return new(BundleErrorCode.UnresolvedReference, path + ".Collider");
                continue;
            }
            var collider = colliders[extrusion.Collider.Value];
            var (admitted, refusal) = Domain(extrusion, slider, entry.Metadata.Parameters);
            if (refusal is { } reason)
                yield return new(BundleErrorCode.AdmissionRefused, path + ".Geometry") { Refusal = reason };
            else if (!admitted || !Aligned(extrusion, slider, collider))
                yield return new(BundleErrorCode.OutOfRange, path + ".Geometry");
            if (mechanical.DrivenSurfaces.Any(surface => surface.Carrier == extrusion.MaterialBody && surface.Collider == extrusion.Collider))
                yield return new(BundleErrorCode.DuplicateId, path + ".GeometryWriter");
        }
    }

    /// <summary>The compiled declaration's one rule (cross-section floors and exposure over the travel) over the slider's whole
    /// parameter domain: its smallest lower limit and its largest upper limit. A floor breach carries admission's typed reason.</summary>
    private static (bool Admitted, AdmissionRefusal? Refusal) Domain(ClippedExtrusionDescriptor extrusion, PrismaticSliderDescriptor slider,
        IReadOnlyList<ParameterDescriptor> parameters)
    {
        if (!MechanicalValueDomain.TryRange(slider.LowerLimit, parameters, ParameterUnit.Metre, out var lower, out _) ||
            !MechanicalValueDomain.TryRange(slider.UpperLimit, parameters, ParameterUnit.Metre, out _, out var upper)) return (false, null);
        // Placeholder identities: the package's own coordinate and body references are checked by Validate above.
        try
        {
            new CuriousContraptions.Gpu.ClippedExtrusionDeclaration(new(1), new(2), new(1), extrusion.Cut, extrusion.DistalOffset,
                extrusion.HalfExtents).Validate(lower, upper);
            return (true, null);
        }
        catch (AdmissionRefusedException refused) { return (false, refused.Reason); }
        catch (ArgumentException) { return (false, null); }
    }

    private static bool Aligned(ClippedExtrusionDescriptor extrusion, PrismaticSliderDescriptor slider, ColliderDescriptor collider)
    {
        var centre = slider.MovingFrame.Position + Vector3.Transform(
            new Vector3(0f, (extrusion.Cut + extrusion.DistalOffset) * .5f, 0f), slider.MovingFrame.Rotation);
        var half = new Vector3(extrusion.HalfExtents.X, (extrusion.DistalOffset - extrusion.Cut) * .5f, extrusion.HalfExtents.Y);
        // Same authored-frame admission precision as slider rotations; this excludes an independent collider axis/offset.
        return collider.ShapeKind == ColliderShapeKind.Box && Vector3.Distance(collider.Offset, centre) <= 1e-4f &&
            Vector3.Distance(collider.HalfExtents, half) <= 1e-4f &&
            MathF.Abs(Quaternion.Dot(collider.Rotation, slider.MovingFrame.Rotation)) >= 1f - 1e-4f;
    }
}
