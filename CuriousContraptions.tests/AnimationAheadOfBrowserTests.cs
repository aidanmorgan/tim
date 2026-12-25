using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Tests;

/// <summary>Each worker installs a world on its own, so the Animation worker can publish for the next one before the browser has handled
/// the Simulation's Commit. That output is early, not foreign: refusing it retires the Animation consumer, and every declared
/// animation then stands still for the rest of the session.</summary>
public sealed class AnimationAheadOfBrowserTests
{
    public enum NextInstall { Edit, Run, Reset, Cadence }
    public enum ForeignOutput { UnknownTarget, LaterWorldInThisInstallation, LaterInstallationOfAnEarlierWorld, LaterCadenceInThisInstallation }

    private static readonly GpuBodyId Battery = new(1);

    [Theory]
    [InlineData(NextInstall.Edit)]
    [InlineData(NextInstall.Run)]
    [InlineData(NextInstall.Reset)]
    [InlineData(NextInstall.Cadence)]
    public async Task ADeclaredChannelStillMovesAfterAnOutputThatPrecedesItsCommit(NextInstall next)
    {
        using var session = await Bench();
        var channel = session.Declared(Battery, 0);
        var (install, ahead) = HoldCommit(session, next);
        var early = channel with { World = ahead.World.WorldGeneration, Generation = ahead.World.Epoch.Value, To = channel.From };

        var refused = Record.Exception(() => session.Output(early, AnimationOutputKind.Sample, 200, ahead.Revision));
        session.CompletePreparation();
        Assert.True((await install).Applicable);
        Assert.Null(refused);
        session.Output(early with { To = channel.To }, AnimationOutputKind.Sample, 201, ahead.Revision);
        session.Frame();

        Assert.True(session.Client.TryDeclaredFrame(default, Battery, out var samples));
        Assert.Equal(RuntimeTestServices.Core.Codecs.Animation.Value(channel.Property, channel.To), Assert.Single(samples).Value);
    }

    [Fact]
    public async Task AShaftIsStillDrawnAfterGeometryThatPrecedesItsCommit()
    {
        using var session = new WorkshopActivationAnimationTests.NativeClient();
        await session.Construct(MechanicalLinkPresentationTests.Construction(System.Numerics.Quaternion.Identity, new(0f, 4f, 0f)));
        var (install, ahead) = HoldCommit(session, NextInstall.Reset);

        var refused = Record.Exception(() => session.Client.ReceiveAnimation(Shaft(session, ahead, ahead.FirstAnimation, Delivered)));
        session.CompletePreparation();
        Assert.True((await install).Applicable);
        Assert.Null(refused);
        session.Frame();
        session.Client.ReceiveAnimation(Shaft(session, ahead, new(ahead.FirstAnimation.Value + 1), Delivered));
        session.Frame();

        Assert.Equal(Delivered, Assert.Single(session.Client.MechanicalFrames(default)).SourceMarker);
    }

    [Fact]
    public async Task TheHintStillFadesAfterASampleThatPrecedesANewCadence()
    {
        using var session = await Bench();
        session.Client.ControlUi(WorkshopUiTarget.Hint, AnimationControlKind.Reveal, true);
        var reveal = session.Controls[^1];
        session.Output(reveal with { To = .25f }, AnimationOutputKind.Acknowledgement);
        var (install, ahead) = HoldCommit(session, NextInstall.Cadence);

        var refused = Record.Exception(() => session.Output(reveal with { To = .5f }, AnimationOutputKind.Sample, 200, ahead.Revision));
        session.CompletePreparation();
        Assert.True((await install).Applicable);
        Assert.Null(refused);
        session.Output(reveal with { To = .75f }, AnimationOutputKind.Sample, 201, ahead.Revision);
        session.Frame();

        Assert.True(session.Client.TryUiFrame(default, WorkshopUiTarget.Hint, out var opacity));
        Assert.Equal(new AnimationOpacity(.75f), opacity);
    }

