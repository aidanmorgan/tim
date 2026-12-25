using System;
using System.Threading.Tasks;
using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Xunit;

namespace CuriousContraptions.Tests;

public sealed partial class MechanicalLinkPresentationTests
{
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ScheduledGeometryUsesItsActualObservationTimeThroughCodecAndClient(int ticks)
    {
        using var session = new WorkshopActivationAnimationTests.NativeClient();
        await session.Construct(Construction(Quaternion.Identity, new(0f, 4f, 0f)));
        await session.Client.Execute(WorkshopCommandKind.Run);
        await session.Advance(ticks);
        var schedule = session.Schedule;
        var scheduling = RuntimeTestServices.Core.Scheduling;
        var rate = schedule.Settings.AnimationRate;
        MasterTimeNanoseconds TickDeadline(int offset) => new(schedule.World.AnchorMaster.Value +
            scheduling.Deadline(schedule.Settings.SimulationRate, new((ulong)offset)).Value);
        var observation = TickDeadline(ticks);
        var pulse = scheduling.Due(rate, observation);
        session.Presentation.Advance(schedule, PhysicalTime.FromNanoseconds(observation.Value));
        var firstDeadline = scheduling.Deadline(rate, schedule.FirstAnimation);
        Assert.Empty(session.Presentation.MechanicalSamples(schedule, new(schedule.FirstAnimation.Value - 1), observation));
        if (ticks == 3)
        {
            var earlier = TickDeadline(ticks - 1);
            Assert.True(earlier.Value >= firstDeadline.Value);
            Assert.Empty(session.Presentation.MechanicalSamples(schedule, scheduling.Due(rate, earlier), earlier));
        }
        var sample = Assert.Single(session.Presentation.MechanicalSamples(schedule, pulse, observation));
        Assert.Equal((ulong)ticks, sample.Geometry.Tick.Value);
        Assert.Equal(observation, sample.AppliedAt);
        session.Client.ReceiveAnimation(RuntimeTestServices.Core.Codecs.Animation.Geometry(new(101, 206), new(1), schedule.Revision, sample));
        session.Frame();
        var physical = new WorkshopPresentationSample(default, new(observation.Value + schedule.MasterNativeOrigin.Value),
            new(new(sample.Geometry.Tick.Value * schedule.Settings.PhysicalStepsPerCommit)), PresentationQuality.Terminal);
        Assert.Equal(sample.Geometry.Tick, Assert.Single(session.Client.MechanicalFrames(physical)).Tick);
        await session.Client.Execute(WorkshopCommandKind.Pause);
        var paused = session.Schedule;
        var pausePulse = paused.FirstAnimation;
        var pauseTime = scheduling.Deadline(paused.Settings.AnimationRate, pausePulse);
        session.Presentation.Advance(paused, PhysicalTime.FromNanoseconds(pauseTime.Value));
        var beforeFirst = new MasterTimeNanoseconds(pauseTime.Value - 1);
        Assert.True(beforeFirst.Value >= paused.InstalledAt.Value);
        Assert.Equal(paused.World.AnchorTick, scheduling.DueTick(paused.World, paused.Settings, beforeFirst));
        Assert.Empty(session.Presentation.MechanicalSamples(paused, pausePulse, beforeFirst));
        var held = Assert.Single(session.Presentation.MechanicalSamples(paused, pausePulse, pauseTime));
        Assert.Equal(paused.World.AnchorTick, held.Geometry.Tick);
        Assert.Empty(session.Presentation.MechanicalSamples(paused with { InstalledAt = new(pauseTime.Value + 1) }, pausePulse, pauseTime));
        Assert.Throws<ArgumentException>(() => session.Presentation.MechanicalSamples(
            paused with { World = paused.World with { Epoch = new(paused.World.Epoch.Value + 1) } }, pausePulse, pauseTime));
    }

