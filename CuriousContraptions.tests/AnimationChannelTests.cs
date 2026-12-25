using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Tests;

/// <summary>What the Animation worker sends at each of its pulses is drawn, wherever the page's frames fall between the pulses. The page's
/// clock may be off by up to 8 ms, so a sample can arrive before the page reaches its time.</summary>
public sealed class AnimationChannelTests
{
    private const long Millisecond = 1_000_000;
    private const int Pulses = 120, NothingDrawn = -1;
    private const float ValueSteps = 4096;
    private static readonly GpuBodyId Battery = new(1);

    /// <summary>The frames just before, exactly on and just after a pulse, and between two, for each error of the page's clock.</summary>
    public static TheoryData<int, int> FramesAndClocks
    {
        get
        {
            var rows = new TheoryData<int, int>();
            foreach (var afterPulse in new[] { -1, 0, 1, 5 })
                foreach (var clock in new[] { -8, 0, 8 }) rows.Add(afterPulse, clock);
            return rows;
        }
    }

    private static async Task<WorkshopActivationAnimationTests.NativeClient> Bench()
    {
        var session = new WorkshopActivationAnimationTests.NativeClient();
        await session.Construct(new(new(1), WorkshopCadenceSettings.Default(), new(PlacedParts.Battery(Battery, 0, 1, 0))));
        return session;
    }

    private static int Number(float value) => (int)MathF.Round(value * ValueSteps);

    private static int DrawnByTheBattery(WorkshopActivationAnimationTests.NativeClient session) =>
        session.Client.TryDeclaredFrame(default, Battery, out var samples)
            ? Number(BitConverter.UInt32BitsToSingle(samples.Single().Value.CanonicalBits)) : NothingDrawn;

    private static ulong FirstPulse(WorkshopActivationAnimationTests.NativeClient session) =>
        RuntimeTestServices.Core.Scheduling.Due(session.Schedule.Settings.AnimationRate, new(session.NativeNow().Value)).Value + 10;

    private static MasterTimeNanoseconds TimeOf(WorkshopActivationAnimationTests.NativeClient session, ulong pulse) =>
        RuntimeTestServices.Core.Scheduling.Deadline(session.Schedule.Settings.AnimationRate, new(pulse));

    /// <summary>Sends one sample a pulse, each with its own number as its value, draws one frame a pulse, and returns the number of the
    /// newest sample sent and of the one drawn, for each frame.</summary>
    private static List<(int Sent, int Drawn)> Play(WorkshopActivationAnimationTests.NativeClient session, WorkshopAnimationControl channel,
        int afterPulse, int clock, Func<int> drawn)
    {
        var first = FirstPulse(session);
        var frames = new List<(int, int)>();
        for (var sent = 0; sent < Pulses; sent++)
        {
            var pulse = first + (ulong)sent;
            var at = TimeOf(session, pulse);
            if (afterPulse < 0) Draw(sent - 1);
            session.Output(channel with { To = sent / ValueSteps }, AnimationOutputKind.Sample, pulse, appliedAt: at);
            if (afterPulse >= 0) Draw(sent);
            void Draw(int newest)
            {
                session.AdvanceBrowserClockTo(new(at.Value + (afterPulse + clock) * Millisecond));
                session.FrameNow(out _);
                frames.Add((newest, drawn()));
            }
        }
        return frames;
    }

    private static void AssertMovesInEveryFrame(List<(int Sent, int Drawn)> frames)
    {
        // The first frames may lie before the first sample's time.
        var seen = frames.Skip(2).ToArray();
        Assert.All(seen, frame => Assert.InRange(frame.Drawn, frame.Sent - 1, frame.Sent));
        Assert.All(seen.Zip(seen.Skip(1)), pair => Assert.True(pair.Second.Drawn > pair.First.Drawn, $"stood at {pair.First.Drawn}"));
    }

    /// <summary>Defect excluded: only the newest sample was kept, and it was skipped while its time lay ahead of the frame, so a part
    /// stood still for the whole run when the frames came with the pulses.</summary>
    [Theory]
    [MemberData(nameof(FramesAndClocks))]
    public async Task ADeclaredPartMovesInEveryFrame(int afterPulse, int clock)
    {
        using var session = await Bench();
        AssertMovesInEveryFrame(Play(session, session.Declared(Battery, 0), afterPulse, clock, () => DrawnByTheBattery(session)));
    }

    /// <summary>The hint fades by the same rule.</summary>
    [Theory]
    [MemberData(nameof(FramesAndClocks))]
    public async Task TheHintFadesInEveryFrame(int afterPulse, int clock)
    {
        using var session = await Bench();
        session.Client.ControlUi(WorkshopUiTarget.Hint, AnimationControlKind.Reveal, true);
        var reveal = session.Controls[^1];
        session.Output(reveal, AnimationOutputKind.Acknowledgement);
        AssertMovesInEveryFrame(Play(session, reveal, afterPulse, clock, () =>
            session.Client.TryUiFrame(default, WorkshopUiTarget.Hint, out var opacity) ? Number(opacity.Value) : NothingDrawn));
    }

    /// <summary>SOLVED! appears by the same rule, over the machine that the page last drew.</summary>
    [Theory]
    [MemberData(nameof(FramesAndClocks))]
    public async Task SolvedAppearsInEveryFrame(int afterPulse, int clock)
    {
        using var session = new WorkshopActivationAnimationTests.NativeClient();
        var goal = await session.Solve();
        await session.Client.Execute(WorkshopCommandKind.Pause);
        Assert.True(session.Frame(out var machine));
        session.Output(goal, AnimationOutputKind.Acknowledgement);
        AssertMovesInEveryFrame(Play(session, goal, afterPulse, clock, () =>
            session.Client.TryUiFrame(machine, WorkshopUiTarget.Goal, out var opacity) ? Number(opacity.Value) : NothingDrawn));
    }

    /// <summary>The page draws nothing for two seconds while the worker goes on. The next frame shows the present state.</summary>
    [Fact]
    public async Task AfterATimeWithoutFramesAPartShowsItsPresentState()
    {
        using var session = await Bench();
        var channel = session.Declared(Battery, 0);
        var first = FirstPulse(session);
        for (var sent = 0; sent < Pulses; sent++)
            session.Output(channel with { To = sent / ValueSteps }, AnimationOutputKind.Sample, first + (ulong)sent,
                appliedAt: TimeOf(session, first + (ulong)sent));
        session.AdvanceBrowserClockTo(new(TimeOf(session, first + Pulses - 1).Value + Millisecond));
        session.FrameNow(out _);
        Assert.Equal(Pulses - 1, DrawnByTheBattery(session));
    }
}
