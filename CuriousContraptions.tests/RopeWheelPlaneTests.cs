using System.Globalization;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>Ropes laid over the tops of upright wheels, as the bench lays them over pulleys: the mark is above each centre.</summary>
internal static class UprightWheels
{
    public static EvaluatedRopeRoute Lay(Vector3 from, Vector3 to, params RouteGuide[] wheels) =>
        RopeGeometry.Lay(from, to, wheels, Enumerable.Repeat(Vector3.UnitY, wheels.Length).ToArray(), default, new());
}

/// <summary>spec-rope-wheel-plane W1 to W3: the length of a tight rope over wheels, that it never jumps, and that its pulls are its
/// derivative.</summary>
public sealed class RopeWheelPlaneTests
{
    private const float Radius = .4f;

    /// <summary>A rope that is followed: its points can be moved, and the wheels keep what they were left with.</summary>
    private sealed class Rope
    {
        public Vector3 A, B;
        public RouteGuide[] Wheels { get; }
        private RouteGuideState[] _states;
        public IReadOnlyList<RouteGuideState> States => _states;

        public Rope(Vector3 a, Vector3 b, params RouteGuide[] wheels)
            : this(a, b, wheels, Enumerable.Repeat(Vector3.UnitY, wheels.Length).ToArray()) { }

        public Rope(Vector3 a, Vector3 b, RouteGuide[] wheels, Vector3[] marks)
        {
            (A, B, Wheels) = (a, b, wheels);
            _states = new RouteGuideState[wheels.Length];
            RopeGeometry.Start(a, b, wheels, marks, default, _states);
        }

        public EvaluatedRopeRoute Path() => Path(new());

        private EvaluatedRopeRoute Path(RopeRouteWorkspace workspace) => RopeGeometry.EvaluateRoute(A, B, Wheels, _states, workspace);

        /// <summary>Moves on to where the points are now, as a substep does.</summary>
        public EvaluatedRopeRoute Commit()
        {
            var workspace = new RopeRouteWorkspace();
            var path = Path(workspace);
            _states = workspace.States.ToArray();
            return path;
        }

        /// <summary>How long the rope is drawn when it is tight: its straight pieces and the arcs between them.</summary>
        public float Drawn()
        {
            var workspace = new RopeRouteWorkspace();
            var path = Path(workspace);
            var lays = new RopeLay[Wheels.Length + 1];
            RopeGeometry.LaySpans(A, B, Wheels, path, workspace, path.TotalLength, RopeState.Taut, lays);
            return lays.Sum(lay => Vector3.Distance(lay.Start, lay.End) + Vector3.Distance(lay.End, lay.Centre) * lay.Sweep);
        }

        public Vector3 this[int point]
        {
            get => point == 0 ? A : point > Wheels.Length ? B : Wheels[point - 1].Centre;
            set
            {
                if (point == 0) A = value;
                else if (point > Wheels.Length) B = value;
                else Wheels[point - 1] = Wheels[point - 1] with { Centre = value };
            }
        }
    }

    private static Vector3 Pull(EvaluatedRopeRoute path, int point) =>
        point == 0 ? path.PullA : point > path.GuidePulls.Length ? path.PullB : path.GuidePulls.Span[point - 1];

    // W1. Both legs hang straight down beside one wheel: two straight pieces and half the rim.
    [Fact]
    public void ARopeThatHangsOnBothSidesOfAWheelIsAsLongAsItsTwoLegsAndHalfTheRim()
    {
        var path = UprightWheels.Lay(new(-Radius, -3f, 0f), new(Radius, -2f, 0f), new RouteGuide(Vector3.Zero, Radius));
        Assert.Equal(5f + MathF.PI * Radius, path.TotalLength, .001f);
    }

    // W1. Two unequal wheels 3 m apart with the straight piece on top: with radii .6 and .2 the piece falls by asin(.4/3), so the arcs are a
    // quarter turn more on the large wheel by that angle and less on the small one. The legs hang straight down.
    [Fact]
    public void ARopeOverTwoUnequalWheelsIsAsLongAsItsStraightPiecesAndArcs()
    {
        var path = UprightWheels.Lay(new(-.6f, -2f, 0f), new(3.2f, -2f, 0f), new RouteGuide(Vector3.Zero, .6f), new RouteGuide(new(3f, 0f, 0f), .2f));
        var fall = MathF.Asin(.4f / 3f);
        var expected = 4f + MathF.Sqrt(9f - .16f) + .6f * (MathF.PI / 2f + fall) + .2f * (MathF.PI / 2f - fall);
        Assert.Equal(expected, path.TotalLength, .001f);
    }

    // W1. Over the first wheel and under the second: the straight piece crosses between them at asin(.8/3).
    [Fact]
    public void ARopeThatCrossesBetweenTwoWheelsIsAsLongAsItsStraightPiecesAndArcs()
    {
        var workspace = new RopeRouteWorkspace();
        var path = RopeGeometry.Lay(new(-Radius, -2f, 0f), new(3f + Radius, 2f, 0f), [new(Vector3.Zero, Radius), new(new(3f, 0f, 0f), Radius)],
            [Vector3.UnitY, -Vector3.UnitY], default, workspace);
        var slope = MathF.Asin(.8f / 3f);
        Assert.Equal(4f + MathF.Sqrt(9f - .64f) + 2f * Radius * (MathF.PI / 2f + slope), path.TotalLength, .001f);
        Assert.Equal(RopeTurn.Opposite, workspace.States.Span[0].Turn);
    }

