using System;
using System.Collections.Generic;

namespace CuriousContraptions.Gpu;

/// <summary>One accepted normal contact point between an integrity observer's collider and a collider of another body, seen from the
/// observer: the other body, the other collider's stress concentration, the approach speed captured before external loads and
/// warmstart, and the final signed LambdaN after relaxation, restitution and energy limiting.</summary>
public readonly record struct ContactImpulseSample(GpuBodyId Other, float OtherConcentration, float ApproachSpeed, float NormalImpulse);

/// <summary>One other body's integrity measure in one substep (N·s).</summary>
public readonly record struct IntegrityPairMeasure(GpuBodyId Other, float Impulse);

/// <summary>The integrity measure of one observer in one substep (Sensors §3, D7 of ENGINE-CONTACT-OBSERVATIONS), reset on every
/// accepted substep, with no accumulated hit damage. Points approaching no faster than the minimum are dropped. The rest group by
/// the other body: the body's measure is its points' positive normal impulse summed, times the largest stress concentration among
/// those points' colliders. The kernel's split of one impact between two colliders of a body follows declaration order; the body
/// total does not, so the measure is order-invariant by construction.</summary>
public sealed class ContactIntegrity
{
    private readonly Dictionary<GpuBodyId, (float Impulse, float Concentration)> _bodies = new();
    private readonly List<IntegrityPairMeasure> _measures = new();

    /// <summary>Each other body's measure, ascending by body identity. The span is valid until the next call.</summary>
    public ReadOnlySpan<IntegrityPairMeasure> Measure(ReadOnlySpan<ContactImpulseSample> contacts, float minimumApproachSpeed)
    {
        if (!float.IsFinite(minimumApproachSpeed) || minimumApproachSpeed < 0f)
            throw new ArgumentException("Invalid integrity contact selector.");
        _bodies.Clear();
        _measures.Clear();
        foreach (var contact in contacts)
        {
            Validate(contact);
            if (contact.ApproachSpeed <= minimumApproachSpeed) continue;
            _bodies.TryGetValue(contact.Other, out var previous);
            _bodies[contact.Other] = (MathF.Min(float.MaxValue, previous.Impulse + MathF.Max(0f, contact.NormalImpulse)),
                MathF.Max(previous.Concentration, contact.OtherConcentration));
        }
        foreach (var (other, value) in _bodies)
            _measures.Add(new(other, MathF.Min(float.MaxValue, value.Impulse * value.Concentration)));
        _measures.Sort(static (a, b) => a.Other.Value.CompareTo(b.Other.Value));
        return System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_measures);
    }

    public static bool Ruptures(float pairImpulse, float threshold)
    {
        if (!float.IsFinite(pairImpulse) || pairImpulse < 0f || !float.IsFinite(threshold) || threshold < 0f)
            throw new ArgumentException("Invalid integrity impulse threshold.");
        return pairImpulse > threshold;
    }

    private static void Validate(ContactImpulseSample sample)
    {
        if (sample.Other.Value == 0 || !float.IsFinite(sample.OtherConcentration) || sample.OtherConcentration < 1f ||
            !float.IsFinite(sample.ApproachSpeed) || !float.IsFinite(sample.NormalImpulse))
            throw new ArgumentException("Invalid accepted contact sample.");
    }
}
