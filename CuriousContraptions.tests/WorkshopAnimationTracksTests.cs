using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Tests;

public sealed class WorkshopAnimationTracksTests
{
    private static WorkshopAnimationControl Ui(ulong target) => new(new(target), new(0), target, 1,
        AnimationControlKind.Reveal, true, 0, 1, 1, AnimationCurve.Linear);
    private static float Read(WorkshopAnimationTracks tracks, ulong target)
    {
        for (var i = 0; i < tracks.Capacity; i++)
            if (tracks.TryRead(i, out var control, out var value) && control.Target.Value == target) return value;
        throw new InvalidOperationException("Expected registered target.");
    }

    [Fact]
    public void WorldRetirementPreservesUiIdentityAndProgressWhileRetiringOldWorldTargets()
    {
        var tracks = new WorkshopAnimationTracks(new CuriousContraptions.Presentation.AnimationServices());
        var ui = Ui(1);
        var world = Ui(2) with { World = new(1), Kind = AnimationControlKind.Endpoint, From = .4f, To = .4f };
        tracks.Apply(ui, AnimationTestTime.Seconds(0)); tracks.Apply(world, AnimationTestTime.Seconds(0));
        tracks.Advance(1, AnimationTestTime.Seconds(.25));
        Assert.Equal(.25f, Read(tracks, 1)); Assert.Equal(.4f, Read(tracks, 2));
        tracks.RetireWorld(new(2));
        Assert.Throws<InvalidOperationException>(() => Read(tracks, 2));
        Assert.Throws<ArgumentException>(() => tracks.Apply(world with { Kind = AnimationControlKind.Visibility }, AnimationTestTime.Seconds(.25)));
        tracks.Apply(ui with { Sequence = 3, Kind = AnimationControlKind.Visibility }, AnimationTestTime.Seconds(.25));
        tracks.Apply(world with { World = new(2), Generation = 2, Sequence = 4, From = .8f, To = .8f }, AnimationTestTime.Seconds(.25));
        tracks.Advance(2, AnimationTestTime.Seconds(.5));
        Assert.Equal(.5f, Read(tracks, 1)); Assert.Equal(.8f, Read(tracks, 2));
        Assert.Throws<ArgumentException>(() => tracks.Apply(world with { World = new(2), Kind = AnimationControlKind.Visibility }, AnimationTestTime.Seconds(.5)));
        Assert.Equal(.5f, Read(tracks, 1)); Assert.Equal(.8f, Read(tracks, 2));
        Assert.Equal(16, tracks.Capacity);
        Assert.Equal(16, new WorkshopAnimationTracks(new CuriousContraptions.Presentation.AnimationServices()).Capacity);
    }

    [Fact]
    public void SessionRegistryGrowsAtWatermarkAndKeepsAllRunningChannels()
    {
        var tracks = new WorkshopAnimationTracks(new CuriousContraptions.Presentation.AnimationServices());
        for (ulong target = 1; target <= 12; target++) tracks.Apply(Ui(target), AnimationTestTime.Seconds(0));
        Assert.Equal(16, tracks.Capacity);
        tracks.Apply(Ui(13), AnimationTestTime.Seconds(0));
        Assert.Equal(32, tracks.Capacity);
        tracks.Advance(1, AnimationTestTime.Seconds(.5));
        for (ulong target = 1; target <= 13; target++) Assert.Equal(.5f, Read(tracks, target));
        tracks.RetireWorld(new(3)); // All thirteen controls belong to the session, not a physical epoch.
        Assert.Equal(32, tracks.Capacity);
        tracks.Advance(2, AnimationTestTime.Seconds(.75));
        for (ulong target = 1; target <= 13; target++) Assert.Equal(.75f, Read(tracks, target));
        Assert.Throws<ArgumentException>(() => tracks.Apply(Ui(14) with { Kind = (AnimationControlKind)99 }, AnimationTestTime.Seconds(.75)));
        Assert.Equal(32, tracks.Capacity);
    }

    // Defect: a slow answer takes over from the last fast one, the early end of the mapped time steps back behind the frame
    // already evaluated, and a hint that opens then is refused, which ends the Animation worker.
    [Fact]
    public void AHintThatOpensJustAfterASlowAnswerReplacedAFastOneStartsAtTheFrameAlreadyShown()
    {
        const long second = 1_000_000_000, framesPerSecond = 60, spacing = 16 * second / framesPerSecond;
        const long firstAnswer = second + 2_000_000, fast = 100_000, slow = 5_000_000, stampedAfter = 50_000;
        var clock = new WorkshopClockMapping(new(new(11, 23), new(7), new(0), new(1), new(1_000), WorkshopRuntimeRole.Animation));
        // The master reads the same time as the requester.
        void Answer(long received, long roundTrip)
        {
            var sent = received - roundTrip;
            var stamp = new MonotonicNanoseconds(sent + stampedAfter);
            clock.Receive(new(clock.BeginProbe(new(sent))!.Value, stamp, stamp, new(received), new(0)));
        }
        const long lastFast = firstAnswer + (WorkshopClockMapping.ProbeCapacity - 1) * spacing;
        for (var received = firstAnswer; received <= lastFast; received += spacing) Answer(received, fast);
        Answer(lastFast + spacing, slow);

        // The fast answer serves until its lifetime ends, 2 ms after a frame's moment; from then on the slow one does.
        var tracks = new WorkshopAnimationTracks(new CuriousContraptions.Presentation.AnimationServices());
        Assert.True(clock.TryMasterNow(new(lastFast + WorkshopClockMapping.MappingLifetime), out var before));
        var shown = (ulong)before.Lower * framesPerSecond / second;
        tracks.Advance(1, PhysicalTime.FromRatio(shown, framesPerSecond));
        Assert.True(clock.TryMasterNow(new(lastFast + WorkshopClockMapping.MappingLifetime + 1), out var after));
        Assert.True((ulong)after.Lower * framesPerSecond < shown * second, "The early end did not step back behind the frame.");

        Assert.Equal(new AnimationControlApplication(0, true), tracks.Apply(Ui(1), PhysicalTime.FromNanoseconds((long)after.Lower)));
        tracks.Advance(2, PhysicalTime.FromRatio(shown + framesPerSecond / 2, framesPerSecond));
        Assert.Equal(.5f, Read(tracks, 1), .001f);
    }
}
