using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>A kick that closes a row no payer drives (Multi-Domain §1, release work; Physics Core §5.6 item 5): the kicked ball catches up
/// with a body that was moving away from it, through a contact, an end stop or a rope. The row pushes only once it has closed, so it does
/// no work of its own, and the release pays for all the motion the kick gives.</summary>
public sealed class KickThroughPassiveRowTests(ITestOutputHelper output)
{
    /// <summary>What joins the kicked ball to the body ahead of it.</summary>
    public enum Link { Contact, EndStop, Rope }

    private const float Approach = 2f, Away = 4f, Target = 8f;
    private static readonly LawMaterial Face = new(1f, .1f, 0f, 0f);
    private static readonly LawMaterial Ball = new(.5f, .1f, 0f, 0f);

    private static float Paid(LawState state) => PhysicsGpuAbi.ReadEnergyStores(state.World).Sum(store => store.Released.Value);

    // A 1 kg ball meets a launcher (a static face, target 8 m/s) at 2 m/s and bounces at 1 m/s; a second body is moving away ahead of it at
    // 4 m/s, joined to it by a contact it has just left, by an end stop of a slide or by a rope that the kick pulls taut. No gravity, no
    // friction. The launcher's push is what its store buys on the ball alone, √(1 + 2E) − 1 N·s from E joules and at most the 7 N·s that
    // bring a ball to 8 m/s, plus what the second body holds it back by; nothing else pushes along the line, so the pair's momentum rises
    // by at least that push (2 %; failure: a kick the closing row swallows, which gave the ball almost no speed for almost no
    // energy and still used up the hit). The energy the pair gains is the energy the store pays (2 %; failures: motion nobody paid for;
    // a store paying for motion nobody got), and the store never pays more than it holds. With the second body 20 mm farther on, out of
    // reach of the substep that kicks, the row is still open and the ball leaves as if alone.
    [Theory]
    [InlineData(Link.Contact, 0f, .05f, 32f)]
    [InlineData(Link.Contact, 0f, 1f, 32f)]
    [InlineData(Link.Contact, 0f, 20f, 32f)]
    [InlineData(Link.Contact, .002f, 1f, 32f)]
    [InlineData(Link.Contact, 0f, 1f, 20f)]
    [InlineData(Link.Contact, 0f, 1f, 12f)]
    [InlineData(Link.EndStop, 0f, 1f, 32f)]
    [InlineData(Link.EndStop, .002f, 20f, 32f)]
    [InlineData(Link.Rope, 0f, 1f, 32f)]
    [InlineData(Link.Contact, .02f, 1f, 32f)]
    [InlineData(Link.EndStop, .02f, 1f, 32f)]
    [InlineData(Link.Rope, .02f, 1f, 32f)]
    public void TheStorePaysForAllTheMotionAKickGivesThroughARowItCloses(Link link, float slack, float other, float store)
    {
        var scene = new LawScene(false);
        var owner = scene.StaticBox(new(0f, -.1f, 0f), new(.2f, .1f, .2f), material: Face);
        scene.ContactWork(owner, new(BodyTargetKind.AllDynamic, default), Target, store, .05f, 480);
        var start = new Vector3(0f, .1002f, 0f);
        var kicked = scene.Sphere(start, .1f, 1f, Ball, new(0f, -Approach, 0f), default, 0f, 0f);
        var place = link switch
        {
            Link.Contact => start + new Vector3(0f, .2f + slack, 0f),
            Link.EndStop => start + Vector3.UnitY,
            Link.Rope => start + new Vector3(.25f, -4f, 0f),
            _ => throw new ArgumentOutOfRangeException(nameof(link))
        };
        var ahead = scene.Sphere(place, .1f, other, Ball, new(0f, Away, 0f), default, 0f, 0f);
        if (link == Link.EndStop)
            scene.Prismatic(kicked, ahead, new(Vector3.UnitY, Quaternion.Identity), ConstraintFrame.Identity, -slack, 1f, 0f, 0f,
                ConnectedCollision.Disabled);
        if (link == Link.Rope) scene.Tensile(kicked, ahead, Vector3.Distance(place, start) + slack);

        var end = scene.Admit().Step(1);

        const float bounce = .5f * Approach;
        var paid = Paid(end);
        var gained = Kinetic(end, (kicked, 1f), (ahead, other)) - .5f * (bounce * bounce + other * Away * Away);
        var pushed = end[kicked].Velocity.Y - bounce + other * (end[ahead].Velocity.Y - Away);
        output.WriteLine($"{link}, slack {slack}, {other} kg, {store} J: pushed {pushed} N·s, gained {gained} J, paid {paid} J");
        Assert.True(pushed >= .98f * MathF.Min(Target - bounce, MathF.Sqrt(bounce * bounce + 2f * store) - bounce));
        Assert.Equal(paid, gained, .02f * paid);
        Assert.InRange(paid, 0f, store);
    }