    /// <summary>A page that stood still for longer than a clock mapping lives has to renew it. A shaft is drawn meanwhile and afterwards.
    /// Defects excluded: the first geometry after the pause is refused, and declared animation ends; or it is dropped, and the shaft
    /// stands still until the clock is renewed.</summary>
    [Fact]
    public async Task AShaftIsDrawnWhileTheClockRenewsAndAfterIt()
    {
        var later = new System.Numerics.Vector3(8f, 8f, 8f);
        using var session = new WorkshopActivationAnimationTests.NativeClient();
        await session.Construct(MechanicalLinkPresentationTests.Construction(System.Numerics.Quaternion.Identity, new(0f, 4f, 0f)));
        var schedule = session.Schedule;

        session.StallBrowser(600);
        session.Client.ReceiveAnimation(Shaft(session, schedule, schedule.FirstAnimation, Delivered));
        Assert.Equal(Delivered, Assert.Single(session.Client.MechanicalFrames(default)).SourceMarker);

        session.AdvanceBrowserClockTo(new(session.NativeNow().Value + 200_000_000));
        session.Frame();
        session.Client.ReceiveAnimation(Shaft(session, schedule, new(schedule.FirstAnimation.Value + 1), later));
        session.Frame();
        Assert.Equal(later, Assert.Single(session.Client.MechanicalFrames(default)).SourceMarker);
    }

    // Control: an output whose identity no installation can have is refused, so a wrong route is never taken for an early one.
    [Theory]
    [InlineData(ForeignOutput.UnknownTarget)]
    [InlineData(ForeignOutput.LaterWorldInThisInstallation)]
    [InlineData(ForeignOutput.LaterInstallationOfAnEarlierWorld)]
    [InlineData(ForeignOutput.LaterCadenceInThisInstallation)]
    public async Task AnOutputNoInstallationOwnsIsRefused(ForeignOutput foreign)
    {
        using var session = await Bench();
        var owned = session.Declared(Battery, 0);
        var output = foreign switch
        {
            ForeignOutput.UnknownTarget => owned with { Target = new(owned.Target.Value + 999) },
            ForeignOutput.LaterWorldInThisInstallation => owned with { World = new(owned.World.Value + 1) },
            ForeignOutput.LaterInstallationOfAnEarlierWorld => owned with
                { World = new(owned.World.Value - 1), Generation = owned.Generation + 1 },
            _ => owned
        };
        var cadence = foreign == ForeignOutput.LaterCadenceInThisInstallation
            ? new CadenceRevision(session.Schedule.Revision.Value + 1) : session.Schedule.Revision;
        Assert.Throws<ArgumentException>(() => session.Output(output, AnimationOutputKind.Sample, 200, cadence));
    }

    private static WorkshopConstruction Bench(float x) =>
        new(new(1), WorkshopCadenceSettings.Default(), new(PlacedParts.Battery(Battery, x, 1, 0)));

    private static async Task<WorkshopActivationAnimationTests.NativeClient> Bench()
    {
        var session = new WorkshopActivationAnimationTests.NativeClient();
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

    /// <summary>A marker no installed shaft has, so a delivered sample is told from its installation's own endpoint.</summary>
    private static readonly System.Numerics.Vector3 Delivered = new(7f, 7f, 7f);

    private static byte[] Shaft(WorkshopActivationAnimationTests.NativeClient session, WorkshopSchedule schedule, PulseOrdinal pulse,
        System.Numerics.Vector3 marker)
    {
        var core = RuntimeTestServices.Core;
        var geometry = MechanicalLinkPresentation.Evaluate(Assert.Single(session.InstalledScene.MechanicalLinks),
            session.Committed, session.InstalledScene.Physics) with { SourceMarker = marker };
        return core.Codecs.Animation.Geometry(new(101, 206), new(1), schedule.Revision, new(schedule.World.WorldGeneration,
            schedule.World.Epoch.Value, pulse, core.Scheduling.Deadline(schedule.Settings.AnimationRate, pulse), geometry));
    }
}
