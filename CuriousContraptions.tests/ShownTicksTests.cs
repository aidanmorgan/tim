using System.Buffers.Binary;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>ENGINE-ONE-TICK, what a frame reads: of the two ticks around its place the later one whole, whose motion moves the bodies, and
/// of the earlier one only the states. The machine is a Weight that swings on a rope.</summary>
public sealed class ShownTicksTests
{
    private const int TicksPerSecond = 120;
    private static readonly uint Steps = WorkshopCadenceSettings.Default().PhysicalStepsPerCommit;

    private static async Task<WorkshopActivationAnimationTests.NativeClient> Swinging()
    {
        var session = await WorkshopActivationAnimationTests.NativeClient.CreateAsync();
        var anchor = WorkshopInput.Generic(RuntimeTestServices.Bundle, new("rope_anchor"), new(1), 0f, 6f, 0f, 0f, 0f, 0f, 1f);
        var rope = new WorkshopConnection(new(1), new PortId("Tie"), new(2), new PortId("Tie"), WorkshopConnectionDomain.Rope, 3f);
        await session.Construct(new(new(2), WorkshopCadenceSettings.Default(), new(anchor, WeightTests.Placed(2, 2, 5f, 0, 4f)), Connections: new(rope)));
        Assert.True((await session.Client.Execute(WorkshopCommandKind.Run)).Applicable);
        return session;
    }

    /// <summary>The ring as the page meets it: the machine's own encoded ticks, and a record of what was read of them.</summary>
    private sealed class Ring(IReadOnlyList<WorkshopResponse> ticks) : ITickSource
    {
        public ulong Written { get; set; }
        /// <summary>So many ticks come between the look at the newest one and the first copy, which they overwrite.</summary>
        public ulong Overtaken { get; set; }
        public List<(ulong Tick, TickContent Content)> Reads { get; } = [];
        public WorkshopRead Whole(ulong tick) => ticks[(int)tick - 1].Read;

        public SimulationTick? Newest(SimulationEpoch world) => new(Written);
        public WorkshopResponse? Read(SimulationEpoch world, SimulationTick tick, TickContent content)
        {
            Written += Overtaken;
            Overtaken = 0;
            if (tick.Value > Written || tick.Value + (ulong)WorkshopTickRing.Depth(WorkshopCadenceSettings.Default().SimulationRate) <= Written) return null;
            Reads.Add((tick.Value, content));
            return WorkshopWireFlatBuffers.DecodeResponse(WorkshopWireFlatBuffers.EncodeResponse(ticks[(int)tick.Value - 1]), content);
        }
    }

    private sealed class Page
    {
        private readonly IWorkshopShownTicks _shown = RuntimeTestServices.Core.CreateShownTicks();
        private float _seconds;
        public Ring Ring { get; }
        public IWorkshopShownTicks Shown => _shown;

        private Page(WorkshopSchedule schedule, IReadOnlyList<WorkshopResponse> ticks)
        {
            Ring = new(ticks);
            _shown.Install(schedule with { World = schedule.World with { AnchorTick = ticks[0].Read.Tick } }, ticks[0]);
        }

        public static async Task<Page> Of(int ticks)
        {
            await using var session = await Swinging();
            var made = new List<WorkshopResponse>();
            for (var tick = 0; tick < ticks; tick++) { await session.AdvanceWithoutDelivery(); made.Add(session.LatestWorkerRead); }
            return new(session.Schedule, made);
        }

        /// <summary>One frame, so many seconds after the last, of a machine that keeps its speed.</summary>
        public bool Frame(float seconds, out WorkshopPresentationSample sample)
        {
            _seconds += seconds;
            Ring.Written = Math.Max(Ring.Written, 1 + (ulong)(_seconds * TicksPerSecond + 1e-3f));
            Ring.Reads.Clear();
            return _shown.TryPresent(seconds, Ring, out sample);
        }

        /// <summary>Frames of a thirtieth of a second until the picture moves steadily.</summary>
        public WorkshopPresentationSample Moving()
        {
            WorkshopPresentationSample sample = default;
            for (var frame = 0; frame < 15; frame++) Frame(1 / 30f, out sample);
            Assert.True(sample.Moment != default, "precondition: the picture moves");
            return sample;
        }

