using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>EL-091 Cannonball on the real Run, one test per acceptance row of docs/planning/elements/EL-091-cannonball.md section 5.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class CannonballTests(NativeSceneFixture godot)
{
    private const string Iron = "cannonball";
    private const float Radius = .32f, Mass = 6f; // spec section 2

    // A1. Defects: a light ball's mass or bounce copied in; the band given a collider or standing proud of the ball. A fall fraction of
    // 0.05 is a 13 cm hop on this fall; 0.08² predicts under 2 cm.
    [Fact]
    public async Task ItIsOneHeavySphereWithAPrintedBandAndItBarelyRebounds()
    {
        BallRuns.CompilesAs(Iron, Radius, Mass, restitution: .08f, friction: .3f, rolling: .02f);
        BallRuns.AssertPrinted(godot, Iron, "Visual/Visual_Sphere", "Visual/Visual_Band");
        var drop = await BallRuns.Drop(Iron, Radius, settle: 5 * PlayRun.Hz);
        Assert.InRange(drop.Fraction, 0f, .05f);
        Assert.InRange(drop.RestHeight, -.001f, .001f);
        Assert.InRange(drop.LastSpeed, 0f, .01f);
        Assert.InRange(drop.LastSpin, 0f, .05f);
    }

    // A2. The default Toy cannon, 3 m up, fires it over the bench. Its whole charge moves six times the mass, so it leaves plainly slower
    // than the Basketball (6 against 12 m/s) but still flies: from the level barrel 3 m of fall takes 0.8 s, over 4 m at 5.9 m/s; from
    // 45° it clears the mouth and lands over 4 m on. It never carries more energy than the store released (0.1 J is a hundredth of a
    // second of charge). Defects: a push of only charge ÷ target speed → 1.6 m/s, 1.2 m level and stuck in the barrel at 45°; a launcher
    // that sets a speed whatever the mass → as fast as the Basketball.
    [Theory]
    [InlineData(0f)]
    [InlineData(45f)]
    public async Task TheCannonThrowsItAUsefulDistanceButSlowerThanABasketball(float degrees)
    {
        var iron = await Shoot(Iron, degrees);
        var light = await Shoot("ball", degrees);
        Assert.InRange(iron.Speed, 1f, .7f * light.Speed);
        Assert.True(iron.Distance > 3.5f, $"it was {iron.Distance} m past the mouth when it came down to the bench");
        Assert.InRange(.5f * Mass * iron.Speed * iron.Speed, 0f, iron.Released + .1f);
    }

    // A2 controls. Without charge it stays seated and still, and the request is refused as uncharged. The Bowling ball and the Tennis ball
    // are too narrow for the chamber, so neither seats and the request is refused for that. Defect: a Cannonball of the Bowling ball's
    // 0.56 m width → never fires.
    [Theory]
    [InlineData(Iron, false, true, FiniteWorkRequestResult.Uncharged)]
    [InlineData("bowling", true, false, FiniteWorkRequestResult.Unseated)]
    [InlineData("tennis", true, false, FiniteWorkRequestResult.Unseated)]
    public async Task AnUnchargedCannonOrANarrowBallIsNotFired(string part, bool powered, bool seated, FiniteWorkRequestResult refusal)
    {
        var shot = await Fire(part, powered);
        Assert.Equal((seated, 0u, 0f, refusal), (shot.Seated, shot.Shots, shot.Released, shot.Result));
        Assert.InRange(shot.Speed, 0f, .1f);
    }

    // A3. The default Bumper kicks it by the same contact work: plainly faster than it bounces off a Bumper of no strength (1 m/s), and
    // plainly slower than the Basketball, which reaches the Bumper's full 8 m/s while 32 J bring 6 kg to about 3.3 m/s. Defect: a kick
    // that ignores mass → the two leave alike.
    [Fact]
    public async Task TheBumperMovesItThroughTheSameContactWorkMoreSlowly()
    {
        var iron = await Kick(Iron, Radius, strength: 8f);
        var idle = await Kick(Iron, Radius, strength: 0f);
        var light = await Kick("ball", .34f, strength: 8f);
        Assert.InRange(idle, 0f, 1f);
        Assert.True(iron > idle + 1f, $"kicked {iron} m/s, bounced {idle} m/s");
        Assert.InRange(iron / light, 0f, .6f);
    }

    // A4. It rolls off a 10° Ramp, runs at least a ball width along the bench and slows. Control: it does not start on the level.
    [Fact]
    public async Task ItRollsDownARampAndSlowsOnTheBench()
    {
        var roll = await BallRuns.RollsOffARamp(Iron, Radius);
        Assert.True(roll.Beyond >= 2 * Radius, $"ended {roll.Beyond} m past the ramp");
        Assert.True(roll.Later < roll.Leaving - .1f, $"left at {roll.Leaving} m/s, later {roll.Later} m/s");
        Assert.InRange(roll.Side, 0f, .05f);
        await using var level = await PlayRun.Running(PlayRun.Part(Iron, 1, new(0, PlayRun.Bench + Radius, 0)));
        Assert.InRange((await level.Motion(1, 5 * PlayRun.Hz)).Drift, 0f, .01f);
    }

    // A5. Reset puts it back above the cannon, and the next Run fires it again, saved and loaded or not. A save that gives this fixed
    // preset a parameter is refused.
    [Fact]
    public async Task ResetSaveAndLoadRestoreItAndASecondRunLaunchesAgain()
    {
        var authored = Loaded(Iron, powered: true);
        Assert.Equal(authored, PlayRun.Reloaded(authored));
        foreach (var construction in new[] { authored, PlayRun.Reloaded(authored) })
        {
            await using var run = await WorkshopIntegrationHarness.Running(construction);
            var start = run.Position(2);
            Assert.Equal(1u, (await Fired(run)).Shots);
            await run.Reset();
            Assert.Equal((start, Vector3.Zero), (run.Position(2), run.Velocity(2)));
            await run.Run();
            var again = await Fired(run);
            Assert.Equal(1u, again.Shots);
            Assert.True(again.Speed > 1f, $"the second shot left at {again.Speed} m/s");
        }
        BallRuns.RefusesAnyParameter(Iron);
    }

    /// <summary>The upright default Toy cannon with its clock and battery (CannonIntegrationTests), and this ball above its mouth.</summary>
    private static WorkshopConstruction Loaded(string part, bool powered)
    {
        var fixture = CannonIntegrationTests.Vertical(powered);
        return fixture with
        {
            Instances = new([.. fixture.Instances.Select(i => i.Id == new GpuBodyId(2) ? PlayRun.Part(part, 2, new(0, 5, 0)) : i)]),
        };
    }

    /// <summary>One shot of a default Toy cannon 3 m up, its barrel turned up by this angle and this ball in it: the ball's speed as
    /// it passes the mouth (0.55 m from the middle), 0 if it never does, how far past the mouth it is when it has come down to the bench
    /// or two seconds have passed, and the work the store released.</summary>
    private static async Task<(float Speed, float Distance, float Released)> Shoot(string part, float degrees)
    {
        var turn = PlayRun.Turn(Vector3.UnitZ, degrees);
        var origin = new Vector3(0, 3, 0);
        await using var run = await WorkshopIntegrationHarness.Running(PlayRun.Wired(
            [PlayRun.Part("cannon", 1, origin, turn), PlayRun.Part(part, 2, origin), PlacedParts.Clock(new(3), -4, 3, 0, 0, 0, 0, 1, 3f),
                PlacedParts.Battery(new(4), -7, 3, 0)], PlayRun.Supply(4, 3), PlayRun.Signal(3, 1), PlayRun.Supply(4, 1)));
        var mouth = origin + Vector3.Transform(.55f * Vector3.UnitX, turn);
        Assert.True(await run.Until(4 * PlayRun.Hz, () => run.Committed.FiniteWorkActuators[0].OccurrenceCount == 1), "it never fired");
        var speed = 0f;
        await run.Until(2 * PlayRun.Hz, () =>
        {
            if (speed == 0f && Vector3.Dot(run.Position(2) - mouth, mouth - origin) > 0f) speed = run.Velocity(2).Length();
            return run.Position(2).Y < PlayRun.Bench + .5f;
        });
        return (speed, run.Position(2).X - mouth.X, run.Committed.EnergyStores[0].Released.Value);
    }

    /// <summary>One shot of a cannon loaded with this ball.</summary>
    internal static async Task<(bool Seated, uint Shots, float Speed, float Released, FiniteWorkRequestResult Result)> Fire(string part, bool powered)
    {
        await using var run = await WorkshopIntegrationHarness.Running(Loaded(part, powered));
        return await Fired(run);
    }

    /// <summary>The first shot of a two-second clock: whether the ball was seated when it was requested, the shots by half a second later,
    /// the greatest upward speed of the ball since the request, the work the store released and the request's result.</summary>
    private static async Task<(bool Seated, uint Shots, float Speed, float Released, FiniteWorkRequestResult Result)> Fired(WorkshopIntegrationHarness run)
    {
        await run.Advance(2 * PlayRun.Hz);
        var seated = run.Committed.ChamberRegions[0].Phase == ChamberPhase.Seated;
        var speed = 0f;
        await run.Until(PlayRun.Hz / 2, () =>
        {
            speed = MathF.Max(speed, run.Velocity(2).Y);
            return false;
        });
        var cannon = run.Committed.FiniteWorkActuators[0];
        return (seated, cannon.OccurrenceCount, speed, run.Committed.EnergyStores[0].Released.Value, Assert.NotNull(cannon.LastResult));
    }

    /// <summary>A ball falls 2 m onto a Bumper: its greatest upward speed in the tenth of a second after the hit.</summary>
    private static async Task<float> Kick(string part, float radius, float strength)
    {
        const float bumperRadius = .65f;
        await using var run = await PlayRun.Running(PlacedParts.Bumper(new(1), 0, 2, 0, strength), PlayRun.Part(part, 2, new(0, 4 + bumperRadius + radius, 0)));
        Assert.True(await run.Until(5 * PlayRun.Hz, () => run.Velocity(2).Y > 0), "it never left the Bumper");
        var speed = run.Velocity(2).Y;
        await run.Until(PlayRun.Hz / 10, () =>
        {
            speed = MathF.Max(speed, run.Velocity(2).Y);
            return false;
        });
        return speed;
    }
}
