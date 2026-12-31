using CuriousContraptions.Abstractions;
using System.Collections.Immutable;
using CuriousContraptions.Presentation;
namespace CuriousContraptions.Gpu;

/// <summary>The main thread's animation controls: UI clips and visibility (Story 9A.25b: one-shot world cues are never relayed; the
/// Animation worker drives them from the event ring).</summary>
public enum AnimationControlKind : uint { Reveal = 1, Hide = 2, Visibility = 3, Endpoint = 4 }
/// <summary>The Animation worker's answer to one control. Channels are no answers: they come as an <see cref="AnimationChannelBatch"/>.</summary>
public enum AnimationOutputKind : uint { Acknowledgement = 1, Rejected = 2 }
public readonly record struct WorkshopAnimationControl(AnimationTargetId Target, SimulationEpoch World,
    ulong Sequence, ulong Generation, AnimationControlKind Kind, bool Visible,
    float From, float To, float Duration, AnimationCurve Curve, uint EventOrdinal = 0, float EventPhase = default, AnimationProperty Property = AnimationProperty.Opacity);
/// <summary>The answer to the control of this <paramref name="Sequence"/>.</summary>
public readonly record struct WorkshopAnimationReply(AnimationTargetId Target, SimulationEpoch World,
    ulong Generation, ulong Sequence, float Value, uint EventOrdinal, float EventPhase, AnimationProperty Property);

/// <summary>One channel's value at its batch's moment. An interface channel names the control generation that it belongs to; a world's
/// channel needs none, because the batch names the world.</summary>
public readonly record struct AnimationChannelValue(AnimationTargetId Target, ulong Generation, AnimationProperty Property, float Value);
/// <summary>All channels of one world at one moment of its time (ENGINE-ONE-TICK). World 0 is the player interface.</summary>
public sealed record AnimationChannelBatch(RuntimeSessionId Session, SimulationEpoch World, PhysicalTime Moment,
    ImmutableArray<AnimationChannelValue> Channels);

/// <summary>Why a control waits. <see cref="Preparation"/>: an installation is prepared, or the one that the control names is still to come.</summary>
public enum AnimationDeferralCause : uint { Preparation = 1 }
