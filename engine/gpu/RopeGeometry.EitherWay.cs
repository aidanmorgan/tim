using System;
using System.Numerics;

namespace CuriousContraptions.Gpu;

/// <summary>The rope between two wheels that it goes far round, or between such a wheel and an end, for one choice of how it turns on them.
/// <see cref="Length"/> is its straight pieces and the arcs between them, less what the straight pieces take off the two wheels.
/// <see cref="First"/> and <see cref="Last"/> are what the two wheels see, each from its own centre. For an end inside a wheel's radius only
/// the share <see cref="Weight"/> of the path is so; on the rest a wheel is held to a half turn: the far-round wheel itself if
/// <see cref="Held"/>, else one that is then seen as <see cref="HalfTurn"/>.</summary>
internal readonly record struct RouteSpan(float Length, RouteSide First, RouteSide Last, float Weight, RouteSide HalfTurn, bool Held);

/// <summary>A wheel that the rope goes round by nearly a full turn. It lies there as well turning the one way as the other, and it takes the
/// shorter: so its length does not jump when the one becomes shorter than the other.
/// <para>Every such wheel has the choice. How long a span is depends only on the choice at its two wheels, and the arc on a wheel only on
/// the spans beside it. So the shortest of all choices is found in one pass along the rope, which carries the best length for each choice at
/// the last two wheels. The wheels between two of them, on which the rope has no choice or which it has left, are settled within their
/// span.</para></summary>
public static partial class RopeGeometry
{
    /// <summary>The angle between the legs, in radians, up to which the two ways round are rounded into each other for one wheel between two
    /// ends. In the middle the length is 1/20 of the radius times this short: 2 cm for a .4 m wheel.</summary>
    private const float RoundedAngle = .1f;

    /// <summary>The share of the rope below which a path has no say in the pulls.</summary>
    private const float NoShare = 1e-5f;

    /// <summary>Whether the other way round may be the shorter one on some wheel, or is within the rounding of it.</summary>
    private static bool MayTurnOver(RopeRouteWorkspace workspace, int count)
    {
        for (var wheel = 1; wheel <= count; wheel++)
        {
            var state = workspace.Kept[wheel - 1];
            if (!HasChoice(workspace, wheel, count)) continue;
            var (before, after) = (Before(workspace, wheel), After(workspace, wheel, count));
            var over = Turning(workspace, before, wheel, after, state) - MathF.Tau;
            var saved = Crossing(workspace, count, before, wheel) + Crossing(workspace, count, wheel, after);
            if (2f * workspace.Radii[wheel] * (RoundedAngle + over) + saved > 0f) return true;
        }
        return false;
    }

    /// <summary>The most that the rope can be shorter between two points if a wheel there turned the other way. A piece that crosses over
    /// between two wheels is about 2·R₁·R₂/D longer than one that runs along, and a wheel that is left or taken up then turns the direction to
    /// the next point by up to R₂/D, on 2·R₁. So the bound is twice the first, for every two wheels there.</summary>
    private static float Crossing(RopeRouteWorkspace workspace, int count, int from, int to)
    {
        var most = 0f;
        for (var wheel = Math.Max(1, from); wheel < Math.Min(to, count); wheel++)
            most += 4f * workspace.Radii[wheel] * workspace.Radii[wheel + 1] /
                MathF.Max(Vector3.Distance(workspace.Points[wheel], workspace.Points[wheel + 1]), .5f * (workspace.Radii[wheel] + workspace.Radii[wheel + 1]));
        return most;
    }

