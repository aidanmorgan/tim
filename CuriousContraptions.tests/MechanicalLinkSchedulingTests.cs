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
        Assert.Equal(sample.Geometry.Tick, Assert.Single(session.Client.MechanicalFrames(session.FrameNumber, physical)).Tick);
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