    // W1. Without a groove the wheel's own axis has no say: the same layout turned by any amount about the hanging leg is as long.
    [Fact]
    public void ALegThatComesFromTheSideIsAsLongAsOneThatComesFromTheFront()
    {
        var wheel = new RouteGuide(Vector3.Zero, Radius);
        var flat = UprightWheels.Lay(new(1.3f, -3f, 0f), new(0f, -2f, 0f), wheel);
        var front = UprightWheels.Lay(new(0f, -3f, 1.3f), new(0f, -2f, 0f), wheel);
        Assert.Equal(flat.TotalLength, front.TotalLength, .001f);
    }

    // W1. The legs and the arcs are the whole rope, with a wheel that it does not touch among them.
    [Fact]
    public void LegsAndArcsTogetherAreTheWholeRope()
    {
        var path = UprightWheels.Lay(new(-3f, -2f, .5f), new(3f, -1f, -.5f), new RouteGuide(new(-2f, 0f, .2f), .3f), new RouteGuide(new(0f, .4f, 0f), .4f),
            new RouteGuide(new(2f, 0f, -.2f), .6f));
        Assert.Equal(path.TotalLength, path.Legs.ToArray().Sum() + path.Arcs.ToArray().Sum(arc => arc.Length), .001f);
    }

    /// <summary>Lines on which an end is led, each 2 cm to 4 m long, past every place where the plane or the way is unsettled.</summary>
    public static TheoryData<string, Vector3, Vector3[], int> Lines() => new()
    {
        // The other end stands still at the second place; the led end goes through the places that follow, over one wheel or two.
        { "exactly through the other leg's direction", new(0f, -2f, 0f), [new(0f, -2f, 1f), new(0f, -2f, -1f)], 1 },
        { "1 cm beside the other leg's direction", new(0f, -2f, 0f), [new(.01f, -2f, 1f), new(.01f, -2f, -1f)], 1 },
        { "exactly through the opposite direction", new(-2f, 0f, 0f), [new(2f, 0f, 1f), new(2f, 0f, -1f)], 1 },
        { "1 cm beside the opposite direction", new(-2f, 0f, 0f), [new(2f, .01f, 1f), new(2f, .01f, -1f)], 1 },
        { "across the front of the wheel", new(1.5f, -1.4f, 0f), [new(-1f, -.1f, .5f), new(1f, -.1f, .5f)], 1 },
        { "through the middle of the wheel", new(1.5f, -1.4f, 0f), [new(-.7f, .3f, .4f), new(.7f, -.3f, -.4f)], 1 },
        { "off the wheel and on again", new(1.5f, -1f, 0f), [new(-1.5f, -1f, 0f), new(-1.5f, 2.5f, 0f)], 1 },
        // The wheel that the end then runs to is the second one. Softened at the first instead, the end was pulled 68.9 times too hard.
        { "off the first wheel and into the second", new(3.4f, -2f, 0f), [new(-1.5f, -1f, 0f), new(-1.5f, 2.5f, 0f), new(2f, 2.5f, 0f), new(3.2f, .1f, 0f)], 2 }
    };

    // W2. An end moves in steps of 1 mm. The pull is at most 1 outside the radius and 4.7 inside it (contract, section 3), and a rope can grow
    // by no more than step times pull; 0.5 mm is left for the change of the pull within the step. The old law jumped by about 1 m.
    [Theory]
    [MemberData(nameof(Lines))]
    public void ARopeNeverChangesItsLengthByMoreThanItsEndMovesTimesItsPull(string line, Vector3 other, Vector3[] places, int wheels)
    {
        var rope = new Rope(places[0], other, [.. Enumerable.Range(0, wheels).Select(i => new RouteGuide(new(3f * i, 0f, 0f), Radius))]);
        var before = rope.Commit();
        foreach (var place in places.Zip(places.Skip(1)).SelectMany(leg => Steps(leg.First, leg.Second, .001f)))
        {
            rope.A = place;
            var now = rope.Commit();
            var pull = MathF.Max(before.PullA.Length(), now.PullA.Length());
            Assert.True(MathF.Abs(now.TotalLength - before.TotalLength) <= .001f * pull + .0005f,
                string.Create(CultureInfo.InvariantCulture, $"{line}, at {rope.A}: {before.TotalLength} m became {now.TotalLength} m at a pull of {pull}"));
            Assert.InRange(pull, 0f, rope.Wheels.Any(wheel => Vector3.Distance(rope.A, wheel.Centre) < Radius + .002f) ? 4.7f : 1.001f);
            before = now;
        }
    }

    /// <summary>Lines on which an end is led sideways until the rope goes over a flank, and back again.</summary>
    public static TheoryData<string, Vector3, Vector3[], int> OverTheFlankAndBack() => new()
    {
        { "under the wheel against a hanging leg", new(.4f, -2f, 0f), [new(-.4f, -1.5f, 0f), new(-.4f, -1.5f, 1.5f), new(-.4f, -1.5f, -1.5f)], 1 },
        { "level with the wheel against a hanging leg", new(.4f, -2f, 0f), [new(-1.2f, 0f, 0f), new(-1.2f, 0f, 1.5f), new(-1.2f, 0f, -1.5f)], 1 },
        { "over the wheel against a hanging leg", new(.45f, -1.5f, 0f), [new(-1.2f, 1f, 0f), new(-1.2f, 1f, 1.5f), new(-1.2f, 1f, -1.5f)], 1 },
        { "past the edge of the groove and back", new(.4f, -1f, 0f), [new(-.5f, -1f, .1f), new(-.5f, -1f, .5f), new(-.5f, -1f, .1f)], 1 },
        { "close under the wheel", new(.45f, -1.5f, 0f), [new(-.45f, -.1f, 0f), new(-.45f, -.1f, .6f), new(-.45f, -.1f, -.6f)], 1 },
        // Just outside the circle and a little aside. failure: where the straight piece ends as its plane sees the end, the pull is over 4.8.
        { "straight up past the wheel, 1 cm aside", new(-1.2f, 1f, 0f), [new(.4f, -1f, .01f), new(.4f, .6f, .01f)], 1 },
        { "straight up past the wheel, 3 cm aside", new(-1.2f, 1f, 0f), [new(.4f, -1f, .03f), new(.4f, .6f, .03f)], 1 },
        { "straight up past the wheel, 5 cm aside", new(-1.2f, 1f, 0f), [new(.4f, -1f, .05f), new(.4f, .6f, .05f)], 1 },
        { "over the first of two wheels", new(3.4f, -2f, 0f), [new(-.5f, -1.5f, 0f), new(-.5f, -1.5f, 1.5f), new(-.5f, -1.5f, -1.5f)], 2 }
    };