    // The same catch-up with two launchers kicking the ball at once: a groove of two faces sloped 20°, each with its own store. Equal
    // stores each pay all they hold (2 %; failure: 7 J of 8 J), and no store pays more than it holds. The energy the balls gain over the
    // same Run without stores never passes what the stores pay (2 %). The kicked ball keeps at least 90 % of the speed the larger store
    // gives it alone (failure: a kick scaled whole to what the weaker store can pay leaves it 72 % beside 2 J and 56 % beside 0.01 J, a
    // kick a player sees held back).
    [Theory]
    [InlineData(8f, 8f)]
    [InlineData(30f, 2f)]
    [InlineData(2f, 30f)]
    [InlineData(30f, .01f)]
    public void TwoStoresShareWhatAKickGivesThroughAContactItCloses(float left, float right)
    {
        var (motion, kicked, stores) = Groove(left, right);
        var gained = motion - Groove(0f, 0f).Motion;
        var alone = Groove(MathF.Max(left, right), 0f).Kicked;
        output.WriteLine($"stores {left} J and {right} J paid {stores[0]} J and {stores[1]} J, gained {gained} J, {kicked} m/s for {alone} m/s alone");
        Assert.InRange(stores[0], 0f, left);
        Assert.InRange(stores[1], 0f, right);
        if (left == right) Assert.All(stores, paid => Assert.True(paid >= .98f * left));
        Assert.InRange(gained, 0f, 1.02f * (stores[0] + stores[1]));
        Assert.True(kicked >= .9f * alone);
    }

