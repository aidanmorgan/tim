using System;
using System.Numerics;

namespace CuriousContraptions.Gpu;

/// <summary>Where a rope is drawn: on the path that <see cref="EvaluateRoute"/> gives its law, so that what the player sees is what pulls.</summary>
public static partial class RopeGeometry
{
    /// <summary>The turn between two points of a drawn arc: 10 degrees, at which the chords of a .4 m wheel lie 1.5 mm inside the arc.</summary>
    private const float ArcStep = MathF.PI / 18f;

    /// <summary>How far a hanging piece must reach into a wheel to rest on it, 1 mm: far above rounding, a small part of the strand.</summary>
    private const float Resting = .001f;

    /// <summary>The places of a whole rope's spans on its path. What a loose rope is longer than its path hangs in the straight pieces
    /// (<see cref="Hang"/>). A piece that runs past wheels that the rope has left belongs to the span where it begins; the spans after them,
    /// up to the next wheel, have no length.</summary>
    internal static void LaySpans(Vector3 terminalA, Vector3 terminalB, ReadOnlySpan<RouteGuide> guides, EvaluatedRopeRoute route,
        ReadOnlySpan<RouteGuideState> states, float maximum, RopeState state, Span<RopeLay> lays)
    {
        var arcs = route.Arcs.Span;
        var (start, round) = (terminalA, 0f);
        for (var from = 0; from < lays.Length;)
        {
            var to = from;
            while (to < guides.Length && !states[to].RopeLiesOn) to++;
            var end = to < guides.Length ? arcs[to].Entry : terminalB;
            lays[from] = to < guides.Length
                ? new(start, end, Vector3.Distance(start, end), guides[to].Centre, arcs[to].Normal, TurnOf(guides[to].Centre, arcs[to]))
                : RopeLay.Straight(start, end);
            start = to < guides.Length ? arcs[to].Exit : terminalB;
            for (var passed = from + 1; passed <= to; passed++) lays[passed] = RopeLay.Straight(start, start);
            if (to < guides.Length) round += guides[to].Radius * lays[from].Sweep;
            from = to + 1;
        }
        if (state == RopeState.Slack) Hang(guides, states, maximum - round, lays);
    }

    /// <summary>Hangs a loose rope of the given length in its pieces. A piece that would hang through a wheel it runs past rests on that wheel
    /// and is two pieces from there. The wheels are taken in the order in which a rope that is let out meets them, so that none is left hanging
    /// clear by a later one.</summary>
    private static void Hang(ReadOnlySpan<RouteGuide> guides, ReadOnlySpan<RouteGuideState> states, float length, Span<RopeLay> lays)
    {
        ReadOnlySpan<RopeLay> tight = lays.ToArray();
        LetOut(lays, length);
        for (var rests = 0; rests < guides.Length && FirstMet(guides, states, lays) is { } met; rests++)
        {
            var piece = lays[met.Span];
            var centre = guides[met.Wheel].Centre;
            lays[met.Span] = new(piece.Start, met.Place, 0f, centre, Unit(Vector3.Cross(met.Place - centre, piece.End - piece.Start)), 0f);
            for (var passed = met.Span + 1; passed <= met.Wheel; passed++) lays[passed] = RopeLay.Straight(met.Place, met.Place);
            lays[met.Wheel + 1] = piece with { Start = met.Place };
            LetOut(lays, length);
        }
        LetOut(lays, length - Wrap(guides, states, tight, lays));
    }

    /// <summary>A hanging piece runs steeper than the tight one and would cut into the rim where it ends on a wheel. There the arc goes on
    /// until the piece leaves the rim along it. What the <paramref name="tight"/> rope runs into the rim already does not count: between wheels
    /// at different depths it does so a little. It runs into no wheel on which the rope only rests. Gives the length that the arcs gain; the
    /// pieces still have to be let out again.</summary>
    private static float Wrap(ReadOnlySpan<RouteGuide> guides, ReadOnlySpan<RouteGuideState> states, ReadOnlySpan<RopeLay> tight, Span<RopeLay> lays)
    {
        ReadOnlySpan<RopeLay> hung = lays.ToArray();
        var (gained, before, tightBefore) = (0f, 0, 0);
        for (var after = 1; after < hung.Length; after++)
        {
            var wheel = guides[after - 1];
            var lies = states[after - 1].RopeLiesOn;
            if (!lies && !(hung[after].Length > 0f)) continue;
            var (into, outOf) = (hung[before], hung[after]);
            var (tightInto, tightOutOf) = lies
                ? (IntoRim(tight[tightBefore].End, tight[tightBefore].Start, wheel), IntoRim(tight[after].Start, tight[after].End, wheel))
                : (0f, 0f);
            if (lies) tightBefore = after;
            var entering = Steeper(into.End, into.Start, into.Length, wheel, tightInto);
            var leaving = Steeper(outOf.Start, outOf.End, outOf.Length, wheel, tightOutOf);
            var exit = wheel.Centre + Turned(outOf.Start - wheel.Centre, into.Axis, leaving);
            lays[before] = lays[before] with { End = wheel.Centre + Turned(into.End - wheel.Centre, into.Axis, -entering), Sweep = into.Sweep + entering + leaving };
            for (var passed = before + 1; passed < after; passed++) lays[passed] = RopeLay.Straight(exit, exit);
            lays[after] = outOf with { Start = exit };
            gained += wheel.Radius * (entering + leaving);
            before = after;
        }
        return gained;
    }

