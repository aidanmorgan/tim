using System.Numerics;

namespace CuriousContraptions.Tests;

/// <summary>The bench is solid where it is drawn and nowhere else (visual design, Workbench): a deck 16.8 m by 9.8 m whose top is at
/// −0.46 m, on a base 17 m by 10 m whose underside is at −0.87 m, with a stud of radius 0.09 m near each corner.</summary>
public sealed class BenchEdgeTests
{
    private const float BaseX = 8.5f, BaseZ = 5f, DeckX = 8.4f, DeckZ = 4.9f, Top = -.46f, Underside = -.87f;
    private static readonly float Radius = LawBalls.Radius(LawBall.Basketball);
    private static readonly float OnDeck = Top + Radius;

    /// <summary>A Basketball on the compiled bench, already moving.</summary>
    private static LawWorld Ball(Vector3 at, Vector3 velocity, Vector3 spin = default)
    {
        var world = PlayRun.Thrown(PlayRun.Scene(PlayRun.Part("ball", 1, at)));
        world.SetVelocity(new(1), velocity, spin);
        return world;
    }

    // Defect: the bench goes on in the air beyond the board, so one second past the edge the ball still stands at −0.12 m. It falls there:
    // ½·9.81·1² = 4.9 m, less the time in which it tips. Control: a ball that rolls as fast along the middle is still on the deck.
    [Theory]
    [InlineData(1, 0)]
    [InlineData(-1, 0)]
    [InlineData(0, 1)]
    [InlineData(0, -1)]
    public void ABallThatRollsOverAnEdgeFallsOffTheBench(float x, float z)
    {
        var outward = new Vector3(x, 0, z);
        var spin = Vector3.Cross(Vector3.UnitY, outward) * (1.5f / Radius);
        var edge = x != 0 ? BaseX : BaseZ;
        var (passed, height) = (0, float.NaN);
        Ball(outward * (edge - 1f) + Vector3.UnitY * OnDeck, outward * 1.5f, spin).Step(3 * PlayRun.Hz, (tick, state) =>
        {
            var at = state[new(1)].Position;
            if (passed == 0 && Vector3.Dot(at, outward) > edge) passed = tick;
            if (passed > 0 && tick == passed + PlayRun.Hz) height = at.Y;
        });
        Assert.True(height < Underside, $"one second after it passed the edge (tick {passed}) the ball is at {height} m");

        var middle = Ball(outward * -1f + Vector3.UnitY * OnDeck, outward * 1.5f, spin).Step(3 * PlayRun.Hz)[new(1)].Position;
        Assert.InRange(middle.Y, OnDeck - .01f, OnDeck + .01f);
    }

    // Defect: the deck is solid to another line than the one where it is drawn. A Domino whose middle is 0.05 m inside the line stands; one
    // whose middle is 0.05 m outside tips over it and is below the base two seconds later. Each is the other's control.
    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    public void ADominoStandsUntilItsMiddleIsPastTheEdge(float x, float z)
    {
        var outward = new Vector3(x, 0, z);
        var edge = x != 0 ? DeckX : DeckZ;
        var turn = PlayRun.Turn(Vector3.UnitY, x != 0 ? 0 : 90);
        Vector3 At(float beyond) => outward * (edge + beyond) + Vector3.UnitY * (Top + .55f);
        var end = PlayRun.Thrown(PlayRun.Scene(PlayRun.Part("domino", 1, At(-.05f), turn), PlayRun.Part("domino", 2,
            At(.05f) + new Vector3(z, 0, x), turn))).Step(2 * PlayRun.Hz);
        Assert.InRange(Vector3.Distance(end[new(1)].Position, At(-.05f)), 0f, .01f);
        Assert.True(end[new(2)].Position.Y < Underside, $"the Domino past the edge is at {end[new(2)].Position}");
    }

    // Defects: below the deck is solid ground without an end, which throws a ball up onto the bench, or the ball passes through the base.
    // At 40 m/s it crosses 0.33 m in a tick, about the base's thickness. Control: a metre below the base the same throw goes on freely,
    // 20 m in half a second.
    [Fact]
    public void AFastBallIsTurnedBackByTheBaseAndFliesFreelyBelowIt()
    {
        var (side, below) = (float.MaxValue, float.MinValue);
        var fromSide = Ball(new(10.5f, -.7f, 0), new(-40, 0, 0)).Step(PlayRun.Hz / 4, (_, state) => side = MathF.Min(side, state[new(1)].Position.X))[new(1)];
        var fromBelow = Ball(new(0, -4, 0), new(0, 40, 0)).Step(PlayRun.Hz / 4, (_, state) => below = MathF.Max(below, state[new(1)].Position.Y))[new(1)];
        Assert.True(side > BaseX && fromSide.Velocity.X > 0, $"from the side the ball came to {side} m and leaves at {fromSide.Velocity}");
        Assert.True(below < Underside && fromBelow.Velocity.Y < 0, $"from below the ball came to {below} m and leaves at {fromBelow.Velocity}");

        var free = Ball(new(10.5f, Underside - 1f - Radius, 0), new(-40, 0, 0)).Step(PlayRun.Hz / 2)[new(1)].Position;
        Assert.InRange(free.X, -10.5f, -8.5f);
    }

    // Defect: what fell off slides and spins out of sight for the rest of the Run and is worked on in every tick. It is at the edge of the
    // world after about 4 s and still about 5 s after that.
    [Fact]
    public void ABallThatFellOffTheBenchComesToRest()
    {
        var ball = Ball(new(BaseX - .5f, OnDeck, 0), new(2, 0, 0), new(0, 10, 0));
        var end = ball.Step(12 * PlayRun.Hz);
        Assert.True(end[new(1)].Position.Y < Underside, $"the ball is still on the bench, at {end[new(1)].Position}");
        Assert.True(end.Asleep(new(1)), $"the ball moves at {end[new(1)].Speed} m/s and spins at {end[new(1)].Angular.Length()} rad/s");
    }

    // Defect: a drawn stud that nothing touches, so the ball rolls straight on. It meets the stud 0.1 m beside its middle: of the way
    // between the two middles, 0.43 m, 0.1 m is aside, so about 0.4 m/s of the 1.5 m/s go aside, some 0.2 m half a second later; a
    // quarter is asked. Control: the same ball clear of the studs keeps its line.
    [Fact]
    public void ABallThatMeetsAStudIsTurnedAside()
    {
        float Aside(float line)
        {
            var spin = new Vector3(0, 0, -1.5f / Radius);
            return Ball(new(7, OnDeck, line), new(1.5f, 0, 0), spin).Step(PlayRun.Hz)[new(1)].Position.Z - line;
        }
        Assert.True(Aside(4.4f) < -.05f, $"the stud turned the ball {Aside(4.4f)} m aside");
        Assert.InRange(Aside(2f), -.01f, .01f);
    }
}
