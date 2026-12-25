using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;
using NativeClient = CuriousContraptions.Tests.WorkshopActivationAnimationTests.NativeClient;

namespace CuriousContraptions.Tests;

/// <summary>On a slow device the question for the master time is answered too late to count: in the page, in the Animation worker or in
/// both. The words of each installation tell both enough of the time, so the hint still fades in and SOLVED! still appears, through the real worker and
/// the real page, also when such a word arrives late.</summary>
public sealed class AnimationWithoutAClockTests
{
    private const long Millisecond = 1_000_000;
    /// <summary>Longer than an answer of the clock is good for.</summary>
    private const long ClockLost = 800 * Millisecond;
    /// <summary>The page draws this long after the worker has looked for its next pulse.</summary>
    private const long FrameAfterWorker = 5 * Millisecond;

    [Flags]
    public enum Unanswered { None = 0, Page = 1, Worker = 2 }

    public static TheoryData<Unanswered, int> ClocksAndLateness
    {
        get
        {
            var rows = new TheoryData<Unanswered, int>();
            foreach (var clocks in new[] { Unanswered.None, Unanswered.Page, Unanswered.Worker, Unanswered.Page | Unanswered.Worker })
                foreach (var late in new[] { 0, 300 }) rows.Add(clocks, late);
            return rows;
        }
    }

    private static void Pass(NativeClient session, long nanoseconds)
    {
        session.AdvanceWorkerClock(nanoseconds);
        session.AdvanceBrowserClockTo(session.WorkerNow());
    }

    private static void LoseClocks(NativeClient session, Unanswered clocks)
    {
        session.ClockUnanswered = clocks.HasFlag(Unanswered.Page);
        session.Animation.ClockUnanswered = clocks.HasFlag(Unanswered.Worker);
        Pass(session, ClockLost);
    }

    /// <summary>The page and the worker see the word that ends the next installation this much later than it was given.</summary>
    private static void DelayNextCommit(NativeClient session, int milliseconds)
    {
        session.BrowserScheduleOutput = Arrive;
        session.AnimationScheduleDelivery = bytes => { Arrive(bytes); session.DeliverAnimationControl(bytes); };

        void Arrive(byte[] bytes)
        {
            if (milliseconds == 0 || RuntimeTestServices.Core.Codecs.Schedules.ReadHeader(bytes).Kind != ScheduleControlKind.Commit) return;
            session.AdvanceWorkerClock(milliseconds * Millisecond);
            session.StallBrowser(milliseconds);
            milliseconds = 0;
        }
    }

    /// <summary>What the page draws of the target in each of the next frames, one for each pulse of the worker.</summary>
    private static List<float> Watch(NativeClient session, WorkshopUiTarget target, WorkshopPresentationSample machine, int frames,
        Action<int>? before = null)
    {
        var rate = session.Schedule.Settings.AnimationRate;
        var scheduling = RuntimeTestServices.Core.Scheduling;
        var pulse = scheduling.Due(rate, new(session.WorkerNow().Value)).Value;
        var shown = new List<float>();
        for (var frame = 0; frame < frames; frame++)
        {
            before?.Invoke(frame);
            Pass(session, scheduling.Deadline(rate, new(++pulse)).Value + Millisecond - session.WorkerNow().Value);
            session.ServiceAnimation();
            Pass(session, FrameAfterWorker);
            if (session.FrameNow(out var drawn)) machine = drawn;
            // A frame without a new sample keeps what the page drew.
            shown.Add(session.Client.TryUiFrame(machine, target, out var opacity) ? opacity.Value : shown.LastOrDefault());
        }
        return shown;
    }

    private static void AssertFadesInWithEveryFrame(List<float> shown)
    {
        // The first frame may lie before the first sample's time.
        Assert.All(shown.Skip(1).Zip(shown.Skip(2)), pair =>
            Assert.True(pair.Second > pair.First || pair is (1f, 1f), $"stood at {pair.First}: {string.Join(' ', shown)}"));
        Assert.Equal(1f, shown[^1]);
        Assert.Contains(shown, opacity => opacity is > 0f and < 1f);
    }

