using System;
using System.Numerics;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>A neighbour of a wheel: where it is seen from the wheel's centre, and by how much its own radius brings the straight piece between
/// them nearer to the centre. That is 0 for an end, a wheel's radius if the rope turns the same way on it, and minus that if it crosses over.
/// <see cref="Distance"/> is how far the neighbour itself is from the centre; for an end nearer than the radius, <see cref="To"/> may be the
/// point of the surface in its direction.</summary>
internal readonly record struct RouteSide(Vector3 To, float Across, float Distance);

/// <summary>The groove of a wheel (docs/design/constraints-drives-and-transmissions.md, rope over guides). A rope whose plane stands askew to
/// the wheel rides up on the groove's flanks, so the circle on which it lies is larger the more askew it is. A tight rope takes the shortest
/// way, and so slides back into the groove. Where the sideways pull is stronger than the flanks, it goes over them, and beside the groove the
/// wheel is as large one way as the other: there the rope lies in the plane through the centre and its two neighbours.</summary>
public static partial class RopeGeometry
{
    /// <summary>The turn of the plane, in radians, below which it has come to rest: 4 µm at the rim of a .4 m wheel.</summary>
    private const float AtRest = 1e-5f;

    /// <summary>The farthest that the plane is turned in one step, in radians, so that it does not step across a groove.</summary>
    private const float LongestStep = .05f;

    private const int SlideSteps = 48;

    /// <summary>How much of the circle's square the askew tangent is rounded by near it (<see cref="TakenAt"/>). It keeps that part of the pull
    /// below 1 / (2√m·(1 + m)) = 1.44 times the tension.</summary>
    private const float Rounding = .1f;

    /// <summary>How far up the flank the rope rides, from 0 in the groove to 1 over the flank, by its plane's normal.</summary>
    private static float Askew(RouteGuide wheel, Vector3 normal) =>
        MathF.Min(1f, Vector3.Cross(normal, wheel.Groove.Axle).Length() * wheel.Radius / wheel.Groove.HalfWidth);

    private static bool LiesInGroove(RouteGuide wheel, Vector3 normal) => wheel.Groove.Height > 0f && Askew(wheel, normal) < 1f;

    /// <summary>The radius at which the rope lies on a wheel in the plane of this normal.</summary>
    private static float RadiusOf(RouteGuide wheel, Vector3 normal)
    {
        if (!(wheel.Groove.Height > 0f)) return wheel.Radius;
        var askew = Askew(wheel, normal);
        return wheel.Radius + wheel.Groove.Height * askew * askew * (3f - 2f * askew);
    }

    /// <summary>The rope as it is laid at the start: in the groove if it stays there, else as it is.</summary>
    private static RouteGuideState LaidInGroove(RouteGuideState laid, RouteGuide wheel, Vector3 toPrevious, Vector3 toNext)
    {
        if (!(wheel.Groove.Height > 0f)) return laid;
        var (previous, next) = (new RouteSide(toPrevious, 0f, toPrevious.Length()), new RouteSide(toNext, 0f, toNext.Length()));
        var along = laid with { Normal = Vector3.Dot(laid.Normal, wheel.Groove.Axle) < 0f ? -wheel.Groove.Axle : wheel.Groove.Axle };
        if (Slant(wheel, along.Normal, previous, next, 0f) is not { Sweep: > 0f }) return laid;
        var slid = Slide(along, wheel, previous, next);
        return LiesInGroove(wheel, slid.Normal) ? slid : laid;
    }

    /// <summary>What a wheel's state becomes when its neighbours have moved. A rope in the groove slides to the shortest way near to where it
    /// was; one beside it lies in the plane of its neighbours, and slides into the groove where that plane comes to it. A rope that runs clear
    /// of the wheel has no flank to slide on.</summary>
    private static RouteGuideState Follow(RouteGuideState kept, RouteGuide wheel, RouteSide previous, RouteSide next)
    {
        if (kept.RopeLiesOn && LiesInGroove(wheel, kept.Normal)) return Slide(kept, wheel, previous, next);
        var beside = FollowPlane(kept, previous.To, next.To);
        if (!LiesInGroove(wheel, beside.Normal)) return beside;
        return Slant(wheel, beside.Normal, previous, next, Turning(wheel, previous.To, next.To, beside)) is { Sweep: > 0f }
            ? Slide(beside, wheel, previous, next) : beside;
    }

    /// <summary>A way round a wheel in a plane that need not hold the neighbours: its length, up to a part that does not change with the
    /// plane, the angle over which the rope lies on the wheel, the turning between the neighbours, and how the length changes as the plane is
    /// turned about each direction in it. <see cref="Whole"/> is the length before the half turn that an end nearer than the radius mixes
    /// in.</summary>
    private readonly record struct RouteSlant(float Length, float Whole, float Sweep, float Turning, Vector3 Slope);