    // W2 with a groove. While the led end is outside the circle the pull is at most 4.5, by the contract: across the end 3.7, from turning a
    // plane that stands as far off it as the flanks can hold it, and along it 1 of the straight piece and 1.5 of its askew angle. One line leads
    // it through the wheel, where a plain wheel allows 4.7; that limit stands for all. The rope never gets longer by more than step times
    // pull. It gets shorter at once only where it slides into the groove or over a flank, and not where it stays in the groove or beside it.
    [Theory]
    [MemberData(nameof(Lines))]
    [MemberData(nameof(OverTheFlankAndBack))]
    public void ARopeOverAGroovedWheelChangesItsLengthAtOnceOnlyWhereItSlidesOverAFlank(string line, Vector3 other, Vector3[] places, int wheels)
    {
        var rope = new Rope(places[0], other, [.. Enumerable.Range(0, wheels).Select(i => new RouteGuide(new(3f * i, 0f, 0f), Radius, Groove))]);
        var before = rope.Commit();
        foreach (var place in places.Zip(places.Skip(1)).SelectMany(leg => Steps(leg.First, leg.Second, .001f)))
        {
            var held = InTheGroove(rope);
            rope.A = place;
            var now = rope.Commit();
            var pull = MathF.Max(before.PullA.Length(), now.PullA.Length());
            var (longer, allowed) = (now.TotalLength - before.TotalLength, .001f * pull + .0005f);
            Assert.True(longer <= allowed && (longer >= -allowed || !held.SequenceEqual(InTheGroove(rope))), string.Create(CultureInfo.InvariantCulture,
                $"{line}, at {rope.A}: {before.TotalLength} m became {now.TotalLength} m at a pull of {pull}"));
            Assert.True(pull <= 4.7f, string.Create(CultureInfo.InvariantCulture, $"{line}, at {rope.A}: a pull of {pull}"));
            before = now;
        }
    }

    // W2 with a groove. Both ends start in line under the wheel, are led aside in front of it, up past the height of its axle and back down. The
    // rope stays in the groove, so its length changes by no more than each end's step times its pull, and .5 mm for the change of the pull
    // within a step: 2.6 mm. failure: where the turning is the angle that the ends show in space, the rope gains a whole turn at once at the
    // height of the axle: 1.732 m became 4.244 m.
    [Fact]
    public void ARopeInItsGrooveGainsNoTurnWhenBothEndsPassTheAxleInFrontOfTheWheel()
    {
        Vector3[] places = [new(.6f, -.8f, 0f), new(.6f, -.8f, .36f), new(.6f, .005f, .36f), new(.6f, -.3f, .36f)];
        static Vector3 Across(Vector3 place) => place with { X = -place.X };
        var rope = new Rope(Across(places[0]), places[0], new RouteGuide(Vector3.Zero, Radius, Groove));
        var before = rope.Commit();
        foreach (var place in places.Zip(places.Skip(1)).SelectMany(leg => Steps(leg.First, leg.Second, .001f)))
        {
            (rope.A, rope.B) = (Across(place), place);
            var now = rope.Commit();
            var pulls = MathF.Max(before.PullA.Length(), now.PullA.Length()) + MathF.Max(before.PullB.Length(), now.PullB.Length());
            Assert.True(MathF.Abs(now.TotalLength - before.TotalLength) <= .001f * pulls + .0005f, string.Create(CultureInfo.InvariantCulture,
                $"ends at {rope.A} and {rope.B}: {before.TotalLength} m became {now.TotalLength} m at pulls of {pulls} together"));
            before = now;
        }
    }

    /// <summary>Whether the rope lies in the groove of each wheel: up to sin 11.5 degrees, half the width over the radius, off the wheel's own
    /// plane.</summary>
    private static bool[] InTheGroove(Rope rope) =>
        [.. rope.States.Select(state => state.RopeLiesOn && Vector3.Cross(state.Normal, Groove.Axle).Length() < .08f / Radius)];