    /// <summary>The kinetic energy (J) of the two 1 kg balls of the groove scene after its first tick, the kicked ball's speed (m/s)
    /// and what each store paid; no launcher where a store is 0.</summary>
    private static (float Motion, float Kicked, float[] Paid) Groove(float left, float right)
    {
        const float radius = .1f, thick = .1f;
        var scene = new LawScene(false);
        var start = new Vector3(0f, .0002f, 0f);
        var kicked = scene.Sphere(start, radius, 1f, Ball, new(0f, -Approach, 0f), default, 0f, 0f);
        var ahead = scene.Sphere(start + new Vector3(0f, 2f * radius, 0f), radius, 1f, Ball, new(0f, Away, 0f), default, 0f, 0f);
        foreach (var (side, store) in new[] { (-1f, left), (1f, right) })
        {
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, side * MathF.PI / 9f);
            var face = scene.StaticBox(-(radius + thick) * Vector3.Transform(Vector3.UnitY, turn), new(.5f, thick, .3f), turn, Face);
            if (store > 0f) scene.ContactWork(face, new(BodyTargetKind.NamedBody, kicked), 20f, store, .05f, 480);
        }
        var end = scene.Admit().Step(1);
        return (Kinetic(end, (kicked, 1f), (ahead, 1f)), (float)end[kicked].Speed,
            [.. PhysicsGpuAbi.ReadEnergyStores(end.World).Select(store => store.Released.Value)]);
    }

    // A ball rolling at 3 m/s along a rough floor it is just leaving at 0.5 m/s, into a launcher leaning 60° over it: the kick presses the
    // ball back on the floor, which closes. The ball is thrown back the way it came, faster than it arrived (failure: the closing floor
    // swallows the kick and the ball leaves at 1.8 m/s), and what it gains over the same hit without a store never passes what the store
    // pays (2 %).
    [Fact]
    public void ALauncherLeaningOverAFloorThrowsBackABallThatIsJustLeavingTheFloor()
    {
        var (thrown, paid) = Corner(32f);
        var (bounced, _) = Corner(0f);
        output.WriteLine($"thrown at {thrown.Velocity}, bounced at {bounced.Velocity}, paid {paid} J");
        Assert.True(thrown.Velocity.X < -3f);
        Assert.InRange(CornerMotion(thrown) - CornerMotion(bounced), 0f, 1.02f * paid);
    }

    private const float CornerRadius = .2f;

    private static float CornerMotion(LawBody ball) =>
        .5f * (float)(ball.Speed * ball.Speed + .4f * CornerRadius * CornerRadius * ball.Spin * ball.Spin);

    private static (LawBody Ball, float Paid) Corner(float store)
    {
        var scene = new LawScene(false);
        var rough = new LawMaterial(1f, .1f, .3f, 0f);
        scene.StaticBox(new(0f, -.1f, 0f), new(5f, .1f, 5f), material: rough);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 6f);
        var start = new Vector3(0f, CornerRadius, 0f);
        var face = scene.StaticBox(start + (CornerRadius + .1005f) * Vector3.Transform(Vector3.UnitX, turn), new(.1f, 1f, 1f), turn, rough);
        if (store > 0f) scene.ContactWork(face, new(BodyTargetKind.AllDynamic, default), Target, store, .05f, 480);
        var ball = scene.Sphere(start, CornerRadius, 1f, new(.6f, .1f, .3f, 0f), new(3f, .5f, 0f), default, 0f, LawScene.Gravity);
        var end = scene.Admit().Step(1);
        return (end[ball], Paid(end));
    }

    // A ball sliding along a floor into a smooth launcher that leans 60° over it: the kick presses the ball on the floor, a neighbour that
    // is not the launcher. A rough floor grips it by what the kick presses: the kick turns the ball the way it rolls off, by over 1 m/s at
    // its edge, and throws it back slower than from a smooth floor (failure: the ball slides off as on ice, however hard the kick presses
    // it). The control, a smooth floor, turns it not at all, and neither ball gains more than the store pays.
    [Fact]
    public void AFloorThatAKickPressesABallOnGripsIt()
    {
        var (rough, smooth) = (Pressed(.4f), Pressed(0f));
        output.WriteLine($"rough floor: turned {rough.Turned} m/s at the edge, thrown {rough.Thrown} m/s, gained {rough.Gained} J of {rough.Paid} J; " +
            $"smooth floor: turned {smooth.Turned}, thrown {smooth.Thrown} m/s, gained {smooth.Gained} J of {smooth.Paid} J");
        Assert.Equal(0f, smooth.Turned, .001f);
        Assert.True(rough.Turned > 1f);
        Assert.InRange(rough.Thrown, 1f, .9f * smooth.Thrown);
        Assert.InRange(rough.Gained, 0f, 1.02f * rough.Paid);
        Assert.InRange(smooth.Gained, 0f, 1.02f * smooth.Paid);
    }

    /// <summary>What a kick adds to the hit without a store: the speed of the ball's edge from turning and the speed it is thrown back at,
    /// its energy, and what the store pays.</summary>
    private static (float Turned, float Thrown, float Gained, float Paid) Pressed(float friction)
    {
        (LawBody Ball, float Paid) Hit(float store)
        {
            var scene = new LawScene(false);
            scene.StaticBox(new(0f, -.1f, 0f), new(5f, .1f, 5f), material: new(0f, .1f, friction, 0f));
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 6f);
            var start = new Vector3(0f, CornerRadius, 0f);
            var face = scene.StaticBox(start + (CornerRadius + .1005f) * Vector3.Transform(Vector3.UnitX, turn), new(.1f, 1f, 1f), turn, Face);
            if (store > 0f) scene.ContactWork(face, new(BodyTargetKind.AllDynamic, default), Target, store, .05f, 480);
            var ball = scene.Sphere(start, CornerRadius, 1f, new(0f, .1f, .4f, 0f), new(3f, 0f, 0f), default, 0f, LawScene.Gravity);
            var end = scene.Admit().Step(1);
            return (end[ball], Paid(end));
        }
        var (kicked, paid) = Hit(32f);
        var (hit, _) = Hit(0f);
        return (CornerRadius * (kicked.Angular.Z - hit.Angular.Z), hit.Velocity.X - kicked.Velocity.X, CornerMotion(kicked) - CornerMotion(hit), paid);
    }

    // A ball rolls down a slope at 2.9 m/s into an upright launcher (target 8 m/s, store 32 J), which pushes it level into the slope. The
    // slope holds the ball, so the same speed takes a larger push than for a free ball. The ball still leaves the launcher at the target
    // speed, or the store is spent (95 %; failure: a push sized for a free ball, which left 8 to 26 J unused), and the store pays for all
    // the ball gains over the same hit without it, 2 %. On a smooth slope nothing is lost to grip, so a 1 kg ball leaves as fast as from a
    // launcher that stands square to the slope (2 %).
    [Theory]
    [InlineData(10f, 1f, 0f)]
    [InlineData(20f, 1f, 0f)]
    [InlineData(30f, 1f, 0f)]
    [InlineData(10f, 1f, .4f)]
    [InlineData(20f, 1f, .4f)]
    [InlineData(30f, 1f, .4f)]
    [InlineData(20f, 4f, .4f)]
    [InlineData(30f, 4f, .4f)]
    public void AnUprightLauncherOnASlopeReachesItsTargetOrSpendsItsStore(float degrees, float mass, float friction)
    {
        const float store = 32f;
        var upright = OnSlope(degrees, mass, friction, store, square: false);
        var square = OnSlope(degrees, mass, friction, store, square: true);
        output.WriteLine($"{degrees}°, {mass} kg, friction {friction}: upright {upright.Ball.Velocity}, gained {upright.Gained} J, paid " +
            $"{upright.Paid} J; square {square.Ball.Velocity}, gained {square.Gained} J, paid {square.Paid} J");
        Assert.True(-upright.Ball.Velocity.X >= .98f * Target || upright.Paid >= .95f * store);
        Assert.InRange(upright.Paid, 0f, store);
        Assert.InRange(upright.Gained, 0f, 1.02f * upright.Paid);
        if (friction == 0f) Assert.True(upright.Ball.Speed >= .98f * square.Ball.Speed);
    }

    // A Basketball rolls down a 4 m Ramp into an upright Bumper that stands just clear of the slope, or on the bench near the Ramp's foot,
    // where the Bumper presses it into the Ramp. It is thrown back the way it came: 0.25 s after the kick it is at least 0.5 m farther
    // from the Bumper, 2 m/s on average (failure: grip kept from the kick stops the ball in the next substep, or most of the store is
    // kept: 0 to 0.15 m).
    [Theory]
    [InlineData(15f, 0f)]
    [InlineData(20f, 0f)]
    [InlineData(10f, 1f)]
    [InlineData(30f, .9f)]
    public void AnUprightBumperThrowsABasketballBackFromASlopeAndFromItsFoot(float degrees, float pastFoot)
    {
        const float radius = .34f, top = .09f, half = 2f, foot = .46f;
        var turn = PlayRun.Turn(Vector3.UnitZ, -degrees);
        Vector3 On(float along, float height) => Vector3.Transform(new(along, top + height, 0f), turn);
        // The Ramp's lower bottom edge stands on the bench.
        var ramp = new Vector3(0f, PlayRun.Bench - Vector3.Transform(new(half, -top, 0f), turn).Y, 0f);
        var tan = MathF.Tan(degrees * MathF.PI / 180f);
        // On the slope the rims of its foot (0.36 m out, 0.46 m down) and of its skirt (0.54 m out, 0.41 m down) just clear the Ramp.
        var place = pastFoot > 0f
            ? new Vector3((ramp + On(half, 0f)).X + pastFoot, PlayRun.Bench + foot, 0f)
            : ramp + On(.6f, 0f) + MathF.Max(foot + .36f * tan, .41f + .54f * tan) * Vector3.UnitY + .0005f * Vector3.UnitY;
        var world = PlayRun.Thrown(PlayRun.Scene(PlayRun.Part("ramp", 1, ramp, turn, ("length", 2f * half)),
            PlayRun.Part("bumper", 2, place), PlayRun.Part("ball", 3, ramp + On(-1.6f, radius + .01f))));
        float Away(LawState state) => Vector3.Distance(state[new(3)].Position, place);
        int? kicked = null;
        float at = 0f, after = 0f;
        world.Step(600, (tick, state) =>
        {
            if (kicked is null && Paid(state) > 0f) (kicked, at) = (tick, Away(state));
            if (tick == kicked + PlayRun.Hz / 4) after = Away(state);
        });
        output.WriteLine($"{degrees}°, {pastFoot} m past the foot: kicked at tick {kicked}, {after - at} m in 0.25 s");
        Assert.NotNull(kicked);
        Assert.True(after - at >= .5f);
    }

    // The slope stands almost upright, 88°, and the launcher presses the ball against it: hardly any of the push can move the ball. It
    // leaves no faster than the launcher's target, the store pays for what little it gains (2 %) and keeps most of what it holds
    // (failure: a push that grows without end to spend the store on a ball that cannot move).
    [Theory]
    [InlineData(0f)]
    [InlineData(.4f)]
    public void ABallPinnedByALauncherIsNotShotAndCostsLittle(float friction)
    {
        const float store = 32f;
        var pinned = OnSlope(88f, 1f, friction, store, square: false);
        output.WriteLine($"friction {friction}: {pinned.Ball.Velocity}, gained {pinned.Gained} J, paid {pinned.Paid} J");
        Assert.True(pinned.Ball.Speed <= Target);
        Assert.InRange(pinned.Paid, 0f, .25f * store);
        Assert.True(pinned.Gained <= 1.02f * pinned.Paid + .001f * store);
    }

    /// <summary>A ball rolling down a slope of <paramref name="degrees"/> into a launcher at its foot, upright or
    /// <paramref name="square"/> to the slope, after one tick: the ball, what it gained over the same hit without the store (J), and what
    /// the store paid.</summary>
    private static (LawBody Ball, float Gained, float Paid) OnSlope(float degrees, float mass, float friction, float store, bool square)
    {
        const float speed = 2.9f;
        (LawBody Ball, float Paid) Hit(float energy)
        {
            var scene = new LawScene(false);
            var ground = new LawMaterial(0f, .1f, friction, 0f);
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -degrees * MathF.PI / 180f);
            Vector3 down = Vector3.Transform(Vector3.UnitX, turn), up = Vector3.Transform(Vector3.UnitY, turn);
            var start = new Vector3(0f, 2f, 0f);
            scene.StaticBox(start - (CornerRadius + .1f) * up, new(5f, .1f, 5f), turn, ground);
            var facing = square ? down : Vector3.UnitX;
            var face = scene.StaticBox(start + (CornerRadius + .1005f) * facing, new(.1f, 1f, 1f), square ? turn : Quaternion.Identity, ground);
            if (energy > 0f) scene.ContactWork(face, new(BodyTargetKind.AllDynamic, default), Target, energy, .05f, 480);
            var ball = scene.Sphere(start, CornerRadius, mass, new(.5f, .1f, friction, 0f), speed * down,
                new(0f, 0f, friction > 0f ? -speed / CornerRadius : 0f), 0f, LawScene.Gravity);
            var end = scene.Admit().Step(1);
            return (end[ball], Paid(end));
        }
        var (kicked, paid) = Hit(store);
        var (bounced, _) = Hit(0f);
        return (kicked, mass * (CornerMotion(kicked) - CornerMotion(bounced)), paid);
    }

    private static float Kinetic(LawState state, params (GpuBodyId Id, float Mass)[] balls) =>
        balls.Sum(ball => .5f * ball.Mass * (float)(state[ball.Id].Speed * state[ball.Id].Speed));
}
