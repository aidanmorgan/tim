using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Bundle;

internal static class ChamberActuatorValidation
{
    public static IEnumerable<BundleError> Validate(BundleEntry entry)
    {
        if (entry.Mechanical is not { } mechanical) yield break;
        var path = entry.Metadata.Id + ".ChamberRegions";
        if (mechanical.ChamberRegions is null || mechanical.FiniteWorkActuators is null)
        {
            yield return new(BundleErrorCode.DeclarationCount, path);
            yield break;
        }
        var regions = new HashSet<LocalChamberRegionId>();
        foreach (var region in mechanical.ChamberRegions)
        {
            if (region.Id.Value == 0 || !regions.Add(region.Id))
                yield return new(BundleErrorCode.DuplicateId, path);
            var colliders = PackageBodyGeometry.Colliders(entry, region.Frame);
            if (colliders is null || region.ParticipationCollider.Value < 0 || region.ParticipationCollider.Value >= colliders.Count)
                yield return new(BundleErrorCode.UnresolvedReference, path + ".ParticipationCollider");
            // D14: the shape and the exit face are closed sets; a defined shape other than a box or a cylinder is out of range.
            if (!ClosedSet.IsDefined(region.Shape)) yield return new(BundleErrorCode.UndefinedEnum, path + ".Shape");
            else if (region.Shape is not (ColliderShapeKind.Box or ColliderShapeKind.Cylinder))
                yield return new(BundleErrorCode.OutOfRange, path + ".Shape");
            else if (!ClosedSet.IsDefined(region.Exit)) yield return new(BundleErrorCode.UndefinedEnum, path + ".Exit");
            else if (!ValidRegion(region)) yield return new(BundleErrorCode.OutOfRange, path + ".Geometry");
        }
        var actuators = new HashSet<LocalFiniteWorkActuatorId>();
        foreach (var actuator in mechanical.FiniteWorkActuators)
        {
            path = entry.Metadata.Id + ".FiniteWorkActuators";
            if (actuator.Id.Value == 0 || !actuators.Add(actuator.Id))
                yield return new(BundleErrorCode.DuplicateId, path);
            if (!regions.Contains(actuator.Region) || !(mechanical.EnergyStores ?? []).Any(store => store.Id == actuator.Store))
                yield return new(BundleErrorCode.UnresolvedReference, path + ".StoreOrRegion");
            if (!MechanicalValueDomain.TryRange(actuator.TargetSpeed, entry.Metadata.Parameters, ParameterUnit.MetrePerSecond, out var minimum, out var maximum) ||
                minimum < 0f || maximum > LinearVelocity.MaximumSpeed || !float.IsFinite(actuator.ExitPadding) || actuator.ExitPadding < 0f)
                yield return new(BundleErrorCode.OutOfRange, path + ".Release");
        }
    }

    private static bool ValidRegion(ChamberRegionDescriptor region)
    {
        if (!TargetSelectors.IsWellFormed(region.Target))
            return false;
        try
        {
            new ChamberRegionDeclaration(new(1), new(1), new(1), new(BodyTargetKind.AllDynamic, default),
                new(new(region.Position.X, region.Position.Y, region.Position.Z),
                    new(region.Rotation.X, region.Rotation.Y, region.Rotation.Z, region.Rotation.W)),
                region.Shape, new(region.HalfExtents.X, region.HalfExtents.Y, region.HalfExtents.Z), region.Exit, region.MinimumWidth,
                region.MaximumWidth, region.ContainmentAllowance, region.MaximumRelativeSpeed, region.Participation).Validate();
            return true;
        }
        catch (ArgumentException) { return false; }
    }
}
