using System;
using System.Numerics;

namespace CuriousContraptions.Gpu;

/// <summary>Where a rope is drawn: on the path that <see cref="EvaluateRoute"/> gives its law, so that what the player sees is what pulls.</summary>
public static partial class RopeGeometry
{
    /// <summary>The turn between two points of a drawn arc: 10 degrees, at which the chords of a .4 m wheel lie 1.5 mm inside the arc.</summary>
    private const float ArcStep = MathF.PI / 18f;

    /// <summary>The places of a whole rope's spans on its path. What a loose rope is longer than its path hangs in the straight pieces, each
    /// by its share. A piece that runs past wheels that the rope has left belongs to the span where it begins; the spans after them, up to the
    /// next wheel, have no length.</summary>
    internal static void LaySpans(Vector3 terminalA, Vector3 terminalB, ReadOnlySpan<RouteGuide> guides, EvaluatedRopeRoute route,
        ReadOnlySpan<RouteGuideState> states, float maximum, RopeState state, Span<RopeLay> lays)
    {
        var arcs = route.Arcs.Span;
        var (start, straight, round) = (terminalA, 0f, 0f);
        for (var from = 0; from < lays.Length;)
        {
            var to = from;
            while (to < guides.Length && !states[to].RopeLiesOn) to++;
            var end = to < guides.Length ? arcs[to].Entry : terminalB;
            for (var passed = from + 1; passed <= to; passed++) lays[passed] = RopeLay.Straight(end, end);
            lays[from] = to < guides.Length
                ? new(start, end, Vector3.Distance(start, end), guides[to].Centre, arcs[to].Normal, TurnOf(guides[to].Centre, arcs[to]))
                : RopeLay.Straight(start, end);
            straight += lays[from].Length;
            if (to < guides.Length) (start, round) = (arcs[to].Exit, round + guides[to].Radius * lays[from].Sweep);
            from = to + 1;
        }
        if (state != RopeState.Slack || !(straight > 0f)) return;
        var share = MathF.Max(1f, (maximum - round) / straight);
        foreach (ref var lay in lays) lay = lay with { Length = lay.Length * share };
    }

    /// <summary>The turn from the entry to the exit of an arc. It is the arc's sweep, but for an end nearer than the radius: there the sweep
    /// is that of a mixed path, and the drawn arc still meets the piece after it.</summary>
    private static float TurnOf(Vector3 centre, RouteGuideArc arc)
    {
        var (entry, exit) = (arc.Entry - centre, arc.Exit - centre);
        var turned = MathF.Atan2(Vector3.Dot(arc.Normal, Vector3.Cross(entry, exit)), Vector3.Dot(entry, exit));
        return MathF.Max(0f, arc.Sweep + MathF.IEEERemainder(turned - arc.Sweep, MathF.Tau));
    }

    /// <summary>The points through which a span is drawn: its piece, straight or hanging, and the arc on the wheel after it.</summary>
    public static Vector3[] Draw(in RopeSpanRead rope)
    {
        var lay = rope.Lay;
        var piece = Evaluate(lay.Start, lay.End, lay.Length, rope.State);
        var steps = (int)MathF.Ceiling(lay.Sweep / ArcStep);
        if (steps == 0) return piece;
        var points = new Vector3[piece.Length + steps];
        piece.CopyTo(points, 0);
        for (var step = 1; step <= steps; step++)
            points[piece.Length - 1 + step] = lay.Centre + Turned(lay.End - lay.Centre, lay.Axis, lay.Sweep * step / steps);
        return points;
    }
}