    /// <summary>Wheels of .4 m in one upright plane, the places through which the end A is led, and those of the end B at the same time.</summary>
    public static TheoryData<string, Vector3[], Vector3[], Vector3[]> FlatMoves() => new()
    {
        // The end passes the direction of the second wheel at 0 degrees and leaves the first wheel at 211.
        { "round the first of two wheels 3 m apart", [default, new(3f, 0f, 0f)],
            [.. Enumerable.Range(-16, 77).Select(i => MathF.SinCos(MathF.PI * i / 36f)).Select(at => 1.5f * new Vector3(at.Cos, at.Sin, 0f))],
            [new(3.4f, -2f, 0f)] },
        { "over two wheels with a gap of .3 m", [new(0f, -.018f, 0f), new(.992f, .428f, 0f)],
            [new(-.775f, .342f, 0f), new(.104f, .955f, 0f)], [new(.062f, .996f, 0f), new(1.72f, -2.053f, 0f)] },
        { "over three wheels with gaps of .2 m", [new(0f, -.102f, 0f), new(.989f, -.395f, 0f), new(1.904f, -.399f, 0f)],
            [new(-1.414f, .208f, 0f), new(1.24f, .608f, 0f)], [new(.482f, -.366f, 0f), new(.677f, -2.05f, 0f)] },
        // The rope leaves the first wheel at 180 degrees and runs past the second, which it left while its neighbours were others. With the
        // side of that time it was laid all the way round the second wheel, and jumped by .64 m.
        { "round the second of two wheels with a gap of .15 m", [default, new(.945f, 0f, 0f)], [new(2.24f, -1.176f, 0f)],
            [.. Enumerable.Range(-3, 45).Select(i => MathF.SinCos(MathF.PI * i / 36f)).Select(at => new Vector3(.945f + 2.19f * at.Cos, 2.19f * at.Sin, 0f))] }
    };

    // W2 and W11. An end crosses the line of two wheels' centres and the rope then leaves a wheel. The length changes only as the ends move,
    // and what is drawn is as long but for the rounding of the two ways round, a twentieth of the radius on each wheel. With a turning that
    // was kept while the axis had reversed, the drawn rope was 0.1 to .3 m off, and the length jumped by 0.07, 0.43 and 0.61 m.
    [Theory]
    [MemberData(nameof(FlatMoves))]
    public void ARopeOverWheelsInOnePlaneNeitherJumpsNorLeavesItsPicture(string move, Vector3[] centres, Vector3[] a, Vector3[] b)
    {
        const int steps = 12000;
        var rope = new Rope(a[0], b[0], [.. centres.Select(centre => new RouteGuide(centre, Radius))]);
        var before = rope.Commit().TotalLength;
        for (var i = 1; i <= steps; i++)
        {
            var (fromA, fromB) = (rope.A, rope.B);
            (rope.A, rope.B) = (Along(a, (float)i / steps), Along(b, (float)i / steps));
            var length = rope.Commit().TotalLength;
            var moved = Vector3.Distance(fromA, rope.A) + Vector3.Distance(fromB, rope.B);
            Assert.True(MathF.Abs(length - before) <= 1.001f * moved + .0005f, string.Create(CultureInfo.InvariantCulture,
                $"{move}, A at {rope.A}, B at {rope.B}: {before} m became {length} m"));
            Assert.True(MathF.Abs(rope.Drawn() - length) <= centres.Length * Radius / 20f + .001f, string.Create(CultureInfo.InvariantCulture,
                $"{move}, A at {rope.A}, B at {rope.B}: {rope.Drawn()} m are drawn of {length} m"));
            before = length;
        }
    }

    // W2 and W3. Six wheels of a tackle, .6 m apart in rows 3 m apart, and the end is led 1.2 m round the last one, from 30 degrees before
    // straight down to 50 past it. There the rope is the shorter one on the other side of the wheel: as long as a rope that is laid anew, and it
    // pulls the end on, by the radius over the distance of the end. A rope that keeps its side pulls it back by as much and is .65 m too long.
    [Fact]
    public void TheEndOfATackleOfSixWheelsLedPastStraightDownIsPulledOn()
    {
        const float reach = 1.2f;
        RouteGuide[] wheels = [.. Enumerable.Range(0, 6).Select(i => new RouteGuide(new(.6f * i, i % 2 == 1 ? 0f : -3f, 0f), Radius))];
        Vector3[] marks = [.. Enumerable.Range(0, 6).Select(i => i % 2 == 1 ? Vector3.UnitY : -Vector3.UnitY)];
        static Vector3 On(float degrees) => new(MathF.Cos(degrees * MathF.PI / 180f), MathF.Sin(degrees * MathF.PI / 180f), 0f);
        var rope = new Rope(new(-Radius, 0f, 0f), wheels[^1].Centre + reach * On(-60f), wheels, marks);
        var path = rope.Commit();
        for (var i = 1; i <= 1600; i++)
        {
            var (before, from) = (path.TotalLength, rope.B);
            rope.B = wheels[^1].Centre + reach * On(-60f - .05f * i);
            path = rope.Commit();
            Assert.True(MathF.Abs(path.TotalLength - before) <= 1.001f * Vector3.Distance(from, rope.B) + .0005f,
                string.Create(CultureInfo.InvariantCulture, $"at {-60f - .05f * i} degrees: {before} m became {path.TotalLength} m"));
        }
        Assert.Equal(RopeGeometry.Lay(rope.A, rope.B, wheels, marks, default, new()).TotalLength, path.TotalLength, .001f);
        Assert.Equal(Radius / reach, Vector3.Dot(path.PullB, On(-140f - 90f)), .001f);
    }

    public static TheoryData<int, bool> StraightRows()
    {
        var rows = new TheoryData<int, bool>();
        for (var wheels = 2; wheels <= 6; wheels++) { rows.Add(wheels, false); rows.Add(wheels, true); }
        return rows;
    }

