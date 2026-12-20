using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Bundle;

/// <summary>Admission of the bounded scalar/product domain; no runtime expression interpreter.</summary>
public static class MechanicalValueDomain
{
    /// <summary>How a declared value of one source ranges over its parameters in the reader's unit: a scalar source (constant,
    /// parameter, negated parameter) by its constant or its parameter's declared bounds, a product only in watts by its operands.</summary>
    internal delegate bool RangeReader(MechanicalValue value, IReadOnlyList<ParameterDescriptor> parameters, ParameterUnit unit,
        out float minimum, out float maximum);

    /// <summary>The range table: one row per <see cref="MechanicalValueSource"/>.</summary>
    internal static readonly FrozenDictionary<MechanicalValueSource, RangeReader> Ranges = new Dictionary<MechanicalValueSource, RangeReader>
    {
        { MechanicalValueSource.Constant, ScalarValueRange },
        { MechanicalValueSource.Parameter, ScalarValueRange },
        { MechanicalValueSource.Product, ProductValueRange },
        { MechanicalValueSource.NegatedParameter, ScalarValueRange },
    }.ToFrozenDictionary();

    public static bool TryRange(MechanicalValue value, IReadOnlyList<ParameterDescriptor> parameters, ParameterUnit unit,
        out float minimum, out float maximum)
    {
        minimum = maximum = 0f;
        return Ranges.TryGetValue(value.Source, out var range) && range(value, parameters, unit, out minimum, out maximum);
    }

    private static bool ScalarValueRange(MechanicalValue value, IReadOnlyList<ParameterDescriptor> parameters, ParameterUnit unit,
        out float minimum, out float maximum)
    {
        minimum = maximum = 0f;
        return value.Product is null &&
            ScalarRange(value.Source, value.Constant, value.Parameter, parameters, unit, out minimum, out maximum);
    }

    private static bool ProductValueRange(MechanicalValue value, IReadOnlyList<ParameterDescriptor> parameters, ParameterUnit unit,
        out float minimum, out float maximum)
    {
        minimum = maximum = 0f;
        return unit == ParameterUnit.Watt && value.Constant == 0f && value.Parameter is null &&
            value.Product is { HasPowerUnits: true } product && ProductRange(product, parameters, out minimum, out maximum);
    }

    private static bool ProductRange(MechanicalProduct product, IReadOnlyList<ParameterDescriptor> parameters,
        out float minimum, out float maximum)
    {
        minimum = maximum = 0f;
        var a = product.Left;
        var b = product.Right;
        if (!MechanicalValueSources.Plain(a.Source) || !MechanicalValueSources.Plain(b.Source)) return false;
        if (!ScalarRange(a.Source, a.Constant, a.Parameter, parameters, a.Unit, out var amin, out var amax) ||
            !ScalarRange(b.Source, b.Constant, b.Parameter, parameters, b.Unit, out var bmin, out var bmax) ||
            amin < 0f || bmin < 0f) return false;
        minimum = amin * bmin;
        maximum = amax * bmax;
        return float.IsFinite(minimum) && float.IsFinite(maximum);
    }

    private static bool ScalarRange(MechanicalValueSource source, float constant, string? key,
        IReadOnlyList<ParameterDescriptor> parameters, ParameterUnit unit, out float minimum, out float maximum)
    {
        minimum = maximum = 0f;
        if (!MechanicalValueSources.TryGet(source, out var route)) return false;
        if (route.ReadsConstant && key is null && float.IsFinite(constant))
        {
            minimum = maximum = constant;
            return true;
        }
        if (route.ParameterSign == 0 || constant != 0f || key is null || OrderedReal(parameters, key, unit) is not { } parameter) return false;
        minimum = route.ParameterSign < 0 ? -parameter.Maximum : parameter.Minimum;
        maximum = route.ParameterSign < 0 ? -parameter.Minimum : parameter.Maximum;
        return true;
    }

