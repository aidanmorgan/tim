using System;
using System.Numerics;

namespace CuriousContraptions.Gpu;

/// <summary>The way that a rope takes round a wheel from the direction of its previous neighbour to that of its next: near is over the
/// angle between the two, at most a half turn, and far is round the rest of the full turn.</summary>
public enum RopeWay : uint { Near = 1, Far = 2 }

/// <summary>Whether a rope turns the same way on a wheel and on the next one, or crosses over between them.</summary>
public enum RopeTurn : uint { Same = 1, Opposite = 2 }

/// <summary>Whether a rope lies on a wheel or runs past it.</summary>
public enum RopeTouch : uint { On = 1, Off = 2 }

/// <summary>What a rope keeps of a wheel while the machine runs. A wheel's neighbours are the nearest points before and after it that the rope
/// runs between: an end, or a wheel that it lies on. <see cref="Normal"/> is the unit axis about which the rope turns from the previous
/// neighbour to the next, <see cref="Turn"/> compares that turning with the next wheel's. On the last wheel it is Same.</summary>
public readonly record struct RouteGuideState(Vector3 Normal, RopeWay Way, RopeTurn Turn, RopeTouch Touch)
{
    public bool RopeLiesOn => Touch == RopeTouch.On;

    /// <summary>Whether the rope lies on the wheel and goes the far way round it.</summary>
    internal bool GoesFarRound => Touch == RopeTouch.On && Way == RopeWay.Far;
}

/// <summary>Caller-owned demand-grown route scratch. A result's memory remains valid until this workspace is reused.</summary>
public sealed class RopeRouteWorkspace
{
    /// <summary>What the route that was evaluated last keeps of its wheels, one state for each.</summary>
    public ReadOnlyMemory<RouteGuideState> States { get; internal set; }

    // One place for each point of a route: the end A, the wheels in their order, the end B.
    // While a path is measured, the place of an end within a wheel's radius is a point of the surface; the terminal is the end itself.
    internal Vector3 TerminalA, TerminalB;
    internal Vector3[] Points = [], Normals = [], Slopes = [], TotalSlopes = [], ByPrevious = [], ByNext = [];
    internal float[] Radii = [], TakenIn = [], TakenOut = [], Turning = [], Pieces = [];
    internal int[] Next = [];
    // The wheels in their order, and as the rope lies on them: with the radius at which it does.
    internal RouteGuide[] Wheels = [], AsLaid = [];
    // The results: one place for each wheel, and one leg more.
    internal float[] Legs = [], Sweeps = [];
    internal Vector3[] Pulls = [];
    internal RouteGuideArc[] Arcs = [];
    internal RouteGuideState[] Laid = [], Kept = [], Main = [];
    // The pass over the wheels on which the rope has the choice: these wheels, for each the choice on the path that is laid and on the one
    // with the largest share, and what is rounded off there. For each choice at two neighbours: the span between them, the length up to the
    // second, the share of the other choice at the wheel before, and what of the whole goes through, in all and by that choice.
    internal int[] Far = [];
    internal bool[] Over = [], Largest = [];
    internal float[] Rounded = [], Reached = [], Shares = [], Carried = [], Flows = [];
    internal RouteSpan[] Spans = [];
    internal Vector3[] SumSlopes = [];
    internal float[] SumLegs = [], SumSweeps = [];
    // The drawing of a loose rope, one place for each leg: where the tight rope has it, where the rope has it once it rests on the wheels
    // that it reaches, and how strongly it is bent.
    internal RopeLay[] TightLays = [], RestingLays = [];
    internal float[] Bends = [];
    private RouteGuide[] _guides = [];

    public Span<RouteGuide> PrepareGuides(int count)
    {
        Ensure(count);
        return _guides.AsSpan(0, count);
    }

    internal void Ensure(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count > Array.MaxLength - 2) throw new WorkshopStorageException("Rope route scratch is not representable.");
        if (Points.Length >= count + 2) return;
        var capacity = (int)Math.Min(Array.MaxLength, Math.Max(6L, 2L * (count + 2)));
        Points = new Vector3[capacity]; Normals = new Vector3[capacity]; Slopes = new Vector3[capacity];
        TotalSlopes = new Vector3[capacity]; Pulls = new Vector3[capacity];
        Radii = new float[capacity]; TakenIn = new float[capacity]; TakenOut = new float[capacity];
        ByPrevious = new Vector3[capacity]; ByNext = new Vector3[capacity];
        Wheels = new RouteGuide[capacity]; AsLaid = new RouteGuide[capacity];
        Turning = new float[capacity]; Pieces = new float[capacity];
        Legs = new float[capacity]; Sweeps = new float[capacity];
        Next = new int[capacity];
        Arcs = new RouteGuideArc[capacity];
        Laid = new RouteGuideState[capacity]; Kept = new RouteGuideState[capacity]; Main = new RouteGuideState[capacity];
        Array.Resize(ref _guides, capacity);
    }

    internal void EnsureLays(int legs)
    {
        if (Bends.Length >= legs) return;
        TightLays = new RopeLay[legs]; RestingLays = new RopeLay[legs]; Bends = new float[legs];
    }

    internal void EnsurePass(int points)
    {
        if (SumSlopes.Length >= points) return;
        SumSlopes = new Vector3[points]; SumLegs = new float[points]; SumSweeps = new float[points];
        Far = new int[points]; Over = new bool[points]; Largest = new bool[points]; Rounded = new float[points];
        var choices = checked(4 * points);
        Spans = new RouteSpan[choices];
        Reached = new float[choices]; Shares = new float[choices]; Carried = new float[choices]; Flows = new float[checked(2 * choices)];
    }
}

