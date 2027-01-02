using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Tests;

/// <summary>Each worker installs a world on its own, so the Animation worker can publish for the next one before the browser has handled
/// the Simulation's Commit. Those channels are early, not foreign: refusing them retires the Animation consumer, and every declared
/// animation then stands still for the rest of the session.</summary>
public sealed class AnimationAheadOfBrowserTests
{
    public enum NextInstall { Edit, Run, Reset, Cadence }

    private static readonly GpuBodyId Battery = new(1);

    [Theory]
    [InlineData(NextInstall.Edit)]
    [InlineData(NextInstall.Run)]
    [InlineData(NextInstall.Reset)]
    [InlineData(NextInstall.Cadence)]
    public async Task ADeclaredChannelThatPrecedesItsCommitIsDrawnAfterIt(NextInstall next)
    {
        await using var session = await Bench();
        var channel = session.Declared(Battery, 0);
        var (install, ahead) = HoldCommit(session, next);
        var start = new PhysicalTime(ahead.World.AnchorTick.Value * ahead.Settings.PhysicalStepsPerCommit);

        var refused = Record.Exception(() => session.DeliverChannels(Batch(ahead.World.WorldGeneration, start, channel)));
        session.CompletePreparation();
        Assert.True((await install).Applicable);
        Assert.Null(refused);
        session.Frame();

        Assert.True(session.Client.TryDeclaredFrame(session.At(start), Battery, out var samples));
        Assert.Equal(RuntimeTestServices.Core.Codecs.Animation.Value(channel.Property, channel.To), Assert.Single(samples).Value);
    }

    [Fact]
    public async Task TheHintStillFadesAcrossANewCadence()
    {
        await using var session = await Bench();
        session.Client.ControlUi(WorkshopUiTarget.Hint, AnimationControlKind.Reveal, true);
        var reveal = session.Controls[^1];
        session.Output(reveal, AnimationOutputKind.Acknowledgement);
        var (install, _) = HoldCommit(session, NextInstall.Cadence);

        var refused = Record.Exception(() => session.ShowInterface(reveal with { To = .5f }));
        session.CompletePreparation();
        Assert.True((await install).Applicable);
        Assert.Null(refused);
        session.ShowInterface(reveal with { To = .75f });
        session.Frame();

        Assert.True(session.Client.TryUiFrame(default, WorkshopUiTarget.Hint, out var opacity));
        Assert.Equal(new AnimationOpacity(.75f), opacity);
    }

    /// <summary>Control: a channel that no part of the drawn world declares is refused, so a wrong route is never taken for an early one.</summary>
    [Fact]
    public async Task AChannelThatNoPartOfTheWorldDeclaresIsRefused()
    {
        await using var session = await Bench();
        var owned = session.Declared(Battery, 0);
        session.DeliverChannels(Batch(session.Schedule.World.WorldGeneration, default, owned with { Target = new(owned.Target.Value + 999) }));
        Assert.Throws<ArgumentException>(() => session.Client.TryDeclaredFrame(session.At(default), Battery, out _));
    }

    private static AnimationChannelBatch Batch(SimulationEpoch world, PhysicalTime moment, WorkshopAnimationControl channel) =>
        new(new(101, 206), world, moment, [new(channel.Target, 0, channel.Property, channel.To)]);

    private static WorkshopConstruction Bench(float x) =>
        new(new(1), WorkshopCadenceSettings.Default(), new(PlacedParts.Battery(Battery, x, 1, 0)));

    private static async Task<WorkshopActivationAnimationTests.NativeClient> Bench()
    {
        var session = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        await session.Construct(Bench(0));
        return session;
    }

    /// <summary>Starts the next installation and stops at the browser's Commit, which the Simulation has already sent.</summary>
    private static (Task<WorkshopDelivery> Install, WorkshopSchedule Ahead) HoldCommit(
        WorkshopActivationAnimationTests.NativeClient session, NextInstall next)
    {
        var sent = new List<WorkshopSchedule>();
        session.BrowserScheduleOutput = bytes =>
        {
            if (RuntimeTestServices.Core.Codecs.Schedules.ReadHeader(bytes).Kind == ScheduleControlKind.Commit)
                sent.Add(RuntimeTestServices.Core.Codecs.Schedules.ReadCommit(bytes, out _));
        };
        session.HoldPreparation = true;
        var install = next switch
        {
            NextInstall.Edit => session.Construct(Bench(1)),
            NextInstall.Run => session.Client.Execute(WorkshopCommandKind.Run),
            NextInstall.Reset => session.Client.Execute(WorkshopCommandKind.Reset),
            NextInstall.Cadence => session.Client.Execute(WorkshopCommandKind.ConfigureCadence,
                settings: WorkshopCadenceSettings.Default() with { Simulation = SimulationCadence.Hz60 }),
            _ => throw new ArgumentOutOfRangeException(nameof(next))
        };
        Assert.False(install.IsCompleted);
        session.HoldPreparation = false;
        return (install, Assert.Single(sent));
    }
}
