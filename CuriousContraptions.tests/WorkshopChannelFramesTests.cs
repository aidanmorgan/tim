using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ONE-TICK: a lamp, a gauge or a flag is drawn at the moment that the bodies are drawn at, whenever its batch arrives.</summary>
public sealed class WorkshopChannelFramesTests
{
    private static readonly SimulationEpoch First = new(2), Second = new(3);

    private static AnimationChannelBatch Batch(SimulationEpoch world, ulong moment, float value = 0f) =>
        new(new(101, 206), world, new(moment), [new(new(7), 0, AnimationProperty.Opacity, value)]);

    private static WorkshopChannelFrames Installed(SimulationEpoch world, params AnimationChannelBatch[] batches)
    {
        var frames = new WorkshopChannelFrames();
        frames.Install(world);
        foreach (var batch in batches) frames.Add(batch);
        return frames;
    }

    private static ulong? MomentAt(WorkshopChannelFrames frames, ulong drawn) => frames.At(new(drawn))?.Moment.Ordinal;

    /// <summary>Three batches have arrived, and the bodies are drawn a little behind them. Defect: the newest batch is drawn, so a lamp
    /// lights before the ball reaches its switch.</summary>
    [Fact]
    public void TheDrawnMomentChoosesTheBatchAndNotItsArrival()
    {
        var frames = Installed(First, Batch(First, 0), Batch(First, 8), Batch(First, 16));
        Assert.Equal(0UL, MomentAt(frames, 7));
        Assert.Equal(8UL, MomentAt(frames, 8));
        Assert.Equal(8UL, MomentAt(frames, 15));
        Assert.Equal(16UL, MomentAt(frames, 40));
    }

    [Fact]
    public void NothingIsDrawnBeforeTheFirstBatchOfAWorld() => Assert.Null(MomentAt(Installed(First, Batch(First, 8)), 7));

    /// <summary>Reset and a second Run: the moments start again at 0, and the first Run's batches are still arriving. Defect: a flag of the
    /// first Run is drawn in the second one.</summary>
    [Fact]
    public void ABatchOfAWorldThatIsOverIsNeverDrawn()
    {
        var frames = Installed(First, Batch(First, 0), Batch(First, 480));
        frames.Install(Second);
        Assert.Null(MomentAt(frames, 480));
        frames.Add(Batch(First, 488));
        Assert.Null(MomentAt(frames, 488));
        frames.Add(Batch(Second, 0));
        Assert.Equal(Second, frames.At(new(0))!.World);
    }

    /// <summary>The Animation worker installs a world on its own and may be ahead of the page.</summary>
    [Fact]
    public void ABatchThatIsAheadOfThePageWaitsForItsWorld()
    {
        var frames = Installed(First, Batch(First, 0), Batch(Second, 0, 1f));
        Assert.Equal(First, frames.At(new(100))!.World);
        frames.Install(Second);
        Assert.Equal(1f, frames.At(new(0))!.Channels[0].Value);
    }

    /// <summary>A hidden part is shown again while the machine stands: the same moment is evaluated once more.</summary>
    [Fact]
    public void ALaterBatchOfTheSameMomentTakesItsPlace() =>
        Assert.Equal(1f, Installed(First, Batch(First, 8), Batch(First, 8, 1f)).At(new(8))!.Channels[0].Value);

    [Fact]
    public void ABatchThatGoesBackInTimeIsRefused() =>
        Assert.Throws<ArgumentException>(() => Installed(First, Batch(First, 16), Batch(First, 8)));

    /// <summary>A page that draws nothing for a minute keeps no more than what it can still draw: a fifth of a second.</summary>
    [Fact]
    public void ThePageKeepsNoMoreThanItCanStillDraw()
    {
        const ulong minute = 60 * PhysicalTime.Frequency, pulse = PhysicalTime.Frequency / 60, longestDelay = PhysicalTime.Frequency / 5;
        var frames = Installed(First);
        for (ulong moment = 0; moment <= minute; moment += pulse) frames.Add(Batch(First, moment));
        Assert.Null(MomentAt(frames, minute / 2));
        Assert.Equal(minute - longestDelay, MomentAt(frames, minute - longestDelay));
    }
}