/// <summary>The law of a tight rope over wheels (docs/design/constraints-drives-and-transmissions.md, rope over guides). On each wheel the rope lies in a
/// plane through the wheel's centre: in a groove the one in which its way is shortest, and without a groove or beside it the one that holds its
/// two neighbours. A neighbour is an end or the centre of the next wheel that the rope lies on. While both ends lie outside the rope's circle
/// on the wheel, the pulls are the derivative of the length, so the rope adds no energy as long as the length does not jump. For an end inside
/// the circle that does not hold everywhere; the same section gives the limit (rope-end-before-the-hub).</summary>
public static partial class RopeGeometry
{
    /// <summary>The cosine of the angle between two legs, 120 degrees, up to which the way round is kept; beyond it the axis of turning is.</summary>
    private const float KeptWay = -.5f;

    /// <summary>The sine of the angle between two legs below which they lie on one line and give no plane; the last one is kept.</summary>
    private const float OneLine = 1e-5f;

    /// <summary>How the rope is laid when the machine starts. On a wheel next to an end that falls, it lies as it will once that end hangs
    /// straight down: over the top, or, if the other neighbour is so nearly above the wheel that the rope hangs down against it, down that
    /// side. Which way the wheel is turned does not count. On any other wheel it takes the near way if it touches the wheel there and its
    /// middle is on the mark's side; otherwise the far way, as on the lower wheel of a tackle. Two wheels turn the same way if their axes of
    /// turning agree. Every wheel is taken to be touched: <see cref="EvaluateRoute"/> finds those that are not.</summary>
    public static void Start(Vector3 terminalA, Vector3 terminalB, ReadOnlySpan<RouteGuide> guides, ReadOnlySpan<Vector3> marks,
        FallingEnds falling, Span<RouteGuideState> states)
    {
        if (marks.Length != guides.Length || states.Length < guides.Length)
            throw new ArgumentException("Every rope guide needs one mark and one state.");
        for (var i = 0; i < guides.Length; i++)
        {
            RequireGuide(guides[i]);
            var toPrevious = (i == 0 ? terminalA : guides[i - 1].Centre) - guides[i].Centre;
            var toNext = (i == guides.Length - 1 ? terminalB : guides[i + 1].Centre) - guides[i].Centre;
            var previousFalls = i == 0 && falling.First;
            var nextFalls = i == guides.Length - 1 && falling.Last;
            states[i] = LaidInGroove(previousFalls || nextFalls
                ? AsPlaced(Laid(guides[i], previousFalls ? Hanging(toPrevious) : toPrevious, nextFalls ? Hanging(toNext) : toNext, marks[i], true),
                    toPrevious, toNext)
                : Laid(guides[i], toPrevious, toNext, marks[i], false), guides[i], toPrevious, toNext);
        }
        for (var i = 0; i + 1 < guides.Length; i++)
            if (Vector3.Dot(states[i].Normal, states[i + 1].Normal) < 0f) states[i] = states[i] with { Turn = RopeTurn.Opposite };
    }

    /// <summary>Where a load will hang: under its own place, so far down in metres that the height of the machine does not count.</summary>
    private static Vector3 Hanging(Vector3 load) => load with { Y = -100f };

    /// <summary>The rope where its ends are placed, from how it lies when they hang. Neighbours on the same side of the wheel can only have
    /// come past each other, and the rope goes round the wheel the same way as before; neighbours on opposite sides can only have come
    /// into one line through the wheel, and it turns in the same direction as before.</summary>
    private static RouteGuideState AsPlaced(RouteGuideState hung, Vector3 toPrevious, Vector3 toNext)
    {
        var (u, v) = (Unit(toPrevious), Unit(toNext));
        var cross = Vector3.Cross(u, v);
        var sine = cross.Length();
        if (sine < OneLine) return hung with { Way = Vector3.Dot(u, v) < 0f ? RopeWay.Near : hung.Way };
        var sameSide = u.X * v.X + u.Z * v.Z > 0f;
        var near = sameSide ? hung.Way == RopeWay.Near : Vector3.Dot(cross, hung.Normal) >= 0f;
        return hung with { Normal = (near ? cross : -cross) / sine, Way = near ? RopeWay.Near : RopeWay.Far };
    }

