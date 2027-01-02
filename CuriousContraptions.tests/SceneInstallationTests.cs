using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>RUN-START: a scene travels when it is installed, and at no other time. Every other installation names the installed one. Each
/// rule holds at both readers, the page and the Animation worker, and after each refusal the true control is still accepted.</summary>
public sealed class SceneInstallationTests
{
    private const string NoName = "Prepared endpoint names no scene.";
    private const string CarriedWrongly = "Only the installation of a new scene carries it.";
    private const string OtherName = "Prepared endpoint names another scene than the installed one.";
    private const string OtherCarried = "Prepared endpoint carries another scene than it names.";
    private const string OtherSettings = "Prepared endpoint has other settings than its scene.";
    private static readonly CompiledSceneId NeverInstalled = new(ulong.MaxValue);

    [Theory]
    [InlineData(WorkshopRuntimeRole.Browser)]
    [InlineData(WorkshopRuntimeRole.Animation)]
    public async Task ARunItsPausesItsEndAndAResetNameTheInstalledSceneAndCarryNone(WorkshopRuntimeRole reader)
    {
        await using var session = await Session.OpenAsync(reader);
        await session.Construct(2);
        var earlier = session.Native.InstalledScene.Identity;
        await session.Construct(3);
        var scene = session.Native.InstalledScene;
        var seen = new List<ScheduleTransition>();
        session.Prepared = control =>
        {
            var transition = PrepareControl.Transition(control);
            var endpoint = PrepareControl.Endpoint(control);
            seen.Add(transition);
            Assert.Null(endpoint.Scene);
            Assert.Equal(scene.Identity, endpoint.InstalledScene);
            foreach (var other in new[] { earlier, NeverInstalled })
                Assert.Equal(OtherName, session.Refusal(PrepareControl.Alter(control, endpoint with { InstalledScene = other })));
            Assert.Equal(CarriedWrongly, session.Refusal(PrepareControl.Alter(control, endpoint with { Scene = scene })));
            Assert.Equal("Schedule proposal changes settings without changing cadence.",
                session.Refusal(PrepareControl.Alter(control, endpoint, settings: Longer(scene.Settings))));
            // The end of a Run without a name cannot even be written.
            if (transition != ScheduleTransition.Completed)
                Assert.Equal(NoName, session.Refusal(PrepareControl.Alter(control, endpoint with { InstalledScene = null })));
        };

        await session.Do(WorkshopCommandKind.Run);
        await session.Native.Advance(1);
        await session.Do(WorkshopCommandKind.Pause);
        await session.Do(WorkshopCommandKind.Step);
        await session.Do(WorkshopCommandKind.Resume);
        await session.Native.Advance(checked((int)(scene.Settings.RunTickLimit - session.Native.Committed.Tick.Value)));
        await session.Native.CompleteRun();
        await session.Do(WorkshopCommandKind.Reset);

        Assert.Equal([ScheduleTransition.Run, ScheduleTransition.Pause, ScheduleTransition.Step, ScheduleTransition.Resume,
            ScheduleTransition.Completed, ScheduleTransition.Reset], seen);
    }

    [Theory]
    [InlineData(WorkshopRuntimeRole.Browser)]
    [InlineData(WorkshopRuntimeRole.Animation)]
    public async Task TheInstallationOfANewSceneCarriesItUnderItsOwnNewName(WorkshopRuntimeRole reader)
    {
        await using var session = await Session.OpenAsync(reader);
        await session.Construct(2);
        var earlier = session.Native.InstalledScene.Identity;
        var asked = 0;
        session.Prepared = control =>
        {
            asked++;
            var endpoint = PrepareControl.Endpoint(control);
            var scene = Assert.IsAssignableFrom<ICompiledScene>(endpoint.Scene);
            Assert.Equal(scene.Identity, endpoint.InstalledScene);
            Assert.NotEqual(earlier, scene.Identity);
            Assert.Equal(NoName, session.Refusal(PrepareControl.Alter(control, endpoint with { InstalledScene = null })));
            Assert.Equal(CarriedWrongly, session.Refusal(PrepareControl.Alter(control, endpoint with { Scene = null })));
            Assert.Equal(OtherCarried, session.Refusal(PrepareControl.Alter(control, endpoint with { InstalledScene = earlier })));
            Assert.Equal(OtherSettings, session.Refusal(PrepareControl.Alter(control, endpoint, settings: Longer(scene.Settings))));
        };

        await session.Construct(3);

        Assert.Equal(1, asked);
        Assert.NotEqual(earlier, session.Native.InstalledScene.Identity);
    }

    [Theory]
    [InlineData(WorkshopRuntimeRole.Browser)]
    [InlineData(WorkshopRuntimeRole.Animation)]
    public async Task TheFirstInstallationOfASessionMustBringItsScene(WorkshopRuntimeRole reader)
    {
        string? refusal = null;
        await using var session = await Session.OpenAsync(reader, (native, control) => refusal ??= Session.Refusal(native, reader,
            PrepareControl.Alter(control, PrepareControl.Endpoint(control) with { Scene = null }, ScheduleTransition.Reset)));

        Assert.Equal("Invalid initial schedule proposal.", refusal);
        Assert.Equal(WorldPlayback.Building, session.Native.Schedule.World.Playback);
    }