    // W2. Wheels exactly on one line, level or upright, 1 m apart and threaded in any order, and both ends led through their centres. The rope
    // leaves and takes up wheels whose neighbours lie on one line with them, which gives no plane. Every wheel still keeps a direction of
    // length 1, to the .001 that the running state is read with. failure: a wheel left without one has length 0, and the Run stops.
    [Theory]
    [MemberData(nameof(StraightRows))]
    public void EveryWheelOfAStraightRowKeepsADirection(int wheels, bool upright)
    {
        var random = new Random(31 * wheels + (upright ? 1 : 0));
        for (var walk = 0; walk < 60; walk++)
        {
            var line = upright ? Vector3.UnitY : Vector3.UnitX;
            var centres = Enumerable.Range(0, wheels).Select(i => i * line).ToArray();
            random.Shuffle(centres);
            Vector3 Beside() => new((random.NextSingle() * 2f - .5f) * wheels, (random.NextSingle() * 2f - .5f) * wheels, 0f);
            Vector3[] Way() => [.. Enumerable.Range(0, 8).Select(i => i % 2 == 0 ? Beside() : centres[random.Next(wheels)])];
            var (a, b) = (Way(), Way());
            var rope = new Rope(a[0], b[0], [.. centres.Select(centre => new RouteGuide(centre, Radius))]);
            for (var i = 1; i <= 1400; i++)
            {
                (rope.A, rope.B) = (Along(a, i / 1400f), Along(b, i / 1400f));
                rope.Commit();
                Assert.All(rope.States, state => Assert.Equal(1f, state.Normal.Length(), .001f));
            }
        }
    }

    private static Vector3 Along(Vector3[] places, float share)
    {
        if (places.Length == 1) return places[0];
        var at = share * (places.Length - 1);
        var leg = Math.Min((int)at, places.Length - 2);
        return Vector3.Lerp(places[leg], places[leg + 1], at - leg);
    }

    /// <summary>Ropes with an eye in front of one wheel and behind the next, near the worst of 20,000 layouts each, and the pieces between
    /// wheels.</summary>
    public static TheoryData<Vector3, Vector3, Vector3[]> TwistedRopes() => new()
    {
        { new(-1.05f, -1.9f, 1.3f), new(4.45f, -1.3f, -.7f), [new(0f, -.36f, .07f), new(3f, -.27f, .37f)] },
        { new(-.43f, -2.03f, -.28f), new(7.04f, -1.86f, .63f), [new(0f, -.31f, -.54f), new(3f, -.2f, -.12f), new(6f, -.11f, .18f)] }
    };

    // W11 for several wheels. The law measures the piece between two wheels as if they lay in one plane. When their planes are twisted, the
    // piece drawn from rim to rim is longer by up to r²/d where the rope runs along both wheels, and shorter by as much where it crosses over
    // between them: 5.3 cm at 3 m. So .053 m is allowed over the two wheels and .107 m over the three. failure: a rope drawn straight to the
    // tops of the wheels is .36 and .53 m too short, one that ends on the wrong side of the first of the two wheels .19 m too long, and one
    // that cuts the arcs off the three wheels .25 m too short.
    [Theory]
    [MemberData(nameof(TwistedRopes))]
    public void ATightRopeOverTwistedWheelsIsDrawnOffItsLengthOnlyByTheTwist(Vector3 a, Vector3 b, Vector3[] centres)
    {
        var rope = new Rope(a, b, [.. centres.Select(centre => new RouteGuide(centre, Radius))]);
        var twist = centres.Zip(centres.Skip(1), (from, to) => Radius * Radius / Vector3.Distance(from, to)).Sum();
        Assert.InRange(rope.Drawn() - rope.Commit().TotalLength, -twist, twist);
    }

    // W2. The second wheel is led round the first, so that their planes turn past a right angle to each other. Chosen anew, the turning sense
    // would change the length by 0.08 m there (contract, section 5).
    [Fact]
    public void TwoWheelsWhosePlanesTurnPastARightAngleDoNotJump()
    {
        var rope = new Rope(new(-Radius, -2f, 0f), new(4f, -2f, 0f), new RouteGuide(Vector3.Zero, Radius), new RouteGuide(new(4f, 0f, 0f), Radius));
        var before = rope.Commit();
        const int steps = 4000;
        for (var i = 1; i <= steps; i++)
        {
            var (sine, cosine) = MathF.SinCos(MathF.PI * i / steps);
            var moved = rope.B;
            rope.B = new(4f + 2f * sine, -2f * cosine, 1.5f * sine);
            var now = rope.Commit();
            Assert.True(MathF.Abs(now.TotalLength - before.TotalLength) <= Vector3.Distance(moved, rope.B) * 1.001f + .0005f,
                string.Create(CultureInfo.InvariantCulture, $"step {i}: {before.TotalLength} m became {now.TotalLength} m"));
            before = now;
        }
    }

    /// <summary>The way of a Weight's eye that swings under three twisted pulleys, in straight pieces: beside the third wheel, off it, and then
    /// low between the first two.</summary>
    private static readonly Vector3[] Swing =
        [new(4.54f, .21f, -1.04f), new(4.45f, -1.06f, -.98f), new(3.63f, -2.74f, -.34f), new(2.07f, -3.5f, .91f), new(2.04f, -4.6f, .97f)];

    private static Rope Swung(int wheels) => new(new(.8338f, -2.2546f, -.0136f), Swing[0], [.. new[]
    {
        new RouteGuide(new(.0498f, -.1224f, -.2878f), Radius), new RouteGuide(new(1.5859f, -.0344f, .7852f), Radius),
        new RouteGuide(new(3.2922f, .0606f, -.1917f), Radius)
    }.Take(wheels)]);

    private static IEnumerable<Vector3> Steps(Vector3 from, Vector3 to, float step = .01f)
    {
        var steps = (int)MathF.Ceiling(Vector3.Distance(from, to) / step);
        return Enumerable.Range(1, steps).Select(i => Vector3.Lerp(from, to, (float)i / steps));
    }

