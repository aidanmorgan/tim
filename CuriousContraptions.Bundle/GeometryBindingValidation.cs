using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Bundle;

/// <summary>The admission rules of a part's geometry bindings. Each names one declared target and a defined component (an
/// <c>Offset*</c> one for anything but a collider), is the only writer of that component, reads a declared Real parameter and is finite
/// over its range. A moved hinge, port, rim or socket is declared where its binding puts it at the parameter's default, so the position
/// the package states and the scene's locator are the default part's. A collider must keep an admissible shape over the whole range.</summary>
internal static class GeometryBindingValidation
{
    /// <summary>How far a declared position may lie from its binding's default, in metres: f32 rounding of a position of a few metres,
    /// far below anything visible.</summary>
    private const float DefaultAgreement = 1e-5f;

    public static IReadOnlyList<BundleError> Validate(BundleEntry entry)
    {
        var errors = new List<BundleError>();
        var path = entry.Metadata.Id + ".GeometryBindings";
        var written = new HashSet<(GeometryTarget, GeometryComponent)>();
        foreach (var binding in entry.GeometryBindings)
        {
            if (!written.Add((binding.Target, binding.Component))) errors.Add(new(BundleErrorCode.OutOfRange, path + ".DuplicateTarget"));
            Target(entry, binding, path, errors);
            Values(entry, binding, path, errors);
        }
        CylinderRadii(entry, path, errors);
        if (errors.Count == 0) Shapes(entry, path, errors);
        return errors;
    }

    private static void Target(BundleEntry entry, GeometryParameterBinding binding, string path, List<BundleError> errors)
    {
        if (!ClosedSet.IsDefined(binding.Component)) errors.Add(new(BundleErrorCode.UndefinedEnum, path + ".Component"));
        else if (binding.Target.Kind != GeometryTargetKind.Collider && !IsOffset(binding.Component))
            errors.Add(new(BundleErrorCode.GeometryBindingComponentNotOffset, path + ".Component"));
        if (!ClosedSet.IsDefined(binding.Target.Kind)) errors.Add(new(BundleErrorCode.UndefinedEnum, path + ".Target.Kind"));
        else if (!binding.Target.IsWellFormed() ||
            (binding.Target.Collider is { } collider ? !HasCollider(entry, collider) : Declared(entry, binding.Target) is null))
            errors.Add(new(BundleErrorCode.UnresolvedReference, path + ".Target"));
        // A clipped shaft's collider is cut each tick from its own declared extents, so nothing else may write it.
        else if (binding.Target.Collider is { } clipped && entry.Mechanical?.Extrusions?.Any(extrusion =>
            extrusion.MaterialBody == clipped.Body && extrusion.Collider == clipped.Collider) == true)
            errors.Add(new(BundleErrorCode.DuplicateId, path + ".GeometryWriter"));
    }

    private static void Values(BundleEntry entry, GeometryParameterBinding binding, string path, List<BundleError> errors)
    {
        var parameter = entry.Metadata.Parameters.FirstOrDefault(p => p.Key == binding.Parameter.Value && p.Kind == ParameterKind.Real);
        if (parameter.Key is null)
        {
            errors.Add(new(BundleErrorCode.UnresolvedReference, path + ".Parameter"));
            return;
        }
        if (!float.IsFinite(binding.Evaluate(parameter.Minimum)) || !float.IsFinite(binding.Evaluate(parameter.Maximum)))
        {
            errors.Add(new(BundleErrorCode.NonFinite, path));
            return;
        }
        if (binding.Target.Kind == GeometryTargetKind.Collider || !IsOffset(binding.Component) || Declared(entry, binding.Target) is not { } declared)
            return;
        var moved = GeometryPositions.WithOffset(declared, binding.Component, binding.Evaluate(parameter.Default));
        if (!(Vector3.Distance(moved, declared) <= DefaultAgreement)) errors.Add(new(BundleErrorCode.OutOfRange, path + ".Default"));
    }

    private static bool IsOffset(GeometryComponent component) =>
        component is GeometryComponent.OffsetX or GeometryComponent.OffsetY or GeometryComponent.OffsetZ;

    private static bool HasCollider(BundleEntry entry, LocalColliderReference collider) =>
        PackageBodyGeometry.Colliders(entry, collider.Body) is { } colliders && (uint)collider.Collider.Value < (uint)colliders.Count;

    /// <summary>The declared position of a hinge, port, rim or socket; null when the entry declares no such target.
    /// An undefined kind is none either: <see cref="Target"/> reports it, and the other rules still run.</summary>
    private static Vector3? Declared(BundleEntry entry, GeometryTarget target) => target.Kind switch
    {
        GeometryTargetKind.Hinge => (entry.Mechanical?.Hinges ?? []).Where((_, index) => index == target.Coordinate?.Index)
            .Select(hinge => (Vector3?)hinge.BaseFrame.Position).FirstOrDefault(),
        GeometryTargetKind.Port => entry.Ports.Where(port => port.Id == target.Port).Select(port => (Vector3?)port.LocalPosition).FirstOrDefault(),
        GeometryTargetKind.Rim => entry.Ports.Where(port => port.Id == target.Port).Select(port => port.MechanicalRim?.Centre).FirstOrDefault(),
        GeometryTargetKind.Socket => (entry.SnapSockets?.SocketLocators ?? []).Where(locator => locator.Id == target.Socket)
            .Select(locator => (Vector3?)locator.Position).FirstOrDefault(),
        GeometryTargetKind.Collider or _ => null
    };