        /// <summary>The picture is that of the machine's own two ticks around the moment: the states of the earlier one, and every body on
        /// the path of the later one.</summary>
        public void ShowsTheMachine(WorkshopPresentationSample sample, ulong earlier)
        {
            var (states, path) = (Ring.Whole(earlier), Ring.Whole(earlier + 1));
            Assert.True(sample.Moment >= new PhysicalTime(earlier * Steps) && sample.Moment < new PhysicalTime((earlier + 1) * Steps));
            Assert.True(states.Presentation.HasSameBits(sample.Presentation), "the rope, the gauges and the lamps are those of another tick");
            Assert.True(path.Presentation.HasSameBits(sample.Following!.Value), "the rope moves to another tick");
            Assert.Equal(states.Bodies.Count, sample.Bodies.Count);
            for (var body = 0; body < sample.Bodies.Count; body++)
            {
                Assert.True(path.Motion!.TrySample(body, states.Bodies[body].Body.Id, sample.Moment, out var expected));
                Assert.Equal(expected, sample.Bodies[body]);
            }
        }
    }

    private static ulong EarlierOf(WorkshopPresentationSample sample) => (ulong)(sample.Moment.SecondsSince(default) * TicksPerSecond);

    /// <summary>A frame reads the path of one tick at most, whatever its length, and no tick twice. Defect excluded: a slow page, whose
    /// frames share no tick, checks every body's path twice in each frame.</summary>
    [Theory]
    [InlineData(20)]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(120)]
    public async Task AFrameReadsThePathsOfOneTickAndNoTickTwice(int framesPerSecond)
    {
        var page = await Page.Of(2 * TicksPerSecond);
        var read = new HashSet<ulong>();
        var drawn = 0;
        for (var frame = 0; frame < 1.5f * framesPerSecond; frame++)
        {
            if (!page.Frame(1f / framesPerSecond, out _)) continue;
            drawn++;
            Assert.InRange(page.Ring.Reads.Count(one => one.Content == TickContent.Whole), 0, 1);
            Assert.InRange(page.Ring.Reads.Count(one => one.Content == TickContent.States), 0, 1);
            Assert.All(page.Ring.Reads, one => Assert.True(read.Add(one.Tick), $"tick {one.Tick} was read again"));
        }
        Assert.True(drawn > framesPerSecond, "precondition: a second of frames was drawn");
    }

    [Fact]
    public async Task AFrameAfterAJumpShowsTheMachinesOwnTwoTicks()
    {
        var page = await Page.Of(2 * TicksPerSecond);
        var before = EarlierOf(page.Moving());
        Assert.True(page.Frame(.4f, out var after));
        var earlier = EarlierOf(after);
        Assert.True(earlier > before + TicksPerSecond / 5, "precondition: the picture jumped");
        Assert.Equal([(earlier + 1, TickContent.Whole), (earlier, TickContent.States)], page.Ring.Reads);
        page.ShowsTheMachine(after, earlier);
    }

    /// <summary>The ticks are overwritten between the page's look at the newest one and its copy: the same frame shows a later place.</summary>
    [Fact]
    public async Task AFrameWhoseTicksAreOverwrittenShowsALaterPlace()
    {
        var page = await Page.Of(3 * TicksPerSecond);
        var before = EarlierOf(page.Moving());
        page.Ring.Overtaken = TicksPerSecond;
        // The first look finds the ticks gone, and the next frame knows of the newer ones.
        page.Frame(1 / 30f, out _);
        Assert.True(page.Frame(1 / 30f, out var after));
        var earlier = EarlierOf(after);
        Assert.True(earlier > before + TicksPerSecond / 2, "precondition: the ticks of the old place were gone");
        page.ShowsTheMachine(after, earlier);
    }

    /// <summary>A picture that stands on a tick shows the bodies of that tick itself.</summary>
    [Fact]
    public async Task APictureThatStandsOnATickShowsThatTicksOwnBodies()
    {
        var page = await Page.Of(TicksPerSecond);
        page.Moving();
        var last = page.Ring.Written + 4;
        page.Shown.EndAt(Ended(page, last));
        WorkshopPresentationSample standing = default;
        for (var frame = 0; frame < 60; frame++) if (page.Frame(1 / 60f, out var sample)) standing = sample;
        Assert.Equal((new PhysicalTime(last * Steps), 0f), (standing.Moment, standing.Part));
        var read = page.Ring.Whole(last);
        Assert.True(read.Presentation.HasSameBits(standing.Presentation));
        for (var body = 0; body < standing.Bodies.Count; body++)
        {
            var own = read.Bodies[body];
            Assert.Equal(new PresentedBody(own.Body.Id, own.Body.Cell, own.Body.Local, own.Rotation), standing.Bodies[body]);
        }

        static WorkshopResponse Ended(Page page, ulong tick) => new(new(1), WorkshopResponseKind.Read,
            new(WorkshopCommandOutcome.Applied, WorkshopRejection.None), WorkshopSimulationPhase.Paused, page.Ring.Whole(tick));
    }

    /// <summary>The page's place in the Run moves only by a tick that was read and checked whole, also when only its states are wanted. A tick
    /// that the page is past gives its states and moves nothing.</summary>
    [Fact]
    public async Task ATickThatMovesThePageIsReadWholeAndAnOlderOneIsNot()
    {
        await using var session = await Swinging();
        await session.AdvanceWithoutDelivery(8);
        var ticks = (ITickSource)session.Client;
        var world = session.Client.Epoch;

        Assert.True(ticks.Read(world, new(6), TickContent.States)!.Value.Read.Motion!.HasPaths);
        Assert.Equal(6UL, Place());
        var older = ticks.Read(world, new(5), TickContent.States)!.Value.Read;
        Assert.False(older.Motion!.HasPaths);
        Assert.Equal((new SimulationTick(5), 6UL), (older.Tick, Place()));
        Assert.True(ticks.Read(world, new(5), TickContent.Whole)!.Value.Read.Motion!.HasPaths);

        ulong Place() => session.Client.Observation.Query(session.Client.Observation.Session, WorkshopObservationQuery.Committed).Value.Read.Tick.Value;
    }

    public enum ForeignTick { Session, Cadence, Projection, Revision }

    /// <summary>A tick that the page is past is still one of this Run: the control, tick 5 as it was, is taken. failure: a record of another
    /// session, schedule or revision under the same number is drawn and becomes what the Cut buttons go by.</summary>
    [Theory]
    [InlineData(ForeignTick.Session)]
    [InlineData(ForeignTick.Cadence)]
    [InlineData(ForeignTick.Projection)]
    [InlineData(ForeignTick.Revision)]
    public async Task AnOlderTickOfAnotherRunIsRefused(ForeignTick foreign)
    {
        await using var session = await Swinging();
        await session.AdvanceWithoutDelivery(8);
        var ticks = (ITickSource)session.Client;
        Assert.NotNull(ticks.Read(session.Client.Epoch, new(6), TickContent.States));
        var older = ticks.Read(session.Client.Epoch, new(5), TickContent.Whole)!.Value;
        Assert.True(session.DeliverRead(older));

        var (changed, reason) = foreign switch
        {
            ForeignTick.Session => (older with { Session = new(older.Session.Low + 1, older.Session.High) }, "Response belongs to another installed read owner."),
            ForeignTick.Cadence => (older with { Cadence = new(older.Cadence.Value + 1) }, "Response belongs to another installed read owner."),
            ForeignTick.Projection => (older with { Projection = new(older.Projection.Value + 1) }, "Response belongs to another installed read owner."),
            ForeignTick.Revision => (older with { Read = older.Read with { PhysicalRevision = new(older.Read.PhysicalRevision.Value + 1) } },
                "Response revisions contradict admitted schedule progress."),
            _ => throw new ArgumentOutOfRangeException(nameof(foreign))
        };
        Assert.Equal(reason, Assert.Throws<ArgumentException>(() => session.DeliverRead(changed)).Message);
    }

    /// <summary>The states read alone are those of the whole tick. They carry no path: none can be drawn from them or sent on.</summary>
    [Fact]
    public async Task TheStatesOfATickAreThoseOfTheWholeTick()
    {
        await using var session = await Swinging();
        await session.AdvanceWithoutDelivery(8);
        var bytes = WorkshopWireFlatBuffers.EncodeResponse(session.LatestWorkerRead);
        var whole = WorkshopWireFlatBuffers.DecodeResponse(bytes);
        var states = WorkshopWireFlatBuffers.DecodeResponse(bytes, TickContent.States);

        Assert.Equal(whole with { Read = whole.Read with { Motion = null } }, states with { Read = states.Read with { Motion = null } });
        var (path, times) = (whole.Read.Motion!, states.Read.Motion!);
        Assert.Equal((path.Substeps, path.FirstOrdinal, path.LastOrdinal), (times.Substeps, times.FirstOrdinal, times.LastOrdinal));
        var (body, start) = (whole.Read.Bodies[0].Body.Id, new PhysicalTime(path.FirstOrdinal));
        Assert.True(path.TrySample(0, body, start, out _));
        Assert.False(times.TrySample(0, body, start, out _));
        Assert.Throws<ArgumentException>(() => WorkshopWireFlatBuffers.EncodeResponse(states));
    }

    /// <summary>The ring makes its room at the installation, when nothing has moved yet. Defect excluded: that room lacks the motion, so the
    /// first tick of a Run replaces the ring.</summary>
    [Fact]
    public async Task TheRoomOfAnInstallationHoldsTheTicksOfItsRun()
    {
        await using var session = await Swinging();
        var room = RuntimeTestServices.Core.Codecs.Commands.TickRoom(session.LatestWorkerRead, session.InstalledScene.Settings);
        for (var tick = 0; tick < TicksPerSecond; tick++)
        {
            await session.AdvanceWithoutDelivery();
            Assert.InRange(WorkshopWireFlatBuffers.EncodeResponse(session.LatestWorkerRead).Length, 1, room);
        }
    }

    /// <summary>The same for every part of the catalogue. Defect excluded: a state that is zero at the installation is missing from the
    /// room, so a part whose states begin to move makes the first ticks longer than it.</summary>
    [Theory]
    [InlineData(SimulationCadence.Hz60)]
    [InlineData(SimulationCadence.Hz120)]
    [InlineData(SimulationCadence.Hz240)]
    public async Task TheRoomHoldsTheTicksOfEveryPart(SimulationCadence cadence)
    {
        var longer = new List<string>();
        foreach (var package in TestBundle.Packages)
        {
            var part = new PartId(package.Declaration.Metadata.Id);
            await using var harness = await WorkshopIntegrationHarness.Building(new(new(2),
                WorkshopCadenceSettings.Default() with { Simulation = cadence }, new(
                    WorkshopInput.Generic(RuntimeTestServices.Bundle, part, new(1), 0, 4, 0, 0, 0, 0, 1),
                    WorkshopInput.Generic(RuntimeTestServices.Bundle, new("ball"), new(2), 9, 3, 0, 0, 0, 0, 1))));
            if (await LongestTickBeyondItsRoom(harness, 40) is var beyond and > 0) longer.Add($"{part.Value}: {beyond} bytes");
        }
        Assert.Empty(longer);
    }

    /// <summary>Several Wound Springs, of which a clock asks one to release. Defect excluded: a state that only some of them have gives
    /// their records different layouts, and the tick grows with each.</summary>
    [Fact]
    public async Task TheRoomHoldsSpringsOfWhichOneWasAskedToRelease()
    {
        var bundle = RuntimeTestServices.Bundle;
        var springs = Enumerable.Range(0, 4).Select(index =>
            WorkshopInput.Generic(bundle, new("wound_spring"), new((ulong)index + 3), index * 4, 4, 0, 0, 0, 0, 1));
        var clock = WorkshopInput.Generic(bundle, new("clock"), new(2), -4, 7, -3, 0, 0, 0, 1, new([new(new("interval_seconds"), .2f)]));
        await using var harness = await WorkshopIntegrationHarness.Building(new(new(2), WorkshopCadenceSettings.Default(),
            new([PlacedParts.Battery(new(1), -8, 7, -3), clock, .. springs]), Connections: new(
                new WorkshopConnection(new(1), new PortId("Supply"), new(2), new PortId("PowerIn"), WorkshopConnectionDomain.Electrical),
                new(new(2), new PortId("ActivationOut"), new(3), new PortId("ActivationIn"), WorkshopConnectionDomain.Activation))));

        Assert.Equal(0, await LongestTickBeyondItsRoom(harness, TicksPerSecond));

        var asked = harness.Committed.Presentation.Retentions.ToArray().Count(retention => retention.RequestResult is not null);
        Assert.Equal((4, 1), (harness.Committed.Presentation.Retentions.Length, asked));
    }

    /// <summary>By how many bytes the longest tick of a Run exceeds the room that its installation made; 0 when each fits.</summary>
    private static async Task<int> LongestTickBeyondItsRoom(WorkshopIntegrationHarness harness, int ticks)
    {
        var codec = RuntimeTestServices.Core.Codecs.Commands;
        var room = codec.TickRoom(harness.Latest, harness.Simulation.Scene.Settings);
        await harness.Run();
        var longest = 0;
        for (var tick = 0; tick < ticks; tick++)
        {
            await harness.Advance(1);
            longest = Math.Max(longest, codec.EncodeResponse(harness.Latest).Length);
        }
        return Math.Max(0, longest - room);
    }

    /// <summary>A record whose times do not belong to its tick is refused with the same reason, whatever is wanted of it.</summary>
    [Theory]
    [InlineData(TickContent.Whole)]
    [InlineData(TickContent.States)]
    public async Task ATickWithTheTimesOfAnotherIsRefused(TickContent content)
    {
        await using var session = await Swinging();
        await session.AdvanceWithoutDelivery(8);
        var bytes = WorkshopWireFlatBuffers.EncodeResponse(session.LatestWorkerRead);
        var motion = bytes.AsSpan().IndexOf(session.LatestWorkerRead.Read.Motion!.Bytes);
        Assert.True(motion > 0, "precondition: the record holds the motion");
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(motion + PhysicsMotionRead.LastOrdinalOffset), 9 * Steps);
        Assert.Equal(WireFaultReason.OutOfRange,
            Assert.Throws<WireFaultException>(() => WorkshopWireFlatBuffers.DecodeResponse(bytes, content)).Reason);
    }
}