    /// <summary>Measures the rope with the best choice at every wheel that it goes far round. The slopes, legs and sweeps are those of the
    /// paths that have a share in it; the path with the largest is the one that the rope keeps and that is drawn.</summary>
    private static float MeasureEitherWay(RopeRouteWorkspace workspace, int count, Vector3 terminalA, Vector3 terminalB)
    {
        workspace.EnsurePass(count + 2);
        var far = FindFar(workspace, count);
        workspace.Kept.AsSpan(0, count).CopyTo(workspace.Main);
        MeasureSpans(workspace, count, far, terminalA, terminalB);
        var total = PassAlong(workspace, far, terminalA, terminalB);
        ShareOut(workspace, far);
        Array.Clear(workspace.SumSlopes, 0, count + 2);
        Array.Clear(workspace.SumLegs, 0, count + 1);
        Array.Clear(workspace.SumSweeps, 0, count);

        var paths = 0;
        for (var share = NextPath(workspace, far); share > NoShare; share = NextPath(workspace, far))
        {
            if (paths++ == 0) workspace.Over.AsSpan(0, far + 2).CopyTo(workspace.Largest);
            Take(workspace, count, far, workspace.Over, terminalA, terminalB);
            Measure(workspace, count, terminalA, terminalB);
            for (var i = 0; i < count + 2; i++) workspace.SumSlopes[i] += share * workspace.TotalSlopes[i];
            for (var i = 0; i < count + 1; i++) workspace.SumLegs[i] += share * workspace.Legs[i];
            for (var i = 0; i < count; i++) workspace.SumSweeps[i] += share * workspace.Sweeps[i];
        }
        if (paths > 1)
        {
            Take(workspace, count, far, workspace.Largest, terminalA, terminalB);
            Measure(workspace, count, terminalA, terminalB);
        }
        TakeRoundingOff(workspace, count, far, terminalA, terminalB);
        workspace.SumSlopes.AsSpan(0, count + 2).CopyTo(workspace.TotalSlopes);
        workspace.SumLegs.AsSpan(0, count + 1).CopyTo(workspace.Legs);
        workspace.SumSweeps.AsSpan(0, count).CopyTo(workspace.Sweeps);
        return total;
    }

    /// <summary>Lists the wheels on which the rope has the choice, between the two ends, and returns how many they are.</summary>
    private static int FindFar(RopeRouteWorkspace workspace, int count)
    {
        var far = 0;
        workspace.Far[0] = 0;
        for (var wheel = 1; wheel <= count; wheel++) if (HasChoice(workspace, wheel, count)) workspace.Far[++far] = wheel;
        workspace.Far[far + 1] = count + 1;
        return far;
    }

    /// <summary>Whether the rope goes far round a wheel and could turn the other way there. Where the legs are nearly opposite it could not:
    /// such a wheel is settled within its span, as the rope may leave it when a wheel beside it turns the other way.</summary>
    private static bool HasChoice(RopeRouteWorkspace workspace, int wheel, int count) =>
        workspace.Kept[wheel - 1].GoesFarRound && LegsAreTogether(workspace.Wheels[wheel - 1],
            workspace.Points[Before(workspace, wheel)] - workspace.Points[wheel],
            workspace.Points[After(workspace, wheel, count)] - workspace.Points[wheel], workspace.Kept[wheel - 1]);

    /// <summary>The place of a span, or of what is known at it, for whether the rope turns the other way on its first wheel and on its
    /// last.</summary>
    private static int At(int span, int first, int last) => 4 * span + 2 * first + last;

    private static void MeasureSpans(RopeRouteWorkspace workspace, int count, int far, Vector3 terminalA, Vector3 terminalB)
    {
        for (var span = 0; span <= far; span++)
            for (var first = 0; first < (span == 0 ? 1 : 2); first++)
                for (var last = 0; last < (span == far ? 1 : 2); last++)
                    workspace.Spans[At(span, first, last)] = MeasureSpan(workspace, count, span, first, last, terminalA, terminalB);
    }

    private static RouteSpan MeasureSpan(RopeRouteWorkspace workspace, int count, int span, int first, int last, Vector3 terminalA, Vector3 terminalB)
    {
        var (from, to) = (workspace.Far[span], workspace.Far[span + 1]);
        TakeMain(workspace, Math.Max(from, 1), Math.Min(to, count));
        if (first != 0) TurnBack(workspace, count, from);
        if (last != 0) TurnBack(workspace, count, to);
        if (first + last > 0 && to - from > 1) Settle(workspace, count, from + 1, to - 1);

        if (from > 0 && to <= count)
        {
            var between = Walk(workspace, from, to, 0);
            return new(between.Length, between.First, between.Last, 1f, default, false);
        }
        var (place, end) = from == 0 ? (0, terminalA) : (count + 1, terminalB);
        var wheel = from == 0 ? EndsAt(workspace, count, end, 1, 1) : EndsAt(workspace, count, end, count, -1);
        var at = EndAt(end, workspace.Points[wheel], workspace.Radii[wheel]);
        workspace.Points[place] = at.Place;
        var whole = Walk(workspace, from, to, 0);
        var half = at.Weight < 1f ? Walk(workspace, from, to, wheel) : whole;
        workspace.Points[place] = end;
        return new(half.Length + at.Weight * (whole.Length - half.Length), whole.First, whole.Last, at.Weight,
            from == 0 ? half.Last : half.First, wheel == from || wheel == to);
    }

