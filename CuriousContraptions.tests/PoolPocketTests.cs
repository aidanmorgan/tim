using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>EL-099 Pool pocket on the real Run, one test per acceptance row of docs/planning/elements/EL-099-pool-pocket.md section 5. The
/// table is four Walls laid flat around the pocket, and shots roll down two Ramps onto it.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class PoolPocketTests(NativeSceneFixture godot)
{
    private const float Table = 1f; // the table's top, metres above the scene origin
    private const float Pool = .2f, Tennis = .25f, Basketball = .34f; // ball radii

    // A1. A slow shot drops in, comes to rest on the cup's floor and is pocketed once. Defect: a sensed volume that misses a ball on the
    // floor, or a floor or wall out of place, which leaves it elsewhere. Two centimetres admits no other resting place in the cup.
    [Fact]
    public async Task ABallThatDropsInAndSettlesIsPocketed()
    {
        await using var run = await PlayRun.Running([.. Setting(), Shot(8, .5f)]);
        Assert.True(await run.Until(10 * PlayRun.Hz, () => run.Captured(8)), $"not pocketed; at {Local(run, 8)}");
        await run.Advance(3 * PlayRun.Hz);
        Assert.InRange(Local(run, 8).Y, -.42f, -.38f);
        Assert.Single(run.Of(SimulationEventKind.Captured));
    }

    // A2. The named outcome: a ball beside the hole is not pocketed, on the table or on the top of the pocket's own wall 0.055 m from the
    // edge, in the run that pockets the ball in the hole. That ball starts in the hole's mouth, clear of the one on the wall. Defect: a
    // volume that reaches past the hole or up to the rim.
    [Fact]
    public async Task ABallBesideTheOpeningIsNotPocketed()
    {
        await using var run = await PlayRun.Running([.. Setting(), Ball("pool_ball", 8, 0, -.15f, 0), Ball("pool_ball", 9, .285f, Pool, 0),
            Ball("pool_ball", 10, -.7f, Pool, 0)]);
        Assert.True(await run.Until(5 * PlayRun.Hz, () => run.Captured(8)), "control: the ball in the hole is pocketed");
        await run.Advance(3 * PlayRun.Hz);
        Assert.False(run.Captured(9) || run.Captured(10));
        Assert.InRange(Vector3.Distance(Local(run, 9), new(.285f, Pool, 0)), 0f, .01f);
        Assert.InRange(Vector3.Distance(Local(run, 10), new(-.7f, Pool, 0)), 0f, .01f);
    }

    // A3. At every speed a ball is pocketed exactly when it ends in the cup. The slowest shot must drop and the fastest must cross. Defect: a
    // pocket that captures a ball flying over it, or a hole that catches every ball.
    [Theory]
    [InlineData(.5f, .6f)]
    [InlineData(1.8f, 1.5f)]
    [InlineData(7.4f, 3f)]
    public async Task OnlyABallPhysicallyInTheCupIsEverPocketed(float up, float atLeast)
    {
        await using var run = await PlayRun.Running([.. Setting(), Shot(8, up)]);
        Assert.True(await run.Until(10 * PlayRun.Hz, () => Local(run, 8).X > -.35f), "the shot never reached the hole");
        Assert.True(run.Velocity(8).X > atLeast, $"arrived at {run.Velocity(8).X} m/s");
        await run.Advance(5 * PlayRun.Hz);
        var at = Local(run, 8);
        var inCup = at.Y < -.2f && MathF.Abs(at.X) < .23f && MathF.Abs(at.Z) < .23f;
        Assert.True(run.Captured(8) == inCup, $"captured {run.Captured(8)} at {at}");
        if (up < 1) Assert.True(inCup, $"the slow shot ended at {at}");
        if (up > 7) Assert.True(at.X > .35f, $"the fast shot ended at {at}");
    }

    // A4. A ball wider than the hole stays on its rim, set down on it or rolled onto it, and is not pocketed. Defect: a hole that admits the
    // Tennis ball, or a volume so high that a ball sagging into the hole reaches it.
    [Theory]
    [InlineData("tennis", Tennis, .05f, .5f)]
    [InlineData("ball", Basketball, .2f, 2f)]
    public async Task ABallTooLargeForTheOpeningStaysOut(string part, float radius, float above, float up)
    {
        await using var run = await PlayRun.Running([.. Setting(), Ball(part, 8, 0, radius, 0)]);
        await run.Advance(5 * PlayRun.Hz);
        Assert.True(Local(run, 8).Y >= above, $"rests at {Local(run, 8)}");
        Assert.InRange(run.Velocity(8).Length(), 0f, .01f);
        Assert.False(run.Captured(8));
        await using var rolled = await PlayRun.Running([.. Setting(), Shot(8, up, part, radius)]);
        var lowest = float.MaxValue;
        await rolled.Until(8 * PlayRun.Hz, () =>
        {
            if (Local(rolled, 8).X > -.35f) lowest = MathF.Min(lowest, Local(rolled, 8).Y);
            return false;
        });
        Assert.InRange(lowest, above, 1f); // it reached the hole and never went in
        Assert.False(rolled.Captured(8));
    }

    // A5. The cup holds one ball: a second one rolled at it is never pocketed, whether it stops on the first or runs on. Defect: a volume
    // that counts a ball by its lowest point, which would pocket a ball standing on another.
    [Fact]
    public async Task ASecondBallIsNotPocketedOnTopOfTheFirst()
    {
        await using var run = await PlayRun.Running([.. Setting(), Ball("pool_ball", 8, 0, -.4f, 0), Ball("pool_ball", 9, .03f, 0, .03f)]);
        await run.Advance(10 * PlayRun.Hz);
        Assert.True(run.Captured(8), "control: the first ball is pocketed");
        Assert.False(run.Captured(9));
        Assert.InRange(Local(run, 9).Y, -.1f, .02f); // it stands on the first
        Assert.Single(run.Of(SimulationEventKind.Captured));
    }

    // A6. A pocket whose capture is off still holds the ball. Defect: a participation choice that is not read, or one that removes the cup.
    [Fact]
    public async Task ADisabledPocketStillHoldsTheBallButReportsNothing()
    {
        await using var run = await PlayRun.Running([.. Setting(("capture_participation", 0)), Ball("pool_ball", 8, 0, Pool, 0)]);
        await run.Advance(5 * PlayRun.Hz);
        Assert.InRange(Local(run, 8).Y, -.42f, -.38f);
        Assert.False(run.Captured(8));
        Assert.Empty(run.Of(SimulationEventKind.Captured));
    }

    // A7. Each setting is refused one step outside its range, and so is a sensing margin, which this pocket does not offer.
    [Fact]
    public void ParametersOutsideTheirRangesAreRefused()
    {
        (string Key, float Value)[] admitted = [("capture_speed_limit", 1.125f), ("capture_dwell", 1f / 1024), ("capture_participation", 0)];
        PlayRun.Part("pool_pocket", 1, new(0, 3, 0), null, admitted);
        PlayRun.Part("pool_pocket", 1, new(0, 3, 0), null, ("capture_speed_limit", 64), ("capture_dwell", 30), ("capture_participation", 1));
        foreach (var (key, value) in new[] { ("capture_speed_limit", MathF.BitDecrement(1.125f)), ("capture_speed_limit", MathF.BitIncrement(64)),
                     ("capture_dwell", MathF.BitDecrement(1f / 1024)), ("capture_dwell", MathF.BitIncrement(30)), ("capture_participation", 2f) })
            PlayRun.RefusesParameters("pool_pocket", WorkshopSaveRejection.OutOfRange,
                [.. admitted.Select(p => p.Key == key ? (key, value) : p)]);
        PlayRun.RefusesParameters("pool_pocket", WorkshopSaveRejection.OutOfRange, [.. admitted, ("capture_margin", .02f)]);
    }

    // A8. Reset empties the pocket and puts the ball back, and the next shot is pocketed again, saved and loaded or not.
    [Fact]
    public async Task ResetSaveAndLoadClearTheLatchAndTheShotRepeats()
    {
        var authored = PlayRun.Scene([.. Setting(("capture_dwell", .5f)), Shot(8, .5f)]);
        Assert.Equal(authored, PlayRun.Reloaded(authored));
        foreach (var construction in new[] { authored, PlayRun.Reloaded(authored) })
        {
            await using var run = await WorkshopIntegrationHarness.Running(construction);
            var placed = run.Position(8);
            Assert.True(await run.Until(10 * PlayRun.Hz, () => run.Captured(8)));
            await run.Reset();
            Assert.False(run.Captured(8));
            Assert.Equal(placed, run.Position(8));
            await run.Run();
            Assert.False(run.Captured(8));
            Assert.True(await run.Until(10 * PlayRun.Hz, () => run.Captured(8)));
        }
    }

    // The rim and the cloth are printed on the block's top, so nothing stands above the table to stop a ball, and the dark throat is printed
    // on all eight sides of the hole. Defect: a side left bare or facing into the block, which shows wood in the hole.
    [Fact]
    public void TheRimAndClothAreLevelWithTheTableAndTheThroatLinesTheHole()
    {
        BallRuns.AssertPrintedFlat(godot, "pool_pocket", Godot.Vector3.Zero, Godot.Vector3.Up, "Visual/Rim", "Visual/Cloth");
        for (var side = 0; side < 8; side++)
        {
            var (z, x) = MathF.SinCos(side * MathF.PI / 4);
            var outward = new Godot.Vector3(x, 0, z);
            BallRuns.AssertPrintedFlat(godot, "pool_pocket", .23f * outward, -outward, $"Visual/Throat/Side_{side}");
        }
    }

    private static Vector3 Local(WorkshopIntegrationHarness run, ulong id) => run.Position(id) - new Vector3(0, Table, 0);

    private static WorkshopGenericInstance Ball(string part, ulong id, float x, float y, float z) => PlayRun.Part(part, id, new(x, Table + y, z));

    /// <summary>The table with one Pool ball (8) let go a distance up the Ramps.</summary>
    internal static WorkshopConstruction Played(float up) => PlayRun.Scene([.. Setting(), Shot(8, up)]);

    /// <summary>The pocket (1) with its table (2 to 5) and two 4 m Ramps end to end (6 and 7) falling 8° to the table's left edge.</summary>
    private static IWorkshopInstance[] Setting(params (string Key, float Value)[] set) =>
    [
        PlayRun.Part("pool_pocket", 1, new(0, Table, 0), null, set),
        Bed(2, -1.35f, 0, 2, 3), Bed(3, 2.35f, 0, 4, 3), Bed(4, 0, .925f, .7f, 1.15f), Bed(5, 0, -.925f, .7f, 1.15f),
        PlayRun.Part("ramp", 6, OnTheRamp(2, -.09f), Slope, ("length", 4)), PlayRun.Part("ramp", 7, OnTheRamp(6, -.09f), Slope, ("length", 4))
    ];

    private static WorkshopGenericInstance Bed(ulong id, float x, float z, float width, float depth) =>
        PlayRun.Part("wall", id, new(x, Table - .06f, z), PlayRun.Turn(Vector3.UnitX, 90), ("width", width), ("height", depth), ("thickness", .12f));

    private static readonly Quaternion Slope = PlayRun.Turn(Vector3.UnitZ, -8);

    /// <summary>The point a distance up the Ramps from the table's edge and a height off their surface.</summary>
    private static Vector3 OnTheRamp(float up, float off) => new Vector3(-2.35f, Table, 0) + Vector3.Transform(new(-up, off, 0), Slope);

    /// <summary>A ball let go a distance up the Ramps: the longer the distance, the faster the shot.</summary>
    private static WorkshopGenericInstance Shot(ulong id, float up, string part = "pool_ball", float radius = Pool) =>
        PlayRun.Part(part, id, OnTheRamp(up, radius));
}