    /// <summary>Both Runs, or both machines, belong to one session, so only the order of the controls tells them apart when the name does
    /// not: here also with the installed predecessor written into the late control.</summary>
    [Theory]
    [InlineData(WorkshopRuntimeRole.Browser, true)]
    [InlineData(WorkshopRuntimeRole.Browser, false)]
    [InlineData(WorkshopRuntimeRole.Animation, true)]
    [InlineData(WorkshopRuntimeRole.Animation, false)]
    public async Task ALateAnswerToAnEarlierRunChangesNothing(WorkshopRuntimeRole reader, bool otherMachine)
    {
        await using var session = await Session.OpenAsync(reader);
        await session.Construct(2);
        byte[]? late = null;
        session.Prepared = control => late = control;
        await session.Do(WorkshopCommandKind.Run);
        session.Prepared = null;
        await session.Native.Advance(1);
        await session.Do(WorkshopCommandKind.Reset);
        if (otherMachine) await session.Construct(3);
        await session.Do(WorkshopCommandKind.Run);
        await session.Native.Advance(1);

        Assert.Equal(reader == WorkshopRuntimeRole.Browser ? "Stale browser schedule Prepare." : "Stale Animation installation.",
            session.Refusal(late!));
        // The Animation worker sees even earlier that this Run would begin while another one is under way.
        Assert.Equal(reader == WorkshopRuntimeRole.Browser ? "Schedule proposal repeats an admitted owner."
            : "Animation playback Prepare changes the committed timed endpoint.", session.Refusal(
            PrepareControl.Alter(late!, PrepareControl.Endpoint(late!), predecessor: session.Native.Schedule)));

        await session.Native.Advance(1);
        await session.Do(WorkshopCommandKind.Pause);
        Assert.Equal(new SimulationTick(2), session.Committed.Read.Tick);
        Assert.Equal(session.Native.Committed.Epoch, session.Committed.Read.Epoch);
    }

    [Theory]
    [InlineData(WorkshopRuntimeRole.Browser)]
    [InlineData(WorkshopRuntimeRole.Animation)]
    public async Task AnAnswerOfAnEarlierSessionIsRefusedAlthoughItNamesTheSameNumber(WorkshopRuntimeRole reader)
    {
        await using var session = await Session.OpenAsync(reader);
        await session.Construct(2);
        string? refusal = null;
        session.Prepared = control =>
        {
            var earlier = PrepareControl.Endpoint(control) with { Session = new(31, 47) };
            refusal = session.Refusal(PrepareControl.Alter(control, earlier));
        };

        await session.Do(WorkshopCommandKind.Run);

        Assert.Equal(reader == WorkshopRuntimeRole.Browser ? "Foreign browser schedule control."
            : "Wrong Animation schedule identity or route.", refusal);
    }

    private static WorkshopCadenceSettings Longer(WorkshopCadenceSettings settings) =>
        settings with { RunLength = new(settings.RunLength.Seconds * 2) };

    /// <summary>One real page with its Simulation and Animation worker, seen at the entrance of one of the two readers.</summary>
    private sealed class Session : IAsyncDisposable
    {
        private readonly WorkshopRuntimeRole _reader;

        private Session(WorkshopRuntimeRole reader) => _reader = reader;

        /// <param name="reader">The one whose entrance is watched.</param>
        /// <param name="first">Called with each Prepare from the start, before the reader takes it.</param>
        public static async Task<Session> OpenAsync(WorkshopRuntimeRole reader, Action<WorkshopActivationAnimationTests.NativeClient, byte[]>? first = null)
        {
            var session = new Session(reader);
            session.Native = await WorkshopActivationAnimationTests.NativeClient.CreateAsync(configureTransport: native =>
            {
                if (reader == WorkshopRuntimeRole.Browser) native.BrowserScheduleOutput = control => Hear(native, control);
                else native.AnimationScheduleDelivery = control =>
                {
                    Hear(native, control);
                    native.DeliverAnimationControl(control);
                };
            });
            return session;

            void Hear(WorkshopActivationAnimationTests.NativeClient native, byte[] control)
            {
                if (WorkshopScheduleWire.ReadHeader(control).Kind != ScheduleControlKind.Prepare) return;
                first?.Invoke(native, control);
                session.Prepared?.Invoke(control);
            }
        }

        public WorkshopActivationAnimationTests.NativeClient Native { get; private set; } = null!; // OpenAsync sets it before it hands this out.
        public Action<byte[]>? Prepared { get; set; }
        public WorkshopResponse Committed =>
            Native.Client.Observation.Query(Native.Client.Observation.Session, WorkshopObservationQuery.Committed).Value;

        public string Refusal(byte[] control) => Refusal(Native, _reader, control);

        public static string Refusal(WorkshopActivationAnimationTests.NativeClient native, WorkshopRuntimeRole reader, byte[] control) =>
            Assert.Throws<ArgumentException>(() =>
            {
                if (reader == WorkshopRuntimeRole.Browser) native.DeliverScheduleControl(control);
                else native.DeliverAnimationControl(control);
            }).Message;

        public async Task Construct(ulong revision) => Assert.True((await Native.Construct(new(new(revision),
            WorkshopCadenceSettings.Default() with { RunLength = new(.1f) },
            new(WorkshopInput.Generic(RuntimeTestServices.Bundle, new PartId("ball"), new(18), 3, 7, 0, 0, 0, 0, 1))))).Applicable);

        public async Task Do(WorkshopCommandKind kind) => Assert.True((await Native.Client.Execute(kind)).Applicable);

        public ValueTask DisposeAsync() => Native.DisposeAsync();
    }
}