    /// <summary>Lays the rope on these wheels as the path does that it had before the other ways were tried.</summary>
    private static void TakeMain(RopeRouteWorkspace workspace, int from, int to)
    {
        for (var wheel = from; wheel <= to; wheel++)
        {
            workspace.Kept[wheel - 1] = workspace.Main[wheel - 1];
            workspace.Radii[wheel] = RadiusOf(workspace.Wheels[wheel - 1], workspace.Main[wheel - 1].Normal);
        }
    }

    /// <summary>Lays the rope on a wheel turning the other way.</summary>
    private static void TurnBack(RopeRouteWorkspace workspace, int count, int wheel)
    {
        workspace.Kept[wheel - 1] = workspace.Kept[wheel - 1] with { Normal = -workspace.Kept[wheel - 1].Normal };
        TurnOver(workspace, count, wheel);
    }

    /// <summary>The length of a span as its wheels are kept now, and what the wheels at its two sides see of it. The wheel that is named, or 0
    /// for none, is held to a half turn.</summary>
    private static (float Length, RouteSide First, RouteSide Last) Walk(RopeRouteWorkspace workspace, int from, int to, int held)
    {
        var (length, before, wheel, first) = (0f, from, from, default(RouteSide));
        while (true)
        {
            var next = wheel + 1;
            while (next < to && next != held && !workspace.Kept[next - 1].RopeLiesOn) next++;
            var (piece, takenOut, takenIn) = Tangent(workspace, wheel, next, Sign(workspace, wheel, next));
            length += piece - workspace.Radii[wheel] * takenOut - workspace.Radii[next] * takenIn;
            if (wheel == from) first = Side(workspace, next, from);
            else
            {
                Turn(workspace, before, wheel, next, wheel == held);
                length += workspace.Radii[wheel] * workspace.Turning[wheel];
            }
            if (next == to) return (length, first, Side(workspace, wheel, to));
            (before, wheel) = (wheel, next);
        }
    }

    /// <summary>The length of the arc on a far-round wheel between two spans, before the straight pieces take off their part. It is infinite
    /// where the rope that turns the other way no longer goes the far way round: a much shorter path, but none that the rope can pass
    /// into.</summary>
    private static float OnWheel(RopeRouteWorkspace workspace, int wheel, bool over, in RouteSpan before, in RouteSpan after)
    {
        var guide = workspace.Wheels[wheel - 1];
        var kept = workspace.Main[wheel - 1];
        if (over) kept = kept with { Normal = -kept.Normal };
        // Turned over, the plane is the same and so is the radius that the spans were measured with.
        var radius = RadiusOf(guide, kept.Normal);
        var (previous, next) = (before.Last, after.First);
        var state = Follow(kept, guide, previous, next);
        if (over && (!state.GoesFarRound || !LegsAreTogether(guide, previous.To, next.To, state))) return float.PositiveInfinity;
        var turning = Turned(guide, state, radius, previous, next);
        if (before.Weight < 1f || after.Weight < 1f)
        {
            float Between(RouteSide from, RouteSide to) => Turned(guide, Follow(kept, guide, from, to), radius, from, to);
            var fromHalf = before.Held ? MathF.PI : Between(before.HalfTurn, next);
            var toHalf = after.Held ? MathF.PI : Between(previous, after.HalfTurn);
            var both = before.Held || after.Held ? MathF.PI : Between(before.HalfTurn, after.HalfTurn);
            turning = before.Weight * (after.Weight * turning + (1f - after.Weight) * toHalf) +
                (1f - before.Weight) * (after.Weight * fromHalf + (1f - after.Weight) * both);
        }
        return radius * turning;
    }

