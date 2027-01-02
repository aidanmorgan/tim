using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Tests;

/// <summary>The page draws each part's own animated values and tells the Animation worker which parts are hidden, at a cost that follows
/// the values which exist (ENGINE-SPEED-1). Every test runs the production client as the world does in one display frame: every part's
/// visibility, the frame, every part's values.</summary>
public sealed class DeclaredPresentationIndexTests
{
    private static readonly GpuBodyId First = new(1), Second = new(2), Third = new(3);

    private static IWorkshopInstance Battery(GpuBodyId id) => PlacedParts.Battery(id, 3f * id.Value, 1, 0);

    private static async Task<WorkshopActivationAnimationTests.NativeClient> Bench(int parts)
    {
        var session = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        await Install(session, [.. Enumerable.Range(1, parts).Select(id => Battery(new((ulong)id)))]);
        return session;
    }

    private static Task<WorkshopDelivery> Install(WorkshopActivationAnimationTests.NativeClient session, params IWorkshopInstance[] parts) =>
        session.Construct(new(new(1), WorkshopCadenceSettings.Default(), new(parts)));

    /// <summary>One display frame at a moment of the machine, and what it draws of each part's first animated value.</summary>
    private static Dictionary<GpuBodyId, float> Draw(WorkshopActivationAnimationTests.NativeClient session, PhysicalTime moment,
        IReadOnlyCollection<GpuBodyId> parts, params GpuBodyId[] hidden)
    {
        foreach (var part in parts) session.Client.SetDeclaredVisible(part, !hidden.Contains(part));
        session.Frame();
        var drawn = new Dictionary<GpuBodyId, float>();
        foreach (var part in parts)
            if (session.Client.TryDeclaredFrame(session.At(moment), part, out var samples))
                drawn.Add(part, BitConverter.UInt32BitsToSingle(samples.Single(sample => sample.Binding == 0).Value.CanonicalBits));
        return drawn;
    }

    /// <summary>The Animation worker's batch for a moment, with these parts' first values.</summary>
    private static void Animate(WorkshopActivationAnimationTests.NativeClient session, PhysicalTime moment,
        params (GpuBodyId Part, float Value)[] values) =>
        session.Show(moment, [.. values.Select(value => session.Declared(value.Part, 0) with { To = value.Value })]);

    /// <summary>Architecture guard: a frame's work has no observable but its time, which no test may measure. Failure: every value visited
    /// for every part → 16 times the visits at 4 times the parts → once for each value at both, and none in a frame between two batches.</summary>
    [Theory]
    [InlineData(4)]
    [InlineData(16)]
    public async Task AFrameVisitsEachAnimatedValueOnceHoweverManyPartsThereAre(int count)
    {
        await using var session = await Bench(count);
        var tracks = session.InstalledScene.Presentation;
        var parts = tracks.Select(track => track.Owner).Distinct().ToArray();
        Assert.Equal(count, parts.Length);
        session.Show(default, [.. tracks.Select(track => session.Declared(track.Owner, track.Binding))]);
        var before = session.Client.DeclaredVisits;
        Assert.Equal(count, Draw(session, default, parts).Count);
        Assert.Equal(tracks.Length, session.Client.DeclaredVisits - before);
        Assert.Equal(count, Draw(session, new(1), parts).Count);
        Assert.Equal(tracks.Length, session.Client.DeclaredVisits - before);
        Assert.Empty(session.Controls);
    }

    [Fact]
    public async Task AHiddenPartStopsAndResumesWhileItsNeighbourGoesOn()
    {
        await using var session = await Bench(2);
        GpuBodyId[] parts = [First, Second];
        Animate(session, new(4), (First, .25f), (Second, .5f));
        Assert.Equal((Second, .5f), Pair(Assert.Single(Draw(session, new(4), parts, hidden: First))));
        var hide = Assert.Single(session.Controls);
        Assert.Equal((session.Declared(First, 0).Target, false), (hide.Target, hide.Visible));
        session.Output(hide, AnimationOutputKind.Acknowledgement);
        // The worker leaves a hidden part out of its batches.
        Animate(session, new(8), (Second, .75f));
        Assert.Equal((Second, .75f), Pair(Assert.Single(Draw(session, new(8), parts, hidden: First))));

        // What was drawn before the part was hidden does not come back; its next value does.
        Assert.Equal(Second, Assert.Single(Draw(session, new(8), parts)).Key);
        var show = session.Controls[^1];
        Assert.Equal((2, hide.Target, true), (session.Controls.Count, show.Target, show.Visible));
        session.Output(show, AnimationOutputKind.Acknowledgement);
        Animate(session, new(12), (First, 1f), (Second, .75f));
        Assert.Equal(1f, Draw(session, new(12), parts)[First]);
        Assert.Equal(2, session.Controls.Count);

        static (GpuBodyId, float) Pair(KeyValuePair<GpuBodyId, float> drawn) => (drawn.Key, drawn.Value);
    }

    [Fact]
    public async Task PartsHiddenTogetherAreEachToldToTheWorker()
    {
        await using var session = await Bench(3);
        GpuBodyId[] parts = [First, Second, Third];
        // The worker takes one control at a time.
        for (var told = 0; told < 4; told++)
        {
            Draw(session, default, parts, hidden: [First, Third]);
            if (session.Controls.Count > told) session.Output(session.Controls[told], AnimationOutputKind.Acknowledgement);
        }
        Assert.All(session.Controls, control => Assert.False(control.Visible));
        Assert.Equal([First, Third], session.Controls.Select(control =>
            session.InstalledScene.Presentation.Single(track => track.Target == control.Target).Owner));
    }

