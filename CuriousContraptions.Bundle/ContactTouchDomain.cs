using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Bundle;

/// <summary>A touch row (Sensors §3): a unique identity; its owner form's colliders, each its owner body's; a target selector of a
/// defined kind that names a target exactly when it is Named; and a gap tolerance of 0 to 1/256 m. An empty set, a foreign collider
/// and a tolerance outside its range are typed refusals.</summary>
internal static class ContactTouchDomain
{
    public static void Validate(BundleEntry entry)
    {
        if (entry.Mechanical is not { } mechanical) return;
        ArgumentNullException.ThrowIfNull(mechanical.ContactTouches);
        var ids = new HashSet<LocalContactTouchId>();
        foreach (var touch in mechanical.ContactTouches)
        {
            GasCouplingDomain.ContactRowColliders(entry, touch.Body, touch.Form, touch.Colliders);
            ContactTouchDeclaration.ValidateTolerance(touch.Tolerance);
            if (touch.Id == default || !ids.Add(touch.Id) || !ClosedSet.IsDefined(touch.Target.Kind) ||
                (touch.Target.Kind == TargetSelectorKind.Named) == string.IsNullOrWhiteSpace(touch.Target.NamedTarget))
                throw new ArgumentException("Invalid touch row identity or target.");
        }
    }
}
