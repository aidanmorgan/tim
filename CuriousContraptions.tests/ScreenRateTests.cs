namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ONE-TICK, acceptance 4: screens of any rate show the same even motion. The page draws 60 pictures a second, and a screen that
/// offers more frames gets them at even distances.</summary>
public sealed class ScreenRateTests
{
    private const float Pictures = 60f;
    /// <summary>A browser's frames come up to this much earlier or later than the screen's even beat.</summary>
    private const float JitterMilliseconds = 2f;
    private const int Starts = 12;

    /// <summary>A machine that runs, and a page whose frames come at uneven times. Before each count the page stands still for a while, each time
    /// for another part of a picture's time, so that the count starts from everywhere between two pictures. The page has half a second to settle.
    ///
    /// A distance is right when it is one of the two whole numbers of frames around the even one. One wrong distance in ten is accepted: at 165 Hz
    /// the jitter is a third of a frame. Defect excluded: at 120 Hz half of the distances were one or three frames in place of two.</summary>
    [Theory]
    [InlineData(60f)]
    [InlineData(75f)]
    [InlineData(90f)]
    [InlineData(119.9f)]
    [InlineData(120f)]
    [InlineData(144f)]
    [InlineData(165f)]
    public async Task PicturesComeAtEvenDistances(float hertz)
    {
        await using var transport = await SleepingPageTests.Drawn();
        var jitter = new Random(1);
        // The page's clock goes ahead of the worker's, which then no longer moves it.
        transport.StallBrowser(1000);
        float beat = 0f, last = 0f;
        var made = 0;

        async Task<bool> Frame(float wait)
        {
            beat += wait;
            var now = beat + (jitter.NextSingle() * 2f - 1f) * JitterMilliseconds;
            transport.StallBrowser(now - last);
            last = now;
            // The machine makes 120 ticks a second, also while the page stands still.
            for (; made < now * .12f; made++) await transport.AdvanceWithoutDelivery();
            return transport.FrameNow(out _);
        }

        for (var start = 0; start < Starts; start++)
        {
            await Frame(200f + 1000f / Pictures * start / Starts);
            var settling = 0;
            for (var frame = 0; frame < hertz / 2; frame++) if (await Frame(1000f / hertz)) settling++;
            // No burst after the long frame, and no pause. Two pictures more or fewer: the first and the last lie at the edges of the half second.
            Assert.InRange(settling, Pictures / 2 - 2, Pictures / 2 + 2);

            var drawn = new List<int>();
            for (var frame = 0; frame < hertz * 1.5f; frame++) if (await Frame(1000f / hertz)) drawn.Add(frame);
            Assert.InRange(drawn.Count, Pictures * 1.5f - 2, Pictures * 1.5f + 2);
            // A distance of 1 or 3 is wrong at 119.9 Hz as at 120, where the even one is 1.998.
            var wrong = drawn.Zip(drawn.Skip(1), (one, next) => next - one).Count(distance => MathF.Abs(distance - hertz / Pictures) > .95f);
            Assert.True(wrong <= drawn.Count / 10, $"{hertz} Hz, start {start}: {wrong} of {drawn.Count} pictures at a wrong distance");
        }
    }
}