    /// <summary>The way in the plane of a normal, or none where the plane stands across a neighbour's direction and so does not say how far the
    /// rope turns.</summary>
    private static RouteSlant? Slant(RouteGuide wheel, Vector3 normal, RouteSide previous, RouteSide next, float turningBefore)
    {
        var radius = RadiusOf(wheel, normal);
        if (SeenFrom(previous, normal, radius) is not { } first || SeenFrom(next, normal, radius) is not { } last) return null;
        var turning = MathF.Atan2(Vector3.Dot(Vector3.Cross(first.Direction, last.Direction), normal), Vector3.Dot(first.Direction, last.Direction));
        turning += MathF.Tau * MathF.Round((turningBefore - turning) / MathF.Tau);
        // What the plane changes has the share of the two ends' weights; the rest is a half turn whatever the plane.
        var (whole, taken, share) = (turning - first.Askew - last.Askew, first.Taken + last.Taken, first.Share * last.Share);
        var sweep = share * whole + (1f - share) * MathF.PI - taken;
        var slope = radius * share * (last.Turned - first.Turned + first.Lifted + last.Lifted);
        if (wheel.Groove.Height > 0f)
        {
            // The longer circle: the whole rope that lies on it, what the askew pieces do not make up for, and the change of the two weights.
            var steepness = wheel.Radius / wheel.Groove.HalfWidth;
            var rising = 6f * wheel.Groove.Height * (1f - Askew(wheel, normal)) * steepness * steepness;
            var fading = first.Fading * last.Share + first.Share * last.Fading;
            slope -= (sweep + radius * (share * (first.Uneven + last.Uneven) + fading * (whole - MathF.PI))) * rising *
                Vector3.Dot(normal, wheel.Groove.Axle) * Vector3.Cross(normal, wheel.Groove.Axle);
        }
        var straight = first.Straight + last.Straight;
        return new(straight + radius * sweep, straight + radius * (whole - taken), sweep, turning, slope);
    }

    /// <summary>A neighbour seen in a plane through the wheel's centre. <see cref="Straight"/> is the straight piece to it, less what it takes
    /// off a wheel there; <see cref="Taken"/> the angle that the piece takes off the turning, and <see cref="Askew"/> how much more it takes
    /// because the plane does not hold the neighbour (<see cref="TakenAskew"/>). <see cref="Share"/> is an end's weight. The rest says how they
    /// change: the turning and the angle taken askew as the plane is turned, and that angle and the weight as the radius grows.</summary>
    private readonly record struct RouteView(Vector3 Direction, float Straight, float Taken, float Askew, Vector3 Turned, Vector3 Lifted,
        float Uneven, float Share, float Fading);

    private static RouteView? SeenFrom(RouteSide side, Vector3 normal, float radius)
    {
        var to = Outside(side, radius);
        var aside = Vector3.Dot(to, normal);
        var flat = to - aside * normal;
        var (distance, seen) = (to.Length(), flat.Length());
        var across = radius - side.Across;
        var inner = IsInner(side, radius);
        if (!(seen > OneLine * distance) || (!inner && !(distance > MathF.Abs(across)))) return null;
        var direction = flat / seen;
        var piece = inner ? 0f : MathF.Sqrt((distance - across) * (distance + across));
        var taken = MathF.Atan2(piece, across);
        // The neighbour is a wheel where Across is not 0; the piece takes the rest of the half turn off it, or as much if the rope crosses over.
        var there = MathF.Abs(side.Across) * (side.Across > 0f ? MathF.PI - taken : taken);
        var (at, full) = (TakenAt(seen, across), TakenAt(distance, across));
        var (share, fading) = inner ? (WeightAt(side.Distance / radius), -FadeAt(side.Distance / radius) * side.Distance / (radius * radius)) : (1f, 0f);
        return new(direction, piece - there, taken, TakenAskew(side, normal, radius), aside / seen * direction,
            at.ByDistance * aside * Vector3.Cross(normal, direction), inner ? 0f : full.ByAcross - at.ByAcross, share, fading);
    }

    private static bool IsInner(RouteSide side, float radius) => side.Across == 0f && side.Distance <= radius * (1f + 5e-6f);

    /// <summary>Where a neighbour is taken to be: an end nearer than the radius at the point of the surface in its direction.</summary>
    private static Vector3 Outside(RouteSide side, float radius) => IsInner(side, radius) ? radius * Unit(side.To) : side.To;

