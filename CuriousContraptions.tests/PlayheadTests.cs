using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ONE-TICK, the playhead's rules: a page draws frames, ticks arrive as a machine of some speed sends them, and the place
/// that is drawn must move the way a player expects.</summary>
public sealed class PlayheadTests
{
    private static readonly PulseRate Rate120 = new(120, 1);

    /// <summary>What each frame drew: the time since the first frame, the place in ticks and the newest tick.</summary>
    private readonly record struct Frame(float At, float Place, ulong Newest);

    private static float PlaceOf(WorkshopPlayhead playhead) => playhead.Place.Tick + playhead.Place.Part;

    /// <param name="newestAt">The newest tick that has arrived at a time in seconds.</param>
    private static List<Frame> Play(WorkshopPlayhead playhead, float seconds, float screen, Func<float, ulong> newestAt)
    {
        var frames = new List<Frame>();
        for (var frame = 1; frame <= seconds * screen; frame++)
        {
            var at = frame / screen;
            playhead.Advance(1 / screen, new(newestAt(at)));
            frames.Add(new(at, PlaceOf(playhead), newestAt(at)));
        }
        return frames;
    }

    private static WorkshopPlayhead Standing(PulseRate rate)
    {
        var playhead = new WorkshopPlayhead();
        playhead.Stand(default, rate);
        return playhead;
    }

    /// <summary>A tick that is due in this very moment has arrived, however the time was rounded.</summary>
    private const float Now = 1e-3f;

    private static Func<float, ulong> Steady(float perSecond) => at => (ulong)(at * perSecond + Now);

    /// <summary>Ticks that arrive in groups, one group every <paramref name="wait"/> seconds.</summary>
    private static Func<float, ulong> Groups(float perSecond, float wait) => at => (ulong)(MathF.Floor(at / wait + Now) * wait * perSecond + Now);

    private static void MovesEvenly(IReadOnlyList<Frame> frames, float perFrame, float allowance)
    {
        for (var i = 1; i < frames.Count; i++)
            Assert.InRange(frames[i].Place - frames[i - 1].Place, perFrame * (1 - allowance), perFrame * (1 + allowance));
    }

    /// <summary>Rows 3 and 4. A quarter more or less than an even step is the most that is accepted between two frames: a stop would be
    /// all of it. The rules themselves use a tenth of it to correct the distance.</summary>
    [Theory]
    [InlineData(.1f, 120, 60)]
    [InlineData(.25f, 120, 60)]
    [InlineData(.55f, 120, 60)]
    [InlineData(1, 120, 60)]
    [InlineData(1, 120, 120)]
    [InlineData(1, 120, 144)]
    [InlineData(.33f, 120, 60)]
    [InlineData(.33f, 120, 120)]
    [InlineData(.33f, 120, 144)]
    [InlineData(1, 60, 60)]
    [InlineData(1, 240, 60)]
    [InlineData(.55f, 240, 120)]
    public void ASteadyMachineMovesEvenlyAtItsOwnSpeed(float speed, uint rate, float screen)
    {
        var frames = Play(Standing(new(rate, 1)), 8, screen, Steady(speed * rate));
        MovesEvenly([.. frames.Where(frame => frame.At > 3)], speed * rate / screen, .25f);
        // The delay stays below a tenth of a second at every speed, or at two ticks where ticks are further apart than that.
        var last = frames[^1];
        Assert.InRange(last.Newest - last.Place, 0, MathF.Max(2, .1f * rate * speed));
    }

    /// <summary>Row 1. The worker sends its ticks in groups every 50 ms.</summary>
    [Fact]
    public void TicksInGroupsStillMoveInEveryFrame()
    {
        var frames = Play(Standing(Rate120), 6, 60, Groups(120, .05f));
        MovesEvenly([.. frames.Where(frame => frame.At > 2)], 2, .25f);
    }

    /// <summary>The control for the test above: a picture that is always one tick behind the newest stands between those groups.</summary>
    [Fact]
    public void OneTickOfDelayWouldNotBridgeTheGroups()
    {
        var arrivals = Groups(120, .05f);
        var place = Enumerable.Range(60, 60).Select(frame => arrivals(frame / 60f) - 1).ToArray();
        Assert.Contains(place.Zip(place.Skip(1)), pair => pair.First == pair.Second);
    }

    /// <summary>Row 2. Nothing arrives for a while and then all of it at once.</summary>
    [Theory]
    [InlineData(.15f)]
    [InlineData(1)]
    public void AStallHoldsThePictureOnceAndItGoesOnWithoutGoingBack(float stall)
    {
        var frames = Play(Standing(Rate120), 8, 60, at => Steady(120)(at > 4 && at < 4 + stall ? 4 : at));
        Assert.All(frames.Zip(frames.Skip(1)), pair => Assert.True(pair.Second.Place >= pair.First.Place, $"the picture went back at {pair.Second.At:F2} s"));
        Assert.All(frames, frame => Assert.True(frame.Place <= frame.Newest, $"at {frame.At:F2} s a tick was shown that was not there"));
        var standing = frames.Zip(frames.Skip(1)).Where(pair => pair.First.At > 1 && pair.Second.Place == pair.First.Place).Select(pair => pair.Second.At).ToArray();
        Assert.All(standing, at => Assert.InRange(at, 4, 4 + stall + .02f)); // one stand, no longer than the stall itself
        // 0.5 s later it runs at its speed again, a little faster at the most.
        MovesEvenly([.. frames.Where(frame => frame.At > 4.5f + stall)], 2, .25f);
    }