    /// <summary>The rope between two neighbours. It takes the near way if it touches the wheel there, and where nothing hangs from it only if
    /// that is the mark's side too.</summary>
    private static RouteGuideState Laid(RouteGuide guide, Vector3 toPrevious, Vector3 toNext, Vector3 mark, bool hangs)
    {
        var (u, v) = (Unit(toPrevious), Unit(toNext));
        var axis = Axis(u, v, mark);
        var sine = Vector3.Cross(u, v).Length();
        if (sine < OneLine) return new(axis, Vector3.Dot(u, v) < 0f ? RopeWay.Near : RopeWay.Far, RopeTurn.Same, RopeTouch.On);
        var taken = MathF.Acos(MathF.Min(1f, guide.Radius / toPrevious.Length())) + MathF.Acos(MathF.Min(1f, guide.Radius / toNext.Length()));
        var touches = MathF.Atan2(sine, Vector3.Dot(u, v)) > taken;
        return touches && (hangs || Vector3.Dot(u + v, mark) > 0f)
            ? new(axis, RopeWay.Near, RopeTurn.Same, RopeTouch.On)
            : new(-axis, RopeWay.Far, RopeTurn.Same, RopeTouch.On);
    }

    /// <summary>The unit axis about which a rope turns the near way from the direction <paramref name="u"/> of a wheel's previous neighbour to
    /// the direction <paramref name="v"/> of its next. Where the two lie on one line they give no plane. The <paramref name="mark"/>, a
    /// direction from the centre to the side that the rope is on, then gives it, and where the mark lies on that line too, any plane does.</summary>
    private static Vector3 Axis(Vector3 u, Vector3 v, Vector3 mark)
    {
        var cross = Vector3.Cross(u, v);
        var sine = cross.Length();
        if (sine >= OneLine) return cross / sine;
        var normal = Unit(Vector3.Cross(u, mark));
        if (normal == Vector3.Zero) normal = Unit(Vector3.Cross(u, MathF.Abs(u.X) < .9f ? Vector3.UnitX : Vector3.UnitY));
        return normal == Vector3.Zero ? Vector3.UnitZ : normal;
    }

    /// <summary>The path of a rope as it is laid when the machine starts: <see cref="Start"/>, then <see cref="EvaluateRoute"/>.</summary>
    public static EvaluatedRopeRoute Lay(Vector3 terminalA, Vector3 terminalB, ReadOnlySpan<RouteGuide> guides, ReadOnlySpan<Vector3> marks,
        FallingEnds falling, RopeRouteWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        workspace.Ensure(guides.Length);
        Start(terminalA, terminalB, guides, marks, falling, workspace.Laid);
        return EvaluateRoute(terminalA, terminalB, guides, workspace.Laid.AsSpan(0, guides.Length), workspace);
    }

    /// <summary>What a wheel's state becomes when its neighbours have moved and the rope lies in their plane. Up to <see cref="KeptWay"/> between
    /// the legs the way is kept and the plane follows; beyond it the axis of turning is kept and says which way that is. So each decides where
    /// the other is settled. On the far way the axis is kept too, so that the rope can go a little more than the full turn round
    /// (<see cref="Turning(Vector3, Vector3, RouteGuideState)"/>).</summary>
    private static RouteGuideState FollowPlane(RouteGuideState kept, Vector3 toPrevious, Vector3 toNext)
    {
        var cross = Vector3.Cross(Unit(toPrevious), Unit(toNext));
        var sine = cross.Length();
        if (sine < OneLine) return kept;
        var axis = cross / sine;
        var agrees = Vector3.Dot(axis, kept.Normal) >= 0f;
        if (!LegsAreTogether(toPrevious, toNext))
            return kept with { Normal = agrees ? axis : -axis, Way = agrees ? RopeWay.Near : RopeWay.Far };
        return kept with { Normal = agrees || kept.Way == RopeWay.Near ? axis : -axis };
    }

    /// <summary>The rope once it has gone over a flank. Beside the groove nothing holds it from sliding on to the nearer way round, in the plane
    /// of its neighbours, and there it may come off the wheel.</summary>
    private static RouteGuideState SlidOver(RouteGuideState kept, Vector3 normal, Vector3 toPrevious, Vector3 toNext)
    {
        var cross = Vector3.Cross(Unit(toPrevious), Unit(toNext));
        var sine = cross.Length();
        return kept with { Normal = sine < OneLine ? normal : cross / sine, Way = RopeWay.Near };
    }

    /// <summary>The rope in the groove once its plane has turned. The way follows the turning in that plane.</summary>
    private static RouteGuideState Turned(RouteGuideState kept, Vector3 normal, float turning) =>
        kept with { Normal = normal, Way = turning <= MathF.PI ? RopeWay.Near : RopeWay.Far };

