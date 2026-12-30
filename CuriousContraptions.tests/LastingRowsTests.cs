using System.Numerics;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ROWS-IN-PLACE (Physics Core §5.5), read through Runs of the production engine: the solver's rows last while what they
/// stand for lasts, rows come and go one by one, and a tick that is thrown away leaves no trace in them. The built table is read in
/// <see cref="RowTableTests"/>, its keep and discard in <see cref="CarriedStateRollbackTests"/>; Reset and the order of placement are
/// read by <see cref="DeviceDiscardRetryTests"/>.</summary>
public sealed class LastingRowsTests
{
    private const float Radius = .1f;
    /// <summary>A lively ball: restitution 0.6, friction 0.5, a little rolling resistance.</summary>
    private static readonly LawMaterial Lively = new(.6f, .1f, .5f, .01f);
    /// <summary>A dead ball that stays where it lands.</summary>
    private static readonly LawMaterial Dead = new(0f, .1f, .5f, .05f);

    // T1. A box stands on the bench and carries a wheel that a supplied drive keeps turning, so neither ever sleeps. In its second
    // second no row joins the table and none leaves. Then a second box lands beside it, and rows join. Failure excluded: a table that is
    // emptied and filled again, or rows made anew, while nothing in the machine comes or goes.
    [Fact]
    public void NoRowJoinsOrLeavesWhileNothingInTheMachineComesOrGoes()
    {
        var scene = new LawScene();
        var box = scene.Box(new(0f, LawScene.BenchY + .101f, 0f), new(.1f), 5f, LawMaterial.Domino);
        var wheel = scene.Sphere(new(0f, LawScene.BenchY + .5f, 0f), .05f, .2f, Dead, default, default, 0f, 0f);
        var hinge = scene.Revolute(box, wheel, new(new(0f, .399f, 0f), Quaternion.Identity), new(Vector3.Zero, Quaternion.Identity),
            -MathF.PI, MathF.PI, 0f, travel: RevoluteTravel.Continuous);
        scene.RevoluteDrive(hinge, 5f, .05f, 5f);
        // At 2 m/s² it falls 6.25 m in 2.5 s.
        var late = scene.Box(new(1f, LawScene.BenchY + .1f + 6.25f, 0f), new(.1f), 1f, LawMaterial.Domino, gravity: -2f);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        WorkshopPhysicsEngine engine = null!;
        var (quiet, landing) = (0L, 0L);
        var asleep = false;
        var end = world.Step(4 * tps, (tick, state) =>
        {
            var changes = engine.RowDiagnostics.RowsJoined + engine.RowDiagnostics.RowsLeft;
            if (tick > tps && tick <= 2 * tps) { quiet += changes; asleep |= state.Asleep(box); }
            if (tick > 2 * tps) landing += engine.RowDiagnostics.RowsJoined;
        }, supplied: true, prepare: made => engine = made);
        Assert.False(asleep, "precondition: the box fell asleep, so its rows were set aside");
        Assert.True(MathF.Abs(end[wheel].Angular.Z) > 1f, $"precondition: the wheel turned at {end[wheel].Angular.Z} rad/s");
        Assert.True(end[late].Position.Y < LawScene.BenchY + .2f, "precondition: the second box has not landed");
        Assert.Equal(0, quiet);
        Assert.True(landing > 0, "no row joined when the second box landed");
    }

    // T3. Six lively balls fall from different heights and bounce, two of them against each other. Every tick is computed once, thrown
    // away and computed again, as the device does with a tick it discards. In every tick each ball moves as in a Run without it, within
    // the Untouched Motion bound of 1 mm/s. Precondition: some discarded ticks had rows that joined and rows that left. Failure excluded:
    // a row lost, doubled or warmed twice by a retry, which shows as a ball that bounces otherwise.
    [Fact]
    public void ATickInWhichRowsCameAndWentIsTheSameWhenItIsComputedAgain()
    {
        var scene = new LawScene();
        GpuBodyId[] balls = [.. Enumerable.Range(0, 6).Select(k => scene.Sphere(
            new(k == 5 ? .15f : .6f * k, LawScene.BenchY + Radius + .3f + .17f * k, 0f), Radius, 1f, Lively, default, default, 0f, LawScene.Gravity))];
        var world = scene.Admit();
        var plain = new List<Vector3[]>();
        world.Step(3 * world.TicksPerSecond, (_, state) => plain.Add([.. balls.Select(ball => state[ball].Velocity)]));
        WorkshopPhysicsEngine engine = null!;
        int cameAndWent = 0, tick = 0;
        var worst = 0f;
        world.Step(3 * world.TicksPerSecond, (at, state) =>
        {
            tick = at;
            for (var k = 0; k < balls.Length; k++) worst = MathF.Max(worst, Vector3.Distance(plain[at - 1][k], state[balls[k]].Velocity));
        }, prepare: made => engine = made, discard: _ => true, discarded: (_, _) =>
        {
            if (engine.RowDiagnostics.RowsJoined > 0 && engine.RowDiagnostics.RowsLeft > 0) cameAndWent++;
        });
        Assert.True(cameAndWent > 0, "precondition: in no discarded tick did rows both join and leave");
        Assert.True(worst <= 1e-3f, $"a ball moved {worst} m/s otherwise than without the discarded ticks");
    }