    /// <summary>A cylinder is (r, h, r): its radial lanes are bound together or not at all, so every evaluation keeps X = Z.</summary>
    private static void CylinderRadii(BundleEntry entry, string path, List<BundleError> errors)
    {
        foreach (var target in Bound(entry))
        {
            if (!HasCollider(entry, target) ||
                PackageBodyGeometry.Colliders(entry, target.Body)![target.Collider.Value].ShapeKind != ColliderShapeKind.Cylinder) continue;
            (ParameterId, float, float)[] Lane(GeometryComponent component) => entry.GeometryBindings
                .Where(binding => binding.Target.Collider == target && binding.Component == component)
                .Select(binding => (binding.Parameter, binding.Multiplier, binding.Offset)).ToArray();
            if (!Lane(GeometryComponent.HalfExtentX).SequenceEqual(Lane(GeometryComponent.HalfExtentZ)))
                errors.Add(new(BundleErrorCode.OutOfRange, $"{path}.Body[{target.Body.Value}].Collider[{target.Collider.Value}].CylinderRadius"));
        }
    }

    private static LocalColliderReference[] Bound(BundleEntry entry) =>
        entry.GeometryBindings.Select(binding => binding.Target.Collider).OfType<LocalColliderReference>().Distinct().ToArray();

    /// <summary>Every parameter-driven collider dimension against its floor at its parameters' extremes: each bound body is evaluated
    /// (<see cref="BundleGeometry.Shapes"/>, the runtime's one evaluator and the declaration's one dimension rule) at every corner of the
    /// bound parameters' declared ranges, all of them together, since one dimension can couple two lanes bound to different parameters
    /// (a tube's wall is its outer radius less its bore). Corners suffice: each bound lane is affine in its parameter, every floor is a
    /// linear inequality in the lanes (a frustum's bore against its narrower end takes the larger of two), and the partial torus's inner
    /// arc is a product of two positive affine factors, monotone or concave along each parameter, so a breach anywhere in the ranges is a
    /// breach at a corner. A dimension below its floor at any corner is refused with admission's typed reason (Physics Core §3.1,
    /// Thinnest Admitted Solid), so a part is never admitted with a setting Run would refuse. A frustum's taper r_0 − r_1 is refused
    /// where it is zero, an equality a corner check alone can miss: the taper is affine over the ranges (a difference of two affine
    /// lanes), so its values over them span exactly the interval between its smallest and largest corner values, and it reaches zero
    /// inside the ranges exactly when its corner values do not all share one strict sign; such a frustum is refused with
    /// <see cref="AdmissionRefusal.FrustumWithoutTaper"/>.</summary>
    private static void Shapes(BundleEntry entry, string path, List<BundleError> errors)
    {
        var bound = Bound(entry);
        if (bound.Length == 0) return;
        var tapers = new Dictionary<LocalColliderReference, (bool Rising, bool Falling)>();
        foreach (var values in Corners(entry))
        {
            var at = string.Join(", ", values.Select(pair => $"{pair.Key} = {pair.Value}"));
            try
            {
                foreach (var body in bound.Select(target => target.Body).Distinct())
                {
                    var shapes = BundleGeometry.Shapes(entry, body, values);
                    foreach (var target in bound.Where(target => target.Body == body)) Taper(target, shapes[target.Collider.Value], tapers);
                }
            }
            catch (AdmissionRefusedException refused)
            {
                errors.Add(new(BundleErrorCode.AdmissionRefused, $"{path}: {refused.Reason} at {at}") { Refusal = refused.Reason });
                return;
            }
            catch (ArgumentException)
            {
                errors.Add(new(BundleErrorCode.OutOfRange, $"{path}.EvaluatedGeometry at {at}"));
                return;
            }
        }
        foreach (var (target, seen) in tapers)
            if (seen.Rising && seen.Falling)
            {
                errors.Add(new(BundleErrorCode.AdmissionRefused, $"{path}: {AdmissionRefusal.FrustumWithoutTaper} for body {target.Body.Value}, " +
                    $"collider {target.Collider.Value}, whose taper changes sign across its parameters' ranges") { Refusal = AdmissionRefusal.FrustumWithoutTaper });
                return;
            }
    }

    private static void Taper(LocalColliderReference target, ColliderDescriptor shape, Dictionary<LocalColliderReference, (bool Rising, bool Falling)> tapers)
    {
        if (shape.ShapeKind != ColliderShapeKind.Frustum) return;
        var taper = shape.Radius - shape.HalfExtents.Z;
        tapers.TryGetValue(target, out var seen);
        tapers[target] = (seen.Rising || taper > 0f, seen.Falling || taper < 0f);
    }

    /// <summary>The part's parameters at every combination of the ends of the ranges its colliders are bound to.</summary>
    private static IEnumerable<IReadOnlyDictionary<string, float>> Corners(BundleEntry entry)
    {
        var ranges = entry.GeometryBindings.Where(binding => binding.Target.Kind == GeometryTargetKind.Collider)
            .Select(binding => binding.Parameter.Value).Distinct(StringComparer.Ordinal)
            .Select(key => entry.Metadata.Parameters.First(parameter => parameter.Key == key)).ToArray();
        for (var corner = 0; corner < 1 << ranges.Length; corner++)
        {
            var values = new Dictionary<string, float>(BundleGeometry.Parameters(entry), StringComparer.Ordinal);
            for (var p = 0; p < ranges.Length; p++) values[ranges[p].Key] = (corner >> p & 1) == 0 ? ranges[p].Minimum : ranges[p].Maximum;
            yield return values;
        }
    }
}