    /// <summary>A belt is there from its installation's first frame, at the same committed state as its wheels, and a disconnected belt goes
    /// at once. Defect excluded: an installation starts without belts, so every edit, Run, Pause, Step, Resume, completion and Reset
    /// makes them blink until the Animation worker's first sample is due.</summary>
    [Fact]
    public async Task EveryInstallationStartsWithItsOwnBelts()
    {
        using var session = new WorkshopActivationAnimationTests.NativeClient();
        MechanicalLinkGeometry Belt()
        {
            var installed = Assert.Single(session.Client.MechanicalFrames(default));
            session.Frame();
            Assert.Equal(installed.Tick, Assert.Single(session.Client.MechanicalFrames(default)).Tick);
            Assert.Equal(session.Committed.Tick, installed.Tick);
            return installed;
        }
        async Task<MechanicalLinkGeometry> After(WorkshopCommandKind kind)
        {
            Assert.Equal(WorkshopCommandOutcome.Applied, (await session.Client.Execute(kind)).Response.Result.Outcome);
            return Belt();
        }
        var bench = Construction(Quaternion.Identity, new(0f, 4f, 0f));
        await session.Construct(bench);
        var built = Belt();

        session.HoldPreparation = true;
        var edit = session.Construct(Construction(Quaternion.Identity, new(1f, 4f, 0f)));
        Assert.False(edit.IsCompleted);
        session.Frame();
        var waiting = session.Client.MechanicalFrames(default).ToArray();
        session.HoldPreparation = false;
        session.CompletePreparation();
        await edit;
        Assert.Equal(built.TargetMarker, Assert.Single(waiting).TargetMarker);
        Assert.True(Belt().TargetMarker.X > built.TargetMarker.X + .5f, "The belt must follow the part that moved by 1 m.");

        await session.Construct(bench);
        Assert.Equal(built.SourceMarker, (await After(WorkshopCommandKind.Run)).SourceMarker);
        await session.Advance(60);
        var paused = await After(WorkshopCommandKind.Pause);
        Assert.NotEqual(built.SourceMarker, paused.SourceMarker);
        var refused = await session.Client.Execute(WorkshopCommandKind.Construct, Construction(Quaternion.Identity, new(1f, 4f, 0f)) with
            { Revision = new(session.InstalledScene.Revision.Value + 1) });
        Assert.Equal(WorkshopCommandOutcome.Rejected, refused.Response.Result.Outcome);
        Assert.Equal(paused.TargetMarker, Belt().TargetMarker);
        for (ulong step = 1; step <= 3; step++)
            Assert.Equal(paused.Tick.Value + step, (await After(WorkshopCommandKind.Step)).Tick.Value);
        Assert.Equal(paused.Tick.Value + 3, (await After(WorkshopCommandKind.Resume)).Tick.Value);
        var limit = session.Schedule.Settings.RunTickLimit;
        await session.Advance(checked((int)(limit - session.Committed.Tick.Value)));
        await session.CompleteRun();
        Assert.Equal(limit, Belt().Tick.Value);
        Assert.Equal(built.SourceMarker, (await After(WorkshopCommandKind.Reset)).SourceMarker);

        await session.Construct(bench with { Connections = new(ReverseTransmissionTests.Power(2)) });
        Assert.Empty(session.Client.MechanicalFrames(default));
    }

    public enum BeltBench { Building, Running, RunningWithHeldPoses, AfterReset }

