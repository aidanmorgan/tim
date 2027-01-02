using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;
using CuriousContraptions.Simulation;

namespace CuriousContraptions.Tests;

/// <summary>A box that lies on two fixed bodies can press on them in many ways that all carry it. It loads its contact points as evenly as
/// its balance allows, so the body under its middle carries more.</summary>
public sealed class SharedLoadTests
{
    /// <summary>A moving surface ends at x = 0, where a level one of the same height and grip begins. A box 0.3 m wide lies across the edge.
    /// The side under its middle carries more, so its friction wins: the box stays when its middle is beside the moving surface and travels
    /// when it is over it. For a middle 5 cm away, four rows of points at −0.15, −0.05, −0.05 and 0.15 m from it share 4.9 N as 2.1 N and
    /// 2.8 N.
    /// Failure: one of the many splits stands, whichever comes first. A middle 5 to 10 cm beside the edge then travelled 0.5 to 0.8 m, and
    /// one 5 to 10 cm over the moving surface did not move at all. A box that stays moves less than 5 cm and one that travels more than
    /// 0.25 m.</summary>
    [Theory]
    [InlineData(.1f, false, true)]
    [InlineData(.1f, false, false)]
    [InlineData(.05f, false, true)]
    [InlineData(.05f, false, false)]
    [InlineData(-.05f, true, true)]
    [InlineData(-.05f, true, false)]
    [InlineData(-.1f, true, true)]
    [InlineData(-.1f, true, false)]
    public void ABoxAcrossTheEdgeOfAMovingSurfaceFollowsTheSideUnderItsMiddle(float middle, bool travels, bool movingFirst)
    {
        var scene = new LawScene(bench: false);
        var upright = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);
        var grip = new LawMaterial(0f, .1f, .6f, 0f);
        var movingAt = new Vector3(-1f, 2f, 0f);
        GpuBodyId Moving() => scene.StaticBox(movingAt, new(.15f, 1f, .5f), upright, grip);
        GpuBodyId Level() => scene.StaticBox(new(1f, 2f, 0f), new(1f, .15f, .5f), material: grip);
        GpuBodyId moving;
        if (movingFirst) { moving = Moving(); Level(); }
        else { Level(); moving = Moving(); }
        var box = scene.Box(new(middle, 2.3f, 0f), new(.15f), .5f, grip);
        var drumAt = new Vector3(-1f, -3f, 0f);
        var drum = scene.Sphere(drumAt, .1f, 1f, grip, Vector3.Zero, Vector3.Zero, 0f, 0f);
        scene.DeclareMassFrame(drum, new(1f));
        var back = Quaternion.Conjugate(upright);
        var shaft = scene.Revolute(moving, drum, new(Vector3.Transform(drumAt - movingAt, back), back), ConstraintFrame.Identity,
            -MathF.PI, MathF.PI, 0f, travel: RevoluteTravel.Continuous);
        scene.RevoluteDrive(shaft, 6f, 20f, 6f);
        scene.DrivenSurface(moving, shaft, Vector3.UnitY, .2f);

        var world = scene.Admit();
        var travel = world.Step(world.TicksPerSecond, supplied: true)[box].Position.X - middle;

        if (travels) Assert.True(travel < -.25f, $"The box over the moving surface travelled only {travel} m.");
        else Assert.InRange(travel, -.05f, .05f);
    }

    /// <summary>A 0.5 kg box lies across two scales. A 2 kg ball rolls over its top, from above one scale to above the other, and falls
    /// off, so that contact points take up their load and lose it while the box lies still. What the player can see does not follow
    /// those changes: each scale feels the box at every tick, its touch begins once and never ends, and the box falls asleep and stays
    /// asleep.
    /// Failure: a point that carries nothing counts as one that does not touch. A scale then reads 0 kg for a while, or its touch ends and
    /// begins again, or the box wakes.</summary>
    [Fact]
    public void LoadThatMovesBetweenContactPointsEndsNoTouchAndWakesNothing()
    {
        var scene = new LawScene();
        var top = LawScene.BenchY + 1f;
        var half = new Vector3(.1f, .05f, .3f);
        GpuBodyId[] scales = [.. new[] { -.1f, .1f }.Select(x => scene.StaticBox(new(x, top - half.Y, 0f), half, material: new(0f, .1f, .6f, 0f)))];
        var box = scene.Box(new(0f, top + .15f, 0f), new(.15f), .5f, new(0f, .1f, .6f, 0f));
        scene.Sphere(new(-.1f, top + .35f, 0f), .05f, 2f, new(0f, .1f, .3f, 0f), new(.4f, 0f, 0f), new(0f, 0f, -8f), 0f, LawScene.Gravity);
        foreach (var scale in scales)
        {
            scene.ContactLoad(scale, half, .25f);
            scene.ContactTouch(scale, new(BodyTargetKind.NamedBody, box));
        }
        var world = scene.Admit();
        var slept = false;
        var end = world.Step(5 * world.TicksPerSecond, (tick, state) =>
        {
            if (tick > world.TicksPerSecond / 10)
                for (var s = 0; s < scales.Length; s++)
                    Assert.True(PhysicsGpuAbi.ReadContactLoadSensor(state.World, s).MeasuredMass >= .5f, $"tick {tick}: scale {s} lost the box");
            Assert.True(!slept || state.Asleep(box), $"tick {tick}: the box woke");
            slept |= state.Asleep(box);
        });

        Assert.True(slept, "the box never slept");
        Assert.All(PhysicsGpuAbi.ReadContactTouches(end.World), touch => Assert.Equal((1u, 0u), (touch.BeginCount, touch.EndCount)));
        Assert.True(Vector3.Distance(end[box].Position, world.Initial(box).Position) < .005f, "the box moved");
    }
}
