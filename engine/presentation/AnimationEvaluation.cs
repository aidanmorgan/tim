using CuriousContraptions.Abstractions;
using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace CuriousContraptions.Presentation;

internal static class AnimationEvaluation
{
    private sealed record ClipCurve(AnimationCurve Kind, Func<float, float> Ease, bool ReturnsToStart = false);

    private static readonly ImmutableArray<ClipCurve> ClipCurves =
    [
        new(AnimationCurve.Linear, static phase => phase),
        new(AnimationCurve.SmoothStep, Smooth),
        new(AnimationCurve.SinePulse, static phase => MathF.Sin(MathF.PI * phase), ReturnsToStart: true),
        new(AnimationCurve.CubicSmoothStep, static phase => phase * phase * (3 - 2 * phase))
    ];

    private static ClipCurve Clip(AnimationCurve curve)
    {
        var index = (int)curve;
        return (uint)index < (uint)ClipCurves.Length && ClipCurves[index].Kind == curve
            ? ClipCurves[index] : throw new InvalidOperationException("Unsupported animation curve.");
    }

    internal static AnimationValue Evaluate(this AnimationDefinition definition, float position, bool completed)
    {
        var phase = completed ? 1 : AnimationRepeatRule.Get(definition.Repeat).Fold(position);
        if (phase == 0) return definition.From;
        var curve = Clip(definition.Curve);
        if (phase == 1) return curve.ReturnsToStart ? definition.From : definition.To;
        var amount = curve.Ease(phase);
        return AnimationValue.FromScalar(definition.From.Property,
            AnimationNumbers.Interpolate(definition.From.Number, definition.To.Number, amount));
    }

    private static readonly FrozenDictionary<AnimationImpulseCurve, Func<float, float, float>> ImpulseCurves =
        new Dictionary<AnimationImpulseCurve, Func<float, float, float>>
        {
            [AnimationImpulseCurve.LinearDecay] = static (phase, _) => 1 - phase,
            [AnimationImpulseCurve.SmoothDecay] = static (phase, _) => Smooth(1 - phase),
            [AnimationImpulseCurve.SineSquaredPulse] = static (phase, _) => SquaredSine(phase),
            [AnimationImpulseCurve.SmoothRiseFall] = static (phase, peak) =>
                phase <= peak ? Smooth(phase / peak) : Smooth((1 - phase) / (1 - peak))
        }.ToFrozenDictionary();

    internal static Func<float, float, float> ImpulseCurve(AnimationImpulseCurve curve) =>
        ImpulseCurves.TryGetValue(curve, out var envelope) ? envelope : throw new InvalidOperationException("Unsupported impulse curve.");

    internal static float Envelope(this AnimationImpulseDefinition definition, float elapsed, Func<float, float, float> envelope)
    {
        if (elapsed <= 0) return definition.PeakPhase.Value == 0f ? 1 : 0;
        if (elapsed >= definition.Duration.Value) return 0;
        return envelope(elapsed / definition.Duration.Value, definition.PeakPhase.Value);
    }

    internal static float SquaredSine(float phase)
    {
        var sine = MathF.Sin(MathF.PI * phase);
        return sine * sine;
    }

    private static float Smooth(float phase)
    {
        var p = Math.Min(phase, 1 - phase);
        var smooth = p * p * p * (p * (p * 6 - 15) + 10);
        return phase <= .5f ? smooth : 1 - smooth;
    }
}
