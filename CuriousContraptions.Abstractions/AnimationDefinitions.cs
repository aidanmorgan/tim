using CuriousContraptions.Abstractions;
using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using ClosedSet = CuriousContraptions.Gpu.ClosedSet;

namespace CuriousContraptions.Presentation;

public enum AnimationProperty { LocalRotationAngle = 1, LocalTranslation = 2, Opacity = 3, UniformScale = 4, ColourBlend = 5, ColourRed = 6, ColourGreen = 7, ColourBlue = 8 }
public enum AnimationCurve { Linear, SmoothStep, SinePulse, CubicSmoothStep }
public enum AnimationRepeat { Once, Loop, PingPong }
public enum AnimationClock { Presentation, Simulation }
public enum AnimationPlayback { Stopped, Playing, Completed }
public enum AnimationStop { Hold, RestoreInitial }
public enum AnimationEndpoint { From, To }

public readonly record struct AnimationTargetId
{
    public ulong Value { get; }
    public AnimationTargetId(ulong value)
    {
        ArgumentOutOfRangeException.ThrowIfZero(value);
        Value = value;
    }
}
public readonly record struct AnimationGeneration
{
    public ulong Value { get; }
    public AnimationGeneration(ulong value)
    {
        ArgumentOutOfRangeException.ThrowIfZero(value);
        Value = value;
    }
}
public readonly record struct AnimationBinding(AnimationTargetId Target, AnimationProperty Property);
public interface IAnimationHandle
{
    AnimationGeneration Generation { get; }
    int Slot { get; }
    ulong Version { get; }
}
public readonly record struct AnimationSample(AnimationBinding Binding, AnimationValue Value);
public readonly record struct AnimationRead(AnimationPlayback Playback, AnimationValue Value, bool Visible);
public readonly record struct AnimationFrameWork(int Evaluated, int DirtyWrites, int Scheduled, int Registered);

/// <summary>Canonical property-specific clip with f32 local evaluation.</summary>
public sealed record AnimationDefinition
{
    public AnimationValue From { get; }
    public AnimationValue To { get; }
    public AnimationDurationSeconds Duration { get; }
    public AnimationCurve Curve { get; }
    public AnimationRepeat Repeat { get; }
    public AnimationClock Clock { get; }

    public AnimationDefinition(AnimationValue from, AnimationValue to, AnimationDurationSeconds duration,
        AnimationCurve curve, AnimationRepeat repeat, AnimationClock clock)
    {
        AnimationValue.SameProperty(from, to);
        AnimationNumbers.Positive(duration.Value);
        if (!ClosedSet.IsDefined(curve)) throw new ArgumentOutOfRangeException(nameof(curve));
        if (!ClosedSet.IsDefined(repeat)) throw new ArgumentOutOfRangeException(nameof(repeat));
        if (!ClosedSet.IsDefined(clock)) throw new ArgumentOutOfRangeException(nameof(clock));
        From = from; To = to; Duration = duration; Curve = curve; Repeat = repeat; Clock = clock;
    }

}

/// <summary>Canonical exponential response. Anchors and targets have the bound property's units.</summary>
public sealed record AnimationFollowDefinition
{
    public AnimationValue From { get; }
    public AnimationValue To { get; }
    public AnimationValue Initial { get; }
    public AnimationResponsePerSecond Response { get; }
    public AnimationClock Clock { get; }
    public AnimationFollowDefinition(AnimationValue from, AnimationValue to, AnimationValue initial,
        AnimationResponsePerSecond response, AnimationClock clock)
    {
        AnimationValue.SameProperty(from,to); AnimationValue.SameProperty(from,initial);
        AnimationNumbers.Positive(response.Value);
        if(!ClosedSet.IsDefined(clock))throw new ArgumentOutOfRangeException(nameof(clock));
        if(initial.Number<Math.Min(from.Number,to.Number)||initial.Number>Math.Max(from.Number,to.Number))
            throw new ArgumentOutOfRangeException(nameof(initial));
        From=from;To=to;Initial=initial;Response=response;Clock=clock;
    }
}
public enum AnimationImpulseCurve { LinearDecay, SmoothDecay, SineSquaredPulse, SmoothRiseFall }
public enum AnimationImpulseOverlap { Maximum, SaturatingSum, HyperbolicTangentSum }
public enum AnimationImpulseVisibility { DeferUntilVisible, AdvanceWhileHidden }
public enum AnimationImpulseTiming { EventTime, FirstPresentation, EventTimeRetainFirstFrame }
public sealed class AnimationStorageException : Exception
{
    public AnimationStorageException() : base("Animation storage cannot represent or allocate current demand.") { }
}
public readonly record struct AnimationOccurrenceId
{
    public ulong Value { get; }
    public AnimationOccurrenceId(ulong value)
    {
        ArgumentOutOfRangeException.ThrowIfZero(value);
        Value=value;
    }
}
public readonly record struct AnimationImpulseRead(int Pending,int Playing,ulong Accepted,
    ulong Completed,ulong Cancelled,int HighWaterMark,int EvaluatedLastFrame,int Capacity);