    // W2. A wheel that the rope has left has no say: over three wheels, once the last is left, it is as long as over the first two alone.
    // Judged from the wheel that it had left, the rope lost the second wheel with a quarter turn still on it and was 1.5 m shorter at once.
    [Fact]
    public void ARopeThatHasLeftAWheelRunsAsIfTheWheelWereNotThere()
    {
        var (three, two) = (Swung(3), Swung(2));
        for (var corner = 1; corner < Swing.Length; corner++)
            foreach (var place in Steps(Swing[corner - 1], Swing[corner]))
            {
                (three.B, two.B) = (place, place);
                var (all, first) = (three.Commit().TotalLength, two.Commit().TotalLength);
                if (corner == 1) continue; // The rope is still on the third wheel.
                Assert.True(MathF.Abs(all - first) < .001f, string.Create(CultureInfo.InvariantCulture, $"at {place}: {all} m, not {first} m"));
            }
    }

    // W2. When the rope leaves the third wheel, the plane on the second turns from that wheel's centre to the end. The length may then change
    // by twice the second wheel's radius times the angle between the two (contract, section 4), and at every other step only as the end moves.
    [Fact]
    public void ARopeThatLeavesATwistedWheelChangesItsLengthNoMoreThanThePlanesTurn()
    {
        var rope = Swung(3);
        var before = rope.Commit();
        for (var corner = 1; corner < Swing.Length; corner++)
            foreach (var place in Steps(Swing[corner - 1], Swing[corner]))
            {
                var moved = Vector3.Distance(rope.B, place);
                rope.B = place;
                var now = rope.Commit();
                var left = before.Arcs.Span[2].Sweep != 0f && now.Arcs.Span[2].Sweep == 0f;
                var (toWheel, toEnd) = (rope.Wheels[2].Centre - rope.Wheels[1].Centre, rope.B - rope.Wheels[1].Centre);
                var turned = left ? MathF.Acos(Vector3.Dot(Vector3.Normalize(toWheel), Vector3.Normalize(toEnd))) : 0f;
                Assert.True(MathF.Abs(now.TotalLength - before.TotalLength) <= moved + 2f * Radius * turned + .003f,
                    string.Create(CultureInfo.InvariantCulture, $"at {place}: {before.TotalLength} m became {now.TotalLength} m"));
                before = now;
            }
    }

    // W2. The planes of two twisted wheels pass a right angle to each other while the rope runs past the second one. Which side of it the rope
    // is on is then settled only where the rope is clear of it on both, so the length changes only as the end moves. Settled at the right
    // angle, the rope lay on that wheel with 35 degrees at once and was 0.176 m longer.
    [Fact]
    public void ARopeThatRunsPastATwistedWheelIsNotThrownOntoIt()
    {
        var rope = new Rope(new(-1.1f, -1.8f, -.22f), new(2.4f, -.519f, -.6f), new RouteGuide(new(.2f, .5f, .02f), Radius),
            new RouteGuide(new(1.4f, -.1f, -.08f), Radius));
        var before = rope.Commit().TotalLength;
        foreach (var place in Steps(rope.B, new(2.073f, -1.031f, -.539f)))
        {
            var moved = Vector3.Distance(rope.B, place);
            rope.B = place;
            var now = rope.Commit().TotalLength;
            Assert.True(MathF.Abs(now - before) <= moved + .003f,
                string.Create(CultureInfo.InvariantCulture, $"at {place}: {before} m became {now} m"));
            before = now;
        }
    }

    /// <summary>The end is lifted off the second of two wheels, led round it or not, and brought down again.</summary>
    public static TheoryData<bool, float> Returns() => new()
    {
        // Touched again where it was left: over both wheels, with a quarter turn on each and all three straight pieces.
        { false, 7f + MathF.PI * Radius },
        // Led half round the line of the wheels first, the end comes from below: the rope crosses between the wheels, as in W1.
        { true, 4f + MathF.Sqrt(9f - .64f) + 2f * Radius * (MathF.PI / 2f + MathF.Asin(.8f / 3f)) }
    };

    // W2. A wheel that is touched again takes its side from where the rope then is. With the side that it was left with, the rope that was
    // led round would be 0.107 m too short: as long as over both wheels.
    [Theory]
    [MemberData(nameof(Returns))]
    public void AWheelThatIsTouchedAgainTakesItsSideFromWhereTheRopeIs(bool round, float expected)
    {
        var rope = new Rope(new(-Radius, -2f, 0f), new(3f + Radius, -2f, 0f), new RouteGuide(Vector3.Zero, Radius),
            new RouteGuide(new(3f, 0f, 0f), Radius));
        var high = new Vector3(6f, 3f, 0f);
        var ring = Enumerable.Range(1, 40).Select(i => MathF.SinCos(MathF.PI * i / 40)).Select(at => new Vector3(6f, 3f * at.Cos, 3f * at.Sin));
        Vector3[] corners = round
            ? [rope.B, new(6f, -2f, 0f), high, .. ring, new(6f, 2f, 0f), new(3f + Radius, 2f, 0f)]
            : [rope.B, new(6f, -2f, 0f), high, new(6f, -2f, 0f), rope.B];
        var length = 0f;
        foreach (var (from, to) in corners.Zip(corners.Skip(1)))
            foreach (var place in Steps(from, to))
            {
                rope.B = place;
                length = rope.Commit().TotalLength;
            }
        Assert.Equal(expected, length, .001f);
    }

    public static TheoryData<int, bool> Routes() => new()
    {
        { 1, false }, { 1, true }, { 2, false }, { 2, true }, { 3, false }, { 3, true }
    };

