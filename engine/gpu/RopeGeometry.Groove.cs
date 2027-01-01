using System;
using System.Numerics;
using CuriousContraptions.Abstractions;

namespace CuriousContraptions.Gpu;

/// <summary>A neighbour of a wheel: where it is seen from the wheel's centre, and by how much its own radius brings the straight piece between
/// them nearer to the centre. That is 0 for an end, a wheel's radius if the rope turns the same way on it, and minus that if it crosses over.</summary>
internal readonly record struct RouteSide(Vector3 To, float Across);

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
        var (previous, next) = (new RouteSide(toPrevious, 0f), new RouteSide(toNext, 0f));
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
        return Slant(wheel, beside.Normal, previous, next, Turning(previous.To, next.To, beside)) is { Sweep: > 0f }
            ? Slide(beside, wheel, previous, next) : beside;
    }

    /// <summary>A way round a wheel in a plane that need not hold the neighbours: its length, up to a part that does not change with the
    /// plane, the angle over which the rope lies on the wheel, the turning between the neighbours, and how the length changes as the plane is
    /// turned about each direction in it.</summary>
    private readonly record struct RouteSlant(float Length, float Sweep, float Turning, Vector3 Slope);

    /// <summary>The way in the plane of a normal, or none where a neighbour is seen inside the circle on which the rope lies. An end nearer than
    /// the radius is taken on the surface, so only a plane that holds it counts.</summary>
    private static RouteSlant? Slant(RouteGuide wheel, Vector3 normal, RouteSide previous, RouteSide next, float turningBefore)
    {
        var radius = RadiusOf(wheel, normal);
        if (SeenFrom(previous, normal, radius) is not { } first || SeenFrom(next, normal, radius) is not { } last) return null;
        var turning = MathF.Atan2(Vector3.Dot(Vector3.Cross(first.Direction, last.Direction), normal), Vector3.Dot(first.Direction, last.Direction));
        turning += MathF.Tau * MathF.Round((turningBefore - turning) / MathF.Tau);
        var sweep = turning - first.Taken - last.Taken;
        var slope = radius * (last.Turned - first.Turned + first.Lifted + last.Lifted);
        if (wheel.Groove.Height > 0f)
        {
            // The longer circle: the whole rope that lies on it, and what the two tangent points do not make up for.
            var steepness = wheel.Radius / wheel.Groove.HalfWidth;
            var rising = 6f * wheel.Groove.Height * (1f - Askew(wheel, normal)) * steepness * steepness;
            slope -= (sweep + radius * (first.Uneven + last.Uneven)) * rising * Vector3.Dot(normal, wheel.Groove.Axle) *
                Vector3.Cross(normal, wheel.Groove.Axle);
        }
        return new(first.Straight + last.Straight + radius * sweep, sweep, turning, slope);
    }

    /// <summary>A neighbour seen in a plane through the wheel's centre. <see cref="Straight"/> is the straight piece to it, less what it takes
    /// off a wheel there; <see cref="Taken"/> the angle that the piece takes off the turning. The rest says how they change: the turning and the
    /// taken angle as the plane is turned, and the whole as the radius grows.</summary>
    private readonly record struct RouteView(Vector3 Direction, float Straight, float Taken, Vector3 Turned, Vector3 Lifted, float Uneven);

    private static RouteView? SeenFrom(RouteSide side, Vector3 normal, float radius)
    {
        var aside = Vector3.Dot(side.To, normal);
        var flat = side.To - aside * normal;
        var (distance, seen) = (side.To.Length(), flat.Length());
        var direction = Unit(flat);
        if (IsInner(side, radius))
            return MathF.Abs(aside) <= AtRest * radius ? new(direction, 0f, 0f, Vector3.Zero, Vector3.Zero, 0f) : null;
        var across = radius - side.Across;
        if (!(seen > MathF.Abs(across))) return null;
        var piece = MathF.Sqrt((distance - across) * (distance + across));
        var inPlane = MathF.Sqrt((seen - across) * (seen + across));
        var taken = MathF.Atan2(inPlane, across);
        // The neighbour is a wheel where Across is not 0; the piece takes the rest of the half turn off it, or as much if the rope crosses over.
        var there = MathF.Abs(side.Across) * (side.Across > 0f ? MathF.PI - MathF.Atan2(piece, across) : MathF.Atan2(piece, across));
        return new(direction, piece - there, taken, aside / seen * direction,
            across * aside / (seen * inPlane) * Vector3.Cross(normal, direction), 1f / inPlane - 1f / piece);
    }

    private static bool IsInner(RouteSide side, float radius) => side.Across == 0f && side.To.LengthSquared() <= radius * radius * (1f + 1e-5f);

    /// <summary>Turns the plane from where the rope lay to where its way is shortest, and never over a way that is longer. If the plane leaves
    /// the groove, the rope lies beside it from then on.</summary>
    private static RouteGuideState Slide(RouteGuideState kept, RouteGuide wheel, RouteSide previous, RouteSide next)
    {
        var normal = Admitted(wheel, kept.Normal, previous, next);
        if (Slant(wheel, normal, previous, next, Turning(previous.To, next.To, kept with { Normal = normal })) is not { Sweep: > 0f } here)
            return FollowPlane(kept, previous.To, next.To);
        for (var step = 0; step < SlideSteps; step++)
        {
            var radius = RadiusOf(wheel, normal);
            var (first, second) = Free(normal, previous, next, radius);
            var turn = Downhill(wheel, normal, previous, next, here, first, second);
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
            var beside = FollowPlane(Turned(kept, normal, here.Turning, previous.To, next.To), previous.To, next.To);
            if (Slant(wheel, beside.Normal, previous, next, Turning(previous.To, next.To, beside)) is not { } way || way.Length > here.Length)
                beside = SlidOver(kept, normal, previous.To, next.To);
            if (!LiesInGroove(wheel, beside.Normal)) return beside;
        }
        return Turned(kept, normal, here.Turning, previous.To, next.To);
    }

    /// <summary>The rope once it has gone over a flank. Beside the groove nothing holds it from sliding on to the nearer way round, in the plane
    /// of its neighbours, and there it may come off the wheel.</summary>
    private static RouteGuideState SlidOver(RouteGuideState kept, Vector3 normal, Vector3 toPrevious, Vector3 toNext)
    {
        var cross = Vector3.Cross(Unit(toPrevious), Unit(toNext));
        var sine = cross.Length();
        return kept with { Normal = sine < OneLine ? normal : cross / sine, Way = RopeWay.Near };
    }

    private static RouteGuideState Turned(RouteGuideState kept, Vector3 normal, float turning, Vector3 toPrevious, Vector3 toNext) =>
        LegsAreTogether(toPrevious, toNext) ? kept with { Normal = normal }
            : kept with { Normal = normal, Way = turning <= MathF.PI ? RopeWay.Near : RopeWay.Far };

    /// <summary>The turn to where the slope ends if the length is bowl-shaped here, else a longest step down the slope.</summary>
    private static Vector3 Downhill(RouteGuide wheel, Vector3 normal, RouteSide previous, RouteSide next, RouteSlant here, Vector3 first, Vector3 second)
    {
        const float probe = 1e-3f;
        var (down1, down2) = (-Vector3.Dot(here.Slope, first), -Vector3.Dot(here.Slope, second));
        var slope = new Vector2(down1, down2);
        if (!(slope.LengthSquared() > 1e-14f)) return Vector3.Zero;
        var steepest = LongestStep / slope.Length() * (down1 * first + down2 * second);
        Vector3? Bent(Vector3 about)
        {
            if (about == Vector3.Zero) return Vector3.Zero;
            var (up, down) = (Unit(normal + probe * Vector3.Cross(about, normal)), Unit(normal - probe * Vector3.Cross(about, normal)));
            return Slant(wheel, up, previous, next, here.Turning) is { } above && Slant(wheel, down, previous, next, here.Turning) is { } below
                ? (above.Slope - below.Slope) / (2f * probe) : null;
        }
        if (Bent(first) is not { } byFirst || Bent(second) is not { } bySecond) return steepest;
        var (c11, c12) = (Vector3.Dot(byFirst, first), .5f * (Vector3.Dot(byFirst, second) + Vector3.Dot(bySecond, first)));
        if (second == Vector3.Zero) return c11 > 0f ? down1 / c11 * first : steepest;
        var c22 = Vector3.Dot(bySecond, second);
        var bowl = c11 * c22 - c12 * c12;
        if (!(bowl > 0f) || !(c11 > 0f)) return steepest;
        return (down1 * c22 - down2 * c12) / bowl * first + (down2 * c11 - down1 * c12) / bowl * second;
    }

    /// <summary>The directions about which the plane can turn. It holds an end that is nearer than the radius, so then it turns only about that
    /// end, and not at all between two of them.</summary>
    private static (Vector3 First, Vector3 Second) Free(Vector3 normal, RouteSide previous, RouteSide next, float radius)
    {
        var (holdsPrevious, holdsNext) = (IsInner(previous, radius), IsInner(next, radius));
        if (holdsPrevious && holdsNext) return (Vector3.Zero, Vector3.Zero);
        if (holdsPrevious || holdsNext) return (Unit(holdsPrevious ? previous.To : next.To), Vector3.Zero);
        var first = Unit(Vector3.Cross(normal, MathF.Abs(normal.X) < .8f ? Vector3.UnitX : Vector3.UnitY));
        return (first, Vector3.Cross(normal, first));
    }

    /// <summary>The plane nearest to this one in which both neighbours are seen outside the circle on which the rope lies.</summary>
    private static Vector3 Admitted(RouteGuide wheel, Vector3 normal, RouteSide previous, RouteSide next)
    {
        for (var pass = 0; pass < 4; pass++)
        {
            normal = Towards(normal, previous, RadiusOf(wheel, normal));
            normal = Towards(normal, next, RadiusOf(wheel, normal));
        }
        return normal;
    }

    private static Vector3 Towards(Vector3 normal, RouteSide side, float radius)
    {
        var direction = Unit(side.To);
        var across = radius - side.Across;
        var most = IsInner(side, radius) ? 0f : .99f * MathF.Sqrt(MathF.Max(0f, 1f - across * across / side.To.LengthSquared()));
        var aside = Vector3.Dot(normal, direction);
        return MathF.Abs(aside) <= most ? normal : Unit(normal - (aside - MathF.CopySign(most, aside)) * direction);
    }

    /// <summary>The point of the path before or after a wheel, as the wheel sees it.</summary>
    private static RouteSide Side(RopeRouteWorkspace workspace, int neighbour, int wheel) =>
        new(workspace.Points[neighbour] - workspace.Points[wheel],
            Sign(workspace, Math.Min(neighbour, wheel), Math.Max(neighbour, wheel)) * workspace.Radii[neighbour]);

    private static RouteGuideState Follow(RopeRouteWorkspace workspace, int before, int wheel, int after) =>
        Follow(workspace.Kept[wheel - 1], workspace.Wheels[wheel - 1], Side(workspace, before, wheel), Side(workspace, after, wheel));

    /// <summary>How far a rope in the groove turns from one neighbour to the other, so that the arc is what the two straight pieces leave of it
    /// if they take off what they would in a plane that holds both (<see cref="Tangent"/>).</summary>
    private static float TurningInGroove(RouteSide previous, RouteSide next, float radius, RouteGuideState state)
    {
        var (first, last) = (Flat(previous.To, state.Normal), Flat(next.To, state.Normal));
        var inPlane = Turning(previous.To, next.To, state);
        var turning = MathF.Atan2(Vector3.Dot(Vector3.Cross(first, last), state.Normal), Vector3.Dot(first, last));
        turning += MathF.Tau * MathF.Round((inPlane - turning) / MathF.Tau);
        return turning - TakenAskew(previous, state.Normal, radius) - TakenAskew(next, state.Normal, radius);
    }

    /// <summary>How much more a straight piece takes off the turning than it would if the plane held the neighbour; it is never above 0 for a
    /// piece that runs along the wheel, as the neighbour is seen nearer in the plane than it is.</summary>
    private static float TakenAskew(RouteSide side, Vector3 normal, float radius)
    {
        var (distance, seen) = (side.To.Length(), Flat(side.To, normal).Length());
        if (distance - seen <= 1e-7f * distance) return 0f;
        var across = radius - side.Across;
        return TakenAt(seen, across) - TakenAt(distance, across);
    }

    private static float TakenAt(float distance, float across) =>
        MathF.Atan2(MathF.Sqrt(MathF.Max(0f, (distance - across) * (distance + across))), across);

    /// <summary>How <see cref="TakenAskew"/> changes with the neighbour's place.</summary>
    private static Vector3 TakenAskewBy(RouteSide side, Vector3 normal, float radius)
    {
        var flat = Flat(side.To, normal);
        var (distance, seen) = (side.To.Length(), flat.Length());
        var across = radius - side.Across;
        var (piece, inPlane) = ((distance - across) * (distance + across), (seen - across) * (seen + across));
        if (!(inPlane > 0f) || distance - seen <= 1e-7f * distance) return Vector3.Zero;
        return across / (seen * seen * MathF.Sqrt(inPlane)) * flat - across / (distance * distance * MathF.Sqrt(piece)) * side.To;
    }
}
