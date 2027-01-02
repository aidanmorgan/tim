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
        var anchor = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("rope_anchor"), new(4), 4f, 6f, 0f, 0f, 0f, 0f, 1f);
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
    private readonly record struct Drawn(long Since, SimulationTick Newest, PhysicalTime Time, PhysicalTime Belt, float Declared,
        Vector3 Weight, float Rope, bool SlowLine, bool OnTime)
    {
        public float BeltLag => Ticks(Time) - Ticks(Belt);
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
    private sealed class Page(Func<ulong, long> tickCost, long frameAfterLook, int everyFrame)
        : ITickLoopHost, IAsyncDisposable
    {
        private const long LookAfterPulse = Millisecond;
        private readonly WorkshopSpeedWatch _speed = new();
        private ulong _pulse, _end;
        private bool _evaluated;
        private BladeClock _blades = null!;
        private float _declared;
        private WorkshopPresentationSample _shown;
        private PhysicalTime _belt;

        /// <param name="tickCost">How long each tick takes.</param>
        /// <param name="frameAfterLook">How long after the worker's look the frame is drawn.</param>
        /// <param name="everyFrame">The page draws one frame in so many.</param>
        public static async Task<Page> OpenAsync(Func<ulong, long> tickCost, long frameAfterLook = 5 * Millisecond, int everyFrame = 1)
        {
            var page = new Page(tickCost, frameAfterLook, everyFrame);
            page.Session = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
            return page;
        }

        public List<Drawn> Frames { get; } = [];
        public WorkshopActivationAnimationTests.NativeClient Session { get; private set; } = null!;
        public long Now => Session.WorkerNow().Value;
        /// <summary>The ticks that the run has given up: so many fewer are due than its time since the start would make.</summary>
        public ulong LostTicks
        {
            get
            {
                var due = Session.Committed.Tick;
                while (!Session.Installation.CaughtUp(due)) due = new(due.Value + 1);
                var schedule = Session.Schedule;
                return schedule.World.AnchorTick.Value +
                    WorkshopPulse.Due(schedule.Settings.SimulationRate, new(Now - Session.RunStarted)).Value - due.Value;
            }
        }

        public async Task Run()
        {
            await Session.Construct(Bench());
            await RunAgain();
            _pulse = WorkshopPulse.Due(Session.Schedule.Settings.AnimationRate, new(Now)).Value + 1;
        }

        public async Task RunAgain()
        {
            Assert.Equal(WorkshopCommandOutcome.Applied, (await Session.Client.Execute(WorkshopCommandKind.Run)).Response.Result.Outcome);
            _blades = new(Session.InstalledScene, Session.Presentation.Endpoint);
            _declared = 0;
        }

        /// <summary>The run loop works until this tick is committed.</summary>
        public Task RunTo(ulong tick) { _end = tick; return WorkshopTickLoop.Run(this); }
        /// <summary>The run loop works until the run ends by itself.</summary>
        public Task RunToEnd() => RunTo(ulong.MaxValue);

        /// <summary>Commits the next tick now.</summary>
        public async Task Commit()
        {
            if (_blades.Projection != Session.Presentation.Endpoint.Projection) _blades.Rebind(Session.Presentation.Endpoint);
            await Session.CommitNow();
            _blades.Mark(Session.LatestWorkerRead);
        }

        public bool Owns => Session.Committed.Tick.Value < _end;
        public bool Blocked => false;
        public bool AtRunLimit => Session.Committed.Tick.Value == Session.Schedule.Settings.RunTickLimit;
        MonotonicNanoseconds ITickLoopHost.Now => new(Now);
        public void Beat() { }
        public bool CaughtUp => Session.Installation.CaughtUp(Session.Committed.Tick);
        public void DropLateTime() => Session.Installation.DropLateTime(Session.Committed.Tick);
        public async ValueTask<TickAttempt> Advance()
        {
            PassTo(Now + tickCost(Session.Committed.Tick.Value));
            await Commit();
            return TickAttempt.Committed;
        }
        public async ValueTask CompleteRun() => await Session.CompleteRun();
        public ValueTask YieldTurn() => ValueTask.CompletedTask;
        public ValueTask AwaitWork() { PassTo(Now + Millisecond); return ValueTask.CompletedTask; }

        /// <summary>Time passes, and the page draws the frames that fall in it.</summary>
        public void PassTo(long moment)
        {
            var rate = Session.Schedule.Settings.AnimationRate;
            while (true)
            {
                var pulseAt = WorkshopPulse.Deadline(rate, new(_pulse)).Value;
                var next = pulseAt + LookAfterPulse + (_evaluated ? frameAfterLook : 0);
                if (next > moment) break;
                Session.AdvanceWorkerClock(next - Now);
                Session.AdvanceBrowserClockTo(new(next));
                if (_evaluated) { if (_pulse++ % (ulong)everyFrame == 0) Draw(); }
                else Session.ServiceAnimation();
                _evaluated = !_evaluated;
            }
            Session.AdvanceWorkerClock(moment - Now);
        }

        private void Draw()
        {
            // The page takes the belts with each sample that it draws, and keeps them until the next one.
            if (Session.FrameNow(out var sample)) (_shown, _belt) = (sample, Assert.Single(Session.Client.MechanicalFrames(sample)).Moment);
            // Until a run has its first sample, the page keeps the machine as it was built.
            if (_shown.Bodies.Count == 0) return;
            if (Session.Client.TryDeclaredFrame(_shown, Fan, out var declared))
                _declared = _blades.Moment(BladeClock.Angle(declared), Ticks(_shown.Moment));
            var tick = Session.Committed.Tick;
            var slow = _speed.Observe(Session.SimulationPhase, tick, Session.Schedule.Settings.SimulationRate, new(Now));
            var weight = Enumerable.Range(0, _shown.Bodies.Count).Select(index => _shown.Bodies[index]).Single(body => body.Id == Load);
            var middle = new Vector3(weight.Cell.X + weight.Local.X, weight.Cell.Y + weight.Local.Y, weight.Cell.Z + weight.Local.Z) / 16f;
            // The rope's drawn end lies between the two ticks as far as the Weight does.
            var end = Vector3.Lerp(EndAt(_shown.Presentation), EndAt(_shown.Following ?? _shown.Presentation), _shown.Part);
            Frames.Add(new(Now - Session.RunStarted, tick, _shown.Moment, _belt, _declared, middle, Vector3.Distance(middle, end), slow,
                Session.Installation.CaughtUp(new(tick.Value + 1))));
        }

        private static Vector3 EndAt(PhysicsPresentationRead tick)
        {
            var rope = Assert.Single(tick.Ropes.ToArray());
            return rope.BodyA == Load ? rope.AttachmentA : rope.AttachmentB;
        }

        public long Deadline(ulong tick) => Session.RunStarted +
            WorkshopPulse.Deadline(Session.Schedule.Settings.SimulationRate, new(tick)).Value;

        public ValueTask DisposeAsync() => Session.DisposeAsync();
    }

    private static float Ticks(PhysicalTime time) => time.SecondsSince(default) * 120f;

    /// <summary>A hundredth of a tick is far less than a picture can show; it covers the rounding of the time.</summary>
    private const float Rounding = .01f;

    /// <summary>What a player must never see: a step back, a picture that stands while there is something to show, a jump, a belt off its
    /// wheels, and a rope off its Weight.</summary>
    /// <param name="frames">The frames in the order in which they were drawn.</param>
    /// <param name="steady">A belt is drawn from the bodies of its own frame. Declared parts are never ahead of the bodies and in a steady
    /// run at most one 60 Hz evaluation behind. While a run makes good a pause they can be later, because the Animation worker has not
    /// evaluated the new ticks yet. That is a known limit; they are back three evaluations after the simulation is.</param>
    private static void AssertCalm(IReadOnlyList<Drawn> frames, bool steady = true)
    {
        const float evaluation = 2 + Rounding;
        // The picture jumps only when it is a fifth of a second behind; anything less it makes good at a tenth more than the run's speed.
        const float jump = .2f * 120, most = 2 * 1.1f + Rounding;
        var onTime = 0;
        foreach (var (before, after) in frames.Zip(frames.Skip(1)))
        {
            var at = $"tick {after.Newest.Value}, {after.Since / Millisecond} ms: ";
            var (shown, step) = (Ticks(after.Time), Ticks(after.Time) - Ticks(before.Time));
            Assert.True(step >= 0, $"{at}the picture went back by {-step} ticks");
            Assert.True(step > 0 || before.Time == default || shown > after.Newest.Value - Rounding, $"{at}the picture stood at {shown}");
            Assert.True(step <= most || after.Newest.Value - Ticks(before.Time) > jump, $"{at}the picture jumped by {step} ticks");
            Assert.InRange(shown, 0f, after.Newest.Value + Rounding);
            Assert.True(after.Declared >= before.Declared - Rounding, $"{at}a declared part went back");
            Assert.True(MathF.Abs(after.BeltLag) <= Rounding, $"{at}the belt is {after.BeltLag} ticks behind its wheels");
            Assert.True(after.DeclaredLag >= -Rounding, $"{at}a declared part is ahead by {-after.DeclaredLag} ticks");
            onTime = after.OnTime ? onTime + 1 : 0;
            Assert.True(!(steady || onTime > 3) || after.DeclaredLag <= evaluation, $"{at}a declared part is {after.DeclaredLag} ticks late");
            // The Weight moves less than this in one tick; a rope drawn at another moment than its Weight is off by more.
            Assert.InRange(after.Rope - frames[0].Rope, -.05f, .05f);
        }
    }

    /// <summary>Every frame goes on by nearly the same way: a quarter more or less cannot be seen, and a stop would be all of it.</summary>
    private static void AssertEven(IEnumerable<Drawn> frames, float perFrame)
    {
        var drawn = frames.ToArray();
        Assert.True(drawn.Length > 30, "precondition: half a second of frames");
        Assert.All(drawn.Zip(drawn.Skip(1)), pair =>
            Assert.InRange(Ticks(pair.Second.Time) - Ticks(pair.First.Time), perFrame * .75f, perFrame * 1.25f));
    }

    /// <summary>Each tick is committed the same time after it was due. Defect excluded: the picture waits for a read that lies after the
    /// frame's own moment, so it stands still for as long as the simulation is late, and the parts then jump to where their ropes are.</summary>
    [Theory]
    [InlineData(20)]
    [InlineData(45)]
    [InlineData(90)]
    public async Task APictureOfALateSimulationMovesWithEveryNewTick(int lateMilliseconds)
    {
        await using var page = await Page.OpenAsync(_ => 0);
        await page.Run();
        for (var tick = 1UL; tick <= 120; tick++)
        {
            page.PassTo(page.Deadline(tick) + lateMilliseconds * Millisecond);
            await page.Commit();
        }
        AssertCalm(page.Frames);
        Assert.Equal(0UL, page.LostTicks);
        AssertEven(page.Frames.Where(frame => frame.Newest.Value > 30), 2);
        // Late as it is, the picture is only a few ticks behind what there is.
        Assert.All(page.Frames.Where(frame => frame.Newest.Value > 30), frame => Assert.InRange(frame.Newest.Value - Ticks(frame.Time), 0f, Behind));
    }

    /// <summary>The picture stays this many ticks behind at most when ticks come one by one: 50 ms, too little to feel.</summary>
    private const float Behind = 6;

    [Theory]
    [InlineData(80)]
    [InlineData(50)]
    [InlineData(33)]
    public async Task ADeviceThatReachesPartOfTheSpeedRunsSteadilyAtThatSpeed(int percent)
    {
        const int seconds = 4;
        await using var page = await Page.OpenAsync(_ => TickPeriod * 100 / percent);
        await page.Run();
        var ticks = (ulong)(120 * seconds * percent / 100);
        await page.RunTo(ticks);
        AssertCalm(page.Frames);
        Assert.Equal(WorkshopSimulationPhase.Running, page.Session.SimulationPhase);
        Assert.InRange(page.Frames[^1].Since, (seconds - .1f) * Second, (seconds + .1f) * Second);
        AssertEven(page.Frames.Where(frame => frame.Since > Second), 2 * percent / 100f);
        Assert.All(page.Frames.Where(frame => frame.Since > Second), frame => Assert.InRange(frame.Newest.Value - Ticks(frame.Time), 0f, Behind));
    }

    /// <summary>Ticks come in uneven groups, as from a worker that shares its processor: at full speed, and at a third of it, as a machine of
    /// 133 parts runs on a Mac.Defect excluded: a picture that shows each tick when it comes stands between two
    /// groups and jumps with each, so its steps are nothing and three ticks in place of an even two, or of two thirds.</summary>
    [Theory]
    [InlineData(1f, 38, 1, 1, 1, 1, 1)]
    [InlineData(1 / 3f, 65, 1, 45, 1, 1, 37)]
    public async Task TicksInUnevenGroupsAreDrawnEvenly(float speed, params int[] milliseconds)
    {
        await using var page = await Page.OpenAsync(tick => milliseconds[tick % (ulong)milliseconds.Length] * Millisecond);
        await page.Run();
        await page.RunTo((ulong)(4 * 120 * speed));
        var frames = page.Frames.Where(frame => frame.Since > Second).ToArray();
        Assert.Contains(frames.Zip(frames.Skip(1)), pair => pair.First.Newest == pair.Second.Newest);
        AssertEven(frames, 2 * speed);
        AssertCalm(page.Frames, steady: false);
    }

    /// <summary>A tenth of the speed for half a minute.Defects excluded: a stop, a line that is missing or flickers, and a result that
    /// depends on the speed of the device.</summary>
    [Fact]
    public async Task AVerySlowDeviceReachesTheSameResultAndSaysThatItIsSlow()
    {
        const ulong ticks = 360;
        await using var slow = await Page.OpenAsync(_ => 10 * TickPeriod);
        await slow.Run();
        await slow.RunTo(ticks);
        await using var full = await Page.OpenAsync(_ => Millisecond);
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
        Assert.Equal(0UL, full.LostTicks);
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
        await using var page = await Page.OpenAsync(tick => tick switch { 60 => first, 61 => second, _ => 1 } * Millisecond);
        await page.Run();
        await page.RunTo(240);
        Assert.Equal(WorkshopSimulationPhase.Running, page.Session.SimulationPhase);
        AssertCalm(page.Frames, steady: false);
        Assert.InRange((long)page.LostTicks * TickPeriod, (first + second - 150) * Millisecond, (first + second) * Millisecond);
        AssertEven(page.Frames.Where(frame => frame.Newest.Value > 130), 2);
        Assert.All(page.Frames, frame => Assert.False(frame.SlowLine));
    }

    /// <summary>The simulation makes good a pause fast or slowly, and the frames fall anywhere between two evaluations. The lags that the
    /// contract states as a limit are written to the log.</summary>
    [Theory]
    [InlineData(50)]
    [InlineData(200)]
    [InlineData(1_000)]
    public async Task DeclaredPartsAreBackWithTheBodiesSoonAfterAPause(int pause)
    {
        foreach (var tickMilliseconds in new[] { 1, 4, 7 })
            // Up to 16 ms after the pulse: a frame nearer to the next pulse than the clock is exact may still show the one before.
            foreach (var frameAfterLook in new[] { 0, 1, 5, 10, 15 })
            {
                await using var page = await Page.OpenAsync(tick => (tick == 60 ? pause : tickMilliseconds) * Millisecond, frameAfterLook * Millisecond);
                await page.Run();
                await page.RunTo(180);
                output.WriteLine($"pause {pause} ms, tick {tickMilliseconds} ms, frame {frameAfterLook} ms after the worker's look: " +
                    $"declared {Longest(page.Frames, frame => frame.DeclaredLag)}");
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
        await using var page = await Page.OpenAsync(tick => tick % 30 == 29 ? pauses[tick / 30 % (ulong)pauses.Length] * Millisecond : Millisecond);
        await page.Run();
        await page.RunTo(480);
        AssertCalm(page.Frames, steady: false);
        Assert.Equal(0UL, page.LostTicks);
    }

    /// <summary>The time given up belongs to one stretch of a run: a Pause that was already on its way is accepted, holds the picture and
    /// takes the slow line away, and Resume starts from nothing lost.</summary>
    [Fact]
    public async Task PauseAndResumeAfterLostTimeKeepTheMoment()
    {
        await using var page = await Page.OpenAsync(tick => tick < 45 ? 10 * TickPeriod : tick == 50 ? 300 * Millisecond : Millisecond);
        await page.Run();
        await page.RunTo(45);
        Assert.True(page.Frames[^1].SlowLine, "precondition: the page says that the run is slow");
        page.Session.HoldNextDispatch = true;
        var pausing = page.Session.Client.Execute(WorkshopCommandKind.Pause);
        var before = page.LostTicks;
        await page.RunTo(52);
        Assert.True(page.LostTicks > before,"precondition: time was lost while the Pause was on its way");
        page.Session.ReleaseDispatch();
        Assert.Equal(WorkshopCommandOutcome.Applied, (await pausing).Response.Result.Outcome);

        var held = page.Frames.Count;
        page.PassTo(page.Now + 2 * Second);
        Assert.All(page.Frames.Skip(held + 60), frame => Assert.Equal((52f, false), (Ticks(frame.Time), frame.SlowLine)));
        Assert.Equal(WorkshopCommandOutcome.Applied, (await page.Session.Client.Execute(WorkshopCommandKind.Resume)).Response.Result.Outcome);
        Assert.Equal(0UL, page.LostTicks);
        var resumed = page.Frames.Count;
        await page.RunTo(120);
        // The picture stands while it is held, and after Resume until it knows the machine's speed: less than a tenth of a second.
        AssertCalm(page.Frames.Take(resumed).ToArray(), steady: false);
        var moving = page.Frames.FindIndex(resumed, frame => Ticks(frame.Time) > 52);
        Assert.InRange(page.Frames[moving].Since - page.Frames[resumed].Since, 0, 100 * Millisecond);
        AssertCalm(page.Frames.Skip(moving - 1).ToArray(), steady: false);
        Assert.Equal(0UL, page.LostTicks);
        Assert.False(page.Frames[^1].SlowLine);
    }

    /// <summary>A Reset that comes while the run is late puts bodies, rope, belt and blades back to where they were built, and the next run
    /// starts calmly from there.</summary>
    [Fact]
    public async Task AResetWhileTheRunIsLatePutsThePictureBackAndTheNextRunIsCalm()
    {
        await using var page = await Page.OpenAsync(tick => tick == 50 ? 300 * Millisecond : Millisecond);
        await page.Run();
        await page.RunTo(50);
        var built = page.Frames[0];
        Assert.True(Vector3.Distance(built.Weight, page.Frames[^1].Weight) > .05f, "precondition: the run has moved the Weight");
        page.Session.HoldNextDispatch = true;
        var resetting = page.Session.Client.Execute(WorkshopCommandKind.Reset);
        await page.RunTo(52);
        Assert.True(page.LostTicks > 0,"precondition: the run was late while the Reset was on its way");
        page.Session.ReleaseDispatch();
        Assert.Equal(WorkshopCommandOutcome.Applied, (await resetting).Response.Result.Outcome);

        var reset = page.Frames.Count;
        page.PassTo(page.Now + Second);
        Assert.All(page.Frames.Skip(reset + 2), frame =>
        {
            Assert.Equal((0f, 0f, 0f, false), (Ticks(frame.Time), Ticks(frame.Belt), frame.Declared, frame.SlowLine));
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
        await using var page = await Page.OpenAsync(tick => tick == last - 3 ? 300 * Millisecond : Millisecond);
        await page.Run();
        await page.RunToEnd();
        Assert.Equal(WorkshopSimulationPhase.Completed, page.Session.SimulationPhase);
        var ended = page.Frames.Count;
        page.PassTo(page.Now + Second);
        AssertCalm(page.Frames, steady: false);
        Assert.All(page.Frames.Skip(ended + 30), frame =>
        {
            Assert.Equal((last, false), (frame.Newest.Value, frame.SlowLine));
            Assert.InRange(Ticks(frame.Time) - last, -Rounding, Rounding);
            Assert.InRange(frame.DeclaredLag, -Rounding, Rounding);
        });
    }

    /// <summary>A page that is itself slow draws only every so many frames. Defect excluded: the simulation runs and the run timer counts
    /// while the picture hangs at the start, or halts.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(18)]
    [InlineData(3)]
    public async Task ASlowPageShowsWhereTheMachineIsInEveryFrameItDraws(int everyFrame)
    {
        await using var page = await Page.OpenAsync(_ => Millisecond, everyFrame: everyFrame);
        await page.Run();
        await page.RunTo(361);
        if (everyFrame == 1) AssertCalm(page.Frames);
        Assert.InRange(page.Frames.Count, 180 / everyFrame - 2, 180 / everyFrame + 2);
        Assert.All(page.Frames.Where(frame => frame.Since > 1_200 * Millisecond), frame =>
        {
            // Never as far behind as the jump, and with fast frames only a few ticks.
            Assert.InRange(frame.Newest.Value - Ticks(frame.Time), 0f, everyFrame == 1 ? Behind : .2f * 120);
            Assert.InRange(frame.Rope - page.Frames[0].Rope, -.05f, .05f);
            Assert.InRange(frame.BeltLag, -Rounding, Rounding);
        });

        Assert.Equal(WorkshopCommandOutcome.Applied, (await page.Session.Client.Execute(WorkshopCommandKind.Reset)).Response.Result.Outcome);
        page.PassTo(page.Now + Second);
        Assert.Equal((0f, 0f), (Ticks(page.Frames[^1].Time), Ticks(page.Frames[^1].Belt)));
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
