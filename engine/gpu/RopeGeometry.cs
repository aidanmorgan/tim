using System;
using System.Numerics;

namespace CuriousContraptions.Gpu;

/// <summary>Pure cosmetic and kinematic polyline evaluation.</summary>
public static partial class RopeGeometry
{
    public const int Segments = 24;

    /// <summary>The points of one piece between its two ends: a hanging curve of the given length if it is loose, straight if not.</summary>
    public static Vector3[] Evaluate(Vector3 from, Vector3 to, float maximum, RopeState state)
    {
        if (!Finite(from) || !Finite(to) || !float.IsFinite(maximum) || maximum < 0f || !ClosedSet.IsDefined(state))
            throw new ArgumentException("Invalid rope artwork input.");
        var points = new Vector3[Segments + 1];
        var curve = state == RopeState.Slack ? HangingCurve.OfLength(to - from, maximum) : default;
        for (var i = 0; i < Segments; i++)
        {
            var along = (float)i / Segments;
            points[i] = Vector3.Lerp(from, to, along);
            if (state == RopeState.Slack) points[i].Y = from.Y + curve.Height(along);
        }
        points[Segments] = to;
        return points;
    }

    /// <summary>The curve in which a rope hangs between two points, in the upright plane through them: a catenary. Places along it go from 0
    /// at its start to 1 at its end, evenly by their distance seen from above. <paramref name="Width"/> is that distance between the ends,
    /// <paramref name="Bow"/> how far the curve is bent, 0 for a straight one, and <paramref name="Tilt"/> how far its two ends differ in
    /// height. Between ends one above the other it is a loop straight down, so it has no side to choose.</summary>
    private readonly record struct HangingCurve(float Width, float Bow, float Tilt)
    {
        /// <summary>Ends one above the other count as 1 mm apart. That is less than a player sees, and gives the loop its width.</summary>
        private const float Narrowest = .001f;

        /// <summary>The largest bow of a curve that is given by its bend: at 30 it is a hairpin, and its slope is still a finite number.</summary>
        private const float Hairpin = 30f;

        private const int Steps = 4;

        /// <summary>The curve of a given length across <paramref name="chord"/>, straight if that is no longer than the chord.</summary>
        public static HangingCurve OfLength(Vector3 chord, float length)
        {
            var width = WidthOf(chord);
            var way = MathF.Sqrt(width * width + chord.Y * chord.Y);
            var spare = MathF.Max(0f, length - way) * (length + way) / (width * width);
            var swell = MathF.Sqrt(1f + spare);
            var bow = BowAbove(spare);
            // Newton's steps on the logarithm. A curve that hardly hangs needs none, and has no digits for them.
            for (var step = 0; step < Steps && bow > .05f; step++)
            {
                var sinh = MathF.Sinh(bow);
                bow -= MathF.Log(sinh / (bow * swell)) / (MathF.Sqrt(1f + 1f / (sinh * sinh)) - 1f / bow);
            }
            return new(width, bow, MathF.Asinh(chord.Y / (width * swell)));
        }

        /// <summary>The curve across <paramref name="chord"/> that has a given bend, <see cref="Bend"/>.</summary>
        public static HangingCurve OfBend(Vector3 chord, float bend)
        {
            var width = WidthOf(chord);
            var bow = MathF.Min(Hairpin, bend * width);
            return new(width, bow, MathF.Asinh(chord.Y / (width * Swell(bow))));
        }

        /// <summary>How strongly it is bent, per metre: the rope's weight against its level pull.</summary>
        public float Bend => Bow / Width;

        /// <summary>How high it is above its start at a place along it.</summary>
        public float Height(float along) => Width * along * Swell(Bow * along) * MathF.Sinh(Tilt - Bow * (1f - along));

        /// <summary>How steeply it rises at a place along it.</summary>
        public float Slope(float along) => MathF.Sinh(Tilt - Bow * (1f - 2f * along));

        /// <summary>By how much a level curve of a given bow is longer than its width.</summary>
        public static float Swell(float bow) => bow < .01f ? 1f + bow * bow / 6f : MathF.Sinh(bow) / bow;

        /// <summary>A bow a little above that of a curve whose <see cref="Swell"/> squared is 1 more than <paramref name="spare"/>.</summary>
        public static float BowAbove(float spare)
        {
            var swell = MathF.Sqrt(1f + spare);
            var over = spare / (swell + 1f);
            if (over < 2f) return MathF.Sqrt(6f * over);
            var log = MathF.Log(2f * swell);
            return log + MathF.Log(log) + .3f;
        }

        private static float WidthOf(Vector3 chord) => MathF.Max(Narrowest, MathF.Sqrt(chord.X * chord.X + chord.Z * chord.Z));
    }

    private static bool Finite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