    private static bool LegsAreTogether(Vector3 toPrevious, Vector3 toNext) => Vector3.Dot(Unit(toPrevious), Unit(toNext)) >= KeptWay;

    private static bool LegsAreTogether(RopeRouteWorkspace workspace, int before, int wheel, int after) =>
        LegsAreTogether(workspace.Points[before] - workspace.Points[wheel], workspace.Points[after] - workspace.Points[wheel]);

    /// <summary>The path of a tight rope whose wheels were left in <paramref name="states"/>. The states that they have now are in the
    /// workspace.</summary>
    public static EvaluatedRopeRoute EvaluateRoute(Vector3 terminalA, Vector3 terminalB, ReadOnlySpan<RouteGuide> guides,
        ReadOnlySpan<RouteGuideState> states, RopeRouteWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        if (states.Length != guides.Length) throw new ArgumentException("Every rope guide needs one state.");
        var count = guides.Length;
        workspace.Ensure(count);
        if (count == 0) return Straight(terminalA, terminalB, workspace);

        (workspace.TerminalA, workspace.TerminalB) = (terminalA, terminalB);
        workspace.Points[0] = terminalA; workspace.Radii[0] = 0f;
        workspace.Points[count + 1] = terminalB; workspace.Radii[count + 1] = 0f;
        for (var i = 0; i < count; i++)
        {
            RequireGuide(guides[i]);
            workspace.Points[i + 1] = guides[i].Centre; workspace.Wheels[i] = guides[i];
            workspace.Radii[i + 1] = RadiusOf(guides[i], states[i].Normal);
        }
        states.CopyTo(workspace.Kept);
        Settle(workspace, count, 1, count);

        var total = MayTurnOver(workspace, count) ? MeasureEitherWay(workspace, count, terminalA, terminalB)
            : Measure(workspace, count, terminalA, terminalB);
        Place(workspace, count, terminalA, terminalB);
        for (var i = 0; i < count; i++) workspace.Pulls[i] = -workspace.TotalSlopes[i + 1];
        workspace.States = workspace.Kept.AsMemory(0, count);
        return new(-workspace.TotalSlopes[0], -workspace.TotalSlopes[count + 1], workspace.Pulls.AsMemory(0, count),
            workspace.Arcs.AsMemory(0, count), workspace.Legs.AsMemory(0, count + 1), total);
    }

    /// <summary>The length of the path as the wheels are kept now, with its slopes, legs and sweeps in the workspace.</summary>
    private static float Measure(RopeRouteWorkspace workspace, int count, Vector3 terminalA, Vector3 terminalB)
    {
        var (firstWheel, lastWheel) = (EndsAt(workspace, count, terminalA, 1, 1), EndsAt(workspace, count, terminalB, count, -1));
        var first = EndAt(terminalA, workspace.Points[firstWheel], workspace.Radii[firstWheel]);
        var last = EndAt(terminalB, workspace.Points[lastWheel], workspace.Radii[lastWheel]);
        workspace.Points[0] = first.Place;
        workspace.Points[count + 1] = last.Place;
        Array.Clear(workspace.TotalSlopes, 0, count + 2);
        Array.Clear(workspace.Legs, 0, count + 1);
        Array.Clear(workspace.Sweeps, 0, count);

        // An end nearer than the radius mixes the path from the surface with the path of a half turn; every other end has weight 1.
        var total = 0f;
        for (var a = first.Weight < 1f ? 0 : 1; a < (first.Weight > 0f ? 2 : 1); a++)
            for (var b = last.Weight < 1f ? 0 : 1; b < (last.Weight > 0f ? 2 : 1); b++)
            {
                var (weightA, weightB) = (a == 1 ? first.Weight : 1f - first.Weight, b == 1 ? last.Weight : 1f - last.Weight);
                var length = Mix(workspace, count, a == 0 ? firstWheel : 0, b == 0 ? lastWheel : 0, weightA * weightB);
                total += weightA * weightB * length;
                Blend(workspace, 0, firstWheel, first, (a == 1 ? 1f : -1f) * weightB * length);
                Blend(workspace, count + 1, lastWheel, last, (b == 1 ? 1f : -1f) * weightA * length);
                for (var i = 0; i < count + 2; i++) workspace.TotalSlopes[i] += weightA * weightB * workspace.Slopes[i];
            }
        return total;
    }

    /// <summary>The wheel that an end runs to: the nearest one along the rope that the rope lies on or that has the end within its radius. If
    /// there is none, the nearest one, which then has no say.</summary>
    private static int EndsAt(RopeRouteWorkspace workspace, int count, Vector3 end, int nearest, int step)
    {
        for (var wheel = nearest; wheel >= 1 && wheel <= count; wheel += step)
            if (workspace.Kept[wheel - 1].Touch == RopeTouch.On || Vector3.Distance(end, workspace.Points[wheel]) < workspace.Radii[wheel])
                return wheel;
        return nearest;
    }

