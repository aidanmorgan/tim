using System.Numerics;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Tests;

/// <summary>A device that needs more time than the machine has. The run goes on, slower, and the picture stays calm: every part of it
/// shows the same moment, that moment never goes back, and it moves whenever the simulation does.</summary>
public sealed class WorkshopSlowRunTests(ITestOutputHelper output)
{
    private const long Millisecond = 1_000_000;
    private const long Second = 1_000 * Millisecond;
    private const long TickPeriod = Second / 120;
    private static readonly GpuBodyId Load = new(5), Fan = new(6);

    /// <summary>A Weight that swings on a rope beside a Motor that turns a belt, and a Fan whose blades turn.</summary>
    private static WorkshopConstruction Bench()
    {
        var belt = MechanicalLinkPresentationTests.Construction(Quaternion.Identity, new(0f, 4f, 0f));
        var anchor = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("rope_anchor"), new(4), 4f, 6f, -.18f, 0f, 0f, 0f, 1f);
        var rope = new WorkshopConnection(new(4), new PortId("Tie"), Load, new PortId("Tie"), WorkshopConnectionDomain.Rope, 3f);
        var fan = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("fan"), Fan, -4f, 7f, 0f, 0f, 0f, 0f, 1f);
        return belt with
        {
            Instances = new([.. belt.Instances, anchor, WeightTests.Placed(Load.Value, 6, 4, 0, 4f), fan]),
            Connections = belt.Connections.With(rope)
        };
    }

    /// <summary>What one display frame drew, and the newest tick the page had by then.</summary>
    /// <param name="Since">Wall time since the run began or was resumed.</param>
    /// <param name="Declared">The moment, in ticks, that the drawn angle of the Fan's blades belongs to.</param>
    /// <param name="Weight">The middle of the drawn Weight.</param>
    /// <param name="Rope">From the middle of the drawn Weight to the drawn end of its rope.</param>
    /// <param name="OnTime">The simulation has no tick to make good but the one that has just become due.</param>
    private readonly record struct Drawn(long Since, SimulationTick Newest, PhysicalTime Time, SimulationTick Belt, float Declared,
        Vector3 Weight, float Rope, bool SlowLine, bool OnTime)
    {
        public float BeltLag => Ticks(Time) - Belt.Value;
        public float DeclaredLag => Ticks(Time) - Declared;
    }

    /// <summary>Tells from an angle of the Fan's blades which moment it belongs to. A second evaluation of the same committed reads, moved to
    /// four known times in each tick, gives the angles to compare with; between them the blades turn evenly.</summary>
    private sealed class BladeClock(ICompiledScene scene, WorkshopResponse built)
    {
        private readonly WorkshopDeclaredPresentation _evaluation = new(new AnimationServices(), scene, built);
        private readonly List<(float Tick, float Angle)> _marks = [(0f, 0f), (0f, 0f)];

        public ProjectionEpoch Projection => _evaluation.Endpoint.Projection;
        public void Rebind(WorkshopResponse endpoint) => _evaluation.Rebind(scene, endpoint);

        public static float Angle(IReadOnlyList<DeclaredPresentationSample> samples) =>
            samples.Single(sample => sample.Owner == Fan && sample.Value.Property == AnimationProperty.LocalRotationAngle).Value.Number;

        public void Mark(WorkshopResponse read)
        {
            _evaluation.Accept(read);
            for (var part = 1U; part <= 4; part++)
                _marks.Add((read.Read.Tick.Value - 1 + part / 4f, Angle(_evaluation.Advance(new PhysicalTime((read.Read.Tick.Value - 1) * 4 + part)))));
        }

        /// <summary>The moment nearest to <paramref name="near"/> with this angle; the blades need far longer for a turn than any lag.</summary>
        public float Moment(float angle, float near)
        {
            const float same = 1e-4f;
            var best = float.PositiveInfinity;
            foreach (var (from, to) in _marks.Zip(_marks.Skip(1)))
            {
                var (turned, wanted) = (Forward(to.Angle - from.Angle), Forward(angle - from.Angle));
                if (wanted > turned + same) continue;
                var moment = turned > same ? from.Tick + (to.Tick - from.Tick) * wanted / turned : Math.Clamp(near, from.Tick, to.Tick);
                if (MathF.Abs(moment - near) < MathF.Abs(best - near)) best = moment;
            }
            Assert.True(float.IsFinite(best), $"the blades were never at {angle} rad, but at {string.Join(", ", _marks.TakeLast(12))}");
            return best;

            static float Forward(float turn) => turn < -same ? turn + MathF.Tau : MathF.Max(turn, 0f);
        }
    }

    /// <summary>The page and both workers on one clock. The production run loop drives the simulation, and a tick costs the time that the
    /// test gives it. The real Animation worker looks for its next pulse soon after the pulse is due, and frames come every 1/60 s, a
    /// fixed part of a period after that look.</summary>
    private sealed class Page(Func<ulong, long> tickCost, long frameAfterLook = 5 * Millisecond) : ITickLoopHost, IDisposable
    {
        private const long LookAfterPulse = Millisecond;
        private readonly WorkshopActivationAnimationTests.NativeClient _session = new();
        private readonly WorkshopSpeedWatch _speed = new();
        private ulong _pulse, _end;
        private bool _evaluated;
        private BladeClock _blades = null!;
        private float _declared;
        private WorkshopPresentationSample _shown;
        private SimulationTick _belt;

        public List<Drawn> Frames { get; } = [];
        /// <summary>The page draws one frame in so many.</summary>
        public int EveryFrame { get; init; } = 1;
        /// <summary>One read in so many reaches the page; the worker drops the others while the page is busy.</summary>
        public int EveryRead { get; init; } = 1;
        public WorkshopActivationAnimationTests.NativeClient Session => _session;
        public LostTime Lost => _session.Installation.Lost;
        public long Now => _session.WorkerNow().Value;
        private long RunStarted => _session.Schedule.World.AnchorMaster.Value;

        public async Task Run()
        {
            await _session.Construct(Bench());
            await RunAgain();
            _pulse = _session.Schedule.FirstAnimation.Value;
        }

        public async Task RunAgain()
        {
            Assert.Equal(WorkshopCommandOutcome.Applied, (await _session.Client.Execute(WorkshopCommandKind.Run)).Response.Result.Outcome);
            _blades = new(_session.InstalledScene, _session.Presentation.Endpoint);
            _declared = 0;
        }

        /// <summary>The run loop works until this tick is committed.</summary>
        public Task RunTo(ulong tick) { _end = tick; return WorkshopTickLoop.Run(this); }
        /// <summary>The run loop works until the run ends by itself.</summary>
        public Task RunToEnd() => RunTo(ulong.MaxValue);

        /// <summary>Commits the next tick now.</summary>
        public async Task Commit()
        {
            if (_blades.Projection != _session.Presentation.Endpoint.Projection) _blades.Rebind(_session.Presentation.Endpoint);
            await _session.CommitNow(_session.Committed.Tick.Value % (ulong)EveryRead == 0);
            _blades.Mark(_session.LatestWorkerRead);
        }

        public bool Owns => _session.Committed.Tick.Value < _end;
        public bool Blocked => false;
        public bool AtRunLimit => _session.Committed.Tick.Value == _session.Schedule.Settings.RunTickLimit;
        MonotonicNanoseconds ITickLoopHost.Now => new(Now);
        public void Beat() { }
        public bool CaughtUp => _session.Installation.CaughtUp(_session.Committed.Tick);
        public void DropLateTime() => _session.Installation.DropLateTime(_session.Committed.Tick);
        public async ValueTask<TickAttempt> Advance()
        {
            PassTo(Now + tickCost(_session.Committed.Tick.Value));
            await Commit();
            return TickAttempt.Committed;
        }
        public async ValueTask CompleteRun() => await _session.CompleteRun();
        public ValueTask YieldTurn() => ValueTask.CompletedTask;
        public ValueTask AwaitWork() { PassTo(Now + Millisecond); return ValueTask.CompletedTask; }

        /// <summary>Time passes, and the page draws the frames that fall in it.</summary>
        public void PassTo(long moment)
        {
            var rate = _session.Schedule.Settings.AnimationRate;
            while (true)
            {
                var pulseAt = RuntimeTestServices.Core.Scheduling.Deadline(rate, new(_pulse)).Value;
                var next = pulseAt + LookAfterPulse + (_evaluated ? frameAfterLook : 0);
                if (next > moment) break;
                _session.AdvanceWorkerClock(next - Now);
                _session.AdvanceBrowserClockTo(new(next));
                if (_evaluated) { if (_pulse++ % (ulong)EveryFrame == 0) Draw(); }
                else _session.ServiceAnimation();
                _evaluated = !_evaluated;
            }
            _session.AdvanceWorkerClock(moment - Now);
        }

        private void Draw()
        {
            // The page takes the belts with each sample that it draws, and keeps them until the next one.
            if (_session.FrameNow(out var sample)) (_shown, _belt) = (sample, Assert.Single(_session.Client.MechanicalFrames(sample)).Tick);
            // Until a run has its first sample, the page keeps the machine as it was built.
            if (_shown.Bodies.Count == 0) return;
            if (_session.Client.TryDeclaredFrame(_shown, Fan, out var declared))
                _declared = _blades.Moment(BladeClock.Angle(declared), Ticks(_shown.SimulationTime.Time));
            var tick = _session.Committed.Tick;
            var slow = _speed.Observe(_session.SimulationPhase, tick, _session.Schedule.Settings.SimulationRate, new(Now));
            var weight = Enumerable.Range(0, _shown.Bodies.Count).Select(index => _shown.Bodies[index]).Single(body => body.Id == Load);
            var middle = new Vector3(weight.Cell.X + weight.Local.X, weight.Cell.Y + weight.Local.Y, weight.Cell.Z + weight.Local.Z) / 16f;
            var rope = Assert.Single(_shown.Presentation.Ropes.ToArray());
            Frames.Add(new(Now - RunStarted, tick, _shown.SimulationTime.Time, _belt, _declared, middle,
                Vector3.Distance(middle, rope.BodyA == Load ? rope.AttachmentA : rope.AttachmentB), slow,
                _session.Installation.CaughtUp(new(tick.Value + 1))));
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
            Assert.True(after.Belt.Value >= before.Belt.Value && after.Declared >= before.Declared - Rounding, $"{at}a belt or declared part went back");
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
            await page.Commit();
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
    [InlineData(1_500, 1)]
    [InlineData(400, 400)]
    public async Task ALongPauseIsFollowedByACalmRunAtFullSpeed(int first, int second)
    {
        using var page = new Page(tick => tick switch { 60 => first, 61 => second, _ => 1 } * Millisecond);
        await page.Run();
        await page.RunTo(240);
        Assert.Equal(WorkshopSimulationPhase.Running, page.Session.SimulationPhase);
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
            // Up to 16 ms after the pulse: a frame nearer to the next pulse than the clock is exact may still show the one before.
            foreach (var frameAfterLook in new[] { 0, 1, 5, 10, 15 })
            {
                using var page = new Page(tick => (tick == 60 ? pause : tickMilliseconds) * Millisecond, frameAfterLook * Millisecond);
                await page.Run();
                await page.RunTo(180);
                output.WriteLine($"pause {pause} ms, tick {tickMilliseconds} ms, frame {frameAfterLook} ms after the worker's look: " +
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

    /// <summary>For a while the clock's answers are ahead by so much; then they are corrected, and the Animation worker gets no more of them.
    /// It goes on by its own clock, so to the page its samples come from the future. failure: the page refuses such a sample and retires
    /// the worker, so belts, blades, the hint and SOLVED! are gone until a reload; or the picture steps back.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(10)]
    [InlineData(40)]
    [InlineData(400)]
    public async Task ABeltGoesOnWhenTheClockIsCorrectedBackAndItsWorkerIsNotTold(int back)
    {
        using var page = new Page(_ => Millisecond);
        await page.Run();
        page.Session.SetMasterBack(-back);
        await page.RunTo(120);
        page.Session.Animation.ClockUnanswered = true;
        page.Session.SetMasterBack(back);
        var corrected = page.Frames.Count;
        await page.RunTo(360);

        AssertNothingGoesBack(page.Frames);
        // Two seconds later the belt has followed its wheels.
        Assert.True(page.Frames[^1].Belt.Value > page.Frames[corrected].Belt.Value + 120, $"the belt stood at tick {page.Frames[^1].Belt.Value}");
        AssertTogether(page.Frames[^1]);
    }

    /// <summary>During a run the clock's answers fall behind by so much, for those who still get any. The player pauses, goes on, resets,
    /// edits and runs again; then the answers are right again. failure: a read that is newer than the wrong clock ends the session, or
    /// takes the belts, the blades, the hint and SOLVED! away; or the picture steps back.</summary>
    [Theory]
    [InlineData(1, true, false)]
    [InlineData(40, true, false)]
    [InlineData(400, true, false)]
    [InlineData(1, false, true)]
    [InlineData(40, false, true)]
    [InlineData(400, false, true)]
    [InlineData(1, true, true)]
    [InlineData(40, true, true)]
    [InlineData(400, true, true)]
    public async Task ARunGoesOnWhileTheClocksAnswersAreBehind(int behind, bool pageAsks, bool workerAsks)
    {
        using var page = new Page(_ => Millisecond);
        await page.Run();
        await page.RunTo(120);
        page.Session.ClockUnanswered = !pageAsks;
        page.Session.Animation.ClockUnanswered = !workerAsks;
        page.Session.SetMasterBack(behind);
        await page.RunTo(240);
        await Order(WorkshopCommandKind.Pause);
        page.PassTo(page.Now + Second);
        await Order(WorkshopCommandKind.Resume);
        await page.RunTo(360);
        AssertNothingGoesBack(page.Frames);
        AssertGoesOnTo(360);

        await Order(WorkshopCommandKind.Reset);
        page.PassTo(page.Now + Second);
        var edited = page.Frames.Count;
        await page.Run(); // places the bench anew first
        await page.RunTo(120);
        page.Session.ClockUnanswered = page.Session.Animation.ClockUnanswered = false;
        page.Session.SetMasterBack(-behind);
        await page.RunTo(360);
        AssertNothingGoesBack([.. page.Frames.Skip(edited)]);
        AssertGoesOnTo(360);

        async Task Order(WorkshopCommandKind command) =>
            Assert.Equal(WorkshopCommandOutcome.Applied, (await page.Session.Client.Execute(command)).Response.Result.Outcome);
        void AssertGoesOnTo(ulong tick)
        {
            var last = page.Frames[^1];
            // The picture is a frame of 60 Hz late, and that frame may lie before the newest tick.
            Assert.InRange(tick - Ticks(last.Time), 0f, 4f);
            AssertTogether(last);
        }
    }

    private static void AssertNothingGoesBack(IReadOnlyList<Drawn> frames)
    {
        foreach (var (before, after) in frames.Zip(frames.Skip(1)))
        {
            Assert.True(after.Time >= before.Time, $"the picture went back from tick {Ticks(before.Time)} to {Ticks(after.Time)}");
            Assert.True(after.Belt.Value >= before.Belt.Value, $"the belt went back from tick {before.Belt.Value} to {after.Belt.Value}");
            Assert.True(after.Declared >= before.Declared - Rounding, $"the blades went back from tick {before.Declared} to {after.Declared}");
            Assert.True(after.Belt.Value <= Ticks(after.Time) + Rounding, $"the belt at tick {after.Belt.Value} is ahead of its wheels at {Ticks(after.Time)}");
            Assert.True(after.DeclaredLag >= -(2 + Rounding), $"the blades at tick {after.Declared} are ahead of the bodies at {Ticks(after.Time)}");
        }
    }

    /// <summary>The belt and the blades are within one 60 Hz evaluation of the bodies.</summary>
    private static void AssertTogether(Drawn frame)
    {
        Assert.InRange(frame.BeltLag, -Rounding, 2 + Rounding);
        Assert.InRange(frame.DeclaredLag, -(2 + Rounding), 2 + Rounding);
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

    /// <summary>A Reset that comes while the run is late puts bodies, rope, belt and blades back to where they were built, and the next run
    /// starts calmly from there.</summary>
    [Fact]
    public async Task AResetWhileTheRunIsLatePutsThePictureBackAndTheNextRunIsCalm()
    {
        using var page = new Page(tick => tick == 50 ? 300 * Millisecond : Millisecond);
        await page.Run();
        await page.RunTo(50);
        var built = page.Frames[0];
        Assert.True(Vector3.Distance(built.Weight, page.Frames[^1].Weight) > .05f, "precondition: the run has moved the Weight");
        page.Session.HoldNextDispatch = true;
        var resetting = page.Session.Client.Execute(WorkshopCommandKind.Reset);
        await page.RunTo(52);
        Assert.True(page.Lost.Nanoseconds > 0, "precondition: the run was late while the Reset was on its way");
        page.Session.ReleaseDispatch();
        Assert.Equal(WorkshopCommandOutcome.Applied, (await resetting).Response.Result.Outcome);

        var reset = page.Frames.Count;
        page.PassTo(page.Now + Second);
        Assert.All(page.Frames.Skip(reset + 2), frame =>
        {
            Assert.Equal((0f, 0UL, 0f, false), (Ticks(frame.Time), frame.Belt.Value, frame.Declared, frame.SlowLine));
            Assert.InRange(Vector3.Distance(built.Weight, frame.Weight), 0f, .001f);
            Assert.InRange(frame.Rope - built.Rope, -.001f, .001f);
        });
        await page.RunAgain();
        var again = page.Frames.Count;
        await page.RunTo(120);
        AssertCalm([.. page.Frames.Skip(again)], steady: false);
        Assert.Equal(WorkshopSimulationPhase.Running, page.Session.SimulationPhase);
    }

    /// <summary>A run that is late when it reaches its last tick shows that tick, whole, and keeps it.</summary>
    [Fact]
    public async Task ARunThatEndsLateShowsItsLastMoment()
    {
        var last = WorkshopCadenceSettings.Default().RunTickLimit;
        using var page = new Page(tick => tick == last - 3 ? 300 * Millisecond : Millisecond);
        await page.Run();
        await page.RunToEnd();
        Assert.Equal(WorkshopSimulationPhase.Completed, page.Session.SimulationPhase);
        var ended = page.Frames.Count;
        page.PassTo(page.Now + Second);
        AssertCalm(page.Frames, steady: false);
        Assert.All(page.Frames.Skip(ended + 6), frame =>
        {
            Assert.Equal((last, last, false), (frame.Newest.Value, frame.Belt.Value, frame.SlowLine));
            Assert.InRange(Ticks(frame.Time) - last, -Rounding, Rounding);
            Assert.InRange(frame.DeclaredLag, -Rounding, Rounding);
        });
    }

    /// <summary>A page that is itself slow: its clock or the Animation worker's gets no answer in time, it draws only every so many frames, or most reads never reach
    /// it. Defect excluded: the simulation runs and the run timer counts while the picture hangs at the start, or halts whenever the clock
    /// or a read is lost.</summary>
    [Theory]
    [InlineData(false, true, 1, 1)]
    [InlineData(true, false, 1, 1)]
    [InlineData(false, false, 1, 1)]
    [InlineData(true, true, 18, 1)]
    [InlineData(false, true, 18, 1)]
    [InlineData(true, true, 1, 6)]
    [InlineData(false, false, 3, 6)]
    public async Task ASlowPageShowsWhereTheMachineIsInEveryFrameItDraws(bool pageHasClock, bool workerHasClock, int everyFrame, int everyRead)
    {
        using var page = new Page(_ => Millisecond) { EveryFrame = everyFrame, EveryRead = everyRead };
        await page.Run();
        page.Session.ClockUnanswered = !pageHasClock;
        page.Session.Animation.ClockUnanswered = !workerHasClock;
        // The read of the last tick reaches the page in every row, as the worker sends it before it answers the Reset.
        await page.RunTo(361);
        if (everyFrame == 1 && everyRead == 1) AssertCalm(page.Frames);
        Assert.InRange(page.Frames.Count, 180 / everyFrame - 2, 180 / everyFrame + 2);
        Assert.All(page.Frames.Where(frame => frame.Since > 100 * Millisecond), frame =>
        {
            // The picture is a frame at 60 Hz behind, which is two ticks, and at most one tick more; reads that were dropped add to that.
            Assert.InRange(frame.Newest.Value - Ticks(frame.Time), -Rounding, 2 + everyRead + Rounding);
            Assert.InRange(frame.Rope - page.Frames[0].Rope, -.05f, .05f);
            Assert.InRange(frame.BeltLag, -Rounding, 2 + everyRead + Rounding);
        });

        Assert.Equal(WorkshopCommandOutcome.Applied, (await page.Session.Client.Execute(WorkshopCommandKind.Reset)).Response.Result.Outcome);
        page.PassTo(page.Now + Second);
        Assert.Equal((0f, 0UL), (Ticks(page.Frames[^1].Time), page.Frames[^1].Belt.Value));
    }

    /// <summary>A page that looks at a run sixty times a second, or as seldom as the test says.</summary>
    private sealed class Looks
    {
        private readonly WorkshopSpeedWatch _watch = new();
        private long _now = 5 * Second;
        private float _ticks;
        public bool Slow => _watch.Slow;
        public Looks See(float seconds, int percent, WorkshopSimulationPhase phase = WorkshopSimulationPhase.Running, float every = 1 / 60f)
        {
            for (var frame = 0; frame * every < seconds; frame++)
            {
                (_now, _ticks) = (_now + (long)(every * Second), _ticks + 120 * every * percent / 100f);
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
        // The slowest device draws less than one frame a second, and it is the one that needs the line most.
        Assert.True(new Looks().See(12, 30, every: 1.5f).Slow);
        Assert.False(new Looks().See(12, 100, every: 1.5f).Slow);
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
