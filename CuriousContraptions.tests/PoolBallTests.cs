using System.Numerics;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>EL-098 Pool ball on the real Run, one test per acceptance row of docs/planning/elements/EL-098-pool-ball.md section 5.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class PoolBallTests(NativeSceneFixture godot)
{
    private const string Pool = "pool_ball";
    private const float Radius = .2f, BasketballRadius = .34f; // spec section 2

    // A1. Defects: another ball's mass or material copied in; the navy side given a collider or standing proud of the ball. The side's mesh
    // is a closed dome: about half its vertices are its flat face, inside the ball, where it is not seen.
    [Fact]
    public void ItIsOneSmallHardSphereWithOneSidePrintedNavy()
    {
        BallRuns.CompilesAs(Pool, Radius, mass: .4f, restitution: .9f, friction: .2f, rolling: .01f);
        BallRuns.AssertPrinted(godot, Pool, "Visual/Visual_Sphere", ["Visual/Visual_Side"], hidden: .5f);
    }

    // A2. The rebound fraction is the square of the ball's own bounce, less drag: about 0.77 (0.9²) against the Basketball's 0.29 (0.55²).
    // A margin of 0.3 is a peak 0.8 m higher on this fall. Defect: a common ball's bounce copied in → no margin. Both still come to rest
    // inside a 30-second Run.
    [Fact]
    public async Task ItReboundsFarHigherThanABasketballAndRests()
    {
        var pool = await BallRuns.Drop(Pool, Radius, settle: 25 * PlayRun.Hz);
        var basketball = await BallRuns.Drop("ball", BasketballRadius, settle: 15 * PlayRun.Hz);
        Assert.InRange(pool.Fraction, .68f, .84f);
        Assert.True(pool.Fraction >= basketball.Fraction + .3f, $"{pool.Fraction} against the Basketball's {basketball.Fraction}");
        Assert.All([pool, basketball], ball =>
        {
            Assert.InRange(ball.RestHeight, -.001f, .001f);
            Assert.InRange(ball.LastSpeed, 0f, .01f);
            Assert.InRange(ball.LastSpin, 0f, .05f);
        });
    }

    // A3 and A6. A ball rolls off a Ramp into a resting one. Between equal balls the struck one leaves with (1 + e)/2 of the speed and the
    // striker keeps (1 − e)/2, where e is the product of their bounces: 0.905 and 0.095 for Pool balls, 0.65 and 0.35 for Basketballs.
    // Read as they part, because the cloth's friction then changes both speeds. Defect: a dull ball's bounce → the striker follows on at a
    // quarter of the speed or more, as the Basketballs do. A ball beside the line of the shot stays where it is.
    [Fact]
    public async Task AHeadOnHitPassesOnNearlyAllItsSpeedAndLeavesABystanderAlone()
    {
        var pool = await Shot(Pool, Radius);
        Assert.InRange(pool.Struck, .8f, .95f);
        Assert.InRange(pool.Striker, 0f, .2f);
        Assert.InRange(pool.BystanderDrift, 0f, .01f);
        var basketball = await Shot("ball", BasketballRadius);
        Assert.True(basketball.Striker >= .25f, $"the Basketball kept {basketball.Striker}");
        Assert.True(pool.Struck > basketball.Struck + .1f, $"{pool.Struck} against the Basketball's {basketball.Struck}");
    }

    // A4. A Wall returns a ball at the ball's own bounce: 0.9 of its speed, and 0.14 for the Bowling ball.
    [Fact]
    public async Task ACushionReturnsItNearlyAsFast()
    {
        Assert.InRange(await Cushion(Pool, Radius), .8f, .92f);
        Assert.InRange(await Cushion("bowling", .28f), 0f, .3f);
    }

    // A5. Off the same Ramp it leaves no faster than a Basketball, yet four seconds later it is plainly faster (0.3 m/s) and at least its
    // own width further on. Defect: the Basketball's rolling resistance copied in → it is behind, not ahead.
    [Fact]
    public async Task ItRollsFurtherThanABasketball()
    {
        var pool = await BallRuns.RollsOffARamp(Pool, Radius);
        var basketball = await BallRuns.RollsOffARamp("ball", BasketballRadius);
        Assert.True(pool.Leaving < basketball.Leaving + .1f, $"left at {pool.Leaving} against {basketball.Leaving} m/s");
        Assert.True(pool.Later > basketball.Later + .3f, $"later {pool.Later} against {basketball.Later} m/s");
        Assert.True(pool.Beyond > basketball.Beyond + 2 * Radius, $"reached {pool.Beyond} against {basketball.Beyond} m");
        Assert.True(pool.Later < pool.Leaving - .1f, "it must still slow down");
        Assert.InRange(pool.Side, 0f, .05f); // it rolls straight
    }

    // A10. It is too small to seat in the Toy cannon, so a charged cannon refuses to fire it. Defect: a ball as wide as the Basketball → fired.
    // CannonballTests and SoccerBallTests fire their balls from the same cannon.
    [Fact]
    public async Task TheCannonRefusesIt()
    {
        var shot = await CannonballTests.Fire(Pool, powered: true);
        Assert.Equal((false, 0u, 0f, FiniteWorkRequestResult.Unseated), (shot.Seated, shot.Shots, shot.Released, shot.Result));
        Assert.InRange(shot.Speed, 0f, .1f);
    }

    // A7. One 0.4 kg ball is under the default 0.5 kg and two are over it; a 0.4 kg minimum admits one. Defect: a mass of 0.5 kg or more.
    [Theory]
    [InlineData(1, .5f, false)]
    [InlineData(2, .5f, true)]
    [InlineData(1, .4f, true)]
    [InlineData(1, .41f, false)]
    public async Task OneBallLeavesADefaultPlateOffAndTwoSwitchIt(int count, float minimumMass, bool switched) =>
        Assert.Equal(switched, await BallRuns.SwitchesPlate(Pool, Radius, count, minimumMass));

    // A8. Reset puts both balls back at rest, and the shot then plays the same way, saved and loaded or not. A save that gives this fixed
    // preset a parameter is refused.
    [Fact]
    public async Task ResetSaveAndLoadRestoreItAndTheShotRepeats()
    {
        var authored = Table(Pool, Radius);
        Assert.Equal(authored, PlayRun.Reloaded(authored));
        foreach (var construction in new[] { authored, PlayRun.Reloaded(authored) })
        {
            await using var run = await WorkshopIntegrationHarness.Running(construction);
            var (striker, target) = (run.Position(2), run.Position(3));
            var first = await Hit(run, Radius);
            await run.Reset();
            Assert.Equal((striker, target), (run.Position(2), run.Position(3)));
            Assert.Equal((Vector3.Zero, Vector3.Zero), (run.Velocity(2), run.Velocity(3)));
            await run.Run();
            var second = await Hit(run, Radius);
            Assert.InRange(second.Struck, first.Struck - .02f, first.Struck + .02f); // a 2 % change of shot is not seen
            Assert.InRange(second.Struck, .8f, .95f);
        }
        BallRuns.RefusesAnyParameter(Pool);
    }

    /// <summary>A default Ramp turned 10° ending on the bench at x = 0, a ball (2) 1.5 m up it, a resting ball (3) in its path 2.5 m on and
    /// another (4) a metre to the side.</summary>
    private static WorkshopConstruction Table(string part, float radius)
    {
        var (ramp, ball) = BallRuns.UpTheRamp(part, radius);
        var bed = PlayRun.Bench + radius;
        return PlayRun.Scene(ramp, ball, PlayRun.Part(part, 3, new(2.5f, bed, 0)), PlayRun.Part(part, 4, new(2.5f, bed, 1)));
    }

    /// <summary>Runs until the pair parts: the speeds of the struck ball and the striker, as shares of the striker's speed just before.</summary>
    private static async Task<(float Struck, float Striker)> Hit(WorkshopIntegrationHarness run, float radius)
    {
        var arriving = 0f;
        Assert.True(await run.Until(10 * PlayRun.Hz, () =>
        {
            if (run.Velocity(3).X < .01f) arriving = run.Velocity(2).X;
            return run.Velocity(3).X >= .01f && Vector3.Distance(run.Position(2), run.Position(3)) > 2 * radius + .001f;
        }), "the pair never met and parted");
        Assert.InRange(arriving, 1f, 3f);
        return (run.Velocity(3).X / arriving, run.Velocity(2).X / arriving);
    }

    private static async Task<(float Struck, float Striker, float BystanderDrift)> Shot(string part, float radius)
    {
        await using var run = await WorkshopIntegrationHarness.Running(Table(part, radius));
        var side = run.Position(4);
        var (struck, striker) = await Hit(run, radius);
        await run.Advance(5 * PlayRun.Hz);
        return (struck, striker, (run.Position(4) - side).Length());
    }

    /// <summary>A ball rolls off the Ramp square into a Wall standing 2.5 m on: its speed as it leaves, as a share of its speed before.</summary>
    private static async Task<float> Cushion(string part, float radius)
    {
        var (ramp, ball) = BallRuns.UpTheRamp(part, radius);
        await using var run = await PlayRun.Running(ramp, ball, PlayRun.Part("wall", 3, new(2.5f, .5f, 0), PlayRun.Turn(Vector3.UnitY, 90)));
        var arriving = 0f;
        Assert.True(await run.Until(10 * PlayRun.Hz, () =>
        {
            if (run.Velocity(2).X > 0) arriving = run.Velocity(2).X;
            return run.Position(2).X > 1 && run.Velocity(2).X < 0;
        }), "it never came back from the Wall");
        return -run.Velocity(2).X / arriving;
    }
}