    private static EvaluatedRopeRoute Straight(Vector3 terminalA, Vector3 terminalB, RopeRouteWorkspace workspace)
    {
        var delta = terminalB - terminalA;
        var distance = delta.Length();
        var direction = distance > 1e-6f ? delta / distance : Vector3.UnitY;
        workspace.Legs[0] = distance;
        workspace.States = ReadOnlyMemory<RouteGuideState>.Empty;
        return new(direction, -direction, ReadOnlyMemory<Vector3>.Empty, ReadOnlyMemory<RouteGuideArc>.Empty, workspace.Legs.AsMemory(0, 1),
            distance);
    }

    /// <summary>An end of the rope at its wheel. <see cref="Place"/> is the end itself, or for an end nearer than the radius the point of the
    /// surface in its direction. <see cref="Weight"/> is the share of the path from that point, <see cref="Fade"/> its change for each metre
    /// outwards, and <see cref="Reach"/> how far the point moves for each metre that the end moves round the centre.</summary>
    private readonly record struct RouteEnd(Vector3 Place, Vector3 Direction, float Weight, float Fade, float Reach);

    private static RouteEnd EndAt(Vector3 end, Vector3 centre, float radius)
    {
        var from = end - centre;
        var distance = from.Length();
        if (!(distance < radius)) return new(end, Vector3.Zero, 1f, 0f, 1f);
        var direction = Unit(from);
        var share = distance / radius;
        return new(centre + radius * (direction == Vector3.Zero ? Vector3.UnitY : direction), direction,
            WeightAt(share), FadeAt(share) / radius, direction == Vector3.Zero ? 0f : 1f / share);
    }

    /// <summary>The weight of an end at a part of the radius from the centre: 0 there, and 1 on the surface, where it ends level.</summary>
    private static float WeightAt(float share) => MathF.Min(1f, .5f * share * (3f - share * share));

    private static float FadeAt(float share) => MathF.Max(0f, 1.5f * (1f - share * share));

    /// <summary>Carries an inner end's slope from the surface point to the end and its wheel, and adds the slope of the end's weight.</summary>
    private static void Blend(RopeRouteWorkspace workspace, int end, int wheel, RouteEnd at, float fading)
    {
        if (!(at.Weight < 1f)) return;
        var full = workspace.Slopes[end];
        var through = at.Reach * (full - at.Direction * Vector3.Dot(full, at.Direction));
        workspace.Slopes[end] = through;
        workspace.Slopes[wheel] += full - through;
        workspace.TotalSlopes[end] += fading * at.Fade * at.Direction;
        workspace.TotalSlopes[wheel] -= fading * at.Fade * at.Direction;
    }

    /// <summary>One path: its length and, in the workspace, its slopes; its legs and sweeps are added with <paramref name="weight"/>. The two
    /// wheels that are named, or 0 for none, are held to a half turn.</summary>
    private static float Mix(RopeRouteWorkspace workspace, int count, int firstHalf, int lastHalf, float weight)
    {
        bool Held(int wheel) => wheel == firstHalf || wheel == lastHalf;
        var from = 0;
        for (var to = 1; to <= count + 1; to++)
        {
            if (to <= count && !Held(to) && workspace.Kept[to - 1].Touch == RopeTouch.Off) continue;
            workspace.Next[from] = to;
            (workspace.Pieces[from], workspace.TakenOut[from], workspace.TakenIn[to]) = Tangent(workspace, from, to, Sign(workspace, from, to));
            from = to;
        }

        Array.Clear(workspace.Slopes, 0, count + 2);
        var length = Leg(workspace, 0, weight);
        for (int before = 0, wheel = workspace.Next[0]; wheel <= count; (before, wheel) = (wheel, workspace.Next[wheel]))
        {
            Turn(workspace, before, wheel, workspace.Next[wheel], Held(wheel));
            length += Leg(workspace, wheel, weight) + Arc(workspace, before, wheel, weight);
        }
        return length;
    }

    /// <summary>Carries the states of the wheels <paramref name="from"/> to <paramref name="to"/> to where the points are now. Each follows the
    /// points that the rope really runs between. A wheel that the rope leaves drops out, the least touched first, and one that is in the rope's
    /// way is taken up, the most touched first; the states then follow the new neighbours. The bound stops a rope that would lie on a wheel and
    /// off it by turns.</summary>
    private static void Settle(RopeRouteWorkspace workspace, int count, int from, int to)
    {
        FollowPath(workspace, count, from, to);
        for (var changes = 4 * (count + 2); changes > 0 && Misplaced(workspace, count, from, to) is var wheel and > 0; changes--)
        {
            TakeUpOrLeave(workspace, count, wheel);
            FollowPath(workspace, count, from, to);
        }
    }

