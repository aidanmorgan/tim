using System;
using System.Numerics;

namespace CuriousContraptions.Gpu;

/// <summary>F32 conical impedance and energy reservation. All source ratings and sample weights are declaration data.</summary>
public static class ConicalAirflow
{
    /// <summary>Whether a point, relative to the source's origin, is in its jet (Multi-Domain §4, Airflow source): strictly between the
    /// outlet and the reach, and nearer the axis than the radius there, which changes evenly from <paramref name="outletRadius"/> at the
    /// outlet to <paramref name="terminalRadius"/> at the reach.</summary>
    public static bool Contains(Vector3 relativePoint, Vector3 axis, float reach, float outletRadius, float terminalRadius)
    {
        var axial = Vector3.Dot(relativePoint, axis);
        if (axial <= 0 || axial >= reach) return false;
        var radial = relativePoint - axial * axis;
        var radius = outletRadius + (terminalRadius - outletRadius) * (axial / reach);
        return radial.LengthSquared() < radius * radius;
    }

    /// <summary>Requested branch impulse in N·s, before the source-wide cap and shared joule allocation.</summary>
    public static float Impulse(float force, float flowSpeed, float relativeSpeed, float weight,
        float pressureScale, float seconds)
    {
        if (flowSpeed == 0 || force == 0 || pressureScale == 0 || relativeSpeed >= flowSpeed) return 0;
        var slip = MathF.Max(0, flowSpeed - relativeSpeed);
        var impulse = force * weight * pressureScale * seconds * (slip / flowSpeed);
        return float.IsFinite(impulse) ? impulse : float.MaxValue;
    }

    /// <summary>Point-relative speed includes source-frame rotation at the receiver point.</summary>
    public static float RelativeSpeed(Vector3 point, Vector3 axis, Vector3 receiverCentre, Vector3 receiverVelocity,
        Vector3 receiverSpin, Vector3 sourceCentre, Vector3 sourceVelocity, Vector3 sourceSpin) =>
        Vector3.Dot(receiverVelocity + Vector3.Cross(receiverSpin, point - receiverCentre) -
            sourceVelocity - Vector3.Cross(sourceSpin, point - sourceCentre), axis);
}
