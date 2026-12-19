using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Bundle;

/// <summary>What one coordinate kind is inside a package declaration: how many joints of that kind the package declares, whether the
/// joint at an index carries a drive, the unit of a ratio from this kind to the other kind, the presentation actuator flavour it
/// cannot bind, and the flavour that may bind an undriven joint (none when every binding needs a drive).</summary>
internal sealed record PackageCoordinateRoute(Func<MechanicalPayload, int> Count, Func<MechanicalPayload, int, bool> HasDrive,
    ParameterUnit CrossRatioUnit, PresentationActuator ExcludedActuator, PresentationActuator? DriveOptionalActuator);

/// <summary>The package coordinate table: one row per <see cref="CoordinateKind"/>, read by transmission and presentation validation
/// and by the supply graph's driven-coordinate list, which enumerates the rows in declaration order.</summary>
internal static class PackageCoordinates
{
    /// <summary>The rows in declaration order: a package's driven coordinates list its prismatic drives before its revolute ones.</summary>
    internal static readonly ImmutableArray<(CoordinateKind Kind, PackageCoordinateRoute Route)> Ordered =
    [
        (CoordinateKind.Prismatic, new(static mechanical => mechanical.Sliders.Count,
            static (mechanical, index) => mechanical.Sliders[index].Drive is not null, ParameterUnit.RadianPerMetre,
            ExcludedActuator: PresentationActuator.RevoluteAngle, DriveOptionalActuator: null)),
        (CoordinateKind.Revolute, new(static mechanical => mechanical.Hinges.Count,
            static (mechanical, index) => mechanical.Hinges[index].Drive is not null, ParameterUnit.MetrePerRadian,
            ExcludedActuator: PresentationActuator.PrismaticDrive, DriveOptionalActuator: PresentationActuator.RevoluteAngle)),
    ];

    private static readonly FrozenDictionary<CoordinateKind, PackageCoordinateRoute> Routes = OneRowPerKind();

    public static bool TryGet(CoordinateKind kind, [MaybeNullWhen(false)] out PackageCoordinateRoute route) =>
        Routes.TryGetValue(kind, out route);

    /// <summary>The keyed view of <see cref="Ordered"/>; a kind with a second row is refused when the table is built.</summary>
    private static FrozenDictionary<CoordinateKind, PackageCoordinateRoute> OneRowPerKind()
    {
        var routes = new Dictionary<CoordinateKind, PackageCoordinateRoute>();
        foreach (var (kind, route) in Ordered) routes.Add(kind, route);
        return routes.ToFrozenDictionary();
    }
}
