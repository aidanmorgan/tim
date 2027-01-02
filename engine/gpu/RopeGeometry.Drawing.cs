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

    /// <summary>How often the ends of the pieces and their lengths are fitted to each other. After three times a piece runs into its wheel by
    /// no more than the chords of a drawn arc do.</summary>
    private const int Fits = 3;

    /// <summary>The places of a whole rope's spans on its path. What a loose rope is longer than its path hangs in the straight pieces
    /// (<see cref="Hang"/>). A piece that runs past wheels that the rope has left belongs to the span where it begins; the spans after them,
    /// up to the next wheel, have no length. <paramref name="workspace"/> is the one in which the route was evaluated.</summary>
    internal static void LaySpans(Vector3 terminalA, Vector3 terminalB, ReadOnlySpan<RouteGuide> guides, EvaluatedRopeRoute route,
        RopeRouteWorkspace workspace, float maximum, RopeState state, Span<RopeLay> lays)
    {
        var arcs = route.Arcs.Span;
        var states = workspace.States.Span;
        guides = workspace.AsLaid.AsSpan(0, guides.Length);
        var start = terminalA;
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
            from = to + 1;
        }
        if (state == RopeState.Slack) Hang(guides, workspace, maximum, lays);
    }

    /// <summary>Hangs a loose rope of the given length in its pieces. A piece that would hang through a wheel it runs past rests on that wheel
    /// and is two pieces from there. The wheels are taken in the order in which a rope that is let out meets them, so that none is left hanging
    /// clear by a later one.</summary>
    private static void Hang(ReadOnlySpan<RouteGuide> guides, RopeRouteWorkspace workspace, float length, Span<RopeLay> lays)
    {
        var states = workspace.States.Span;
        workspace.EnsureLays(lays.Length);
        lays.CopyTo(workspace.TightLays);
        LetOut(lays, length);
        for (var rests = 0; rests < guides.Length && FirstMet(guides, states, lays) is { } met; rests++)
        {
            var piece = lays[met.Span];
            var centre = guides[met.Wheel].Centre;
            lays[met.Span] = new(piece.Start, met.Place, 0f, centre, Unit(Vector3.Cross(met.Place - centre, met.Along)), 0f);
            for (var passed = met.Span + 1; passed <= met.Wheel; passed++) lays[passed] = RopeLay.Straight(met.Place, met.Place);
            lays[met.Wheel + 1] = piece with { Start = met.Place };
            LetOut(lays, length);
        }
        lays.CopyTo(workspace.RestingLays);
        for (var fit = 0; fit < Fits; fit++)
        {
            Wrap(guides, workspace, lays);
            LetOut(lays, length);
        }
    }

    /// <summary>A hanging piece runs steeper than the tight one and would cut into the rim where it ends on a wheel. There the arc goes on
    /// until the piece leaves the rim along it. On a wheel on which the rope only rests the arc begins as one point and may move either way.
    /// The ends are always sought from where the tight or resting rope has them; the pieces keep their bend and have to be let out again.</summary>
    private static void Wrap(ReadOnlySpan<RouteGuide> guides, RopeRouteWorkspace workspace, Span<RopeLay> lays)
    {
        const float back = -1.5f; // Radians: a little less than a quarter turn.
        var states = workspace.States.Span;
        ReadOnlySpan<RopeLay> tight = workspace.TightLays, resting = workspace.RestingLays;
        var bends = workspace.Bends.AsSpan(0, lays.Length);
        for (var piece = 0; piece < lays.Length; piece++) bends[piece] = HangingCurve.OfLength(lays[piece].End - lays[piece].Start, lays[piece].Length).Bend;
        var (before, tightBefore) = (0, 0);
        for (var after = 1; after < lays.Length; after++)
        {
            var wheel = guides[after - 1];
            var lies = states[after - 1].RopeLiesOn;
            if (!lies && !(resting[after].Length > 0f)) continue;
            var axis = resting[before].Axis;
            var entry = new RimEnd(wheel, axis, resting[before].End, -1f, lies ? IntoRim(tight[tightBefore].End, tight[tightBefore].Start, wheel) : 0f);
            var exit = new RimEnd(wheel, axis, resting[after].Start, 1f, lies ? IntoRim(tight[after].Start, tight[after].End, wheel) : 0f);
            if (lies) tightBefore = after;
            var least = lies ? 0f : back;
            var (entered, exited) = (entry.AngleTo(lays[before].End), exit.AngleTo(lays[after].Start));
            var entering = entry.Meeting(lays[before].Start, bends[before], least, entered, lays[before].Length);
            var leaving = exit.Meeting(lays[after].End, bends[after], least, exited, lays[after].Length);
            if (entering + leaving < 0f) (entering, leaving) = ((entering - leaving) / 2f, (leaving - entering) / 2f);
            var left = exit.At(leaving);
            // What goes on to the rim comes off the piece, so that the rope stays as long as it is.
            lays[before] = lays[before] with
            {
                End = entry.At(entering), Sweep = resting[before].Sweep + entering + leaving,
                Length = lays[before].Length - wheel.Radius * (entering - entered)
            };
            for (var passed = before + 1; passed < after; passed++) lays[passed] = RopeLay.Straight(left, left);
            lays[after] = lays[after] with { Start = left, Length = lays[after].Length - wheel.Radius * (leaving - exited) };
            before = after;
        }
    }

    /// <summary>The angle at which a straight piece runs into a wheel at the end that lies on its rim, or 0 if it runs clear of it. Between
    /// wheels at different depths the tight rope does so a little, and that does not count as hanging.</summary>
    private static float IntoRim(Vector3 rim, Vector3 far, RouteGuide wheel)
    {
        var way = Vector3.Distance(rim, far);
        return way > 0f ? MathF.Asin(Math.Clamp(-Vector3.Dot(far - rim, rim - wheel.Centre) / (way * wheel.Radius), 0f, 1f)) : 0f;
    }

    /// <summary>One end of the arc on a wheel, which can go on round the rim. Angles count from <paramref name="Place"/> away from the arc;
    /// <paramref name="Sense"/> is 1 at the exit and -1 at the entry. A piece may run into the rim there by the angle
    /// <paramref name="Into"/>.</summary>
    private readonly record struct RimEnd(RouteGuide Wheel, Vector3 Axis, Vector3 Place, float Sense, float Into)
    {
        /// <summary>The largest error of a meeting place: a ten-thousandth of a radian, .04 mm on a .4 m wheel.</summary>
        private const float Near = 1e-4f;

        private const int Steps = 8;

        public Vector3 At(float angle) => Wheel.Centre + Turned(Place - Wheel.Centre, Axis, Sense * angle);

        public float AngleTo(Vector3 place)
        {
            var (from, to) = (Place - Wheel.Centre, place - Wheel.Centre);
            return Sense * MathF.Atan2(Vector3.Dot(Axis, Vector3.Cross(from, to)), Vector3.Dot(from, to));
        }

        /// <summary>The angle up to which a hanging piece can press on the rim: where the rim no longer faces up, or stands straight below the
        /// far end of the piece. Farther on the piece would have to come back over the wheel.</summary>
        private float LastPressed(Vector3 far)
        {
            var ahead = Sense * Vector3.Cross(Axis, Vector3.UnitY); // Level, the way in which the top of the rim goes on; as long as Axis is level.
            var level = MathF.Max(ahead.Length(), 1e-6f);
            var outwards = Place - Wheel.Centre;
            var below = Vector3.Dot(far - Wheel.Centre, ahead) / (Wheel.Radius * level);
            return MathF.Asin(Math.Clamp(below, -1f, 1f)) - MathF.Atan2(Vector3.Dot(outwards, ahead), Vector3.Dot(outwards, Vector3.UnitY));
        }

        /// <summary>The angle, up to <paramref name="most"/>, as far as a piece of the given length that ends at <paramref name="angle"/> reaches
        /// when it goes on round the rim: there it runs straight. Going on takes at least as much rope as it brings the far end nearer, so
        /// there is one such place.</summary>
        private float LastReached(Vector3 far, float angle, float length, float most)
        {
            const int steps = 12;
            if (most <= angle || Needed(far, angle, most) <= length) return most;
            var (low, high) = (angle, most);
            for (var step = 0; step < steps; step++)
            {
                var middle = (low + high) / 2f;
                if (Needed(far, angle, middle) <= length) low = middle;
                else high = middle;
            }
            return low;
        }

        /// <summary>The rope that a piece needs at least when its end goes on from one angle to another: the rim between them and the straight
        /// way from there.</summary>
        private float Needed(Vector3 far, float from, float to) => Wheel.Radius * (to - from) + Vector3.Distance(At(to), far);

        /// <summary>The angle at which a piece with the given bend, from its other end <paramref name="far"/>, meets the rim along it: false
        /// position between an angle at which it still dips into the wheel and one at which it stands off. If the far end is inside the wheel no
        /// piece can do so, and it goes straight out from there. The piece ends at <paramref name="angle"/> now and has the given length.</summary>
        public float Meeting(Vector3 far, float bend, float least, float angle, float length)
        {
            if (Vector3.DistanceSquared(far, Wheel.Centre) <= Wheel.Radius * Wheel.Radius) return LastReached(far, angle, length, MathF.Max(0f, AngleTo(far)));
            var (low, high) = (least, LastReached(far, angle, length, MathF.Max(least, LastPressed(far))));
            var (dips, stands) = (0f, 0f);
            var last = 0;
            angle = Math.Clamp(angle, low, high);
            for (var step = 0; step < Steps && high - low > Near; step++)
            {
                var dip = Dip(angle, far, bend);
                if (MathF.Abs(dip) < Near || (dip < 0f && angle <= least)) break;
                // The side that stays where it is counts for less each time, so that both close in.
                if (dip > 0f) (low, dips, stands, last) = (angle, dip, last > 0 ? stands / 2f : stands, 1);
                else (high, stands, dips, last) = (angle, dip, last < 0 ? dips / 2f : dips, -1);
                angle = dips > 0f && stands < 0f ? low + (high - low) * dips / (dips - stands)
                    : dips > 0f ? MathF.Min(angle + dip, (low + high) / 2f) : MathF.Max(angle + dip, low);
            }
            return angle;
        }

        /// <summary>The angle by which a piece that begins at an angle on the rim dips into the wheel there, less than 0 if it stands off.</summary>
        private float Dip(float angle, Vector3 far, float bend)
        {
            var from = At(angle);
            var chord = far - from;
            var curve = HangingCurve.OfBend(chord, bend);
            var way = new Vector3(chord.X, curve.Slope(0f) * curve.Width, chord.Z);
            var outwards = (from - Wheel.Centre) / Wheel.Radius;
            return MathF.Atan2(-Vector3.Dot(way, outwards), Sense * Vector3.Dot(way, Vector3.Cross(Axis, outwards))) - Into;
        }
    }

    /// <summary>Lets the pieces of a loose rope out until the whole rope, with its arcs, has the given length. One level pull goes through all
    /// of it, so all pieces have the same bend. A piece that begins to rest on a wheel therefore keeps its shape.</summary>
    private static void LetOut(Span<RopeLay> lays, float length)
    {
        var spare = length;
        foreach (ref readonly var lay in lays) spare -= Vector3.Distance(lay.Start, lay.End) + lay.Sweep * Vector3.Distance(lay.End, lay.Centre);
        var bend = spare > 0f ? CommonBend(lays, spare) : 0f;
        var taken = 0f;
        foreach (ref readonly var lay in lays) taken += new LoosePiece(lay).Taken(bend);
        // What the last of Newton's steps leaves over goes to the pieces by what they took, so that the length is exact.
        var part = taken > 0f ? spare / taken : 0f;
        foreach (ref var lay in lays)
        {
            var piece = new LoosePiece(lay);
            lay = lay with { Length = piece.Way + piece.Taken(bend) * part };
        }
    }

    /// <summary>The bend with which the pieces together are longer than their straight ways by <paramref name="spare"/>. Newton's steps come
    /// down to it from the least bend with which one piece alone would be.</summary>
    private static float CommonBend(ReadOnlySpan<RopeLay> lays, float spare)
    {
        const int steps = 3;
        var bend = float.MaxValue;
        foreach (ref readonly var lay in lays)
            if (lay.Start != lay.End) bend = MathF.Min(bend, new LoosePiece(lay).BendAbove(spare));
        if (bend == float.MaxValue) return 0f;
        for (var step = 0; step < steps && bend > 0f; step++)
        {
            var (taken, rate) = (0f, 0f);
            foreach (ref readonly var lay in lays)
            {
                var piece = new LoosePiece(lay);
                taken += piece.Taken(bend);
                rate += piece.Rate(bend);
            }
            if (rate > 0f) bend = MathF.Max(0f, bend - (taken - spare) / rate);
        }
        return bend;
    }

    /// <summary>How a piece takes up loose rope. A rope that hangs has no bend where it is upright, so a piece counts by its
    /// <see cref="Width"/>, how far it goes sideways. A fifth of its rise counts too: without it, what a rope with only upright pieces has to
    /// spare would have no piece to go to.</summary>
    private readonly record struct LoosePiece(float Way, float Width)
    {
        private const float OfTheRise = .2f;

        public LoosePiece(in RopeLay lay) : this(Vector3.Distance(lay.Start, lay.End), WidthOf(lay.End - lay.Start)) { }

        /// <summary>How much longer than its straight way it is at a bend.</summary>
        public float Taken(float bend)
        {
            var bow = bend * Width;
            var swell = HangingCurve.Swell(bow);
            // The square of the swell less 1; for a slight bow by its series, as the difference has no digits left.
            var more = Width * Width * (bow < .3f ? bow * bow / 3f * (1f + bow * bow * 2f / 15f) : swell * swell - 1f);
            return more > 0f ? more / (MathF.Sqrt(Way * Way + more) + Way) : 0f;
        }

        /// <summary>How fast <see cref="Taken"/> grows with the bend.</summary>
        public float Rate(float bend)
        {
            var bow = bend * Width;
            var swell = HangingCurve.Swell(bow);
            return Width > 0f ? Width * Width * swell * (MathF.Cosh(bow) - swell) / (bend * (Way + Taken(bend))) : 0f;
        }

        /// <summary>A bend a little above that at which it alone takes <paramref name="spare"/>.</summary>
        public float BendAbove(float spare) => HangingCurve.BowAbove(spare * (2f * Way + spare) / (Width * Width)) / Width;

        private static float WidthOf(Vector3 way) => MathF.Sqrt(way.X * way.X + way.Z * way.Z + OfTheRise * OfTheRise * way.Y * way.Y);
    }

    /// <summary>Where a piece that is let out first comes to rest on a wheel: the span where it begins, the wheel, and the place on its rim.
    /// <paramref name="Along"/> is the way of the rope there, along the rim: on a steep rim it can be far from the way to the piece's end.
    /// <paramref name="Bend"/> is how much the piece must bend to reach it.</summary>
    private readonly record struct Rest(int Span, int Wheel, Vector3 Place, Vector3 Along, float Bend);

    private static Rest? FirstMet(ReadOnlySpan<RouteGuide> guides, ReadOnlySpan<RouteGuideState> states, ReadOnlySpan<RopeLay> lays)
    {
        Rest? first = null;
        var span = 0;
        for (var wheel = 0; wheel < guides.Length; wheel++)
        {
            if (lays[wheel].Length > 0f) span = wheel;
            if (states[wheel].RopeLiesOn) span = wheel + 1;
            else if (lays[wheel + 1].Length > 0f) continue; // It rests on this one already.
            else if (Meets(guides[wheel], lays[span]) is var (place, along, bend) && !(first?.Bend <= bend)) first = new(span, wheel, place, along, bend);
        }
        return first;
    }

    /// <summary>Where a piece that hangs down into a wheel from above rests on it, or null if it stays clear of it or runs past below it. The
    /// place is sought in the piece's own upright plane: there the wheel is as wide as its cut with that plane.</summary>
    private static (Vector3 Place, Vector3 Along, float Bend)? Meets(RouteGuide wheel, RopeLay piece)
    {
        const int steps = 12; // Halving half a turn so often leaves less than a thousandth of a radian.
        var chord = piece.End - piece.Start;
        var flat = new Vector3(chord.X, 0f, chord.Z);
        if (!(flat.LengthSquared() > Resting * Resting)) return null;
        var curve = HangingCurve.OfLength(chord, piece.Length);
        var ahead = flat / curve.Width;
        var centre = wheel.Centre - piece.Start;
        var across = Vector3.Dot(centre, ahead);
        var aside = centre - ahead * across - Vector3.UnitY * centre.Y;
        var cut = wheel.Radius * wheel.Radius - aside.LengthSquared();
        if (!(cut > 0f) || centre.Y > across * chord.Y / curve.Width) return null;
        var radius = MathF.Sqrt(cut);
        // The rope rests where the rim is as steep as the curve above it. On the way over the rim the curve only gets steeper upwards and the
        // rim downwards, so there is one such place.
        var (low, high) = (-MathF.PI / 2f, MathF.PI / 2f);
        var (along, normal) = (0f, Vector2.UnitY);
        for (var step = 0; step < steps; step++)
        {
            var turn = (low + high) / 2f;
            normal = new(MathF.Sin(turn), MathF.Cos(turn));
            along = (across + radius * normal.X) / curve.Width;
            if (curve.Slope(along) * normal.Y + normal.X > 0f) high = turn;
            else low = turn;
        }
        if (!(along > 0f && along < 1f)) return null;
        var height = centre.Y + radius * normal.Y;
        if (!((height - curve.Height(along)) * normal.Y > Resting)) return null;
        var place = piece.Start + aside + ahead * (along * curve.Width) + Vector3.UnitY * height;
        return (place, ahead * normal.Y - Vector3.UnitY * normal.X, (along * chord.Y - height) / (curve.Width * chord.Length() * along * (1f - along)));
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
