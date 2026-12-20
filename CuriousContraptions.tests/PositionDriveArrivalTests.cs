using System.Buffers.Binary;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Abstractions.Mechanical;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ISLANDS-SLEEP D9 (Constraints §2): a prismatic position drive keeps one arrival state. A new command is pending
/// until the drive is within its 0.5 mm arrival bound of its target, then arrived, which commands no speed, so its island may sleep;
/// it leaves arrival only beyond twice the bound. Read in Runs of a supplied Fixed drive on a 1 kg box (no gravity) on a frictionless
/// prismatic joint to a static frame, through the drive record's committed arrival lane.</summary>
public sealed class PositionDriveArrivalTests
{
    private static (LawWorld World, PrismaticConstraintId Joint, GpuBodyId Slider) FixedDrive(float target)
    {
        var scene = new LawScene(bench: false);
        var frame = scene.StaticBox(new(0f, 5f, 0f), new(.2f));
        var slider = scene.Box(new(0f, 5f, 0f), new(.25f), 1f, LawMaterial.Domino, gravity: 0f);
        var joint = scene.Prismatic(frame, slider, ConstraintFrame.Identity, ConstraintFrame.Identity, -.2f, .2f, 0f, 0f,
            ConnectedCollision.Disabled);
        scene.Drive(joint, target, .5f, 4f, 20f, 20f);
        return (scene.Admit(), joint, slider);
    }

    private static DriveArrival Arrival(LawWorld world, LawState state, PrismaticConstraintId joint) =>
        (DriveArrival)BinaryPrimitives.ReadUInt32LittleEndian(
            state.World.AsSpan(world.Scene.Layout.GetPrismaticOffset(joint.Value) + PhysicsGpuAbi.PrismaticArrivalOffset));

    // S5: a Fixed target commanded 0.1 m away. The drive travels (not arrived while more than the bound away), arrives, and its island
    // then sleeps within the 10 s guard with the slider within the 0.5 mm bound of its target. Failures excluded: an arrived drive still
    // commanding speed, so its island never sleeps; an arrival read before the slider reaches its target (arrived on tick 1, 0.1 m off).
    [Fact]
    public void AFixedTargetIsTravelledToArrivedAndItsIslandSleeps()
    {
        var (world, joint, slider) = FixedDrive(.1f);
        var start = world.Initial(slider).Position;
        DriveArrival? first = null;
        int? arrived = null, asleep = null;
        var end = world.Step(10 * world.TicksPerSecond, (tick, state) =>
        {
            var arrival = Arrival(world, state, joint);
            first ??= arrival;
            if (arrival == DriveArrival.Arrived) arrived ??= tick;
            if (state.Asleep(slider)) asleep ??= tick;
        }, supplied: true);
        Assert.Equal(DriveArrival.Travelling, first);
        Assert.NotNull(arrived);
        Assert.True(asleep >= arrived, $"the island slept at tick {asleep}, the drive arrived at tick {arrived}");
        Assert.InRange(Vector3.Distance(end[slider].Position, start), .1f - .0005f, .1f + .0005f);
    }

    // S5 Run-start boundary: a drive whose Fixed target is 0.4 mm away at Run start is arrived on the first tick (within the 0.5 mm
    // bound); one 0.75 mm away is not (beyond the bound, inside twice it), so it travels first. Failure excluded: an arrival read with
    // the leave threshold (twice the bound) at Run start, so 0.75 mm reads arrived and never travels.
    [Theory]
    [InlineData(.0004f, true)]
    [InlineData(.00075f, false)]
    public void ADriveWithinItsBoundAtRunStartIsArrivedOnTheFirstTick(float target, bool arrives)
    {
        var (world, joint, _) = FixedDrive(target);
        DriveArrival? first = null;
        world.Step(1, (_, state) => first = Arrival(world, state, joint), supplied: true);
        Assert.Equal(arrives ? DriveArrival.Arrived : DriveArrival.Travelling, first);
    }
}
