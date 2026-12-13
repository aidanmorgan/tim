namespace CuriousContraptions.Simulation.Rows;

/// <summary>L4's per-row laws that do not depend on the row's source (Physics Core §5.5): a <c>Soft(f, ζ)</c> row's Push target, the
/// bias velocity −βC/h, β = hω/(2ζ + hω), ω = 2πf, clamped by the push cap to ±v_push, or ±v_push/r for an angular row whose arc
/// Joint Rest Error measures at radius r. The kernel solves the target it is given.</summary>
internal static class RowAssembly
{
    /// <summary>The push cap v_push (Physics Core §7, Push-Out Speed), m/s.</summary>
    public const float PushSpeed = .15f;

    /// <summary>A <c>Soft(f, ζ)</c> row's capped Push target for position error <paramref name="error"/> (signed gap, negative when
    /// violated) over a substep of <paramref name="step"/> s. <paramref name="radius"/> is 0 for a linear row; for an angular row it is
    /// the radius at which Joint Rest Error measures the row's arc (m), and the cap is v_push / r rad/s.</summary>
    public static float PushTarget(float error, float frequency, float dampingRatio, float step, float radius)
    {
        var omega = 2f * MathF.PI * frequency;
        var beta = step * omega / (2f * dampingRatio + step * omega);
        var cap = PushCap(radius);
        return Math.Clamp(-beta * error / step, -cap, cap);
    }

    /// <summary>The push cap of a row measured at <paramref name="radius"/>: v_push for a linear row (radius 0), v_push/r rad/s for an
    /// angular row.</summary>
    public static float PushCap(float radius) => radius > 0f ? PushSpeed / radius : PushSpeed;
}