    /// <summary>The rope takes up a wheel or leaves it, so the wheels off the rope beside it get new neighbours. One whose old neighbours lay
    /// to the same side of it did not say on which side the rope runs past it, and its old axis would say so wrongly now. It takes the near
    /// way between its new neighbours, on the side on which the rope runs over them.</summary>
    private static void TakeUpOrLeave(RopeRouteWorkspace workspace, int count, int changing)
    {
        var (before, after) = (Before(workspace, changing), After(workspace, changing, count));
        ref var state = ref workspace.Kept[changing - 1];
        var leaves = state.Touch == RopeTouch.On;
        state = state with { Touch = leaves ? RopeTouch.Off : RopeTouch.On };
        for (var wheel = before + 1; wheel < after; wheel++)
        {
            if (wheel == changing) continue;
            var (with, without) = (wheel < changing ? (before, changing) : (changing, after), (before, after));
            var ((oldBefore, oldAfter), (newBefore, newAfter)) = leaves ? (with, without) : (without, with);
            if (!LegsAreTogether(workspace, oldBefore, wheel, oldAfter)) continue;
            var centre = workspace.Points[wheel];
            var (u, v) = (Unit(workspace.Points[newBefore] - centre), Unit(workspace.Points[newAfter] - centre));
            var side = Vector3.Cross(NeighboursAxis(workspace, count, newBefore, wheel, newAfter), u);
            workspace.Kept[wheel - 1] = workspace.Kept[wheel - 1] with { Normal = Axis(u, v, side) };
        }
    }

    /// <summary>The axes of a wheel's two neighbours together, each as the rope would turn on the wheel. An end has none.</summary>
    private static Vector3 NeighboursAxis(RopeRouteWorkspace workspace, int count, int before, int wheel, int after)
    {
        var axis = Vector3.Zero;
        if (before > 0) axis += Sign(workspace, before, wheel) * workspace.Kept[before - 1].Normal;
        if (after <= count) axis += Sign(workspace, wheel, after) * workspace.Kept[after - 1].Normal;
        return axis;
    }

    /// <summary>The wheel that the rope lies on without touching it, else the one off the rope that is in its way, or 0 if there is
    /// neither.</summary>
    private static int Misplaced(RopeRouteWorkspace workspace, int count, int from, int to)
    {
        var (left, least, met, most) = (0, 0f, 0, 0f);
        for (var wheel = from; wheel <= to; wheel++)
        {
            var state = workspace.Kept[wheel - 1];
            var sweep = Lying(workspace, Before(workspace, wheel), wheel, After(workspace, wheel, count));
            if (state.Touch == RopeTouch.Off) { if (sweep > most) (met, most) = (wheel, sweep); }
            else if (state.Way == RopeWay.Near && (sweep < least || (sweep == least && left == 0))) (left, least) = (wheel, sweep);
        }
        return left > 0 ? left : met;
    }

    private static void FollowPath(RopeRouteWorkspace workspace, int count, int from, int to)
    {
        for (var wheel = from; wheel <= to; wheel++)
        {
            var (before, after) = (Before(workspace, wheel), After(workspace, wheel, count));
            workspace.Kept[wheel - 1] = Follow(workspace, before, wheel, after);
            workspace.Radii[wheel] = RadiusOf(workspace.Wheels[wheel - 1], workspace.Kept[wheel - 1].Normal);
            if (workspace.Kept[wheel - 1].Touch == RopeTouch.Off) CompareTurns(workspace, count, before, wheel, after);
        }
    }

    /// <summary>A wheel off the rope turns it the same way as its neighbours if their axes agree now, so that it is taken up as the rope then
    /// runs. That is settled only while the rope is clear of the wheel with either turning, so that it is never thrown onto the wheel.</summary>
    private static void CompareTurns(RopeRouteWorkspace workspace, int count, int before, int wheel, int after)
    {
        var agreement = Vector3.Dot(NeighboursAxis(workspace, count, before, wheel, after), workspace.Kept[wheel - 1].Normal);
        if (!(agreement < 0f) || Lying(workspace, before, wheel, after) > 0f) return;
        TurnOver(workspace, count, wheel);
        if (Lying(workspace, before, wheel, after) > 0f) TurnOver(workspace, count, wheel);
    }

    /// <summary>Changes how a wheel turns the rope against its neighbours. What changes on one side changes on the other: the wheels on both
    /// sides keep how they turn against each other.</summary>
    private static void TurnOver(RopeRouteWorkspace workspace, int count, int wheel)
    {
        if (wheel > 1) Reverse(ref workspace.Kept[wheel - 2]);
        if (wheel < count) Reverse(ref workspace.Kept[wheel - 1]);
    }

    /// <summary>The angle over which the rope lies on a wheel between two points of the path; below 0 it runs clear of it.</summary>
    private static float Lying(RopeRouteWorkspace workspace, int before, int wheel, int after) =>
        Turning(workspace, before, wheel, after, workspace.Kept[wheel - 1]) -
        Tangent(workspace, before, wheel, Sign(workspace, before, wheel)).TakenIn -
        Tangent(workspace, wheel, after, Sign(workspace, wheel, after)).TakenOut;