/// <summary>Normalized independent impulse envelopes. Each accepted occurrence owns a slot until
/// completion or explicit cancellation. Overlap combines values, never occurrence identities.</summary>
public sealed record AnimationImpulseDefinition
{
    public AnimationDurationSeconds Duration { get; }
    public AnimationPeakPhase PeakPhase { get; }
    public AnimationImpulseCurve Curve { get; }
    public AnimationImpulseOverlap Overlap { get; }
    public AnimationImpulseVisibility Visibility { get; }
    public AnimationImpulseTiming Timing { get; }
    public AnimationClock Clock { get; }
    public AnimationImpulseDefinition(AnimationDurationSeconds duration,AnimationImpulseCurve curve,AnimationImpulseOverlap overlap,
        AnimationImpulseVisibility visibility,AnimationClock clock,AnimationImpulseTiming timing,AnimationPeakPhase peakPhase)
    {
        AnimationNumbers.Positive(duration.Value);
        if(!ClosedSet.IsDefined(curve))throw new ArgumentOutOfRangeException(nameof(curve));
        if(!ClosedSet.IsDefined(overlap))throw new ArgumentOutOfRangeException(nameof(overlap));
        if(!ClosedSet.IsDefined(visibility))throw new ArgumentOutOfRangeException(nameof(visibility));
        if(!ClosedSet.IsDefined(timing))throw new ArgumentOutOfRangeException(nameof(timing));
        if(!ClosedSet.IsDefined(clock))throw new ArgumentOutOfRangeException(nameof(clock));
        AnimationNumbers.Unit(peakPhase.Value);
        if (!SupportsPeak(curve, peakPhase)) throw new ArgumentOutOfRangeException(nameof(peakPhase));
        PeakPhase=peakPhase;
        Duration=duration;Curve=curve;Overlap=overlap;Visibility=visibility;Clock=clock;Timing=timing;
    }
    private readonly record struct PeakRule(float Minimum, float Maximum, float Canonical);
    private static readonly FrozenDictionary<AnimationImpulseCurve, PeakRule> Peaks =
        new Dictionary<AnimationImpulseCurve, PeakRule>
        {
            [AnimationImpulseCurve.LinearDecay] = new(0f, 0f, 0f),
            [AnimationImpulseCurve.SmoothDecay] = new(0f, 0f, 0f),
            [AnimationImpulseCurve.SineSquaredPulse] = new(.5f, .5f, .5f),
            [AnimationImpulseCurve.SmoothRiseFall] = new(1e-6f, 1f - 1e-6f, .5f)
        }.ToFrozenDictionary();

    public static bool SupportsPeak(AnimationImpulseCurve curve, AnimationPeakPhase peak) =>
        float.IsFinite(peak.Value) && Peaks.TryGetValue(curve, out var rule) &&
        peak.Value >= rule.Minimum && peak.Value <= rule.Maximum;

    public static AnimationPeakPhase CanonicalPeak(AnimationImpulseCurve curve) =>
        Peaks.TryGetValue(curve, out var rule) ? new(rule.Canonical) : throw new ArgumentOutOfRangeException(nameof(curve));
}

/// <summary>Analytic cosmetic underdamped motion, with canonical float anchors and no physical feedback.</summary>
public sealed record AnimationOscillationDefinition
{
    public AnimationDecayPerSecond Decay { get; }
    public AnimationFrequencyRadiansPerSecond Frequency { get; }
    public AnimationVelocity VelocityPerStrength { get; }
    public AnimationClock Clock { get; }
    public AnimationOscillationDefinition(AnimationDecayPerSecond decay,
        AnimationFrequencyRadiansPerSecond frequency,AnimationVelocity velocityPerStrength,AnimationClock clock)
    {
        AnimationNumbers.OscillationCoefficient(decay.Value);
        AnimationNumbers.OscillationCoefficient(frequency.Value);
        velocityPerStrength.Validate();
        if(velocityPerStrength.Number<=0)throw new ArgumentOutOfRangeException(nameof(velocityPerStrength));
        if(!ClosedSet.IsDefined(clock))throw new ArgumentOutOfRangeException(nameof(clock));
        Decay=decay;Frequency=frequency;VelocityPerStrength=velocityPerStrength;Clock=clock;
    }
}
public readonly record struct AnimationOscillationRead(AnimationValue Position, AnimationVelocity Velocity,
    ulong Accepted, AnimationOccurrenceId LastOccurrence);
