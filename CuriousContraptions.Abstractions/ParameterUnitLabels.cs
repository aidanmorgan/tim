using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics;

namespace CuriousContraptions.Abstractions;

/// <summary>The words of the units: what a player reads after a value.</summary>
public static class ParameterUnitLabels
{
    private static readonly FrozenDictionary<ParameterUnit, string> Labels = new Dictionary<ParameterUnit, string>
    {
        [ParameterUnit.None] = "",
        [ParameterUnit.InverseSecond] = "s⁻¹",
        [ParameterUnit.RadianPerSecondPerNewton] = "rad/s/N",
        [ParameterUnit.NewtonSecond] = "N·s",
        [ParameterUnit.Pascal] = "Pa",
        [ParameterUnit.Metre] = "m",
        [ParameterUnit.Kilogram] = "kg",
        [ParameterUnit.Second] = "s",
        [ParameterUnit.MetrePerSecond] = "m/s",
        [ParameterUnit.MetrePerSecondSquared] = "m/s²",
        [ParameterUnit.NewtonPerMetre] = "N/m",
        [ParameterUnit.NewtonSecondPerMetre] = "N·s/m",
        [ParameterUnit.Joule] = "J",
        [ParameterUnit.Watt] = "W",
        [ParameterUnit.Degree] = "°",
        [ParameterUnit.RadianPerSecond] = "rad/s",
        [ParameterUnit.NewtonMetre] = "N·m",
        [ParameterUnit.Newton] = "N",
        [ParameterUnit.MetrePerRadian] = "m/rad",
        [ParameterUnit.RadianPerMetre] = "rad/m",
    }.ToFrozenDictionary();

    /// <summary>The label of a unit; empty for a plain number.</summary>
    public static string Of(ParameterUnit unit) => Labels.TryGetValue(unit, out var label) ? label
        : throw new UnreachableException("The admitted schema contains an undefined parameter unit.");

    /// <summary>What stands behind a value of this unit: a space and the label, or nothing for a plain number.</summary>
    public static string After(ParameterUnit unit) => Of(unit) is { Length: > 0 } label ? " " + label : "";
}