    // T5. A 0.5 kg dead ball drifts down at 0.5 m/s² onto a sleeping stack of three boxes, whose rows are set aside, and wakes it. The
    // stack does not jump: no box is ever faster than the ball was when it arrived, and all sleep again. The waking tick is computed
    // once, or thrown away and computed again. Control: until the ball arrives the stack sleeps. Failure excluded: rows that were set
    // aside and come back without their impulses, or not at all.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStoredStackWokenByABallDoesNotJump(bool discarded)
    {
        var scene = new LawScene();
        GpuBodyId[] stack = [.. Enumerable.Range(0, 3).Select(k =>
            scene.Box(new(0f, LawScene.BenchY + .101f + .201f * k, 0f), new(.1f), 1f, LawMaterial.Domino))];
        var ball = scene.Sphere(new(0f, LawScene.BenchY + .6f + Radius + 4f, 0f), Radius, .5f, Dead, default, default, 0f, -.5f);
        var world = scene.Admit();
        var tps = world.TicksPerSecond;
        var (arrival, fastest) = (0f, 0f);
        var (slept, woke) = (false, false);
        var end = world.Step(14 * tps, (tick, state) =>
        {
            if (!woke) arrival = MathF.Max(arrival, -state[ball].Velocity.Y);
            var asleep = stack.All(state.Asleep);
            slept |= asleep;
            woke |= slept && !asleep;
            if (woke) foreach (var box in stack) fastest = MathF.Max(fastest, state[box].Velocity.Length());
        }, discard: _ => discarded);
        Assert.True(slept && woke, $"precondition: the stack slept {slept} and woke {woke}");
        Assert.True(fastest < arrival, $"a box moved at {fastest} m/s, the ball had arrived at {arrival} m/s");
        Assert.All(stack, box => Assert.True(end.Asleep(box), $"box {box.Value} was awake at the end"));
    }

    // T8. 120 balls fall into a tray in layers, so the table grows many times while its rows are in use. No ball leaves the tray, sinks
    // into the floor or into another ball by a quarter of its radius; and the rows that joined less those that left are the rows
    // present, in every tick. Control: one ball alone. Failure excluded: warm values, bodies or places lost as the table grows.
    [Theory]
    [InlineData(1)]
    [InlineData(120)]
    public void AFallingHeapGrowsTheTableWithoutLosingARow(int count)
    {
        const float inner = .8f, wall = .2f, height = 1.6f;
        var scene = new LawScene();
        foreach (var side in new[] { -1f, 1f })
        {
            scene.StaticBox(new(side * (inner + wall), LawScene.BenchY + height, 0f), new(wall, height, inner + 2f * wall));
            scene.StaticBox(new(0f, LawScene.BenchY + height, side * (inner + wall)), new(inner, height, wall));
        }
        GpuBodyId[] balls = [.. Enumerable.Range(0, count).Select(k => scene.Sphere(
            new((k % 6 - 2.5f) * .23f + .01f * (k / 36), LawScene.BenchY + .12f + k / 36 * .25f, (k / 6 % 6 - 2.5f) * .23f), Radius, 1f, Dead,
            default, default, 0f, LawScene.Gravity))];
        var world = scene.Admit();
        WorkshopPhysicsEngine engine = null!;
        var (rows, present, most) = (0L, 0, 0);
        var end = world.Step(3 * world.TicksPerSecond, (tick, _) =>
        {
            rows += engine.RowDiagnostics.RowsJoined - engine.RowDiagnostics.RowsLeft;
            Assert.True(rows == present, $"tick {tick}: {rows} rows by those that joined and left, {present} present");
            most = Math.Max(most, present);
        }, prepare: made =>
        {
            engine = made;
            made.RowAssembled = (_, table, _) => present = table.RowCount;
        });
        Assert.True(most > count, $"precondition: at most {most} rows");
        for (var a = 0; a < balls.Length; a++)
        {
            var at = end[balls[a]].Position;
            Assert.True(at.Y > LawScene.BenchY + .75f * Radius && MathF.Abs(at.X) < inner && MathF.Abs(at.Z) < inner, $"ball {a} is at {at}");
            for (var b = 0; b < a; b++)
                Assert.True(Vector3.Distance(at, end[balls[b]].Position) > 1.75f * Radius, $"balls {a} and {b} have sunk into each other");
        }
    }
}
