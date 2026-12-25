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
        var session = new WorkshopActivationAnimationTests.NativeClient();
        await Install(session, [.. Enumerable.Range(1, parts).Select(id => Battery(new((ulong)id)))]);
        return session;
    }

    private static Task<WorkshopDelivery> Install(WorkshopActivationAnimationTests.NativeClient session, params IWorkshopInstance[] parts) =>
        session.Construct(new(new(1), WorkshopCadenceSettings.Default(), new(parts)));

    /// <summary>One display frame, and what it draws of each part's first animated value.</summary>
    private static Dictionary<GpuBodyId, float> Draw(WorkshopActivationAnimationTests.NativeClient session, IEnumerable<GpuBodyId> parts,
        params GpuBodyId[] hidden)
    {
        foreach (var part in parts) session.Client.SetDeclaredVisible(part, !hidden.Contains(part));
        session.Frame();
        var drawn = new Dictionary<GpuBodyId, float>();
        foreach (var part in parts)
            if (session.Client.TryDeclaredFrame(default, part, out var samples))
                drawn.Add(part, BitConverter.UInt32BitsToSingle(samples.Single(sample => sample.Binding == 0).Value.CanonicalBits));
        return drawn;
    }

    /// <summary>The Animation worker's next value of a part.</summary>
    private static void Animate(WorkshopActivationAnimationTests.NativeClient session, GpuBodyId part, float value, ulong pulse = 1) =>
        session.Output(session.Declared(part, 0) with { To = value }, AnimationOutputKind.Sample, pulse);

    /// <summary>Architecture guard: a frame's work has no observable but its time, which no test may measure. Failure: every value visited
    /// for every part → 16 times the visits at 4 times the parts → once for each value at both.</summary>
    [Theory]
    [InlineData(4)]
    [InlineData(16)]
    public async Task AFrameVisitsEachAnimatedValueOnceHoweverManyPartsThereAre(int count)
    {
        using var session = await Bench(count);
        var parts = session.InstalledScene.Presentation.Select(track => track.Owner).Distinct().ToArray();
        Assert.Equal(count, parts.Length);
        foreach (var part in parts) Animate(session, part, .5f);
        var before = session.Client.DeclaredVisits;
        Assert.Equal(count, Draw(session, parts).Count);
        Assert.Equal(session.InstalledScene.Presentation.Length, session.Client.DeclaredVisits - before);
        Assert.Empty(session.Controls);
    }

    [Fact]
    public async Task AHiddenPartStopsAndResumesWhileItsNeighbourGoesOn()
    {
        using var session = await Bench(2);
        GpuBodyId[] parts = [First, Second];
        Animate(session, First, .25f);
        Animate(session, Second, .5f);
        Assert.Equal(.5f, Assert.Single(Draw(session, parts, hidden: First)).Value);
        var hide = Assert.Single(session.Controls);
        Assert.Equal((session.Declared(First, 0).Target, false), (hide.Target, hide.Visible));
        session.Output(hide, AnimationOutputKind.Acknowledgement);
        Animate(session, Second, .75f, pulse: 2);
        Assert.Equal((Second, .75f), Pair(Assert.Single(Draw(session, parts, hidden: First))));

        // What was drawn before the part was hidden does not come back; its next value does.
        Assert.Equal(Second, Assert.Single(Draw(session, parts)).Key);
        var show = session.Controls[^1];
        Assert.Equal((2, hide.Target, true), (session.Controls.Count, show.Target, show.Visible));
        session.Output(show, AnimationOutputKind.Acknowledgement);
        Animate(session, First, 1f, pulse: 3);
        Assert.Equal(1f, Draw(session, parts)[First]);
        Assert.Equal(2, session.Controls.Count);

        static (GpuBodyId, float) Pair(KeyValuePair<GpuBodyId, float> drawn) => (drawn.Key, drawn.Value);
    }

    [Fact]
    public async Task PartsHiddenTogetherAreEachToldToTheWorker()
    {
        using var session = await Bench(3);
        GpuBodyId[] parts = [First, Second, Third];
        // The worker takes one control at a time, and refuses the first once: that one is told again.
        Draw(session, parts, hidden: [First, Third]);
        session.Output(session.Controls[0], AnimationOutputKind.Rejected);
        for (var told = 1; told < 5; told++)
        {
            Draw(session, parts, hidden: [First, Third]);
            if (session.Controls.Count > told) session.Output(session.Controls[told], AnimationOutputKind.Acknowledgement);
        }
        Assert.All(session.Controls, control => Assert.False(control.Visible));
        Assert.Equal([First, First, Third], session.Controls.Select(control =>
            session.InstalledScene.Presentation.Single(track => track.Target == control.Target).Owner));
    }

    [Fact]
    public async Task EachInstalledMachineDrawsItsOwnPartsAndNoEarlierOnes()
    {
        using var session = new WorkshopActivationAnimationTests.NativeClient();
        GpuBodyId[] everyPart = [First, Second, Third];
        // Added, removed, brought back by Undo or Load, in another order.
        foreach (var installed in new GpuBodyId[][] { [First], [First, Second, Third], [First, Third], [], [Third, Second, First] })
        {
            await Install(session, [.. installed.Select(Battery)]);
            AssertEachDrawsItsOwn(installed);
        }
        foreach (var command in new[] { WorkshopCommandKind.Run, WorkshopCommandKind.Reset })
        {
            Assert.Equal(WorkshopCommandOutcome.Applied, (await session.Client.Execute(command)).Response.Result.Outcome);
            AssertEachDrawsItsOwn(everyPart);
        }

        void AssertEachDrawsItsOwn(GpuBodyId[] installed)
        {
            foreach (var part in installed) Animate(session, part, part.Value / 4f);
            Assert.Equal(installed.ToDictionary(part => part, part => part.Value / 4f), Draw(session, everyPart));
        }
    }
}
