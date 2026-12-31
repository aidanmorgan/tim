using System;
using System.Numerics;

namespace CuriousContraptions.Gpu;

/// <summary>Pure cosmetic and kinematic polyline evaluation.</summary>
public static partial class RopeGeometry
{
    public const int Segments = 24;

    public static Vector3[] Evaluate(Vector3 from, Vector3 to, float maximum, RopeState state)
    {
        if (!Finite(from) || !Finite(to) || !float.IsFinite(maximum) || maximum < 0f || !ClosedSet.IsDefined(state))
            throw new ArgumentException("Invalid rope artwork input.");
        var hanging = state == RopeState.Slack ? Sag(from, to, maximum) : Vector3.Zero;
        var points = new Vector3[Segments + 1];
        for (var i = 0; i < points.Length; i++)
        {
            var t = (float)i / Segments;
            points[i] = Vector3.Lerp(from, to, t) + hanging * Depth(t);
        }
        return points;
    }

    /// <summary>How far the middle of a piece hangs from the straight way between its ends, and to which side: down, square to that way.
    /// Zero for a piece that is no longer than the way.</summary>
    private static Vector3 Sag(Vector3 from, Vector3 to, float length)
    {
        var chord = to - from;
        var distance = chord.Length();
        if (length <= distance) return Vector3.Zero;
        var direction = -Vector3.UnitY;
        if (distance > 0f)
        {
            var axis = chord / distance;
            direction -= axis * Vector3.Dot(direction, axis);
            direction = direction.LengthSquared() < .0001f ? Vector3.UnitX : Vector3.Normalize(direction);
        }
        var low = 0f; var high = length;
        // Bisection is bounded cosmetic tessellation, not a physics tolerance or population limit.
        for (var iteration = 0; iteration < 24; iteration++)
        {
            var middle = (low + high) * .5f;
            if (DrawnLength(chord, direction * middle) < length) low = middle; else high = middle;
        }
        return direction * ((low + high) * .5f);
    }

    private static float DrawnLength(Vector3 chord, Vector3 sag)
    {
        var length = 0f;
        for (var i = 1; i <= Segments; i++)
            length += (chord / Segments + sag * (Depth((float)i / Segments) - Depth((i - 1f) / Segments))).Length();
        return length;
    }

    /// <summary>The share of its sag by which a piece hangs at a place along it, from 0 at its start to 1 at its end.</summary>
    private static float Depth(float along) => 4f * along * (1f - along);

    private static bool Finite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
