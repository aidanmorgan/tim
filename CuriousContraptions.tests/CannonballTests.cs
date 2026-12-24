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
        BallRuns.AssertPrinted(godot, Iron, "Visual/Visual_Sphere", ["Visual/Visual_Band"], hidden: 0f);
        var drop = await BallRuns.Drop(Iron, Radius, settle: 5 * PlayRun.Hz);
        Assert.InRange(drop.Fraction, 0f, .05f);
        Assert.InRange(drop.RestHeight, -.001f, .001f);
        Assert.InRange(drop.LastSpeed, 0f, .01f);
        Assert.InRange(drop.LastSpin, 0f, .05f);
    }

    // A2. The default Toy cannon seats and fires it. Its release impulse is limited by the store, so six times the mass leaves at about a
    // sixth of the Basketball's speed, and it never carries more energy than the store released (0.1 J is a hundredth of a second of
    // charge). Defects: a launcher that sets a speed whatever the mass → ratio 1; a 1 kg Cannonball → ratio 1.
    [Fact]
    public async Task TheCannonLaunchesItFarSlowerThanABasketballWithinTheWorkReleased()
    {
        var iron = await Fire(Iron, powered: true);
        var light = await Fire("ball", powered: true);
        Assert.True(iron.Seated && light.Seated);
        Assert.Equal((1u, 1u), (iron.Shots, light.Shots));
        Assert.True(iron.Speed > 1f, $"it left at {iron.Speed} m/s");
        Assert.InRange(iron.Speed / light.Speed, .1f, .25f);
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

    // A3. The default Bumper kicks it by the same contact work: plainly faster than it bounces off a Bumper of no strength (1 m/s), and far
    // slower than the Basketball, which reaches the Bumper's full 8 m/s. Defect: a kick that ignores mass → the two leave alike.
    [Fact]
    public async Task TheBumperMovesItThroughTheSameContactWorkMoreSlowly()
    {
        var iron = await Kick(Iron, Radius, strength: 8f);
        var idle = await Kick(Iron, Radius, strength: 0f);
        var light = await Kick("ball", .34f, strength: 8f);
        Assert.InRange(idle, 0f, 1f);
        Assert.True(iron > idle + 1f, $"kicked {iron} m/s, bounced {idle} m/s");
        Assert.InRange(iron / light, 0f, .35f);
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