    private static void Reverse(ref RouteGuideState state) =>
        state = state with { Turn = state.Turn == RopeTurn.Same ? RopeTurn.Opposite : RopeTurn.Same };

    /// <summary>1 if the rope turns the same way on two wheels, −1 if it crosses over between them.</summary>
    private static float Sign(RopeRouteWorkspace workspace, int from, int to)
    {
        var sign = 1f;
        for (var i = Math.Max(1, from); i < to; i++) if (workspace.Kept[i - 1].Turn == RopeTurn.Opposite) sign = -sign;
        return sign;
    }

    /// <summary>The nearest point before a wheel that the rope runs by.</summary>
    private static int Before(RopeRouteWorkspace workspace, int wheel)
    {
        do wheel--; while (wheel > 0 && workspace.Kept[wheel - 1].Touch == RopeTouch.Off);
        return wheel;
    }

    /// <summary>The nearest point after a wheel that the rope runs by.</summary>
    private static int After(RopeRouteWorkspace workspace, int wheel, int count)
    {
        do wheel++; while (wheel <= count && workspace.Kept[wheel - 1].Touch == RopeTouch.Off);
        return wheel;
    }

    /// <summary>The arc on a wheel: its length, and the slope of the turning between its neighbours. What the tangents take off the arc has
    /// no slope of its own: with its straight piece it is already in <see cref="Leg"/>.</summary>
    private static float Arc(RopeRouteWorkspace workspace, int before, int wheel, float weight)
    {
        var sweep = workspace.Turning[wheel] - workspace.TakenIn[wheel] - workspace.TakenOut[wheel];
        workspace.Sweeps[wheel - 1] += weight * sweep;
        var after = workspace.Next[wheel];
        var previous = workspace.Radii[wheel] * workspace.ByPrevious[wheel];
        var next = workspace.Radii[wheel] * workspace.ByNext[wheel];
        workspace.Slopes[before] += previous;
        workspace.Slopes[after] += next;
        workspace.Slopes[wheel] -= previous + next;
        return workspace.Radii[wheel] * sweep;
    }

    /// <summary>How the angle of a neighbour about an axis changes with its place.</summary>
    private static Vector3 Around(RouteSide side, Vector3 axis)
    {
        var flat = Flat(side.To, axis);
        var square = flat.LengthSquared();
        return square > 0f ? Vector3.Cross(axis, flat) / square : Vector3.Zero;
    }

    /// <summary>The part of an arm that lies in the plane of a normal.</summary>
    private static Vector3 Flat(Vector3 arm, Vector3 normal) => arm - Vector3.Dot(arm, normal) * normal;

    /// <summary>The straight piece that begins at a point: its length and slope, and its share of each leg that it spans.</summary>
    private static float Leg(RopeRouteWorkspace workspace, int from, float weight)
    {
        var to = workspace.Next[from];
        var piece = workspace.Pieces[from];
        var line = workspace.Points[to] - workspace.Points[from];
        var distance = line.Length();
        var slope = distance > 0f ? piece / (distance * distance) * line : Vector3.Zero;
        workspace.Slopes[to] += slope;
        workspace.Slopes[from] -= slope;
        var begin = 0f;
        for (var wheel = from + 1; wheel < to; wheel++)
        {
            var at = Along(workspace, from, to, wheel, begin);
            workspace.Legs[wheel - 1] += weight * piece * (at - begin);
            begin = at;
        }
        workspace.Legs[to - 1] += weight * piece * (1f - begin);
        return piece;
    }

    /// <summary>Where a straight piece passes a wheel that the rope has left, from 0 to 1 and never before the wheel ahead of it.</summary>
    private static float Along(RopeRouteWorkspace workspace, int from, int to, int wheel, float begin)
    {
        var line = workspace.Points[to] - workspace.Points[from];
        var square = line.LengthSquared();
        return square > 0f ? Math.Clamp(Vector3.Dot(workspace.Points[wheel] - workspace.Points[from], line) / square, begin, 1f) : begin;
    }

    /// <summary>The straight piece between two points as if both lay in one plane with it: its length, and the angle that it takes off the
    /// turning on each side. An end is a wheel of radius 0.</summary>
    private static (float Piece, float TakenOut, float TakenIn) Tangent(RopeRouteWorkspace workspace, int from, int to, float sign)
    {
        var distance = Vector3.Distance(workspace.Points[from], workspace.Points[to]);
        var across = workspace.Radii[from] - sign * workspace.Radii[to];
        var piece = MathF.Sqrt(MathF.Max(0f, (distance - across) * (distance + across)));
        var angle = MathF.Atan2(piece, across);
        return (piece, angle, sign > 0f ? MathF.PI - angle : angle);
    }