    /// <summary>The worker's sample for a pulse is always a little newer than the frame drawn next to it, and a running bench is shown one
    /// pulse behind it. Defects excluded: only the newest sample is kept, so each is replaced before its time is shown and the belt is
    /// missing between its wheels; and the shown sample is dropped as too old while the poses beside it wait.</summary>
    [Theory]
    [InlineData(BeltBench.Building)]
    [InlineData(BeltBench.Running)]
    [InlineData(BeltBench.RunningWithHeldPoses)]
    [InlineData(BeltBench.AfterReset)]
    public async Task TheBeltIsDrawnInEveryFrameThoughItsNewestSampleIsAhead(BeltBench bench)
    {
        var running = bench is BeltBench.Running or BeltBench.RunningWithHeldPoses;
        using var session = new WorkshopActivationAnimationTests.NativeClient();
        await session.Construct(Construction(Quaternion.Identity, new(0f, 4f, 0f)));
        if (bench != BeltBench.Building) await session.Client.Execute(WorkshopCommandKind.Run);
        if (bench == BeltBench.AfterReset)
        {
            await session.Advance(12);
            await session.Client.Execute(WorkshopCommandKind.Reset);
        }
        var schedule = session.Schedule;
        var core = RuntimeTestServices.Core;
        var rate = schedule.Settings.AnimationRate;
        const long millisecond = 1_000_000;
        // At least one whole pulse ahead, so a running bench has a tick due at every sample.
        var first = core.Scheduling.Due(rate, new(session.NativeNow().Value - schedule.MasterNativeOrigin.Value)).Value + 2;
        // The first samples come due after the frame's own pulse and the pulse the poses are behind.
        var settled = first + 4;
        var physical = default(WorkshopPresentationSample);
        var drawn = new List<ulong>();
        for (var pulse = first; pulse < first + 12; pulse++)
        {
            var deadline = core.Scheduling.Deadline(rate, new(pulse)).Value;
            var observed = new MasterTimeNanoseconds(deadline + millisecond);
            if (running) await session.Advance(
                (int)(core.Scheduling.DueTick(schedule.World, schedule.Settings, observed).Value - session.Committed.Tick.Value));
            session.AdvanceBrowserClockTo(new(schedule.MasterNativeOrigin.Value + deadline + 3 * millisecond));
            var geometry = MechanicalLinkPresentation.Evaluate(Assert.Single(session.InstalledScene.MechanicalLinks),
                session.Committed, session.InstalledScene.Physics);
            session.Client.ReceiveAnimation(core.Codecs.Animation.Geometry(new(101, 206), new(1), schedule.Revision,
                new(schedule.World.WorldGeneration, schedule.World.Epoch.Value, new(pulse), observed, geometry)));
            if (session.Client.TryPresent(1_000 + pulse, out var sample) && bench != BeltBench.RunningWithHeldPoses) physical = sample;
            if (running && (bench == BeltBench.Running || pulse <= settled))
                physical = physical with { SimulationTime = new(PhysicalTime.FromNanoseconds(
                    core.Scheduling.Deadline(rate, new(pulse - 1)).Value - schedule.World.AnchorMaster.Value)) };
            if (pulse < settled) continue;
            drawn.Add(Assert.Single(session.Client.MechanicalFrames(physical)).Tick.Value);
        }
        Assert.Equal(bench == BeltBench.Running, drawn[^1] > drawn[0]);
        Assert.Equal(drawn.Order(), drawn);
    }

    [Theory]
    [InlineData(16f, float.MaxValue, float.MaxValue, 11f, 9f)]
    [InlineData(16f, -float.MaxValue, float.MaxValue, 11f, 2f)]
    [InlineData(16f, float.MaxValue, 0f, 11f, 0f)]
    [InlineData(.0625f, float.Epsilon, float.Epsilon, 1f, 0f)]
    [InlineData(.0625f, -float.Epsilon, float.Epsilon, 1f, 0f)]
    [InlineData(.5f, 3f, 5f, 2f, 1.5f)]
    [InlineData(.5f, -3f, 5f, 2f, .5f)]
    [InlineData(1f, 2f, 3f, 3f, 0f)]
    [InlineData(1f, 1f, float.Epsilon, 1f, float.Epsilon)]
    public void PeriodicTravelReducesTheExactBinaryProduct(float radius, float scale, float coordinate, float length, float expected)
    {
        // Exact mathematical interface cases: MaxValue ≡9 (mod11), 16*9² ≡9; sign complement is2.
        Assert.Equal(expected, MechanicalLinkTravel.Distance(radius, scale, coordinate, length));
    }
}
