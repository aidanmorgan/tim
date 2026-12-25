using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>EL-216 Capture cradle on the production solver, one test per acceptance row of docs/planning/elements/EL-216-capture-cradle.md
/// section 5. Positions are read from the centre of the cradle's floor. Its end boards' tops, the rim, are 0.30 m above it; its side rails'
/// tops are 0.12 m above it; they enclose 0.62 m.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class CradleTests(NativeSceneFixture godot)
{
    private static readonly Vector3 Cup = new(0, 1, 0);
    private const float Rim = .3f, Inside = .31f, Outside = .39f;

    // A1. A ball that arrives gently stays, below the rim and still. Control: without the cradle the same ball lands on the bench and
    // rolls away. Defect: a bouncy cradle, a missing end or a side rail too low to stop it → it leaves; a floor that keeps it rolling → it
    // is never still.
    [Theory]
    [InlineData("bowling", false)]
    [InlineData("tennis", false)]
    [InlineData("bowling", true)]
    [InlineData("tennis", true)]
    public void AGentleBallSettlesAndStays(string part, bool sideways)
    {
        var held = Arrive(part, 1f, cradle: true, sideways);
        Assert.True(MathF.Abs(held.Position.X) < Inside && MathF.Abs(held.Position.Z) < Inside && held.Position.Y < Rim, $"ended at {held.Position}");
        Assert.InRange(held.Speed, 0, .05);
        var gone = Arrive(part, 1f, cradle: false, sideways).Position;
        Assert.True((sideways ? gone.Z : gone.X) > Outside + .3f, $"control: ended at {gone}");
    }

    // A2. The same ball crossing at 4 m/s is not kept, nor is a Basketball too wide to enter. Defect: a hidden capture radius or attachment.
    [Theory]
    [InlineData("bowling")]
    [InlineData("tennis")]
    [InlineData("ball")]
    public void AnEnergeticBallEscapes(string part)
    {
        var gone = Arrive(part, 4f, cradle: true);
        Assert.True(gone.Position.X > Outside && gone.Position.Y < 0, $"ended at {gone.Position}");
    }

    // A3. A Basketball is wider than the cup: lowered onto it, it perches on the rim and never seats. Defect: a cup that admits it, or a rim
    // without colliders. The Bowling ball of A1 is the control that seats, and the Basketball of A2 is the one that leaves.
    [Fact]
    public void AnOversizeBallPerchesOnTheRim()
    {
        var perched = PlayRun.Thrown(PlayRun.Scene(PlayRun.Part("cradle", 1, Cup), PlayRun.Part("ball", 2, Cup + new Vector3(0, .45f, 0))))
            .Step(5 * PlayRun.Hz)[new(2)];
        Assert.True(perched.Position.Y - Cup.Y > Rim, $"centre at {perched.Position - Cup}");
        Assert.InRange(perched.Speed, 0, .05);
    }

    // A4. Nothing reaches past the walls: a ball falling 0.05 m outside one falls as if the cradle were not there. Control: the same pass
    // beside a Receiver with its guide on is pulled aside. Five millimetres is far below the pull that would save a miss.
    [Fact]
    public void ABallPassingOutsideIsNotInfluenced()
    {
        const float bowling = .28f, receiverWall = .75f;
        var free = Pass(null, Outside);
        Assert.InRange(Vector3.Distance(Pass(PlayRun.Part("cradle", 1, Cup), Outside), free), 0f, .005f);
        var guided = Pass(PlayRun.Part("basket", 1, Cup, null, ("force_support_margin", 1), ("force_maximum_acceleration", 12)), receiverWall);
        Assert.True(MathF.Abs(guided.X - (receiverWall + .05f + bowling)) > .005f, $"control: the Receiver's guide left the ball at {guided}");

        static Vector3 Pass(IWorkshopInstance? beside, float wall)
        {
            var ball = PlayRun.Part("bowling", 2, new(wall + .05f + bowling, 2.4f, 0));
            return PlayRun.Thrown(beside is null ? PlayRun.Scene(ball) : PlayRun.Scene(beside, ball)).Step(30)[new(2)].Position;
        }
    }

    // A8. Nothing holds the perched Basketball: a gentle knock leaves it on the rim, an energetic one frees it. Defect: an attachment or a
    // pull towards the cup → neither frees it; a rim that is not solid → the gentle one drops it in or off; posts that are not solid → the
    // gentle sideways one leaves over the low rail.
    [Theory]
    [InlineData(4f, 0f, false)]
    [InlineData(0f, 4f, false)]
    [InlineData(12f, 0f, true)]
    public void AnOversizeBallIsFreedOnlyByAnEnergeticKnock(float along, float sideways, bool freed)
    {
        var end = PlayRun.Thrown(PlayRun.Scene(PlayRun.Part("cradle", 1, Cup), PlayRun.Part("ball", 2, Cup + new Vector3(0, .44f, 0))),
            (2, new(along, 0, sideways))).Step(5 * PlayRun.Hz)[new(2)];
        var at = end.Position - Cup;
        if (freed) Assert.True(at.X > Outside && at.Y < 0, $"ended at {at}");
        else Assert.True(MathF.Abs(at.X) < Inside && MathF.Abs(at.Z) < Inside && at.Y > Rim && end.Speed < .05f, $"ended at {at}, {end.Speed} m/s");
    }

    // A5. With its side open the ball rolls out by itself and straight on when no gate is placed. A separate closed Powered gate holds it in
    // its mouth, and supplying the gate lets it through. A closed side keeps it whatever the gate does. Defect: a floor too flat to start
    // the ball, a step it cannot cross, or a gate that does not hold it.
    [Theory]
    [InlineData(.62f, false, false)]
    [InlineData(.62f, true, false)]
    [InlineData(.62f, true, true)]
    [InlineData(0f, true, true)]
    public async Task ASeparatelyPlacedGateReleasesTheCargo(float outlet, bool gated, bool supplied)
    {
        List<IWorkshopInstance> parts = [PlayRun.Part("cradle", 1, Cup, null, ("outlet_width", outlet)), PlayRun.Part("bowling", 2, Cup + new Vector3(0, .3f, 0)),
            PlacedParts.Battery(new(4), 4, 1, 4)];
        if (gated) parts.Add(PlayRun.Part("powered_gate", 3, Cup + new Vector3(.95f, .56f, 0), PlayRun.Turn(Vector3.UnitZ, -5)));
        await using var run = await WorkshopIntegrationHarness.Running(supplied ? PlayRun.Wired([.. parts], PlayRun.Supply(4, 3)) : PlayRun.Scene([.. parts]));
        await run.Advance(3 * PlayRun.Hz);
        const float blade = .95f;
        if (outlet == 0)
        {
            await run.Advance(3 * PlayRun.Hz);
            Assert.InRange((run.Position(2) - Cup).X, -Inside, Inside);
        }
        else if (supplied || !gated)
            Assert.True(await run.Until(5 * PlayRun.Hz, () => (run.Position(2) - Cup).X > blade + .49f), $"stopped at {run.Position(2) - Cup}");
        else
        {
            Assert.InRange((run.Position(2) - Cup).X, Inside, blade - .25f); // out of the cup, short of the blade
            Assert.InRange((await run.Motion(2, 5 * PlayRun.Hz)).Drift, 0f, .01f);
        }
    }

    // A6. The panel leaves a doorway of the chosen width against the +Z post. Defect: a panel that shrinks about its middle leaves a sliver
    // at the far side. Outside its range the width is refused. VisibleSolidColliderTests matches the drawn panel at both limits. The posts
    // of that end stand at 0.38 m either side.
    [Fact]
    public void TheOutletPanelFollowsItsWidth()
    {
        foreach (var width in new[] { 0f, .31f, .62f })
        {
            var scene = WorkshopPhysicsCompiler.Compile(RuntimeTestServices.Core, RuntimeTestServices.Bundle,
                PlayRun.Scene(PlayRun.Part("cradle", 1, Cup, null, ("outlet_width", width))), new(1, 2));
            var panel = Assert.Single(scene.Colliders.ToArray(), c => c.Body == new GpuBodyId(1) && c.Pose.Translation.X > .3f && MathF.Abs(c.Pose.Translation.Z) < .35f);
            var doorway = Inside - (panel.Pose.Translation.Z + panel.HalfExtents.Z);
            Assert.InRange(doorway, width - .001f, width + .001f);
            Assert.InRange(panel.Pose.Translation.Z - panel.HalfExtents.Z, -.351f, -Inside); // its other end stays in the post
        }
        foreach (var width in new[] { MathF.BitDecrement(0f), MathF.BitIncrement(.62f) })
            PlayRun.RefusesParameters("cradle", WorkshopSaveRejection.OutOfRange, ("outlet_width", width));
        PlayRun.RefusesParameters("cradle", WorkshopSaveRejection.NonFinite, ("outlet_width", float.NaN));
    }

    // A7. Reset puts the ball back and closes the gate, and the ball is released again, saved and loaded or not.
    [Fact]
    public async Task ResetAndSaveLoadRestoreTheCradle()
    {
        var authored = PlayRun.Wired([PlayRun.Part("cradle", 1, Cup, null, ("outlet_width", .6f)), PlayRun.Part("bowling", 2, Cup + new Vector3(0, .3f, 0)),
            PlayRun.Part("powered_gate", 3, Cup + new Vector3(.95f, .56f, 0), PlayRun.Turn(Vector3.UnitZ, -5)), PlacedParts.Battery(new(4), 4, 1, 4)],
            PlayRun.Supply(4, 3));
        Assert.Equal(authored, PlayRun.Reloaded(authored));
        foreach (var construction in new[] { authored, PlayRun.Reloaded(authored) })
        {
            await using var run = await WorkshopIntegrationHarness.Running(construction);
            var placed = run.Position(2);
            Assert.True(await run.Until(8 * PlayRun.Hz, () => (run.Position(2) - Cup).X > 1.5f));
            await run.Reset();
            Assert.Equal(placed, run.Position(2));
            Assert.Equal(Vector3.Zero, run.Velocity(2));
            Assert.Equal(0f, Assert.Single(run.Committed.Presentation.Actuators.ToArray()).Coordinate);
            await run.Run();
            Assert.True(await run.Until(8 * PlayRun.Hz, () => (run.Position(2) - Cup).X > 1.5f));
        }
    }

    [Fact]
    public void TheCreamEdgesArePrintedOnTheTops()
    {
        BallRuns.AssertPrintedFlat(godot, "cradle", new(0, Rim, 0), Godot.Vector3.Up, "Visual/Edge_Back", "Visual/Visual_Outlet/Edge");
        BallRuns.AssertPrintedFlat(godot, "cradle", new(0, .12f, 0), Godot.Vector3.Up, "Visual/Edge_SideL", "Visual/Edge_SideR");
        BallRuns.AssertPrintedFlat(godot, "cradle", new(0, .46f, 0), Godot.Vector3.Up,
            "Visual/Edge_Post_0", "Visual/Edge_Post_1", "Visual/Edge_Post_2", "Visual/Edge_Post_3");
    }

    /// <summary>A ball let go half a metre above its seat, towards the outlet end or a side rail, and read five seconds later.</summary>
    private static LawBody Arrive(string part, float speed, bool cradle, bool sideways = false)
    {
        var towards = sideways ? Vector3.UnitZ : Vector3.UnitX;
        var ball = PlayRun.Part(part, 2, Cup + new Vector3(0, .78f, 0) - .2f * towards);
        var scene = cradle ? PlayRun.Scene(PlayRun.Part("cradle", 1, Cup), ball) : PlayRun.Scene(ball);
        var end = PlayRun.Thrown(scene, (2, speed * towards)).Step(5 * PlayRun.Hz)[new(2)];
        return end with { Position = end.Position - Cup };
    }
}