    /// <summary>The slope at which a straight piece runs into a wheel at the end that lies on its rim, or 0 if it runs clear of it.</summary>
    private static float IntoRim(Vector3 rim, Vector3 far, RouteGuide wheel)
    {
        var way = Vector3.Distance(rim, far);
        return way > 0f ? MathF.Max(0f, -Vector3.Dot(far - rim, rim - wheel.Centre)) / (way * wheel.Radius) : 0f;
    }

    /// <summary>The angle by which a hanging piece runs into a wheel at the end that lies on its rim, beyond the slope that the
    /// <paramref name="tight"/> rope has there, less what it loses as that end moves round the rim and the piece gets shorter. 0 if it runs
    /// clear of the wheel.</summary>
    private static float Steeper(Vector3 rim, Vector3 far, float length, RouteGuide wheel, float tight)
    {
        var way = Vector3.Distance(rim, far);
        if (!(way > 0f)) return 0f;
        var sag = Sag(rim, far, length);
        var outwards = rim - wheel.Centre;
        var slope = -Vector3.Dot(far - rim + 4f * sag, outwards) / (way * wheel.Radius) - tight;
        return MathF.Atan(MathF.Max(0f, slope) / (1f + 8f * sag.Length() * wheel.Radius / (way * way)));
    }

    /// <summary>Shares what the rope is longer than its straight pieces among them, by the cube of their lengths. The same pull then goes
    /// through the whole rope, which bends all of it alike, and a piece that begins to rest on a wheel keeps its shape.</summary>
    private static void LetOut(Span<RopeLay> lays, float length)
    {
        var (straight, cubes) = (0f, 0f);
        foreach (var lay in lays)
        {
            var way = Vector3.Distance(lay.Start, lay.End);
            straight += way;
            cubes += way * way * way;
        }
        var share = cubes > 0f ? MathF.Max(0f, length - straight) / cubes : 0f;
        foreach (ref var lay in lays)
        {
            var way = Vector3.Distance(lay.Start, lay.End);
            lay = lay with { Length = way + share * way * way * way };
        }
    }

    /// <summary>Where a piece that is let out first comes to rest on a wheel: the span where it begins, the wheel, and the place on its rim.
    /// <paramref name="Bend"/> is how much the piece must bend to reach it.</summary>
    private readonly record struct Rest(int Span, int Wheel, Vector3 Place, float Bend);

    private static Rest? FirstMet(ReadOnlySpan<RouteGuide> guides, ReadOnlySpan<RouteGuideState> states, ReadOnlySpan<RopeLay> lays)
    {
        Rest? first = null;
        var span = 0;
        for (var wheel = 0; wheel < guides.Length; wheel++)
        {
            if (lays[wheel].Length > 0f) span = wheel;
            if (states[wheel].RopeLiesOn) span = wheel + 1;
            else if (lays[wheel + 1].Length > 0f) continue; // It rests on this one already.
            else if (Meets(guides[wheel], lays[span]) is var (place, bend) && !(first?.Bend <= bend)) first = new(span, wheel, place, bend);
        }
        return first;
    }

    /// <summary>Where a piece touches a wheel first on its way from straight to as deep as it hangs, or null if it stays clear of it.</summary>
    private static (Vector3 Place, float Bend)? Meets(RouteGuide wheel, RopeLay piece)
    {
        var chord = piece.End - piece.Start;
        var along = Vector3.Dot(wheel.Centre - piece.Start, chord) / chord.LengthSquared();
        if (!(along > 0f && along < 1f)) return null;
        var sag = Sag(piece.Start, piece.End, piece.Length) * Depth(along);
        var depth = sag.Length();
        if (!(depth > Resting)) return null;
        var down = sag / depth;
        var from = piece.Start + chord * along - wheel.Centre;
        var nearest = -Vector3.Dot(from, down);
        if (!(nearest > 0f) || (from + down * MathF.Min(nearest, depth)).Length() > wheel.Radius - Resting) return null;
        var aside = from.LengthSquared() - nearest * nearest;
        var fall = MathF.Max(0f, nearest - MathF.Sqrt(MathF.Max(0f, wheel.Radius * wheel.Radius - aside)));
        return (wheel.Centre + from + down * fall, fall / (chord.LengthSquared() * Depth(along)));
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
