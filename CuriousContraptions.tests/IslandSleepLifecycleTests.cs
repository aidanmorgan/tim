using System.Buffers.Binary;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ISLANDS-SLEEP S15 on the production simulation (<see cref="WorkshopIntegrationHarness"/>): Reset, Save/Load and
/// Pause/Resume against each dynamic body's committed sleep phase, read from the device's committed world. "Within the threshold plus
/// guard" is the spec's 10 s stall guard, never an exact tick.</summary>
[Collection<NativeSceneCollectionDefinition>]
public sealed class IslandSleepLifecycleTests
{
    private const int GuardTicks = 10 * 120;
    private static readonly GpuBodyId Ball = new(9);

    /// <summary>One ball dropped from 0.5 m above the workbench.</summary>
    private static WorkshopConstruction DroppedBall() => new(new(2), WorkshopCadenceSettings.Default(), new([
        WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), Ball, 0f, (float)WorkshopConstruction.WorkbenchSurface.Value + .5f,
            0f, 0, 0, 0, 1)]));

    /// <summary>Every dynamic body's committed sleep phase in <paramref name="world"/>.</summary>
    private static BodySleepPhase[] Phases(ReadOnlySpan<byte> world)
    {
        var layout = PhysicsGpuAbi.Layout(world);
        var phases = new List<BodySleepPhase>();
        for (var slot = 0; slot < layout.Bodies; slot++)
        {
            var body = layout.BodyOffset(slot);
            if ((RigidMotionKind)BinaryPrimitives.ReadUInt32LittleEndian(world[(body + PhysicsGpuAbi.BodyMotionOffset)..]) !=
                RigidMotionKind.Dynamic) continue;
            phases.Add((BodySleepPhase)BinaryPrimitives.ReadUInt32LittleEndian(world[(body + PhysicsGpuAbi.BodySleepPhaseOffset)..]));
        }
        return [.. phases];
    }

    private static bool AllIn(WorkshopIntegrationHarness h, BodySleepPhase phase)
    {
        var phases = Phases(h.Device.CommittedWorld.Span);
        Assert.NotEmpty(phases);
        return phases.All(value => value == phase);
    }

    /// <summary>Advances <paramref name="h"/> one tick at a time until every dynamic body reads asleep, and returns that tick, or null
    /// when the 10 s guard passes first.</summary>
    private static async Task<int?> TicksUntilAsleep(WorkshopIntegrationHarness h)
    {
        for (var tick = 1; tick <= GuardTicks; tick++)
        {
            await h.Advance(1);
            if (AllIn(h, BodySleepPhase.Asleep)) return tick;
        }
        return null;
    }

    /// <summary>The ball's committed pose and velocity (its read without the tick it was read at).</summary>
    private static (CellOrigin Cell, LocalPosition Local, LinearVelocity Velocity) Pose(WorkshopIntegrationHarness h)
    {
        Assert.True(h.Committed.Bodies.TryGet(Ball, out var row));
        return (row.Body.Cell, row.Body.Local, row.Body.Velocity);
    }

    // S15: a ball dropped on the workbench starts awake, falls asleep within the guard, and stays asleep with its committed pose
    // unchanged through Pause and Resume. Reset then reads every body awake and the ball falls asleep again within the guard. The scene
    // saved after that Run (Save is accepted while building, so after Reset), loaded into a new session, starts with every body awake
    // and falls asleep within the same guard. Failures excluded: sleep state carried across Reset or Load (a body reading asleep at the
    // start of a Run, so it hangs where it was until something wakes it), and Pause or Resume waking or moving a sleeping body.
    [Fact]
    public async Task ResetAndLoadStartAwakeAndSleepAgain()
    {
        var construction = DroppedBall();
        await using var h = await WorkshopIntegrationHarness.Running(construction);
        Assert.True(AllIn(h, BodySleepPhase.Awake), "a body read asleep at the start of the first Run");
        Assert.NotNull(await TicksUntilAsleep(h));
        var before = Pose(h);
        await h.Require(WorkshopCommandKind.Pause);
        await h.Require(WorkshopCommandKind.Resume);
        await h.Advance(1);
        Assert.True(AllIn(h, BodySleepPhase.Asleep), "Pause and Resume woke the sleeping ball");
        Assert.Equal(before, Pose(h));
        await h.Reset();
        Assert.True(AllIn(h, BodySleepPhase.Awake), "a body read asleep after Reset");
        await h.Require(WorkshopCommandKind.Save);
        var encoded = WorkshopSaveCodec.Encode(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle, new(construction, new(10)));
        var decoded = WorkshopSaveCodec.Decode(RuntimeTestServices.Core.Codecs.Commands, RuntimeTestServices.Core.Supply,
            RuntimeTestServices.Bundle, SaveFixture.Elements, encoded);
        await h.Run();
        Assert.NotNull(await TicksUntilAsleep(h));
        await using var loaded = await WorkshopIntegrationHarness.Running(decoded.Construction);
        Assert.True(AllIn(loaded, BodySleepPhase.Awake), "a body read asleep at the start of the loaded scene's Run");
        Assert.NotNull(await TicksUntilAsleep(loaded));
    }
}