    /// <summary>Row 15. A new Run at a tenth of real time: its ticks come every 83 ms.</summary>
    [Fact]
    public void ANewRunOfASlowMachineMovesEvenlyFromItsSecondTickOn()
    {
        var moving = Play(Standing(Rate120), 2, 60, Steady(12)).SkipWhile(frame => frame.Place == 0).ToArray();
        Assert.InRange(moving[0].At, 0, .4f);
        MovesEvenly(moving, .2f, .35f);
    }

    /// <summary>A Run that ends, a Pause and a fault: the ticks that are left are shown at the speed so far, to the exact last one.</summary>
    [Fact]
    public void TheLastTicksAreShownBeforeThePictureStands()
    {
        var playhead = Standing(Rate120);
        var newest = Play(playhead, 2, 60, Steady(120))[^1].Newest;
        var before = PlaceOf(playhead);
        playhead.EndAt(new(newest));
        Assert.False(playhead.AtEnd);
        playhead.Advance(1 / 60f, new(newest));
        Assert.InRange(PlaceOf(playhead), before + 1, before + 2.5f);
        for (var frame = 0; frame < 30; frame++) playhead.Advance(1 / 60f, new(newest));
        Assert.True(playhead.AtEnd);
        Assert.Equal((newest, 0f), playhead.Place);
    }

    /// <summary>A Step commits one tick while the machine stands. There is no speed yet, so it is shown in real time.</summary>
    [Fact]
    public void AStepIsShownWithoutASpeed()
    {
        var playhead = Standing(Rate120);
        playhead.EndAt(new(1));
        playhead.Advance(1 / 60f, new(1));
        Assert.True(playhead.AtEnd);
    }

    /// <summary>A hidden page draws no frames. When it is looked at again it jumps once, to just behind the newest tick.</summary>
    [Fact]
    public void APageThatWasHiddenJumpsOnce()
    {
        var playhead = Standing(Rate120);
        Play(playhead, 2, 60, Steady(120));
        playhead.Advance(10, new(1440));
        Assert.InRange(1440 - PlaceOf(playhead), 0, .1f * 120);
        var place = PlaceOf(playhead);
        playhead.Advance(1 / 60f, new(1442));
        Assert.True(PlaceOf(playhead) >= place);
    }

    /// <summary>A page that was hidden for a minute has waited long once. Defect excluded: it keeps its greatest delay for many seconds.</summary>
    [Fact]
    public void AMinuteAwayDoesNotLeaveALongDelay()
    {
        var playhead = Standing(Rate120);
        var before = Play(playhead, 2, 60, Steady(120))[^1];
        playhead.Advance(60, new(62 * 120));
        var after = Play(playhead, 4, 60, at => Steady(120)(62 + at))[^1];
        // Two ticks are one frame of this screen: a delay that nobody sees.
        Assert.InRange(after.Newest - after.Place, 0, before.Newest - before.Place + 2);
    }

    /// <summary>Defect excluded: a machine at a fiftieth of its speed goes on moving for seconds after the player has pressed Pause.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(.1f)]
    [InlineData(.02f)]
    public void ThePictureStandsSoonAfterPauseHoweverSlowTheMachineIs(float speed)
    {
        var playhead = Standing(Rate120);
        // A stall of two seconds puts the picture as far behind as it gets.
        Play(playhead, 15, 60, at => Steady(speed * 120)(MathF.Min(at, 10) + MathF.Max(0, at - 12)));
        var newest = playhead.Newest;
        playhead.EndAt(newest);
        var place = PlaceOf(playhead);
        Assert.True(place < newest.Value, "precondition: ticks are left to be shown");
        var frames = 0;
        for (; !playhead.AtEnd && frames < 600; frames++)
        {
            playhead.Advance(1 / 60f, newest);
            Assert.True(PlaceOf(playhead) >= place, "the picture went back");
            place = PlaceOf(playhead);
        }
        Assert.InRange(frames / 60f, 0, .4f); // a player takes less than half a second for the effect of the press
    }

    [Fact]
    public void ANewWorldStandsOnItsOwnTick()
    {
        var playhead = Standing(Rate120);
        Play(playhead, 2, 60, Steady(120));
        playhead.Stand(default, Rate120);
        Assert.Equal((0UL, 0f), playhead.Place);
        playhead.Advance(1 / 60f, new(1));
        Assert.Equal((0UL, 0f), playhead.Place); // one arrival tells no speed
    }
}