    /// <summary>Turns the plane from where the rope lay to where its way is shortest, and never over a way that is longer. If the plane leaves
    /// the groove, the rope lies beside it from then on.</summary>
    private static RouteGuideState Slide(RouteGuideState kept, RouteGuide wheel, RouteSide previous, RouteSide next)
    {
        var normal = kept.Normal;
        if (Slant(wheel, normal, previous, next, Turning(wheel, previous.To, next.To, kept)) is not { Sweep: > 0f } here)
            return FollowPlane(kept, previous.To, next.To);
        for (var step = 0; step < SlideSteps; step++)
        {
            var turn = Downhill(wheel, normal, previous, next, here);
            var size = turn.Length();
            if (!(size > AtRest)) break;
            if (size > LongestStep) turn *= LongestStep / size;
            var moved = false;
            for (var half = 0; half < 12 && turn.Length() > AtRest; half++, turn *= .5f)
            {
                var turned = Unit(normal + Vector3.Cross(turn, normal));
                if (Slant(wheel, turned, previous, next, here.Turning) is not { } there || there.Length > here.Length) continue;
                (normal, here, moved) = (turned, there, true);
                break;
            }
            if (!moved) break;
            if (!(here.Sweep > 0f)) return FollowPlane(kept, previous.To, next.To);
            if (LiesInGroove(wheel, normal)) continue;
            var beside = FollowPlane(Turned(kept, normal, here.Turning), previous.To, next.To);
            if (Slant(wheel, beside.Normal, previous, next, Turning(wheel, previous.To, next.To, beside)) is not { } way || way.Length > here.Length)
                beside = SlidOver(kept, normal, previous.To, next.To);
            if (!LiesInGroove(wheel, beside.Normal)) return beside;
        }
        return Turned(kept, normal, here.Turning);
    }

    /// <summary>The turn to where the slope ends if the length is bowl-shaped here, else a longest step down the slope.</summary>
    private static Vector3 Downhill(RouteGuide wheel, Vector3 normal, RouteSide previous, RouteSide next, RouteSlant here)
    {
        const float probe = 1e-3f;
        var first = Unit(Vector3.Cross(normal, MathF.Abs(normal.X) < .8f ? Vector3.UnitX : Vector3.UnitY));
        var second = Vector3.Cross(normal, first);
        var (down1, down2) = (-Vector3.Dot(here.Slope, first), -Vector3.Dot(here.Slope, second));
        var slope = new Vector2(down1, down2);
        if (!(slope.LengthSquared() > 1e-14f)) return Vector3.Zero;
        var steepest = LongestStep / slope.Length() * (down1 * first + down2 * second);
        Vector3? Bent(Vector3 about)
        {
            var (up, down) = (Unit(normal + probe * Vector3.Cross(about, normal)), Unit(normal - probe * Vector3.Cross(about, normal)));
            return Slant(wheel, up, previous, next, here.Turning) is { } above && Slant(wheel, down, previous, next, here.Turning) is { } below
                ? (above.Slope - below.Slope) / (2f * probe) : null;
        }
        if (Bent(first) is not { } byFirst || Bent(second) is not { } bySecond) return steepest;
        var (c11, c12) = (Vector3.Dot(byFirst, first), .5f * (Vector3.Dot(byFirst, second) + Vector3.Dot(bySecond, first)));
        var c22 = Vector3.Dot(bySecond, second);
        var bowl = c11 * c22 - c12 * c12;
        if (!(bowl > 0f) || !(c11 > 0f)) return steepest;
        return (down1 * c22 - down2 * c12) / bowl * first + (down2 * c11 - down1 * c12) / bowl * second;
    }

    /// <summary>The point of the path before or after a wheel, as the wheel sees it.</summary>
    private static RouteSide Side(RopeRouteWorkspace workspace, int neighbour, int wheel)
    {
        var centre = workspace.Points[wheel];
        var to = workspace.Points[neighbour] - centre;
        // Only an end has no radius; A comes before every wheel, and B after.
        if (workspace.Radii[neighbour] == 0f)
            return new(to, 0f, Vector3.Distance(neighbour < wheel ? workspace.TerminalA : workspace.TerminalB, centre));
        return new(to, Sign(workspace, Math.Min(neighbour, wheel), Math.Max(neighbour, wheel)) * workspace.Radii[neighbour], to.Length());
    }

    private static RouteGuideState Follow(RopeRouteWorkspace workspace, int before, int wheel, int after) =>
        Follow(workspace.Kept[wheel - 1], workspace.Wheels[wheel - 1], Side(workspace, before, wheel), Side(workspace, after, wheel));

    /// <summary>How far a rope in the groove turns from one neighbour to the other, so that the arc is what the two straight pieces leave of it
    /// if they take off what they would in a plane that holds both (<see cref="Tangent"/>).</summary>
    private static float TurningInGroove(RouteSide previous, RouteSide next, float radius, RouteGuideState state) =>
        TurningInPlane(previous.To, next.To, state) - TakenAskew(previous, state.Normal, radius) - TakenAskew(next, state.Normal, radius);