    private static async Task Apply(WorkshopActivationAnimationTests.NativeClient session, WorkshopCommandKind command) =>
        Assert.Equal(WorkshopCommandOutcome.Applied, (await session.Client.Execute(command,
            settings: command == WorkshopCommandKind.ConfigureCadence
                ? WorkshopCadenceSettings.Default() with { Simulation = SimulationCadence.Hz60 } : null)).Response.Result.Outcome);

    /// <summary>The page shows or hides the part, and the real worker answers what the page sends for it, if anything.</summary>
    private static void ShowAndAnswer(WorkshopActivationAnimationTests.NativeClient session, bool shown)
    {
        var before = session.Controls.Count;
        session.Client.SetDeclaredVisible(First, shown);
        if (session.Controls.Count > before) Assert.Equal(AnimationOutputKind.Acknowledgement, session.AnswerFromAnimationWorker());
    }

    /// <summary>Whether the real worker's newest batch has a value of the part. A machine that runs makes a few ticks first; one that stands
    /// is drawn at the moment at which it stands.</summary>
    private static async Task<bool> WorkerAnimates(WorkshopActivationAnimationTests.NativeClient session)
    {
        if (session.SimulationPhase == WorkshopSimulationPhase.Running) await session.AdvanceWithoutDelivery(8);
        session.ServiceAnimation();
        var newest = new PhysicalTime(session.Committed.Tick.Value * session.InstalledScene.Settings.PhysicalStepsPerCommit);
        return session.Client.TryDeclaredFrame(session.At(newest), First, out _);
    }

    /// <summary>Failure: the page takes the worker to show every part after each installation, but Run and Pause keep the worker's
    /// presentation → a part shown again before the next frame is never told → it stands still.</summary>
    [Theory]
    [InlineData(WorkshopCommandKind.Run, false)]
    [InlineData(WorkshopCommandKind.Run, true)]
    [InlineData(WorkshopCommandKind.Pause, false)]
    [InlineData(WorkshopCommandKind.Pause, true)]
    [InlineData(WorkshopCommandKind.Reset, false)]
    [InlineData(WorkshopCommandKind.Reset, true)]
    [InlineData(WorkshopCommandKind.ConfigureCadence, false)]
    [InlineData(WorkshopCommandKind.ConfigureCadence, true)]
    public async Task APartHiddenBeforeACommandMovesAgainWhenItIsShownAfterIt(WorkshopCommandKind command, bool frameBetween)
    {
        await using var session = await Bench(1);
        if (command is WorkshopCommandKind.Pause or WorkshopCommandKind.Reset) await Apply(session, WorkshopCommandKind.Run);
        ShowAndAnswer(session, shown: false);
        await Apply(session, command);
        if (frameBetween)
        {
            ShowAndAnswer(session, shown: false);
            session.FrameNow(out _);
            Assert.False(await WorkerAnimates(session));
        }
        ShowAndAnswer(session, shown: true);
        Assert.True(await WorkerAnimates(session));
    }

    /// <summary>Failure: the worker takes a change from just before the command for a foreign one → it stops every animation.</summary>
    [Theory]
    [InlineData(WorkshopCommandKind.Run, AnimationOutputKind.Acknowledgement)]
    [InlineData(WorkshopCommandKind.Pause, AnimationOutputKind.Acknowledgement)]
    [InlineData(WorkshopCommandKind.Reset, AnimationOutputKind.Rejected)]
    public async Task AChangeThatReachesTheWorkerAfterACommandLeavesThePartRight(WorkshopCommandKind command, AnimationOutputKind answer)
    {
        await using var session = await Bench(1);
        if (command != WorkshopCommandKind.Run) await Apply(session, WorkshopCommandKind.Run);
        session.Client.SetDeclaredVisible(First, false);
        await Apply(session, command);
        Assert.Equal(answer, session.AnswerFromAnimationWorker());
        ShowAndAnswer(session, shown: true);
        Assert.True(await WorkerAnimates(session));
    }

    [Fact]
    public async Task EachInstalledMachineDrawsItsOwnPartsAndNoEarlierOnes()
    {
        await using var session = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        GpuBodyId[] everyPart = [First, Second, Third];
        // Added, removed, brought back by Undo or Load, in another order.
        foreach (var installed in new GpuBodyId[][] { [First], [First, Second, Third], [First, Third], [], [Third, Second, First] })
        {
            await Install(session, [.. installed.Select(Battery)]);
            AssertEachDrawsItsOwn(installed);
        }
        foreach (var command in new[] { WorkshopCommandKind.Run, WorkshopCommandKind.Reset })
        {
            await Apply(session, command);
            AssertEachDrawsItsOwn(everyPart);
        }

        void AssertEachDrawsItsOwn(GpuBodyId[] installed)
        {
            Animate(session, default, [.. installed.Select(part => (part, part.Value / 4f))]);
            Assert.Equal(installed.ToDictionary(part => part, part => part.Value / 4f), Draw(session, default, everyPart));
        }
    }
}
