using System.Numerics;

namespace CuriousContraptions.Tests;

/// <summary>EL-077 Soccer ball on the real Run, one test per acceptance row of docs/planning/elements/EL-077-soccer-ball.md section 5.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class SoccerBallTests(NativeSceneFixture godot)
{
    private const string Soccer = "soccer";
    private const float Radius = .32f; // spec section 2

    // A1. Defects: another ball's mass or material copied in; a pentagon given a collider (a second collider row); a pentagon standing
    // proud of the ball or sunk into it.
    [Fact]
    public void ItIsOneLightSphereWithPentagonsPrintedOnIt()
    {
        BallRuns.CompilesAs(Soccer, Radius, mass: .45f, restitution: .65f, friction: .3f, rolling: .03f);
        BallRuns.AssertPrinted(godot, Soccer, "Visual/Visual_Sphere", [.. Enumerable.Range(0, 12).Select(i => $"Visual/Patch_{i}")], hidden: 0f);
    }

    // A2. The rebound fraction is the square of the ball's own bounce, less drag: about 0.39 (0.65²), 0.30 for the Basketball (0.55²) and
    // 0.02 for the Bowling ball. A 0.06 margin is a 16 cm higher peak on this 2.7 m fall, which a player sees. Defect: the Basketball's
    // bounce copied in → no margin.
    [Fact]
    public async Task ItReboundsHigherThanTheBasketballAndTheBowlingBallAndRests()
    {
        var soccer = await BallRuns.Drop(Soccer, Radius, settle: 15 * PlayRun.Hz);
        var basketball = await BallRuns.Drop("ball", .34f, settle: 15 * PlayRun.Hz);
        var bowling = await BallRuns.Drop("bowling", .28f, settle: 15 * PlayRun.Hz);
        Assert.InRange(soccer.Fraction, .36f, .45f);
        Assert.True(soccer.Fraction >= basketball.Fraction + .06f, $"{soccer.Fraction} against the Basketball's {basketball.Fraction}");
        Assert.True(basketball.Fraction >= bowling.Fraction + .06f, $"{basketball.Fraction} against the Bowling ball's {bowling.Fraction}");
        // At rest: on the bench within a millimetre, neither moving nor spinning visibly for its last second.
        Assert.InRange(soccer.RestHeight, -.001f, .001f);
        Assert.InRange(soccer.LastSpeed, 0f, .01f);
        Assert.InRange(soccer.LastSpin, 0f, .05f);
    }

    // A3. One 0.45 kg ball is under the default 0.5 kg and two are over it; at a 0.45 kg minimum one ball is enough. Defect: a mass of
    // 0.5 kg or more → the first case switches.
    [Theory]
    [InlineData(Soccer, Radius, 1, .5f, false)]
    [InlineData(Soccer, Radius, 2, .5f, true)]
    [InlineData("bowling", .28f, 1, .5f, true)]
    [InlineData(Soccer, Radius, 1, .45f, true)]
    [InlineData(Soccer, Radius, 1, .46f, false)]
    public async Task OneBallLeavesADefaultPlateOffAndTwoOrAHeavyBallSwitchIt(string part, float radius, int count, float minimumMass, bool switched) =>
        Assert.Equal(switched, await BallRuns.SwitchesPlate(part, radius, count, minimumMass));

    // A4. It rolls off a 10° Ramp, runs at least one ball width along the bench and slows. Control: on the level bench it does not start by
    // itself. Defects: a ball that sticks, that never slows, or that creeps on the level.
    [Fact]
    public async Task ItRollsDownARampAndSlowsOnTheBench()
    {
        var roll = await BallRuns.RollsOffARamp(Soccer, Radius);
        Assert.True(roll.Beyond >= 2 * Radius, $"ended {roll.Beyond} m past the ramp");
        Assert.True(roll.Later < roll.Leaving - .1f, $"left at {roll.Leaving} m/s, later {roll.Later} m/s");
        Assert.InRange(roll.Side, 0f, .05f); // it rolls straight: a flush print does not steer it
        await using var level = await PlayRun.Running(PlayRun.Part(Soccer, 1, new(0, PlayRun.Bench + Radius, 0)));
        Assert.InRange((await level.Motion(1, 5 * PlayRun.Hz)).Drift, 0f, .01f);
    }

    // A5. A Receiver catches it, and not when it is 3 m to the side.
    [Theory]
    [InlineData(0f, true)]
    [InlineData(3f, false)]
    public async Task AReceiverCatchesItOnlyWhenItFallsIn(float shift, bool captured) =>
        Assert.Equal(captured, await BallRuns.ReceiverCaptures(Soccer, shift));

    // A5. Reset returns the placed pose at rest, a saved and loaded ball is the same part and falls the same way, and a save that gives this
    // fixed preset a parameter is refused.
    [Fact]
    public async Task ResetSaveAndLoadRestoreIt()
    {
        var turn = PlayRun.Turn(Vector3.UnitX, 30f);
        var authored = PlayRun.Scene(PlayRun.Part(Soccer, 1, new(1, 3, -2), turn));
        Assert.Equal(authored, PlayRun.Reloaded(authored));
        foreach (var construction in new[] { authored, PlayRun.Reloaded(authored) })
        {
            await using var run = await WorkshopIntegrationHarness.Running(construction);
            await run.Advance(PlayRun.Hz);
            Assert.True(run.Position(1).Y < 2.5f);
            await run.Reset();
            Assert.Equal(new Vector3(1, 3, -2), run.Position(1));
            Assert.Equal(Vector3.Zero, run.Velocity(1));
            Assert.InRange(MathF.Abs(Quaternion.Dot(turn, run.Rotation(1))), .9999f, 1.0001f); // under 2° of turn
            await run.Run();
            await run.Advance(PlayRun.Hz);
            Assert.True(run.Position(1).Y < 2.5f);
        }
        BallRuns.RefusesAnyParameter(Soccer);
    }
}
