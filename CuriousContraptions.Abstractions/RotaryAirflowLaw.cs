using System;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>One frozen, allocated branch. Speed and relative velocity are m/s, conductance N s/m,
/// force limit N and alignment the signed cosine against the exact coordinate axis.</summary>
public readonly record struct RotaryAirflowBranch(float Speed, float RelativeVelocity,
    float Conductance, float ForceLimit, float Alignment)
{
    public void Validate()
    {
        if (!float.IsFinite(Speed) || Speed <= 0 || !float.IsFinite(RelativeVelocity) ||
            !float.IsFinite(Conductance) || Conductance < 0 || !float.IsFinite(ForceLimit) ||
            ForceLimit < 0 || !float.IsFinite(Alignment) || Alignment < -1 || Alignment > 1)
            throw new ArgumentException("Invalid frozen rotary airflow branch.");
    }

    public float Force(float pitch, float rate) =>
        MathF.Min(ForceLimit, Conductance * MathF.Max(0, Speed - RelativeVelocity - pitch * Alignment * rate));
}

/// <summary>Prepared response: pitch m/rad, the capture row's damping b (N m s/rad) and its target rate Ω (rad/s); the row's torque at
/// rate ω is b·(Ω − ω) (Multi-Domain §4, rotary capture).</summary>
public readonly record struct RotaryAirflowResponse(float Pitch, float Resistance, float TargetRate);

/// <summary>First-boundary calibration of the same capped impedance used for accepted transfer.
/// Callers freeze geometry, velocities and allocation throughout Prepare; changed allocation requires a new preparation.</summary>
public static class RotaryAirflowLaw
{
    /// <summary>The rotary capture response g's admission rule (Multi-Domain §4, rotary capture): finite and above 0, an open bound,
    /// each refusal typed and never clamped into it.</summary>
    public static void ValidateResponse(float response)
    {
        if (!float.IsFinite(response)) throw new AdmissionRefusedException(AdmissionRefusal.NonFiniteCaptureResponse);
        if (!(response > 0f)) throw new AdmissionRefusedException(AdmissionRefusal.NonPositiveCaptureResponse);
    }

    public static RotaryAirflowResponse Prepare(ReadOnlySpan<RotaryAirflowBranch> branches,
        float maximumPitch, float response, float cutInForce, float maximumRate)
    {
        ValidateResponse(response);
        Positive(maximumPitch); Positive(cutInForce); Positive(maximumRate);
        foreach (var branch in branches) branch.Validate();
        var restForce = AlignedForce(branches, 0, 0);
        if (!float.IsFinite(restForce)) throw new ArgumentException("Rotary rest force must be finite.");
        // Below cut-in, b = max(0, p_max ÷ g).
        if (MathF.Abs(restForce) < cutInForce)
            return new(0, Resistance(maximumPitch / response), 0);
        // At or above cut-in (R₀ ≠ 0), Ω = clamp(g·R₀, ±Ω_max), its magnitude at least the smallest positive f32 so that a product
        // g·R₀ rounding to 0 at the smallest g still names R₀'s direction, and b = max(0, p·R(p, 0) ÷ Ω): the capture's standstill
        // torque over its target rate, so the row exerts p·R(p, 0) at rest and nothing at Ω, on the root branch included
        // (Multi-Domain §4).
        var target = MathF.CopySign(Math.Clamp(response * MathF.Abs(restForce), float.Epsilon, maximumRate), restForce);
        var pitch = FirstBoundary(branches, maximumPitch, target);
        return new(pitch, Resistance(pitch * AlignedForce(branches, pitch, 0) / target), target);
    }

    /// <summary>A capture row's damping b from its law's quotient: never negative, and held at the largest f32 where the quotient
    /// exceeds it, as it does when g, and with it Ω = g·R₀, approaches 0 (the smallest positive g is admitted, Multi-Domain §4); a
    /// damping that large already holds the rotor to its target rate, and b·|Ω| stays within the standstill torque.</summary>
    private static float Resistance(float quotient) => MathF.Min(float.MaxValue, MathF.Max(0f, quotient));

    private static float FirstBoundary(ReadOnlySpan<RotaryAirflowBranch> branches, float maximumPitch, float target)
    {
        var sign = MathF.Sign(target);
        if (sign * AlignedForce(branches, maximumPitch, target) > 0) return maximumPitch;
        var lower = 0f;
        var upper = maximumPitch;
        // Each interval shrinks until adjacent f32 values. Zero is the upper bracket, including a plateau.
        while (true)
        {
            var middle = .5f * lower + .5f * upper;
            if (middle <= lower || middle >= upper) return lower;
            if (sign * AlignedForce(branches, middle, target) > 0) lower = middle;
            else upper = middle;
        }
    }

    public static float AlignedForce(ReadOnlySpan<RotaryAirflowBranch> branches, float pitch, float rate)
    {
        var result = 0f;
        foreach (var branch in branches)
            result += branch.Alignment * branch.Force(pitch, rate);
        return result;
    }

    private static void Positive(float value)
    {
        if (!float.IsFinite(value) || value <= 0) throw new ArgumentException("Expected finite positive rotary parameter.");
    }
}