    private static async Task Apply(NativeClient session, WorkshopCommandKind command) =>
        Assert.Equal(WorkshopCommandOutcome.Applied, (await session.Client.Execute(command)).Response.Result.Outcome);

    private static async Task<NativeClient> Bench()
    {
        var session = new NativeClient();
        await session.Construct(new(new(1), WorkshopCadenceSettings.Default(), new(PlacedParts.Battery(new(1), 0, 1, 0))));
        session.QualifyAnimationClock();
        return session;
    }

    private static void RevealHint(NativeClient session)
    {
        session.Client.ControlUi(WorkshopUiTarget.Hint, AnimationControlKind.Reveal, true);
        Assert.Equal(AnimationOutputKind.Acknowledgement, session.AnswerFromAnimationWorker());
    }

    [Theory]
    [MemberData(nameof(ClocksAndLateness))]
    public async Task TheHintFadesInAfterAReset(Unanswered clocks, int resetLate)
    {
        using var session = await Bench();
        await Apply(session, WorkshopCommandKind.Run);
        LoseClocks(session, clocks);
        DelayNextCommit(session, resetLate);
        await Apply(session, WorkshopCommandKind.Reset);
        RevealHint(session);
        AssertFadesInWithEveryFrame(Watch(session, WorkshopUiTarget.Hint, default, 15));
    }

    [Theory]
    [MemberData(nameof(ClocksAndLateness))]
    public async Task SolvedAppearsOverAPausedMachine(Unanswered clocks, int pauseLate)
    {
        using var session = new NativeClient();
        await session.Construct(PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle,
            new("first_principles"), new(2), WorkshopCadenceSettings.Default(), new(1), new(1f)));
        session.QualifyAnimationClock();
        await Apply(session, WorkshopCommandKind.Run);
        var machine = default(WorkshopPresentationSample);
        var before = session.Controls.Count;
        for (var tick = 0; tick < 1200 && session.Controls.Count == before; tick++)
        {
            await session.Advance(1);
            if (session.FrameNow(out var drawn)) machine = drawn;
        }
        Assert.Equal(WorkshopUiTarget.Goal, session.ControlledUiTarget());
        LoseClocks(session, clocks);
        Assert.Equal(AnimationOutputKind.Acknowledgement, session.AnswerFromAnimationWorker());
        DelayNextCommit(session, pauseLate);
        await Apply(session, WorkshopCommandKind.Pause);
        // It appears whole, with no fade. The first frame may lie before the first sample's time.
        Assert.Equal(1f, Watch(session, WorkshopUiTarget.Goal, machine, 2)[^1]);
    }

    /// <summary>The master clock is corrected back and only the page learns of it, so the worker stays ahead of the page by that much.
    /// failure: what the worker sends is thrown away before the page shows it, so a fade, a lamp or a fan blade stands still.</summary>
    [Theory]
    [InlineData(40)]
    [InlineData(400)]
    public async Task TheHintFadesInWhileTheWorkerIsAheadOfThePage(int milliseconds)
    {
        using var session = await Bench();
        session.SetMasterBack(-milliseconds);
        Pass(session, ClockLost);
        session.Animation.ClockUnanswered = true;
        session.SetMasterBack(milliseconds);
        Pass(session, ClockLost);
        RevealHint(session);
        AssertFadesInWithEveryFrame(Watch(session, WorkshopUiTarget.Hint, default, 15));
    }

    /// <summary>In the middle of a fade both learn that the master clock is 40 ms behind what they were told before.</summary>
    [Fact]
    public async Task AFadeNeverGoesBackWhenTheClockIsCorrected()
    {
        using var session = await Bench();
        Pass(session, ClockLost);
        RevealHint(session);
        var shown = Watch(session, WorkshopUiTarget.Hint, default, 45, frame => { if (frame == 4) session.SetMasterBack(40); });
        Assert.InRange(shown[3], .01f, .99f);
        Assert.All(shown.Zip(shown.Skip(1)), pair => Assert.True(pair.Second >= pair.First, $"went back: {string.Join(' ', shown)}"));
        Assert.Equal(1f, shown[^1]);
    }
}
