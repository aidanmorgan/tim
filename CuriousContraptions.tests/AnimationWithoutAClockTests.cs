using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;
using NativeClient = CuriousContraptions.Tests.WorkshopActivationAnimationTests.NativeClient;

namespace CuriousContraptions.Tests;

/// <summary>The clocks of the page and its workers are hours apart, and on a slow device the words of an installation arrive late. The
/// hint still fades in and SOLVED! still appears, through the real worker and the real page: neither needs a clock of another
/// worker.</summary>
public sealed class AnimationWithoutAClockTests
{
    private const long Millisecond = 1_000_000;
    /// <summary>The page draws this long after the worker has looked for its next pulse.</summary>
    private const long FrameAfterWorker = 5 * Millisecond;

    private static void Pass(NativeClient session, long nanoseconds)
    {
        session.AdvanceWorkerClock(nanoseconds);
        session.AdvanceBrowserClockTo(session.WorkerNow());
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
    private static List<float> Watch(NativeClient session, WorkshopUiTarget target, WorkshopPresentationSample machine, int frames)
    {
        var rate = session.Schedule.Settings.AnimationRate;
        var pulse = WorkshopPulse.Due(rate, new(session.WorkerNow().Value)).Value;
        var shown = new List<float>();
        for (var frame = 0; frame < frames; frame++)
        {
            Pass(session, WorkshopPulse.Deadline(rate, new(++pulse)).Value + Millisecond - session.WorkerNow().Value);
            session.ServiceAnimation();
            Pass(session, FrameAfterWorker);
            if (session.FrameNow(out var drawn)) machine = drawn;
            Assert.True(session.Client.TryUiFrame(machine, target, out var opacity), $"frame {frame} draws nothing");
            shown.Add(opacity.Value);
        }
        return shown;
    }

    private static async Task Apply(NativeClient session, WorkshopCommandKind command) =>
        Assert.Equal(WorkshopCommandOutcome.Applied, (await session.Client.Execute(command)).Response.Result.Outcome);

    [Theory]
    [InlineData(0)]
    [InlineData(300)]
    public async Task TheHintFadesInAfterAReset(int resetLate)
    {
        await using var session = await NativeClient.CreateAsync();
        await session.Construct(new(new(1), WorkshopCadenceSettings.Default(), new(PlacedParts.Battery(new(1), 0, 1, 0))));
        await Apply(session, WorkshopCommandKind.Run);
        DelayNextCommit(session, resetLate);
        await Apply(session, WorkshopCommandKind.Reset);
        session.Client.ControlUi(WorkshopUiTarget.Hint, AnimationControlKind.Reveal, true);
        Assert.Equal(AnimationOutputKind.Acknowledgement, session.AnswerFromAnimationWorker());

        var shown = Watch(session, WorkshopUiTarget.Hint, default, 15);
        Assert.All(shown.Zip(shown.Skip(1)), pair =>
            Assert.True(pair.Second > pair.First || pair is (1f, 1f), $"stood at {pair.First}: {string.Join(' ', shown)}"));
        Assert.Equal(1f, shown[^1]);
        Assert.Contains(shown, opacity => opacity is > 0f and < 1f);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(300)]
    public async Task SolvedAppearsOverAPausedMachine(int pauseLate)
    {
        await using var session = await NativeClient.CreateAsync();
        await session.Construct(PuzzleCatalogue.CreateSolution(RuntimeTestServices.Core.Supply, RuntimeTestServices.Bundle,
            new("first_principles"), new(2), WorkshopCadenceSettings.Default(), new(1), new(1f)));
        await Apply(session, WorkshopCommandKind.Run);
        var machine = default(WorkshopPresentationSample);
        var before = session.Controls.Count;
        for (var tick = 0; tick < 1200 && session.Controls.Count == before; tick++)
        {
            await session.Advance(1);
            if (session.FrameNow(out var drawn)) machine = drawn;
        }
        Assert.Equal(WorkshopUiTarget.Goal, session.ControlledUiTarget());
        Assert.Equal(AnimationOutputKind.Acknowledgement, session.AnswerFromAnimationWorker());
        DelayNextCommit(session, pauseLate);
        await Apply(session, WorkshopCommandKind.Pause);
        Assert.Equal(1f, Assert.Single(Watch(session, WorkshopUiTarget.Goal, machine, 1))); // It appears whole, with no fade.
    }
}