    /// <summary>The turning between two neighbours that, on the radius with which the spans beside the wheel were measured, gives the rope the
    /// length that it has in the plane of its state and on the radius there.</summary>
    private static float Turned(RouteGuide wheel, RouteGuideState state, float radius, RouteSide previous, RouteSide next)
    {
        var turning = Turning(wheel, previous.To, next.To, state);
        if (RadiusOf(wheel, state.Normal) == radius && !LiesInGroove(wheel, state.Normal)) return turning;
        return Slant(wheel, state.Normal, previous, next, turning) is { } way
            ? (way.Whole - Reckoned(previous, radius) - Reckoned(next, radius)) / radius : turning;
    }

    /// <summary>What a span counts for the straight piece at a wheel, in a plane that holds the neighbour.</summary>
    private static float Reckoned(RouteSide side, float radius)
    {
        if (IsInner(side, radius)) return 0f;
        var aside = Unit(Vector3.Cross(side.To, MathF.Abs(side.To.X) < .8f * side.To.Length() ? Vector3.UnitX : Vector3.UnitY));
        return SeenFrom(side, aside, radius) is { } view ? view.Straight - radius * view.Taken : 0f;
    }

    /// <summary>Carries the length along the rope, wheel by wheel: for each choice at a wheel and the next, the best over the choices at the
    /// wheel before. Returns the length of the whole rope.</summary>
    private static float PassAlong(RopeRouteWorkspace workspace, int far, Vector3 terminalA, Vector3 terminalB)
    {
        for (var last = 0; last < 2; last++) workspace.Reached[last] = workspace.Spans[last].Length;
        for (var at = 1; at <= far + 1; at++)
        {
            var band = at == 1 ? 0f : Band(workspace, workspace.Far[at - 1], terminalA, terminalB);
            for (var first = 0; first < (at > far ? 1 : 2); first++)
                for (var last = 0; last < (at >= far ? 1 : 2); last++)
                {
                    var same = UpTo(workspace, far, at, 0, first, last);
                    var other = at == 1 ? float.PositiveInfinity : UpTo(workspace, far, at, 1, first, last);
                    var (length, share) = Joined(same, other, band);
                    workspace.Reached[At(at, first, last)] = length + (at > far ? 0f : workspace.Spans[At(at, first, last)].Length);
                    workspace.Shares[At(at, first, last)] = share;
                }
        }
        return workspace.Reached[At(far + 1, 0, 0)];
    }

    /// <summary>The length up to a wheel and over it, for a choice at the wheel before it, at itself and at the next.</summary>
    private static float UpTo(RopeRouteWorkspace workspace, int far, int at, int previous, int first, int last)
    {
        var reached = workspace.Reached[At(at - 1, previous, first)];
        return at > far ? reached : reached + OnWheel(workspace, workspace.Far[at], first != 0,
            workspace.Spans[At(at - 1, previous, first)], workspace.Spans[At(at, first, last)]);
    }

    /// <summary>The shorter of two lengths, and where they are nearly as long a parabola between them; and the share of the second.</summary>
    private static (float Length, float Share) Joined(float same, float other, float band)
    {
        if (float.IsPositiveInfinity(other)) return (same, 0f);
        if (float.IsPositiveInfinity(same)) return (other, 1f);
        var longer = other - same;
        if (longer >= band) return (same, 0f);
        if (longer <= -band) return (other, 1f);
        var share = .5f - .5f * longer / band;
        return (same + share * longer - band * share * (1f - share), share);
    }

    /// <summary>How much longer one way round a wheel may be than the other for the two to be rounded into each other. An end within the
    /// wheel's radius gives the two only its weight, as the rest is a half turn whichever way; so the rounding has that weight too, and is gone
    /// when the end is at the centre.</summary>
    private static float Band(RopeRouteWorkspace workspace, int wheel, Vector3 terminalA, Vector3 terminalB) =>
        2f * workspace.Radii[wheel] * RoundedAngle * EndAt(terminalA, workspace.Points[wheel], workspace.Radii[wheel]).Weight *
        EndAt(terminalB, workspace.Points[wheel], workspace.Radii[wheel]).Weight;

