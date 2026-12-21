using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Abstractions.Mechanical;

namespace CuriousContraptions.Bundle;

internal static class MechanicalTransmissionValidation
{
    public static IEnumerable<BundleError> Validate(BundleEntry entry)
    {
        if (entry.Mechanical is not { } mechanical) yield break;
        var path = entry.Metadata.Id + ".Transmissions";
        if (mechanical.Transmissions is null)
        {
            yield return new(BundleErrorCode.DeclarationCount, path);
            yield break;
        }
        var ids = new HashSet<LocalMechanicalTransmissionId>();
        var outputs = PortCoordinates(entry.Ports, PortRole.Drive);
        var inputs = PortCoordinates(entry.Ports, PortRole.DriveIn);
        foreach (var item in mechanical.Transmissions)
        {
            if (item.Id.Value == 0 || !ids.Add(item.Id))
                yield return new(BundleErrorCode.DuplicateId, path);
            if (!ValidCoordinate(item.Driving, mechanical) ||
                !ValidCoordinate(item.Driven, mechanical) ||
                item.Driving == item.Driven)
                yield return new(BundleErrorCode.OutOfRange, path + ".Coordinates");
            else if (!outputs.Add(item.Driving) || !inputs.Add(item.Driven))
                yield return new(BundleErrorCode.OutOfRange, path + ".Role");
            if (!ValidRatio(item.Ratio, entry.Metadata.Parameters, RatioUnit(item.Driving.Kind, item.Driven.Kind)) || !ClosedSet.IsDefined(item.ConstraintKind))
                yield return new(BundleErrorCode.OutOfRange, path + ".Ratio");
            if (item.CloseSeconds is { } closeSeconds && !ValidCloseSeconds(closeSeconds, entry.Metadata.Parameters))
                yield return new(BundleErrorCode.OutOfRange, path + ".CloseSeconds");
        }
    }

    /// <summary>The coordinates of every mechanical port of one role, of any coordinate kind: one connection per role.</summary>
    private static HashSet<CoordinateReference> PortCoordinates(IReadOnlyList<PortDescriptor> ports, PortRole role)
    {
        var indices = new HashSet<CoordinateReference>();
        foreach (var port in ports)
            if (port.Domain == SimulationDomain.Mechanical && port.Role == role && port.Coordinate is { } coord)
                indices.Add(coord);
        return indices;
    }

    private static bool ValidCoordinate(CoordinateReference coordinate, MechanicalPayload mechanical) =>
        coordinate.Index >= 0 && PackageCoordinates.TryGet(coordinate.Kind, out var route) && coordinate.Index < route.Count(mechanical);

    /// <summary>A same-kind ratio is dimensionless, checked first, so two ends of one undefined kind also read as dimensionless; a
    /// cross-kind ratio has the driving kind's cross unit; an undefined driving kind beside a different driven kind has no unit, so
    /// only a constant ratio can pass. Every entry with an undefined kind is already refused on <c>.Coordinates</c>.</summary>
    private static ParameterUnit? RatioUnit(CoordinateKind driving, CoordinateKind driven) =>
        driving == driven ? ParameterUnit.None : PackageCoordinates.TryGet(driving, out var route) ? route.CrossRatioUnit : null;

    private static bool ValidRatio(MechanicalValue ratio, IReadOnlyList<ParameterDescriptor> parameters, ParameterUnit? unit) =>
        MechanicalValueDomain.PlainBuildOnly(ratio, parameters, unit, MechanicalValueDomain.NonZeroFinite, MechanicalValueDomain.NonZeroRange);

    private static bool ValidCloseSeconds(MechanicalValue closeSeconds, IReadOnlyList<ParameterDescriptor> parameters) =>
        MechanicalValueDomain.PlainBuildOnly(closeSeconds, parameters, ParameterUnit.Second, MechanicalTransmissionDeclaration.IsTimedDuration,
            TimedRange);

    private static bool TimedRange(ParameterDescriptor parameter) =>
        MechanicalTransmissionDeclaration.IsTimedDuration(parameter.Minimum) &&
        MechanicalTransmissionDeclaration.IsTimedDuration(parameter.Maximum) && parameter.Minimum <= parameter.Maximum;
}