    /// <summary>The one declared parameter <paramref name="key"/>, when it is real, in <paramref name="unit"/>, finite and ordered.</summary>
    private static ParameterDescriptor? OrderedReal(IReadOnlyList<ParameterDescriptor> parameters, string key, ParameterUnit unit) =>
        DeclaredOnce(parameters, key) is { Kind: ParameterKind.Real } parameter && parameter.Unit == unit &&
        float.IsFinite(parameter.Minimum) && float.IsFinite(parameter.Maximum) && parameter.Minimum <= parameter.Maximum ? parameter : null;

    /// <summary>The parameter named <paramref name="key"/> when exactly one is declared.</summary>
    private static ParameterDescriptor? DeclaredOnce(IReadOnlyList<ParameterDescriptor> parameters, string? key)
    {
        var matches = parameters.Where(p => p.Key == key).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    /// <summary>A plain field: a constant, admitted when <paramref name="constantValid"/> holds, or the one build-only real parameter
    /// of <paramref name="unit"/> under a zero constant, admitted when <paramref name="parameterValid"/> holds. A signed or product
    /// source, an undefined one, or a plain source that carries a product is refused.</summary>
    internal static bool PlainBuildOnly(MechanicalValue value, IReadOnlyList<ParameterDescriptor> parameters, ParameterUnit? unit,
        Func<float, bool> constantValid, Func<ParameterDescriptor, bool> parameterValid)
    {
        if (value.Product is not null || !MechanicalValueSources.TryGet(value.Source, out var source) || !source.Plain) return false;
        if (source.ReadsConstant) return value.Parameter is null && constantValid(value.Constant);
        return value.Constant == 0f &&
            DeclaredOnce(parameters, value.Parameter) is { Kind: ParameterKind.Real, RunEdit: ParameterRunEdit.BuildOnly } parameter &&
            parameter.Unit == unit && parameterValid(parameter);
    }

    /// <summary>A finite, nonzero constant: a ratio or travel that moves its output.</summary>
    internal static bool NonZeroFinite(float constant) => float.IsFinite(constant) && constant != 0f;

    /// <summary>A finite parameter range that excludes zero.</summary>
    internal static bool NonZeroRange(ParameterDescriptor parameter) =>
        float.IsFinite(parameter.Minimum) && float.IsFinite(parameter.Maximum) && (parameter.Minimum > 0f || parameter.Maximum < 0f);

    public static bool SliderTravel(PrismaticSliderDescriptor slider, IReadOnlyList<ParameterDescriptor> parameters)
    {
        MechanicalValue[] fields = slider.Drive is { } drive
            ? [slider.LowerLimit, slider.UpperLimit, slider.Compression, drive.Target]
            : [slider.LowerLimit, slider.UpperLimit, slider.Compression];
        // A product in metres has no range (its row admits only watts), so it is refused here with every other unrangeable field.
        foreach (var value in fields)
            if (!TryRange(value, parameters, ParameterUnit.Metre, out _, out _)) return false;
        var keys = fields.Where(v => MechanicalValueSources.ReadsParameter(v.Source)).Select(v => v.Parameter!).Distinct().ToArray();
        var values = new Dictionary<string, float>(StringComparer.Ordinal);
        return Visit(0);

        bool Visit(int index)
        {
            if (index == keys.Length)
            {
                var lower = slider.LowerLimit.Evaluate(values);
                var upper = slider.UpperLimit.Evaluate(values);
                var initial = -slider.Compression.Evaluate(values);
                if (!(lower < upper) || lower > 0f || upper < 0f || initial < lower || initial > upper) return false;
                return slider.Drive is not { } motor ||
                    (motor.Target.Evaluate(values) >= lower && motor.Target.Evaluate(values) <= upper);
            }
            var parameter = parameters.Single(p => p.Key == keys[index]);
            values[keys[index]] = parameter.Minimum;
            if (!Visit(index + 1)) return false;
            values[keys[index]] = parameter.Maximum;
            return Visit(index + 1);
        }
    }
}