    // W3. A pull is how much shorter the rope gets for each metre that a point moves. Measured over 2 mm to either side, 200 layouts each.
    // The f32 length is good to about 4 µm, so the measurement to .001. The step is short because the plane swings round within centimetres
    // where a wheel's neighbours stand almost opposite each other. A pull that left out the plane's turning, the old law's, is wrong by up to .3.
    [Theory]
    [MemberData(nameof(Routes))]
    public void EveryPullIsTheChangeOfTheLength(int wheels, bool crossed)
    {
        var random = new Random(17 * wheels + (crossed ? 1 : 0));
        float Next(float low, float high) => low + (high - low) * random.NextSingle();
        for (var layout = 0; layout < 200; layout++)
        {
            var guides = Enumerable.Range(0, wheels).Select(i =>
                new RouteGuide(new(2.5f * i, Next(-.5f, .5f), Next(-.8f, .8f)), Next(.2f, .6f))).ToArray();
            var marks = Enumerable.Range(0, wheels).Select(i => crossed && i % 2 == 1 ? -Vector3.UnitY : Vector3.UnitY).ToArray();
            var a = new Vector3(Next(-2f, -.8f), Next(-2f, -1f), Next(-1.5f, 1.5f));
            var b = new Vector3(2.5f * (wheels - 1) + Next(.8f, 2f), crossed && wheels % 2 == 0 ? Next(1f, 2f) : Next(-2f, -1f), Next(-1.5f, 1.5f));
            var states = new RouteGuideState[wheels];
            RopeGeometry.Start(a, b, guides, marks, default, states);
            Vector3[] points = [a, .. guides.Select(guide => guide.Centre), b];
            float Length() => RopeGeometry.EvaluateRoute(points[0], points[^1],
                [.. guides.Select((guide, i) => guide with { Centre = points[i + 1] })], states, new()).TotalLength;
            var path = RopeGeometry.EvaluateRoute(a, b, guides, states, new());
            for (var point = 0; point < points.Length; point++)
                foreach (var axis in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
                {
                    var place = points[point];
                    points[point] = place + .002f * axis; var longer = Length();
                    points[point] = place - .002f * axis; var shorter = Length();
                    points[point] = place;
                    var measured = (shorter - longer) / .004f;
                    Assert.True(MathF.Abs(measured - Vector3.Dot(Pull(path, point), axis)) < .01f, string.Create(CultureInfo.InvariantCulture,
                        $"layout {layout}, point {point}, {axis}: pull {Vector3.Dot(Pull(path, point), axis)}, measured {measured}"));
                }
        }
    }

    // W3. The same inside the radius, where the pull is stronger than 1 and the end moves across the wheel.
    [Theory]
    [InlineData(.3f, .1f, .1f)]
    [InlineData(-.2f, .1f, .2f)]
    [InlineData(.05f, -.1f, .05f)]
    [InlineData(0f, .15f, -.3f)]
    public void ThePullInsideTheRadiusIsTheChangeOfTheLength(float x, float y, float z)
    {
        var rope = new Rope(new(x, y, z), new(1.5f, -1.4f, 0f), new RouteGuide(Vector3.Zero, Radius));
        var path = rope.Path();
        for (var point = 0; point < 3; point++)
            foreach (var axis in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
            {
                var place = rope[point];
                rope[point] = place + .002f * axis; var longer = rope.Path().TotalLength;
                rope[point] = place - .002f * axis; var shorter = rope.Path().TotalLength;
                rope[point] = place;
                Assert.Equal((shorter - longer) / .004f, Vector3.Dot(Pull(path, point), axis), .02f);
            }
    }

    /// <summary>A groove .16 m wide and 4 cm deep on a wheel whose axis is Z.</summary>
    private static readonly GuideGroove Groove = new(Vector3.UnitZ, .08f, .04f);

    // The groove. One end is held 1 m over the wheel, and the load hangs 5 cm in front of it, just past the line through both and the centre. The flank pulls the load back. Without a groove
    // the plane turns with the load and the rope pulls it further out: that is the fault of a wheel that lets its rope go by itself.
    [Fact]
    public void AGrooveDrawsALoadBackThatAPlainWheelLetsGo()
    {
        float Forwards(GuideGroove groove) =>
            new Rope(new(-1.2f, 1f, 0f), new(.45f, -.3f, .05f), new RouteGuide(Vector3.Zero, Radius, groove)).Path().PullB.Z;
        Assert.True(Forwards(default) > 0f, "The plain wheel draws the load back.");
        Assert.True(Forwards(Groove) < 0f, "The groove lets the load go.");
    }

    // The groove. Each pull is how much shorter the rope gets, as in W3, for ropes that lie on the flank. A pull without the flank's part would
    // give or take energy as the load swings.
    [Theory]
    [InlineData(-1.2f, 1f, .45f, -1.5f, .05f)]
    [InlineData(-1.2f, 1f, .45f, -1.5f, -.02f)]
    [InlineData(-2.4f, .3f, .4f, -1f, .08f)]
    [InlineData(-.4f, -2f, .4f, -1f, .04f)]
    public void EveryPullOnAFlankIsTheChangeOfTheLength(float ax, float ay, float bx, float by, float bz) =>
        AssertPullsAreTheChangeOfTheLength(new Rope(new(ax, ay, 0f), new(bx, by, bz), new RouteGuide(Vector3.Zero, Radius, Groove)), .01f);

    /// <summary>The held end, and the end that is drawn up to the wheel: inside the circle on which the rope lies, on it, and just outside.</summary>
    public static TheoryData<Vector3, Vector3> EndsAtTheRim() => new()
    {
        { new(-1.2f, -1.5f, 0f), new(.39f, 0f, .04f) }, { new(-1.2f, -1.5f, 0f), new(.3f, .05f, .03f) }, { new(-1.2f, 1f, 0f), new(.2f, -.1f, .05f) },
        { new(-1.2f, 1f, 0f), new(.4f, 0f, .01f) }, { new(-1.2f, 1f, 0f), new(.4f, 0f, .03f) }, { new(-1.2f, 1f, 0f), new(.4f, 0f, .05f) },
        { new(-1.2f, 1f, 0f), new(.41f, -.1f, .05f) }, { new(-1.2f, -1.5f, .1f), new(.42f, .05f, -.04f) }
    };

    // The groove, W2 and W3 for an end that is drawn up to the wheel, a few centimetres aside. Each pull is the change of the length, to .02 as
    // for a plain wheel, and no stronger than the 4.7 of an end inside a plain wheel. failure: with the plane made to hold such an end, a pull
    // was off the change of the length by .2; with the straight piece ending where the plane sees the end, by .06 to .26.
    [Theory]
    [MemberData(nameof(EndsAtTheRim))]
    public void AnEndDrawnUpToAGroovedWheelIsPulledAsTheLengthChangesAndNoHarderThanByAPlainOne(Vector3 held, Vector3 drawn)
    {
        var rope = new Rope(held, drawn, new RouteGuide(Vector3.Zero, Radius, Groove));
        AssertPullsAreTheChangeOfTheLength(rope, .02f);
        Assert.InRange(rope.Path().PullB.Length(), 0f, 4.7f);
    }

    /// <summary>The held end, the free end, and the second of two grooved wheels, which stands out of line with the first.</summary>
    public static TheoryData<Vector3, Vector3, Vector3> WheelsOutOfLine() => new()
    {
        { new(-.9f, -1.5f, 0f), new(2.9f, -1.5f, .3f), new(2.5f, 0f, .3f) },
        { new(-.9f, -1.5f, .05f), new(3.3f, -1.5f, .2f), new(2.5f, .3f, .15f) },
        // The second wheel stands beyond the 11.5 degrees that a groove holds.
        { new(-.9f, -1.5f, 0f), new(2.9f, -1.5f, .9f), new(2.5f, 0f, .7f) }
    };

    // The groove, W3 over two wheels. The piece between the wheels leans sideways, by .3 m, .15 m and .7 m on 2.5 m. failure: a pull that
    // leaves out that lean, as if each wheel's rope lay in the wheel's own plane, is off sideways by .12, .06 and .27 of the tension, and gives
    // or takes energy each time a load swings. Not judged here: on which height of its flank the rope lies on the other wheel. In these
    // rows that is under 1 mm, and a pull that took the floor for it would be off by only .0001.
    [Theory]
    [MemberData(nameof(WheelsOutOfLine))]
    public void EveryPullOverTwoGroovedWheelsOutOfLineIsTheChangeOfTheLength(Vector3 held, Vector3 free, Vector3 second) =>
        AssertPullsAreTheChangeOfTheLength(new Rope(held, free, new RouteGuide(Vector3.Zero, Radius, Groove), new RouteGuide(second, Radius, Groove)), .01f);

    /// <summary>Measured over 2 mm to either side, as in W3.</summary>
    private static void AssertPullsAreTheChangeOfTheLength(Rope rope, float tolerance)
    {
        var path = rope.Commit();
        for (var point = 0; point < rope.Wheels.Length + 2; point++)
            foreach (var axis in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
            {
                var place = rope[point];
                rope[point] = place + .002f * axis; var longer = rope.Path().TotalLength;
                rope[point] = place - .002f * axis; var shorter = rope.Path().TotalLength;
                rope[point] = place;
                var (measured, pull) = ((shorter - longer) / .004f, Vector3.Dot(Pull(path, point), axis));
                Assert.True(MathF.Abs(measured - pull) < tolerance,
                    string.Create(CultureInfo.InvariantCulture, $"point {point}, {axis}: pull {pull}, measured {measured}"));
            }
    }

    // The groove. In the groove the rope lies on its floor, at the wheel's radius; once it is over the flank it lies on the flank's top, and is
    // as long as over a plain wheel that is larger by the flank's height.
    [Fact]
    public void ARopeLiesOnTheFloorOfTheGrooveOrOverItsFlank()
    {
        float Length(float aside, RouteGuide wheel) => new Rope(new(-1.2f, -1.5f, -aside), new(1.2f, -1.5f, aside), wheel).Path().TotalLength;
        var grooved = new RouteGuide(Vector3.Zero, Radius, Groove);
        Assert.Equal(Length(0f, new(Vector3.Zero, Radius)), Length(0f, grooved), .001f);
        Assert.Equal(Length(1.2f, new(Vector3.Zero, Radius + .04f)), Length(1.2f, grooved), .001f);
    }

    // W3. A rope pulls its ends and its wheels against each other only: a sum that is not zero would drive a machine by itself.
    [Fact]
    public void AllPullsOfARopeTogetherAreZero()
    {
        var path = new Rope(new(-1f, -2f, 1f), new(6f, -1f, -.6f), new RouteGuide(Vector3.Zero, .3f), new RouteGuide(new(2.5f, .3f, .5f), .6f),
            new RouteGuide(new(5f, 0f, -.4f), .2f)).Path();
        Assert.InRange((path.PullA + path.PullB + path.GuidePulls.ToArray().Aggregate(Vector3.Zero, (sum, pull) => sum + pull)).Length(), 0f, 1e-4f);
    }
}
