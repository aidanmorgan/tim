using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using CuriousContraptions.Presentation;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ONE-TICK: the real Animation worker reads the committed ticks from the ring, each in its turn, whenever it wakes.</summary>
public sealed class AnimationTickOrderTests
{
    private const ulong StepsPerTick = PhysicalTime.Frequency / 120;

    /// <summary>A bench with one switched-on battery that runs at 120 ticks and 120 animation pulses a second. What the Simulation hands to
    /// the Animation worker lies here until the test passes it on.</summary>
    private sealed class Bench : IAsyncDisposable
    {
        private readonly List<byte[]> _controls = [];
        private readonly List<WorkshopPhysicalPublication> _ticks = [];
        private WorkshopIntegrationHarness? _harness;
        private AnimationTargetId _terminal;
        private PresentationBindingEnds _ends;
        public WorkshopIntegrationHarness Harness => _harness!;

        public async Task Run()
        {
            var settings = WorkshopCadenceSettings.Default() with { Simulation = SimulationCadence.Hz120, Animation = AnimationCadence.Hz120 };
            _harness = await WorkshopIntegrationHarness.Initialized(settings, h =>
            {
                h.ScheduleControl = (bytes, recipient) => { if (recipient == WorkshopRuntimeRole.Animation) _controls.Add(bytes); };
                h.AnimationReadDelivery = _ticks.Add;
            });
            var battery = PlacedParts.Battery(new(1), 0, 3, 0);
            await Harness.Require(WorkshopCommandKind.Construct, new(new(2), settings, new(battery)));
            await Harness.Run();
            var track = Harness.Simulation.Scene.Presentation.Single(item => item.Owner == battery.Id &&
                item.Declaration.Driver == PresentationDriver.CommittedSupply && item.Declaration.Property == PresentationProperty.AlbedoBlue);
            (_terminal, _ends) = (track.Target, new(track.Declaration.From, track.Declaration.To));
            PassControls();
            _ = Harness.Animation.TakeBatches();
        }

        public async Task Switch(ElectricalEnable enabled) => Assert.Equal(WorkshopCommandOutcome.Applied,
            (await Harness.Execute(WorkshopCommandKind.ConfigureRunControl, runControl: WorkshopIntegrationHarness.RunControl(
                Assert.Single(Harness.Simulation.Scene.RunControls), RunControlValue.Of(enabled)))).Result.Outcome);

        public void PassControls()
        {
            foreach (var control in _controls) Harness.DeliverAnimationControl(control);
            _controls.Clear();
        }

        /// <summary>The ticks reach the ring, and the worker takes one turn. Returns, for each moment that it evaluated, the tick and
        /// whether the battery's terminal is lit there.</summary>
        public (ulong Tick, bool Lit)[] Wake()
        {
            foreach (var tick in _ticks) Harness.Animation.Commit(tick.Response.Read, tick.Read);
            _ticks.Clear();
            Harness.Animation.Turn(new(Harness.Time.Nanoseconds));
            return Harness.Animation.TakeBatches().Select(bytes => RuntimeTestServices.Core.Codecs.Animation.ReadChannels(bytes))
                .Select(batch => (batch.Moment.Ordinal / StepsPerTick,
                    _ends.IsTo(Assert.Single(batch.Channels, channel => channel.Target == _terminal).Value))).ToArray();
        }

        public ValueTask DisposeAsync() => _harness?.DisposeAsync() ?? ValueTask.CompletedTask;
    }

    /// <summary>The two colours of the terminal, without and with supply.</summary>
    private readonly record struct PresentationBindingEnds(float From, float To)
    {
        public bool IsTo(float value) => MathF.Abs(value - To) < MathF.Abs(value - From);
    }

    /// <summary>The supply fails for one tick, and that tick and its neighbours arrive together. Defect excluded: only the newest tick is
    /// evaluated, so a lamp that goes out for a moment stays lit and one that flashes stays dark.</summary>
    [Fact]
    public async Task ASwitchThatLastsForOneTickIsEvaluatedAlthoughLaterTicksCameWithIt()
    {
        await using var bench = new Bench();
        await bench.Run();
        await bench.Harness.Advance(1);
        await bench.Switch(ElectricalEnable.Disabled);
        await bench.Harness.Advance(1);
        await bench.Switch(ElectricalEnable.Enabled);
        await bench.Harness.Advance(1);
        Assert.Equal([(1UL, true), (2UL, false), (3UL, true)], bench.Wake());
    }

    /// <summary>The worker slept for a quarter of a second. The page can no longer draw what lies more than a tenth of a second back.
    /// Defects excluded: the worker works through moments that nobody sees and falls behind for good; or it goes on at a wrong tick.</summary>
    [Fact]
    public async Task AWorkerThatSleptGoesOnATenthOfASecondBehindTheNewestTick()
    {
        await using var bench = new Bench();
        await bench.Run();
        await bench.Harness.Advance(1);
        Assert.Equal(1UL, Assert.Single(bench.Wake()).Tick);
        await bench.Harness.Advance(30);
        var evaluated = bench.Wake().Select(moment => moment.Tick).ToArray();
        Assert.Equal(Enumerable.Range(19, 13).Select(tick => (ulong)tick), evaluated); // 12 ticks are a tenth of a second.
    }

    /// <summary>The machine is paused and goes on, and the worker finds the new ticks before it hears of either. Defects excluded: it
    /// draws the resumed run as the one before it, or it takes the early tick for a foreign one and ends.</summary>
    [Fact]
    public async Task TicksAfterAPauseWaitUntilTheWorkerHasHeardOfIt()
    {
        await using var bench = new Bench();
        await bench.Run();
        await bench.Harness.Advance(2);
        await bench.Harness.Require(WorkshopCommandKind.Pause);
        await bench.Harness.Require(WorkshopCommandKind.Resume);
        await bench.Harness.Advance(2);
        Assert.Equal([1UL, 2UL], bench.Wake().Select(moment => moment.Tick));
        Assert.Empty(bench.Wake());
        bench.PassControls();
        Assert.Equal([3UL, 4UL], bench.Wake().Select(moment => moment.Tick).Where(tick => tick > 2));
    }
}
