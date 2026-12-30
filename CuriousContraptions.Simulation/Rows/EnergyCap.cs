namespace CuriousContraptions.Simulation.Rows;

/// <summary>L7's restitution energy cap (Physics Core §5.6 item 4); item 5's payment limit solves the same quadratic for a release's
/// work and its share. When a group's kinetic energy after a pass exceeds its cap, one factor
/// s ∈ [0, 1] scales the pass's velocity change and impulse increments alike. The kinetic energy is quadratic in s,
/// K(s) = K₀ + K₁s + K₂s², and so is the pass's work, W(s) = W₁s + W₂s² (λ and v each linear in s; W(0) = 0), so the largest s
/// with K(s) ≤ cap + W(s) is found in closed form with no trial. At s = 0 the group is at the pass's start and the cap holds.</summary>
internal static class EnergyCap
{
    /// <summary>The largest s ∈ [0, 1] with K₀ + K₁s + K₂s² ≤ <paramref name="cap"/> + W₁s + W₂s²; 1 when the whole pass meets
    /// the cap, 0 when even the pass's start does not (a rounding-level excess the scale cannot remove).</summary>
    public static float Scale(float k0, float k1, float k2, float cap, float w1, float w2)
    {
        float a = k2 - w2, b = k1 - w1, c = k0 - cap;
        if (a + b + c <= 0f) return 1f;
        if (c > 0f) return 0f;
        // f(0) ≤ 0 < f(1): the largest root of f(s) = as² + bs + c in [0, 1] is where the cap starts to bind.
        if (MathF.Abs(a) <= 1e-12f * (MathF.Abs(b) + MathF.Abs(c)))
            return b > 0f ? Math.Clamp(-c / b, 0f, 1f) : 0f;
        var discriminant = MathF.Max(0f, b * b - 4f * a * c);
        var q = -.5f * (b + MathF.CopySign(MathF.Sqrt(discriminant), b));
        var first = q / a;
        var second = q != 0f ? c / q : first;
        return MathF.Max(InUnit(first), InUnit(second));
    }

    private static float InUnit(float root) => float.IsFinite(root) && root >= 0f && root <= 1f ? root : 0f;
}
