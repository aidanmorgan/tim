using CuriousContraptions.Abstractions;
using System;
using System.Collections.Immutable;

namespace CuriousContraptions.Presentation;

// A canonical control anchor, never a second clock or accumulated numerical remainder.
// The repeat kind fixes its period: Once [0,1], Loop [0,1), PingPong [0,2).
internal readonly record struct AnimationPhase
{
    public float Value { get; }
    private AnimationPhase(float value) => Value = value;
    public static AnimationPhase Capture(float phase, AnimationRepeat repeat)
    {
        if (!float.IsFinite(phase)) throw new ArgumentOutOfRangeException(nameof(phase));
        var rule = AnimationRepeatRule.Find(repeat) ?? throw new ArgumentOutOfRangeException(nameof(repeat));
        if (rule.StopsAtEndpoint) return new(Math.Clamp(phase, 0, 1));
        var period = rule.Period;
        var reduced = phase % period;
        if (reduced < 0) reduced += period;
        var canonical = (float)reduced;
        return new(canonical == period ? (float)0 : canonical);
    }
}

internal sealed record AnimationRepeatRule(AnimationRepeat Kind, uint Period, bool UsesPlaybackRate, Func<float, float> Fold)
{
    private static readonly ImmutableArray<AnimationRepeatRule> Rules =
    [
        new(AnimationRepeat.Once, 0u, false, static phase => phase),
        new(AnimationRepeat.Loop, 1u, true, static phase => phase % 1f),
        new(AnimationRepeat.PingPong, 2u, false, static phase => 1f - Math.Abs(phase % 2f - 1f))
    ];

    public bool StopsAtEndpoint => Period == 0u;

    public static AnimationRepeatRule? Find(AnimationRepeat repeat)
    {
        var index = (int)repeat;
        return (uint)index < (uint)Rules.Length && Rules[index].Kind == repeat ? Rules[index] : null;
    }

    public static AnimationRepeatRule Get(AnimationRepeat repeat) =>
        Find(repeat) ?? throw new InvalidOperationException("Unsupported animation repetition.");
}