    /// <summary>Goes back along the rope and gives each choice its share of the whole.</summary>
    private static void ShareOut(RopeRouteWorkspace workspace, int far)
    {
        Array.Clear(workspace.Carried, 0, At(far + 2, 0, 0));
        Array.Clear(workspace.Rounded, 0, far + 2);
        workspace.Carried[At(far + 1, 0, 0)] = 1f;
        for (var at = far + 1; at > 1; at--)
            for (var first = 0; first < 2; first++)
                for (var last = 0; last < 2; last++)
                {
                    var carried = workspace.Carried[At(at, first, last)];
                    var share = carried > 0f ? workspace.Shares[At(at, first, last)] : 0f;
                    workspace.Flows[2 * At(at, first, last)] = carried * (1f - share);
                    workspace.Flows[2 * At(at, first, last) + 1] = carried * share;
                    workspace.Carried[At(at - 1, 0, first)] += carried * (1f - share);
                    workspace.Carried[At(at - 1, 1, first)] += carried * share;
                    workspace.Rounded[at - 1] += carried * share * (1f - share);
                }
    }

    /// <summary>Takes one whole path with as large a share as possible out of what is left, and returns that share. As each path uses up what
    /// one choice still has, there are never more paths than choices.</summary>
    private static float NextPath(RopeRouteWorkspace workspace, int far)
    {
        var share = 1f;
        for (var (at, first, last) = (far + 1, 0, 0); at > 1; at--)
        {
            var flow = 2 * At(at, first, last);
            workspace.Over[at - 1] = workspace.Flows[flow + 1] > workspace.Flows[flow];
            var previous = workspace.Over[at - 1] ? 1 : 0;
            share = MathF.Min(share, workspace.Flows[flow + previous]);
            (first, last) = (previous, first);
        }
        for (var (at, first, last) = (far + 1, 0, 0); at > 1; at--)
        {
            var previous = workspace.Over[at - 1] ? 1 : 0;
            workspace.Flows[2 * At(at, first, last) + previous] -= share;
            (first, last) = (previous, first);
        }
        return share;
    }

    /// <summary>Lays the path on which each far-round wheel that <paramref name="over"/> marks turns the other way.</summary>
    private static void Take(RopeRouteWorkspace workspace, int count, int far, bool[] over, Vector3 terminalA, Vector3 terminalB)
    {
        (workspace.Points[0], workspace.Points[count + 1]) = (terminalA, terminalB);
        TakeMain(workspace, 1, count);
        var turned = false;
        for (var at = 1; at <= far; at++)
        {
            if (!over[at]) continue;
            turned = true;
            TurnBack(workspace, count, workspace.Far[at]);
        }
        if (turned) Settle(workspace, count, 1, count);
    }

    /// <summary>Takes what the rounding takes off the length off the arcs, and its slope off the slopes: it changes only with an end's weight.</summary>
    private static void TakeRoundingOff(RopeRouteWorkspace workspace, int count, int far, Vector3 terminalA, Vector3 terminalB)
    {
        for (var at = 1; at <= far; at++)
        {
            var (wheel, share) = (workspace.Far[at], workspace.Rounded[at]);
            var first = EndAt(terminalA, workspace.Points[wheel], workspace.Radii[wheel]);
            var last = EndAt(terminalB, workspace.Points[wheel], workspace.Radii[wheel]);
            var whole = 2f * workspace.Radii[wheel] * RoundedAngle * share;
            var fadingA = whole * last.Weight * first.Fade * first.Direction;
            var fadingB = whole * first.Weight * last.Fade * last.Direction;
            workspace.SumSlopes[0] -= fadingA;
            workspace.SumSlopes[count + 1] -= fadingB;
            workspace.SumSlopes[wheel] += fadingA + fadingB;
            workspace.SumSweeps[wheel - 1] -= whole * first.Weight * last.Weight / workspace.Radii[wheel];
        }
    }
}