    /// <summary>How far a rope turns from one neighbour to the other in its own plane. In a groove the plane need not hold the neighbours, so
    /// the angle between them in space does not say it. The angle in the plane leaves the full turns open. The way says them: near is a half
    /// turn at most, and far more than that; each goes on for 60 degrees past the half turn, and up to 120 degrees past the direction in which
    /// the neighbours meet (<see cref="KeptWay"/>), so that the turning never jumps where the way changes.</summary>
    private static float TurningInPlane(Vector3 toPrevious, Vector3 toNext, RouteGuideState state)
    {
        var (first, last) = (Flat(toPrevious, state.Normal), Flat(toNext, state.Normal));
        var turning = MathF.Atan2(Vector3.Dot(Vector3.Cross(first, last), state.Normal), Vector3.Dot(first, last));
        var middle = state.Way switch
        {
            RopeWay.Near => MathF.PI / 3f,
            RopeWay.Far => 5f * MathF.PI / 3f,
            _ => throw new ArgumentOutOfRangeException(nameof(state), state.Way, "Unknown rope way.")
        };
        return turning + MathF.Tau * MathF.Round((middle - turning) / MathF.Tau);
    }

    /// <summary>How far the rope turns on a wheel from one neighbour to the other: in the groove in its own plane, beside it in theirs.</summary>
    private static float Turning(RouteGuide wheel, Vector3 toPrevious, Vector3 toNext, RouteGuideState state) =>
        LiesInGroove(wheel, state.Normal) ? TurningInPlane(toPrevious, toNext, state) : Turning(toPrevious, toNext, state);

    /// <summary><see cref="LegsAreTogether(Vector3, Vector3)"/> as the rope on this wheel sees the legs: in the groove in its own plane.</summary>
    private static bool LegsAreTogether(RouteGuide wheel, Vector3 toPrevious, Vector3 toNext, RouteGuideState state) =>
        LiesInGroove(wheel, state.Normal) ? LegsAreTogether(Flat(toPrevious, state.Normal), Flat(toNext, state.Normal))
            : LegsAreTogether(toPrevious, toNext);

    /// <summary>How much more a straight piece takes off the turning than it would if the plane held the neighbour; it is never above 0 for a
    /// piece that runs along the wheel, as the neighbour is seen nearer in the plane than it is.</summary>
    private static float TakenAskew(RouteSide side, Vector3 normal, float radius)
    {
        var to = Outside(side, radius);
        var (distance, seen) = (to.Length(), Flat(to, normal).Length());
        if (distance - seen <= 1e-7f * distance) return 0f;
        var across = radius - side.Across;
        return TakenAt(seen, across).Angle - TakenAt(distance, across).Angle;
    }

    /// <summary>The angle that a tangent takes off from a point at a distance, atan2(u, c) with u² = d² − c², and how it changes with the
    /// distance and with c. Near the circle that angle changes without limit, and a load drawn up to the rim would be pulled as hard. So u² is
    /// rounded there, (x + √(x² + 4m²)) / 2 for x = d² − c² and m = <see cref="Rounding"/> · c²: for a point one and a half radii out it is
    /// the tangent's to within a hundredth, and it has a value inside the circle too.</summary>
    private static (float Angle, float ByDistance, float ByAcross) TakenAt(float distance, float across)
    {
        var square = across * across;
        var (outside, least) = ((distance - across) * (distance + across), Rounding * square);
        var root = MathF.Sqrt(outside * outside + 4f * least * least);
        // The same value either way; the second form does not lose it between two nearly equal numbers.
        var rounded = outside >= 0f ? .5f * (outside + root) : 2f * least * least / (root - outside);
        var piece = MathF.Sqrt(rounded);
        var turned = rounded + square;
        return (MathF.Atan2(piece, across), across * piece * distance / (turned * root),
            -piece / turned * (1f + square * (1f - 2f * Rounding * least / rounded) / root));
    }

    /// <summary>How <see cref="TakenAskew"/> changes with the neighbour's place, for an end nearer than the radius with its point of the
    /// surface.</summary>
    private static Vector3 TakenAskewBy(RouteSide side, Vector3 normal, float radius)
    {
        var to = Outside(side, radius);
        var flat = Flat(to, normal);
        var (distance, seen) = (to.Length(), flat.Length());
        if (!(seen > 0f) || distance - seen <= 1e-7f * distance) return Vector3.Zero;
        var across = radius - side.Across;
        return TakenAt(seen, across).ByDistance / seen * flat - TakenAt(distance, across).ByDistance / distance * to;
    }
}