    private static float Turning(RopeRouteWorkspace workspace, int before, int wheel, int after, RouteGuideState state) =>
        LiesInGroove(workspace.Wheels[wheel - 1], state.Normal)
            ? TurningInGroove(Side(workspace, before, wheel), Side(workspace, after, wheel), workspace.Radii[wheel], state)
            : Turning(workspace.Points[before] - workspace.Points[wheel], workspace.Points[after] - workspace.Points[wheel], state);

    /// <summary>How far the rope turns from one neighbour of a wheel to the other in their plane. On the far way that is more than the full turn
    /// where the next neighbour has passed the previous one the way that the rope turns.</summary>
    private static float Turning(Vector3 toPrevious, Vector3 toNext, RouteGuideState state)
    {
        var cross = Vector3.Cross(toPrevious, toNext);
        var angle = MathF.Atan2(cross.Length(), Vector3.Dot(toPrevious, toNext));
        if (state.Way == RopeWay.Near) return angle;
        // Where the legs are nearly opposite, the axis does not say which neighbour has passed the other.
        return angle < 2f * MathF.PI / 3f && Vector3.Dot(cross, state.Normal) > 0f ? MathF.Tau + angle : MathF.Tau - angle;
    }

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

    /// <summary>Lays the rope on a wheel of the path: in its plane, by its turning or held to a half turn.</summary>
    private static void Turn(RopeRouteWorkspace workspace, int before, int wheel, int after, bool half)
    {
        var (previous, next) = (Side(workspace, before, wheel), Side(workspace, after, wheel));
        // In the groove the plane was settled with the radius. Beside it the plane is that of the neighbours on this path.
        var state = workspace.Kept[wheel - 1];
        if (!LiesInGroove(workspace.Wheels[wheel - 1], state.Normal)) state = FollowPlane(state, previous.To, next.To);
        var (normal, radius) = (state.Normal, workspace.Radii[wheel]);
        workspace.Normals[wheel] = normal;
        workspace.Turning[wheel] = half ? MathF.PI : Turning(workspace, before, wheel, after, state);
        workspace.ByPrevious[wheel] = half ? Vector3.Zero : -Around(previous, normal) - TakenAskewBy(previous, normal, radius);
        workspace.ByNext[wheel] = half ? Vector3.Zero : Around(next, normal) - TakenAskewBy(next, normal, radius);
    }

    /// <summary>The arcs' places on the path that was laid last, and their blended lengths.</summary>
    private static void Place(RopeRouteWorkspace workspace, int count, Vector3 terminalA, Vector3 terminalB)
    {
        var before = 0;
        for (var wheel = workspace.Next[0]; wheel <= count; (before, wheel) = (wheel, workspace.Next[wheel]))
        {
            var centre = workspace.Points[wheel];
            var normal = workspace.Normals[wheel];
            var sweep = workspace.Sweeps[wheel - 1];
            var radius = workspace.Radii[wheel];
            var (previous, next) = (Side(workspace, before, wheel), Side(workspace, workspace.Next[wheel], wheel));
            workspace.Arcs[wheel - 1] = new(
                centre + radius * Turned(Unit(Flat(previous.To, normal)), normal, workspace.TakenIn[wheel] + TakenAskew(previous, normal, radius)),
                centre + radius * Turned(Unit(Flat(next.To, normal)), normal, -workspace.TakenOut[wheel] - TakenAskew(next, normal, radius)),
                normal, sweep, radius * sweep);
        }
        for (var i = 0; i < count; i++) workspace.AsLaid[i] = workspace.Wheels[i] with { Radius = workspace.Radii[i + 1] };
        for (var from = 0; from <= count; from = workspace.Next[from])
        {
            var to = workspace.Next[from];
            var begin = from == 0 ? terminalA : workspace.Arcs[from - 1].Exit;
            var end = to == count + 1 ? terminalB : workspace.Arcs[to - 1].Entry;
            var at = 0f;
            for (var wheel = from + 1; wheel < to; wheel++)
            {
                at = Along(workspace, from, to, wheel, at);
                var passing = Vector3.Lerp(begin, end, at);
                workspace.Arcs[wheel - 1] = new(passing, passing, workspace.Kept[wheel - 1].Normal, workspace.Sweeps[wheel - 1],
                    workspace.Radii[wheel] * workspace.Sweeps[wheel - 1]);
            }
        }
    }

    private static Vector3 Turned(Vector3 direction, Vector3 axis, float angle) =>
        direction * MathF.Cos(angle) + Vector3.Cross(axis, direction) * MathF.Sin(angle);

    private static void RequireGuide(RouteGuide guide)
    {
        if (!float.IsFinite(guide.Radius) || guide.Radius <= 0f || !Finite(guide.Centre)) throw new ArgumentException("Invalid rope guide geometry.");
        if (!guide.Groove.IsValid(guide.Radius)) throw new ArgumentException("Invalid rope guide groove.");
    }

    private static Vector3 Unit(Vector3 value)
    {
        var length = value.Length();
        return length > 1e-9f ? value / length : Vector3.Zero;
    }
}
