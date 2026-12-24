using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>EL-058 Size grate on the production solver, one test per acceptance row of docs/planning/elements/EL-058-size-grate.md section 5.
/// Heights are read from the plane of the bars' tops.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class SizeGrateTests(NativeSceneFixture godot)
{
    private const string Grate = "size_grate";
    private static readonly Vector3 Middle = new(0, 2, 0);
    private const float Top = .06f, Bowling = .28f, Basketball = .34f, Slot = .74f; // slots are 0.74 m apart at the default opening

    // G1, G2 and G4. A ball drops through a slot wider than itself and is carried by one narrower, at the default opening and at one either
    // side of each ball's own width, and it comes to rest on the bars. Defects: bars out of place; a ball that jitters or creeps on two edges;
    // one that wedges through. 0.10 m above the plane admits no ball that has dropped in.
    [Theory]
    [InlineData("bowling", Bowling, .62f, true)]
    [InlineData("ball", Basketball, .62f, false)]
    [InlineData("bowling", Bowling, .52f, false)]
    [InlineData("ball", Basketball, .64f, false)]
    [InlineData("ball", Basketball, .74f, true)]
    public void TheOpeningDecidesPassageAtEachBall(string part, float radius, float opening, bool passes)
    {
        var (height, speed) = Released(PlayRun.Part(part, 2, Above(.1f, radius)), opening);
        Assert.True(passes ? height < -.5f : height > .1f, $"{part} at {opening} m ended {height} m from the plane");
        if (!passes) Assert.InRange(speed, 0f, .01f);
    }

    // G1's control. A ball that fits is still carried when it comes down square on a bar.
    [Fact]
    public void ABallSquareOnABarStaysOnIt()
    {
        var (height, _) = Released(PlayRun.Part("bowling", 2, Above(Slot / 2, Bowling)), .62f);
        Assert.InRange(height, Bowling - .01f, Bowling + .01f);
    }

    // G3. The named outcome: two Tennis balls of the same part, one 0.56 m across and one 0.66 m, part company at the 0.62 m opening. Defect:
    // anything that decides by the part's name.
    [Theory]
    [InlineData(.28f, true)]
    [InlineData(.33f, false)]
    public void TheSamePartPassesOrIsCarriedByItsRadiusAlone(float radius, bool passes)
    {
        var (height, _) = Released(PlayRun.Part("tennis", 2, Above(0, radius), null, ("radius", radius)), .62f);
        Assert.True(passes ? height < -.5f : height > 0, $"{radius} m ended {height} m from the plane");
    }

    // G5. Pitched 10° the grate sorts: the Basketball rolls off the open ends of the bars while the Bowling ball drops through before them.
    // Level, the Basketball stays. Defect: a head rail at the wrong end, or edges that catch a rolling ball.
    [Fact]
    public void APitchedGrateSortsAStream()
    {
        const float tip = 1.2f;
        var (carried, dropped) = Stream(10);
        Assert.True(carried > tip, $"the Basketball crossed the plane {carried} m along"); // beyond the bars' ends, so not between them
        Assert.True(dropped < tip, $"the Bowling ball crossed the plane {dropped} m along");
        Assert.Equal(float.PositiveInfinity, Stream(0).Carried);

        static (float Carried, float Dropped) Stream(float pitch)
        {
            var turn = PlayRun.Turn(Vector3.UnitX, pitch);
            Vector3 On(float x, float radius) => Middle + Vector3.Transform(new(x, Top + radius + .02f, -.8f), turn);
            var along = (Carried: float.PositiveInfinity, Dropped: float.PositiveInfinity);
            PlayRun.Thrown(PlayRun.Scene(PlayRun.Part(Grate, 1, Middle, turn), PlayRun.Part("ball", 2, On(-Slot, Basketball)),
                PlayRun.Part("bowling", 3, On(0, Bowling)))).Step(15 * PlayRun.Hz, (_, world) =>
            {
                if (Crossed(2) is { } carried) along.Carried = MathF.Min(along.Carried, carried);
                if (Crossed(3) is { } dropped) along.Dropped = MathF.Min(along.Dropped, dropped);

                float? Crossed(ulong id) => Vector3.Transform(world[new(id)].Position - Middle, Quaternion.Inverse(turn)) is { Y: < 0 } at ? at.Z : null;
            });
            return along;
        }
    }

    // G6. A Basketball driven at the bars at 8 m/s, or four times that, does not pass them; without the grate it goes on down.
    [Theory]
    [InlineData(8f, true)]
    [InlineData(32f, true)]
    [InlineData(8f, false)]
    public void AFastOversizeBallDoesNotPassTheBars(float speed, bool grate)
    {
        var ball = PlayRun.Part("ball", 2, Above(.05f, 1));
        var lowest = float.MaxValue;
        PlayRun.Thrown(grate ? PlayRun.Scene(PlayRun.Part(Grate, 1, Middle), ball) : PlayRun.Scene(ball), (2, new(0, -speed, 0)))
            .Step(3 * PlayRun.Hz, (_, world) => lowest = MathF.Min(lowest, world[new(2)].Position.Y - Middle.Y - Top));
        Assert.True(grate ? lowest > 0 : lowest < -.5f, $"reached {lowest} m from the plane");
    }

    // G7. A Receiver under the middle slot catches the ball that passes, and not the one that is carried over it: swapping the two leaves the
    // Receiver empty.
    [Theory]
    [InlineData(0f, Slot, true)]
    [InlineData(Slot, 0f, false)]
    public async Task ThePassedBallIsCapturedBelowAndTheCarriedOneIsNot(float bowling, float basketball, bool captured)
    {
        await using var run = await PlayRun.Running(PlayRun.Part(Grate, 1, Middle), PlayRun.Part("basket", 2, new(0, .5f, 0)),
            PlayRun.Part("ball", 3, Above(basketball, Basketball)), PlayRun.Part("bowling", 4, Above(bowling, Bowling)));
        await run.Advance(8 * PlayRun.Hz);
        ulong[] expected = captured ? [4] : [];
        Assert.Equal(expected, run.Of(SimulationEventKind.Captured).Select(record => record.Other));
        Assert.Equal((false, captured), (run.Captured(3), run.Captured(4)));
    }

    // G8. Reset puts the balls back, and the next Run drops one and carries the other again, at an opening of its own, saved and loaded or not.
    [Fact]
    public async Task ResetAndSaveLoadRestoreTheOpeningAndTheBalls()
    {
        const float opening = .5f, slot = opening + .12f;
        var authored = PlayRun.Scene(PlayRun.Part(Grate, 1, Middle, null, ("opening", opening)), PlayRun.Part("bowling", 2, Above(-slot, Bowling)),
            PlayRun.Part("pool_ball", 3, Above(slot, .2f)));
        Assert.Equal(authored, PlayRun.Reloaded(authored));
        foreach (var construction in new[] { authored, PlayRun.Reloaded(authored) })
        {
            await using var run = await WorkshopIntegrationHarness.Running(construction);
            var (carried, passed) = (run.Position(2), run.Position(3));
            await Sorted(run);
            await run.Reset();
            Assert.Equal((carried, passed), (run.Position(2), run.Position(3)));
            await run.Run();
            await Sorted(run);
        }

        static async Task Sorted(WorkshopIntegrationHarness run)
        {
            await run.Advance(3 * PlayRun.Hz);
            Assert.True(run.Position(2).Y > Middle.Y && run.Position(3).Y < Middle.Y - .5f, $"{run.Position(2)}, {run.Position(3)}");
        }
    }

    // G9 and G10. An opening one step outside 0.3 to 1.2 m, or none, is refused, and the grate takes no wire.
    [Fact]
    public void AnOutOfRangeOpeningAndAnyWireAreRefused()
    {
        foreach (var admitted in new[] { .3f, 1.2f }) PlayRun.Part(Grate, 1, Middle, null, ("opening", admitted));
        foreach (var refused in new[] { MathF.BitDecrement(.3f), MathF.BitIncrement(1.2f) })
            PlayRun.RefusesParameters(Grate, WorkshopSaveRejection.OutOfRange, ("opening", refused));
        PlayRun.RefusesParameters(Grate, WorkshopSaveRejection.NonFinite, ("opening", float.PositiveInfinity));
        PlayRun.RefusesParameters(Grate, WorkshopSaveRejection.OutOfRange);
        var parts = new WorkshopInstances(PlayRun.Part(Grate, 1, Middle), PlacedParts.Lamp(new(2), 3, 2, 0, 0, 0, 0, 1));
        EditRefusal.Is(WorkshopEditRejection.InvalidConnection,
            () => new WorkshopConnections(PlayRun.Signal(1, 2)).Validate(RuntimeTestServices.Core.Supply, parts));
    }

    // G11. The three slots are as wide as the opening and the head rail spans the bars. VisibleSolidColliderTests matches the drawn bars at
    // both limits. A millimetre is far inside any ball's clearance.
    [Theory]
    [InlineData(.3f)]
    [InlineData(.62f)]
    [InlineData(1.2f)]
    public void TheBarsFollowTheOpening(float opening)
    {
        var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
            PlayRun.Scene(PlayRun.Part(Grate, 1, Middle, null, ("opening", opening))), new(1, 2));
        var boxes = scene.Colliders.ToArray().Where(c => c.Body == new GpuBodyId(1)).Select(c => (Left: c.Pose.Translation.X - c.HalfExtents.X,
            Right: c.Pose.Translation.X + c.HalfExtents.X, c.Pose.Translation.Z)).OrderBy(b => b.Left).ToArray();
        var bars = boxes.Where(b => b.Z > -1).ToArray();
        Assert.Equal(4, bars.Length);
        foreach (var (left, right) in bars.Zip(bars.Skip(1))) Assert.InRange(right.Left - left.Right, opening - .001f, opening + .001f);
        var rail = Assert.Single(boxes, b => b.Z < -1);
        Assert.InRange(rail.Left - bars[0].Left, -.001f, .001f);
        Assert.InRange(rail.Right - bars[^1].Right, -.001f, .001f);
    }

    [Fact]
    public void TheGaugeMarkIsPrintedOnTheHeadRail() => BallRuns.AssertPrintedFlat(godot, Grate, new(0, Top, 0), Godot.Vector3.Up,
        "Visual/GaugeMark/Ball", "Visual/GaugeMark/BarLeft", "Visual/GaugeMark/BarRight");

    /// <summary>A point across the bars, a height and 0.3 m more above their tops.</summary>
    private static Vector3 Above(float x, float height) => Middle + new Vector3(x, Top + height + .3f, 0);

    /// <summary>A ball let go above a level grate: its height from the plane five seconds later, and its greatest speed in the fifth second.</summary>
    private static (float Height, float Speed) Released(WorkshopGenericInstance ball, float opening)
    {
        var speed = 0f;
        var end = PlayRun.Thrown(PlayRun.Scene(PlayRun.Part(Grate, 1, Middle, null, ("opening", opening)), ball)).Step(5 * PlayRun.Hz, (tick, world) =>
        {
            if (tick >= 4 * PlayRun.Hz) speed = MathF.Max(speed, (float)world[new(2)].Speed);
        });
        return (end[new(2)].Position.Y - Middle.Y - Top, speed);
    }
}
