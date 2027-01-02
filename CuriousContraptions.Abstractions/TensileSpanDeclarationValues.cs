using System;
using System.Numerics;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

public readonly record struct RopeRouteId(ulong Value);
public readonly record struct RopeSpanId(ulong Value);
public readonly record struct RopeGuideId(ulong Value);
public enum RopeIntegrity : uint { Intact = 1, Cut = 2 }
public enum RopeState : uint { Open = 1, Slack = 2, Taut = 3 }

public readonly record struct RopeGuideDeclaration(RopeGuideId Id, GpuBodyId Body, float Radius, Vector3 Offset, GuideGroove Groove = default)
{
    public void Validate()
    {
        if (Id.Value == 0) throw new ArgumentException("Invalid rope guide identity.");
        if (Body.Value == 0) throw new ArgumentException("Invalid rope guide body.");
        if (!float.IsFinite(Radius) || Radius <= 0f) throw new ArgumentException("Invalid rope guide radius.");
        if (!float.IsFinite(Offset.X) || !float.IsFinite(Offset.Y) || !float.IsFinite(Offset.Z))
            throw new ArgumentException("Nonfinite rope guide offset.");
        if (!Groove.IsValid(Radius)) throw new ArgumentException("Invalid rope guide groove.");
    }
}

/// <summary>How much friction the place that holds a strand puts up when it is turned against the strand (Constraints §4, strand
/// friction). Both figures are general knowledge of ropes, not looked up.</summary>
public static class StrandHold
{
    /// <summary>A knot: friction of .3 on an eye bent to a radius of 1 cm, in metres.</summary>
    private const float Knot = .003f;

    /// <summary>A wheel: the share of its tension that a fibre rope loses by being bent round one, a few per cent, per metre of radius.</summary>
    private const float WheelShare = .05f;

    /// <summary>The friction arm in metres of a declared attachment: the friction's moment is at most this times the tension. A strand
    /// tips in an Anchor's eye without friction, so that what swings from it keeps its swing.</summary>
    public static float FrictionArm(RopeAttachmentRole role, float guideRadius) => role switch
    {
        RopeAttachmentRole.Anchor => 0f,
        RopeAttachmentRole.Load => Knot,
        RopeAttachmentRole.Guide => WheelShare * guideRadius,
        RopeAttachmentRole.None => throw new ArgumentOutOfRangeException(nameof(role), role, "This socket holds no strand."),
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Undefined rope attachment.")
    };
}

/// <summary>One ordered straight span. <see cref="FrictionArmA"/> and <see cref="FrictionArmB"/> are the friction arms (m) of the places
/// that hold the strand at its ends, 0 for one without friction.</summary>
public readonly record struct TensileSpanDeclaration(RopeSpanId Id, RopeRouteId Route, uint Order,
    GpuBodyId BodyA, Vector3 LocalA, GpuBodyId BodyB, Vector3 LocalB, float MaximumLength, bool Complete,
    float FrictionArmA, float FrictionArmB, float GuideRadius = 0f, Vector3 GuideOffset = default, RopeGuideId Guide = default,
    GuideGroove GuideGroove = default)
{
    public void Validate()
    {
        if (Id.Value == 0 || Route.Value == 0 || BodyA.Value == 0 || BodyB.Value == 0 || BodyA == BodyB)
            throw new ArgumentException("Invalid tensile span ownership.");
        PhysicsDeclarationBounds.Range(MaximumLength, .05f, 200f);
        if (!Finite(LocalA) || !Finite(LocalB)) throw new ArgumentException("Nonfinite tensile attachment.");
        if (!float.IsFinite(GuideRadius) || GuideRadius < 0f) throw new ArgumentException("Invalid guide radius.");
        if (!Finite(GuideOffset)) throw new ArgumentException("Nonfinite guide offset.");
        if (!GuideGroove.IsValid(GuideRadius)) throw new ArgumentException("Invalid guide groove.");
        if ((Guide.Value == 0) != (GuideRadius == 0f) || (Guide.Value == 0 && (GuideOffset != Vector3.Zero || GuideGroove != default)))
            throw new ArgumentException("Guide identity and geometry must be declared together.");
        if (!float.IsFinite(FrictionArmA) || FrictionArmA < 0f || !float.IsFinite(FrictionArmB) || FrictionArmB < 0f)
            throw new ArgumentException("A strand's friction arm must be finite and not negative.");
    }
    private static bool Finite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
