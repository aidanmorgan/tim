namespace CuriousContraptions.Simulation.Rows;

/// <summary>The one work measure of an impulsive release (Multi-Domain §1, release work): a push λ that takes its row from the relative
/// speed v₀ to v₁ does the work λ·½(v₀⁺ + v₁), v₀⁺ = max(0, v₀). A row still closing counts from rest, so its store never takes the
/// approach's energy for its own. The cap, the demand and the charge of every release row read it.</summary>
internal static class ReleaseWork
{
    /// <summary>The share of the energies compared by which a sum of <c>f32</c> works may pass its limit and still meet it, 2⁻¹⁸ (the
    /// store's minimum payable part): what a push gives its bodies equals its work, so the two differ only by rounding.</summary>
    public const float Rounding = 1f / 262144f;

    /// <summary>The work (J) of <paramref name="impulse"/> on a row it takes from <paramref name="before"/> to
    /// <paramref name="after"/> (m/s).</summary>
    public static float Of(float impulse, float before, float after) => impulse * Mean(before, after);

    /// <summary>½(v₀⁺ + v₁), the row speed a push's work is measured by.</summary>
    public static float Mean(float before, float after) => .5f * (MathF.Max(0f, before) + after);

    /// <summary>The most a held row's push grows beyond the push its energy buys on a free row, 8 times: enough to spend the energy on a
    /// row that its slope, grip or joints make 64 times as heavy, since the push grows as the root of the mass. A row held more firmly
    /// is pinned and is not thrown.</summary>
    public const float HeldPush = 8f;

    /// <summary>The impulse whose work on a free row of <paramref name="mass"/> kg at <paramref name="speed"/> is
    /// <paramref name="energy"/>: m·(√(ū² + 2E/m) − ū), ū = ½(v₀⁺ + v₀). A contact or a joint that holds the row back only lowers its
    /// speed after the push, so the energy always pays for this push; the Kick pass starts from it and lets it grow against what holds
    /// the row, at most <see cref="HeldPush"/> times.</summary>
    public static float Impulse(float energy, float mass, float speed)
    {
        if (!(energy > 0f) || !(mass > 0f)) return 0f;
        var mean = Mean(speed, speed);
        var gained = 2f * energy / mass;
        var root = MathF.Sqrt(mean * mean + gained);
        // Beside a fast row the difference of the two speeds would lose its digits, so it is taken as the quotient.
        return mass * (mean > 0f ? gained / (root + mean) : root - mean);
    }

    /// <summary>The work of bringing a free row of <paramref name="mass"/> kg at <paramref name="speed"/> to
    /// <paramref name="target"/>; 0 for a row already as fast.</summary>
    public static float ToReach(float target, float mass, float speed) =>
        target > speed ? Of(mass * (target - speed), speed, target) : 0f;
}
