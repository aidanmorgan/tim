using System.Globalization;
using System.Numerics;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>Ropes laid over the tops of upright wheels, as the bench lays them over pulleys: the mark is above each centre.</summary>
internal static class UprightWheels
{
    public static EvaluatedRopeRoute Lay(Vector3 from, Vector3 to, params RouteGuide[] wheels) =>
        RopeGeometry.Lay(from, to, wheels, Enumerable.Repeat(Vector3.UnitY, wheels.Length).ToArray(), new());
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

        public Rope(Vector3 a, Vector3 b, params RouteGuide[] wheels)
        {
            (A, B, Wheels) = (a, b, wheels);
            _states = new RouteGuideState[wheels.Length];
            RopeGeometry.Start(a, b, wheels, Enumerable.Repeat(Vector3.UnitY, wheels.Length).ToArray(), _states);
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
            [Vector3.UnitY, -Vector3.UnitY], workspace);
        var slope = MathF.Asin(.8f / 3f);
        Assert.Equal(4f + MathF.Sqrt(9f - .64f) + 2f * Radius * (MathF.PI / 2f + slope), path.TotalLength, .001f);
        Assert.Equal(RopeTurn.Opposite, workspace.States.Span[0].Turn);
    }

    // W1. The wheel's own axis has no say: the same layout turned by any amount about the hanging leg is as long.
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
    public static TheoryData<string, Vector3, Vector3, Vector3> Lines() => new()
    {
        // The other end is at (1.5, −1.4, 0) or as given; the led end goes from the second place to the third.
        { "exactly through the other leg's direction", new(0f, -2f, 0f), new(0f, -2f, 1f), new(0f, -2f, -1f) },
        { "1 cm beside the other leg's direction", new(0f, -2f, 0f), new(.01f, -2f, 1f), new(.01f, -2f, -1f) },
        { "exactly through the opposite direction", new(-2f, 0f, 0f), new(2f, 0f, 1f), new(2f, 0f, -1f) },
        { "1 cm beside the opposite direction", new(-2f, 0f, 0f), new(2f, .01f, 1f), new(2f, .01f, -1f) },
        { "across the front of the wheel", new(1.5f, -1.4f, 0f), new(-1f, -.1f, .5f), new(1f, -.1f, .5f) },
        { "through the middle of the wheel", new(1.5f, -1.4f, 0f), new(-.7f, .3f, .4f), new(.7f, -.3f, -.4f) },
        { "off the wheel and on again", new(1.5f, -1f, 0f), new(-1.5f, -1f, 0f), new(-1.5f, 2.5f, 0f) }
    };

    // W2. An end moves in steps of 1 mm. The pull is at most 1 outside the radius and 4.7 inside it (contract, section 3), and a rope can grow
    // by no more than step times pull; 0.5 mm is left for the change of the pull within the step. The old law jumped by about 1 m.
    [Theory]
    [MemberData(nameof(Lines))]
    public void ARopeNeverChangesItsLengthByMoreThanItsEndMovesTimesItsPull(string line, Vector3 other, Vector3 from, Vector3 to)
    {
        var rope = new Rope(from, other, new RouteGuide(Vector3.Zero, Radius));
        var steps = (int)MathF.Ceiling(Vector3.Distance(from, to) / .001f);
        var before = rope.Commit();
        for (var i = 1; i <= steps; i++)
        {
            rope.A = Vector3.Lerp(from, to, (float)i / steps);
            var now = rope.Commit();
            var pull = MathF.Max(before.PullA.Length(), now.PullA.Length());
            Assert.True(MathF.Abs(now.TotalLength - before.TotalLength) <= .001f * pull + .0005f,
                string.Create(CultureInfo.InvariantCulture, $"{line}, at {rope.A}: {before.TotalLength} m became {now.TotalLength} m at a pull of {pull}"));
            Assert.InRange(pull, 0f, rope.A.Length() < Radius + .002f ? 4.7f : 1.001f);
            before = now;
        }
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
            RopeGeometry.Start(a, b, guides, marks, states);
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

    // W3. A rope pulls its ends and its wheels against each other only: a sum that is not zero would drive a machine by itself.
    [Fact]
    public void AllPullsOfARopeTogetherAreZero()
    {
        var path = new Rope(new(-1f, -2f, 1f), new(6f, -1f, -.6f), new RouteGuide(Vector3.Zero, .3f), new RouteGuide(new(2.5f, .3f, .5f), .6f),
            new RouteGuide(new(5f, 0f, -.4f), .2f)).Path();
        Assert.InRange((path.PullA + path.PullB + path.GuidePulls.ToArray().Aggregate(Vector3.Zero, (sum, pull) => sum + pull)).Length(), 0f, 1e-4f);
    }
}
