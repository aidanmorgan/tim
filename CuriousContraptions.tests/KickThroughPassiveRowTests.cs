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
    // stores pay equally (2 %; failure: one pays for what both push), and a 2 J store beside a 30 J one pays no more than it holds. The
    // energy the balls gain over the same Run without stores never passes what the stores pay (2 %), and each kick reaches the balls: they
    // gain most of two equal stores and more than twice the smaller of two unequal ones (failure: the kick lost to the closing contact).
    [Theory]
    [InlineData(8f, 8f, 8f)]
    [InlineData(30f, 2f, 4f)]
    public void TwoStoresShareWhatAKickGivesThroughAContactItCloses(float left, float right, float least)
    {
        var (motion, stores) = Groove(left, right);
        var gained = motion - Groove(0f, 0f).Motion;
        output.WriteLine($"stores {left} J and {right} J paid {stores[0]} J and {stores[1]} J, gained {gained} J");
        Assert.InRange(stores[0], 0f, left);
        Assert.InRange(stores[1], 0f, right);
        if (left == right) Assert.Equal(stores[0], stores[1], .02f * stores[0]);
        Assert.InRange(gained, least, 1.02f * (stores[0] + stores[1]));
    }

    /// <summary>The kinetic energy (J) of the two 1 kg balls of the groove scene after its first tick, and what each store paid; no
    /// launcher where a store is 0.</summary>
    private static (float Motion, float[] Paid) Groove(float left, float right)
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
        return (Kinetic(end, (kicked, 1f), (ahead, 1f)), [.. PhysicsGpuAbi.ReadEnergyStores(end.World).Select(store => store.Released.Value)]);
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

    private static float Kinetic(LawState state, params (GpuBodyId Id, float Mass)[] balls) =>
        balls.Sum(ball => .5f * ball.Mass * (float)(state[ball.Id].Speed * state[ball.Id].Speed));
}
