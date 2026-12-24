using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>A device that needs more time than the machine has. The run goes on, slower, and the picture stays calm: every part of it
/// shows the same moment, that moment never goes back, and it moves whenever the simulation does.</summary>
public sealed class WorkshopSlowRunTests(ITestOutputHelper output)
{
    private const long Millisecond = 1_000_000;
    private const long Second = 1_000 * Millisecond;
    private const long TickPeriod = Second / 120;
    private static readonly GpuBodyId Motor = new(2), Load = new(5);

    /// <summary>A Weight that swings on a rope beside a Motor that turns a belt.</summary>
    private static WorkshopConstruction Bench()
    {
        var belt = MechanicalLinkPresentationTests.Construction(Quaternion.Identity, new(0f, 4f, 0f));
        var anchor = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("rope_anchor"), new(4), 4f, 6f, -.18f, 0f, 0f, 0f, 1f);
        var rope = new WorkshopConnection(new(4), new PortId("Tie"), Load, new PortId("Tie"), WorkshopConnectionDomain.Rope, 3f);
        return belt with
        {
            Instances = new([.. belt.Instances, anchor, WeightTests.Placed(Load.Value, 6, 4, 0, 4f)]),
            Connections = belt.Connections.With(rope)
        };
    }

    /// <summary>What one display frame drew, and the newest tick the page had by then.</summary>
    /// <param name="Since">Wall time since the run began or was resumed.</param>
    /// <param name="Declared">The moment for which the Animation worker evaluated the declared parts that the frame drew.</param>
    /// <param name="Rope">From the middle of the drawn Weight to the drawn end of its rope.</param>
    /// <param name="OnTime">The simulation has no tick to make good but the one that has just become due.</param>
    private readonly record struct Drawn(long Since, SimulationTick Newest, PhysicalTime Time, SimulationTick Belt, PhysicalTime Declared,
        float Rope, bool SlowLine, bool OnTime)
    {
        public float BeltLag => Ticks(Time) - Belt.Value;
        public float DeclaredLag => Ticks(Time) - Ticks(Declared);
    }

    /// <summary>The page and both workers on one clock. The production run loop drives the simulation, and a tick costs the time that the
    /// test gives it. Frames come every 1/60 s, a fixed part of a period after the pulses of the Animation worker.</summary>
    private sealed class Page(Func<ulong, long> tickCost, long frameAfterPulse = 5 * Millisecond) : ITickLoopHost, IDisposable
    {
        private readonly WorkshopActivationAnimationTests.NativeClient _session = new();
        private readonly WorkshopSpeedWatch _speed = new();
        private ulong _pulse, _end;
        private bool _evaluated;
        private const float ValueSteps = 4096;
        private readonly List<PhysicalTime> _evaluations = [];
        private PhysicalTime _declared;
        private WorkshopPresentationSample _shown;
        private SimulationTick _belt;

        public List<Drawn> Frames { get; } = [];
        public WorkshopActivationAnimationTests.NativeClient Session => _session;
        public LostTime Lost => _session.Installation.Lost;
        public long Now => _session.WorkerNow().Value;
        private long RunStarted => _session.Schedule.World.AnchorMaster.Value;

        public async Task Run()
        {
            await _session.Construct(Bench());
            Assert.Equal(WorkshopCommandOutcome.Applied, (await _session.Client.Execute(WorkshopCommandKind.Run)).Response.Result.Outcome);
            _pulse = _session.Schedule.FirstAnimation.Value;
        }

        /// <summary>The run loop works until this tick is committed.</summary>
        public Task RunTo(ulong tick) { _end = tick; return WorkshopTickLoop.Run(this); }

        public bool Owns => _session.Committed.Tick.Value < _end;
        public bool Blocked => false;
        public bool AtRunLimit => false;
        public bool CaughtUp => _session.Installation.CaughtUp(_session.Committed.Tick);
        public void DropLateTime() => _session.Installation.DropLateTime(_session.Committed.Tick);
        public async ValueTask<TickAttempt> Advance()
        {
            PassTo(Now + tickCost(_session.Committed.Tick.Value));
            await _session.CommitNow();
            return TickAttempt.Committed;
        }
        public ValueTask CompleteRun() => throw new InvalidOperationException("These runs end before their limit.");
        public ValueTask YieldTurn() => ValueTask.CompletedTask;
        public ValueTask AwaitWork() { PassTo(Now + Millisecond); return ValueTask.CompletedTask; }

        /// <summary>Time passes, and the page draws the frames that fall in it.</summary>
        public void PassTo(long moment)
        {
            var rate = _session.Schedule.Settings.AnimationRate;
            while (true)
            {
                var pulseAt = RuntimeTestServices.Core.Scheduling.Deadline(rate, new(_pulse)).Value;
                var next = _evaluated ? pulseAt + frameAfterPulse : pulseAt;
                if (next > moment) break;
                _session.AdvanceWorkerClock(next - Now);
                _session.AdvanceBrowserClockTo(new(next));
                if (_evaluated) { Draw(); _pulse++; }
                else Evaluate(new(_pulse));
                _evaluated = !_evaluated;
            }
            _session.AdvanceWorkerClock(moment - Now);
        }

        private void Evaluate(PulseOrdinal pulse)
        {
            var schedule = _session.Schedule;
            var animation = _session.Presentation;
            if (pulse.Value < schedule.FirstAnimation.Value) return;
            var master = PhysicalTime.FromRatio(pulse.Value, schedule.Settings.AnimationRate.Numerator);
            animation.Advance(schedule, master);
            // The time of the evaluation, by the rule that the evaluation itself uses. A sample's value names it, so that the page tells
            // which sample it draws.
            _evaluations.Add(PhysicalTime.Max(_evaluations.LastOrDefault(),
                schedule.World.ShownTime(schedule.Settings, animation.Endpoint.Read.Tick, animation.Endpoint.Lost, master)));
            _session.Output(_session.Declared(Motor, 0) with { To = (_evaluations.Count - 1) / ValueSteps }, AnimationOutputKind.Sample, pulse.Value,
                appliedAt: RuntimeTestServices.Core.Scheduling.Deadline(schedule.Settings.AnimationRate, pulse));
            foreach (var sample in animation.MechanicalSamples(schedule, pulse, new(Now)))
                _session.Client.ReceiveAnimation(RuntimeTestServices.Core.Codecs.Animation.Geometry(new(101, 206), new(1), schedule.Revision, sample));
        }

        private void Draw()
        {
            // The page takes the belts with each sample that it draws, and keeps them until the next one.
            if (_session.FrameNow(out var sample)) (_shown, _belt) = (sample, Assert.Single(_session.Client.MechanicalFrames(sample)).Tick);
            // Until a run has its first sample, the page keeps the machine as it was built.
            if (_shown.Bodies.Count == 0) return;
            if (_session.Client.TryDeclaredFrame(_shown, Motor, out var declared))
                _declared = _evaluations[(int)MathF.Round(BitConverter.UInt32BitsToSingle(declared.Single().Value.CanonicalBits) * ValueSteps)];
            var tick = _session.Committed.Tick;
            var slow = _speed.Observe(_session.SimulationPhase, tick, _session.Schedule.Settings.SimulationRate, new(Now));
            Frames.Add(new(Now - RunStarted, tick, _shown.SimulationTime.Time, _belt, _declared, RopeToWeight(), slow,
                _session.Installation.CaughtUp(new(tick.Value + 1))));
        }

        private float RopeToWeight()
        {
            var rope = Assert.Single(_shown.Presentation.Ropes.ToArray());
            var weight = Enumerable.Range(0, _shown.Bodies.Count).Select(index => _shown.Bodies[index]).Single(body => body.Id == Load);
            var middle = new Vector3(weight.Cell.X + weight.Local.X, weight.Cell.Y + weight.Local.Y, weight.Cell.Z + weight.Local.Z) / 16f;
            return Vector3.Distance(middle, rope.BodyA == Load ? rope.AttachmentA : rope.AttachmentB);
        }

        public long Deadline(ulong tick) => RunStarted +
            RuntimeTestServices.Core.Scheduling.Deadline(_session.Schedule.Settings.SimulationRate, new(tick)).Value;

        public void Dispose() => _session.Dispose();
    }

    private static float Ticks(PhysicalTime time) => time.SecondsSince(default) * 120f;

    /// <summary>A hundredth of a tick is far less than a picture can show; it covers the rounding of the time.</summary>
    private const float Rounding = .01f;

    /// <summary>What a player must never see: a step back, a picture that stands while the simulation moves, a jump, a belt off its
    /// wheels, and a rope off its Weight.</summary>
    /// <param name="frames">The frames in the order in which they were drawn.</param>
    /// <param name="steady">In a steady run belts and declared parts are within one 60 Hz evaluation of the bodies. While a run makes good a
    /// pause they can be later, because the Animation worker has not evaluated the new ticks yet. That is a known limit; they are back
    /// three evaluations after the simulation is: one until the next pulse, one that the bodies are shown late, one until the frame.</param>
    private static void AssertCalm(IReadOnlyList<Drawn> frames, bool steady = true)
    {
        const float evaluation = 2 + Rounding;
        var onTime = 0;
        // The drawn time follows the master time by a frame, so a run starts to move that much after its start.
        const long starting = 40 * Millisecond;
        Assert.InRange(frames[0].Since, 0, starting);
        foreach (var (before, after) in frames.Zip(frames.Skip(1)))
        {
            var at = $"tick {after.Newest.Value}, {after.Since / Millisecond} ms: ";
            var (shown, step) = (Ticks(after.Time), Ticks(after.Time) - Ticks(before.Time));
            Assert.True(after.Time >= before.Time, $"{at}the picture went back by {-step} ticks");
            var arrived = after.Newest.Value - before.Newest.Value;
            Assert.True(arrived == 0 || after.Since < starting || after.Time > before.Time, $"{at}the picture stood at {shown}");
            Assert.True(step <= Math.Max(arrived, 2) + Rounding, $"{at}the picture jumped by {step} ticks");
            Assert.InRange(shown, 0f, after.Newest.Value + Rounding);
            Assert.True(after.Belt.Value >= before.Belt.Value && after.Declared >= before.Declared, $"{at}a belt or declared part went back");
            Assert.True(after.BeltLag >= -Rounding, $"{at}the belt is ahead of its wheels by {-after.BeltLag} ticks");
            Assert.True(after.DeclaredLag >= -evaluation, $"{at}a declared part is ahead by {-after.DeclaredLag} ticks");
            onTime = after.OnTime ? onTime + 1 : 0;
            Assert.True(!(steady || onTime > 3) || (after.BeltLag <= evaluation && after.DeclaredLag <= evaluation),
                $"{at}the belt is {after.BeltLag} ticks late, a declared part {after.DeclaredLag}");
            // The Weight moves less than this in one tick; a rope drawn at another moment than its Weight is off by more.
            Assert.InRange(after.Rope - frames[0].Rope, -.05f, .05f);
        }
    }

    /// <summary>Each tick is committed the same time after it was due. Defect excluded: the picture waits for a read that lies after the
    /// frame's own moment, so it stands still for as long as the simulation is late, and the parts then jump to where their ropes are.</summary>
    [Theory]
    [InlineData(20)]
    [InlineData(45)]
    [InlineData(90)]
    public async Task APictureOfALateSimulationMovesWithEveryNewTick(int lateMilliseconds)
    {
        using var page = new Page(_ => 0);
        await page.Run();
        for (var tick = 1UL; tick <= 120; tick++)
        {
            page.PassTo(page.Deadline(tick) + lateMilliseconds * Millisecond);
            await page.Session.CommitNow();
        }
        AssertCalm(page.Frames);
        Assert.Equal(default, page.Lost);
        // Late as it is, the picture shows what there is.
        Assert.All(page.Frames.Where(frame => frame.Newest.Value > 2), frame => Assert.InRange(frame.Newest.Value - Ticks(frame.Time), -Rounding, 1f));
    }

    [Theory]
    [InlineData(80)]
    [InlineData(50)]
    [InlineData(30)]
    public async Task ADeviceThatReachesPartOfTheSpeedRunsSteadilyAtThatSpeed(int percent)
    {
        const int seconds = 4;
        using var page = new Page(_ => TickPeriod * 100 / percent);
        await page.Run();
        var ticks = (ulong)(120 * seconds * percent / 100);
        await page.RunTo(ticks);
        AssertCalm(page.Frames);
        Assert.Equal(WorkshopSimulationPhase.Running, page.Session.SimulationPhase);
        Assert.InRange(page.Frames[^1].Since, (seconds - .1f) * Second, (seconds + .1f) * Second);
        // One lateness is enough for all of it: the picture never shows less than the newest tick but one.
        Assert.All(page.Frames.Where(frame => frame.Since > Second), frame => Assert.InRange(frame.Newest.Value - Ticks(frame.Time), -Rounding, 1f));
    }

    /// <summary>A tenth of the speed for half a minute. Defects excluded: a stop, a line that is missing or flickers, and a result that
    /// depends on the speed of the device.</summary>
    [Fact]
    public async Task AVerySlowDeviceReachesTheSameResultAndSaysThatItIsSlow()
    {
        const ulong ticks = 360;
        using var slow = new Page(_ => 10 * TickPeriod);
        await slow.Run();
        await slow.RunTo(ticks);
        using var full = new Page(_ => Millisecond);
        await full.Run();
        await full.RunTo(ticks);

        AssertCalm(slow.Frames);
        AssertCalm(full.Frames);
        Assert.InRange(slow.Frames[^1].Since, 29 * Second, 31 * Second);
        Assert.Equal(WorkshopSimulationPhase.Running, slow.Session.SimulationPhase);
        var shown = slow.Frames.FindIndex(frame => frame.SlowLine);
        Assert.InRange(slow.Frames[shown].Since, 2 * Second, 5 * Second);
        Assert.All(slow.Frames.Skip(shown), frame => Assert.True(frame.SlowLine));
        Assert.All(full.Frames, frame => Assert.False(frame.SlowLine));
        Assert.Equal(default, full.Lost);
        Assert.Equal(full.Session.Committed.Tick, slow.Session.Committed.Tick);
        for (var index = 0; index < full.Session.Committed.Bodies.Count; index++)
        {
            var (at, expected) = (slow.Session.Committed.Bodies[index].Body, full.Session.Committed.Bodies[index].Body);
            Assert.Equal((expected.Id, expected.Cell), (at.Id, at.Cell));
            Assert.InRange(MathF.Abs(at.Local.X - expected.Local.X) + MathF.Abs(at.Local.Y - expected.Local.Y) + MathF.Abs(at.Local.Z - expected.Local.Z), 0f, .001f);
        }
    }

    /// <summary>One long pause, whose end falls anywhere between two frames, and two in close succession.</summary>
    [Theory]
    [InlineData(500, 1)]
    [InlineData(505, 1)]
    [InlineData(510, 1)]
    [InlineData(515, 1)]
    [InlineData(1_000, 1)]
    [InlineData(400, 400)]
    public async Task ALongPauseIsFollowedByACalmRunAtFullSpeed(int first, int second)
    {
        using var page = new Page(tick => tick switch { 60 => first, 61 => second, _ => 1 } * Millisecond);
        await page.Run();
        await page.RunTo(240);
        AssertCalm(page.Frames, steady: false);
        Assert.InRange(page.Lost.Nanoseconds, (first + second - 150) * Millisecond, (first + second) * Millisecond);
        var after = page.Frames.Where(frame => frame.Newest.Value > 70).ToArray();
        Assert.All(after.Zip(after.Skip(1)), pair => Assert.InRange(Ticks(pair.Second.Time) - Ticks(pair.First.Time), 1.9f, 2.1f));
        Assert.All(page.Frames, frame => Assert.False(frame.SlowLine));
    }

    /// <summary>The simulation makes good a pause fast or slowly, and the frames fall anywhere between two evaluations. The lags that the
    /// contract states as a limit are written to the log.</summary>
    [Theory]
    [InlineData(50)]
    [InlineData(200)]
    [InlineData(1_000)]
    public async Task BeltsAndDeclaredPartsAreBackWithTheBodiesSoonAfterAPause(int pause)
    {
        foreach (var tickMilliseconds in new[] { 1, 4, 7 })
            foreach (var frameAfterPulse in new[] { 0, 1, 5, 10, 16 })
            {
                using var page = new Page(tick => (tick == 60 ? pause : tickMilliseconds) * Millisecond, frameAfterPulse * Millisecond);
                await page.Run();
                await page.RunTo(180);
                output.WriteLine($"pause {pause} ms, tick {tickMilliseconds} ms, frame {frameAfterPulse} ms after the pulse: " +
                    $"belt {Longest(page.Frames, frame => frame.BeltLag)}, declared {Longest(page.Frames, frame => frame.DeclaredLag)}");
                AssertCalm(page.Frames, steady: false);
            }
        static string Longest(List<Drawn> frames, Func<Drawn, float> lag)
        {
            var (most, run, longest) = (0f, 0, 0);
            foreach (var frame in frames)
            {
                most = MathF.Max(most, lag(frame));
                run = lag(frame) > 2 + Rounding ? run + 1 : 0;
                longest = Math.Max(longest, run);
            }
            return $"{most * 1000 / 120:F0} ms, over one evaluation in {longest} frames in a row";
        }
    }

    /// <summary>Again and again late, by less than a run gives up.</summary>
    [Fact]
    public async Task ShortPausesAgainAndAgainStayCalmAndLoseNothing()
    {
        long[] pauses = [20, 90, 45, 60, 75, 30];
        using var page = new Page(tick => tick % 30 == 29 ? pauses[tick / 30 % (ulong)pauses.Length] * Millisecond : Millisecond);
        await page.Run();
        await page.RunTo(480);
        AssertCalm(page.Frames, steady: false);
        Assert.Equal(default, page.Lost);
    }

    /// <summary>The time given up belongs to one stretch of a run: a Pause that was already on its way is accepted, holds the picture and
    /// takes the slow line away, and Resume starts from nothing lost.</summary>
    [Fact]
    public async Task PauseAndResumeAfterLostTimeKeepTheMoment()
    {
        using var page = new Page(tick => tick < 45 ? 10 * TickPeriod : tick == 50 ? 300 * Millisecond : Millisecond);
        await page.Run();
        await page.RunTo(45);
        Assert.True(page.Frames[^1].SlowLine, "precondition: the page says that the run is slow");
        page.Session.HoldNextDispatch = true;
        var pausing = page.Session.Client.Execute(WorkshopCommandKind.Pause);
        var before = page.Lost;
        await page.RunTo(52);
        Assert.True(page.Lost.Nanoseconds > before.Nanoseconds, "precondition: time was lost while the Pause was on its way");
        page.Session.ReleaseDispatch();
        Assert.Equal(WorkshopCommandOutcome.Applied, (await pausing).Response.Result.Outcome);

        var held = page.Frames.Count;
        page.PassTo(page.Now + 2 * Second);
        Assert.All(page.Frames.Skip(held + 1), frame => Assert.Equal((52f, false), (Ticks(frame.Time), frame.SlowLine)));
        Assert.Equal(WorkshopCommandOutcome.Applied, (await page.Session.Client.Execute(WorkshopCommandKind.Resume)).Response.Result.Outcome);
        Assert.Equal(default, page.Lost);
        await page.RunTo(120);
        AssertCalm(page.Frames, steady: false);
        Assert.Equal(default, page.Lost);
        Assert.False(page.Frames[^1].SlowLine);
    }

    /// <summary>A page that looks at a run sixty times a second.</summary>
    private sealed class Looks
    {
        private readonly WorkshopSpeedWatch _watch = new();
        private long _now = 5 * Second;
        private float _ticks;
        public bool Slow => _watch.Slow;
        public Looks See(float seconds, int percent, WorkshopSimulationPhase phase = WorkshopSimulationPhase.Running)
        {
            for (var frame = 0; frame < seconds * 60; frame++)
            {
                (_now, _ticks) = (_now + Second / 60, _ticks + 2 * percent / 100f);
                _watch.Observe(phase, new((ulong)_ticks), WorkshopCadenceSettings.Default().SimulationRate, new(_now));
            }
            return this;
        }
        /// <summary>Time passes without a look: another tab is in front, or the device sleeps.</summary>
        public Looks Away(int seconds) { _now += seconds * Second; return this; }
        public Looks Reset() { _ticks = 0; return See(.1f, 0, WorkshopSimulationPhase.Building); }
    }

    [Fact]
    public void TheSlowLineFollowsOnlyARunThatIsSeen()
    {
        Assert.False(new Looks().See(1.5f, 30).Slow);
        Assert.True(new Looks().See(5, 30).Slow);
        Assert.False(new Looks().See(5, 30).See(5, 100).Slow);
        // Paused, a Step, and a Reset take it away at once and do not bring it.
        Assert.False(new Looks().See(5, 30).See(.1f, 0, WorkshopSimulationPhase.Paused).Slow);
        Assert.False(new Looks().See(10, 1, WorkshopSimulationPhase.Paused).See(2, 100).Slow);
        Assert.False(new Looks().See(5, 30).Reset().Slow);
        Assert.False(new Looks().See(5, 30).Reset().See(2, 30).Slow);
        // A minute without a look neither brings it nor leaves it standing.
        Assert.False(new Looks().See(5, 100).Away(60).See(2, 100).Slow);
        Assert.False(new Looks().See(5, 30).Away(60).See(.1f, 30).Slow);
    }

    [Fact]
    public void ASpeedThatChangesFromSecondToSecondDoesNotMakeTheSlowLineFlicker()
    {
        var calm = new Looks();
        for (var second = 0; second < 20; second++) Assert.False(calm.See(1, second % 2 == 0 ? 60 : 100).Slow);
        var slow = new Looks().See(5, 60);
        for (var second = 0; second < 20; second++) Assert.True(slow.See(1, second % 2 == 0 ? 60 : 100).Slow);
    }
}
